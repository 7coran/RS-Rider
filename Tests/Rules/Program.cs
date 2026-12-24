using System.Globalization;
using Rider.Rules;
using Rider.Tests;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["chess", "puzzles", var list]) return PuzzleChecks.Judge(list);     // what tools/chess/puzzles.py asks
if (args.Contains("chess")) return args.Contains("ladder") ? Ladder.Run(args) : args.Contains("hurry") ? ChessClocks.Hurry(args) : args.Contains("manners") ? Ladder.Manners(args) : Checks.Chess();     // "chess ladder": everybody against the next one; "chess manners": how each plays, in numbers
if (args is ["keeping-crash", var how, var where]) return Keeping.Crash(how, where);
string root = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(root, "Content"))) root = Path.GetDirectoryName(root)!;
var quests = QuestText.Folder(Path.Combine(root, "Content/quests"));
// the places of any world will do: the riddles are asked by their ids, and nothing here knows a map
var nodes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(Path.Combine(root, "Content/world"), "*.world.json").Order(StringComparer.Ordinal).First())).RootElement.GetProperty("nodes").EnumerateObject().Select(n => n.Name).ToArray();
string riddles = File.ReadAllText(Path.Combine(root, "Content/clues/riddles.txt"));
var clues = new Clues(riddles, nodes);
var diaries = Diaries.Folder(Path.Combine(root, "Content/diary"), nodes);
if (args.Contains("chess-rewards")) { int no = 0; ChessRewards.Run((good, what) => { if (!good) { no++; Console.WriteLine("WRONG  " + what); } }, diaries, File.ReadAllText(Path.Combine(root, "Tests/Rules/old.rider"))); Console.WriteLine($"{no} wrong"); return no; }
int seed = args.Length > 1 && int.TryParse(args[^1], out int own) ? own : 5;     // "pace 7" plays the same riders with other luck
if (args.Contains("grades") && !args.Contains("full"))
{
    // the same rider on each of the four: easier takes longer and never opens anything early
    var rows = new string[4];
    Parallel.For(0, 4, i => { var p = new Pace(new Person("ordinary", 0.72f, 0.9f, 2), quests, clues, diaries, 45, seed, Style.Melee, (Difficulty)i); p.Play(500); rows[i] = $"{(Difficulty)i,-7} last boss after {p.Hours:0} h, seals {p.Hero.Seals}, hard {p.Hard / Math.Max(p.All, 1):P0} of the time, {p.Lost} of {p.Fought} fights lost, {p.Hero.Counts.GetValueOrDefault("superiors")} superior foes, {p.Hero.Owned.Count(g => g.Prize)} cursed pieces, earned {p.Earned:N0}"; });
    foreach (string r in rows) Console.WriteLine(r);
    return 0;
}
if (args.Contains("pace"))
{
    var riders = new (Person, Style)[]
    {
        (new Person("relaxed, half watching a film", 0.62f, 0.75f, 1), Style.Melee), (new Person("ordinary", 0.72f, 0.9f, 2), Style.Melee), (new Person("trains hard", 0.82f, 0.97f, 3), Style.Melee),
        (new Person("ordinary, on foot", 0.72f, 0.9f, 2, true), Style.Melee), (new Person("ordinary, with a bow", 0.72f, 0.9f, 2), Style.Ranged), (new Person("ordinary, with a staff", 0.72f, 0.9f, 2), Style.Magic),
    };
    bool plain = args.Contains("noquests"), board = args.Contains("board");     // "pace board": the same riders, who also win everything there is at the chessboard, early
    if (args.Contains("spread"))
    {
        // "pace spread 8": the four usual riders with eight kinds of luck each, a line for every one, without the long way afterwards. "noquests": the same, but they never do what people ask
        Parallel.ForEach(from s in Enumerable.Range(1, seed) from r in riders where args.Contains("all") || r.Item1.Usual == 0.72f select (s, r), x =>
        {
            var ((like, style), luck) = (x.r, x.s); var w = like.Again(luck);      // each run its own: a person holds how tired they are
            var p = new Pace(w, quests, clues, diaries, 45, luck, style, asked: !plain) { Board = board }; p.Play(400);
            Console.WriteLine($"{w.Name,-22} seed {luck}: {p.Hours,5:0.0} h, gaps {string.Join(" ", Enumerable.Range(1, 8).Select(s => $"{p.Gap(s),4:0.0}"))}, {p.Tried} tries at bosses, hard {p.Hard / p.All:P0}, nothing new for {p.Waits.Max(w => w.Long) * 60:0} min, or {p.SmallWait * 60:0} min with first finds, {p.AnyWait * 60:0} min with levels, no new quest for {p.Questless.Max(w => w.Long) * 60:0} min, {p.Asked} quests in {p.Asking:0.0} h, {p.Sent} parcels sent, lost {string.Join(" ", p.LostTo.Where(l => l.Key.StartsWith("gate")).Select(l => $"{l.Key} {l.Value}"))}"
                + (args.Contains("quests") ? "\n    " + string.Join(", ", p.Offered) + "\n  totals " + string.Join(" ", p.Totals) : "") + (args.Contains("diary") ? string.Concat(p.Diary.Select(d => $"\n  {d.Hours,6:0.0} h  {d.What}")) : "") + (args.Contains("levels") ? "\n    Defence, Hitpoints, Agility, Slayer, Smithing, Mining, Farming, Woodcutting at each seal: " + string.Join(" | ", p.At) : "") + (args.Contains("waits") ? string.Concat(p.Waits.Where(w => w.Long > 1).Select(w => $"\n    nothing new for {w.Long * 60:0} min until {w.At:0.0} h, seals {w.Seal}: {w.Doing}")) + string.Concat(p.Questless.Where(w => w.Long > 3).Select(w => $"\n    no new quest for {w.Long * 60:0} min until {w.At:0.0} h, seals {w.Seal}")) : ""));
        });
        return 0;
    }
    if (args.Contains("full"))
    {
        // "pace full 2": the ordinary rider until every skill is at 99, on each difficulty if "grades" is there too
        var levels = args.Contains("grades") ? Enum.GetValues<Difficulty>() : [Difficulty.Elite];
        Parallel.ForEach(from s in Enumerable.Range(1, seed) from d in levels select (s, d), x =>
        {
            var p = new Pace(new Person("ordinary", 0.72f, 0.9f, 2), quests, clues, diaries, 45, x.s, Style.Melee, x.d, !plain); p.Play(400);
            double boss = p.Hours; var marks = new List<string>(); int had = p.Waits.Count;
            foreach (int to in new[] { 50, 60, 70, 80, 90, 99 })
            {
                var was = new Dictionary<string, double>(p.Spent); p.Everything(to, 3000);
                marks.Add($"  every skill at {to}: {p.Hours:0} h{(p.Hero.Total < to * Levels.Count ? " NOT REACHED" : "")}; {string.Join(", ", p.Spent.Select(s => (s.Key, Value: s.Value - was.GetValueOrDefault(s.Key))).Where(s => s.Value > 1).OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0}"))}");
            }
            var late = p.Waits.Skip(had).ToArray();
            lock (riders) Console.WriteLine($"{x.d} seed {x.s}: last boss {boss:0} h\n{string.Join("\n", marks)}\n  after the boss {late.Length} new things, {p.Sent} parcels sent in all, the longest wait {late.Max(w => w.Long):0.0} h, {p.Asked} of {quests.Count} quests, {p.Hero.Has("coins"):N0} coins");
        });
        return 0;
    }
    int bad = 0;
    Parallel.ForEach(args.Contains("one") ? riders[1..2] : riders, r =>
    {
        var (w, style) = r;
        var p = new Pace(w, quests, clues, diaries, 45, seed, style, asked: !plain) { Board = board }; p.Play(400);
        double hours = p.Hours; string skills = string.Join(", ", Enum.GetValues<Skill>().Select(s => $"{s} {p.Hero[s]}")), head =
            $"\n{w.Name}: {hours:0} hours, {p.Rides} rides of 45 minutes, {p.Hero.Metres / 1000:0} km, {p.Hero.Climbed:0} m up, hard {p.Hard / Math.Max(p.All, 1):P0} of the time, {p.Tried} tries at bosses, {p.Lost} of {p.Fought} fights lost"
            + $"\n  most often to {string.Join(", ", p.LostTo.OrderByDescending(l => l.Value).Take(5).Select(l => $"{l.Key} {l.Value}"))}"
            + $"\n  sold for {p.Earned:N0}, bought {p.Bought} things for {p.Paid:N0}, {p.Hero.Has("coins"):N0} coins left, {p.Hero.Counts.GetValueOrDefault("caskets")} caskets, {p.Hero.Owned.Count(g => g.Prize)} cursed pieces, combat {p.Hero.Combat}"
            + "\n  " + string.Join(", ", p.Spent.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0.0} h"));
        bool good = p.Hero.Seals == 8 && hours >= 90 && p.Hard / p.All < 0.25 && (w.Usual != 0.72f || hours is >= 97 and <= 125 && p.Gap(7) <= 25);
        string told = p.Moments(); p.Spent.Clear(); double more = p.Everything(70, 700);
        lock (riders)
        {
            if (!good) bad++;
            Console.WriteLine((good ? "" : "\nWRONG") + head);
            foreach (var (h, what) in p.Diary) Console.WriteLine($"  {h,6:0.0} h  {what}");
            Console.WriteLine("  " + skills);
            Console.WriteLine(told);
            Console.WriteLine($"  then every skill to 70: {more:0} h more, {p.Asked} of {quests.Count} quests done: {hours + more:0} h in all{string.Concat(Enum.GetValues<Skill>().Where(s => p.Hero[s] < 70).Select(s => $", {s} only {p.Hero[s]}"))}");
            Console.WriteLine("  " + string.Join(", ", p.Spent.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0.0} h")));
        }
    });
    return bad;
}
if (args.Contains("unlocks"))
{
    // everything that every level brings, to be read
    foreach (var s in Enum.GetValues<Skill>()) for (int l = 2; l <= Levels.Most; l++) Console.WriteLine($"{s} {l}: {string.Join("; ", Unlocks.At(s, l))}");
    return 0;
}
if (args.Contains("keeping")) { int lost = 0; Keeping.Run((good, what) => { if (!good) { lost++; Console.WriteLine("WRONG  " + what); } }, File.ReadAllText(Path.Combine(root, "Tests/Rules/old.rider"))); return lost; }
return Checks.Run(quests, clues, riddles, diaries, Path.Combine(root, "Content/diary"), File.ReadAllText(Path.Combine(root, "Tests/Rules/old.rider")), File.ReadAllText(Path.Combine(root, "Content/lines/passers.txt")));
