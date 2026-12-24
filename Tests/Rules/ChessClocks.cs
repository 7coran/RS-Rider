using Rider.Rules.Chess;
namespace Rider.Tests;

/// <summary>Chess on the clock: what counts, who wins when the time is out, that it is kept, and how the people of Varrock bear it.</summary>
static class ChessClocks
{
    public static void Run(Action<bool, string> Is)
    {
        var c = new ChessClock(1); Is(c.Rider == 60 && c.Other == 60, "a minute isn't sixty seconds"); c.Run(true, 0.05); Is(Math.Abs(c.Rider - 59.95) < 1e-9 && c.Other == 60, "the wrong clock ran");
        c.Run(true, 4); Is(Math.Abs(c.Rider - 59.85) < 1e-9, "a slow picture costs more than a tenth of a second"); c.Give(3); Is(Math.Abs(c.Rider - 62.85) < 1e-9, "no seconds back"); int outs = 0; for (int i = 0; i < 2000; i++) if (c.Run(false, 0.05)) outs++; Is(outs == 1 && c.Other == 0, $"time ran out {outs} times"); c = new(1, 0, 5); c.Give(3); Is(c.Rider == 0, "seconds back after the end");
        c = new(3, 100.27, 62.5); var again = ChessClock.Read(c.Text()); Is(again is { Minutes: 3 } && Math.Abs(again.Rider - 100.3) < 0.01 && again.Other == 62.5, $"\"{c.Text()}\" is read as {again?.Text()}"); foreach (string bad in new[] { "", "3", "0 1 1", "3 x 1", "3 -1 5", "3 NaN 5", "a b c d" }) Is(ChessClock.Read(bad) == null, $"\"{bad}\" is a clock");
        foreach (var (left, says) in new[] { (180.0, "3:00"), (179.5, "3:00"), (59.99, "1:00"), (59.5, "1:00"), (59.0, "0:59"), (10.0, "0:10"), (9.97, "0:10"), (9.9, "0:09.9"), (0.04, "0:00.1"), (0, "0:00") }) Is(ChessClock.Says(left) == says, $"{left} s stands there as {ChessClock.Says(left)}, not {says}");
        // who can win with what is left
        foreach (var (fen, white, can) in new[] { ("4k3/8/8/8/8/q7/8/4K3 b - - 0 1", true, false), ("4k3/8/8/8/8/8/4P3/4K3 w - - 0 1", true, true), ("4k3/8/8/8/8/8/4N3/4K3 w - - 0 1", true, false), ("4k3/7p/8/8/8/8/4N3/4K3 w - - 0 1", true, true), ("4k3/7q/8/8/8/8/4N3/4K3 w - - 0 1", true, false), ("4k3/8/8/8/8/8/3NN3/4K3 w - - 0 1", true, true),
            ("4k3/7r/8/8/8/8/4B3/4K3 w - - 0 1", true, false), ("4k3/7p/8/8/8/8/4B3/4K3 w - - 0 1", true, true), ("4k3/8/8/8/8/8/3BB3/4K3 w - - 0 1", true, true), ("4k3/8/8/8/8/8/3BN3/4K3 w - - 0 1", true, true), ("4k3/8/8/8/8/8/R7/4K3 w - - 0 1", false, false) })
            Is(ChessClock.CanMate(Position.Fen(fen), white) == can, $"{fen}: {(white ? "white" : "black")} {(can ? "can't" : "can")} give mate");
        var m = new Match(); m.Play(Move.Read("e2e4")!.Value); m.Late(false); Is(m is { Outcome: Outcome.White, Why: "time" } && m.Legal().Count == 0, $"black out of time: {m.Outcome}, {m.Why}"); var read = Match.Read(m.Text()); Is(read is { Outcome: Outcome.White, Why: "time" }, $"\"{m.Text()}\" isn't kept"); Is(m.Copy().Outcome == Outcome.White, "a copy forgets the clock"); m.Resign(true); Is(m.Outcome == Outcome.White, "somebody gives up a game that is over"); Is(m.Back() && m.Outcome == Outcome.Open, "it can't be taken back");
        m = new(Position.Fen("4k3/8/8/8/8/8/3q4/6K1 b - - 0 1")); m.Late(false); Is(m.Outcome == Outcome.Draw, "a king alone wins on time");
        People(Is);
    }

    static void People(Action<bool, string> Is)
    {
        foreach (int minutes in ChessClock.Fast)
        {
            float was = 2; foreach (var p in Players.All) { float f = ChessClock.Fluster(p.Level, minutes, 20); Is(f <= was && f is >= 0 and <= 1, $"{p.Name} is more flustered than somebody weaker"); was = f; Is(ChessClock.Fluster(p.Level, minutes, 5) >= f, $"{p.Name} calms down when the time runs out"); }
            Is(ChessClock.Fluster(8, minutes, 1) == 0, "the duck is flustered");
            foreach (var p in Players.All)
            {
                // a game of forty moves each, fifty times: how much they have left
                ulong seed = 7; double least = 1e9, all = 0; int late = 0; const int games = 50, moves = 40;
                for (int g = 0; g < games; g++) { double left = minutes * 60; for (int i = 0; i < moves && left > 0; i++) left -= ChessClock.Takes(p.Level, minutes, left, i, 30, Mind.Chance(ref seed)); if (left <= 0) late++; least = Math.Min(least, left); all += Math.Max(0, left); }
                Is(late == 0, $"{p.Name} runs out of time in {late} of {games} games of {minutes} min and {moves} moves"); Is(all / games < minutes * 60 * 0.6, $"{p.Name} hardly uses the clock: {all / games:0} s are left of {minutes} min");
            }
        }
        // nobody plays better in a hurry, and everybody still finds a move
        foreach (var p in Players.All) { var h = ChessClock.Hurried(p.Manner, 1); Is(h.Blind >= p.Manner.Blind && h.Luck >= p.Manner.Luck && h.Slips >= p.Manner.Slips && h.Nodes <= p.Manner.Nodes, $"{p.Name} gains by a hurry"); Is(new Match().Legal().Contains(Mind.Think(new Match(), h, 5).Move), $"{p.Name} finds no move in a hurry"); }
    }

    /// <summary>"chess hurry [games] [minutes]": everybody in a hurry against themselves with all the time in the world, both on the same clock's pace.</summary>
    public static int Hurry(string[] args)
    {
        var n = args.Where(a => int.TryParse(a, out _)).Select(int.Parse).ToArray(); int games = n.Length > 0 ? n[0] : 40, minutes = n.Length > 1 ? n[1] : 1; var points = new double[8]; var left = new double[8]; var late = new int[8]; var worst = new double[8]; object door = new();
        Parallel.For(0, 8 * games, new ParallelOptions { MaxDegreeOfParallelism = 2 }, k =>
        {
            int who = k % 8, game = k / 8; var p = Players.All[who]; bool white = game % 2 == 0; var m = new Match(); double clock = minutes * 60, slow = 0; ulong seed = (ulong)(k * 7919 + 1);
            while (m.Outcome == Outcome.Open && m.Moves.Count < 300)
            {
                bool hurried = m.Now.WhiteMoves == white; if (hurried) { clock -= ChessClock.Takes(p.Level, minutes, clock, m.Moves.Count / 2, m.Legal().Count, Mind.Chance(ref seed)); if (clock <= 0) { m.Late(white); break; } }
                var t = System.Diagnostics.Stopwatch.StartNew(); m.Play(Mind.Think(m, hurried ? ChessClock.Hurried(p.Manner, ChessClock.Fluster(p.Level, minutes, clock)) : p.Manner, seed + (ulong)m.Moves.Count).Move); if (hurried) slow = Math.Max(slow, t.Elapsed.TotalSeconds);
            }
            lock (door) { points[who] += m.Outcome is Outcome.Draw or Outcome.Open ? 0.5 : (m.Outcome == Outcome.White) == white ? 1 : 0; left[who] += Math.Max(0, clock); if (m.Why == "time") late[who]++; worst[who] = Math.Max(worst[who], slow); }
        });
        for (int i = 0; i < 8; i++) Console.WriteLine($"{Players.All[i].Name,-20} in {minutes} min gets {points[i] / games,4:P0} against themselves unhurried, {left[i] / games,4:0} s left, out of time in {late[i]} of {games}, slowest thought {worst[i] * 1000:0} ms"); return 0;
    }
}
