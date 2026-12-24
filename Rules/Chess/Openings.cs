namespace Rider.Rules.Chess;

/// <summary>The first moves that people in Varrock know by heart. Any position these lines go through is known, however it came about.</summary>
static class Openings
{
    // after a line may stand: bold (gives something for an attack) or quiet (nothing can go wrong)
    static readonly string[] s_lines =
    [
        "e4 e5 Nf3 Nc6 Bb5 a6 Ba4 Nf6 O-O Be7 Re1 b5 Bb3 d6 c3 O-O h3",
        "e4 e5 Nf3 Nc6 Bb5 Nf6 O-O Nxe4 d4 Nd6 Bxc6 dxc6 dxe5 Nf5",
        "e4 e5 Nf3 Nc6 Bb5 a6 Bxc6 dxc6 O-O f6 d4 exd4 Nxd4 c5; quiet",
        "e4 e5 Nf3 Nc6 Bc4 Bc5 c3 Nf6 d3 d6 O-O O-O Re1 a6; quiet",
        "e4 e5 Nf3 Nc6 Bc4 Bc5 b4 Bxb4 c3 Ba5 d4 exd4 O-O; bold",
        "e4 e5 Nf3 Nc6 Bc4 Nf6 Ng5 d5 exd5 Na5 Bb5+ c6 dxc6 bxc6 Be2 h6 Nf3 e4; bold",
        "e4 e5 Nf3 Nc6 d4 exd4 Nxd4 Nf6 Nxc6 bxc6 e5 Qe7 Qe2 Nd5",
        "e4 e5 Nf3 Nc6 d4 exd4 Bc4 Nf6 O-O Nxe4 Re1 d5 Bxd5 Qxd5 Nc3; bold",
        "e4 e5 Nf3 Nc6 Nc3 Nf6 Bb5 Bb4 O-O O-O d3 d6; quiet",
        "e4 e5 Nf3 Nf6 Nxe5 d6 Nf3 Nxe4 d4 d5 Bd3 Nc6 O-O Be7; quiet",
        "e4 e5 Nf3 d6 d4 exd4 Nxd4 Nf6 Nc3 Be7 Be2 O-O; quiet",
        "e4 e5 f4 exf4 Nf3 g5 h4 g4 Ne5 Nf6; bold", "e4 e5 f4 exf4 Bc4 Nf6 Nc3 c6 Bb3 d5; bold", "e4 e5 f4 exf4 Nf3 d5 exd5 Nf6 Bc4 Nxd5; bold",
        "e4 e5 d4 exd4 c3 dxc3 Bc4 cxb2 Bxb2 d5; bold", "e4 e5 Nc3 Nf6 f4 d5 fxe5 Nxe4 Nf3 Be7; bold",
        "e4 c5 Nf3 d6 d4 cxd4 Nxd4 Nf6 Nc3 a6 Be2 e5 Nb3 Be7 O-O O-O", "e4 c5 Nf3 d6 d4 cxd4 Nxd4 Nf6 Nc3 a6 Bg5 e6 f4 Be7 Qf3; bold",
        "e4 c5 Nf3 d6 d4 cxd4 Nxd4 Nf6 Nc3 g6 Be3 Bg7 f3 O-O Qd2 Nc6 Bc4; bold", "e4 c5 Nf3 Nc6 d4 cxd4 Nxd4 Nf6 Nc3 e5 Ndb5 d6 Bg5 a6 Na3 b5",
        "e4 c5 Nf3 e6 d4 cxd4 Nxd4 a6 Bd3 Nf6 O-O d6 c4 Be7", "e4 c5 c3 Nf6 e5 Nd5 d4 cxd4 Nf3 Nc6; quiet", "e4 c5 d4 cxd4 c3 dxc3 Nxc3 Nc6 Nf3 d6 Bc4 e6; bold",
        "e4 e6 d4 d5 Nc3 Nf6 Bg5 Be7 e5 Nfd7 Bxe7 Qxe7 f4 O-O", "e4 e6 d4 d5 e5 c5 c3 Nc6 Nf3 Qb6 a3 c4", "e4 e6 d4 d5 exd5 exd5 Nf3 Nf6 Bd3 Bd6 O-O O-O; quiet", "e4 e6 d4 d5 Nd2 Nf6 e5 Nfd7 Bd3 c5 c3 Nc6 Ne2 cxd4 cxd4 f6",
        "e4 c6 d4 d5 Nc3 dxe4 Nxe4 Bf5 Ng3 Bg6 h4 h6 Nf3 Nd7; quiet", "e4 c6 d4 d5 e5 Bf5 Nf3 e6 Be2 Nd7 O-O Ne7", "e4 c6 d4 d5 exd5 cxd5 Bd3 Nc6 c3 Nf6 Bf4 Bg4; quiet",
        "e4 d5 exd5 Qxd5 Nc3 Qa5 d4 Nf6 Nf3 c6 Bc4 Bf5", "e4 d6 d4 Nf6 Nc3 g6 Nf3 Bg7 Be2 O-O O-O c6", "e4 Nf6 e5 Nd5 d4 d6 Nf3 Bg4 Be2 e6",
        "d4 d5 c4 e6 Nc3 Nf6 Bg5 Be7 e3 O-O Nf3 h6 Bh4 b6; quiet", "d4 d5 c4 e6 Nc3 Nf6 cxd5 exd5 Bg5 c6 e3 Be7 Bd3 Nbd7; quiet", "d4 d5 c4 c6 Nf3 Nf6 Nc3 dxc4 a4 Bf5 e3 e6 Bxc4 Bb4", "d4 d5 c4 c6 Nf3 Nf6 Nc3 e6 e3 Nbd7 Bd3 dxc4 Bxc4 b5; quiet",
        "d4 d5 c4 dxc4 Nf3 Nf6 e3 e6 Bxc4 c5 O-O a6", "d4 d5 Nf3 Nf6 Bf4 c5 e3 Nc6 c3 e6 Nbd2 Bd6 Bg3 O-O; quiet", "d4 d5 Nf3 Nf6 e3 e6 Bd3 c5 c3 Nc6 Nbd2 Bd6 O-O O-O; quiet", "d4 d5 e4 dxe4 Nc3 Nf6 f3 exf3 Nxf3 e6; bold", "d4 Nf6 Bf4 e6 e3 d5 Nf3 Bd6 Bg3 O-O; quiet",
        "d4 Nf6 c4 e6 Nc3 Bb4 e3 O-O Bd3 d5 Nf3 c5 O-O Nc6", "d4 Nf6 c4 e6 Nc3 Bb4 Qc2 O-O a3 Bxc3+ Qxc3 b6 Bg5 Bb7", "d4 Nf6 c4 e6 Nf3 b6 g3 Bb7 Bg2 Be7 O-O O-O Nc3 Ne4",
        "d4 Nf6 c4 g6 Nc3 Bg7 e4 d6 Nf3 O-O Be2 e5 O-O Nc6 d5 Ne7", "d4 Nf6 c4 g6 Nc3 d5 cxd5 Nxd5 e4 Nxc3 bxc3 Bg7 Bc4 c5 Ne2 Nc6", "d4 Nf6 c4 c5 d5 b5 cxb5 a6 bxa6 g6 Nc3 Bxa6; bold", "d4 Nf6 c4 e5 dxe5 Ng4 Bf4 Nc6 Nf3 Bb4+ Nbd2 Qe7; bold", "d4 f5 g3 Nf6 Bg2 e6 Nf3 Be7 O-O O-O c4 d6",
        "c4 e5 Nc3 Nf6 Nf3 Nc6 g3 d5 cxd5 Nxd5 Bg2 Nb6", "c4 c5 Nf3 Nf6 Nc3 d5 cxd5 Nxd5 e3 Nxc3 bxc3 g6; quiet", "Nf3 d5 g3 Nf6 Bg2 e6 O-O Be7 d3 O-O Nbd2 c5; quiet", "Nf3 Nf6 c4 g6 g3 Bg7 Bg2 O-O O-O d6 d4 Nbd7; quiet",
    ];

