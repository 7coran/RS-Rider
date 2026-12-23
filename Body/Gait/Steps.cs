using System.Numerics;

namespace Rider.Body.Gait;

/// <summary>One foot came down and the other went up.</summary>
/// <param name="Lift">How high the leg was lifted: 0 the foot barely left the floor, 1 the thigh was level. <see cref="Steps.Unseen"/> when no leg shows.</param>
/// <param name="Gap">Seconds since the step before, 0 for the first.</param>
public readonly record struct Step(double Time, bool Left, float Lift, float Gap);

/// <summary>
/// Counts steps from how far one leg is lifted above the other. Only legs that take turns count, so waving arms, bending, squats, jumping jacks and swaying are not steps.
/// Works by ankles and knees, by knees alone when the feet are out of the picture, and by head and shoulders (<see cref="Stride"/>, helped by <see cref="Beat"/>) whenever the feet don't show and the knees don't say enough.
/// </summary>
public sealed class Steps
{
    /// <summary>Feet closer together in height than this are standing. In lengths of the trunk: two to three centimetres, about what the tracker wavers by when somebody jumps about.</summary>
    public const float Least = .05f;
    /// <summary>How easily something counts as a step, see <see cref="Feel.Steps"/>.</summary>
    public int Easily { set { least = value switch { 0 => .08f, 2 => .036f, _ => Least }; (beat.Start, beat.Stay, beat.Least) = value switch { 0 => (1.25f, .75f, .014f), 2 => (.8f, .4f, .007f), _ => (1, .5f, .009f) }; stride.Start = value switch { 0 => .75f, 2 => .4f, _ => .55f }; } }
    float least = Least;
    /// <summary>From here on one leg is clearly up. Below, a shuffle: it counts too, but only once it has kept an even beat for a while.</summary>
    public const float Clear = .13f;
    /// <summary>Nobody steps faster than this.</summary>
    const float Shortest = .17f;
    /// <summary>Longer without a step and the run is over.</summary>
    public const float Longest = 1.1f;

    readonly Smooth height = new(1.5f), noise = new(1.0f), slow = new(1.1f), low = new(.10f);
    double last = double.NaN, lastStep = double.NaN; float older, old, down, strong, peakAnkle, peakKnee, peak; double stepped = -10; bool missed; int side, run;
    readonly List<Step> waiting = []; readonly Queue<Step> news = new();
    // the upper body, for when the legs can't be seen
    readonly Beat beat = new(); readonly Stride stride = new(); double feetAt = -10, due, kneeAt = -10; float noseX, noseY, usual, raised; Vector2 nose; bool byBeat, odd;
    /// <summary>The legs are out of the picture: the lift of these steps is a guess, see <see cref="Livelier"/>.</summary>
    public const float Unseen = -1;

    /// <summary>All steps since the start.</summary>
    public int Count { get; private set; }
    /// <summary>Steps are being taken now, in turn.</summary>
    public bool Going => run > 0 && waiting.Count == 0;
    /// <summary>The length of the trunk in pixels: the measure for everything else, since it hardly changes with the camera or the legs.</summary>
    public float Trunk => height.Value;
    /// <summary>What was looked at: 2 the feet, 1 the knees, 0 the upper body alone, -1 nothing.</summary>
    public int Sees { get; private set; } = -1;
    /// <summary>One leg above the other just now, in trunk lengths: for drawing, and for testing.</summary>
    public float Legs { get; private set; }
    /// <summary>How much the body goes up and down with each step, in trunk lengths.</summary>
    public float Bounce { get; private set; }
    /// <summary>With the legs out of the picture: how much more, or less, the body moves than it did of late. Somebody who lifts the knees higher bobs and sways more.</summary>
    public float Livelier => usual > 0 && beat.Size > 0 ? Math.Clamp(beat.Size / usual, .7f, 2) : 1;
    /// <summary>Another way of going has another usual.</summary>
    public void Anew() => usual = 0;
    public bool TryStep(out Step s) => news.TryDequeue(out s);

