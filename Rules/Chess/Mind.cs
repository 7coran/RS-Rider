namespace Rider.Rules.Chess;

/// <summary>What somebody decided: the move, what they think of the position (hundredths of a pawn for whoever moves), how far they looked and over how many positions.</summary>
public readonly record struct Thought(Move Move, int Score, int Depth, long Nodes)
{
    /// <summary>In how many moves they see a mate: 2 for one they will give, -2 for one they will get, 0 for none.</summary>
    public int Mate => Score > Search.Sure ? (Search.Mate - Score + 1) / 2 : Score < -Search.Sure ? -(Search.Mate + Score + 1) / 2 : 0;
}

/// <summary>
/// How somebody plays. Two kinds of heads: a Plain one weighs every move by itself, a few half moves deep, and overlooks things the way people do; the other searches as far as
/// its Nodes go. What they love is part of how they judge a position, so it shows in all they do and not in single odd moves.
/// </summary>
public sealed record Manner(int Depth, int Nodes = 0)
{
    /// <summary>Weighs each move by itself and may overlook things.</summary>
    public bool Plain { get; init; }
    /// <summary>Follows an exchange to its end instead of stopping in the middle of it.</summary>
    public bool Follows { get; init; } = true;
    /// <summary>How likely an answer is overlooked. Long, backward and knight's moves are missed more often, taking back hardly ever.</summary>
    public float Blind { get; init; }
    /// <summary>By how many hundredths of a pawn they misjudge a position.</summary>
    public int Luck { get; init; }
    /// <summary>How likely any move is a dreadful one, at the beginning and after forty moves.</summary>
    public float Slips { get; init; }
    public float SlipsLate { get; init; }
    /// <summary>How many half moves of the openings they know, and only those lines marked so (empty: all).</summary>
    public int Book { get; init; }
    public string Openings { get; init; } = "";
    /// <summary>Never misses a mate in one.</summary>
    public bool Mates { get; init; } = true;
    /// <summary>How likely a move is any move at all.</summary>
    public float Wild { get; init; }
    /// <summary>How much more a man is worth to them for being there to be taken, whatever it costs: 1 for as much again. Such people don't see either who will take back.</summary>
    public float Greed { get; init; }
    /// <summary>In love with the queen: she goes out, she is never exchanged, the others may wait.</summary>
    public float Queen { get; init; }
    /// <summary>Wants to be at the king, whatever it costs.</summary>
    public float Storm { get; init; }
    /// <summary>What a step backwards costs, in hundredths of a pawn a row.</summary>
    public int Retreat { get; init; }
    /// <summary>How gladly they exchange when they are ahead.</summary>
    public float Trade { get; init; }
}

/// <summary>Thinking: which move somebody of this manner plays.</summary>
public static class Mind
{
    static Search? s_spare;     // its table is large, so the next one to think gets it again

    /// <summary>
    /// Thinks about a game that isn't over, on the thread of whoever asks. The same game, manner and seed give the same move, on any machine: thinking is bounded by positions and
    /// not by the clock. Hand it a Copy when the game itself may change meanwhile. When it is stopped it answers at once with the best it has.
    /// </summary>
    public static Thought Think(Match match, Manner manner, ulong seed, CancellationToken stop = default)
    {
        var legal = match.Now.Legal(); if (legal.Count == 0) throw new InvalidOperationException("the game is over");
        seed ^= match.Now.Key; seed = Position.Next(ref seed);
        if (manner.Mates && InOne(match.Now.Copy(), legal) is { } mate) return new(mate, Search.Mate - 1, 1, legal.Count);
        if (match.Moves.Count < manner.Book && Openings.Pick(match.Now, manner.Openings, ref seed) is { } known) return new(known, 0, 0, 0);
        if (Chance(ref seed) < manner.Wild) return new(legal[(int)(Position.Next(ref seed) % (ulong)legal.Count)], 0, 0, 1);
        var search = Interlocked.Exchange(ref s_spare, null) ?? new Search();
        try { return search.Think(match, manner, seed, stop); } finally { s_spare = search; }
    }

    static Move? InOne(Position now, List<Move> legal)
    {
        Span<Move> any = stackalloc Move[Position.Most];
        foreach (var m in legal) { now.Make(m, out var undo); bool mate = now.Check && now.Moves(any) == 0; now.Unmake(m, undo); if (mate) return m; }
        return null;
    }
    internal static float Chance(ref ulong seed) => (Position.Next(ref seed) >> 40) / (float)(1 << 24);
}
