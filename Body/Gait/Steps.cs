using System.Numerics;

namespace Rider.Body.Gait;

/// <summary>One foot came down and the other went up.</summary>
/// <param name="Lift">How high the leg was lifted: 0 the foot barely left the floor, 1 the thigh was level. <see cref="Steps.Unseen"/> when no leg shows.</param>
/// <param name="Gap">Seconds since the step before, 0 for the first.</param>
public readonly record struct Step(double Time, bool Left, float Lift, float Gap);

/// <summary>
/// Counts steps: by ankles and knees, or knees alone when the feet are out of the picture (<see cref="Tread"/>), and by head and shoulders (<see cref="Stride"/>, helped by <see cref="Beat"/>) when no leg shows.
/// </summary>
public sealed class Steps
{
    /// <summary>How easily something counts as a step, see <see cref="Feel.Steps"/>.</summary>
    public int Easily { set { strict = value == 0 ? .1f : 0; tread.Start = value switch { 0 => .9f, 2 => .5f, _ => .75f }; (beat.Start, beat.Stay, beat.Least) = value switch { 0 => (1.25f, .75f, .014f), 2 => (.8f, .4f, .007f), _ => (1, .5f, .009f) }; stride.Start = value switch { 0 => .75f, 2 => .4f, _ => .55f }; } }
    /// <summary>Longer without a step and the run is over.</summary>
    public const float Longest = 1.1f;

    readonly Smooth height = new(1.5f), noise = new(1.0f), low = new(.10f);
    double last = double.NaN, lastStep = double.NaN; float peakAnkle, peakKnee; double stepped = -10; int run;
    readonly Queue<Step> news = new();
    // the upper body, for when the legs can't be seen
    readonly Beat beat = new(); readonly Stride stride = new(); double feetAt = -10, due, kneeAt = -10; float noseX, noseY, usual, raised; Vector2 nose; bool byBeat, odd;
    /// <summary>The legs are out of the picture: the lift of these steps is a guess, see <see cref="Livelier"/>.</summary>
    public const float Unseen = -1;

