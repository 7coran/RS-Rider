using System.Diagnostics;
using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider film-ramble OUT [-grey] [-film]`: walking freely by W, A, S and D: the question at the start, off the road, along walls, in corners and rooms, talking, fighting and working where one stands, with and without the way shown. `-film` makes a short film of it as well, `-only-film` nothing else.</summary>
static class FilmRamble
{
    [Verb("film-ramble")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); bool films = args.Contains("-film") || args.Contains("-only-film"); const float dt = 1 / 30f;
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs(); var p = Start.Game([.. args, "-ftp", "112"], legs, null); p.Guided = false;
        var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Met = true }; var begin = new Begin(p.Bike, null, legs, Mode.Bike) { Play = p, Wants = wants, Hero = p.Hero, Grey = p.Level == null }; begin.Show(); begin.Ready = true; p.Hero.Name = "Steve"; begin.Go(true);
        var view = new View(gpu, p, 0, null, begin, wants); Vector2 keys = default; float turns = 0, tips = 0; Process? film = null; var walk = Walk.Of("gielinor")!; var dice = new Random(3); for (int i = 0; i < 200 && begin.Open; i++) { begin.Step(dt); view.Screen.Frame(default, dt, default); }
        void Step(bool draws = false)
        {
            p.ByKeys = true; p.RambleKeys(keys, turns * dt, tips * dt, dt); (legs.Alone, legs.From, legs.To) = p.Unmoved(); legs.Effort = 0; p.Bike.Pump(p.Time); p.Step(dt);
            if (film != null || draws) view.Frame(dt, null); else view.Screen.Frame(default, dt, default);
            if (film != null) { var one = view.Picture(); film.StandardInput.BaseStream.Write(one, 0, one.Length); }
        }
        void Go(double s, bool draws = false) { for (double end = p.Time + s; p.Time < end;) Step(draws); }
        void Take(string name) { Go(1, true); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); var at = p.Riding.At; Console.WriteLine($"{name}: {at.X:0.0},{at.Z:0.0} {(p.Rambles ? "free" : "on the road")}, room {walk.Room(at.X, at.Z):0.0}, {p.Game.Doing}, stands at {at.Y:0.0}, the eye {view.Sees.At.X:0.0},{view.Sees.At.Y:0.0},{view.Sees.At.Z:0.0}{(view.Hidden ? ", hidden" : "")}"); }
        void To(Vector3 to, float near, double s)
        {
            float aside = 0; double stuck = 0; var from = p.Riding.At; for (double end = p.Time + s; p.Time < end && Vector3.Distance(p.Riding.At with { Y = 0 }, to with { Y = 0 }) > near;) { var way = to - p.Riding.At; p.EyeYaw = MathF.Atan2(way.X, way.Z) + aside; keys = new(0, 1); Step(); if ((stuck += dt) > 1) { if (Vector3.Distance(from, p.Riding.At) < 2) aside = (float)(dice.NextDouble() * 5 - 2.5); else if (dice.Next(3) == 0) aside = 0; from = p.Riding.At; stuck = 0; } }
            keys = default;
        }
        void Near(Spot s, float metres) { p.Game.Calm(); p.Lead(s.At); for (int i = 0; i < 30 * 900 && p.Wish != null && Vector3.Distance(p.Riding.At, s.At) > 15; i++) Step(); keys = new(0, 1); Step(); To(s.At, metres, 120); }

        p.ByKeys = true; p.AsksKeys = true; Take("first"); p.Choose(0); Go(0.5);
        if (films) { film = Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {Start.Option(args, "-size") ?? "1280x720"} -r 30 -i - -c:v libx264 -crf 20 -pix_fmt yuv420p \"{Path.Combine(dir, "walk.mp4")}\"") { RedirectStandardInput = true })!; keys = new(0, 1); Go(3); keys = new(1, 1); Go(2.5); keys = new(0, 1); turns = 0.8f; Go(1.5); turns = 0; p.Runs = true; Go(4); keys = new(-1, 0); Go(2); p.Runs = false; keys = new(0, 1); turns = -0.9f; Go(2); turns = 0; Go(4); keys = default; Go(1); film.StandardInput.Close(); film.WaitForExit(); film = null; if (args.Contains("-only-film")) return 0; }
        keys = new(0.6f, 1); Go(5); Take("off"); keys = new(0, 1); p.Runs = true; Go(4); Take("run"); p.Runs = false; keys = new(0, 1); Go(12); Take("wall"); keys = new(0, -1); Go(2); Take("towards"); keys = default; tips = 1; Go(0.8); tips = 0; Take("above"); p.EyeDown = Play.Down1;
        if (!args.Contains("-rooms")) { Near(p.Roads.Spots.First(s => s.Kind == "talk" && p.Game.Journal.Offers.Any(q => q.Giver == s.What)), 2.5f); Take("giver"); p.Bike.Press(Bike.Press.Ok); Go(1.5); Take("talk"); for (int i = 0; i < 40 && (p.Said != null || p.Choices.Length > 0); i++) { if (p.Choices.Length > 0) p.Choose(0); else p.Next(); Go(0.3); }
        Near(p.Roads.Spots.First(s => s.What == "rat"), 4); Take("rat"); p.Go(); Go(5); Take("fight"); p.Game.Calm(); Go(1); Near(p.Roads.Spots.First(s => s.Kind == "job" && s.What == "chop"), 4); Take("tree"); p.Go(); Go(5); Take("chop"); p.Away(); }
        p.Unguided = true; keys = new(0, 1); Go(4); Take("unguided");
        // into every room there is near a talk
        int n = 0; foreach (var s in p.Roads.Spots.Where(s => s.Kind is "talk" or "shop" or "bank").DistinctBy(s => s.What).OrderBy(s => s.What == "Roald" ? 0 : 1).Take(24)) { if (p.Stands2?.Invoke(s) is not { } there || n >= 6) continue; Near(s, 4); To(there, 1.6f, 25); keys = default; Take($"room{n++}-{s.What.Replace(' ', '_')}"); }
        return 0;
    }
}
