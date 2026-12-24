using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>`Rider chess-clock`: fast games and hands-free chess on a made-up ride, without a picture: when the clock runs and when it waits, what is kept, the end by time, and a whole game after which the next one begins by itself. Fails when one of it doesn't hold.</summary>
static class ChessClockTrial
{
    [Verb("chess-clock")]
    static int Run(string[] args)
    {
        string dir = Directory.CreateTempSubdirectory("chess").FullName, save = Path.Combine(dir, "trial.rider"); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, save); var c = play.Chess; const float dt = 1 / 30f; int wrong = 0; void Must(bool so, string what) { if (!so) { wrong++; Console.WriteLine("WRONG  " + what); } }
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { (legs.Effort, legs.From, legs.To) = (0.7f, 85, 90); play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); c.Step(); if (c.Searching || c.Thinks) Thread.Sleep(1); } }
        void Waits() { for (int i = 0; i < 400 && c.Going && !c.MyTurn; i++) Ride(0.1); }
        bool Near(double a, double b) => Math.Abs(a - b) < 0.15; var helper = Players.Of("reldo")!.Manner; void Best(ulong seed) => c.Move(Mind.Think(c.Match, helper, seed).Move);
        play.JustRide(); Ride(1); c.Open = true; c.Colour = 0; c.Minutes = 3; c.Begin(Players.Of("charlie")!); Ride(3);
        Must(c is { Timed: 3, Runs: false } && c.Clock(true) == 180, "The clock runs before anybody has moved"); Must(c.Move("e2", "e4"), "No first move"); Waits(); Must(c.Clock(false) == 180, "Their clock ran on the first move");
        double had = c.Clock(true); Ride(2); Must(Near(had - c.Clock(true), 2), $"Two seconds cost {had - c.Clock(true):0.00}");
        // put aside for a fight or a question; the ride itself paused; a move being told
        c.Open = false; had = c.Clock(true); Ride(5); c.Open = true; Ride(0.05); Must(Near(had, c.Clock(true)), "The clock ran while the board was away"); had = c.Clock(true); for (int i = 0; i < 100; i++) c.Step(); Must(had == c.Clock(true), "The clock ran in a pause");
        c.Move("d2", "d4"); Waits(); bool talks = true; c.Speaks = () => talks; had = c.Clock(true); Ride(1.5); Must(had == c.Clock(true), "The clock ran before the move was told"); Ride(5); Must(c.Clock(true) < had, "A voice that never ends holds the clock for ever"); talks = false;
        c.Bonus = ChessTable.VoiceTime; had = c.Clock(true); Best(3); Must(Near(c.Clock(true), had + 3), "No seconds back for a move"); c.Bonus = 0; had = c.Clock(false); Ride(0.3); double theirs = c.Clock(false); c.Open = false; Ride(20); c.Open = true; Ride(0.1); Must(theirs - c.Clock(false) < 0.3, "They thought on while the board was away"); Waits(); Must(c.Clock(false) < had && c.MyTurn, "They don't use their clock");
        // another start
        c.Keep(); var again = new ChessTable(play, save + ".chess"); Must(again is { Timed: 3, Minutes: 3 } && Near(again.Clock(true), c.Clock(true)) && Near(again.Clock(false), c.Clock(false)), "The clock wasn't kept"); File.WriteAllText(save + ".old.chess", "game romeo white e2e4 e7e5\nhints 1 200\nscore romeo 2 1 0\n"); var old = new ChessTable(play, save + ".old.chess"); Must(old is { Timed: 0, Other.Id: "romeo", Hints: 1 } && old.Match.Moves.Count == 2 && old.Against(old.Other!).Won == 2, "A game from before the clocks isn't read");
        // nobody moves: the time is up
        int lost = c.Against(c.Other!).Lost; Ride(c.Clock(true) + 1); Must(!c.Going && c is { Won: false, Match.Why: "time", NextIn: 0 } && c.Why == " on time" && c.Clock(true) == 0 && c.Against(c.Other!).Lost == lost + 1, $"Out of time and the game stands so: {c.Match.Outcome}{c.Why}"); Ride(9); Must(!c.Going, "A game began by itself though nobody asked for it");
        // without hands: what is heard is played, and after the end comes another
        c.HandsFree = true; c.Minutes = 1; c.Begin(Players.Of("chicken")!); c.Propose("e2", "e5"); Must(c.Match.Moves.Count == 0, "A wrong move was made"); c.Propose("e2", "e4"); Must(c.Match.Moves.Count == 1 && c.Shown == null, "A spoken move isn't made"); Waits(); int n = 0; while (c.Going && n++ < 200) { if (c.MyTurn) { Ride(0.3); if (c.Going) Best((ulong)n); } else Waits(); }
        Console.WriteLine($"a minute against {c.Other!.Name}: {c.Match.Outcome}{c.Why} after {c.Match.Moves.Count} half moves, {ChessClock.Says(c.Clock(true))} and {ChessClock.Says(c.Clock(false))} left"); Must(!c.Going && c.NextIn > 0, "Nothing begins after the end"); var words = ChessAloud.News(c); Must(words.Length > 0 && words[^1] is "you_win" or "you_lose" or "draw" or "stalemate", $"The end is told as \"{string.Join(' ', words)}\"");
        Ride(3); c.Open = false; Ride(20); c.Open = true; Ride(1); Must(!c.Going && c.NextIn > 0, "The pause before the next game went by while the board was away"); Ride(8); Must(c.Going && c.Match.Moves.Count == 0 && c.Clock(true) == 60, "No other game began by itself");
        Must(string.Join(' ', ChessAloud.News(c)) == "minutes_1 you_white your_move", "The beginning isn't told"); c.Resign(); Must(c.NextIn == 0, "Whoever never moved gets another game");
        Directory.Delete(dir, true); Console.WriteLine(wrong == 0 ? "The clock holds." : $"{wrong} wrong"); return wrong == 0 ? 0 : 1;
    }

    /// <summary>`Rider film-chess-clock OUT [-grey | -level DIR] [-size WxH] [-ui 0|1|2] [-only NAME,...]`: the choice of minutes, a fast game from both sides, one that is nearly over, the end, and the options.</summary>
    [Verb("film-chess-clock")]
    static int Film(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); string[]? only = Start.Option(args, "-only")?.Split(','); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        string save = Path.Combine(dir, "film.rider"); foreach (string f in Directory.GetFiles(dir, "film.rider*")) File.Delete(f); using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, save); var wants = Old.Asked.Wants(args); var view = new View(gpu, play, 0, null, null, wants); var screen = view.Screen; var c = play.Chess; const float dt = 1 / 30f; int wrong = 0; void Must(bool so, string what) { if (!so) { wrong++; Console.WriteLine("WRONG: " + what); } }
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { if (play.Game.Doing == Doing.Riding) (legs.Effort, legs.From, legs.To) = (0.7f, 85, 90); play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); if (i % 3 == 0) view.Frame(3 * dt, null); } }
        void Picture(string name) { Ride(0.3); if (only != null && !only.Contains(name)) return; view.Cut(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(Bike.Press p) { play.Bike.Press(p); Ride(0.15); } void Waits() { for (int i = 0; i < 60 && c.Going && !c.MyTurn; i++) Ride(0.2); }
        wants.ChessColour = 0; play.JustRide(); Ride(3); screen.ChessFast(); Ride(0.3); Picture("minutes"); Press(Bike.Press.Ok); Must(c.Minutes == 5, $"OK on the minutes gave {c.Minutes}"); Picture("with"); Press(Bike.Press.Ok); Must(c is { Going: true, Timed: 5 }, "No fast game began"); Picture("begins");
        c.Move("e2", "e4"); Waits(); c.Move("g1", "f3"); Waits(); Ride(4); Picture("mine"); c.Move("f1", "c4"); Ride(0.2); Picture("theirs"); Waits(); Press(Bike.Press.Map); Picture("menu"); Press(Bike.Press.Back);
        while (c.Going && c.Clock(true) > 9.4) Ride(0.5); Picture("low"); wants.ChessHands = true; Ride(11); Must(c is { Going: false, NextIn: > 0 }, "The time didn't run out, or nothing comes next"); Picture("end"); Ride(8); Must(c.Going && c.Match.Moves.Count == 0, "No next game"); Picture("next");
        screen.Chess(); Ride(0.3); screen.ShowSection("Game", "Chess"); Picture("options"); view.Finish(); foreach (string f in Directory.GetFiles(dir, "film.rider*")) File.Delete(f); return wrong == 0 ? 0 : 1;
    }
}
