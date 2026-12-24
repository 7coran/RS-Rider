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
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, save); var view = new View(gpu, play, 0, null, null, Old.Asked.Wants(args)); var screen = view.Screen; var chess = play.Chess; const float dt = 1 / 30f; var wrong = new List<string>();
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { if (play.Game.Doing == Doing.Riding) (legs.Effort, legs.From, legs.To) = (0.7f, 85, 90); play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); if (i % 3 == 0 && play.Level == null || i % 10 == 0) view.Frame(play.Level == null ? 3 * dt : 10 * dt, null); } }
        void Picture(string name) { Ride(0.3); if (only != null && !only.Contains(name)) return; view.Cut(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(params Bike.Press[] all) { foreach (var p in all) { play.Bike.Press(p); Ride(0.15); } }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }
        void Waits(double most = 12) { for (double t = 0; t < most && chess.Going && !chess.MyTurn; t += 0.2) Ride(0.2); }
        // the bars walk to a move: first the man, then where it goes
        void Bars(string from, string to) { for (int part = 0; part < 2; part++) { int want = Move.Square(part == 0 ? from : to), n = 0; while (screen.ChessMark != want && n++ < 40) Press(Bike.Press.Right); Must(screen.ChessMark == want, $"The bars never came to {(part == 0 ? from : to)}"); if (part == 1) Picture("choosing"); Press(Bike.Press.Ok); } }

        play.JustRide(); Ride(4); screen.Chess(); Ride(0.3); Must(screen.ChessStands && !chess.Going, "The first time nobody asks who to play"); Picture("list");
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
        // the adventure, and somebody who wants to fight
        play.Adventure(); Ride(1); if (!screen.ChessStands) screen.Chess(); Ride(1); Must(screen.ChessStands, "No board in the adventure"); if (!chess.White) Waits(); Picture("adventure"); play.Game.Begin(Foes.Of("rat")); play.FoeAt = 14; Ride(0.5); Must(!screen.ChessStands && !chess.MyTurn && !play.Reading, "The board stays in a fight"); Picture("fight"); play.Game.Leave(); Ride(1); Must(screen.ChessStands, "The board didn't come back after the fight");
        screen.Chess(); Ride(0.2); Must(!screen.ChessStands && !play.Reading, "The board didn't go"); view.Finish(); foreach (string w in wrong) Console.WriteLine("WRONG: " + w); foreach (string old in Directory.GetFiles(dir, "film.rider*")) File.Delete(old); return wrong.Count == 0 ? 0 : 1;
    }
}
