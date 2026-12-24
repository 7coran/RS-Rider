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
        Rules(Is); Games(Is); Thinking(Is); People(Is); ChessClocks.Run(Is);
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

    static string Turned(string fen)
    {
        var part = fen.Split(' '); string rows = string.Join('/', part[0].Split('/').Reverse()); string Swap(string x) => string.Concat(x.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)));
        return $"{Swap(rows)} {(part[1] == "w" ? "b" : "w")} {(part[2] == "-" ? "-" : string.Concat(Swap(part[2]).Order()))} {(part[3] == "-" ? "-" : $"{part[3][0]}{(char)('1' + '8' - part[3][1])}")} {part[4]} {part[5]}";
    }
    /// <summary>Two play one game to its end.</summary>
    public static Match Between(Manner white, Manner black, ulong seed, string fen = Position.First, int most = 400)
    {
        var m = new Match(Position.Fen(fen)); while (m.Outcome == Outcome.Open && m.Moves.Count < most) m.Play(Mind.Think(m, m.Now.WhiteMoves ? white : black, seed).Move); return m;
    }
    static Manner Of(int level) => Players.All[level - 1].Manner;

    static void Thinking(Action<bool, string> Is)
    {
        Is(Openings.Count > 300, "few openings: " + Openings.Count);
        // black judges as white does
        var judge = new Judge(); var luck = new Random(3); var some = new List<string>();
        for (int i = 0; i < 300; i++)
        {
            var m = new Match(); int n = luck.Next(6, 90); while (n-- > 0 && m.Outcome == Outcome.Open) m.Play(m.Legal()[luck.Next(m.Legal().Count)]); if (m.Outcome == Outcome.Open) some.Add(m.Now.Fen());
        }
        foreach (string fen in some) for (int i = 1; i < 9; i++)
        {
            var p = Position.Fen(fen); var q = Position.Fen(Turned(fen)); var manner = Of(i) with { Luck = 0 }; judge.Is(p.Side, manner, 0); int a = judge.Of(p); judge.Is(q.Side, manner, 0); int b = judge.Of(q); Is(a == b, $"{Players.All[i - 1].Name} judges {fen} as {a}, turned round as {b}"); if (a != b) break;
        }
        // exchanges
        foreach (var (fen, move, worth) in new[] { ("4k3/8/3p4/4p3/8/8/4R3/4K3 w - - 0 1", "e2e5", -400), ("4k3/8/8/4p3/8/8/4R3/4K3 w - - 0 1", "e2e5", 100), ("4k3/4r3/8/4p3/8/8/4R3/4R1K1 w - - 0 1", "e2e5", 100), ("4k3/8/3p4/4r3/8/2N5/1B6/4K3 w - - 0 1", "c3e4", -325), ("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1", "e5d6", 100) })
        { int got = Judge.Exchange(Position.Fen(fen), M(move)); Is(got == worth, $"the exchange {move} in {fen} is worth {got}, not {worth}"); }

        // mates further on: seen, told in the right number of moves, and carried through against the best answers
        foreach (var (fen, moves) in new[] { ("kbK5/pp6/1P6/8/8/8/8/R7 w - - 0 1", 2), ("r5rk/5p1p/5R2/4B3/8/8/7P/7K w - - 0 1", 3), ("7k/8/8/8/8/8/R7/1R2K3 w - - 0 1", 2) })
            foreach (var manner in new[] { Of(7), Of(8), Players.Helper })
            {
                var t = Mind.Think(Of(fen), manner, 1); Is(t.Mate == moves, $"{fen}: mate in {t.Mate}, not {moves} ({t.Move}, {t.Score}, {t.Depth} deep)");
                var m = Between(manner, Players.Helper, 1, fen, 60); Is(m.Why == "checkmate" && m.Moves.Count == moves * 2 - 1, $"{fen}: {m.Why} after {m.Moves.Count} half moves");
            }
        Is(Mind.Think(Of("k7/8/2K5/8/8/8/8/1Q6 b - - 0 1"), Of(8), 1).Mate < 0, "nobody sees their own mate coming");
        Is(Mind.Think(Of("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1"), Of(8), 1) is { Mate: 1 }, "mate in one");
        // a draw is better than losing: the last chance is to give check for ever
        var ever = Mind.Think(Of("6k1/5ppp/8/8/4Q3/7P/1q3PP1/1r4K1 w - - 0 1"), Of(8), 1); Is(ever.Move == M("g1h2") || ever.Mate > 0, $"in check: {ever.Move}");

        // the same again, wherever it is asked; nothing is changed by thinking; whoever is stopped answers at once
        foreach (var player in Players.All)
        {
            var m = Match.Read("e2e4 c7c5 g1f3 d7d6 d2d4 c5d4 f3d4 g8f6 b1c3 a7a6 h2h3 e7e5 d4b3 h7h6 f1d3 b8c6 e1g1")!; string text = m.Text(), fen = m.Now.Fen(); var one = Mind.Think(m, player.Manner, 77); for (int i = 0; i < 3; i++) Mind.Think(m, Of(8 - i), 5);
            Is(m.Text() == text && m.Now.Fen() == fen, $"{player.Name} moves the men while thinking"); var two = Mind.Think(m.Copy(), player.Manner, 77); Is(one == two, $"{player.Name} plays {one.Move} and then {two.Move}"); Is(m.Legal().Contains(one.Move), $"{player.Name} plays {one.Move}");
            using var stop = new CancellationTokenSource(); stop.Cancel(); Is(m.Legal().Contains(Mind.Think(m, player.Manner with { Mates = false }, 9, stop.Token).Move), $"{player.Name} has no move when stopped");
        }
        var endless = new Manner(60, int.MaxValue); using (var stop = new CancellationTokenSource())
        {
            var t = Task.Run(() => Mind.Think(new Match(), endless, 1, stop.Token)); Thread.Sleep(150); var clock = System.Diagnostics.Stopwatch.StartNew(); stop.Cancel(); t.Wait(); Is(clock.ElapsedMilliseconds < 60, $"stopped only after {clock.ElapsedMilliseconds} ms");
        }
        var quiet = Match.Read("d2d4 g8f6 c2c4 e7e6 h2h3 b8c6 a2a3 a7a6")!; Mind.Think(quiet, Of(8), 3); long before = GC.GetAllocatedBytesForCurrentThread(); var long1 = Mind.Think(quiet, Of(8), 4); long used = GC.GetAllocatedBytesForCurrentThread() - before; Is(used < 20000 && long1.Nodes > 50000, $"{used} bytes for {long1.Nodes} positions");
    }

    static void People(Action<bool, string> Is)
    {
        Is(Players.All.Length == 8 && Players.All.Select(p => p.Id).Distinct().Count() == 8 && Players.All.Select((p, i) => p.Level == i + 1 && p.Line.Length is > 0 and < 90 && Players.Of(p.Id) == p).All(x => x), "the list of players");
        // a mate in one is given by everybody but the chicken, whatever else hangs
        var luck = new Random(11); int asked = 0;
        while (asked < 60)
        {
            var m = new Match(); while (m.Outcome == Outcome.Open)
            {
                var mates = m.Legal().Where(x => { var p = m.Now.Copy(); p.Play(x); return p.Check && p.Legal().Count == 0; }).ToList();
                if (mates.Count > 0) { asked++; for (int i = 2; i < 9; i++) for (ulong seed = 0; seed < 3; seed++) { var t = Mind.Think(m, Of(i), seed); Is(mates.Contains(t.Move) && t.Mate == 1, $"{Players.All[i - 1].Name} misses mate in {m.Now}"); } break; }
                m.Play(m.Legal()[luck.Next(m.Legal().Count)]);
            }
        }
        // queen or rook and king against a king that is defended as well as can be
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 4 * 2 * 12, new ParallelOptions { MaxDegreeOfParallelism = 3 }, k =>
        {
            int level = 5 + k % 4; string man = k / 4 % 2 == 0 ? "Q" : "R"; var where = new Random(k / 4); string fen;
            while (true)
            {
                var board = new char[64]; int Put(char c) { int s; do s = where.Next(64); while (board[s] != 0); board[s] = c; return s; } Put('K'); Put(man[0]); Put('k');
                fen = string.Join('/', Enumerable.Range(0, 8).Select(r => string.Concat(Enumerable.Range(0, 8).Select(f => board[(7 - r) * 8 + f] == 0 ? "1" : board[(7 - r) * 8 + f].ToString())))) + " w - - 0 1";
                try { var p = Position.Fen(fen); fen = p.Fen(); if (new Match(p).Outcome == Outcome.Open) break; } catch (FormatException) { }
            }
            var m = Between(Of(level) with { }, Players.Helper with { Nodes = 20000 }, (ulong)k, fen); if (m.Outcome != Outcome.White) wrong.Add($"{Players.All[level - 1].Name} doesn't win {fen}: {m.Why} after {m.Moves.Count / 2} moves");
        });
        foreach (string w in wrong) Is(false, w);
        // somebody who learnt it today: sees one move ahead, most of the time
        var beginner = new Manner(1) { Plain = true, Blind = 0.25f, Luck = 80 }; double points = 0; object door = new();
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => { var m = i % 2 == 0 ? Between(beginner, Of(1), (ulong)i) : Between(Of(1), beginner, (ulong)i); double p = m.Outcome == Outcome.Draw ? 0.5 : (m.Outcome == Outcome.White) == (i % 2 == 0) ? 1 : 0; lock (door) points += p; });
        Is(points > 32, $"a beginner has only {points} of 40 against the chicken"); Console.WriteLine($"A beginner has {points} of 40 against the chicken");
    }
}

