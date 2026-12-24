using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>`Rider film-shelf OUT [-grey | -level DIR] [-size WxH] [-ui 0|1|2]`: what chess brings, as a page: before the first game, after some weeks, and with all of it. Checks on the way that the news is told once and in every way of riding.</summary>
static class FilmShelf
{
    [Verb("film-shelf")]
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs { Effort = 0.7f }; var play = Start.Game([.. args, "-ftp", "200"], legs, null); var view = new View(gpu, play, 0, null, null, Old.Asked.Wants(args)); var screen = view.Screen; const float dt = 1 / 30f; List<string> wrong = [], heard = [];
        void Ride(double seconds) { for (int i = 0; i < seconds * 30; i++) { play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); if (i % 10 == 0) view.Frame(dt, null); } }
        void Picture(string name) { Ride(0.3); view.Cut(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Solved(int n, int kinds) { var c = play.Hero.Counts; for (int i = 0; i < n; i++) { c["chess tried"] = c.GetValueOrDefault("chess tried") + 1; c["chess rating"] = Math.Min(2010, 800 + 5 * c["chess tried"]); play.Game.ChessSolved(ChessDeeds.Kinds[i % kinds], 900, true); } }
        play.Heard += e => { if (e.What == What.Feat) heard.Add(e.Who); };
        play.JustRide(); Ride(3); screen.ChessShelf(); Picture("empty"); screen.ChessShelf();
        play.Game.ChessBeat("charlie", 0); Ride(0.2); if (heard is not ["trophy_charlie"]) wrong.Add($"Heard of {string.Join(", ", heard)}"); Picture("told");
        play.Game.ChessBeat("chicken", 0); play.Game.ChessBeat("romeo", 5); Solved(47, 6); Ride(0.5); screen.ChessShelf(); Picture("some"); screen.ChessShelf();
        foreach (var p in Players.All) play.Game.ChessBeat(p.Id, 1); Solved(260, ChessDeeds.Kinds.Length); play.Game.Day = () => 800000; Solved(3, 1); Ride(0.5); if (heard.Count != ChessDeeds.Feats.Length || heard.Distinct().Count() != heard.Count) wrong.Add($"{heard.Count} told of {ChessDeeds.Feats.Length}"); screen.ChessShelf(); Picture("all"); screen.ChessShelf();
        play.Adventure(); foreach (string l in new[] { "hat_knight", "cape_board", "bell_pawn", "flag_fallen" }) play.Hero.Show(l); Ride(4); Picture("worn");
        view.Finish(); foreach (string w in wrong) Console.WriteLine("WRONG: " + w); return wrong.Count == 0 ? 0 : 1;
    }
}
