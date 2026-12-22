namespace Rider.Bike;

/// <summary>
/// What the legs are doing, in the words skills and fights are made of. Stepped by the rules with their own fixed step and nothing but <see cref="BikeNow"/>,
/// so the same ride always gives the same feats.
/// </summary>
public sealed class Feats
{
    const int Kept = 200; // ten seconds of twentieths
    readonly float[] efforts = new float[Kept]; int filled, at; float carry, fast, top, cadenceKept, spinFrom, spinFor, wasCadence;

    /// <summary>Seconds without pedalling while the bike is connected. 0 while pedalling.</summary>
    public float CoastingFor { get; private set; }
    /// <summary>Seconds of a sprint: at least one and a half times one-hour power.</summary>
    public float SprintFor { get; private set; }
    /// <summary>The highest effort of this sprint, or of the last one until the next starts.</summary>
    public float SprintTop => top;
    /// <summary>Seconds of turning a heavy gear slowly: 40 to 65 turns a minute at three quarters of one-hour power or more.</summary>
    public float GrindFor { get; private set; }
    /// <summary>Seconds the cadence stayed within four turns of its own middle.</summary>
    public float EvenCadenceFor { get; private set; }
    /// <summary>How far effort strays over the last ten seconds, as a share of itself: below .05 is very steady. 1 until there is enough to tell.</summary>
    public float Stray { get; private set; } = 1;
    /// <summary>True for the one step in which cadence has gone up by 20 within four seconds.</summary>
    public bool SpunUp { get; private set; }
    /// <summary>Kilojoules since <see cref="Reset"/>.</summary>
    public float Work { get; private set; }

    public void Reset() { filled = at = 0; carry = fast = top = cadenceKept = spinFor = wasCadence = 0; CoastingFor = SprintFor = GrindFor = EvenCadenceFor = Work = 0; Stray = 1; SpunUp = false; }

    public void Step(float dt, in BikeNow b)
    {
        SpunUp = false;
        if (!(dt > 0)) return;
        Work += b.Watts * dt / 1000;
        // whichever falls first, cadence or power, shows that the legs stopped
        var usual = fast; fast += (b.Push - fast) * Math.Min(1, dt / 2);
        var still = b.Connected && (!b.Pedalling || b.Push < .06f || usual > .3f && b.Push < usual * .2f);
        CoastingFor = still ? CoastingFor + dt : 0;
        if (b.Push >= 1.5f) { if (SprintFor == 0) top = 0; SprintFor += dt; top = Math.Max(top, b.Push); } else SprintFor = 0;
        GrindFor = b.Push >= .75f && b.Cadence is >= 40 and <= 65 ? GrindFor + dt : 0;

        if (b.Cadence < 30) { EvenCadenceFor = 0; cadenceKept = 0; }
        else if (cadenceKept == 0 || MathF.Abs(b.Cadence - cadenceKept) > 4) { cadenceKept = b.Cadence; EvenCadenceFor = 0; }
        else { cadenceKept += (b.Cadence - cadenceKept) * Math.Min(1, dt / 10); EvenCadenceFor += dt; }

        if (spinFor <= 0 || b.Cadence < spinFrom) { spinFrom = b.Cadence; spinFor = 4; } else spinFor -= dt;
        if (wasCadence < spinFrom + 20 && b.Cadence >= spinFrom + 20 && spinFrom > 30) { SpunUp = true; spinFor = 0; }
        wasCadence = b.Cadence;

        for (carry += dt; carry >= .05f - 1e-5f; carry -= .05f) { efforts[at] = b.Push; at = (at + 1) % Kept; filled = Math.Min(filled + 1, Kept); }
        if (filled < Kept) { Stray = 1; return; }
        double sum = 0, square = 0; foreach (var e in efforts) { sum += e; square += e * e; }
        var mean = sum / Kept; Stray = mean < .1 ? 1 : (float)Math.Min(1, Math.Sqrt(Math.Max(0, square / Kept - mean * mean)) / mean);
    }
}

/// <summary>How long something has been held between two marks, for "hold it here" tasks. Short slips are forgiven, because legs and sensors are never perfect.</summary>
/// <param name="Low">From here…</param><param name="High">…to here.</param><param name="Grace">Seconds outside that do not count.</param>
public struct Held(float Low, float High, float Grace = 1.5f)
{
    float slip;
    public float For { get; private set; }
    public readonly bool Inside => slip == 0 && For > 0;
    public void Step(float dt, float value)
    {
        if (value >= Low && value <= High) { For += dt; slip = 0; }
        else if ((slip += dt) > Grace) For = 0;
    }
}
