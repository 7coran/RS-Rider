using System.Globalization;

namespace Rider.Rules;

public enum Aim : byte { Talk, Ride, Kill, Bring, Make, Hold, Climb, Chase, Beat, Solve }

/// <param name="When">Said only if this is so, see <see cref="Hearsay.Is"/>; nothing means always.</param>
/// <param name="Clip">Who and what the recording of it is filed under, see <see cref="Speech"/>.</param>
public sealed record Line(string Who, string Says, string When = "", (string Who, string Says) Clip = default);
/// <summary>The story, the city's own long quests, and small jobs.</summary>
public enum Sort : byte { Story, City, Job }
/// <param name="Mark">Remembered for later lines ("if"), or nothing.</param>
public sealed record Choice(string Says, string Mark, Line[] After);
/// <param name="What">Somebody, a place, a foe, an item or a skill, by the aim.</param>
/// <param name="Hands">What the rider is given when the step is done, for the next one.</param>
/// <param name="Along">A named route to ride for it, or nothing: the way there leads over that route, and the step is a detour off it.</param>
public sealed record Step(Aim Aim, string What, int Count, string Short, Line[] Lines, Choice[] Choices, (string Item, int Count)[] Hands, string Along = "")
{
    /// <summary>Done at the chessboard, which every rider has along: no place leads there, and the ride goes on meanwhile as if nobody had asked.</summary>
    public bool AtBoard => Aim is Aim.Solve or Aim.Beat;
}
/// <param name="Total">Total level needed. Every evening moves it, whatever it was spent on, so this is what spreads quests over the hours between two seals.</param>
public sealed record Quest(string Id, string Name, string Giver, int Tier, (Skill Skill, int Level)[] Needs, string[] After, int Seals, Step[] Steps, (Skill Skill, int Minutes)[] Teaches, (string Item, int Count)[] Gives, Gear[] Wear, int Points = 1, Sort Sort = Sort.City, int Total = 0);

/// <summary>
/// Quests are text files (Content/quests, how to write one: its README). Riders hear the lines while they ride, nobody has to stop,
/// and every line can be skipped: a line never holds anything a rider must know that the short goal doesn't say.
/// </summary>
public static class QuestText
{
    public const int MostWords = 24;

