using Rider.Rules.Chess;
namespace Rider.Tests;

/// <summary>The puzzles: every one can be played and does what its kind promises, and they are given out sensibly. "chess puzzles FILE" asks the search about each line of a file: tools/chess/puzzles.py does.</summary>
static class PuzzleChecks
{
    static Move M(string s) => Move.Read(s)!.Value;

    public static void Run(Action<bool, string> Is)
    {
        var all = Puzzles.All.ToArray(); Is(all.Length is >= 1900 and <= 2300, $"{all.Length} puzzles"); Is(all.Select(p => p.Id).Distinct().Count() == all.Length, "a puzzle is there twice"); Is(all.Select(p => p.Fen).Distinct().Count() == all.Length, "a position is there twice");
        Is(all.Zip(all.Skip(1)).All(p => p.First.Rating <= p.Second.Rating), "the easiest don't come first"); Is(all.Count(p => p.Rating < 1200) >= all.Length * 0.4f, $"only {all.Count(p => p.Rating < 1200)} below 1200");
        foreach (string kind in ChessDeeds.Kinds) { var own = all.Where(p => p.Kind == kind).ToArray(); Is(own.Length >= 150 && own.Count(p => p.Rating < 1200) >= 30, $"{kind}: {own.Length} puzzles, {own.Count(p => p.Rating < 1200)} below 1200"); }
        foreach (var p in all) if (Wrong(p) is { } why) Is(false, $"puzzle {p.Id}: {why}");
        // the search about some of them; about all when the list is made
        var some = all.Where((_, i) => i % 50 == 25).ToArray(); var doubts = new string?[some.Length]; Parallel.For(0, some.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => doubts[i] = Doubt(some[i]));
        for (int i = 0; i < some.Length; i++) Is(doubts[i] == null, $"puzzle {some[i].Id}: {doubts[i]}");

        // two rooks that mate on the same row: either is right, and it is solved then
        var two = new Puzzle("two", "mate1", 500, "6k1/5ppp/8/8/8/8/1Q3PPP/R5K1 w - - 0 1", [M("a1a8")]); var g = two.Begin(); Is(two.Solves(g, M("a1a8")) && two.Solves(g, M("b2b8")) && !two.Solves(g, M("b2b7")) && !two.Solves(g, M("a1a9".Replace('9', '3'))) && !two.Solves(g, M("g8h8")), "which moves solve a mate in one");
        Is(two.Next(g) == M("a1a8") && !two.Done(g), "a puzzle is solved before it began"); g.Play(M("b2b8")); Is(two.Done(g) && two.Next(g) == null && !two.Solves(g, M("a1a8")), "another mate isn't the end of it");
        var long_ = all.First(p => p.Moves.Length >= 5); g = long_.Begin(); for (int i = 0; i < long_.Moves.Length; i++) { Is(!long_.Done(g) && long_.Next(g) == long_.Moves[i] && long_.Solves(g, long_.Moves[i]) == ((i & 1) == 0), $"puzzle {long_.Id} at {i}"); g.Play(long_.Moves[i]); } Is(long_.Done(g), "a long puzzle doesn't end");

        // damaged files
        Is(Puzzles.Read(["# nothing", "", "a fork 700 | x", "a fork x | f | e2e4", "a spoon 700 | f | e2e4", "a fork 700 | f | e2e4 e7e5", "a fork 700 | f | e2e9", "b pin 900 | f | e2e4", "a fork 700 | f | e2e4 e7e5 d2d4"]).Select(p => p.Id).SequenceEqual(["a", "b"]), "damaged lines");
        Is(Puzzles.Pick([], 800, null, _ => false, 1) == null && Puzzles.Pick(800, "spoon", _ => false, 1) == null && Puzzles.Of("nobody") == null && Puzzles.Of(all[7].Id) == all[7], "asking for what isn't there");

        // giving them out: near the rider, never twice, every kind, the same for the same seed
        foreach (int rating in new[] { 0, 400, 800, 1200, 1600, 2000, 2600 })
        {
            int aim = Math.Clamp(rating, Puzzles.Least, Puzzles.Best) - Puzzles.Kinder; var had = new HashSet<string>(); var kinds = new HashSet<string>(); double off = 0;
            for (ulong i = 0; i < 100; i++) { var p = Puzzles.Pick(rating, null, had.Contains, i)!; Is(had.Add(p.Id), $"{p.Id} comes twice"); kinds.Add(p.Kind); off += Math.Abs(p.Rating - Math.Clamp(aim, all[0].Rating, all[^1].Rating)); }
            if (rating is >= 800 and <= 2000) { Is(off / 100 < 90, $"a rider at {rating} gets puzzles {off / 100:0} beside what fits"); Is(kinds.Count >= 7, $"a rider at {rating} gets only {string.Join(' ', kinds)}"); }
        }
        foreach (string kind in ChessDeeds.Kinds) { var had = new HashSet<string>(); int of = all.Count(p => p.Kind == kind); for (int i = 0; i < of; i++) { var p = Puzzles.Pick(900, kind, had.Contains, (ulong)i)!; Is(p.Kind == kind && had.Add(p.Id), $"{kind}: {p.Kind}, {p.Id}"); } Is(Puzzles.Pick(900, kind, had.Contains, 5)?.Kind == kind, $"{kind} runs out"); }
        Is(Puzzles.Pick(900, "any", _ => false, 77) == Puzzles.Pick(900, null, _ => false, 77), "the same seed gives another puzzle");

        // ratings find a rider, and move the right way
        Is(Puzzles.Rate(800, 800, true, 0) > Puzzles.Rate(800, 800, true, 50) && Puzzles.Rate(800, 800, true, 50) > 800 && Puzzles.Rate(800, 800, false, 50) < 800 && Puzzles.Rate(2000, 400, true, 99) == 2001 && Puzzles.Rate(800, 2300, false, 99) == 799 && Puzzles.Rate(400, 400, false, 0) == 400, "how a rating moves");
        foreach (int truth in new[] { 600, 1000, 1500, 2000 })
        {
            var luck = new Random(truth); var had = new HashSet<string>(); int rating = Puzzles.First, good = 0; double late = 0;
            for (int i = 0; i < 300; i++) { var p = Puzzles.Pick(rating, null, had.Contains, (ulong)i)!; had.Add(p.Id); bool solved = luck.NextDouble() < 1 / (1 + Math.Pow(10, (p.Rating - truth) / 400.0)); rating = Puzzles.Rate(rating, p.Rating, solved, i); if (i >= 100) { late += rating / 200.0; if (solved) good++; } }
            Is(Math.Abs(late - truth) < 110 && good is > 110 and < 170, $"a rider of {truth} is rated {late:0} and solves {good / 2} of a hundred");
        }
    }

