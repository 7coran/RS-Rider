using System.Numerics;

namespace Rider.Body.Gait;

/// <summary>
/// Puts the hips where they must be when the picture ends above them: below the shoulders by this player's own trunk, seen earlier or reckoned from how wide the shoulders are.
/// Everything that measures in trunk lengths, or steers by the hips, then goes on as before.
/// </summary>
public sealed class Whole
{
    /// <summary>From the shoulders' middle to the hips', for shoulders one wide.</summary>
    public const float Usual = 1.35f;
    /// <summary>Shoulders are this many heads wide, ear to ear.</summary>
    public const float Heads = 2.6f;
    readonly Smooth wide = new(1), ratio = new(3), over = new(1); double last = double.NaN;

    readonly Smooth head = new(1), hangX = new(1), hangY = new(1); bool hung;
    Vector2 shift, under; bool reckons;
    /// <summary>From seen to reckoned and back the shoulders would jump, which looks like a turn: they start where they were under the head, and what is between the two wears off.</summary>
    void Join(ref Skeleton s, bool reckoned, float dt)
    {
        var now = s.Shoulders - s.Point(Joint.Nose); if (reckoned != reckons && under != default) shift = under - now; reckons = reckoned; shift *= MathF.Exp(-dt / 1.5f); under = now + shift;
        for (var j = Joint.ShoulderL; j <= Joint.ShoulderR; j++) s[j] += new Vector3(shift, 0);
    }

    /// <summary>From ear to ear, or what the eyes say it is, 0 when neither shows.</summary>
    public static float Face(in Skeleton s) => Math.Max(s.Has(Joint.EarL, Joint.EarR) ? (s.Point(Joint.EarL) - s.Point(Joint.EarR)).Length() : 0, s.Has(Joint.EyeL, Joint.EyeR) ? (s.Point(Joint.EyeL) - s.Point(Joint.EyeR)).Length() * 2.2f : 0);

    /// <summary>The hips are this sure when they were reckoned, not seen.</summary>
    public const float Reckoned = Skeleton.Sure + .001f;
    public Skeleton See(in Skeleton s0)
    {
        var s = s0; var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(s.Time - last, 0, 1); last = s.Time;
        // a shoulder behind a microphone, or below the picture: both hang under the head where they hung before
        if (!s.Has(Joint.ShoulderL, Joint.ShoulderR))
        {
            if (!s.Has(Joint.Nose) || s.Has(Joint.HipL, Joint.HipR)) return s;
            var e = head.Step(Face(s) is > 0 and var f ? f : head.Value, dt); if (!hung) { if (e < 4) return s; wide.Step(e * Heads, dt); }
            var m = s.Point(Joint.Nose) + (hung ? new Vector2(hangX.Value, hangY.Value) * wide.Value : new(0, e * 1.25f)); var side = new Vector2(wide.Value / 2, 0);
            s[Joint.ShoulderL] = new(m + side, Reckoned); s[Joint.ShoulderR] = new(m - side, Reckoned); Join(ref s, true, dt);
        }
        else if (s.Has(Joint.Nose) && (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length() is > 4 and var w) { var d = (s.Shoulders - s.Point(Joint.Nose)) / w; hangX.Step(d.X, dt); hangY.Step(d.Y, dt); hung = true; if (!s.Has(Joint.HipL, Joint.HipR)) Join(ref s, false, dt); }
        var across = wide.Step((s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length(), dt); var top = s.Shoulders;
        if (s.Has(Joint.HipL, Joint.HipR))
        {
            // only somebody upright who faces the camera teaches anything
            var down = s.Hips.Y - top.Y; if (across > 4 && down / across is > 1 and < 1.9f) { ratio.Step(down / across, dt); over.Step((s.Hips.X - top.X) / across, dt); }
            return s;
        }
        var filled = s; var trunk = across * (ratio.Value > 0 ? ratio.Value : Usual); var half = (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)) * .3f; var hips = top + new Vector2(over.Value * across, trunk);
        filled[Joint.HipL] = new(hips + half, Reckoned); filled[Joint.HipR] = new(hips - half, Reckoned); return filled;
    }
}
