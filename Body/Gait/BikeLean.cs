using System.Numerics;

namespace Rider.Body.Gait;

/// <summary>
/// Steering by leaning over on a bike that stands on a trainer. Where the camera stands isn't known, so nothing here says what a lean looks like: the rider shows one to each side once
/// (<see cref="LeanTry"/>), and from then on whatever moves the same way is a lean. Pedalling rocks the body once a turn of the pedals, so everything is averaged over one turn.
/// Movements that go another way, such as standing up or reaching for a bottle, steer nothing.
/// </summary>
public sealed class BikeLean
{
    public const int Joints = 9;
    /// <summary>What a rider on a bike shows to nearly every camera. Legs turn all the time and hands only say whether they are on the bars.</summary>
    static readonly Joint[] Used = [Joint.Nose, Joint.EarL, Joint.EarR, Joint.ShoulderL, Joint.ShoulderR, Joint.HipL, Joint.HipR, Joint.ElbowL, Joint.ElbowR];
    /// <summary>Shares of the lean that was shown: more than <see cref="Starts"/> for <see cref="Holds"/> seconds begins a turn, less than <see cref="Ends"/> ends it.</summary>
    const float Starts = .58f, Ends = .36f, Holds = .2f;

    /// <summary>Where the joints are on average over one turn of the pedals, in units of the rider's size; NaN where one isn't seen.</summary>
    [System.Runtime.CompilerServices.InlineArray(Joints)] public struct Pose { Vector2 first; }

    readonly (double Time, Pose At, Vector2 L, Vector2 R)[] ring = new (double, Pose, Vector2, Vector2)[128]; int count;
    Pose home, before, left, right, wander; Vector2 handL, handR; bool sureL, sureR, up, had, has, known; float size, beyond, away, still, again; double last = double.NaN, seen = -10, offSince = double.NaN; int side;

    /// <summary>Turns of the pedals a minute, from the bike. 0 when it isn't known or nobody pedals.</summary>
    public float Cadence { get; set; }
    /// <summary>-1 left to 1 right, the rider's own; 0 unless a clear lean is held.</summary>
    public float Steer { get; private set; }
    /// <summary>How far over just now, as a share of the lean that was shown, before anything is decided.</summary>
    public float Over { get; private set; }
    /// <summary>The rider does something else: stands, drinks, sits up.</summary>
    public bool Busy { get; private set; }
    public bool Known => known;
    /// <summary>The average pose of the last turn of the pedals, and how large the rider is in the picture.</summary>
    internal Pose Now { get; private set; }
    /// <summary>Where the hands are, NaN when hidden.</summary>
    internal (Vector2 L, Vector2 R) Hands { get; private set; }
    internal float Size => size;
    /// <summary>Still finding out how large the rider is. Held still before anything is measured: a lean narrows the shoulders, and all places are counted in this size.</summary>
    internal bool Sizing { get; set; } = true;

    /// <summary>One turn of the pedals. Without a cadence a whole second, which is between one and two of them.</summary>
    double Turn => Cadence > 35 ? Math.Clamp(60 / Cadence, .45, 1.4) : 1;

    public void See(in Skeleton s)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(s.Time - last, 0, .5); if (s.Time < last || s.Time - last > 1) count = 0; last = s.Time;
        var reach = Reach(s); if (reach < 8) { Fade(dt); return; }
        if (size <= 0) size = reach; else if (Sizing) size += (reach - size) * (1 - MathF.Exp(-dt / .7f));
        // whoever was away sits down a little differently
        if (s.Time - seen > 3) { if (has) (before, had) = (home, true); has = false; count = 0; still = 0; } seen = s.Time;

        Pose raw = default; for (var i = 0; i < Joints; i++) raw[i] = s.Has(Used[i]) ? s.Point(Used[i]) / size : new(float.NaN);
        ring[count++ % ring.Length] = (s.Time, raw, Hand(s, Joint.WristL, size), Hand(s, Joint.WristR, size));
        Now = Mean(s.Time - Turn, out var l, out var r); still += dt; Hands = (l, r);
        if (!known) return;
        if (!has) { if (still < 2) return; home = Now; (handL, handR) = (l, r); has = true; }
        for (var i = 0; i < Joints; i++) if (float.IsNaN(home[i].X)) home[i] = Now[i];

