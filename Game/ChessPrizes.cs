using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

public sealed partial class Play
{
    /// <summary>What was won at the board is told at once, also to somebody who only rides: it was no part of the adventure that brought it. False for everything else.</summary>
    bool Won(Event e)
    {
        switch (e.What)
        {
            case What.Feat:
                var f = ChessDeeds.Of(e.Who)!; bool sits = f.Id.StartsWith("chess "); if (!sits) Shout(f.Name, 4);
                Tell((f.Id.StartsWith("trophy_") ? "A trophy: " : sits ? "This kind sits now: " : "Yours to wear or show: ") + $"{f.Name} ({e.Count} of {Log.Chess.Entries.Length} on the chess page)", 2); Keep(); break;
            case What.Titled: Shout("New title: " + e.Who, 5); Tell("You may call yourself: " + e.Who, 2); Keep(); break;
            case What.Daily: Tell($"Three puzzles today: {e.Count:N0} coins, straight to the bank", 2); Keep(); break;
            default: return false;
        }
        Heard?.Invoke(e); return true;
    }
}
