using Rider.Rules.Chess;
namespace Rider.Tests;

/// <summary>Chess: the rules against known counts and by hand, saves, and what each player of Varrock must be able to do.</summary>
static class ChessChecks
{
    static long Count(Position p, int depth)
    {
        Span<Move> list = stackalloc Move[Position.Most]; int n = p.Moves(list); if (depth == 1) return n;
        long all = 0; for (int i = 0; i < n; i++) { p.Make(list[i], out var undo); all += Count(p, depth - 1); p.Unmake(list[i], undo); }
        return all;
    }
    static Move M(string s) => Move.Read(s)!.Value;
    static Match Of(string fen, string moves = "") { var m = new Match(Position.Fen(fen)); foreach (string s in moves.Split(' ', StringSplitOptions.RemoveEmptyEntries)) if (!m.Play(M(s))) throw new InvalidOperationException($"{s} in {fen}"); return m; }
    static bool May(string fen, string move) => Position.Fen(fen).Legal().Contains(M(move));

    public static void Run(Action<bool, string> Is)
    {
        Rules(Is); Games(Is);
    }

    static void Rules(Action<bool, string> Is)
    {
        // how many games of so many half moves there are: known for these positions, and wrong with nearly any mistake
        (string Fen, long[] Counts)[] known =
        [
            (Position.First, [20, 400, 8902, 197281, 4865609]),
            ("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", [48, 2039, 97862, 4085603]),
            ("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", [14, 191, 2812, 43238, 674624]),
            ("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", [6, 264, 9467, 422333]),
            ("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", [44, 1486, 62379, 2103487]),
            ("r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10", [46, 2079, 89890, 3894594]),
        ];
        foreach (var (fen, counts) in known)
        {
            var p = Position.Fen(fen); Is(p.Fen() == fen, $"{fen} is written as {p.Fen()}"); Is(p.Legal().Count == counts[0], $"{fen}: {p.Legal().Count} moves");
            for (int d = 1; d <= counts.Length; d++) { long n = Count(p, d); Is(n == counts[d - 1], $"{fen}: {n} games of {d} half moves, not {counts[d - 1]}"); }
            Is(p.Fen() == fen && p.Key == p.Fresh(), $"{fen}: counting leaves {p.Fen()}");
        }

        // castling
        const string open = "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1";
        Is(May(open, "e1g1") && May(open, "e1c1") && May(open.Replace(" w ", " b "), "e8g8") && May(open.Replace(" w ", " b "), "e8c8"), "nobody may castle");
        Is(!May("4k3/8/8/8/5r2/8/8/R3K2R w KQ - 0 1", "e1g1") && May("4k3/8/8/8/5r2/8/8/R3K2R w KQ - 0 1", "e1c1"), "castles through an attack");
        Is(!May("4k3/8/8/8/4r3/8/8/R3K2R w KQ - 0 1", "e1g1") && !May("4k3/8/8/8/4r3/8/8/R3K2R w KQ - 0 1", "e1c1"), "castles out of check");
        Is(!May("4k3/8/8/8/6r1/8/8/R3K2R w KQ - 0 1", "e1g1") && !May("4k3/8/8/8/2r5/8/8/R3K2R w KQ - 0 1", "e1c1"), "castles into check");
        Is(May("4k3/8/8/8/1r6/8/8/R3K2R w KQ - 0 1", "e1c1") && May("4k3/8/8/8/r6r/8/8/R3K2R w KQ - 0 1", "e1c1"), "only the king's own way must be safe");
        Is(!May("4k3/8/8/8/8/8/8/RN2K1NR w KQ - 0 1", "e1c1") && !May("4k3/8/8/8/8/8/8/RN2K1NR w KQ - 0 1", "e1g1"), "castles over a knight");
        var c = Of(open, "e1g1"); Is(c.Now.Fen() == "r3k2r/8/8/8/8/8/8/R4RK1 b kq - 1 1", "castling short: " + c.Now.Fen()); c.Back(); c.Play(M("e1c1")); Is(c.Now.Fen() == "r3k2r/8/8/8/8/8/8/2KR3R b kq - 1 1", "castling long: " + c.Now.Fen());
        foreach (var (moves, left) in new[] { ("e1e2 e8e7 e2e1 e7e8", "-"), ("h1h2 h8h7 h2h1 h7h8", "Qq"), ("a1a2 a8a7 a2a1 a7a8", "Kk"), ("h1h8", "Qq"), ("a1a8", "Kk") })
        {
            var m = Of(open, moves); string got = m.Now.Fen().Split(' ')[2]; Is(got == left, $"after {moves} the rights are {got}"); while (m.Back()) { } Is(m.Now.Fen() == open, "rights don't come back");
        }
        Is(!May("4k3/8/8/8/8/8/8/R3K2R w - - 0 1", "e1g1") && Position.Fen("4k3/8/8/8/8/8/8/4K2R w KQkq - 0 1").Fen().Contains(" K "), "castles without the right");

        // in passing
        var e = Of("4k3/2p5/8/3P4/8/8/8/4K3 b - - 0 1", "c7c5"); Is(e.Now.Fen() == "4k3/8/8/2pP4/8/8/8/4K3 w - c6 0 2" && e.Now.Takes(M("d5c6")) && e.San(M("d5c6")) == "dxc6", "no pawn is taken in passing");
        e.Play(M("d5c6")); Is(e.Now.Fen() == "4k3/8/2P5/8/8/8/8/4K3 b - - 0 2" && e.Taken(false).SequenceEqual([Man.Pawn]), "taken in passing: " + e.Now.Fen()); e.Back(); Is(e.Now.Fen() == "4k3/8/8/2pP4/8/8/8/4K3 w - c6 0 2", "not taken back in passing");
        e.Play(M("e1e2")); e.Play(M("e8e7")); Is(!e.Play(M("d5c6")), "in passing a move too late");
        Is(!May("8/8/8/K2pP2r/8/8/8/4k3 w - d6 0 1", "e5d6"), "two men leave the row and the king stands in check");
        Is(Position.Fen("8/8/8/K2pP2r/8/8/8/4k3 w - d6 0 1").Fen().Contains(" - - "), "a pawn is said to be there for the taking that isn't");
        Is(!May("4r1k1/8/8/3pP3/8/8/8/4K3 w - d6 0 1", "e5d6") && !May("6k1/8/5b2/3pP3/8/2K5/8/8 w - d6 0 1", "e5d6") && May("6k1/2b5/8/3pP3/5K2/8/8/8 w - d6 0 1", "e5d6"), "pinned pawns in passing");
        Is(May("8/8/8/2k5/3Pp3/8/8/4K3 b - d3 0 1", "e4d3"), "the pawn that gives check may be taken in passing");
        Is(May("k7/8/8/8/3pP3/8/8/K7 b - e3 0 1", "d4e3"), "black takes nothing in passing");

        // a pawn arrives
        var arrives = Position.Fen("1n2k3/P7/8/8/8/8/8/4K3 w - - 0 1").Legal().Where(m => m.From == Move.Square("a7")).Select(m => m.ToString()).Order(StringComparer.Ordinal);
        Is(string.Join(' ', arrives) == "a7a8b a7a8n a7a8q a7a8r a7b8b a7b8n a7b8q a7b8r", "a pawn arrives as " + string.Join(' ', arrives));
        foreach (var (move, san, fen) in new[] { ("a7a8q", "a8=Q", "Qn2k3/8/8/8/8/8/8/4K3 b - - 0 1"), ("a7b8q", "axb8=Q+", "1Q2k3/8/8/8/8/8/8/4K3 b - - 0 1"), ("a7b8r", "axb8=R+", "1R2k3/8/8/8/8/8/8/4K3 b - - 0 1"), ("a7a8b", "a8=B", "Bn2k3/8/8/8/8/8/8/4K3 b - - 0 1"), ("a7b8n", "axb8=N", "1N2k3/8/8/8/8/8/8/4K3 b - - 0 1") })
        {
            var m = Of("1n2k3/P7/8/8/8/8/8/4K3 w - - 0 1"); Is(m.San(M(move)) == san, $"{move} is written {m.San(M(move))}"); m.Play(M(move)); Is(m.Now.Fen() == fen, $"{move} gives {m.Now.Fen()}"); m.Back(); Is(m.Now.Fen() == "1n2k3/P7/8/8/8/8/8/4K3 w - - 0 1", $"{move} isn't taken back");
        }
        Is(!new Match(Position.Fen("4k3/P7/8/8/8/8/8/4K3 w - - 0 1")).Play(M("a7a8")), "a pawn stays one on the last row"); Is(!May("4k3/P7/8/8/8/8/8/4K3 w - - 0 1", "e1e2q"), "a king becomes a queen");

        // how games end
        void Ends(string fen, string moves, Outcome how, string why) { var m = Of(fen, moves); Is(m.Outcome == how && m.Why == why && (how == Outcome.Open) == (m.Legal().Count > 0), $"{fen} {moves}: {m.Outcome}, {m.Why}"); if (moves != "") { m.Back(); Is(m.Outcome == Outcome.Open && m.Why == "" && m.Legal().Count > 0, "a game taken back is still over"); } }
        Ends(Position.First, "f2f3 e7e5 g2g4 d8h4", Outcome.Black, "checkmate"); Ends("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1", "a1a8", Outcome.White, "checkmate");
        Ends("7k/8/6K1/8/8/8/8/5Q2 w - - 0 1", "f1f7", Outcome.Draw, "stalemate"); Ends("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1", "", Outcome.Draw, "stalemate");
        Ends("6k1/5ppp/8/8/8/8/8/R3K3 w - - 99 80", "a1a8", Outcome.White, "checkmate"); Ends("6k1/5ppp/8/8/8/8/8/R3K3 w - - 99 80", "a1a7", Outcome.Draw, "fifty moves"); Ends("6k1/5ppp/8/8/8/8/8/R3K3 w - - 98 80", "a1a7", Outcome.Open, ""); Ends("6k1/5ppp/8/8/8/8/7P/R3K3 w - - 99 80", "h2h3", Outcome.Open, "");
        Ends("4k3/8/8/8/8/8/4p3/4K3 w - - 0 1", "e1e2", Outcome.Draw, "too few pieces"); Ends("4k3/8/8/8/8/8/3Np3/4K3 w - - 0 1", "e1e2", Outcome.Draw, "too few pieces");
        Ends("4k1b1/8/8/8/8/8/4p3/4KB2 w - - 0 1", "e1e2", Outcome.Draw, "too few pieces"); Ends("4kb2/8/8/8/8/8/4p3/4KB2 w - - 0 1", "e1e2", Outcome.Open, "");
        foreach (string few in new[] { "4k3/8/8/8/8/8/8/3NKN2 w - - 0 1", "4kn2/8/8/8/8/8/8/3NK3 w - - 0 1", "4k3/8/8/8/8/8/P7/4K3 w - - 0 1", "4k3/8/8/8/8/8/8/3RK3 w - - 0 1", "4k3/8/8/8/8/8/8/3BKN2 w - - 0 1" }) Ends(few, "", Outcome.Open, "");
        // knights go out and home again: the third time ends it, not the second
        Ends(Position.First, "g1f3 g8f6 f3g1 f6g8 g1f3 g8f6 f3g1", Outcome.Open, ""); Ends(Position.First, "g1f3 g8f6 f3g1 f6g8 g1f3 g8f6 f3g1 f6g8", Outcome.Draw, "repetition");
        // it isn't the same position when somebody could still castle the first time ...
        Ends("4k3/8/8/8/8/8/p7/4K2R w K - 0 1", "e1e2 e8e7 e2e1 e7e8 e1e2 e8e7 e2e1 e7e8", Outcome.Open, ""); Ends("4k3/8/8/8/8/8/p7/4K2R w K - 0 1", "e1e2 e8e7 e2e1 e7e8 e1e2 e8e7 e2e1 e7e8 e1e2", Outcome.Draw, "repetition");
        // ... or take in passing; but a jump that nobody could answer so counts
        Ends("4k3/2p5/8/3P4/8/8/8/4K3 b - - 0 1", "c7c5 e1e2 e8e7 e2e1 e7e8 e1e2 e8e7 e2e1 e7e8", Outcome.Open, ""); Ends("4k3/2p5/8/7P/8/8/8/4K3 b - - 0 1", "c7c5 e1e2 e8e7 e2e1 e7e8 e1e2 e8e7 e2e1 e7e8", Outcome.Draw, "repetition");
        var over = Of(Position.First, "f2f3 e7e5 g2g4 d8h4"); Is(!over.Play(M("a2a3")) && over.Moves[^1].San == "Qh4#", "play goes on after mate"); over.Resign(true); Is(over.Why == "checkmate", "gives up after mate");
        var gave = Of(Position.First, "e2e4"); gave.Resign(false); Is(gave.Outcome == Outcome.White && gave.Why == "resigned" && !gave.Play(M("e7e5")), "giving up"); Is(gave.Back() && gave.Outcome == Outcome.Open && gave.Moves.Count == 1 && gave.Back() && !gave.Back(), "giving up isn't taken back");

        // moves as players write them
        foreach (var (fen, move, san) in new[]
        {
            ("4k3/8/8/8/8/8/8/N3K1N1 w - - 0 1", "g1f3", "Nf3"), ("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1", "b1d2", "Nbd2"), ("4k3/8/8/8/8/1N6/8/1N2K3 w - - 0 1", "b1d2", "N1d2"), ("4k3/8/8/1N6/8/1N3N2/8/4K3 w - - 0 1", "b3d4", "Nb3d4"),
            ("6k1/8/8/8/7Q/8/8/K3Q2Q w - - 0 1", "h1e4", "Qh1e4"), ("k7/8/8/3R3R/8/8/8/K7 w - - 0 1", "d5f5", "Rdf5"), ("4k3/8/8/8/1b6/2N5/8/4K1N1 w - - 0 1", "g1e2", "Ne2"),
            (open, "e1g1", "O-O"), (open, "e1c1", "O-O-O"), ("5k2/8/8/8/8/8/8/4K2R w K - 0 1", "e1g1", "O-O+"), ("4k3/8/8/3p4/4P3/8/8/4K3 w - - 0 1", "e4d5", "exd5"), ("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1", "a1a8", "Ra8#"), (open, "a1a8", "Rxa8+"),
        }) { string got = Of(fen).San(M(move)); Is(got == san, $"{move} in {fen} is written {got}, not {san}"); }

        // what lies beside the board
        var beside = Of("rnbqkbnr/Pppppppp/8/8/8/8/1PPPPPPP/RNBQKBNR w KQkq - 0 1", "a7b8q a8b8 a1a7 b8a8 a7a8"); Is(beside.Taken(false).SequenceEqual([Man.Rook, Man.Knight]) && beside.Taken(true).SequenceEqual([Man.Pawn]), $"beside the board: {string.Join(' ', beside.Taken(false))}; {string.Join(' ', beside.Taken(true))}");

        // saves
        Is(Match.Read("") is { Moves.Count: 0, Outcome: Outcome.Open } && new Match().Text() == "", "an empty game");
        foreach (string bad in new[] { "e2e5", "e2e4 e2e4", "e2e4 e7", "hello", "e2e4 e7e5x", "from:nonsense", "from:8/8/8/8/8/8/8/8_w_-_-_0_1 e2e4", "e2e4 white-resigns e7e5", "white-resigns white-resigns", "f2f3 e7e5 g2g4 d8h4 a2a3", "f2f3 e7e5 g2g4 d8h4 white-resigns", "e2e4\0" }) Is(Match.Read(bad) == null, $"\"{bad}\" is read as a game");
        foreach (string bad in new[] { "", "x", "8/8/8/8/8/8/8/8 w - - 0 1", "4k3/8/8/8/8/8/8/4K2 w - - 0 1", "4k3/8/8/8/8/8/8/4K33 w - - 0 1", "P3k3/8/8/8/8/8/8/4K3 w - - 0 1", "4k3/8/8/8/8/8/4R3/4K3 w - - 0 1", "4k3/8/8/8/8/8/8/4K3 x - - 0 1", "4k3/8/8/8/8/8/8/4K3 w A - 0 1", "4k3/8/8/8/8/8/8/4K3 w - z9 0 1", "4k3/8/8/8/8/8/8/4K3 w - - a 1" })
        { bool threw = false; try { Position.Fen(bad); } catch (FormatException) { threw = true; } Is(threw, $"\"{bad}\" is read as a position"); }
    }

