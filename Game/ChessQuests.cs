using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>
/// Quests that are played at the chessboard. The board rides along, so nothing on the road leads to such a step: the sign goes on with whatever else there is,
/// and the step waits for as long as the rider likes, in the quest panel and under "What next?".
/// </summary>
public sealed partial class Play
{
    /// <summary>What the quest panel says under a step of this kind.</summary>
    public const string BoardHow = "At the chessboard, any time, wherever you ride. X opens it.";

    /// <summary>Said once, as the step begins: the sign won't lead there, and somebody has to say why.</summary>
    void Boarded(Step s) => Tell($"{s.Short}. It waits at the chessboard, X opens it", 1);

    /// <summary>Opens the board for a step: at its puzzles, or before the one who has to be beaten. A game that is going on is never thrown away for it.</summary>
    public void ToBoard(Step s)
    {
        if (s.Aim == Aim.Solve) { Chess.Show(); Chess.StartPuzzles(s.What == "any" ? null : s.What); }
        else if (!Chess.Going && Players.Of(s.What) is { } who && Chess.Sit != null) Chess.Sit(who);
        else Chess.Show();
    }

    /// <summary>A quest that waits at the board. No trip: it goes on beside whatever is ridden.</summary>
    Quick? Board()
    {
        if (Game.Journal.Board.FirstOrDefault() is not { Quest: { } q, Step: { } s } at) return null; string many = s.Count > 1 ? $", {at.Count} of {s.Count}" : "";
        return new(q.Name, Fits(s.Short, 48 - many.Length) + many, "tab_quests", () => { Adventure(); ToBoard(s); }) { More = $"Played at the chessboard while you ride on. {Brings(q)}", Worth = 46, Why = "It costs the ride nothing: the board comes along" };
    }
}

/// <summary>STUB until the board has puzzles of its own: a method of <see cref="ChessTable"/> with this name is taken before this one, and then this class can go.</summary>
static class NoPuzzlesYet { public static void StartPuzzles(this ChessTable _, string? kind = null) { } }
