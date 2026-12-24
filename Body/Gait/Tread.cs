using System.Numerics.Tensors;

namespace Rider.Body.Gait;

/// <summary>
/// Tells steps from the legs, and from the body over them, by a small net that was shown recorded people from many sides: 120 who walk, march and jog, and 790 who stand, talk with their hands, squat, bow, bend, jump and kick,
/// seen through a tracker that mixes up left and right and loses joints. With the feet out of the picture it goes by the knees. It says whether steps are taken, how quickly, and where in the step the legs are, so each one is counted once.
/// </summary>
public sealed class Tread
{
    const int In = 15, Base = 11, Rows = 4, Long = 5; const float Tick = 1 / 30f, Half = MathF.PI;
    /// <summary>How sure it has to be to begin, for <see cref="Wait"/> pictures on end, and to go on.</summary>
    public float Start = .75f, Stay = .3f;
    public int Wait = 3;
    /// <summary>How strongly what the net sees draws the angle, each picture.</summary>
    public float Pull = .25f;
    /// <summary>How sure it is just now that steps are taken, 0 to 1.</summary>
    public float Sure { get; private set; }
    /// <summary>Seconds a step, 0 while nobody walks.</summary>
    public float Period { get; private set; }
    /// <summary>Steps taken since the last picture, and when the last of them was.</summary>
    public int Taken { get; private set; }
    public double When { get; private set; }
    /// <summary>The leg that went up last.</summary>
    public bool Left { get; private set; }

    static readonly float[] net = Load(out wide); static readonly int wide;
    readonly float[][] rows = new float[Rows][]; readonly float[] was = new float[Base], now = new float[Base], before = new float[Base], x = new float[Math.Max(In, wide)], y = new float[wide]; readonly float[] says = new float[4];
    double last = double.NaN, next; int at, held, counted; bool knees, feet; float angle;

    public Tread() { for (var i = 0; i < Rows; i++) rows[i] = new float[(i == 0 ? In : wide) * Hold(i)]; }
    static int Hold(int row) => (Long - 1) * (1 << row) + 1;

    /// <param name="t">The length of the trunk in pixels.</param>
    public void See(in Skeleton s, float t)
    {
        Taken = 0; var fresh = double.IsNaN(last) || s.Time - last is < 0 or > .4; if (fresh) { Forget(); last = next = s.Time; }
        knees = s.Has(Joint.KneeL, Joint.KneeR); feet = knees && s.Has(Joint.AnkleL, Joint.AnkleR); System.Numerics.Vector2 sh = s.Shoulders, hp = s.Hips, kl = s.Point(Joint.KneeL), kr = s.Point(Joint.KneeR), al = s.Point(Joint.AnkleL), ar = s.Point(Joint.AnkleR);
        var k = knees ? (kr - kl) / t : default; var a = feet ? (ar - al) / t : default; float down = (kl.Y + kr.Y) / 2;
        (now[0], now[1], now[2], now[3], now[4], now[5], now[6], now[7]) = (k.Y, a.Y, k.X, a.X, sh.Y / t, sh.X / t, hp.Y / t, hp.X / t); (now[8], now[9], now[10]) = ((hp.Y - sh.Y) / t, knees ? (down - hp.Y) / t : 0, feet ? ((al.Y + ar.Y) / 2 - down) / t : 0);
        if (fresh) { now.CopyTo(was, 0); now.CopyTo(before, 0); }
        var gap = s.Time - last; for (; next <= s.Time + 1e-6; next += Tick) { var f = gap <= 0 ? 1 : (float)Math.Clamp((next - last) / gap, 0, 1); for (var i = 0; i < Base; i++) x[i] = was[i] + (now[i] - was[i]) * f; Look(next); }
        last = s.Time; now.CopyTo(was, 0);
    }

