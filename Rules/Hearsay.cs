using System.Globalization;
using System.Text.RegularExpressions;

namespace Rider.Rules;

/// <summary>What a line may know about the one who rides: numbers out of the save on this computer, their earlier choices, the clock. Nothing of it leaves the game.</summary>
public sealed partial class Hearsay
{
    /// <summary>Every number a line can say ({km}) or ask for ([km 100]), and where it comes from.</summary>
    static readonly Dictionary<string, Func<Hearsay, long>> s_numbers = new()
    {
        ["km"] = t => (long)(t._h.Metres / 1000), ["climbed"] = t => (long)t._h.Climbed, ["hours"] = t => (long)(t._h.Seconds / 3600),
        ["kills"] = t => t._h.Killed.Values.Sum(k => (long)k), ["rats"] = t => t._h.Killed.GetValueOrDefault("rat"), ["quests"] = t => t._h.Quests.Values.Count(s => s < 0),
        ["seals"] = t => t._h.Seals, ["combat"] = t => t._h.Combat, ["total"] = t => t._h.Total, ["coins"] = t => t._h.Has("coins"),
        ["rides"] = t => RideLog.Of(t._h, RideLog.Rides), ["gap"] = t => RideLog.Of(t._h, RideLog.Gap), ["away"] = t => RideLog.Of(t._h, RideLog.Away),
        ["longest"] = t => RideLog.Of(t._h, RideLog.Longest), ["shortest"] = t => RideLog.Of(t._h, RideLog.Shortest), ["last"] = t => RideLog.Of(t._h, RideLog.Last),
        ["today"] = t => RideLog.Of(t._h, RideLog.Now), ["pause"] = t => t.Pause,
    };
    /// <summary>And every word.</summary>
    static readonly Dictionary<string, Func<Hearsay, string>> s_words = new()
    {
        ["name"] = t => t._h.Name, ["day"] = t => t._now.DayOfWeek.ToString(), ["lastday"] = t => ((DayOfWeek)RideLog.Of(t._h, RideLog.LastDay)).ToString(),
        ["clock"] = t => t._now.ToString("HH:mm", CultureInfo.InvariantCulture),
    };
    static readonly Dictionary<string, Func<Hearsay, bool>> s_is = new()
    {
        ["foot"] = t => t.OnFoot, ["wheels"] = t => !t.OnFoot, ["late"] = t => t._now.Hour is >= 22 or < 5, ["early"] = t => t._now.Hour is >= 5 and < 8,
    };

    readonly Hero _h; readonly DateTime _now;
    /// <summary>Whether the rider is a runner today.</summary>
    public bool OnFoot;
    /// <summary>Seconds the legs stood still just before now, or nothing.</summary>
    public int Pause;
    public Hearsay(Hero hero, DateTime now) => (_h, _now) = (hero, now);

    /// <summary>
    /// A condition: "gap 3" is at least three, "romeo_lie" a choice once made, "done five_a_day" a finished quest, "foot", "wheels", "late" and "early" are what they say.
    /// "!" turns one round, a comma means both.
    /// </summary>
    public bool Is(string when)
    {
        foreach (string one in when.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool not = one[0] == '!'; string[] w = (not ? one[1..] : one).Split(' ');
            bool yes = w.Length == 1 ? s_is.TryGetValue(w[0], out var fact) ? fact(this) : _h.Marks.Contains(w[0])
                : w[0] == "done" ? _h.Quests.GetValueOrDefault(w[1]) < 0 : s_numbers[w[0]](this) >= long.Parse(w[1], CultureInfo.InvariantCulture);
            if (yes == not) return false;
        }
        return true;
    }

    [GeneratedRegex(@"\{(\w*)\}")] private static partial Regex Hole();
    public string Fill(string says) => says.Contains('{')
        ? Hole().Replace(says, m => s_words.TryGetValue(m.Groups[1].Value, out var word) ? word(this) : s_numbers[m.Groups[1].Value](this).ToString("N0", CultureInfo.InvariantCulture)) : says;

