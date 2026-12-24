namespace Rider.Body.Gait;

/// <summary>
/// Steering with a lifted arm: left arm, left; right arm, right; for as long as it is up, and more the higher it is. The hand has to be above the shoulder and well away from the body, or over the head,
/// so that swinging arms, wiping the face and drinking turn nobody. Both arms up say nothing.
/// </summary>
public sealed class Arms
{
    /// <summary>Seconds an arm has to be up before it steers, and how long a slip of the tracker may last.</summary>
    const float Wait = .23f, Slip = .12f;
    /// <summary>Lifting an arm pushes the body over to the other side: that long after it nothing steers the other way.</summary>
    const float After = .6f;
    float up, gone, since = 9, strong = 1; int way, was; bool on = true; double last = double.NaN;
    /// <summary>-1 left to 1 right, the player's own; 0 while no arm steers.</summary>
    public float Steer { get; private set; }

    /// <summary>See <see cref="Feel.Arms"/>.</summary>
    public void Set(Feel f) { on = f.Arms > 0; strong = f.Arms switch { 1 => .6f, 3 => 1.5f, _ => 1 }; }

    /// <param name="over">A hand held up over the head steers too. Where the game waits for a yes, it is that yes instead.</param>
    public void See(in Skeleton s, float trunk, bool mirrored, bool over)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(s.Time - last, 0, .5); last = s.Time; since += dt;
        if (!on || trunk < 8) { Forget(); return; }
        float l = High(s, Joint.ShoulderL, 1, trunk, over), r = High(s, Joint.ShoulderR, -1, trunk, over); var to = l > 0 == r > 0 ? 0 : l > 0 ? -1 : 1;
        if (l > 0 && r > 0) { Forget(); return; }
        if (to == 0) { if ((gone += dt) > Slip) Forget(); return; }
        if (to != way) { Forget(); way = to; }
        was = mirrored ? -way : way;
        gone = 0; up += dt; if (up < Wait) return;
        // level with the shoulder half, straight up the whole
        since = 0; Steer = was * Math.Clamp((.45f + .55f * Math.Max(l, r)) * strong, 0, 1);
    }
    /// <summary>What steers in the end: the arm, or the body, but never the body against the arm.</summary>
    public float With(float body) => Steer != 0 ? Steer : (up > 0 || since < After) && body * was < 0 ? 0 : body;
    public void Forget() { up = gone = 0; way = 0; Steer = 0; }

    /// <summary>How high the arm is, over 0 up to 1, or 0 while it is down.</summary>
    /// <param name="side">Which way this arm is away from the body in the picture.</param>
    static float High(in Skeleton s, Joint shoulder, int side, float trunk, bool over)
    {
        Joint elbow = shoulder + 2, wrist = shoulder + 4; if (!s.Has(shoulder, elbow) || !s.Has(wrist)) return 0;
        var a = s.Point(shoulder); var e = s.Point(elbow); var w = s.Point(wrist); float up = (a.Y - w.Y) / trunk, out1 = (w.X - a.X) * side / trunk, elbowUp = (a.Y - e.Y) / trunk;
        if (up < -.05f || elbowUp < -.25f) return 0;
        var head = up > .75f && elbowUp > .1f; if (head && !over && out1 < .45f) return 0;
        return head || out1 > .5f ? Math.Clamp(up / .9f, .01f, 1) : 0;
    }
}