    void Look(double time)
    {
        Span<float> b = stackalloc float[Base]; x.AsSpan(0, Base).CopyTo(b); Span<float> v = stackalloc float[8]; for (var i = 0; i < 8; i++) v[i] = (b[i] - before[i]) * 15; b.CopyTo(before);
        (x[0], x[1], x[2], x[3]) = (b[0] * 4, b[1] * 4, b[2] * 1.5f + 1, b[3] * 1.5f + .7f); (x[4], x[5], x[6], x[7], x[8], x[9]) = (v[0], v[1], v[4], v[5], v[6], v[7]);
        (x[10], x[11], x[12], x[13], x[14]) = ((b[8] - .9f) * 4, b[9] * 2 - 1, b[10] * 2 - 1, knees ? 1 : 0, feet ? 1 : 0); for (var i = 0; i < In; i++) x[i] = Math.Clamp(x[i], -3, 3);
        int from = 0, many = In;
        for (var r = 0; r < Rows; r++)
        {
            var (keep, hold, apart) = (rows[r], Hold(r), 1 << r); x.AsSpan(0, many).CopyTo(keep.AsSpan(at % hold * many)); var bias = from + wide * Long * many;
            for (var o = 0; o < wide; o++)
            {
                var sum = net[bias + o]; for (var k = 0; k < Long; k++) sum += TensorPrimitives.Dot(net.AsSpan(from + (o * Long + k) * many, many), keep.AsSpan((at + hold - (Long - 1 - k) * apart) % hold * many, many));
                y[o] = MathF.Max(0, sum);
            }
            y.CopyTo(x, 0); from = bias + wide; many = wide;
        }
        for (var o = 0; o < 4; o++) says[o] = TensorPrimitives.Dot(net.AsSpan(from + o * wide, wide), x.AsSpan(0, wide)) + net[from + 4 * wide + o];
        at++; Sure = 1 / (1 + MathF.Exp(-says[0])); if (at < 8) return; Count(time, MathF.Exp(Math.Clamp(says[1], -.4f, 1.9f)), MathF.Atan2(says[3], says[2]));
    }

    /// <summary>The angle runs on at the pace of the steps, and is drawn to where the net sees the legs; every half turn is a step.</summary>
    void Count(double time, float rate, float seen)
    {
        if (Period > 0 ? Sure < Stay : (held = Sure > Start ? held + 1 : 0) < Wait) { Period = 0; if (Sure < Stay) held = 0; return; }
        var began = Period == 0; Period = began ? 1 / rate : Period + (1 / rate - Period) * .2f;
        if (began)
        {
            // it was sure only now: the step under way was taken already
            held = 0; angle = seen < 0 ? seen + 2 * Half : seen; counted = (int)(angle / Half); var up = counted % 2 == 0; var when = time - (angle / Half - counted) * Period;
            // after a moment's doubt the same leg is still up
            if (time - When < 1.2 && (up == Left || when - When < .5f * Period)) return; (When, Left, Taken) = (when, up, 1); return;
        }
        angle += Half * Tick / Period; angle += MathF.IEEERemainder(seen - angle, 2 * Half) * Pull * MathF.Min(1, MathF.Sqrt(says[2] * says[2] + says[3] * says[3])); var n = (int)MathF.Floor(angle / Half);
        if (n > counted) { counted = n; if (time - When < 1.2 && (n % 2 == 0) == Left) return; Taken++; When = time - Math.Clamp((angle / Half - n) * Period, 0, .1f); Left = n % 2 == 0; }
        if (counted > 1000) { counted -= 1000; angle -= 1000 * Half; }
    }

    public void Forget() { at = held = counted = Taken = 0; Sure = Period = angle = 0; When = -10; last = double.NaN; foreach (var r in rows) Array.Clear(r); }

    /// <summary>Half as many bytes a number as usual, with the filters turned so that one moment lies in a row.</summary>
    static float[] Load(out int wide)
    {
        using var s = typeof(Tread).Assembly.GetManifestResourceStream("Rider.Body.Gait.tread.bin")!; var b = new byte[s.Length]; s.ReadExactly(b); var raw = new float[b.Length / 2]; for (var i = 0; i < raw.Length; i++) raw[i] = (float)BitConverter.ToHalf(b, i * 2);
        wide = 8; while (Size(wide) < raw.Length) wide++; if (Size(wide) != raw.Length) throw new InvalidDataException("tread.bin has another shape");
        var turned = (float[])raw.Clone(); var from = 0; var many = In;
        for (var r = 0; r < Rows; r++) { for (var o = 0; o < wide; o++) for (var i = 0; i < many; i++) for (var k = 0; k < Long; k++) turned[from + (o * Long + k) * many + i] = raw[from + (o * many + i) * Long + k]; from += wide * Long * many + wide; many = wide; }
        return turned;
        static int Size(int w) => w * Long * In + w + 3 * (w * Long * w + w) + 4 * w + 4;
    }
}