    public static Quest Read(string id, string text)
    {
        string name = id, giver = ""; int tier = 0, seals = 0, total = 0, points = 0; var sort = Sort.City;
        List<(Skill, int)> needs = [], teaches = []; List<string> after = []; List<(string, int)> gives = []; List<Gear> wear = []; List<Step> steps = []; List<(string, int)> hands = [];
        List<Line> lines = [], own = []; List<Choice> choices = [];
        (Aim aim, string what, int count, string goal)? open = null;
        string? says = null, mark = null;
        int at = 0;
        Exception Bad(string why) => new InvalidDataException($"{id}, line {at}: {why}");
        int Number(string s) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : throw Bad("not a number: " + s);
        void EndChoice() { if (says != null) choices.Add(new(says, mark ?? "", [.. own])); (says, mark) = (null, null); own.Clear(); }
        string along = "";
        void EndStep()
        {
            EndChoice();
            if (open is not { } o) { if (lines.Count > 0 || choices.Count > 0) throw Bad("lines before the first step"); return; }
            steps.Add(new(o.aim, o.what, o.count, o.goal, [.. lines], [.. choices], [.. hands], along));
            lines.Clear(); choices.Clear(); hands.Clear(); open = null; along = "";
        }
        foreach (string raw in text.Split('\n'))
        {
            at++;
            string s = raw.Trim();
            if (s.Length == 0 || s[0] == '#') continue;
            string[] w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (char.IsWhiteSpace(raw[0]))
            {
                if (s[0] == '?')
                {
                    EndChoice();
                    int arrow = s.LastIndexOf("->", StringComparison.Ordinal);
                    says = (arrow < 0 ? s[1..] : s[1..arrow]).Trim(); mark = arrow < 0 ? null : s[(arrow + 2)..].Trim();
                    continue;
                }
                if (s[0] == '+')
                {
                    if (w.Length != 3 || !Items.All.ContainsKey(w[1])) throw Bad("'+' hands out an item: + raw0 6");
                    hands.Add((w[1], Number(w[2])));
                    continue;
                }
                (string when, s) = Hearsay.Condition(s);
                int colon = s.IndexOf(": ", StringComparison.Ordinal);
                if (colon < 1) throw Bad("a line needs somebody who says it");
                var line = new Line(s[..colon], s[(colon + 2)..].Trim(), when);
                if (line.Says.Split(' ').Length > MostWords) throw Bad($"more than {MostWords} words, nobody reads that at 90 rpm");
                if (Hearsay.Wrong(line) is { } wrong) throw Bad(wrong);
                (says != null ? own : lines).Add(line);
                continue;
            }
            switch (w[0])
            {
                case "name": name = s[5..]; break;
                case "kind": if (!Enum.TryParse(w[1], true, out sort)) throw Bad("not a kind: " + w[1]); break;
                case "giver": giver = w[1]; break;
                case "tier": tier = Number(w[1]); break;
                case "points": points = Number(w[1]); break;
                case "seals": seals = Number(w[1]); break;
                case "total": total = Number(w[1]); break;
                case "after": after.AddRange(w[1..]); break;
                case "needs": needs.Add((Enum.Parse<Skill>(w[1]), Number(w[2]))); break;
                case "teaches": teaches.Add((Enum.Parse<Skill>(w[1]), Number(w[2]))); break;
                case "gives": if (!Items.All.ContainsKey(w[1])) throw Bad("no such item: " + w[1]); gives.Add((w[1], Number(w[2]))); break;
                case "along": EndStep(); along = w[1]; break;
                case "wear": wear.Add(new(Enum.Parse<Slot>(w[1]), Number(w[2]), w.Length > 3 ? Enum.Parse<Style>(w[3]) : Style.Melee, w.Length > 4 && w[4] == "prize")); break;
                default:
                    EndStep();
                    if (!Enum.TryParse(w[0], true, out Aim aim) || w.Length < 2) throw Bad("not a step: " + w[0]);
                    bool counted = w.Length > 2 && int.TryParse(w[2], out _);
                    string goal = string.Join(' ', w[(counted ? 3 : 2)..]);
                    if (goal.Length == 0) throw Bad("a step needs a short goal");
                    if (aim == Aim.Kill && !Foes.Knows(w[1])) throw Bad("no such foe: " + w[1]);
                    if (aim is Aim.Bring or Aim.Make && !Items.All.ContainsKey(w[1])) throw Bad("no such item: " + w[1]);
                    if (aim == Aim.Hold && (!Enum.TryParse(w[1], out Skill skill) || Ways.All.All(x => x.Skill != skill))) throw Bad("no way of riding for: " + w[1]);
                    if (aim == Aim.Beat && w[1] != "any" && Chess.Players.Of(w[1]) == null) throw Bad("nobody plays chess by that name: " + w[1]);
                    if (aim == Aim.Solve && w[1] != "any" && !Chess.ChessDeeds.Kinds.Contains(w[1])) throw Bad("no such kind of puzzle: " + w[1]);
                    open = (aim, w[1], counted ? Number(w[2]) : 1, goal);
                    break;
            }
        }
        EndStep();
        if (steps.Count == 0) throw Bad("no steps");
        return new(id, name, giver, tier, [.. needs], [.. after], seals, [.. steps], [.. teaches], [.. gives], [.. wear], points > 0 ? points : 1 + tier / 2, sort, total);
    }

    /// <summary>All quests of a folder, checked against each other.</summary>
    public static Dictionary<string, Quest> Folder(string path)
    {
        var all = Directory.GetFiles(path, "*.quest").Order(StringComparer.Ordinal).Select(f => Read(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))).ToDictionary(q => q.Id);
        foreach (var q in all.Values) foreach (string a in q.After) if (!all.ContainsKey(a)) throw new InvalidDataException($"{q.Id}: comes after {a}, which there is not");
        // a line that waits for a choice nobody can make would never be heard, and nobody would notice
        var marks = all.Values.SelectMany(q => q.Steps).SelectMany(s => s.Choices).Select(c => c.Mark).ToHashSet();
        foreach (var q in all.Values)
        {
            List<string> asked = [], done = [];
            foreach (var l in q.Steps.SelectMany(s => s.Lines.Concat(s.Choices.SelectMany(c => c.After)))) Hearsay.Wrong(l, asked, done);
            if (asked.FirstOrDefault(m => !marks.Contains(m)) is { } mark) throw new InvalidDataException($"{q.Id}: nobody ever chooses {mark}");
            if (done.FirstOrDefault(d => !all.ContainsKey(d)) is { } other) throw new InvalidDataException($"{q.Id}: there is no quest {other}");
        }
        return all;
    }
}