    static readonly Lazy<Dictionary<ulong, List<(Move Move, string Kind)>>> s_known = new(() =>
    {
        var known = new Dictionary<ulong, List<(Move, string)>>();
        foreach (string line in s_lines)
        {
            var halves = line.Split(';'); string kind = halves.Length > 1 ? halves[1].Trim() : ""; var match = new Match();
            foreach (string san in halves[0].Split(' '))
            {
                var move = match.Legal().Find(m => match.San(m).TrimEnd('+', '#') == san.TrimEnd('+')); if (move == default) throw new InvalidOperationException($"{san} can't be played in \"{line}\"");
                if (!known.TryGetValue(match.Now.Key, out var here)) known[match.Now.Key] = here = []; here.Add((move, kind)); match.Play(move);
            }
        }
        return known;
    });
    public static int Count => s_known.Value.Count;

    /// <summary>A known answer to this position, the more usual the likelier; null when nobody wrote one down.</summary>
    public static Move? Pick(Position now, string kind, ref ulong seed)
    {
        if (!s_known.Value.TryGetValue(now.Key, out var here)) return null;
        if (kind != "") here = here.FindAll(h => h.Kind == kind);
        return here.Count == 0 ? null : here[(int)(Position.Next(ref seed) % (ulong)here.Count)].Move;
    }
}
