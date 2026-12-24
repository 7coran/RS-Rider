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
        var (from, was, end) = Windows(today, months);
        return (Total.Of(all.Where(o => o.Day >= from && o.Day <= today.Date), way), Total.Of(all.Where(o => o.Day >= was && o.Day < end), way));
    }

    /// <summary>The outing before this one with the same way of moving, long enough to be held against it.</summary>
    public static Outing? Before(IReadOnlyList<Outing> all, Outing o) => all.LastOrDefault(b => b.Start < o.Start && b.Chief == o.Chief && b.Main.Seconds >= 300);

    /// <summary>What outings of the same kind and about as long usually came to: the ten before this one, from two thirds to one and a half times its length. The speed only of those that were ridden alone or in a group like this one, 0 when there are fewer than two.</summary>
    public static (int Count, float Watts, double Speed) Similar(IReadOnlyList<Outing> all, Outing o)
    {
        int s = o.Main.Seconds; var like = all.Where(b => b.Start < o.Start && b.Chief == o.Chief && b.Main.Seconds >= Math.Max(300, s * 2 / 3) && b.Main.Seconds <= s * 1.5).TakeLast(10).ToArray(); if (like.Length == 0) return default;
        var watts = like.Where(b => b.Power is { Estimated: false, Watts: > 0 }).Select(b => b.Power!.Watts).ToArray(); var kin = like.Where(b => b.Grouped == o.Grouped).ToArray(); return (like.Length, watts.Length > 0 ? watts.Average() : 0, kin.Length < 2 ? 0 : kin.Average(b => b.Main.Metres / b.Main.Seconds));
    }

    /// <summary>Seconds of a usual week: the middle one of the last eight that had any, in whole quarters of an hour. An hour for whoever has none yet.</summary>
    public static int Usual(IReadOnlyList<Outing> all, Way way, DateTime today)
    {
        var weeks = Spans(all, way, today, false, 9).SkipLast(1).Select(s => s.Sum.Seconds).Where(s => s > 0).Order().ToArray(); return weeks.Length < 2 ? 3600 : (int)Math.Max(1800, Math.Ceiling(weeks[weeks.Length / 2] / 900.0) * 900);
    }

    /// <summary>The round number of metres last passed, the next one, and how many there are.</summary>
    public static (double Last, double Next, double Have) Milestone(double metres)
    {
        double last = 0; foreach (double k in Milestones()) { if (k * 1000 > metres) return (last, k * 1000, metres); last = k * 1000; } return (last, last, metres);
        static IEnumerable<double> Milestones() { for (double ten = 10; ten < 1e7; ten *= 10) { foreach (double k in new[] { 1, 1.5, 2, 3, 4, 5, 7.5 }) yield return ten * k; } }
    }

    /// <summary>Weeks one after another with twenty minutes or more in one of their outings: up to now, this week not yet needed, and the most there ever were.</summary>
    public static (int Now, int Most) Row(IReadOnlyList<Outing> all, DateTime today)
    {
        var weeks = all.Where(o => (o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0) >= 1200).Select(o => Monday(o.Day)).Distinct().Order().ToArray(); int most = 0, row = 0; DateTime last = default;
        foreach (var w in weeks) { row = (w - last).Days == 7 ? row + 1 : 1; most = Math.Max(most, row); last = w; } return (weeks.Length > 0 && (Monday(today) - last).Days <= 7 ? row : 0, most);
    }

    /// <summary>The largest number of days with at least as many kilometres each, and how many more days the next one needs.</summary>
    public static (int Days, int Missing) Eddington(IReadOnlyList<Outing> all, Way way)
    {
        var days = all.Where(o => o[way] != null).GroupBy(o => o.Day).Select(g => g.Sum(o => o[way]!.Metres) / 1000).ToArray(); int e = 0; while (days.Count(d => d >= e + 1) >= e + 1) e++; return (e, e + 1 - days.Count(d => d >= e + 1));
    }

    /// <summary>In which zone each point of a ride's line lies, 1 to 7 and 0 for not pedalling, and how many seconds that makes for each: picture and sums from the same numbers. As legs feel it, over half a minute.</summary>
    public static (int[] Zone, int[] Seconds) Zoned(Lines l, float ftp)
    {
        int n = l.Watts.Length, near = Math.Max(1, 15 / l.Every); var zone = new int[n]; var seconds = new int[7]; if (ftp <= 0) return (zone, seconds);
        for (int i = 0; i < n; i++) { int a = Math.Max(0, i - near), b = Math.Min(n, i + near + 1); if (l.Watts[i] <= 0) continue; zone[i] = Math.Clamp(Zones.Of((float)l.Watts[a..b].Average() / ftp), 1, 7); seconds[zone[i] - 1] += l.Every; } return (zone, seconds);
    }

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
        : f.Freshness <= 8 ? ("In balance", "About as much as you are used to.") : f.Built < 8 ? ("Rested", "Hardly any riding lately. Any ride builds you up.") : ("Fresh", "Well rested. A good day for a hard ride or a best time.");

    /// <summary>A ride's line as <see cref="Zoned"/> feels it, the mean of the same half a minute, so that its height and its colour say the same. Points nobody told (0) stay 0 and count for nothing in a pulse, whose neighbours would sink; watts of 0 are true ones.</summary>
    public static float[] Calm(int[] line, int every, bool gaps = false)
    {
        int n = line.Length, near = Math.Max(1, 15 / every); var calm = new float[n];
        for (int i = 0; i < n; i++) { if (gaps && line[i] <= 0) continue; float sum = 0; int count = 0; for (int k = Math.Max(0, i - near); k < Math.Min(n, i + near + 1); k++) if (!gaps || line[k] > 0) { sum += line[k]; count++; } calm[i] = sum / count; } return calm;
    }

    /// <summary>The zones of <see cref="Zoned"/> without the flicker of a ride that keeps close to the edge of one: a change of one zone counts from twenty seconds on, a leap over two at once, as does stopping.</summary>
    public static (int[] Zone, int[] Seconds) Settled(int[] zone, int every)
    {
        int n = zone.Length; var calm = new int[n]; var seconds = new int[7];
        for (int i = 0, to; i < n; i = to)
        {
            to = i; while (to < n && zone[to] == zone[i]) to++; int was = i > 0 ? calm[i - 1] : 0, z = was > 0 && zone[i] > 0 && Math.Abs(zone[i] - was) == 1 && (to - i) * every < 20 ? was : zone[i];
            Array.Fill(calm, z, i, to - i); if (z > 0) seconds[z - 1] += (to - i) * every;
        }
        return (calm, seconds);
    }

    /// <summary>In which outings something was better than ever before, by their start: the best watts over four spans, the farthest (alone and in a group each for itself), a route's best time, a race won. A best is one only for somebody who has been out three times.</summary>
    public static Dictionary<DateTime, List<Feat>> Feats(IReadOnlyList<Outing> all)
    {
        Dictionary<DateTime, List<Feat>> fell = []; Dictionary<string, (DateTime At, int Index)> last = []; var watts = new float[Records.Spans.Length]; int measured = 0; var far = new double[4]; var times = new int[4];
        // whoever falls keeps the place, but no longer stands
        void Fell(string what, Outing o, Feat f) { if (last.TryGetValue(what, out var was)) fell[was.At][was.Index] = fell[was.At][was.Index] with { Stands = false }; if (!fell.TryGetValue(o.Start, out var here)) fell[o.Start] = here = []; last[what] = (o.Start, here.Count); here.Add(f); }
        foreach (var o in all)
        {
            if (o.Power is { Estimated: false } p) { foreach (int i in new[] { 7, 5, 3, 0 }) { if (measured >= 3 && watts[i] > 0 && p.Bests[i] >= watts[i] + 1) Fell("w" + i, o, new(i, p.Bests[i], "", true)); watts[i] = Math.Max(watts[i], p.Bests[i]); } measured++; }
            int way = o.Grouped ? 3 : (int)o.Chief; if (o.Main.Seconds >= 600 && times[way] >= 3 && o.Main.Metres > far[way]) Fell("f" + way, o, new(-1, (float)o.Main.Metres, way == 3 ? "in a group" : "", true)); far[way] = Math.Max(far[way], o.Main.Metres); times[way]++;
            foreach (var r in o.Earned.Routes) if (r.Best) Fell("r" + r.Id + r.OnFoot, o, new(-2, r.Seconds, r.Name, true)); else if (r.Place == 1) Fell("v" + o.Start.Ticks + r.Id, o, new(-3, r.Seconds, r.Name, true));
        }
        return fell;
    }

    /// <summary>Where this week or month begins, where the one before did, and the end of the same day in that one.</summary>
    static (DateTime From, DateTime Was, DateTime End) Windows(DateTime today, bool months)
    {
        var from = months ? First(today) : Monday(today); var was = months ? from.AddMonths(-1) : from.AddDays(-7); int days = (today.Date - from).Days; var end = was.AddDays(days + 1); if (months && end > from) end = from; return (from, was, end);
    }
    /// <summary>Anything that adds up, this week or month so far and the one before up to the same day. Not <paramref name="Fair"/> when it was only begun in the middle of the one before: then everybody would be ahead.</summary>
    public static (double Now, double Before, bool Fair) Ahead(IReadOnlyList<Outing> all, Func<Outing, double> of, DateTime today, bool months)
    {
        var (from, was, end) = Windows(today, months); var first = all.FirstOrDefault(o => of(o) > 0)?.Day; return (all.Where(o => o.Day >= from && o.Day <= today.Date).Sum(of), all.Where(o => o.Day >= was && o.Day < end).Sum(of), first <= was);
    }
    /// <summary>What a week or a month usually comes to: the middle one of the last eight that had anything, oldest first, without the one going on. 0 while there are fewer than two.</summary>
    public static double Common(IEnumerable<double> before) { var had = before.Where(v => v > 0).TakeLast(8).Order().ToArray(); return had.Length < 2 ? 0 : had[had.Length / 2]; }
    /// <summary>All experience an outing earned, whatever the skill.</summary>
    public static double Points(Outing o) => o.Earned.Points.Values.Sum();
    /// <summary>A step for the lines of a chart, 1, 2 or 5 and noughts, so that no more than <paramref name="lines"/> of them fit into <paramref name="room"/>.</summary>
    public static double Tick(double room, int lines) { if (room <= 0 || lines < 1) return 1; double ten = Math.Pow(10, Math.Floor(Math.Log10(room / lines))); foreach (int k in new[] { 1, 2, 5 }) if (Math.Floor(room / (ten * k) + 1e-9) <= lines) return ten * k; return ten * 10; }

    /// <summary>Which of the bests is easiest to beat now: the one that late rides came nearest to, by its share. Whole watts, as they are shown. -1 when nothing is behind its best.</summary>
    public static int Easiest(float[] ever, float[] late)
    {
        int best = -1; float least = float.MaxValue; for (int i = 0; i < ever.Length; i++) { float gap = MathF.Round(ever[i]) - MathF.Round(late[i]); if (late[i] <= 0 || gap < 1 || gap / ever[i] >= least) continue; (best, least) = (i, gap / ever[i]); } return best;
    }

    /// <summary>How often somebody has been up Mount Everest, and how far they are on the way there now, as a share.</summary>
    public static (int Times, double Share) Everests(double climbed) { double up = Math.Max(0, climbed) / 8849; return ((int)up, up - Math.Floor(up)); }

    /// <summary>Real distances. Those between cities are as the crow flies.</summary>
    static readonly (string Name, double Km)[] s_far = [("a marathon", 42.2), ("the Panama Canal", 82), ("Hadrian's Wall", 117), ("the Suez Canal", 193), ("London to Paris by air", 344), ("London to Edinburgh by air", 534), ("London to Berlin by air", 932), ("London to Rome by air", 1434), ("London to Moscow by air", 2500), ("London to New York by air", 5570), ("London to Tokyo by air", 9560), ("London to Sydney by air", 16990), ("once round the Earth", 40075), ("the way to the Moon", 384400)];
    /// <summary>The longest real distance that so many kilometres have passed, and the next one. Without a name and 0 km long when there is none.</summary>
    public static ((string? Name, double Km) Past, (string? Name, double Km) Next) Far(double km) { int i = 0; while (i < s_far.Length && s_far[i].Km <= km) i++; return (i > 0 ? s_far[i - 1] : default, i < s_far.Length ? s_far[i] : default); }
}
/// <summary>Something that was better than ever before. <paramref name="Span"/> is one of <see cref="Records.Spans"/>, -1 the farthest, -2 a route's best time, -3 a race won; <paramref name="Stands"/>: nothing since was better.</summary>
public readonly record struct Feat(int Span, float Much, string Route, bool Stands);
