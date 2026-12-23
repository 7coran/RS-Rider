using System.Numerics.Tensors;

namespace Rider.Body.Gait;

/// <summary>
/// Whether somebody walks or jogs, and how quickly, from head and shoulders alone, by a small net that was shown recorded people: 170 who walk, march and jog on the spot or forward, and 490 who stand, talk with their hands,
/// stretch, bow and sway, each at many paces and seen badly on purpose. It looks back over two seconds but is sure after about one. Four rows of filters, 6,922 numbers, a few millionths of a second a picture.
/// </summary>
public sealed class Stride
{
    const int In = 8, Wide = 20, Long = 5, Back = 30; const float Tick = 1 / 30f;
    /// <summary>How sure it has to be to begin, for a seventh of a second on end; it goes on down to three fifths of that.</summary>
    public float Start = .55f;
    /// <summary>How sure it is just now that steps are taken, 0 to 1.</summary>
    public float Sure { get; private set; }
    /// <summary>Seconds from one step to the next, whether it is sure or not.</summary>
    public float Guess { get; private set; } = .5f;
    /// <summary>The same, 0 while nobody walks.</summary>
    public float Period { get; private set; }

    static readonly float[] net = Load();
    readonly float[][] rows = new float[4][];
    readonly float[] past = new float[Back * 4], was = new float[4], now = new float[4], x = new float[Wide], y = new float[Wide], before = new float[4];
    double last = double.NaN, next; int at, held; float width;

    public Stride() { for (var i = 0; i < 4; i++) rows[i] = new float[(i == 0 ? In : Wide) * Hold(i)]; }
    /// <summary>How many moments a row keeps: its filters look at every one, second, fourth or eighth.</summary>
    static int Hold(int row) => (Long - 1) * (1 << row) + 1;

    /// <param name="body">The middle of the shoulders, and the nose over it, in pixels; the height grows downwards.</param>
    /// <param name="shoulders">From one shoulder to the other, in pixels.</param>
    public void See(double time, System.Numerics.Vector2 body, System.Numerics.Vector2 nose, float shoulders)
    {
        if (double.IsNaN(last) || time - last is < 0 or > .4) { Forget(); last = next = time; }
        var gap = time - last; if (width <= 0) width = shoulders; width += (shoulders - width) * (1 - MathF.Exp(-(float)gap * .6f)); var t = Math.Max(8, width * 1.35f);
        (now[0], now[1], now[2], now[3]) = (-body.Y / t, body.X / t, -nose.Y / t, nose.X / t);
        for (; next <= time; next += Tick) { var k = gap <= 0 ? 1 : (float)Math.Clamp((next - last) / gap, 0, 1); for (var i = 0; i < 4; i++) x[i] = was[i] + (now[i] - was[i]) * k; Look(); }
        last = time; now.CopyTo(was, 0);
    }

    void Look()
    {
        // the speed, and the place over the mean of the last second
        var slot = at % Back; Span<float> into = stackalloc float[In];
        for (var i = 0; i < 4; i++)
        {
            if (at == 0) { before[i] = x[i]; for (var n = 0; n < Back; n++) past[n * 4 + i] = x[i]; }
            past[slot * 4 + i] = x[i]; var mean = 0f; for (var n = 0; n < Back; n++) mean += past[n * 4 + i]; mean /= Back;
            into[i] = Math.Clamp((x[i] - before[i]) * 7.5f, -4, 4); into[4 + i] = Math.Clamp((x[i] - mean) * 10, -4, 4); before[i] = x[i];
        }
        var from = 0; var wide = In; into.CopyTo(x);
        for (var r = 0; r < 4; r++)
        {
            // each row keeps what it was given, and adds up five moments of it
            var (keep, hold, apart) = (rows[r], Hold(r), 1 << r); x.AsSpan(0, wide).CopyTo(keep.AsSpan(at % hold * wide)); var bias = from + Wide * Long * wide;
            for (var o = 0; o < Wide; o++)
            {
                var v = net[bias + o];
                for (var k = 0; k < Long; k++) v += TensorPrimitives.Dot(net.AsSpan(from + (o * Long + k) * wide, wide), keep.AsSpan((at + hold - (Long - 1 - k) * apart) % hold * wide, wide));
                y[o] = MathF.Max(0, v);
            }
            y.CopyTo(x, 0); from = bias + Wide; wide = Wide;
        }
        var says = TensorPrimitives.Dot(net.AsSpan(from, Wide), x) + net[from + 2 * Wide]; var pace = TensorPrimitives.Dot(net.AsSpan(from + Wide, Wide), x) + net[from + 2 * Wide + 1];
        at++; Sure = 1 / (1 + MathF.Exp(-says)); Guess = MathF.Exp(-Math.Clamp(pace, -.4f, 2)); if (at < 20) return;
        if (Period > 0 ? Sure < Start * .6f : (held = Sure > Start ? held + 1 : 0) < 4) { if (Period > 0) held = 0; Period = 0; return; }
        Period = Guess;
    }

    public void Forget() { at = held = 0; width = Sure = Period = 0; last = double.NaN; foreach (var r in rows) Array.Clear(r); }

    /// <summary>Half as many bytes a number as usual, with the filters turned so that one moment lies in a row.</summary>
    static float[] Load()
    {
        using var s = typeof(Stride).Assembly.GetManifestResourceStream("Rider.Body.Gait.stride.bin")!; var b = new byte[s.Length]; s.ReadExactly(b); var raw = new float[b.Length / 2]; for (var i = 0; i < raw.Length; i++) raw[i] = (float)BitConverter.ToHalf(b, i * 2);
        var turned = (float[])raw.Clone(); var from = 0; var wide = In;
        for (var r = 0; r < 4; r++) { for (var o = 0; o < Wide; o++) for (var i = 0; i < wide; i++) for (var k = 0; k < Long; k++) turned[from + (o * Long + k) * wide + i] = raw[from + (o * wide + i) * Long + k]; from += Wide * Long * wide + Wide; wide = Wide; }
        return turned;
    }
}
