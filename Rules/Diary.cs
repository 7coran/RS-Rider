using System.Globalization;

namespace Rider.Rules;

/// <summary>What a diary can ask for. The first ones are counted as they happen, those from Level on are looked up. Solve, Beat, Timed and Daily are the chessboard's, and so are Rating (the best one) and Streak (the longest run of clean ones).</summary>
public enum Deed : byte { Kill, Make, Hold, Ride, Climb, Chase, Hunt, Plant, Harvest, Build, Contract, Find, Casket, Solve, Beat, Timed, Daily, Level, Quests, Log, Seal, Room, Total, Rating, Streak }
/// <summary>What a finished page gives for good.</summary>
public enum Boon : byte { Room, Bites, Coins, Rest, Lead, Relics, Keeps, Luck, Save, Grow, Second, Speed }

public sealed record Errand(string Id, Deed Deed, string What, int Count, string Says);
/// <param name="Kind">0 to 3, easy to elite: also the lamp it gives.</param>
/// <param name="Small">Every page of it gives the small lamp: for what is not ridden for.</param>
public sealed record Chapter(string Area, string Name, int Kind, string Title, Boon Boon, float By, Errand[] Errands, bool Small = false)
{
    public static readonly string[] Kinds = ["easy", "medium", "hard", "elite"];
    public string Id => $"{Area} {Kind}";
    public int Lamp => Small ? 0 : Kind;
    /// <summary>What it gives for good, made from the number itself.</summary>
    public string Does => FormattableString.Invariant(Boon switch
    {
        Boon.Room => $"Bags hold {By:0.0} kg more", Boon.Bites => $"Pack {By:0} more meals", Boon.Coins => $"Foes carry {By:0%} more coins", Boon.Rest => $"Your hearth's lesson lasts {By:0} minutes longer",
        Boon.Lead => $"Hunters start {By:0} metres further back", Boon.Relics => $"Wilderness relics {By:0%} likelier", Boon.Keeps => $"{By:0} more thing stays when you fall", Boon.Luck => $"Everything rare is {By:0%} likelier",
        Boon.Save => $"{By:0%} more often nothing is used up", Boon.Grow => $"Crops grow {By:0%} faster", Boon.Second => $"{By:0%} more often two at once", _ => (FormattableString)$"All work goes {By:0%} faster",
    });
}

/// <summary>
/// The diaries, out of text files (Content/diary, one an area). Whoever draws the world hands in its places; an errand to somewhere this world doesn't have is left out.
/// Everything counts from the first day, in any order.
/// </summary>
public sealed class Diaries
{
    public readonly List<Chapter> All = [];
    readonly ILookup<Deed, (Chapter Chapter, Errand Errand)> _by;
    public const int MostWords = 16;

