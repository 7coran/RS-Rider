using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>`Rider film-chess OUT [-grey | -level DIR] [-size WxH] [-ui 0|1|2] [-only list,first,...]`: a game of chess on a ride, played with the buttons of a bike alone, with a picture of every state. Checks on the way that riding goes on, a fight puts the board aside, a game is there again after a new start, and every button answers. Fails when one of it doesn't.</summary>
static class FilmChess
{
    [Verb("film-chess")]
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); string[]? only = Start.Option(args, "-only")?.Split(','); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        string save = Path.Combine(dir, "film.rider"); foreach (string old in Directory.GetFiles(dir, "film.rider*")) File.Delete(old);
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, save); var wants = Old.Asked.Wants(args); var view = new View(gpu, play, 0, null, null, wants); var screen = view.Screen; var chess = play.Chess; const float dt = 1 / 30f; var wrong = new List<string>();
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { if (play.Game.Doing == Doing.Riding) (legs.Effort, legs.From, legs.To) = (0.7f, 85, 90); play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); if (i % 3 == 0 && play.Level == null || i % 10 == 0) view.Frame(play.Level == null ? 3 * dt : 10 * dt, null); } }
        void Picture(string name) { Ride(0.3); if (only != null && !only.Contains(name)) return; view.Cut(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(params Bike.Press[] all) { foreach (var p in all) { play.Bike.Press(p); Ride(0.15); } }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }
        void Waits(double most = 12) { for (double t = 0; t < most && chess.Going && !chess.MyTurn; t += 0.2) Ride(0.2); }
        // the bars walk to a move: first the man, then where it goes
        void Bars(string from, string to) { for (int part = 0; part < 2 && chess.MyTurn; part++) { int want = Move.Square(part == 0 ? from : to), n = 0; while (screen.ChessMark != want && n++ < 40) Press(Bike.Press.Right); Must(screen.ChessMark == want, $"The bars never came to {(part == 0 ? from : to)}"); if (part == 1) Picture("choosing"); Press(Bike.Press.Ok); } }

        play.JustRide(); Ride(4); screen.Chess(); Ride(0.3); Must(screen is { ChessStands: true, ChessOpen: "ChessFirst" } && !chess.Going, "The board doesn't begin with its first page"); Picture("pages"); Press(Bike.Press.Ok); Must(screen.ChessOpen == "ChessPeople", "Play doesn't ask who to play"); Picture("list");
        Press(Bike.Press.Ok); Must(chess is { Other.Id: "charlie", Going: true, White: true }, "OK on the list didn't begin against the second"); Ride(1); Picture("first"); double metres = play.Hero.Metres;
        Bars("e2", "e4"); Must(chess.Match.Moves is [{ San: "e4" }], "The bars didn't play e4"); Ride(1.6); Picture("thinks"); Waits(); Must(chess.MyTurn && chess.Match.Moves.Count == 2, "Nobody answered"); Ride(1); Picture("answered"); Must(play.Hero.Metres > metres + 20, "Nobody rode meanwhile");
        chess.Propose("g1", "f3"); Must(chess.Match.Moves.Count == 2, "A shown move was played"); Picture("proposed"); Must(!chess.Move("g1", "g5") && chess.Ways.Count > 20 && chess.Ways.Contains(("g1", "f3", 'N', '\0', '\0')), "Moves by name are wrong"); int turn = chess.Turn; Must(chess.Move("g1", "f3") && chess.Turn > turn, "A move by name wasn't played"); Waits();
        // another start: the game stands as it was left
        var again = new ChessTable(play, save + ".chess"); Must(again.Other?.Id == "charlie" && again.Match.Now.Fen() == chess.Match.Now.Fen(), "The game wasn't kept");
        Press(Bike.Press.Map); Picture("menu"); // a picture is painted beside the game, so what was pressed may take one more to be seen
        int had = chess.Match.Moves.Count; Press(Bike.Press.Right, Bike.Press.Ok); Picture("back"); Must(chess.Match.Moves.Count == had - 2 && chess.MyTurn, $"Take back didn't take back: {had} half moves became {chess.Match.Moves.Count}, my turn {chess.MyTurn}"); Press(Bike.Press.Map); Press(Bike.Press.Back); Must(chess.MyTurn, "Back didn't leave the menu");
        // a whole game with Reldo, both sides played by minds, for a board that has seen something
        chess.Colour = 0; var ours = Players.Of("reldo")!; chess.Sit!(Players.Of("lawrence")!); Ride(0.5); for (int i = 0; i < 90 && chess.Going; i++) { Waits(20); if (!chess.MyTurn) break; if (i == 13) Picture("middle"); var best = Mind.Think(chess.Match, ours.Manner, (ulong)i + 1).Move; chess.Move(best); if (chess.Said != "" && play.Time - chess.SaidAt < 0.1 && i > 6) Picture("says"); }
        Must(!chess.Going, "The game had no end in 90 moves"); Ride(1); Picture("end"); Console.WriteLine($"  {chess.Match.Outcome}: {chess.Match.Why} after {chess.Match.Moves.Count} half moves, {chess.Against(chess.Other!)}");
        Press(Bike.Press.Ok); Must(chess.Going && chess.Match.Moves.Count == 0, "OK after the end didn't begin another");
        if (!chess.White) Waits(); chess.Move(chess.Ways[0].From, chess.Ways[0].To); 
        // puzzles, from the first page to the third one with left, right and OK alone, while the game waits
        Ride(0.6); Press(Bike.Press.Map); for (int i = 0; i < 4; i++) Press(Bike.Press.Right); Press(Bike.Press.Ok); Ride(0.2); if (screen.ChessOpen != "ChessFirst") { screen.Chess(); screen.Chess(); wrong.Add("The menu didn't lead to the first page"); }
        Picture("waiting"); Must(chess.Waits, "The game doesn't wait"); string game = chess.Match.Now.Fen(); Press(Bike.Press.Right, Bike.Press.Right, Bike.Press.Right, Bike.Press.Ok); Must(screen.ChessOpen == "ChessKinds", $"The third row isn't puzzles but {screen.ChessOpen}"); Picture("kinds"); Press(Bike.Press.Right, Bike.Press.Ok); Ride(1);
        Must(chess is { Mode: ChessMode.Puzzles, Kind: "mate1", Puzzle.Kind: "mate1", MyTurn: true, Going: false }, "No puzzle of mate in one"); metres = play.Hero.Metres; Picture("puzzle");
        // a wrong move goes back, help comes in two steps, and the bars solve it
        Move Right1() => chess.Puzzle!.Moves[chess.Match.Moves.Count]; string stood = chess.Match.Now.Fen(); var bad = chess.Match.Legal().First(m => !chess.Puzzle!.Solves(chess.Match, m)); chess.Move(bad); Ride(0.6); Must(chess is { PuzzleState: PuzzleState.Wrong, Tries: 1, MyTurn: false } && chess.Rating < Puzzles.First, "A wrong move isn't told"); Picture("wrong"); Ride(1.5); Must(chess.MyTurn && chess.Match.Now.Fen() == stood, "A wrong move doesn't go back"); Picture("again");
        Press(Bike.Press.Map, Bike.Press.Right); Picture("puzzle-menu"); Press(Bike.Press.Ok); Must(chess.Nudge == Right1().From, "Help shows no man"); Picture("help"); chess.Help(); Must(chess.Hinted == Right1(), "More help shows no move"); Picture("help-more");
        var way = Right1(); Bars(Move.Name(way.From), Move.Name(way.To)); Ride(0.5); Must(chess.PuzzleState == PuzzleState.Solved && chess.PuzzleOver, "The bars didn't solve it"); Picture("solved-late"); string first = chess.Puzzle!.Id; Ride(4); Must(chess.Puzzle?.Id == first, "The next one came by itself without being asked to"); Press(Bike.Press.Ok); Must(chess.Puzzle?.Id != first && chess.MyTurn, "OK didn't bring the next");
        // left alone in the middle, the same one is there after a new start
        chess.Keep(); again = new ChessTable(play, save + ".chess") { Open = true }; again.StartPuzzles("mate1"); Must(again.Puzzle?.Id == chess.Puzzle?.Id && again.Waits, "The puzzle wasn't kept"); again.StopPuzzles(); Must(again.Match.Now.Fen() == game, "The game under the puzzles wasn't kept"); chess.Keep();
        // a longer one at the first try, with the answers of the other side; then the next by itself
        chess.StartPuzzles("mate2"); Ride(0.3); Must(chess.Puzzle?.Kind == "mate2", "No mate in two"); int rated = chess.Rating; chess.Move(Right1()); Ride(0.5); Must(chess.PuzzleState == PuzzleState.Answers, "A right move isn't told"); Picture("right"); Ride(1.2); Must(chess.MyTurn && chess.Match.Moves.Count == 2, "The other side didn't answer"); wants.ChessHands = true; chess.Move(Right1()); Ride(0.45); Must(chess.PuzzleState == PuzzleState.Solved && chess.Rating > rated, "At the first try, and no better rated"); Picture("solved"); string was = chess.Puzzle!.Id; Ride(2.6); Must(chess.Puzzle?.Id != was && chess.MyTurn, "Hands-free, the next doesn't come by itself"); wants.ChessHands = false;
        chess.StartPuzzles("mate3"); Ride(0.2); chess.ShowAnswer(); Ride(1.5); Must(!chess.MyTurn, "The rider moves while the answer is shown"); Ride(6); Must(chess.PuzzleOver, "The answer has no end"); Picture("shown"); was = chess.Puzzle!.Id; chess.SkipPuzzle(); Must(chess.Puzzle?.Id != was, "Nothing was skipped"); chess.StartPuzzles(); Ride(0.2); Picture("any"); Must(play.Hero.Metres > metres + 100, "Nobody rode during the puzzles");
        // a fight puts a puzzle aside as well; Back leads to the first page, and Go on to the game
        Press(Bike.Press.Map); for (int i = 0; i < 5; i++) Press(Bike.Press.Right); Press(Bike.Press.Ok); Must(screen.ChessOpen == "ChessFirst", "No way back from the puzzles"); Press(Bike.Press.Ok); Ride(0.8); Must(chess is { Mode: ChessMode.Game, Going: true } && chess.Match.Moves.Count is > 0 and < 5, "Go on didn't go on with the game"); Picture("game-again"); play.Hero.Counts.TryGetValue("chess rating", out int now); Must(now == chess.Rating && now > 0, "The rating stands nowhere");
        // the adventure, and somebody who wants to fight
        play.Adventure(); Ride(1); if (!screen.ChessStands) screen.Chess(); Ride(1); Must(screen.ChessStands, "No board in the adventure"); if (!chess.White) Waits(); Picture("adventure"); play.Game.Begin(Foes.Of("rat")); play.FoeAt = 14; Ride(0.5); Must(!screen.ChessStands && !chess.MyTurn && !play.Reading, "The board stays in a fight"); Picture("fight"); play.Game.Leave(); Ride(1); Must(screen.ChessStands, "The board didn't come back after the fight");
        screen.Chess(); Ride(0.2); Must(!screen.ChessStands && !play.Reading, "The board didn't go"); view.Finish(); foreach (string w in wrong) Console.WriteLine("WRONG: " + w); foreach (string old in Directory.GetFiles(dir, "film.rider*")) File.Delete(old); return wrong.Count == 0 ? 0 : 1;
    }
}