/// <summary>Where a rider stands in their quests.</summary>
public sealed class Journal(Hero hero, IReadOnlyDictionary<string, Quest> all)
{
    public IReadOnlyDictionary<string, Quest> All => all;
    public bool Finished(string id) => hero.Quests.TryGetValue(id, out int s) && s < 0;
    public bool Open(Quest q) => Known(q) && Hardest(q) <= hero.Best + 3;
    bool Known(Quest q) => !hero.Quests.ContainsKey(q.Id) && hero.Seals >= q.Seals && hero.Total >= q.Total && q.After.All(Finished) && q.Needs.All(n => hero[n.Skill] >= n.Level);
    /// <summary>The level of the hardest foe in it. Nobody offers a job that would only get the rider killed.</summary>
    static int Hardest(Quest q) => q.Steps.Where(s => s.Aim == Aim.Kill).Select(s => Foes.Of(s.What).Level).DefaultIfEmpty(0).Max();
    /// <summary>What would be offered if the rider fought a little better, the story first, and the fighting level it takes.</summary>
    public (Quest Quest, int Level)? Soon => all.Values.Where(q => Known(q) && !Open(q)).OrderBy(q => (q.Sort != Sort.Story, q.Tier)).Select(q => ((Quest, int)?)(q, Hardest(q) - 3)).FirstOrDefault();
    /// <summary>What to offer next, of everything or of what one person has: the story as soon as it can go on, then the easiest.</summary>
    public Quest? Next(string? giver = null) => all.Values.Where(q => (giver == null || q.Giver == giver) && Open(q)).MinBy(q => (q.Sort != Sort.Story, q.Tier, q.Sort));
    /// <summary>All that would be offered now, in the order of <see cref="Next"/>.</summary>
    public IEnumerable<Quest> Offers => all.Values.Where(Open).OrderBy(q => (q.Sort != Sort.Story, q.Tier, q.Sort));
    /// <summary>The quest a little skill would open soonest: what it lacks, and how many levels of it.</summary>
    public (Quest Quest, Skill Skill, int Level)? Lacks => all.Values.Where(q => !hero.Quests.ContainsKey(q.Id) && hero.Seals >= q.Seals && hero.Total >= q.Total && q.After.All(Finished) && q.Needs.Any(n => hero[n.Skill] < n.Level))
        .Select(q => (Quest: q, Need: q.Needs.Where(n => hero[n.Skill] < n.Level).MaxBy(n => n.Level - hero[n.Skill]))).OrderBy(x => x.Need.Level - hero[x.Need.Skill]).Select(x => ((Quest, Skill, int)?)(x.Quest, x.Need.Skill, x.Need.Level)).FirstOrDefault();
    /// <summary>The next one that only waits for a higher total level.</summary>
    public Quest? Later => all.Values.Where(q => !hero.Quests.ContainsKey(q.Id) && hero.Seals >= q.Seals && hero.Total < q.Total && q.After.All(Finished)).MinBy(q => q.Total);
    /// <summary>Quest points of all that is finished.</summary>
    public int Points => all.Values.Where(q => Finished(q.Id)).Sum(q => q.Points);
    public IEnumerable<(Quest Quest, Step Step, int Count)> Running
    {
        get { foreach (var (id, s) in hero.Quests) if (s >= 0 && all.TryGetValue(id, out var q)) yield return (q, q.Steps[s], hero.Counts.GetValueOrDefault(id)); }
    }
    /// <summary>The ones that lead somewhere, and the ones that wait at the chessboard. Those hold up nothing: whoever never plays rides on past them.</summary>
    public IEnumerable<(Quest Quest, Step Step, int Count)> Leading => Running.Where(r => !r.Step.AtBoard);
    public IEnumerable<(Quest Quest, Step Step, int Count)> Board => Running.Where(r => r.Step.AtBoard);
    public void Begin(Quest q) { if (!Open(q)) throw new InvalidOperationException(q.Id + " is not open"); hero.Quests[q.Id] = 0; }

    /// <summary>Tells every running quest that something was done. The steps that this ended come back, with their quest.</summary>
    public List<(Quest Quest, Step Step, bool Whole)> Did(Aim aim, string what, int count = 1)
    {
        List<(Quest, Step, bool)> ended = [];
        foreach (var (q, s, had) in Running.ToArray())
        {
            if (s.Aim != aim || s.What != what) continue;
            if (aim == Aim.Bring) { if (!hero.Take(what, s.Count)) continue; }
            else if (had + count < s.Count) { hero.Counts[q.Id] = had + count; continue; }
            hero.Counts.Remove(q.Id);
            foreach (var (item, n) in s.Hands) Hero.Add(hero.Bag, item, n);
            bool whole = hero.Quests[q.Id] + 1 == q.Steps.Length;
            hero.Quests[q.Id] = whole ? -1 : hero.Quests[q.Id] + 1;
            if (whole) Reward(q);
            ended.Add((q, s, whole));
        }
        return ended;
    }
    public void Choose(Choice c) { if (c.Mark.Length > 0) hero.Marks.Add(c.Mark); }
    /// <summary>Somebody would rather have said something else. What comes later goes by the new answer.</summary>
    public void Rather(Step s, Choice c) { foreach (var o in s.Choices) hero.Marks.Remove(o.Mark); Choose(c); }

    /// <summary>Lessons are written in minutes of riding, so a quest is worth the same whenever it is done.</summary>
    void Reward(Quest q)
    {
        foreach (var (skill, minutes) in q.Teaches) hero.Learn(skill, minutes * Levels.Pays(Tiers.All[q.Tier].Level, hero[skill]));
        foreach (var (item, n) in q.Gives) Hero.Add(hero.Bank, item, n);
        foreach (var g in q.Wear) hero.Give(g);
    }
}
