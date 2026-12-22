using Rider.Bike.Training;

namespace Rider.Bike.Company;

/// <summary>Wind shadow. One rule for everybody, whether a player, a pace partner or a cart.</summary>
public static class Draft
{
    /// <param name="ahead">Metres from my front wheel to their back wheel; below 0 they are beside or behind me.</param>
    /// <param name="aside">Metres to the side.</param>
    /// <returns>0 to 1, for <see cref="BikeAsk.Draft"/>. Full up to a metre and a half behind, gone at twelve.</returns>
    public static float Behind(float ahead, float aside)
    {
        if (ahead is <= 0 or >= 12) return 0;
        var near = ahead <= 1.5f ? 1 : 1 - (ahead - 1.5f) / 10.5f;
        return near * near * Math.Clamp(1.4f - MathF.Abs(aside), 0, 1);
    }
    /// <summary>In a group the shadows add up, but never to more than one and a third: inside a bunch it is quieter than behind one wheel.</summary>
    public static float Together(ReadOnlySpan<float> shadows) { float most = 0, all = 0; foreach (var s in shadows) { most = Math.Max(most, s); all += s; } return most > 0 ? Math.Min(1, most * .85f + Math.Min(all - most, 1) * .3f) : 0; }
}

/// <summary>
/// Somebody made up who rides along at an even effort: a pace partner, a quest companion, a rival. Pushes more uphill and less downhill, as people do,
/// and waits a little for whoever rides with them and falls behind.
/// </summary>
public sealed class PaceRider(string name, float wattsPerKilogram, float kilograms = 70)
{
    public string Name => name;
    public float Speed { get; private set; }
    public double Distance { get; set; }
    public float Watts { get; private set; }
    /// <summary>How far behind their friend may be before they ease; 0 waits for nobody.</summary>
    public float WaitsFor = 25;

    /// <summary>A partner at this share of the rider's own one-hour power, who is just as fast on the flat.</summary>
    public static PaceRider For(string name, float effort, RiderProfile rider) => new(name, effort * rider.FtpInUse / rider.Kilograms, rider.Kilograms);

    /// <param name="friend">Metres along the route of who they ride with, NaN alone.</param>
    public void Step(float dt, in BikeAsk road, double friend = double.NaN)
    {
        var slope = RideModel.Clean(road.Slope, -.3f, .3f);
        var push = Math.Clamp(1 + slope * (slope > 0 ? 4 : 8), .25f, 1.3f);
        var gap = double.IsNaN(friend) ? 0 : (float)(Distance - friend);
        if (WaitsFor > 0 && gap > WaitsFor * .4f) push *= Math.Clamp(1 - (gap - WaitsFor * .4f) / WaitsFor, .2f, 1);
        Watts = wattsPerKilogram * kilograms * push;
        Speed = RideModel.Step(Speed, dt, Watts, kilograms + 9, road); Distance += Speed * dt;
    }
}

/// <summary>An earlier ride over the same road, ridden again: where was I then?</summary>
public sealed class Ghost
{
    readonly (float time, float metres)[] way;
    public Ghost(IEnumerable<(float time, float metres)> way) { this.way = [.. way]; if (this.way.Length < 2) throw new ArgumentException("too short for a ghost"); }
    public static Ghost? From(RideLog log, double fromMetres, double toMetres)
    {
        var s = log.Samples.Where(x => x.Distance >= fromMetres && x.Distance <= toMetres).ToArray();
        return s.Length < 2 ? null : new(s.Select((x, i) => ((float)i, (float)(x.Distance - s[0].Distance)))); // pauses are left out
    }
    public float Seconds => way[^1].time - way[0].time;
    public float Metres => way[^1].metres;
    public float At(float seconds) => Look(seconds, true);
    /// <summary>Seconds I am ahead (above 0) or behind at this point of the way.</summary>
    public float Lead(float mySeconds, float myMetres) => Look(Math.Min(myMetres, Metres), false) - mySeconds;
    float Look(float v, bool byTime)
    {
        int lo = 0, hi = way.Length - 1; float K(int i) => byTime ? way[i].time : way[i].metres; float V(int i) => byTime ? way[i].metres : way[i].time;
        if (v <= K(0)) return V(0); if (v >= K(hi)) return V(hi);
        while (hi - lo > 1) { var m = (lo + hi) / 2; if (K(m) <= v) lo = m; else hi = m; }
        var d = K(hi) - K(lo); return d <= 0 ? V(lo) : V(lo) + (V(hi) - V(lo)) * (v - K(lo)) / d;
    }
}

/// <summary>A ride where strong and weak friends stay together: whoever is off the front gains less, whoever is off the back is carried, and everybody still has to pedal.</summary>
public static class KeepTogether
{
    /// <param name="mine">Metres along the route.</param><param name="middle">The middle of the group.</param>
    /// <returns>What to multiply this rider's power with for speed. Work, experience and records always use the true power.</returns>
    public static float Share(double mine, double middle, bool pedalling)
    {
        if (!pedalling) return 1;
        var gap = (float)(middle - mine); // above 0: behind
        return gap >= 0 ? 1 + Math.Clamp((gap - 4) / 30, 0, 1) * 1.5f : 1 - Math.Clamp((-gap - 6) / 25, 0, 1) * .7f;
    }
}
