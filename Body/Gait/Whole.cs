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
    readonly Smooth wide = new(1), ratio = new(3), over = new(1); double last = double.NaN;

    /// <summary>The hips are this sure when they were reckoned, not seen.</summary>
    public const float Reckoned = Skeleton.Sure + .001f;
    public Skeleton See(in Skeleton s)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(s.Time - last, 0, 1); last = s.Time;
        if (!s.Has(Joint.ShoulderL, Joint.ShoulderR)) return s;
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