    /// <summary>What is really said of these lines, here and now.</summary>
    public IEnumerable<Line> Say(IEnumerable<Line> lines) => lines.Where(l => Is(l.When)).Select(l => new Line(Fill(l.Who), Fill(l.Says), "", (l.Who, Speech.Words(l.Says, Fill))));

    /// <summary>What is wrong with a line's condition or its holes, or nothing. The choices and quests it names come back too, for whoever knows them all.</summary>
    public static string? Wrong(Line l, List<string>? marks = null, List<string>? quests = null)
    {
        foreach (string one in l.When.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string[] w = one.TrimStart('!').Split(' ');
            if (w.Length == 1) { if (!s_is.ContainsKey(w[0])) marks?.Add(w[0]); }
            else if (w.Length == 2 && w[0] == "done") quests?.Add(w[1]);
            else if (w.Length != 2 || !s_numbers.ContainsKey(w[0]) || !int.TryParse(w[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)) return "no such condition: " + one;
        }
        foreach (Match m in Hole().Matches(l.Who + l.Says)) if (!s_words.ContainsKey(m.Groups[1].Value) && !s_numbers.ContainsKey(m.Groups[1].Value)) return "nobody knows " + m.Value;
        return null;
    }

    /// <summary>Takes "[condition] " off the front of a line.</summary>
    public static (string When, string Line) Condition(string s)
    {
        int end = s.StartsWith('[') ? s.IndexOf(']') : -1;
        return end < 0 ? ("", s) : (s[1..end].Trim(), s[(end + 1)..].TrimStart());
    }
}

/// <summary>
/// When somebody rode and for how long, kept among the save's counts, so the city can hold it against them. A ride is one evening: getting off for less than an
/// hour does not end it.
/// </summary>
public static class RideLog
{
    public const string Rides = "log rides", Gap = "log gap", Away = "log away", Longest = "log longest", Shortest = "log shortest", Last = "log last", LastDay = "log day", Now = "log now";
    const string End = "log end", Seconds = "log seconds", Began = "log began", Before = "log before";
    const int SameRide = 60;
    public static int Of(Hero h, string what) => h.Counts.GetValueOrDefault(what);
    static int Minute(DateTime t) => (int)((t - new DateTime(2020, 1, 1)).TotalMinutes);

    /// <summary>Somebody sits down to ride.</summary>
    public static void Begin(Hero h, DateTime now)
    {
        var c = h.Counts; int minute = Minute(now);
        if (c.TryGetValue(End, out int end))
        {
            if (minute - end < SameRide) return;
            int rode = c.GetValueOrDefault(Now);
            // looking in without riding was no ride, and the days go on counting from the one before
            if (rode == 0) { if (c.TryGetValue(Before, out int before)) Days(c, before, now); (c[Began], c[End]) = (minute, minute); return; }
            c[Last] = rode; c[LastDay] = (int)new DateTime(2020, 1, 1).AddMinutes(c.GetValueOrDefault(Began)).DayOfWeek;
            c[Longest] = Math.Max(c.GetValueOrDefault(Longest), rode); c[Shortest] = c.TryGetValue(Shortest, out int least) ? Math.Min(least, rode) : rode;
            c[Before] = end; Days(c, end, now);
        }
        c[Rides] = c.GetValueOrDefault(Rides) + 1; (c[Began], c[End], c[Now], c[Seconds]) = (minute, minute, 0, 0);
    }
    static void Days(SortedDictionary<string, int> c, int from, DateTime now) { c[Gap] = (now.Date - new DateTime(2020, 1, 1).AddMinutes(from).Date).Days; c[Away] = Math.Max(c.GetValueOrDefault(Away), c[Gap]); }
    /// <summary>One more second in which the legs went round.</summary>
    public static void Second(Hero h, DateTime now)
    {
        var c = h.Counts;
        if (!c.ContainsKey(Began)) Begin(h, now);
        c[Seconds] = c.GetValueOrDefault(Seconds) + 1; c[Now] = c[Seconds] / 60; c[End] = Minute(now);
    }
}
