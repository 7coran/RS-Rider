namespace Rider.Bike.Training;

/// <summary>Outings added up. <paramref name="Count"/> is how many had this way of moving in them.</summary>
public readonly record struct Total(int Count, long Seconds, double Metres, double Climbed, double Kilojoules)
{
    public static Total Of(IEnumerable<Outing> all, Way way)
    {
        int n = 0; long s = 0; double m = 0, c = 0, k = 0;
        foreach (var o in all) if (o[way] is { } l) { n++; s += l.Seconds; m += l.Metres; c += l.Climbed; if (way == Way.Bike) k += o.Power?.Kilojoules ?? 0; }
        return new(n, s, m, c, k);
    }
}
/// <summary>A week from Monday, or a month. <paramref name="Ftp"/> is the last one-hour power that was the rider's own by its end, 0 when there was none yet.</summary>
public readonly record struct Span(DateTime From, Total Sum, float Ftp);

/// <summary>The questions a rider asks, answered from all outings. Days are those of the rider's own clock.</summary>
public static class Statistics
{
    public static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    public static DateTime First(DateTime d) => new(d.Year, d.Month, 1);

    /// <summary>The last <paramref name="count"/> weeks or months, the running one last.</summary>
    public static Span[] Spans(IReadOnlyList<Outing> all, Way way, DateTime today, bool months, int count)
    {
        var spans = new Span[count]; var last = months ? First(today) : Monday(today);
        for (int i = 0; i < count; i++)
        {
            var from = months ? last.AddMonths(i - count + 1) : last.AddDays(7 * (i - count + 1)); var to = months ? from.AddMonths(1) : from.AddDays(7);
            spans[i] = new(from, Total.Of(all.Where(o => o.Day >= from && o.Day < to), way), all.LastOrDefault(o => o.Day < to && o.Power is { Known: true })?.Power!.Ftp ?? 0);
        }
        return spans;
    }

    /// <summary>This week or month so far, and the one before up to the same day of it, so that a Tuesday isn't held against a whole week.</summary>
    public static (Total Now, Total Before) SoFar(IReadOnlyList<Outing> all, Way way, DateTime today, bool months)
    {
        var from = months ? First(today) : Monday(today); var was = months ? from.AddMonths(-1) : from.AddDays(-7); int days = (today.Date - from).Days; var end = was.AddDays(days + 1); if (months && end > from) end = from;
        return (Total.Of(all.Where(o => o.Day >= from && o.Day <= today.Date), way), Total.Of(all.Where(o => o.Day >= was && o.Day < end), way));
    }

    /// <summary>The outing before this one with the same way of moving, long enough to be held against it.</summary>
    public static Outing? Before(IReadOnlyList<Outing> all, Outing o) => all.LastOrDefault(b => b.Start < o.Start && b.Chief == o.Chief && b.Main.Seconds >= 300);

    /// <summary>The best mean watts over one of <see cref="Records.Spans"/>, and the day it was ridden.</summary>
    public static (float Watts, DateTime Day) Best(IEnumerable<Outing> all, int span) { var best = (0f, default(DateTime)); foreach (var o in all) if (o.Power is { Estimated: false } p && p.Bests[span] > best.Item1) best = (p.Bests[span], o.Day); return best; }

    /// <summary>What the last six weeks could hold against the six before, as a share: 0.04 is four percent more. The mean of five and twenty minutes, or null when one of the four is missing.</summary>
    public static float? Fitter(IReadOnlyList<Outing> all, DateTime today)
    {
        float sum = 0; var now = today.Date.AddDays(-41); var then = now.AddDays(-42);
        foreach (int seconds in new[] { 300, 1200 })
        {
            int k = Array.IndexOf(Records.Spans, seconds); float a = Best(all.Where(o => o.Day >= now), k).Watts, b = Best(all.Where(o => o.Day >= then && o.Day < now), k).Watts; if (a <= 0 || b <= 0) return null; sum += a / b - 1;
        }
        return sum / 2;
    }

    public static Outing? Longest(IEnumerable<Outing> all, Way way, Func<Went, double> by) => all.Where(o => o[way] is { } l && by(l) > 0).MaxBy(o => by(o[way]!));
    /// <summary>The Monday of the week with the most of something.</summary>
    public static (DateTime Week, double Much) BestWeek(IEnumerable<Outing> all, Way way, Func<Went, double> by) => all.Where(o => o[way] != null).GroupBy(o => Monday(o.Day)).Select(g => (g.Key, g.Sum(o => by(o[way]!)))).DefaultIfEmpty().MaxBy(g => g.Item2);

    /// <summary>Form in plain words: how it is, and what follows from it for today.</summary>
    public static (string Is, string So) Words(Form f, int rides) => rides < 4 ? ("Getting to know you", "After a few more rides this says how rested you are.")
        : f.Freshness < -20 ? ("Tired", "You did a lot this week. An easy ride or a day off does more for you now.") : f.Freshness < -8 ? ("Training hard", "Tired in the good way. This is how legs get stronger.")
        : f.Freshness <= 8 ? ("In balance", "You ride about as much as you are used to.") : f.Built < 8 ? ("Rested", "Hardly any riding lately. Any ride builds you up.") : ("Fresh", "Well rested. A good day for a hard ride or a best time.");
}