    public Diaries(IEnumerable<(string Area, string Text)> files, IEnumerable<string> places)
    {
        var there = places.ToHashSet();
        foreach (var (area, text) in files) foreach (var c in Read(area, text))
            if (c.Errands.Where(e => e.Deed != Deed.Ride || there.Contains(e.What)).ToArray() is { Length: > 0 } left) All.Add(c with { Errands = left });
        _by = All.SelectMany(c => c.Errands.Select(e => (c, e))).ToLookup(x => x.e.Deed);
    }
    public static Diaries Folder(string path, IEnumerable<string> places) => new(Directory.GetFiles(path, "*.diary").Order(StringComparer.Ordinal).Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))), places);

    /// <summary>
    /// "name Varrock", "lamps small" where no page shall give a larger one, then for each kind "easy Title", "gives Boon number" and its errands: "id deed what [count] what the rider reads".
    /// </summary>
    public static List<Chapter> Read(string area, string text)
    {
        List<Chapter> all = []; List<Errand> own = []; string name = area; bool small = false; (int Kind, string Title, Boon Boon, float By)? open = null; int at = 0;
        Exception Bad(string why) => new InvalidDataException($"{area}.diary, line {at}: {why}");
        void End() { if (open is not { } o) return; if (o.By <= 0 || own.Count == 0) throw Bad(Chapter.Kinds[o.Kind] + " gives or asks nothing"); all.Add(new(area, name, o.Kind, o.Title, o.Boon, o.By, [.. own], small)); own.Clear(); open = null; }
        foreach (string raw in text.Split('\n'))
        {
            at++; string s = raw.Trim(); if (s.Length == 0 || s[0] == '#') continue;
            string[] w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w[0] == "name") { name = s[5..].Trim(); continue; }
            if (s == "lamps small") { small = true; continue; }
            if (Array.IndexOf(Chapter.Kinds, w[0]) is >= 0 and var kind) { End(); if (w.Length < 2 || all.Any(c => c.Kind == kind)) throw Bad("a title, and each kind once"); open = (kind, string.Join(' ', w[1..]), default, 0); continue; }
            if (open is not { } p) throw Bad("easy, medium, hard or elite first");
            if (w[0] == "gives")
            {
                if (w.Length != 3 || !Enum.TryParse(w[1], out Boon boon) || !float.TryParse(w[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float by)) throw Bad("gives Boon number");
                open = p with { Boon = boon, By = by }; continue;
            }
            if (w.Length < 4 || !Enum.TryParse(w[1], true, out Deed deed)) throw Bad("id deed what [count] and words");
            bool counted = int.TryParse(w[3], NumberStyles.None, CultureInfo.InvariantCulture, out int count) && w.Length > 4; string what = w[2], says = string.Join(' ', w[(counted ? 4 : 3)..]);
            if (!counted) count = 1;
            bool fits = deed switch
            {
                Deed.Kill => Foes.Knows(what), Deed.Make => Items.All.ContainsKey(what), Deed.Hold => Enum.TryParse(what, out Skill h) && Ways.All.Any(x => x.Skill == h), Deed.Level => Enum.TryParse(what, out Skill _) && count is > 1 and <= Levels.Most,
                Deed.Hunt or Deed.Plant or Deed.Harvest => what == "any" || int.TryParse(what, out int t) && t is >= 0 and < 8, Deed.Room => Home.Rooms.Any(r => r.Id == what && count <= r.Grades), Deed.Ride => true, Deed.Chase => what == "hunter",
                Deed.Solve => what == "any" || Chess.ChessDeeds.Kinds.Contains(what), Deed.Beat => what == "any" || Chess.Players.Of(what) != null, Deed.Timed => what == "any" || int.TryParse(what, out int m) && m is 1 or 2 or 3 or 5,
                Deed.Seal => what == "any" && count <= 8, _ => what == "any",
            };
            if (!fits || count < 1) throw Bad($"{deed} {what} {count} can't be done");
            if (says.Split(' ').Length > MostWords) throw Bad($"more than {MostWords} words");
            if (own.Any(e => e.Id == w[0]) || all.Any(c => c.Errands.Any(e => e.Id == w[0]))) throw Bad("there twice: " + w[0]);
            own.Add(new(w[0], deed, what, count, says));
        }
        End();
        return all;
    }

    static string Key(Chapter c, Errand e) => c.Area + " " + e.Id;
    /// <summary>How far an errand is, for the page.</summary>
    public static (int Have, int Of, bool Done) State(Hero h, Chapter c, Errand e, int quests = 0)
    {
        int n = h.Diary.GetValueOrDefault(Key(c, e)); if (n < 0) return (e.Count, e.Count, true);
        return (Math.Min(e.Count, e.Deed < Deed.Level ? n : Looks(h, e, quests)), e.Count, false);
    }
    public static bool Done(Hero h, Chapter c) => h.Marks.Contains("diary " + c.Id);
    static int Looks(Hero h, Errand e, int quests) => e.Deed switch { Deed.Level => h[Enum.Parse<Skill>(e.What)], Deed.Quests => quests, Deed.Rating => Chess.ChessDeeds.Best(h), Deed.Streak => Chess.ChessDeeds.Count(h, "longest"), Deed.Log => Log.Have(h), Deed.Seal => h.Seals, Deed.Room => h.Home.GetValueOrDefault(e.What), _ => h.Total };

    /// <summary>What comes in tiers counts from its own on: nobody has to unlearn mithril to finish with steel.</summary>
    static bool Fits(Errand e, string what) => e.What == "any" || e.What == what
        || e.Deed is Deed.Make or Deed.Hunt or Deed.Plant or Deed.Harvest && e.What.Length == what.Length && e.What[..^1] == what[..^1] && char.IsDigit(e.What[^1]) && what[^1] >= e.What[^1] && char.IsDigit(what[^1]);
    /// <summary>Something was done. The errands that this ended.</summary>
    public List<(Chapter, Errand)>? Did(Hero h, Deed deed, string what, int count)
    {
        List<(Chapter, Errand)>? ended = null;
        foreach (var (c, e) in _by[deed])
        {
            if (!Fits(e, what)) continue;
            string key = Key(c, e); int had = h.Diary.GetValueOrDefault(key); if (had < 0) continue;
            h.Diary[key] = had + count >= e.Count ? -1 : had + count;
            if (had + count >= e.Count) (ended ??= []).Add((c, e));
        }
        return ended;
    }
    /// <summary>Everything that is simply so by now: levels, quest points, seals and the like.</summary>
    public List<(Chapter, Errand)>? Look(Hero h, int quests)
    {
        List<(Chapter, Errand)>? ended = null;
        for (var d = Deed.Level; d <= Deed.Streak; d++) foreach (var (c, e) in _by[d])
        {
            string key = Key(c, e); if (h.Diary.ContainsKey(key) || Looks(h, e, quests) < e.Count) continue;
            h.Diary[key] = -1; (ended ??= []).Add((c, e));
        }
        return ended;
    }
    /// <summary>Whether that was the last errand of a page; then it is written down as finished, for good.</summary>
    public bool Close(Hero h, Chapter c)
    {
        if (Done(h, c) || c.Errands.Any(e => h.Diary.GetValueOrDefault(Key(c, e)) >= 0)) return false;
        h.Marks.Add("diary " + c.Id); h.Lamps[c.Lamp]++; Give(h);
        return true;
    }
    /// <summary>What all finished pages give together.</summary>
    public void Give(Hero h) { Array.Clear(h.Boons); foreach (var c in All) if (Done(h, c)) h.Boons[(int)c.Boon] += c.By; }
}

/// <summary>Lamps hold minutes of riding, for a skill of the rider's choice.</summary>
public static class Lamps
{
    public static readonly string[] Names = ["Small lamp", "Lamp", "Large lamp", "Suspiciously bright lamp"];
    public static int Minutes(int kind) => new[] { 8, 15, 30, 60 }[kind];
    /// <summary>What one gives this rider in this skill.</summary>
    public static double Points(Hero h, int kind, Skill s) => Minutes(kind) * Levels.Rate(h[s]);
}
