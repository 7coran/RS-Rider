namespace Rider.Rules.Chess;

/// <summary>What somebody decided: the move, what they think of the position (hundredths of a pawn for whoever moves), how far they looked and over how many positions.</summary>
public readonly record struct Thought(Move Move, int Score, int Depth, long Nodes);

/// <summary>How somebody plays.</summary>
public sealed record Manner(int Depth = 1);

public static class Mind
{
    /// <summary>Thinks about a game that isn't over, on the thread of whoever asks. The same seed gives the same move. Hand it a Copy when the game itself may change meanwhile.</summary>
    public static Thought Think(Match match, Manner manner, ulong seed, CancellationToken stop = default)
    {
        var legal = match.Now.Legal(); return new(legal[(int)(Position.Next(ref seed) % (ulong)legal.Count)], 0, 0, 1);
    }
}
