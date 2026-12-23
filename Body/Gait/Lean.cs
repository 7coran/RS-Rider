namespace Rider.Body.Gait;

/// <summary>Steering with the body: stepping aside or leaning over. Everybody drifts about while jogging on the spot, so the middle is wherever the player has been of late.</summary>
public sealed class Lean
{
    /// <summary>A side step of this many trunk lengths (about 40 cm) steers fully.</summary>
    const float Full = .8f, FullLean = .45f;
    readonly Smooth place = new(.09f), tilt = new(.12f); float home, upright, held; bool has; double last = double.NaN, seen = -10;
    /// <summary>What steers, and how far the body may drift before: see <see cref="Feel"/>.</summary>
    public void Set(Feel f) { (step, tip) = (f.Steers is 0 or 1, f.Steers is 0 or 2); Dead = f.Middle switch { 0 => .1f, 2 => .3f, _ => .17f }; }
    bool step = true, tip = true; float Dead = .17f;
    /// <summary>The camera shows a mirror image.</summary>
    public bool Mirrored { get => mirrored; set { if (mirrored != value) has = false; mirrored = value; } }
    bool mirrored;
    /// <summary>-1 left to 1 right, the player's own.</summary>
    public float Steer { get; private set; }
    /// <summary>How far aside, in trunk lengths, before the dead zone: for the setup.</summary>
    public float Aside { get; private set; }

    public void See(in Skeleton s, float trunk)
    {
        var dt = double.IsNaN(last) ? 0 : Math.Clamp((float)(s.Time - last), 0, .5f); last = s.Time;
        if (trunk < 8 || !s.Has(Joint.HipL, Joint.HipR) || !s.Has(Joint.ShoulderL, Joint.ShoulderR)) { Fade(dt); return; }
        // the player faces the camera: their right is the picture's left
        var way = Mirrored ? 1 : -1; var x = way * s.Hips.X; var over = way * (s.Shoulders.X - s.Hips.X) / trunk;
        if (!has || s.Time - seen > 3) { home = x; upright = over; has = true; held = 0; place.Reset(); tilt.Reset(); }
        seen = s.Time;
        var p = place.Step(x, dt); var t = tilt.Step(over, dt);
        // the place is kept in pixels: a trunk that looks longer for a moment, because it leans, must not move it
        Aside = (p - home) / trunk;
        // stepping aside carries the shoulders along later than the hips; leaning moves them alone
        var v = (step ? Aside / Full : 0) + (tip ? Math.Clamp(t - upright, -.6f, .6f) / FullLean * .8f : 0);
        var far = MathF.Abs(v) > Dead;
        // the middle stays while somebody holds a side step, or coming back would steer the other way; whoever stays there for long has moved house
        held = far ? held + dt : 0; home += (p - home) * (1 - MathF.Exp(-dt / (!far ? 2.5f : held < 8 ? 90 : 1.2f))); upright += (t - upright) * (1 - MathF.Exp(-dt / (far ? 40 : 10)));
        Steer = far ? Math.Clamp((v - MathF.Sign(v) * Dead) / (1 - Dead), -1, 1) : 0;
    }
    /// <summary>Here is the middle, and this is upright.</summary>
    public void Centre() => has = false;
    public void Fade(float dt) { Steer *= MathF.Exp(-dt / .2f); }
}
