using Rider.Rules.Chess;

namespace Rider.Rules.Chess
{
    /// <summary>What a rider has done at the board. It stands in <see cref="Hero.Counts"/>, so it is saved with them: "chess rating", "chess solved", "chess solved fork", "chess beat charlie", "chess run".</summary>
    public static class ChessDeeds
    {
        /// <summary>The kinds of puzzles, the easiest first. The names stand in puzzle files, quests and saves: never change one.</summary>
        public static readonly string[] Kinds = ["mate1", "hanging", "fork", "pin", "skewer", "discovered", "sacrifice", "mate2", "promotion", "endgame", "mate3"];
    }
}

namespace Rider.Rules
{
    public sealed partial class Adventure
    {
        /// <summary>A puzzle was solved. Clean: at the first try and without help.</summary>
        public void ChessSolved(string kind, int rating, bool clean) { Tell(Aim.Solve, kind); Tell(Aim.Solve, "any"); }
        /// <summary>A whole game was won against one of <see cref="Players"/>. Minutes is what the clock began with, 0 without a clock.</summary>
        public void ChessBeat(string player, int minutes) { Tell(Aim.Beat, player); Tell(Aim.Beat, "any"); }
    }
}