    /// <summary>All steps since the start.</summary>
    public int Count { get; private set; }
    /// <summary>Steps are being taken now, in turn.</summary>
    public bool Going => run > 0;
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
        tread.See(s, t);
        // legs in the picture are believed, also when they stand still
        var hidden = s.Time - feetAt > .7; period = Hidden; var beats = Sees == 0 && hidden && period > 0 && (byBeat || !Going || Mean > 1.3f * period || s.Time - lastStep > .9);
        // a squat, a bow, a touch of the floor: without the legs they look like steps
        if (tall.Bends(s.Time, (s.Shoulders.Y + s.Point(Joint.Nose).Y) / 2 / t, dt)) beats = false;
        if (beats) ByBeat(s.Time, dt);
        else if (byBeat) { byBeat = false; Forget(); }
        if (Sees > 0 && !beats) ByTread(s, t);
    }

    readonly Tread tread = new(); readonly Tall tall = new();
    /// <summary>For whoever wants it strict: a leg that came up less, in trunk lengths, took no step.</summary>
    float strict;

    /// <summary>What <see cref="Tread"/> makes of the legs: it says when a step is taken, and how high the leg came is measured here.</summary>
    void ByTread(in Skeleton s, float t)
    {
        bool feet = s.Has(Joint.AnkleL, Joint.AnkleR), knees = s.Has(Joint.KneeL, Joint.KneeR); var knee = knees ? MathF.Abs(s.Point(Joint.KneeR).Y - s.Point(Joint.KneeL).Y) / t : 0; var ankle = feet ? MathF.Abs(s.Point(Joint.AnkleR).Y - s.Point(Joint.AnkleL).Y) / t : 0;
        peakAnkle = Math.Max(peakAnkle, ankle); peakKnee = Math.Max(peakKnee, knee); Legs = knees ? (s.Point(Joint.KneeR).Y - s.Point(Joint.KneeL).Y) / t : 0; if (tread.Period == 0) { if (Going) Forget(); return; }
        var lift = Math.Clamp(Math.Max(peakKnee / .8f, feet ? peakAnkle / 1.15f : 0), 0, 1);
        for (var i = tread.Taken; i > 0; i--)
        {
            if (Math.Max(peakAnkle, peakKnee) < strict) { peakAnkle = peakKnee = 0; if (Going && s.Time - lastStep > .9) Forget(); break; }
            var when = tread.When - (i - 1) * tread.Period; if (when <= lastStep) continue; if (lastStep < 0) lastStep = double.NaN; var gap = double.IsNaN(lastStep) ? 0 : (float)(when - lastStep); lastStep = when; run++; gaps[next] = gap > .6f * tread.Period && gap < 1.5f * tread.Period ? (gap + tread.Period) / 2 : tread.Period; next = (next + 1) % gaps.Length; kept = Math.Min(kept + 1, gaps.Length);
            news.Enqueue(new(when, tread.Left == (i % 2 == 1), lift, gap)); Count++; stepped = when; peakAnkle = ankle; peakKnee = knee;
        }
    }

    void Swing(in Skeleton s, float dt, float t)
    {
        var y = -(s.Shoulders.Y + s.Hips.Y) / 2 / t;
        var off = Math.Abs(low.Step(y, dt) - noiseMiddle.Step(y, dt));
        Bounce = noise.Step(off * MathF.PI, dt); // mean height of a wave to its whole height, about
    }
    readonly Smooth noiseMiddle = new(.5f);

    /// <summary>Seconds a step as head and shoulders show it, 0 for no steps. The net is sooner and surer; slow marching with a clear beat it only half believes, and there the beat decides. Where both say about the same, the beat has it more exactly. </summary>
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
        if (!byBeat) { due = double.IsNaN(lastStep) ? Math.Max(time - period, stepped + period) : Math.Max(lastStep, time - 3 * period) + period; Forget(); byBeat = true; }
        due = Math.Max(due, time - 3 * period);
        for (; due <= time; due += period)
        {
            var gap = double.IsNaN(lastStep) ? 0 : (float)(due - lastStep); lastStep = due; run++; if (gap > 0) { gaps[next] = period; next = (next + 1) % gaps.Length; kept = Math.Min(kept + 1, gaps.Length); }
            news.Enqueue(new(due, odd = !odd, due - kneeAt < .8 && raised > .3f ? raised : Unseen, gap)); Count++; stepped = due;
        }
    }
    /// <summary>Standing again.</summary>
    public void Forget() { run = 0; kept = 0; next = 0; lastStep = double.NaN; peakAnkle = peakKnee = 0; }
}

/// <summary>Whether head and shoulders went up or down in the last second by more than any step takes them.</summary>
sealed class Tall
{
    /// <summary>In trunk lengths, about 35 cm. High knees bounce by up to half of that.</summary>
    const float Most = .7f;
    readonly float[] past = new float[36]; readonly Smooth height = new(.08f); int at; double next, until = -10;
    public bool Bends(double time, float y, float dt)
    {
        y = height.Step(y, dt); if (time < next - 1) next = until = -10; if (time < next) return time < until; next = time + 1 / 30.0; if (at == 0) Array.Fill(past, y);
        past[at++ % past.Length] = y; float a = y, b = y; foreach (var v in past) (a, b) = (MathF.Min(a, v), MathF.Max(b, v)); if (b - a > Most) until = time + .3; return time < until;
    }
}

/// <summary>Follows a value within about <see cref="Rate"/> seconds, whatever the time between two pictures.</summary>
public sealed class Smooth(float rate)
{
    public float Rate = rate; bool has;
    public float Value { get; private set; }
    public float Step(float v, float dt) { if (!float.IsFinite(v)) return Value; if (!has) { has = true; return Value = v; } return Value += (v - Value) * (1 - MathF.Exp(-dt / Rate)); }
    public void Reset(float? to = null) { has = to != null; Value = to ?? 0; }
}
