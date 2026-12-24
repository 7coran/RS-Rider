using Rider.Rules;
using Rider.Rules.Chess;
namespace Rider.Tests;

/// <summary>Quests that are played at the board: they can be done at any time, by somebody new, and hold up nobody who never plays.</summary>
static class ChessQuestChecks
{
    public static void Run(Action<bool, string> Is, IReadOnlyDictionary<string, Quest> quests)
    {
        var board = quests.Values.Where(q => q.Steps.Any(s => s.AtBoard)).ToArray(); Is(board.Length >= 8, $"{board.Length} chess quests");
        foreach (var q in board)
        {
            Is(q.Seals == 0 && q.Total == 0 && q.Needs.Length == 0 && q.Sort == Sort.Job, $"{q.Id} asks for more than chess");
            Is(q.Steps.All(s => s.AtBoard || s.Aim == Aim.Talk), $"{q.Id} wants legs and the board");
            Is(q.Steps[^1].Aim == Aim.Talk, $"{q.Id} ends without a word");
            for (int i = 1; i < q.Steps.Length; i++) if (q.Steps[i - 1] is var a && q.Steps[i] is var b && a.AtBoard && a.Aim == b.Aim) Is(a.What != b.What && a.What != "any" && b.What != "any", $"{q.Id}: one puzzle or game ends two steps");
            foreach (var s in q.Steps) Is(!s.AtBoard || s.Short.Length + (s.Count > 1 ? 8 : 0) <= 48, $"{q.Id}: too long for \"What next?\": {s.Short}");
            // lessons stay far below the time that the board takes, at a minute a puzzle and ten a game
            int takes = q.Steps.Sum(s => s.Aim switch { Aim.Solve => s.Count, Aim.Beat => 10 * s.Count, _ => 1 }); Is(q.Teaches.Sum(t => t.Minutes) <= Math.Max(4, takes), $"{q.Id} teaches {q.Teaches.Sum(t => t.Minutes)} minutes for {takes}");
        }
        var ids = board.Select(q => q.Id).ToHashSet(); foreach (var q in quests.Values) if (!ids.Contains(q.Id)) Is(!q.After.Any(ids.Contains), $"{q.Id} is shut to whoever never plays chess");

        // all of them, by a new rider who does nothing else, and also while they only want to ride
        var h = new Hero(); h.Quests["five_a_day"] = -1; var g = new Adventure(h, quests, 3); int done = 0, most = 0;
        for (int i = 0; i < 400 && done < board.Length; i++)
        {
            most = Math.Max(most, board.Count(g.Journal.Open)); g.Quiet = true;
            foreach (var (_, s, _) in g.Journal.Board.ToArray()) { if (s.Aim == Aim.Solve) g.ChessSolved(s.What, 800, true); else g.ChessBeat(s.What, 0); }
            g.Step(new Pedal(0.6f, 85, 0, false, false, false)); foreach (var e in g.News) if (e.What == What.QuestDone) done++; g.Quiet = false;
            foreach (var (_, s, _) in g.Journal.Leading.ToArray()) { g.Tell(s.Aim, s.What); done += g.News.Count(e => e.What == What.QuestDone); g.News.Clear(); }
            foreach (var q in board) if (g.Journal.Open(q)) g.Journal.Begin(q);
        }
        Is(done == board.Length && board.All(q => g.Journal.Finished(q.Id)), $"{done} of {board.Length} chess quests can be done one after the other"); Is(most <= 2, $"{most} chess quests are offered at once");

        // what the board says between two steps is heard with the next one
        var one = quests["one_move_ahead"]; h = new(); h.Quests["five_a_day"] = -1; g = new(h, quests, 3); g.Journal.Begin(one); g.Tell(Aim.Talk, "Aris"); Is(g.Journal.Board.Count() == 1 && !g.Journal.Leading.Any(), "a step at the board leads somewhere");
        g.ChessSolved("fork", 800, true); Is(h.Counts.GetValueOrDefault(one.Id) == 0, "the wrong puzzle counts"); g.ChessSolved("mate1", 800, false); Is(h.Counts.GetValueOrDefault(one.Id) == 1, "a puzzle doesn't count"); g.ChessSolved("mate1", 800, true);
        g.Step(new Pedal(0.6f, 85, 0, false, false, false)); Is(g.News.Any(e => e.What == What.QuestStep && e.Quest == one), "nobody hears that the puzzles are solved");

        // somebody beaten long ago
        h = new(); h.Quests["five_a_day"] = h.Quests["one_move_ahead"] = -1; h.Counts["chess beat chicken"] = 2; g = new(h, quests, 3); g.Journal.Begin(quests["brass_medal"]); g.Tell(Aim.Talk, "Aris"); Is(h.Quests["brass_medal"] == 2, "the chicken has to be beaten again");

        Console.WriteLine($"{board.Length} chess quests, {board.Sum(q => q.Steps.Where(s => s.Aim == Aim.Solve).Sum(s => s.Count))} puzzles and {board.Sum(q => q.Steps.Count(s => s.Aim == Aim.Beat))} games in them, {board.Sum(q => q.Teaches.Sum(t => t.Minutes))} minutes of lessons");
    }
}
