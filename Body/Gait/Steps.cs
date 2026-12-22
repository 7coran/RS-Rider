namespace Rider.Body.Gait;

/// <summary>One foot came down and the other went up.</summary>
/// <param name="Lift">How high the leg was lifted: 0 the foot barely left the floor, 1 the thigh was level.</param>
/// <param name="Gap">Seconds since the step before, 0 for the first.</param>
public readonly record struct Step(double Time, bool Left, float Lift, float Gap);

/// <summary>
/// Counts steps from how far one leg is lifted above the other. Only legs that take turns count, so waving arms, bending, squats, jumping jacks and swaying are not steps.
/// Works by ankles and knees, by knees alone when the feet are out of the picture, and by the bounce of head, shoulders and hips together when both are.
/// </summary>
public sealed class Steps
{
    /// <summary>Feet closer together in height than this are standing. In lengths of the trunk: about two centimetres, twice what the tracker wavers by.</summary>
    public const float Least = .038f;
    /// <summary>From here on one leg is clearly up. Below, a shuffle: it counts too, but only once it has kept an even beat for a while.</summary>
    public const float Clear = .085f;
    /// <summary>Nobody steps faster than this.</summary>
    const float Shortest = .17f;
    /// <summary>Longer without a step and the run is over.</summary>
    public const float Longest = 1.3f;

    readonly Smooth height = new(1.5f), noise = new(1.0f), slow = new(.55f), low = new(.10f);
    double last = double.NaN, lastStep = double.NaN; float strong, peakAnkle, peakKnee, peak; int side, run; bool hot;
    readonly List<Step> waiting = []; readonly Queue<Step> news = new();
    // the bounce, for when the legs can't be seen
    float beforeA, beforeB, top, bottom; bool rising; int bounces;

    /// <summary>All steps since the start.</summary>
    public int Count { get; private set; }
    /// <summary>Steps are being taken now, in turn.</summary>
    public bool Going => run > 0 && waiting.Count == 0;
    /// <summary>The length of the trunk in pixels: the measure for everything else, since it hardly changes with the camera or the legs.</summary>
    public float Trunk => height.Value;
    /// <summary>What was looked at: 2 the feet, 1 the knees, 0 the bounce alone, -1 nothing.</summary>
    public int Sees { get; private set; } = -1;
    /// <summary>One leg above the other just now, in trunk lengths: for drawing, and for testing.</summary>
    public float Legs { get; private set; }
    /// <summary>How much the body goes up and down with each step, in trunk lengths.</summary>
    public float Bounce { get; private set; }
    public bool TryStep(out Step s) => news.TryDequeue(out s);

