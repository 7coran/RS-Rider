using Rider.Bike;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider film-just OUT [-only ride,climb]`: what somebody sees who only rides, from the first metres to the card at the end.</summary>
static class FilmJust
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var only = Start.Option(args, "-only")?.Split(',').ToHashSet(); var (p, legs) = RouteTrial.Game(args, new("film", 200, 75, 0.74f, 1, args.Contains("-foot")), 40, 3);
        var feet = args.Contains("-foot") ? new RobotFeet(p.Bike) : null; var begin = new Begin(p.Bike, null, legs, Mode.Bike) { Ready = true, Play = p, Hero = p.Hero, Wants = new() { Met = true } }; var view = new View(gpu, p, 0, null, begin, new() { Size = int.Parse(Start.Option(args, "-ui") ?? "1") }); const float dt = 1 / 60f; float steer = 0;
        begin.Show(); begin.Go(false); for (int i = 0; i < 600 && begin.Open; i++) begin.Step(dt); p.Adventure(); p.Bike.Pretend = feet == null ? legs : null;
        void Once() { legs.Effort = 0.74f; if (feet == null) p.Bike.Steer(steer); else feet.Step(p.Time, legs, steer); p.Bike.Pump(p.Time); p.Step(dt); }
        bool Until(Func<bool> done, double seconds = 1500) { double end = p.Time + seconds; while (!done() && p.Time < end) Once(); return done(); }
        void Take(string name, double shows = 40 * dt)
        {
            if (only != null && !only.Contains(name)) return; view.Cut(); int n = (int)(shows / dt); for (int i = 0; i < n; i++) { Once(); if (i > n - 4 || i % 8 == 0 && p.Level == null) view.Frame(i > n - 4 ? 0.3f : 8 * dt, null); }
            view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Rides.Save(Path.Combine(dir, $"just-{name}.png"), view.Picture()); Console.WriteLine($"{name}: {p.Time:0} s, {p.Sum().Metres:0} m, slope {p.Routes.Slope:P1}, {p.Riding.At:0}");
        }
        bool Clear() => p.Riding.ToNext > 16;
        Until(() => p.Time > 6); Take("door");
        // the turns are the rider's: the sign to the goal is green, and a word says where to steer
        if (only == null || only.Contains("turns") || only.Contains("travel")) { p.Guided = false; p.Lead(p.Roads.Spots.Where(s => s.Kind == "bank").MaxBy(s => System.Numerics.Vector3.Distance(s.At, p.Riding.At))); Until(() => p.Riding.Best is { } b && b.Road != p.Riding.Next.Road && p.Riding.ToNext is < 34 and > 24 && p.Steers.Contains(": ")); Take("turns"); p.Travel(true); Until(() => p.Riding.ToNext is < 30 and > 20); Take("travel"); p.Travel(false, false); p.Lead((Spot?)null); p.Guided = true; }
        p.JustRide(); Until(() => p.Sum().Metres > 350 && Clear()); Take("ride"); if (only == null || only.Contains("level")) { p.Hero.Points[(int)Skill.Strength] = Levels.Total(p.Hero[Skill.Strength] + 1) - 1; int had = p.Sum().Levels.Length; Until(() => p.Sum().Levels.Length > had); Take("level"); } Until(() => p.Free.Climb is var c && p.Free.Metres > c.From + 90 && p.Free.Metres < c.To - 60 && Clear()); Take("climb"); Until(() => p.Game.Depth > 8 && Clear()); Take("wild");
        Until(() => p.Riding.ToNext is < 34 and > 24 && p.Riding.Ways().Length > 1); steer = -1; Take("hand"); steer = 0; if (only == null || only.Contains("esc")) { view.Screen.Escape(); Take("esc"); view.Screen.Escape(); }
        p.Training.Begin(p.Training.Today); Until(() => false, 30); Take("workout"); p.Training.Leave(); foreach (var q in p.QuickRides()) Console.WriteLine($"  {q.Name}: {q.Line}"); p.QuickRides()[0].Go(); Until(() => p.Routes.Metres > 0.25f * p.Routes.Track!.Length && Clear()); Take("route"); p.Routes.Leave();
        p.Routes.Begin(p.Routes.All.First(r => r.Riders > 0 && p.Routes.Open(r))); Until(() => p.Routes.Metres > 500 && Clear()); Take("race"); p.Routes.Leave(); p.Change(); Take("back"); return 0;
    }
}
