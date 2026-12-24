using Rider.Rules;
using Rider.Rules.Chess;
namespace Rider.Tests;

/// <summary>What the chessboard brings: each thing once, coins once a day, and nothing of it in the way of whoever never plays.</summary>
static class ChessRewards
{
    /// <summary>One evening at the board for the made-up riders of <see cref="Pace"/>: far more than anybody plays, so that what it does to levelling shows.</summary>
    public static void Evening(Adventure a, int ride)
    {
        a.Day = () => 740000 + ride; var c = a.Hero.Counts;
        for (int i = 0; i < 45; i++) { c["chess tried"] = c.GetValueOrDefault("chess tried") + 1; c["chess rating"] = Math.Min(2050, 800 + c["chess tried"]); a.ChessSolved(ChessDeeds.Kinds[(ride * 45 + i) % ChessDeeds.Kinds.Length], 1000, true); }
        if (ride % 2 == 0) a.ChessBeat(Players.All[ride / 2 % 8].Id, new[] { 0, 5, 3, 1 }[ride / 2 % 4]);
    }

    public static void Run(Action<bool, string> Is, Diaries diaries, string old)
    {
        List<Event> all = []; int day = 740000; var none = new Dictionary<string, Quest>();
        Adventure With(Hero h) { var a = new Adventure(h, none, 7, null, diaries) { Day = () => day }; a.Session.Seconds = 6000; return a; }
        void Step(Adventure a) { all.Clear(); a.Step(new(0.7f, 85)); all.AddRange(a.News); }
        void Solve(Adventure a, string kind, int times = 1, bool clean = true) { for (int i = 0; i < times; i++) a.ChessSolved(kind, 800, clean); }
        int Coins(Hero h) => h.Has("coins");

        // told by the next step, once, and beaten twice is had once
        var h = new Hero(); var a = With(h); Step(a); double cooking = h.Points[(int)Skill.Cooking]; a.ChessBeat("chicken", 0); Is(a.News.All(e => e.What != What.Feat), "the board's news stands where the next step wipes it away");
        Step(a); Is(all.Count(e => e is { What: What.Feat, Who: "trophy_chicken", Count: 1 }) == 1 && h.Got.Contains("trophy_chicken") && h.Counts["chess beat chicken"] == 1, "no trophy for the first win"); double taught = h.Points[(int)Skill.Cooking] - cooking; Is(taught > 0 && taught <= Levels.Rate(1) + 1, $"the champion teaches {taught:0} points");
        Step(a); Is(all.All(e => e.What != What.Feat), "a trophy is told twice"); for (int i = 0; i < 50; i++) a.ChessBeat("chicken", 0); Step(a); Is(all.All(e => e.What is not (What.Feat or What.Drop or What.Level)) && h.Points[(int)Skill.Cooking] - cooking == taught && h.Counts["chess won"] == 51, "the champion can be farmed");
        // the day's three: paid once, whatever comes after, and again tomorrow; a clock set back pays nothing
        int coins = Coins(h); Solve(a, "fork", 2); Is(Coins(h) == coins && ChessDeeds.Today(h, day) == (2, false), "two of three"); Solve(a, "pin", 1, false); int pay = Coins(h) - coins; Is(pay == ChessDeeds.Pays(h) && pay is > 0 and <= 100 && ChessDeeds.Today(h, day) == (3, true), $"the day's set pays {pay}"); Step(a); Is(all.Count(e => e.What == What.Daily && e.Count == pay) == 1, "nobody tells of the day's set");
        Solve(a, "fork", 40); Is(Coins(h) == coins + pay, "a day pays twice"); day--; Solve(a, "fork", 5); Is(Coins(h) == coins + pay, "yesterday pays again"); day += 2; Solve(a, "fork", 3); Is(Coins(h) == coins + 2 * pay && h.Counts["chess days"] == 2 && ChessDeeds.Today(h, day + 1) == (0, false), "tomorrow pays nothing");
        // runs, kinds, ratings
        Is(h.Counts["chess longest"] >= 40 && h.Counts["chess solved"] == 51 && h.Counts["chess solved fork"] == 50 && h.Got.Contains("chess fork") && !h.Got.Contains("chess pin") && h.Has("bell_pawn") == 1 && h.Show("bell_pawn"), "counting puzzles"); Solve(a, "pin", 1, false); Is(!h.Counts.ContainsKey("chess run"), "help doesn't end a run");
        h.Counts["chess rating"] = 1450; h.Counts["chess tried"] = 5; Solve(a, "pin"); Is(ChessDeeds.Best(h) == 0 && !h.Titles(diaries).Contains(ChessDeeds.Ranks[0].Title), "a rating that is still a guess counts"); h.Counts["chess tried"] = 30; Solve(a, "pin"); Step(a); Is(ChessDeeds.Best(h) == 1450 && all.Count(e => e.What == What.Titled) == 3 && h.Titles(diaries).Count(t => ChessDeeds.Ranks.Any(r => r.Title == t)) == 3, "titles by rating");
        h.Counts["chess rating"] = 900; Solve(a, "pin"); Is(ChessDeeds.Best(h) == 1450, "a title is taken away again");
        // everything there is, and once more: nothing new
        void Everything() { foreach (string k in ChessDeeds.Kinds) Solve(a, k, 100); foreach (var p in Players.All) a.ChessBeat(p.Id, 1); a.ChessBeat("duck", 3); }
        h.Counts["chess rating"] = 2100; Everything(); for (int i = 0; i < 40; i++) { day++; Solve(a, "fork", 3); } for (int i = 0; i < 45; i++) Step(a);
        Is(ChessDeeds.Feats.All(f => h.Got.Contains(f.Id)) && ChessDeeds.Next(h) == null && Log.Done(h, Log.Chess) is var (got, of) && got == of && h.Titles().Contains(ChessDeeds.All), "not everything can be had: " + string.Join(", ", ChessDeeds.Feats.Where(f => !h.Got.Contains(f.Id)).Select(f => f.Id)));
        Is(diaries.All.Where(c => c.Area == "chess").All(c => Diaries.Done(h, c)), "the chess diary has no end"); Is(h.Lamps.Sum() == h.Lamps[0], "chess gives more than small lamps");
        // all lessons of chess together, in minutes of riding: three quarters of an hour at most, once, beside a hundred hours to the last boss
        double lessons = h.Lamps.Select((n, k) => n * (double)Lamps.Minutes(k)).Sum() + ChessDeeds.Feats.Count(f => f.Taught != null); Console.WriteLine($"All that chess ever teaches is worth {lessons:0} minutes of riding"); Is(lessons <= 45, "chess levels");
        int lamps = h.Lamps.Sum(); double points = h.Points.Sum(); coins = Coins(h); h.Counts["chess day"] = day; h.Counts["chess today"] = 3; Everything(); Is(h.Lamps.Sum() == lamps && h.Points.Sum() == points && Coins(h) == coins && ChessDeeds.Feats.All(f => !Items.All.ContainsKey(f.Id) || h.Has(f.Id) == 1), "chess can be farmed");

        // the log stands as it stood: chess counts for no rank, no total and no luck, and what it gives is asked for nowhere else
        var pages = Log.Pages.Where(p => !p.Aside).ToArray(); Is(Log.All == pages.Sum(p => p.Entries.Length) && Log.Ranks[^1].Count == Log.All, "the log asks for chess"); var full = new Hero(); foreach (var p in pages) foreach (var e in p.Entries) full.Got.Add(e.Id); Is(Log.RankOf(full) == Log.Ranks.Length, "whoever had everything has it no longer");
        int rank = Log.RankOf(full); foreach (var f in ChessDeeds.Feats) full.Got.Add(f.Id); Is(Log.RankOf(full) == rank && Log.Done(full) == (Log.All, Log.All), "chess fills the log"); var only = new Hero(); foreach (var f in ChessDeeds.Feats) only.Got.Add(f.Id); Is(Log.RankOf(only) == 0 && Log.Have(only) == 0 && only.Luck == 1, "chess alone brings a rank");
        // an old save, and one with all of this in it
        var was = Save.Read(old); Is(Log.Have(was) == was.Got.Count && ChessDeeds.Best(was) == 0 && Log.Done(was, Log.Chess).Have == 0, "an old rider has played chess"); var again = Save.Read(Save.Text(h)); Is(Save.Text(again) == Save.Text(h) && ChessDeeds.Feats.All(f => again.Got.Contains(f.Id)) && again.Counts["chess best"] == 2100, "a save forgets chess");
        // words: short, and nothing said twice
        Is(ChessDeeds.Feats.All(f => f.Name.Split(' ').Length <= 6 && f.How.Split(' ').Length <= 8) && ChessDeeds.Feats.Select(f => f.Name).Distinct().Count() == ChessDeeds.Feats.Length, "names on the chess page"); Is(ChessDeeds.Ranks.Select(r => r.Title).Append(ChessDeeds.All).Concat(Log.Ranks.Select(r => r.Title)).Concat(diaries.All.Select(c => c.Title)).GroupBy(t => t).All(g => g.Count() == 1), "a title is there twice");
        // somebody who only wants to ride and plays meanwhile gets theirs too
        var calm = new Hero(); var b = With(calm); b.Quiet = true; b.ChessBeat("charlie", 5); Is(calm.Got.Contains("trophy_charlie") && calm.Has("flag_fallen") == 1, "nothing for whoever only rides");
    }
}
