using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider chess-quests`: the made-up rider begins every chess quest that is offered and is never held up by one, trips move on past the board, and it all is played beside the ride to its end.</summary>
static class ChessQuestTrial
{
    [Verb("chess-quests")]
    static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        var legs = new KeyLegs(); var p = Start.Game([.. args, "-ftp", "200"], legs, null); var robot = new Robot(p, legs);
        var chess = p.Game.Journal.All.Values.Where(q => q.Steps.Any(s => s.AtBoard)).ToArray(); foreach (var q in p.Game.Journal.All.Keys) if (chess.All(c => c.Id != q)) p.Hero.Quests[q] = -1;
        HashSet<string> said = [];
        bool Until(Func<bool> done, double minutes) { double end = p.Time + minutes * 60; while (!done() && p.Time < end) { if (p.Said is { } l) said.Add(l.Says); robot.Step(); p.Bike.Pump(p.Time); p.Step(1 / 30f); } return done(); }

        Good($"it is offered: {p.QuickDeeds()[0].Name}", p.Game.Journal.Offers.All(chess.Contains) && p.Game.Journal.Offers.Any());
        // a trip to the first one goes as far as the board, and then it is over
        var first = p.Game.Journal.Offers.First(); p.Tour.Make([new("quest:" + first.Id)], false); Good("a trip to it ends when the board's turn comes", Until(() => !p.Tour.On, 20) && p.Game.Journal.Board.Any(r => r.Quest == first));
        Until(() => p.Said == null, 2); var deed = p.QuickDeeds().FirstOrDefault(d => d.Name == first.Name); Good($"\"What next?\" has it: {deed?.Line}", deed is { Line.Length: <= 48, Stops.Length: 0 });
        double metres = p.Hero.Metres, points = p.Hero.Points.Sum(); string sign = ""; bool led = Until(() => { sign = $"{p.GoalName}: {p.GoalText}"; return p.GoalName == first.Name; }, 20);
        Good($"twenty minutes without a move: {p.Hero.Metres - metres:0} m, {p.Hero.Points.Sum() - points:0} experience, the sign says \"{sign}\"", !led && p.Goal != null && p.Hero.Metres - metres > 3000 && p.Hero.Points.Sum() > points); Good("and the made-up rider is free for other things", robot.Idle);

        // now somebody plays: a puzzle or a game whenever one is asked for
        double from = p.Time, next = 0; bool all = Until(() =>
        {
            if (p.Choices.Length > 0) p.Choose(0);
            if (p.Time > next && p.Said == null) { next = p.Time + 20; if (p.Game.Journal.Board.FirstOrDefault() is { Step: { } s }) { if (s.Aim == Aim.Solve) p.Game.ChessSolved(s.What, 900, true); else p.Game.ChessBeat(s.What, 0); } }
            return chess.All(q => p.Game.Journal.Finished(q.Id)) && p.Said == null && p.Choices.Length == 0;
        }, 400);
        Good($"{chess.Count(q => p.Game.Journal.Finished(q.Id))} of {chess.Length} done after {(p.Time - from) / 60:0} min{(all ? "" : $", {p.GoalName}: {p.GoalText}")}", all);
        var lines = chess.SelectMany(q => q.Steps).SelectMany(s => s.Lines).Select(l => l.Says).ToArray(); var missed = lines.Where(l => !said.Contains(l)).ToArray(); Good($"{lines.Length - missed.Length} of {lines.Length} lines were heard{(missed.Length == 0 ? "" : ", not: " + string.Join(" / ", missed))}", missed.Length == 0);
        Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }
}

/// <summary>`Rider film-chess-quests OUT [-size WxH] [-ui 0|1|2]`: the quest panel, "What next?" and the word on the road for a step that waits at the board.</summary>
static class FilmChessQuests
{
    [Verb("film-chess-quests")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, null); var view = new View(gpu, play, 0, null, null, Old.Asked.Wants(args));
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(1 / 30f); if (i % 3 == 0) view.Frame(play.Level == null ? 0.1f : 1 / 30f, null); } }
        void Picture(string name) { Ride(0.3); view.Cut(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        play.Hero.Quests["five_a_day"] = -1; play.Hero.Quests["brass_medal"] = play.Hero.Quests["one_move_ahead"] = -1; play.Adventure(); Ride(2); play.Game.Journal.Begin(play.Game.Journal.All["inside_the_box"]);
        play.Game.News.Clear(); play.Game.Tell(Aim.Talk, "Charlie"); foreach (var _ in play.Game.Journal.Board.ToArray()) play.Game.ChessSolved("hanging", 900, true); Ride(3); Picture("road");
        view.Screen.Show(Old.Pane.Journal, "inside_the_box"); Picture("panel"); view.Screen.Show(Old.Pane.Next, null); Picture("next"); view.Screen.Next(); play.ToBoard(play.Game.Journal.Board.First().Step); Ride(0.5); Picture("board"); view.Finish(); return 0;
    }
}