/// <summary>Everybody against the next one: "chess ladder [games] [first and last player] [how far apart]".</summary>
static class Ladder
{
    sealed class Tally { public int Games, Won, Drawn, Moves; public double Seconds, Worst; public long Nodes; public Dictionary<string, int> Ends = []; public double Points => (Won + Drawn / 2.0) / Math.Max(1, Games); }

    public static int Run(string[] args)
    {
        var numbers = args.Where(a => int.TryParse(a, out _)).Select(int.Parse).ToArray(); int games = numbers.Length > 0 ? numbers[0] : 60, from = numbers.Length > 1 ? numbers[1] : 1, to = numbers.Length > 2 ? numbers[2] : 8, step = numbers.Length > 3 ? numbers[3] : 1;
        var all = Players.All; var pairs = new List<(int Low, int High)>(); for (int i = from; i + step <= to; i++) pairs.Add((i - 1, i + step - 1));
        var tally = pairs.Select(_ => new Tally()).ToArray(); var by = all.Select(_ => new Tally()).ToArray();
        Parallel.For(0, pairs.Count * games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, k =>
        {
            int pair = k % pairs.Count, game = k / pairs.Count; var (low, high) = pairs[pair]; bool highWhite = game % 2 == 0; var m = new Match(); var spent = new Tally[] { new(), new() };
            while (m.Outcome == Outcome.Open)
            {
                bool turn = m.Now.WhiteMoves == highWhite; int who = turn ? high : low; var t = System.Diagnostics.Stopwatch.StartNew(); var thought = Mind.Think(m, all[who].Manner, (ulong)(game * 7919 + pair * 31 + 1));
                var s = spent[turn ? 1 : 0]; double sec = t.Elapsed.TotalSeconds; s.Seconds += sec; s.Worst = Math.Max(s.Worst, sec); s.Moves++; s.Nodes += thought.Nodes; if (!m.Play(thought.Move)) throw new InvalidOperationException($"{all[who].Name} plays {thought.Move} in {m.Now}");
            }
            lock (tally)
            {
                var r = tally[pair]; r.Games++; r.Moves += m.Moves.Count; if (m.Outcome == Outcome.Draw) r.Drawn++; else if ((m.Outcome == Outcome.White) == highWhite) r.Won++; r.Ends[m.Why] = r.Ends.GetValueOrDefault(m.Why) + 1;
                for (int i = 0; i < 2; i++) { var p = by[i == 1 ? high : low]; p.Moves += spent[i].Moves; p.Seconds += spent[i].Seconds; p.Nodes += spent[i].Nodes; p.Worst = Math.Max(p.Worst, spent[i].Worst); }
            }
        });
        for (int i = 0; i < pairs.Count; i++) { var r = tally[i]; Console.WriteLine($"{all[pairs[i].High].Name,-20} against {all[pairs[i].Low].Name,-20} {r.Points,4:P0}  won {r.Won,3}, drawn {r.Drawn,3}, lost {r.Games - r.Won - r.Drawn,3}; {r.Moves / 2.0 / r.Games:0} moves; {string.Join(", ", r.Ends.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {e.Value}"))}"); }
        for (int i = 0; i < all.Length; i++) if (by[i].Moves > 0) Console.WriteLine($"{all[i].Name,-20} thinks {by[i].Seconds / by[i].Moves * 1000:0.0} ms, at worst {by[i].Worst * 1000:0} ms, over {by[i].Nodes / by[i].Moves:N0} positions");
        return 0;
    }

    /// <summary>How each one plays: 40 games against their neighbours, every move looked at by a strong head.</summary>
    public static int Manners(string[] args)
    {
        var rows = new string[8]; var games = new List<(int Who, int Game)>(); for (int i = 0; i < 8; i++) for (int g = 0; g < 40; g++) games.Add((i, g)); int only = args.Length > 2 ? int.Parse(args[2]) - 1 : -1; if (only >= 0) games.RemoveAll(g => g.Who != only); var sum = new double[8, 24]; object door = new(); var judge = new Manner(40, 12000) { Mates = false };
        Parallel.ForEach(games, new ParallelOptions { MaxDegreeOfParallelism = 3 }, x =>
        {
            var (who, game) = x; int other = who == 0 ? 1 : who == 7 ? 6 : who + (game / 2 % 2 == 0 ? 1 : -1); bool white = game % 2 == 0; var me = Players.All[who].Manner; var them = Players.All[other].Manner; var m = new Match(); var n = new double[24]; int left = 0;
            while (m.Outcome == Outcome.Open)
            {
                ulong seed = (ulong)(game * 104729 + who); if (m.Now.WhiteMoves != white) { m.Play(Mind.Think(m, them, seed).Move); continue; }
                var move = Mind.Think(m, me, seed).Move; var now = m.Now; var man = now[move.From].Man; int turn = m.Moves.Count / 2 + 1, us = white ? 0 : 1, king = now.King(us ^ 1); n[0]++;
                if (left == 0 && man == Man.Queen) left = turn;
                int back = (move.From / 8 - move.To / 8) * (white ? 1 : -1); if (man != Man.King && man != Man.Pawn) { n[1]++; if (back > 0) n[2]++; }
                if (man != Man.King && Math.Max(Math.Abs((move.To & 7) - (king & 7)), Math.Abs(move.To / 8 - king / 8)) <= 3) n[3]++;
                if (m.Legal().Exists(now.Takes)) { n[4]++; if (now.Takes(move)) n[5]++; }
                var even = m.Legal().FindAll(l => now[l.To].Man == now[l.From].Man && now.Takes(l) && now[l.From].Man > Man.Pawn); if (even.Count > 0) { n[6]++; if (even.Contains(move)) n[7]++; if (Worth(now, us) - Worth(now, us ^ 1) >= 200) { n[20]++; if (even.Contains(move)) n[22]++; } }
                if (even.Exists(l => now[l.From].Man == Man.Queen)) { n[8]++; if (even.Contains(move) && man == Man.Queen) n[9]++; }
                // what the move costs: the best there is against this one
                if (m.Legal().Count > 1) { int best = Mind.Think(m, judge, 1).Score; var next = m.Copy(); next.Play(move); int got = next.Outcome == Outcome.Open ? -Mind.Think(next, judge, 1).Score : next.Outcome == Outcome.Draw ? 0 : 30000; int k = turn <= 20 ? 10 : 13; n[k]++; if (Math.Abs(best) < 1200) { n[k + 1]++; if (best - got >= 170) n[k + 2]++; } }
                m.Play(move);
            }
            if (left > 0) { n[16] = 1; n[17] = left; if (left <= 5) n[18] = 1; } n[19] = 1; if (m.Moves.Where((_, i) => i % 2 == (white ? 0 : 1)).Any(y => y.San.StartsWith("O-O"))) n[21] = 1;
            lock (door) for (int i = 0; i < 24; i++) sum[who, i] += n[i];
        });
        static int Worth(Position p, int side) { int all = 0; for (int i = 1; i < 6; i++) all += Judge.Worth[i] * System.Numerics.BitOperations.PopCount(p.Men[side * 7 + i]); return all; }
        double S(int w, int i, int of) => sum[w, i] / Math.Max(1, sum[w, of]);
        Console.WriteLine($"{"",-20} queen's first move | out by move 5 | castles | moves back | near the king | takes when it can | even exchange taken | when ahead | queens exchanged | bad moves to 20 | after 20");
        for (int w = 0; w < 8; w++) Console.WriteLine($"{Players.All[w].Name,-20} {S(w, 17, 16),18:0.0} | {S(w, 18, 19),13:P0} | {S(w, 21, 19),7:P0} | {S(w, 2, 1),10:P0} | {S(w, 3, 0),13:P0} | {S(w, 5, 4),17:P0} | {S(w, 7, 6),19:P0} | {S(w, 22, 20),10:P0} | {S(w, 9, 8),16:P0} | {S(w, 12, 11),15:P1} | {S(w, 15, 14),8:P1}");
        return 0;
    }
}