    /// <summary>What the rules have against a puzzle; null when nothing.</summary>
    static string? Wrong(Puzzle p)
    {
        Match g; try { g = p.Begin(); } catch (FormatException e) { return e.Message; }
        if (p.Rating is < 350 or > 2400) return "rated " + p.Rating; if (p.Asks > 4 || (p.Moves.Length & 1) == 0) return $"{p.Moves.Length} half moves"; if (g.Outcome != Outcome.Open) return "over before it begins";
        bool promotes = false;
        for (int i = 0; i < p.Moves.Length; i++)
        {
            var m = p.Moves[i]; if (!g.Legal().Contains(m)) return $"{m} can't be played"; var man = g.Now[m.From].Man;
            if ((i & 1) == 0)
            {
                if (i == 0 && man == Man.Pawn && g.Now.Takes(m) && g.Now[m.To].Man == Man.None) return "begins in passing, and nobody saw the pawn jump";
                if (m.Promotes is not (Man.None or Man.Queen)) return "becomes no queen"; promotes |= m.Promotes != Man.None;
                // one piece of its sort that gets there, so that "knight takes f6" is enough to say
                if (man is not (Man.Pawn or Man.King) && g.Legal().Exists(o => o.To == m.To && o.From != m.From && g.Now[o.From].Man == man)) return $"two could play {g.San(m)}";
                if (p.Kind == "hanging" && i == 0 && !g.Now.Takes(m)) return "takes nothing";
            }
            g.Play(m);
        }
        if (p.Kind.StartsWith("mate") && (g.Why != "checkmate" || p.Asks != p.Kind[4] - '0')) return "no " + p.Kind;
        return p.Kind == "promotion" && !promotes ? "no pawn arrives" : g.Outcome == Outcome.Draw ? "ends in a draw" : null;
    }

    static double Chance(int score) => score > Search.Sure ? 1 : score < -Search.Sure ? -1 : 2 / (1 + Math.Exp(-0.004 * score)) - 1;
    /// <summary>What the search has against a puzzle: another move of the rider's is nearly as good. Null when each of theirs is clearly the best there is.</summary>
    static string? Doubt(Puzzle p)
    {
        const double Clear = 0.22; var g = p.Begin(); bool mates = p.Kind.StartsWith("mate");
        // for whoever has just moved
        int Worth(Move m, int nodes) { var c = g.Copy(); c.Play(m); return c.Outcome == Outcome.Draw ? 0 : c.Outcome != Outcome.Open ? Search.Mate : -Mind.Think(c, new(40, nodes), 1).Score; }
        for (int i = 0; i < p.Moves.Length; i++)
        {
            var right = p.Moves[i]; if ((i & 1) != 0) { g.Play(right); continue; }
            int own = Worth(right, 150000); if (mates && own <= Search.Sure) return $"{g.San(right)} is no mate that we see";
            foreach (var m in g.Legal())
            {
                if (m == right || m.From == right.From && m.To == right.To) continue;
                bool Near(int nodes) { int s = Worth(m, nodes); return mates ? s > Search.Sure && !p.Solves(g, m) : Chance(own) - Chance(s) < Clear && !p.Solves(g, m); }
                if (Near(4000) && Near(150000)) return $"{g.San(m)} is as good as {g.San(right)} ({Worth(m, 150000)} and {own})";
            }
            g.Play(right);
        }
        return null;
    }

    /// <summary>One line for each puzzle of a file, as they are done: "id ok" or "id" and what is wrong with it.</summary>
    public static int Judge(string file)
    {
        var all = Puzzles.Read(File.ReadLines(file)); object door = new();
        Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = 3 }, p => { string said = Wrong(p) ?? Doubt(p) ?? "ok"; lock (door) Console.WriteLine($"{p.Id} {said}"); });
        return 0;
    }
}
