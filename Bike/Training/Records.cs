namespace Rider.Bike.Training;

/// <summary>A ride as it is kept for good: small enough for thousands.</summary>
public sealed record RideNote(DateTime Day, int Seconds, double Metres, float Climbed, float Watts, float Weighted, float Load, double Kilojoules, float Ftp, float[] Bests, string File = "");
/// <summary>How the last weeks left the rider: what they built, how tired they are, and the difference.</summary>
public readonly record struct Form(float Built, float Tired) { public float Freshness => Built - Tired; }
public readonly record struct NewBest(int Seconds, float Watts, float Before);

/// <summary>All rides and personal bests. Plain data: the game saves it with the character.</summary>
public sealed class Records
{
    public static readonly int[] Spans = [5, 15, 30, 60, 120, 300, 600, 1200, 1800, 3600];
    public List<RideNote> Rides { get; init; } = [];
    /// <summary>Fastest times over stretches of road and climbs, by the game's own names, in seconds.</summary>
    public Dictionary<string, float> Stretches { get; init; } = [];

    /// <summary>Keeps the ride and says which bests it broke. The first ride sets them all and is not told as ten records.</summary>
    public List<NewBest> Add(RideNote ride)
    {
        var news = new List<NewBest>(); var before = Best();
        for (var i = 0; i < Spans.Length; i++) if (before[i] > 0 && ride.Bests[i] > before[i] + .5f) news.Add(new(Spans[i], ride.Bests[i], before[i]));
        Rides.Add(ride); return news;
    }
    public static RideNote Note(RideLog log, string file = "") { var s = log.Sum(); return new(log.Start, s.Seconds, s.Metres, s.Climbed, s.Watts, s.Weighted, s.Load, s.Kilojoules, log.Ftp, log.Bests(), file); }

    /// <param name="since">Only rides from this day on.</param>
    public float[] Best(DateTime since = default) { var b = new float[Spans.Length]; foreach (var r in Rides) if (r.Day >= since) for (var i = 0; i < b.Length; i++) b[i] = Math.Max(b[i], r.Bests[i]); return b; }
    /// <returns>Seconds faster than before, 0 when it was no record, NaN the first time.</returns>
    public float Stretch(string name, float seconds)
    {
        if (!Stretches.TryGetValue(name, out var old)) { Stretches[name] = seconds; return float.NaN; }
        if (seconds >= old) return 0; Stretches[name] = seconds; return old - seconds;
    }

    /// <summary>What was built fades over six weeks, tiredness over one.</summary>
    public Form FormOn(DateTime day)
    {
        if (Rides.Count == 0) return default; float built = 0, tired = 0;
        var first = Outings.Here(Rides.Min(r => r.Day)).Date; if ((day.Date - first).TotalDays > 400) first = day.Date.AddDays(-400);
        var loads = Rides.GroupBy(r => Outings.Here(r.Day).Date).ToDictionary(g => g.Key, g => g.Sum(r => r.Load));
        for (var d = first; d <= day.Date; d = d.AddDays(1)) { var l = loads.GetValueOrDefault(d); built += (l - built) / 42; tired += (l - tired) / 7; }
        return new(built, tired);
    }
    /// <summary>Weeks in a row with a ride of at least twenty minutes, this week not yet needed. Counted in weeks, so that a rest day costs nothing.</summary>
    public int WeeksInARow(DateTime today)
    {
        static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
        var weeks = Rides.Where(r => r.Seconds >= 1200).Select(r => Monday(Outings.Here(r.Day))).ToHashSet(); var w = Monday(today); var n = weeks.Contains(w) ? 1 : 0;
        for (w = w.AddDays(-7); weeks.Contains(w); w = w.AddDays(-7)) n++;
        return n;
    }
}