    /// <summary>Steps a minute, falling by itself as soon as the next step is late.</summary>
    public float Rate(double now)
    {
        if (!Going || kept == 0) return 0;
        float mean = 0; for (var i = 0; i < kept; i++) mean += gaps[i]; mean /= kept;
        var since = (float)(now - lastStep);
        return since > Math.Max(.4f, mean * 1.55f) ? 0 : 60 / Math.Max(mean, since * .9f);
    }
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
        bool feet = s.Has(Joint.AnkleL, Joint.AnkleR), knees = s.Has(Joint.KneeL, Joint.KneeR);
        Sees = feet ? 2 : knees ? 1 : 0;
        if (Sees == 0) { ByBounce(s); return; }
        // y grows downwards: positive is the left leg up
        var knee = knees ? (s[Joint.KneeR].Y - s[Joint.KneeL].Y) / t : 0;
        var ankle = feet ? (s[Joint.AnkleR].Y - s[Joint.AnkleL].Y) / t : 0;
        ByLegs(s.Time, dt, feet ? Pick(ankle, knee) : knee * 1.5f, ankle, knee, feet);
    }

    // a foot lifted behind the body hardly moves the knee, and a knee lifted to the camera hides its foot: the clearer of the two speaks, unless they disagree
    static float Pick(float ankle, float knee) => ankle * knee < 0 && MathF.Abs(knee) > .1f ? (ankle + knee) / 2 : MathF.Abs(ankle) > MathF.Abs(knee) ? ankle : knee;

    void ByLegs(double time, float dt, float d, float ankle, float knee, bool feet)
    {
        // a camera that stands crooked, or one foot in front of the other, makes one side look higher all the time
        var middle = slow.Step(d, dt); if (!hot) middle = 0;
        d -= Math.Clamp(middle, -.15f, .15f); Legs = d;
        strong *= MathF.Exp(-dt / 1.5f);
        var need = Math.Max(Least, strong * .38f);
        var now = d > need ? 1 : d < -need ? -1 : 0;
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

    /// <summary>Head, shoulders and hips go up and down together only when the feet push off. Arms move the shoulders a little and the hips not at all.</summary>
    void ByBounce(in Skeleton s)
    {
        var t = Trunk; var a = -s.Shoulders.Y / t; var b = -s.Hips.Y / t;
        float da = a - beforeA, db = b - beforeB; beforeA = a; beforeB = b;
        if (Math.Abs(da) > .3f || Math.Abs(db) > .3f) { bounces = 0; return; }
        var y = (a + b) / 2; const float need = .045f;
        if (rising) { if (y > top) { top = y; topB = b; } else if (y < top - need && topB - b > need * .5f) { rising = false; bottom = y; bottomB = b; } }
        else if (y < bottom) { bottom = y; bottomB = b; }
        else if (y > bottom + need && b - bottomB > need * .5f)
        {
            rising = true; top = y; topB = b;
            var gap = s.Time - lastStep; if (gap < .2) return;
            if (gap > .75) { run = 0; kept = 0; waiting.Clear(); } // slower than any jog: sitting down, squats, breathing
            Took(s.Time, ++bounces % 2 == 0, .25f);
        }
    }
    float topB, bottomB;

    void Took(double time, bool left, float lift)
    {
        var gap = double.IsNaN(lastStep) ? 0 : (float)(time - lastStep); lastStep = time;
        var s = new Step(time, left, lift, gap); hot = true;
        run++;
        // shifting the weight once is no step: the first ones count when the third comes, and for a shuffle when the beat is even
        if (waiting.Count > 0 && gap > 0 && strong < Clear && Sees > 0 && (gap > .5f || waiting[^1].Gap > 0 && Math.Abs(gap - waiting[^1].Gap) > .4f * waiting[^1].Gap)) { waiting.Clear(); run = 1; kept = 0; }
        if (gap > 0) { gaps[next] = gap; next = (next + 1) % gaps.Length; kept = Math.Min(kept + 1, gaps.Length); }
        if (run > 1 && waiting.Count == 0) { news.Enqueue(s); Count++; return; }
        waiting.Add(s);
        if (waiting.Count < (strong >= Clear || Sees == 0 ? 3 : 7)) return;
        foreach (var w in waiting) news.Enqueue(w); Count += waiting.Count; waiting.Clear();
    }

    /// <summary>Standing again.</summary>
    public void Forget() { run = 0; kept = 0; next = 0; waiting.Clear(); lastStep = double.NaN; side = 0; peak = peakAnkle = peakKnee = 0; strong = 0; hot = false; bounces = 0; slow.Reset(); }
}

/// <summary>Follows a value within about <see cref="Rate"/> seconds, whatever the time between two pictures.</summary>
public sealed class Smooth(float rate)
{
    public float Rate = rate; bool has;
    public float Value { get; private set; }
    public float Step(float v, float dt) { if (!float.IsFinite(v)) return Value; if (!has) { has = true; return Value = v; } return Value += (v - Value) * (1 - MathF.Exp(-dt / Rate)); }
    public void Reset(float? to = null) { has = to != null; Value = to ?? 0; }
}