    /// <summary>Games of moves drawn by lot: what is carried along must be what a fresh look finds, and everything comes back.</summary>
    static void Games(Action<bool, string> Is)
    {
        var ends = new Dictionary<string, int>(); int all = 0; long moves = 0; object door = new();
        Parallel.For(0, 4000, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
        {
            var luck = new Random(i); var m = new Match(); var fens = new List<string> { m.Now.Fen() }; var wrong = new List<string>();
            while (m.Outcome == Outcome.Open)
            {
                var legal = m.Legal(); var move = legal[luck.Next(legal.Count)]; var loud = legal.Where(m.Now.Takes).ToList(); if (loud.Count > 0 && luck.Next(3) == 0) move = loud[luck.Next(loud.Count)];
                Span<Move> some = stackalloc Move[Position.Most]; int n = m.Now.Moves(some, true); var want = legal.Where(x => x.Promotes == Man.Queen || x.Promotes == Man.None && m.Now.Takes(x)).ToHashSet();
                if (!m.Now.Check && !want.SetEquals(some[..n].ToArray())) wrong.Add($"{m.Now}: what takes something is {string.Join(' ', some[..n].ToArray())}, not {string.Join(' ', want)}");
                if (!m.Play(move)) wrong.Add("a legal move isn't played");
                var fresh = Position.Fen(m.Now.Fen()); fens.Add(m.Now.Fen());
                if (fresh.Fen() != fens[^1] || fresh.Key != m.Now.Key || m.Now.Key != m.Now.Fresh() || !fresh.Legal().ToHashSet().SetEquals(m.Now.Legal())) wrong.Add($"{fens[^1]} is another one when read");
            }
            string text = m.Text(); var back = Match.Read(text); if (back == null || back.Text() != text || back.Now.Fen() != m.Now.Fen() || back.Outcome != m.Outcome || back.Why != m.Why || !back.Moves.SequenceEqual(m.Moves)) wrong.Add("a save is another game");
            if (Match.Read(text[..^1]) is { } cut && cut.Moves.Count != m.Moves.Count) wrong.Add("a save cut short is read");
            if (i % 10 == 0) for (int k = fens.Count - 2; k >= 0; k--) if (!m.Back() || m.Now.Fen() != fens[k] || m.Now.Key != m.Now.Fresh() || m.Outcome != Outcome.Open) { wrong.Add($"taken back to {m.Now}, not {fens[k]}"); break; }
            lock (door) { all++; moves += fens.Count - 1; string why = back?.Why ?? "?"; ends[why] = ends.GetValueOrDefault(why) + 1; foreach (string w in wrong.Take(2)) Is(false, w); }
        });
        Is(ends.Keys.Count(k => k is "checkmate" or "stalemate" or "repetition" or "fifty moves" or "too few pieces") == 5 && ends.Count == 5, "games by lot end only so: " + string.Join(", ", ends));
    }
}

static class Ladder { public static int Run(string[] args) => 0; }