    /// <summary>Steps a minute, falling by itself as soon as the next step is late.</summary>
    public float Rate(double now)
    {
        if (!Going || kept == 0) return 0;
        var mean = Mean;
        var since = (float)(now - lastStep);
        return since > Math.Max(.4f, mean * 1.55f) ? 0 : 60 / Math.Max(mean, since * .9f);
    }
    float Mean { get { float sum = 0; for (var i = 0; i < kept; i++) sum += gaps[i]; return sum / Math.Max(kept, 1); } }
    readonly float[] gaps = new float[4]; int kept, next;

    public void See(in Skeleton s)
    {
        var dt = double.IsNaN(last) ? 0 : (float)(s.Time - last); last = s.Time;
        if (dt < 0 || dt > 1) { Forget(); dt = 0; }
        if (!double.IsNaN(lastStep) && s.Time - lastStep > Longest) Forget();
        if (!s.Has(Joint.ShoulderL, Joint.ShoulderR) || !s.Has(Joint.HipL, Joint.HipR)) { Sees = -1; return; }
        var trunk = (s.Shoulders - s.Hips).Length(); if (trunk < 8) { Sees = -1; return; }
        // bending over shortens the trunk in the picture: the longest of late is the true one
        height.Rate = trunk > height.Value ? .3f : 4; var t = height.Step(trunk, dt);
        Swing(s, dt, t);
        if (s.Has(Joint.Nose)) nose = s.Point(Joint.Nose) - s.Shoulders; stride.See(s.Time, s.Shoulders, nose, (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length());
        // bent over, lying or on all fours: whatever the legs do then, it is not running
        if (s.Hips.Y - s.Shoulders.Y < .72f * t) { Sees = -1; return; }
        bool feet = s.Has(Joint.AnkleL, Joint.AnkleR), knees = s.Has(Joint.KneeL, Joint.KneeR);
        Sees = feet ? 2 : knees ? 1 : 0; if (feet) feetAt = s.Time;
        Upper(s, t);
        // feet in the picture are believed, also when they stand still; knees alone as long as they keep up with the upper body
        var hidden = s.Time - feetAt > .7; period = Sees == 1 ? beat.Period : Hidden; var beats = hidden && period > 0 && (byBeat || !Going || Mean > 1.3f * period || s.Time - lastStep > .9);
        if (beats) ByBeat(s.Time, dt);
        else if (byBeat) { byBeat = false; Forget(); }
        if (Sees > 0 && !beats)
        {
            Untangle(s, t, dt);
            // y grows downwards: positive is the left leg up
            var knee = knees ? (legs.KneeR.Y - legs.KneeL.Y) / t : 0;
            var ankle = feet ? (legs.AnkleR.Y - legs.AnkleL.Y) / t : 0;
            ByLegs(s.Time, dt, feet ? Pick(ankle, knee) : knee * 1.5f, ankle, knee, feet);
        }
    }

    /// <summary>
    /// With a knee high in front of the camera the tracker takes the left leg for the right one for a picture or two. Legs don't jump across, so whichever naming moves them less is the right one.
    /// Once both feet are down again the tracker is believed again.
    /// </summary>
    void Untangle(in Skeleton s, float t, float dt)
    {
        var raw = new Legpair(s.Point(Joint.KneeL), s.Point(Joint.KneeR), s.Point(Joint.AnkleL), s.Point(Joint.AnkleR)); var turned = new Legpair(raw.KneeR, raw.KneeL, raw.AnkleR, raw.AnkleL);
        float stay = raw.From(legs), swap = turned.From(legs); var level = MathF.Abs(raw.AnkleL.Y - raw.AnkleR.Y) < .06f * t && MathF.Abs(raw.KneeL.Y - raw.KneeR.Y) < .06f * t;
        legs = dt is > 0 and < .15f && !level && stay > .5f * t && swap < stay * .55f ? turned : raw;
    }
    readonly record struct Legpair(Vector2 KneeL, Vector2 KneeR, Vector2 AnkleL, Vector2 AnkleR)
    {
        public float From(Legpair o) => (KneeL - o.KneeL).Length() + (KneeR - o.KneeR).Length() + (AnkleL - o.AnkleL).Length() + (AnkleR - o.AnkleR).Length();
    }
    Legpair legs;

    // a foot lifted behind the body hardly moves the knee, and a knee lifted to the camera hides its foot: the clearer of the two speaks, unless they disagree
    static float Pick(float ankle, float knee) => MathF.Abs(ankle) < Clear && MathF.Abs(knee) < Clear ? (ankle + knee) / 2 : ankle * knee < 0 && MathF.Abs(knee) > .1f ? (ankle + knee) / 2 : MathF.Abs(ankle) > MathF.Abs(knee) ? ankle : knee;

    void ByLegs(double time, float dt, float d, float ankle, float knee, bool feet)
    {
        // one picture out of line is the tracker's slip
        (older, old, d) = (old, d, Math.Max(Math.Min(old, d), Math.Min(Math.Max(old, d), older)));
        // a camera that stands crooked, or one foot in front of the other, makes one side look higher all the time
        var middle = slow.Step(Math.Clamp(d, -.3f, .3f), dt); if (strong > .4f) middle = 0; // next to a clear lift it doesn't matter
        d -= Math.Clamp(middle, -.15f, .15f); Legs = d;
        strong *= MathF.Exp(-dt / 1.5f);
        var need = Math.Clamp(strong * .38f, least, .2f);
        var now = d > need ? 1 : d < -need ? -1 : 0;
        // both feet down for a tenth of a second ends a lift: when the tracker calls both legs left, the next one still counts
        if (Math.Abs(d) < need * .5f) down += dt; else if (now == 0 || now != side) down = 0;
        if (now != 0 && now == side && down >= .1f && strong >= Clear && time - lastStep > .24) side = 0;
        if (now != 0) down = 0;
        if (now == side || now == 0)
        {
            if (side != 0 && Math.Sign(d) == side) { peak = Math.Max(peak, Math.Abs(d)); peakAnkle = Math.Max(peakAnkle, Math.Abs(ankle)); peakKnee = Math.Max(peakKnee, Math.Abs(knee)); }
            return;
        }
        if (!double.IsNaN(lastStep) && time - lastStep < Shortest) return;
        strong = Math.Max(strong, Math.Max(peak, Math.Abs(d))); 
        // the thigh is about .85 of the trunk long, so a level thigh lifts the knee by that
        var lift = Math.Clamp(Math.Max(peakKnee / .8f, feet ? peakAnkle / 1.15f : 0), 0, 1);
        side = now; peak = Math.Abs(d); peakAnkle = Math.Abs(ankle); peakKnee = Math.Abs(knee);
        Took(time, now > 0, lift);
    }

    void Swing(in Skeleton s, float dt, float t)
    {
        var y = -(s.Shoulders.Y + s.Hips.Y) / 2 / t;
        var off = Math.Abs(low.Step(y, dt) - noiseMiddle.Step(y, dt));
        Bounce = noise.Step(off * MathF.PI, dt); // mean height of a wave to its whole height, about
    }
    readonly Smooth noiseMiddle = new(.5f);

    /// <summary>Seconds a step as head and shoulders show it, 0 for no steps. The net is sooner and surer; slow marching with a clear beat it only half believes, and there the beat decides. Where both say about the same, the beat has it more exactly. Knees that show know more than the net, so then only the slower beat may step in.</summary>
    float Hidden => stride.Period > 0 ? beat.Period > 0 && MathF.Abs(beat.Period / stride.Period - 1) < .3f ? beat.Period : stride.Period : beat.Period > 0 && (stride.Sure > stride.Start * .4f || beat.Clear > beat.Start * 1.35f) ? beat.Period : 0;
    float period;

    /// <summary>What the upper body does, kept up all the time so that nothing has to begin anew when the feet leave the picture.</summary>
    void Upper(in Skeleton s, float t)
    {
        var body = s.Shoulders;
        if (s.Has(Joint.Nose)) { var n = s.Point(Joint.Nose) - body; (noseX, noseY) = (n.X / t, n.Y / t); }
        // the head moves with the shoulders, and is a third of what is looked at; turned away it stays where it was on them
        beat.See(s.Time, -body.Y / t - noseY / 3, body.X / t + noseX / 3);
        // a knee that comes up into the picture says how high it is; the thigh is about .85 of the trunk
        for (var j = Joint.KneeL; j <= Joint.KneeR; j++) if (s.Has(j)) { var up = 1 - (s[j].Y - s.Hips.Y) / (.85f * t); if (up > raised || s.Time - kneeAt > .8) (raised, kneeAt) = (Math.Clamp(up, 0, 1), s.Time); }
    }

    void ByBeat(double time, float dt)
    {
        usual = usual <= 0 ? beat.Size : usual + (beat.Size - usual) * (1 - MathF.Exp(-dt / 25));
        // the steps were there before it was sure: two of them
        if (!byBeat) { due = double.IsNaN(lastStep) || waiting.Count > 0 ? Math.Max(time - period, stepped + period) : Math.Max(lastStep, time - 3 * period) + period; Forget(); byBeat = true; }
        due = Math.Max(due, time - 3 * period);
        for (; due <= time; due += period)
        {
            var gap = double.IsNaN(lastStep) ? 0 : (float)(due - lastStep); lastStep = due; run++; if (gap > 0) { gaps[next] = period; next = (next + 1) % gaps.Length; kept = Math.Min(kept + 1, gaps.Length); }
            news.Enqueue(new(due, odd = !odd, due - kneeAt < .8 && raised > .3f ? raised : Unseen, gap)); Count++; stepped = due;
        }
    }
    void Took(double time, bool left, float lift)
    {
        var gap = double.IsNaN(lastStep) ? 0 : (float)(time - lastStep); lastStep = time;
        var s = new Step(time, left, lift, gap);
        run++;
        // shifting the weight once is no step: the first ones count when the third comes, and for a shuffle when the beat is even. Whoever is under way may miss one beat
        var off = gap > 0 && strong < Clear && (gap > .85f || kept > 1 && Math.Abs(gap + gaps[(next + 3) % 4] - 2 * Mean) > (gap > .5f ? .25f : .4f) * Mean);
        if (off && (waiting.Count > 0 || run < 3 || missed)) { waiting.Clear(); run = 1; kept = next = 0; }
        missed = off;
        // holding a leg up and changing it now and then has no beat either
        if (waiting.Count > 0 && (gap > 1 || waiting[^1].Gap > 0 && Math.Max(gap, waiting[^1].Gap) > 2.2f * Math.Min(gap, waiting[^1].Gap))) { waiting.Clear(); run = 1; kept = next = 0; }
        if (gap > 0) { gaps[next] = gap; next = (next + 1) % gaps.Length; kept = Math.Min(kept + 1, gaps.Length); }
        if (run > 1 && waiting.Count == 0) { news.Enqueue(s); Count++; stepped = time; return; }
        waiting.Add(s);
        // or, after a stumble, sooner than at the start
        if (waiting.Count < (strong >= Clear ? 3 : time - stepped < 5 ? 4 : 7)) return; stepped = time;
        foreach (var w in waiting) news.Enqueue(w); Count += waiting.Count; waiting.Clear();
    }

    /// <summary>Standing again.</summary>
    public void Forget() { run = 0; kept = 0; next = 0; waiting.Clear(); lastStep = double.NaN; side = 0; peak = peakAnkle = peakKnee = 0; strong = 0; slow.Reset(); }
}

/// <summary>Follows a value within about <see cref="Rate"/> seconds, whatever the time between two pictures.</summary>
public sealed class Smooth(float rate)
{
    public float Rate = rate; bool has;
    public float Value { get; private set; }
    public float Step(float v, float dt) { if (!float.IsFinite(v)) return Value; if (!has) { has = true; return Value = v; } return Value += (v - Value) * (1 - MathF.Exp(-dt / Rate)); }
    public void Reset(float? to = null) { has = to != null; Value = to ?? 0; }
}
