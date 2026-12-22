namespace Rider.Rules;

/// <summary>Somebody is after the rider, or runs from them. Decided by effort against theirs, so a hill or strong legs make it no easier.</summary>
/// <param name="strength">What they ride at, as an effort.</param>
/// <param name="load">0 to 1, how full the bike is.</param>
/// <param name="lead">Metres more to begin with, for whoever knows how to leave.</param>
public sealed class Chase(float strength, float load, bool hunted = true, float lead = 0)
{
    /// <summary>Metres between the two.</summary>
    public float Gap = hunted ? 32 + lead : 28;
    public float Time;
    /// <summary>The effort at which the gap stays as it is.</summary>
    public float Against => strength + 0.08f * load;
    public const float Away = 65, Most = 75;
    /// <summary>Null while it goes on; then whether the rider had their way.</summary>
    public bool? Won { get; private set; }

    public void Step(in Pedal p, float worth)
    {
        if (Won != null) return;
        Time += Ride.Dt;
        float mine = (worth - Ride.Worth(Against)) * 9 * Ride.Dt;
        Gap += hunted ? mine : -mine;
        // they tire as well: nobody has to sprint for longer than this
        if (hunted) Won = Gap <= 1.5f ? false : Gap >= Away || Time >= Most ? true : null;
        else Won = Gap <= 1.5f ? true : Gap >= Away || Time >= Most ? false : null;
    }
}
