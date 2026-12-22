using System.Numerics;
using Microsoft.ML.OnnxRuntime;

namespace Rider.Body.Eyes;

/// <summary>
/// Finds the joints of one person inside a box: RTMPose-s, 17 joints. Runs on the processor, two threads, so that the graphics card stays with the game.
/// Chosen over seven others, see README.md.
/// </summary>
public sealed class PoseNet : IDisposable
{
    const int W = 192, H = 256;
    readonly InferenceSession net; readonly RunOptions run = new(); readonly float[] input = new float[3 * W * H]; readonly OrtValue value; readonly string[] ins, outs;

    public PoseNet(string file, int threads = 2)
    {
        using var o = Calm(threads); net = new(file, o); ins = [.. net.InputMetadata.Keys]; outs = [.. net.OutputMetadata.Keys];
        value = OrtValue.CreateTensorValueFromMemory(input, [1, 3, H, W]);
    }

    /// <summary>Threads that sleep between two pictures instead of spinning: spinning would take whole cores from the game.</summary>
    internal static SessionOptions Calm(int threads)
    {
        var o = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1, GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
        o.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); return o;
    }

    /// <param name="box">Where the person is; a quarter is added round it here.</param>
    public Skeleton Look(Picture p, Box box)
    {
        var c = box.Middle; var size = Vector2.Max(box.Size * 1.25f, new(24));
        size = size.X / size.Y > W / (float)H ? new(size.X, size.X * H / W) : new(size.Y * W / H, size.Y);
        var step = size.X / W; var from = c - size / 2;
        Warp.Cut(p, from, step, input, W, H, false);
        using var r = net.Run(run, ins, [value], outs);
        var x = r[0].GetTensorDataAsSpan<float>(); var y = r[1].GetTensorDataAsSpan<float>();
        int nx = W * 2, ny = H * 2; var s = new Skeleton { Time = p.Time };
        for (var j = 0; j < Skeleton.Count; j++)
        {
            var (px, sx) = Peak(x.Slice(j * nx, nx)); var (py, sy) = Peak(y.Slice(j * ny, ny));
            s.At[j] = new(from.X + px / 2 * step, from.Y + py / 2 * step, Math.Min(sx, sy));
        }
        return s;
    }

    /// <summary>The highest place, and between two columns when its neighbours say so: steadier than whole columns.</summary>
    static (float At, float Height) Peak(ReadOnlySpan<float> v)
    {
        var i = System.Numerics.Tensors.TensorPrimitives.IndexOfMax(v); var h = v[i]; if (i == 0 || i == v.Length - 1) return (i, h);
        float a = v[i - 1], b = v[i + 1], d = a - 2 * h + b; return (d < -1e-6f ? i + Math.Clamp((a - b) / (2 * d), -.5f, .5f) : i, h);
    }
    public void Dispose() { value.Dispose(); run.Dispose(); net.Dispose(); }
}

/// <summary>Finds everybody in the whole picture: RTMDet-nano at 320 pixels. Used to find the player, and once in a while to see who else is there.</summary>
public sealed class PersonNet : IDisposable
{
    const int N = 320;
    readonly InferenceSession net; readonly RunOptions run = new(); readonly float[] input = new float[3 * N * N]; readonly OrtValue value; readonly string[] ins, outs;
    public PersonNet(string file, int threads = 1)
    {
        using var o = PoseNet.Calm(threads); net = new(file, o); ins = [.. net.InputMetadata.Keys]; outs = ["dets", "labels"];
        value = OrtValue.CreateTensorValueFromMemory(input, [1, 3, N, N]);
    }

    public void Look(Picture p, List<(Box Box, float Sure)> people, float least = .3f)
    {
        people.Clear(); var step = Math.Max(p.Wide, p.High) / (float)N;
        Warp.Cut(p, Vector2.Zero, step, input, N, N, true);
        using var r = net.Run(run, ins, [value], outs);
        var d = r[0].GetTensorDataAsSpan<float>(); var l = r[1].GetTensorDataAsSpan<long>();
        for (var i = 0; i < l.Length; i++) if (l[i] == 0 && d[i * 5 + 4] >= least) people.Add((new(new Vector2(d[i * 5], d[i * 5 + 1]) * step, new Vector2(d[i * 5 + 2], d[i * 5 + 3]) * step), d[i * 5 + 4]));
        people.Sort((a, b) => b.Sure.CompareTo(a.Sure));
    }
    public void Dispose() { value.Dispose(); run.Dispose(); net.Dispose(); }
}

static class Warp
{
    static readonly Vector3 Mean = new(123.675f, 116.28f, 103.53f), Spread = new(1 / 58.395f, 1 / 57.12f, 1 / 57.375f);
    /// <summary>Cuts a piece out, in the size and colours the nets were taught with. Outside of the picture is black, or grey for the finder.</summary>
    /// <param name="bgr">The finder was taught with blue first.</param>
    public static unsafe void Cut(Picture p, Vector2 from, float step, float[] into, int w, int h, bool bgr)
    {
        var outside = (new Vector3(bgr ? 114 : 0) - Mean) * Spread; int plane = w * h, last = bgr ? 0 : 2, first = bgr ? 2 : 0;
        // several rows and columns are averaged when the piece is much larger than the net looks at, or thin limbs fall between the samples
        var taps = Math.Clamp((int)MathF.Round(step), 1, 4);
        fixed (byte* src = p.Rgb) fixed (float* dst = into)
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var sum = Vector3.Zero; var n = 0;
                    for (var ty = 0; ty < taps; ty++)
                        for (var tx = 0; tx < taps; tx++)
                        {
                            float fx = from.X + (x + (tx + .5f) / taps) * step - .5f, fy = from.Y + (y + (ty + .5f) / taps) * step - .5f;
                            int ix = (int)MathF.Floor(fx), iy = (int)MathF.Floor(fy);
                            if (ix < 0 || iy < 0 || ix >= p.Wide - 1 || iy >= p.High - 1) continue;
                            fx -= ix; fy -= iy; var a = src + (iy * p.Wide + ix) * 3; var b = a + p.Wide * 3;
                            sum += (new Vector3(a[0], a[1], a[2]) * (1 - fx) + new Vector3(a[3], a[4], a[5]) * fx) * (1 - fy) + (new Vector3(b[0], b[1], b[2]) * (1 - fx) + new Vector3(b[3], b[4], b[5]) * fx) * fy; n++;
                        }
                    var v = n == 0 ? outside : (sum / n - Mean) * Spread;
                    var i = y * w + x; dst[first * plane + i] = v.X; dst[plane + i] = v.Y; dst[last * plane + i] = v.Z;
                }
    }
}