        // back to how they sat before, after standing for a while or a lean that was taken for sitting
        again = had && Apart(Now, before) < .085f && Apart(Now, home) > .1f ? again + dt : 0; if (again > .25f) { (home, before) = (before, home); (handL, handR, side, away, again) = (l, r, 0, 0, 0); }
        var (a, offA) = Along(left); var (b, offB) = Along(right); var isLeft = a > b; var over = MathF.Max(0, isLeft ? a : b); var off = over <= 0 ? Apart(Now, home) : isLeft ? offA : offB; var shown = Length(isLeft ? left : right);
        Over = isLeft ? -over : over;
        // a hand that has left the bars holds a bottle or wipes a face
        var gone = Far(l, handL, sureL) || Far(r, handR, sureR);
        var other = gone || off > MathF.Max(.075f, shown * .62f) || over > 2.6f;
        away = other ? .7f : MathF.Max(0, away - dt); Busy = away > 0;

        if (Busy) { side = 0; beyond = 0; if (double.IsNaN(offSince)) offSince = s.Time; if (s.Time - offSince > 7) Settle(l, r, s.Time); }
        else
        {
            offSince = double.NaN; var way = Over < 0 ? -1 : 1;
            if (side != 0 && (over < Ends || way != side)) side = 0;
            // the try ends in a lean: the rider sits up first
            if (up) up = over > Ends; else if (side == 0) { beyond = over > Starts ? beyond + dt : 0; if (beyond >= Holds) { side = way; beyond = 0; } }
            // sitting drifts: the middle follows slowly, and hardly at all while a turn is on, unless that lasts so long that it is how the rider sits now
            Follow(dt, side == 0 ? over > .3f ? 25 : 8 : 45); held = side == 0 ? 0 : held + dt; if (held > 14) { Settle(l, r, s.Time); held = 0; }
            if (!float.IsNaN(l.X)) handL = float.IsNaN(handL.X) ? l : Vector2.Lerp(handL, l, 1 - MathF.Exp(-dt / 6)); if (!float.IsNaN(r.X)) handR = float.IsNaN(handR.X) ? r : Vector2.Lerp(handR, r, 1 - MathF.Exp(-dt / 6));
        }
        Steer = side == 0 ? 0 : side * Math.Clamp((over - .2f) / .65f, .3f, 1);
    }
    float held;

    /// <summary>Nobody is seen just now.</summary>
    public void Fade(float dt) { Steer *= MathF.Exp(-dt / .15f); if (MathF.Abs(Steer) < .05f) Steer = 0; side = 0; beyond = 0; Over = 0; }
    public void Forget() { has = had = false; still = 0; count = 0; known = false; Sizing = true; size = 0; Steer = Over = 0; side = 0; Busy = false; away = 0; }

    /// <summary>What a lean to either side looks like from here. False when the camera can't tell them apart, from each other or from ordinary pedalling.</summary>
    internal bool Learn(in Pose middle, in Pose toLeft, in Pose toRight, in Pose spread, (Vector2 L, Vector2 R) hands, (bool L, bool R) show)
    {
        (sureL, sureR) = show; (handL, handR) = hands; wander = spread; Pose l = default, r = default; for (var i = 0; i < Joints; i++) (l[i], r[i]) = (toLeft[i] - middle[i], toRight[i] - middle[i]);
        (left, right, home) = (l, r, middle); known = true;
        float big = MathF.Min(Length(l), Length(r)), apart = Apart(l, r);
        if (big < .07f || apart < big * 1.1f || Clear(l) < 4 || Clear(r) < 4) { known = false; return false; }
        has = up = true; had = false; return true;
    }

    void Settle(Vector2 l, Vector2 r, double time) { if (Restless(time)) return; if (Apart(home, Now) > .1f) (before, had) = (home, true); home = Now; (handL, handR) = (l, r); side = 0; away = 0; offSince = double.NaN; Busy = false; }
    /// <summary>Still moving about, so this is not how the rider sits from now on.</summary>
    bool Restless(double time) => Apart(Mean(time - 1.4, out _, out _), Mean(time - 3.5, out _, out _)) > .045f;
    void Follow(float dt, float seconds) { var k = 1 - MathF.Exp(-dt / seconds); for (var i = 0; i < Joints; i++) if (!float.IsNaN(Now[i].X) && !float.IsNaN(home[i].X)) home[i] += (Now[i] - home[i]) * k; }

    /// <param name="sure">This hand showed all through the try, so when it is gone it has left the bars.</param>
    static bool Far(Vector2 now, Vector2 usual, bool sure) => !float.IsNaN(usual.X) && (float.IsNaN(now.X) ? sure : (now - usual).Length() > .42f);
    static Vector2 Hand(in Skeleton s, Joint j, float size) => s.Has(j) ? s.Point(j) / size : new(float.NaN);

    /// <summary>How much of the shown lean is in the way from home to now, and how large the rest is.</summary>
    (float Share, float Off) Along(in Pose lean)
    {
        float up = 0, down = 0; for (var i = 0; i < Joints; i++) { var d = Now[i] - home[i]; if (float.IsNaN(d.X + lean[i].X)) continue; var w = Weight(i); up += w * Vector2.Dot(d, lean[i]); down += w * lean[i].LengthSquared(); }
        if (down <= 0) return (0, 9); var a = up / down; float rest = 0; var n = 0;
        for (var i = 0; i < Joints; i++) { var d = Now[i] - home[i] - a * lean[i]; if (float.IsNaN(d.X)) continue; rest += d.LengthSquared(); n++; }
        return (a, n < 2 ? 9 : MathF.Sqrt(rest / n));
    }
    float Weight(int i) => 1 / (.0006f + (float.IsNaN(wander[i].X) ? .01f : wander[i].LengthSquared()));
    float Clear(in Pose lean) { float t = 0; for (var i = 0; i < Joints; i++) if (!float.IsNaN(lean[i].X)) t += Weight(i) * lean[i].LengthSquared(); return MathF.Sqrt(t); }
    internal static float Length(in Pose p) { float t = 0; var n = 0; for (var i = 0; i < Joints; i++) if (!float.IsNaN(p[i].X)) { t += p[i].LengthSquared(); n++; } return n < 2 ? 0 : MathF.Sqrt(t / n); }
    internal static float Apart(in Pose a, in Pose b) { Pose d = default; for (var i = 0; i < Joints; i++) d[i] = a[i] - b[i]; return Length(d); }

    /// <summary>The average since then, each joint over the pictures that show it, if that is at least half of them.</summary>
    Pose Mean(double from, out Vector2 l, out Vector2 r)
    {
        Pose sum = default; Span<int> n = stackalloc int[Joints + 2]; Vector2 a = default, b = default; var all = 0;
        for (var k = count - 1; k >= Math.Max(0, count - ring.Length); k--)
        {
            ref var e = ref ring[k % ring.Length]; if (e.Time < from && all > 0) break; all++;
            for (var i = 0; i < Joints; i++) if (!float.IsNaN(e.At[i].X)) { sum[i] += e.At[i]; n[i]++; }
            if (!float.IsNaN(e.L.X)) { a += e.L; n[Joints]++; } if (!float.IsNaN(e.R.X)) { b += e.R; n[Joints + 1]++; }
        }
        for (var i = 0; i < Joints; i++) sum[i] = n[i] * 2 >= all ? sum[i] / Math.Max(1, n[i]) : new(float.NaN);
        l = n[Joints] * 2 >= all ? a / Math.Max(1, n[Joints]) : new(float.NaN); r = n[Joints + 1] * 2 >= all ? b / Math.Max(1, n[Joints + 1]) : new(float.NaN); return sum;
    }

    /// <summary>How large the rider is, from whatever shows: about the width of the shoulders seen from the front, in pixels.</summary>
    static float Reach(in Skeleton s)
    {
        if (!s.Has(Joint.ShoulderL) && !s.Has(Joint.ShoulderR)) return 0; var r = 0f;
        if (s.Has(Joint.ShoulderL, Joint.ShoulderR)) r = (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length();
        foreach (var (a, b, k) in new[] { (Joint.ShoulderL, Joint.ElbowL, 1.25f), (Joint.ShoulderR, Joint.ElbowR, 1.25f), (Joint.ShoulderL, Joint.HipL, .75f), (Joint.ShoulderR, Joint.HipR, .75f) }) if (s.Has(a, b)) r = MathF.Max(r, (s.Point(a) - s.Point(b)).Length() * k);
        return r;
    }
}
