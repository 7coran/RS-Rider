namespace Rider.Body.Gait;

/// <summary>
/// Steering with the body: stepping aside or leaning over. Everybody sways with their steps and drifts about on the spot, so two things count: moving away quickly from where the player was a second ago,
/// and moving further than they sway of late. Whoever steps aside slowly has to go further. Once it steers, the middle waits until they come back.
/// </summary>
public sealed class Lean
{
    /// <summary>A side step of this many trunk lengths (about 35 cm) steers fully, and so does leaning by about 27 degrees.</summary>
    const float Full = .7f, FullLean = .5f;
    /// <summary>The least that steers in trunk lengths, quickly and slowly, aside and over.</summary>
    const float Quick = .224f, Slow = .45f, QuickLean = .12f, SlowLean = .28f;
    /// <summary>This many times the usual sway steers.</summary>
    const float Beyond = 4;
    /// <summary>It goes on down to this much of what began it, and ends sooner when most of the way back is done.</summary>
    const float Stays = .7f, Back = .33f;
    /// <summary>Once it steers, at least so much.</summary>
    const float Begins = .12f;

    Way place, over; float held, calm, most; bool has; double last = double.NaN, seen = -10; int way;
    /// <summary>One way of steering: where the body is, the middles that follow it quickly and slowly, how it sways.</summary>
    struct Way
    {
        public float At, Home, Late, Speed, Sway;
        public void Start(float at) => this = new() { At = at, Home = at, Late = at, Sway = .08f };
        public void Move(float to, float dt) { if (dt <= 0) return; var was = At; At += (to - At) * Part(dt, .048f); Speed += ((At - was) / dt - Speed) * Part(dt, .065f); }
        /// <summary>How far from the middle, in trunk lengths; where it is going counts a little.</summary>
        public readonly float Off(float trunk) => (At - Home + Speed * .017f) / trunk;
        public readonly float Needs(float least) => Math.Max(least, Beyond * Sway);
    }
    static float Part(float dt, float rate) => 1 - MathF.Exp(-dt / rate);

    /// <summary>What steers, and how far the body may drift before: see <see cref="Feel"/>.</summary>
    public void Set(Feel f) { (step, tip) = (f.Steers is 0 or 1, f.Steers is 0 or 2); wide = f.Middle switch { 0 => .7f, 2 => 1.6f, _ => 1 }; }
    bool step = true, tip = true; float wide = 1;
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
        // the player faces the camera: their right is the picture's left. Places are kept in pixels: a trunk that looks longer for a moment, because it leans, must not move them
        var side = Mirrored ? 1 : -1; var x = side * s.Hips.X; var tilt = side * (s.Shoulders.X - s.Hips.X);
        if (!has || s.Time - seen > 3) { place.Start(x); over.Start(tilt); has = true; way = 0; held = 0; calm = 9; }
        seen = s.Time; place.Move(x, dt); over.Move(tilt, dt); Aside = (place.At - (way == 0 ? place.Late : place.Home)) / trunk;

        float a = Far(place, step, Quick, trunk), b = Far(over, tip, QuickLean, trunk);
        if (way == 0 && Math.Max(MathF.Abs(a), MathF.Abs(b)) <= 1 && (FarSlowly(place, step, Slow, trunk) || FarSlowly(over, tip, SlowLean, trunk)))
        { place.Home = place.Late; over.Home = over.Late; a = Far(place, step, Quick, trunk); b = Far(over, tip, QuickLean, trunk); }
        // stepping aside carries the shoulders along later than the hips, and leaning pushes the hips out the other way: only the clearer of the two speaks
        var leans = MathF.Abs(b) > MathF.Abs(a); var v = leans ? b : a; var far = MathF.Abs(v); var to = MathF.Sign(v);
        if (way != 0 && (to != way && far < 1 || far < Stays || far < Back * most)) way = 0;
        else if (way != 0 || far > 1) { if (to != way) most = held = 0; way = to; }
        if (way == 0) { most = 0; if (held > 0) calm = 0; held = 0; calm += dt; Steer = 0; }
        else
        {
            most = Math.Max(most, far); held += dt; calm = 0; var least = leans ? over.Needs(QuickLean) * wide : place.Needs(Quick) * wide;
            Steer = way * Math.Clamp(Begins + (1 - Begins) * (far - Stays) * least / Math.Max((leans ? FullLean : Full) - Stays * least, .1f), 0, 1);
        }
        Settle(ref place, trunk, dt, 8, .96f, 1.2f); Settle(ref over, trunk, dt, 16, 1.54f, 3);
    }
    float Far(in Way w, bool on, float least, float trunk) => on ? w.Off(trunk) / (w.Needs(least) * wide) : 0;
    bool FarSlowly(in Way w, bool on, float least, float trunk) => on && MathF.Abs(w.At - w.Late) / trunk > Math.Max(least, Beyond * 1.2f * w.Sway) * wide;

    /// <summary>
    /// The middle follows whoever just walks. While somebody holds a side step it stays, or coming back would steer the other way; whoever stays there for long has moved house. Just back, it goes along with the rest of the way.
    /// </summary>
    void Settle(ref Way w, float trunk, float dt, float house, float rate, float moves)
    {
        if (way == 0) w.Sway += (Math.Min(MathF.Abs(w.Off(trunk)), .4f) - w.Sway) * Part(dt, MathF.Abs(w.Off(trunk)) > w.Sway ? 3.5f : 4);
        w.Home += (w.At - w.Home) * Part(dt, way != 0 ? held < house ? 90 : moves : calm < .75f ? .4f : rate);
        if (way != 0 || calm < .75f) w.Late = w.Home; else w.Late += (w.At - w.Late) * Part(dt, 2.5f);
    }
    /// <summary>Here is the middle, and this is upright.</summary>
    public void Centre() => has = false;
    public void Fade(float dt) { Steer *= MathF.Exp(-dt / .2f); }
}
