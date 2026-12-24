using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Rider.Bike;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// For whoever works on how riding feels. `Rider film-ride OUT.mp4 -level DIR`: somebody rides a piece of a route as a script says, as a film. Beside it lies OUT.csv with where the bike,
/// the eye and the body were in every frame, and what is told at the end is how smooth all that was. `-dry` draws nothing and takes seconds.
/// `-route tea -at 20` where to begin, percent; `-do steady|sprint|stop|start|weave` what the legs do (several of either with commas); `-seconds 12`, `-fps 60` steps, `-every 2` of them drawn; `-size 640x360`, `-foot` somebody jogs (`-do` also walk, jog, all: walk, jog, sprint, stop, start), `-from side|front|close` an eye beside the rider that goes along with them, `-body local_man` who it is, `-calm`, `-interface`, `-uneven` frames of unequal length, `-sway 0` to 1.
/// </summary>
static class FilmRide
{
    public static int Run(string[] args)
    {
        string file = args[1], csv = ""; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!); bool dry = args.Contains("-dry");
        var size = (Start.Option(args, "-size") ?? "640x360").Split('x').Select(uint.Parse).ToArray(); (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        float seconds = Start.Number(args, "-seconds", 12), fps = Start.Number(args, "-fps", 60), at = Start.Number(args, "-at", 20) / 100; int every = (int)Start.Number(args, "-every", 2); string does = "";
        using var gpu = new Gpu(false, Start.Option(args, "-card"), 0, 0);
        var who = new Somebody("film", 220, 75, 0.8f, 1, args.Contains("-foot")); var (play, legs) = RouteTrial.Game([.. args, "-ftp", "220"], who, 60, 4); var robot = new RouteRobot(play, legs, who, 4); var feet = who.Feet ? new StepTrial.Feet() : null; if (feet != null) play.Bike.Body = feet;
        foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
        void Once(float dt) { robot.Step(); feet?.Set(does, -1); play.Bike.Pump(play.Time); play.Step(dt); }
        for (int i = 0; i < 300; i++) Once(1 / 60f);
        // several routes, and several ways to ride each, share one world: loading it takes longer than the ride
        string[] routes = (Start.Option(args, "-route") ?? "tea").Split(','), ways = (Start.Option(args, "-do") ?? "steady").Split(','); View? view = null;
        foreach (string id in routes) foreach (string way in ways) { does = way; csv = Path.ChangeExtension(file, null) + (routes.Length * ways.Length > 1 ? $"-{id}-{way}" : "") + ".csv"; One(play.Routes.All.First(r => r.Id == id)); }
        return 0;
        void One(Route route)
        {
        play.Routes.Leave(); play.Routes.Begin(route);
        while (play.Routes.Last == null && (play.Routes.Now != RouteRide.Stage.On || play.Routes.Metres < at * play.Routes.Track!.Length)) Once(1 / 60f);
        view ??= new View(gpu, play, 0, wants: new() { Sway = Start.Number(args, "-sway", 1), Body = Start.Option(args, "-body") ?? new Old.Wants().Body }) { Bare = !args.Contains("-interface"), Try = 0 }; view.Dry = dry; view.Beside = Start.Option(args, "-from") switch { "side" => new(2.7f, 1.05f, 0.1f), "front" => new(1.0f, 1.25f, 2.7f), "close" => new(-0.7f, 1.6f, -2.3f), _ => null };
        view.Cut(); view.Frame(1 / fps, null); if (!dry) { view.Load(); view.Frame(1 / fps, null); }
        using var film = dry ? null : Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {size[0]}x{size[1]} -r {(fps / every).ToString(CultureInfo.InvariantCulture)} -i - -c:v libx264 -crf 17 -pix_fmt yuv420p \"{Path.ChangeExtension(csv, ".mp4")}\"") { RedirectStandardInput = true });
        var all = new List<Row>(); var clock = Stopwatch.StartNew(); var dice = new Random(3); float t = 0;
        for (int n = 0; t < seconds; n++)
        {
            float dt = args.Contains("-uneven") ? 1 / fps * (0.6f + 0.8f * (float)dice.NextDouble() + (dice.Next(60) == 0 ? 2 : 0)) : 1 / fps; t += dt;
            robot.Step(); float want = Want(does, t); legs.Effort = want; legs.Coast = want == 0; legs.Sprint = want > 1.6f; feet?.Set(does, t);
            play.Bike.Steer(does == "weave" ? MathF.Sign(MathF.Sin(t * 1.6f)) : 0, does == "stop" && t is > 4 and < 8 ? 1 : 0);
            play.Bike.Pump(play.Time); play.Step(dt); view.Dry = dry || n % every != 0; view.Frame(dt, null);
            if (film != null && n % every == 0) { var p = view.Picture(); film.StandardInput.BaseStream.Write(p, 0, p.Length); }
            var r = play.Riding; var e = view.Sees; var (body, yaw, lean) = view.Bike; all.Add(new(t, dt, play.Speed, body, yaw, lean, e.At, e.Ahead, MathF.Asin(Math.Clamp(e.Right.Y, -1, 1)), 2 * MathF.Atan(1 / e.Fy), play.Now.Cadence, view.Saddle.Turn, view.Saddle.Spin, view.Saddle.Seat, view.Saddle.Lean, view.Hidden));
        }
        if (film != null) { film.StandardInput.Close(); film.WaitForExit(); }
        File.WriteAllLines(csv, all.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.T:0.0000},{r.Speed:0.000},{r.At.X:0.0000},{r.At.Y:0.0000},{r.At.Z:0.0000},{r.Yaw:0.00000},{r.Lean:0.00000},{r.Eye.X:0.0000},{r.Eye.Y:0.0000},{r.Eye.Z:0.0000},{r.Looks.X:0.00000},{r.Looks.Y:0.00000},{r.Looks.Z:0.00000},{r.Roll:0.00000},{r.Wide:0.00000},{r.Cadence:0.0},{r.Spin * 9.55f:0.0},{r.Turn:0.000},{r.Sits.Steer:0.0000},{r.Tips:0.0000},{r.Sits.Stand:0.000},{r.Sits.Low:0.000},{r.Sits.Down:0.000},{(r.Hidden ? 1 : 0)}")).Prepend("t,speed,x,y,z,yaw,lean,ex,ey,ez,lx,ly,lz,roll,wide,cadence,spin,crank,bars,tips,stand,low,foot,hidden"));
        Console.WriteLine($"{route.Id} {does}"); Tell(all); if (!dry) Console.WriteLine($"{all.Count / every} pictures in {clock.Elapsed.TotalSeconds:0} s");
        }
    }

    readonly record struct Row(float T, float Dt, float Speed, Vector3 At, float Yaw, float Lean, Vector3 Eye, Vector3 Looks, float Roll, float Wide, float Cadence, float Turn, float Spin, Bicycle.Seat Sits, float Tips, bool Hidden);

    /// <summary>What the legs are at, as a share of what they hold for an hour. Before the film begins they ride along.</summary>
    public static float Want(string does, float t) => does switch
    {
        "sprint" => t is > 3 and < 9 ? 1.9f : t is >= 9 and < 13 ? 0 : 0.8f, "stop" => t is > 4 and < 10 ? 0 : 0.9f, "start" => t is > 1 and < 9 ? 0 : 1, "easy" => 0.4f, _ => 0.85f,
    };
    /// <summary>How uneven the ways of the bike, the eye and the view were. Pushes are metres a second squared, turns degrees a second; "worst" is what only one frame in a hundred goes beyond.</summary>
    static void Tell(List<Row> all)
    {
        string Of(string name, Func<int, float> what, string unit) { var v = Enumerable.Range(3, all.Count - 6).Select(i => MathF.Abs(what(i))).Order().ToArray(); return $"  {name,-34} usual {v[v.Length / 2],8:0.00}   worst {v[(int)(v.Length * 0.99f)],8:0.00}   most {v[^1],8:0.00} {unit}"; }
        float Rate(Func<Row, float> f, int i) => (f(all[i]) - f(all[i - 1])) / all[i].Dt; float Turn(int i) => MathF.IEEERemainder(all[i].Yaw - all[i - 1].Yaw, MathF.Tau) / all[i].Dt * 57.3f;
        Vector3 Go(Func<Row, Vector3> f, int i) => (f(all[i]) - f(all[i - 1])) / all[i].Dt; float Push(Func<Row, Vector3> f, int i) => ((Go(f, i) - Go(f, i - 1)) / all[i].Dt).Length();
        float Looks(int i) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(all[i].Looks), Vector3.Normalize(all[i - 1].Looks)), -1, 1)) / all[i].Dt * 57.3f;
        Console.WriteLine(Of("bike turns", Turn, "deg/s")); Console.WriteLine(Of("bike's turning changes", i => (Turn(i) - Turn(i - 1)) / all[i].Dt, "deg/s2")); Console.WriteLine(Of("bike pushed about", i => Push(r => r.At, i), "m/s2"));
        Console.WriteLine(Of("lean", i => all[i].Lean * 57.3f, "deg")); Console.WriteLine(Of("lean changes", i => Rate(r => r.Lean, i) * 57.3f, "deg/s")); Console.WriteLine(Of("eye pushed about", i => Push(r => r.Eye, i), "m/s2"));
        Console.WriteLine(Of("view turns", Looks, "deg/s")); Console.WriteLine(Of("view's turning changes", i => (Looks(i) - Looks(i - 1)) / all[i].Dt, "deg/s2")); Console.WriteLine(Of("width changes", i => Rate(r => r.Wide, i) * 57.3f, "deg/s"));
        // where the rider stands in the picture: how much they slide about in it
        float Off(int i) { var to = Vector3.Normalize(all[i].At + Vector3.UnitY - all[i].Eye); var ahead = Vector3.Normalize(all[i].Looks); var right = Vector3.Normalize(new Vector3(ahead.Z, 0, -ahead.X)); return MathF.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, ahead)) * 57.3f; }
        Console.WriteLine(Of("rider beside the middle", Off, "deg")); Console.WriteLine(Of("eye's distance changes", i => (Vector3.Distance(all[i].Eye, all[i].At) - Vector3.Distance(all[i - 1].Eye, all[i - 1].At)) / all[i].Dt, "m/s"));
        if (all.Any(r => r.Spin > 0)) { Console.WriteLine(Of("cranks speed up", i => Rate(r => r.Spin, i), "rad/s2")); Console.WriteLine(Of("bars turn", i => Rate(r => r.Sits.Steer, i) * 57.3f, "deg/s")); Console.WriteLine(Of("bike tips over", i => Rate(r => r.Tips, i) * 57.3f, "deg/s")); }
        int hid = 0, times = 0; for (int i = 0; i < all.Count; i++) if (all[i].Hidden) { hid++; if (i == 0 || !all[i - 1].Hidden) times++; } Console.WriteLine($"  a wall between eye and rider       {100f * hid / all.Count:0.0} % of the frames, {times} times; width at rest {100f * Enumerable.Range(1, all.Count - 1).Count(i => all[i].Wide == all[i - 1].Wide) / all.Count:0} %");
        Console.WriteLine($"  speed {all.Min(r => r.Speed) * 3.6f:0} to {all.Max(r => r.Speed) * 3.6f:0} km/h");
    }
}
