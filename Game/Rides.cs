using System.Numerics;
using System.Diagnostics;
using Rider.Bike;
using Rider.Rules;
using SDL;
using Sapien.Engine;
using StbImageWriteSharp;

namespace Rider.Game;

/// <summary>The two ways to see the game: in a window, and as pictures of a scripted ride without one.</summary>
static class Rides
{
    /// <summary>`Rider film OUT -moments 20,95 [-minutes N]`: the robot rides, and the named seconds become pictures. "-when fight,work,talk,junction,win" takes the first moment of each kind. "-coached Key" or "All" writes what the coach says.</summary>
    public static int Film(string[] args)
    {
        string dir = args.Length > 1 ? args[1] : "out"; Directory.CreateDirectory(dir);
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        if (args.Contains("-lean")) return FilmLean(dir, args);
        if (args.Contains("-foot")) return FilmFeet(dir, args);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var legs = new KeyLegs(); var play = Start.Game(args, legs, Copy(args)); var robot = new Robot(play, legs);
        foreach (var w in new[] { ("mine", 10), ("smelt", 5), ("make", 1) }) robot.Wishes.Enqueue(w);
        if (args.Contains("-rich")) Rich(play.Hero);
        // -looks hat_cone,cape_towel,bell_duck: with these on
        foreach (var look in (Start.Option(args, "-looks") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) play.Hero.Shown[look[..look.IndexOf('_')]] = look;
        var begin = args.Contains("-begin") ? new Begin(play.Bike, null, legs, Mode.Bike) : null; var wants = Old.Asked.Wants(args); wants.CoachWrites = true; var view = new View(gpu, play, 0, null, begin, wants);
        // -tracks DIR: with the music in that folder, unheard, for a picture of its tab
        using var noise = Start.Option(args, "-tracks") is { } tracks ? new Noise(play, Path.Combine(Start.Content, "sound"), tracks) : null; if (noise != null) { noise.OpenSilent(); view.Screen.Music = noise.Music; }
        var coach = view.Screen.Coach = new Coach(Start.Content) { How = Enum.Parse<Talks>(Start.Option(args, "-coached") ?? "Off", true) };
        var moments = (Start.Option(args, "-moments") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToList();
        var when = (Start.Option(args, "-when") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        double most = 60 * (double.TryParse(Start.Option(args, "-minutes"), out double m) ? m : 30);
        const float dt = 1 / 60f;
        for (int n = 0; play.Time < most && moments.Count + when.Count > 0; n++)
        {
            play.Bike.Pump(play.Time); robot.Stays = args.Contains("-job"); robot.Step(); play.Step(dt); coach.Step(play, dt); noise?.Frame(play.Riding.At, play.Riding.Ahead, dt, false);
            if (when.Contains("workout") && play.Time > 5 && play.Training.Run == null) play.Training.Begin(play.Training.All[6]); if (play.Time > 12 && play.Training.Run is { Index: 0 } warm) warm.Skip();
            if (when.Contains("chest") && play.Time > 12 && play.ChestAt < 0) play.ChestAt = play.Time;
            // straight into a fight or a piece of work, for a picture of it: -foe gate1 (with ! the superior kind), -job mine2
            if (play.Time > 6 && play.Game.Doing == Doing.Riding) { if (Start.Option(args, "-foe") is { } foe) { play.Hero.Seals = 8; play.Game.Grade = Grade.Elite with { Superior = foe.EndsWith('!') ? 1 : 0 }; if (play.Game.Begin(Foes.Of(foe.TrimEnd('!')))) play.FoeAt = 14; } else if (Start.Option(args, "-job") is { } job) play.Game.Begin(Jobs.Of(job)); }
            string? name = moments.FirstOrDefault(t => t <= play.Time, -1) is > 0 and var at ? at.ToString("0000") : when.FirstOrDefault(w => Is(w, play));
            if (name == null) continue;
            moments.RemoveAll(t => t <= play.Time); when.Remove(name);
            string[] part = name.Split('-'); if (part[0] == "tab") view.Screen.Open(Enum.Parse<Old.Tab>(part[1], true)); if (part[0] == "pane") view.Screen.Show(Enum.Parse<Old.Pane>(part[1], true), part.ElementAtOrDefault(2)); play.Sheet = part[0] == "walk" || name == "pane-next";
            if (part.ElementAtOrDefault(part[0] == "pane" ? 3 : 2)?.Split('x') is { Length: 2 } p2) { var spot = new Vector2(int.Parse(p2[0]) / (Renderer.Width * 540f / Renderer.Height), int.Parse(p2[1]) / 540f); view.Hand = new() { At = spot, Right = args.Contains("-right"), Pressed = args.Contains("-click") }; }
            view.Cut();
            for (int i = 0; i < 40; i++) { play.Bike.Pump(play.Time); robot.Step(); play.Step(dt); coach.Step(play, dt); if (name == "caught") view.Frame(dt, null); else if (i > 36 || i % 8 == 0 && play.Level == null) view.Frame(i > 36 ? 0.3f : 8 * dt, null); }
            var clock = Stopwatch.StartNew(); view.Load(); double loaded = clock.Elapsed.TotalSeconds; for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null);
            if (play.Level != null) Console.WriteLine($"  there after {loaded:0} s, at rest after {clock.Elapsed.TotalSeconds - loaded:0} s more");
            Save(Path.Combine(dir, name + ".png"), view.Picture());
            Console.WriteLine($"{(int)play.Time / 60}:{(int)play.Time % 60:00} {name}");
            // -worn 0-3,2-7: the same moment again in each of these, way of fighting and tier, for armour side by side
            foreach (string worn in (Start.Option(args, "-worn") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var style = (Style)(worn[0] - '0'); int tier = worn[^1] - '0'; foreach (var s in new[] { Slot.Weapon, Slot.Helm, Slot.Body }) play.Hero.Worn[(int)style, (int)s] = new(s, tier, style); play.Hero.Style = style;
                view.Cut(); for (int i = 0; i < view.Settles + 4; i++) view.Frame(1e-4f, null); Save(Path.Combine(dir, $"{name}-{worn}.png"), view.Picture());
            }
            play.Sheet = false; view.Screen.Pane = Old.Pane.None; view.Hand = default; play.Menu.Close();
        }
        foreach (string w in when) Console.WriteLine($"Never came: {w}");
        return when.Count == 0 ? 0 : 1;
    }

    /// <summary>`Rider spots OUT -level DIR [-what mine,smelt]`: every place with something to do, seen from above and behind, to check that what the button says is really there.</summary>
    public static int Spots(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); string[]? what = Start.Option(args, "-what")?.Split(',');
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var play = Start.Game([.. args, "-plain"], new KeyLegs(), null); var view = new View(gpu, play, 0); int n = 0;
        // "-placed": what of our own stands in the level, as somebody sees it who comes along the road
        if (args.Contains("-placed"))
        {
            foreach (var p in Placed.Read())
            {
                var (road, along) = play.Roads.On(p.At with { Y = 2.2f }); var r = play.Roads.All[road]; string name = $"{n++:00}-{Path.GetFileName(p.Model)}"; if (what != null && !what.Contains(n - 1 + "")) continue;
                foreach (int way in new[] { 1, -1 })
                {
                    float back = way * 7; if (along - back < 0 || along - back > r.Length) back = -back; var from = r.Where(along - back).At; (play.Riding.Road, play.Riding.Along) = (road, along); play.Riding.Move(0.01f, 0, 1 / 60f);
                    Save(Path.Combine(dir, $"{name}{(way > 0 ? "a" : "b")}.png"), view.From(from + Vector3.UnitY * 2.6f, p.At with { Y = from.Y + 1.3f }));
                }
                Console.WriteLine($"{name}: near {play.Roads.Nodes[r.From]} to {play.Roads.Nodes[r.To]}");
            }
            return 0;
        }
        foreach (var s in play.Roads.Spots.Where(s => what == null ? s.Kind is not ("talk" or "foe") : what.Contains(s.What) || what.Contains(s.Kind)))
        {
            var (road, along) = play.Roads.On(s.At); (play.Riding.Road, play.Riding.Along) = (road, along); play.Riding.Move(0.01f, 0, 1 / 60f); var at = play.Riding.At; var ahead = play.Riding.Ahead;
            string name = $"{n++:00}-{s.Kind}-{s.What}"; Save(Path.Combine(dir, name + ".png"), view.From(at - ahead * 13 + Vector3.UnitY * 13, at + ahead * 3)); Console.WriteLine($"{name}: road at {at:0.0}, ahead {ahead:0.00}, from {play.Roads.Nodes[play.Roads.All[road].From]} to {play.Roads.Nodes[play.Roads.All[road].To]}");
        }
        return 0;
    }

    /// <summary>`Rider chart -level DIR`: the level photographed from high above (`-one X,Z,METRES,FILE` takes a single piece), for the minimap and the world map, south first. It goes into the level's folder, which never goes into git.</summary>
    public static int Chart(string[] args)
    {
        const int Side = 64, Dots = 4; (Renderer.Width, Renderer.Height) = (Side * Dots * 2, Side * Dots * 2); using var gpu = new Gpu(false, Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-plain"], new KeyLegs(), null); var view = new View(gpu, play, 0);
        if (Start.Option(args, "-one")?.Split(',') is { Length: 4 } one) { Save(one[3], view.Above(new(float.Parse(one[0]), 0, float.Parse(one[1])), float.Parse(one[2]), 90)); return 0; }
        float x0 = MathF.Floor(play.Roads.At.Min(a => a.X) - 24), z0 = MathF.Floor(play.Roads.At.Min(a => a.Z) - 24); int nx = (int)MathF.Ceiling((play.Roads.At.Max(a => a.X) + 24 - x0) / Side), nz = (int)MathF.Ceiling((play.Roads.At.Max(a => a.Z) + 24 - z0) / Side), w = nx * Side * Dots, h = nz * Side * Dots; var all = new byte[w * h * 4]; string level = play.Level!, file = Path.Combine(level, "map.png");
        // `-from N` goes on at a row, in the picture that is there
        int first = int.Parse(Start.Option(args, "-from") ?? "0"); if (first > 0 && StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha) is var had && had.Width == w && had.Height == h) all = had.Data;
        for (int j = first; j < nz; j++) for (int i = 0; i < nx; i++)
        {
            var mid = new Vector3(x0 + (i + 0.5f) * Side, 0, z0 + (j + 0.5f) * Side); var tile = view.Above(mid, Side, 420); int n = Side * Dots;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) for (int c = 0; c < 4; c++) { int sum = 0; for (int s = 0; s < 4; s++) sum += tile[((y * 2 + s / 2) * n * 2 + x * 2 + s % 2) * 4 + c]; all[((j * n + n - 1 - y) * w + i * n + x) * 4 + c] = c == 3 ? (byte)255 : (byte)(sum / 4); }
            if (i < nx - 1) continue;
            var was = (Renderer.Width, Renderer.Height); (Renderer.Width, Renderer.Height) = ((uint)w, (uint)h); Save(file, all); (Renderer.Width, Renderer.Height) = was; Console.WriteLine($"row {j + 1} of {nz}");
        }
        File.WriteAllText(Path.Combine(level, "map.txt"), $"{x0} {z0} {Dots}\n"); return 0;
    }

    /// <summary>`Rider film-route OUT ID -at 5,20,50`: somebody rides one route, and the named percents of it become pictures. "list" and "end" are the list before it and the finish, "times" and "trip" the windows after it, "bag", "coins" and "mud" the first of them on the way. "-foot" jogs, "-twice" rides against a ghost. "-near X,Z": in a race instead, up to three moments (or "-shots N") when several are within 4 m of that place, from the saddle and from "-eye X,Y,Z", and how near anybody came to the gates and signposts.</summary>
    public static int FilmRoute(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir);
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var who = new Somebody("film", 200, 75, 0.74f, 1, args.Contains("-foot")); var (play, legs) = RouteTrial.Game([.. args, "-ftp", "200"], who, 90, 8); var robot = new RouteRobot(play, legs, who, 4); var r = play.Routes.All.First(x => x.Id == args[2]);
        if (!args.Contains("-quests")) foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
        if (r.Of != null) play.Hero.Counts["route " + r.Of] = 1;
        var view = new View(gpu, play, 0); const float dt = 1 / 60f; void Once() { robot.Step(); play.Bike.Pump(play.Time); play.Step(dt); }
        void Take(string name)
        {
            view.Cut();
            // a hill tips the camera slowly, so with the finished level the last steps go by in longer pictures
            for (int i = 0; i < 40; i++) { Once(); if (name == "caught") view.Frame(dt, null); else if (i > 36 || i % 8 == 0 && play.Level == null) view.Frame(i > 36 ? 0.3f : 8 * dt, null); }
            view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null);
            Save(Path.Combine(dir, $"{r.Id}-{name}.png"), view.Picture()); Console.WriteLine($"{r.Id} {name}: {play.Routes.Now} {play.Routes.Metres:0} m at {play.Riding.At:0.0} on road {play.Riding.Road}, {play.Speed * 3.6f:0} km/h, slope {play.Routes.Slope:P1}, felt {play.Now.FeltSlope:P1}");
        }
        for (int i = 0; i < 300; i++) Once();
        var want = (Start.Option(args, "-at") ?? (args.Contains("-near") ? "30" : "list,30")).Split(',').ToList();
        if (args.Contains("-twice")) { play.Routes.Begin(r); while (play.Routes.Last == null) Once(); }
        if (want.Remove("list")) { play.Menu.Open(); while (play.Menu.List[play.Menu.At] != r) play.Menu.Press(Press.Right); Take("list"); play.Menu.Close(); }
        bool end = want.Remove("end"), times = want.Remove("times"), trip = want.Remove("trip"); var things = new[] { "bag", "coins", "mud" }.Where(want.Remove).ToList(); play.Routes.Begin(r); play.Routes.Last = null;
        while (things.Count > 0 && play.Routes.Last == null)
        {
            Once(); if (play.Routes.Now != RouteRide.Stage.On) continue; float m = play.Routes.Metres;
            if (things.Find(t => t == "mud" ? play.Routes.Track!.On(Lies.Mud, m - 4) != null : play.Routes.Ahead(13).Any(f => f.At > m + 9 && f.Item == "coins" == (t == "coins"))) is { } seen) { things.Remove(seen); Take(seen); }
        }
        if (Start.Option(args, "-near")?.Split(',').Select(float.Parse).ToArray() is { } gate)
        {
            // what stands there, and how near anybody's middle comes to it: a gate's leaves and posts, a signpost's post
            Vector2 there = new(gate[0], gate[1]); var eye = Start.Option(args, "-eye")?.Split(',').Select(float.Parse).ToArray(); var solid = new List<(string What, Vector2 A, Vector2 B)>();
            foreach (var p in Placed.Read())
            {
                float turn = p.Yaw * MathF.PI / 180; Vector2 Put(float x, float z) => new Vector2(p.At.X, p.At.Z) + new Vector2(x * MathF.Cos(turn) + z * MathF.Sin(turn), z * MathF.Cos(turn) - x * MathF.Sin(turn)) * p.Size;
                if (p.Model.Contains("gate")) foreach (int s in new[] { -1, 1 }) solid.Add((p.Model, Put(s * 2, 0), Put(s * 2.35f, 2))); else solid.Add((p.Model, Put(0, 0), Put(0, 0)));
            }
            var least = new Dictionary<string, (float Free, string Who)>(); int shots = 0, passed = 0, most = (int)Start.Number(args, "-shots", 3); float until = 0;
            while (play.Routes.Last == null)
            {
                Once(); if (play.Routes is not { Now: RouteRide.Stage.On, Race: { } race, Track: { } track }) continue; int close = 0, seen = 0;
                foreach (var (name, m, x) in race.Field.Where(o => o.Done == null).Select(o => (o.Who.Name, o.Metres, o.Across)).Append(("the rider", play.Routes.Metres, 0)))
                {
                    var at3 = name == "the rider" ? play.Riding.At : track.At(m, x).At; var at = new Vector2(at3.X, at3.Z); if (Vector2.Distance(at, there) < 4) { close++; if (Vector3.Distance(at3, play.Riding.At) < 35) seen++; }
                    foreach (var (what, a, b) in solid) { var way = b - a; float l = way.LengthSquared(), free = Vector2.Distance(at, a + way * (l > 0 ? Math.Clamp(Vector2.Dot(at - a, way) / l, 0, 1) : 0)); string key = $"{what} at {a.X:0.0}, {a.Y:0.0}"; if (free < least.GetValueOrDefault(key, (9, "")).Free) least[key] = (free, name); }
                }
                passed = Math.Max(passed, close); if (seen < (shots == 0 ? 4 : 3) || shots >= most || play.Routes.Metres < until) continue;
                until = play.Routes.Metres + 250; view.Cut(); for (int i = 0; i < 4; i++) view.Frame(0.02f, null); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null);
                Save(Path.Combine(dir, $"{r.Id}-near{shots}.png"), view.Picture()); if (eye != null) { view.Watch = (new(eye[0], eye[1], eye[2]), new(gate[0], eye[1] - 1.6f, gate[1])); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); Save(Path.Combine(dir, $"{r.Id}-near{shots}-aside.png"), view.Picture()); view.Watch = null; }
                Console.WriteLine($"{r.Id} {play.Routes.Metres:0} m: {seen} within 4 m of {gate[0]}, {gate[1]}, the rider at {play.Riding.At:0.0}"); shots++;
            }
            foreach (var (what, (free, whose)) in least.OrderBy(l => l.Value.Free)) Console.WriteLine($"{what}: {free:0.00} m from the middle of {whose}"); Console.WriteLine($"at most {passed} at once"); return 0;
        }
        foreach (float at in want.Select(float.Parse).Order()) { while (play.Routes.Last == null && (play.Routes.Now != RouteRide.Stage.On || play.Routes.Metres < at / 100 * play.Routes.Track!.Length)) Once(); Take($"{at:00}"); }
        if (end) { while (play.Routes.Last == null) Once(); Take("end"); }
        play.Routes.LastUntil = 0; if (times) { view.Screen.Show(Old.Pane.Times, null); Take("times"); }
        if (trip) { foreach (string s in new[] { "mine", "smelt", "rat" }) play.Tour.Add(play.Roads.Spots.First(o => o.What == s).Id); play.Tour.Add("route:" + r.Id); play.Tour.Add(play.Roads.Spots.First(o => o.Kind == "bank").Id); play.Tour.Go(); view.Screen.Show(Old.Pane.Trip, null); Take("trip"); }
        return 0;
    }

    /// <summary>`Rider film OUT -lean [-unclear]`: the pages of steering by leaning, and a made-up rider who does it, without any camera. Fails when leaning doesn't turn.</summary>
    static int FilmLean(string dir, string[] args)
    {
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs(); File.Delete(Path.Combine(dir, "jog.json"));
        var play = Start.Game(args, legs, null); using var foot = new OnFoot(play.Bike, Path.Combine(dir, "jog.json")); var view = new View(gpu, play, 0, foot, null, Old.Asked.Wants(args)); view.Screen.Leans = () => foot.Leans; view.Screen.Lean = foot.ToggleLean; using var note = Start.Option(args, "-note") is { } to ? new FootNote(to, foot, play.Bike) : null;
        var body = new Rider.Body.Sim.MadeUpRider(3, new(0.25f, 1.3f, 2.2f)); double t = 0; const float dt = 1 / 30f; bool Is(Rider.Body.LeanPart p) => foot.Leaner.Try?.Part == p && foot.Leaner.Try.Progress > 0.5f;
        var shots = new Queue<(string Name, Func<bool> When)>([("settings", () => t > 1), ("ask", () => foot.Now == OnFoot.Page.LeanAsk), ("left", () => Is(Rider.Body.LeanPart.Left)), ("right", () => Is(Rider.Body.LeanPart.Right)), ("turn", () => play.Now.Steer > 0.5f), ("lost", () => t > 60 && foot.Advice.Contains("can't see"))]); if (args.Contains("-unclear")) shots = new([("ask", () => foot.Now == OnFoot.Page.LeanAsk), ("unclear", () => foot.Leaner.Try is { Unclear: true })]); legs.More = true; bool lefts = args.Contains("-unclear"); if (lefts) foot.ToggleLean();
        while (shots.Count > 0 && t < 120)
        {
            t += dt; body.Cadence = Math.Max(60, play.Now.Cadence); body.Over = lefts ? foot.Leaner.Try?.Part is Rider.Body.LeanPart.Left or Rider.Body.LeanPart.Right ? -0.27f : 0 : foot.Leaner.Try?.Part switch { Rider.Body.LeanPart.Left => -0.27f, Rider.Body.LeanPart.Right => 0.27f, null when shots.Peek().Name == "turn" && t % 8 > 5 => 0.27f, _ => 0 };
            if (foot.Leans && foot.Now != OnFoot.Page.LeanAsk) foot.Leaner.Pretend(body.Step(t, dt), 640, 480, shots.Peek().Name == "lost" && t > 55 ? Rider.Body.Eyes.Sight.Nobody : Rider.Body.Eyes.Sight.Good);
            play.Bike.Pump(t); foot.Step(dt); play.Step(dt); note?.Frame(dt); if (shots.Peek().Name == "settings") view.Screen.Open(Old.Tab.Settings); if (!shots.Peek().When()) continue;
            string name = shots.Dequeue().Name; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(dt, null);
            Save(Path.Combine(dir, "lean-" + name + ".png"), view.Picture()); Console.WriteLine($"{t:0} s {name}"); if (name == "settings") foot.ToggleLean(); if (name == "ask") foot.TryLean(false);
        }
        return shots.Count == 0 ? 0 : 1;
    }

    /// <summary>`Rider film OUT -foot [-walk] [-close]`: the pages of going on foot and somebody made up who runs or walks, without any camera; close up only head and shoulders show.</summary>
    static int FilmFeet(string dir, string[] args)
    {
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var play = Start.Game(args, null, null); using var foot = new OnFoot(play.Bike, Path.Combine(dir, "jog.json")); foot.Jogger.Who = new(); var view = new View(gpu, play, 0, foot, null, Old.Asked.Wants(args)); bool close = args.Contains("-close"); var body = close ? new Rider.Body.Sim.MadeUp { Middle = new(320, 480), PixelsAMetre = 420, Feet = .1f, Knees = .1f, Hips = .1f } : new() { Middle = new(320, 215), PixelsAMetre = 190 }; using var note = Start.Option(args, "-note") is { } to ? new FootNote(to, foot, play.Bike) : null;
        double t = 0; const float dt = 1 / 30f; var shots = new Queue<(string Name, Func<bool> When)>([("ask", () => t > 1), ("place", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Place, Progress: var p } && (close ? p > 0.5f : t > 3)), ("stand", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Stand, Progress: > 0.5f }), ("jog", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Jog, Progress: > 0.6f }), ("aside", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Aside } && body.Aside > 0.1f), ("sprint", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Sprint, Progress: > 0.5f }), ("run", () => foot.Now == OnFoot.Page.None && play.Speed > (args.Contains("-walk") ? 2 : 5)), ("lost", () => !play.Now.Connected && t > 70)]);
        foot.Toggle();
        while (shots.Count > 0 && t < 200)
        {
            t += dt; var u = foot.Jogger.Setup; bool lose = shots.Peek().Name == "lost" || !close && shots.Peek().Name == "place"; bool walks = args.Contains("-walk");
            body.Rate = u == null ? foot.Now == OnFoot.Page.None ? walks ? 105 : 162 : 0 : u.Part is Rider.Body.Part.Jog or Rider.Body.Part.Aside ? walks ? 105 : 155 : u.Part == Rider.Body.Part.Sprint ? walks ? 135 : 220 : 0; body.Aside = u?.Part == Rider.Body.Part.Aside ? MathF.Min(0.5f, body.Aside + dt * 0.3f) : MathF.Max(0, body.Aside - dt);
            if (foot.Now != OnFoot.Page.Ask) foot.Jogger.Pretend(body.Step(t, dt), 640, 480, lose ? Rider.Body.Eyes.Sight.Nobody : close ? Rider.Body.Eyes.Sight.LegsHidden : Rider.Body.Eyes.Sight.Good);
            play.Bike.Pump(t); foot.Step(dt); play.Step(dt); note?.Frame(dt); if (!shots.Peek().When()) continue;
            string name = shots.Dequeue().Name; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(dt, null);
            Save(Path.Combine(dir, "foot-" + name + ".png"), view.Picture()); Console.WriteLine($"{t:0} s {name}"); if (name == "ask") foot.Pretend(walks);
        }
        return shots.Count == 0 ? 0 : 1;
    }

    /// <summary>`-save FILE` in pictures: that rider, from a copy, so that the picture changes nobody's life.</summary>
    static string? Copy(string[] args) { if (Start.Option(args, "-save") is not { } from) return null; string to = Path.Combine(Path.GetTempPath(), $"rider-film-{Environment.ProcessId}.save"); File.Copy(from, to, true); return to; }

    /// <summary>`-rich`: somebody who has been about for a while, so that every tab has something in it.</summary>
    static void Rich(Hero h)
    {
        for (int i = 0; i < Levels.Count; i++) h.Points[i] = Levels.Total(20 + i * 17 % 45) + 100; foreach (var s in Enum.GetValues<Slot>()) for (int w = 0; w < (s >= Slot.Frame ? 1 : 3); w++) h.Worn[w, (int)s] = new(s, (int)s % 3 + 1, (Style)w);
        int n = 0; foreach (var i in Items.All.Values) { h.Bank[i.Id] = 1 + n * 37 % 900; if (n++ % 9 == 0 && h.Load < h.Room - 3) h.Bag[i.Id] = i.Weight > 0.2f ? 1 : 30; } h.Bank["coins"] = 1_284_330; h.Lamps[0] = 2; h.Lamps[2] = 1;
    }

    static bool Is(string what, Play p) => what switch
    {
        "ride" => p.Time > 6, "done" => p.Finished != null, "chest" => p.Time - p.ChestAt is > 1.5 and < 4, "level" => p.Grown != null && p.Said == null && p.Offer == null, "talk" => p.Said != null, "choice" => p.Choices.Length > 0, "junction" => p.Riding.ToNext < 20 && p.Game.Doing == Doing.Riding && p.Speed > 5, "offer" => p.Offer != null && p.Said == null,
        "told" => p.Need.Blow && p.Game.Fight is { Next: Blow.Ease }, "blow" => p.Game.Fight is { } b && Fight.Test(b.Next) != null && b.Until is > 0 and < 2.6f, "style" => p.Game.Fight is { Until: > 5, Time: > 6 },         "fight" => p.Game.Fight is { Until: > 0.9f and < 1.7f }, "work" => p.Game.Work is { Time: > 25 }, "smith" => p.Game.Work is { Job.Skill: Skill.Smithing, Time: > 10 }, "walk" or "first" => p.Time > 10, _ when what.StartsWith("tab-") || what.StartsWith("pane-") => p.Time > 10 && p.Said == null && p.Game.Doing == Doing.Riding, "workout" => p.Training.Run is { Index: > 0 },
        "hunt" => p.Game.Hunt is { Phase: Stalk.Shadow, Gap: < 7 } && p.Riding.ToNext > 22, "caught" => p.Game.Hunt is { Phase: Stalk.Sprint, Gap: < 0.8f }, "loot" => p.Fallen.Count > 0 && p.Time - p.FellAt is > 0.4 and < 0.7, "wild" => p.Game.Depth > 5, "gear" => p.Hero.Worn[0, (int)Slot.Helm] != null && p.Speed > 5 || p.Hero.Worn[0, (int)Slot.Body] != null && p.Speed > 5, _ => throw new ArgumentException("No such moment: " + what),
    };

    public static void Save(string file, byte[] pixels)
    {
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        using var f = File.Create(file); new ImageWriter().WritePng(pixels, (int)Renderer.Width, (int)Renderer.Height, ColorComponents.RedGreenBlueAlpha, f);
    }

    /// <summary>How many pixels the first screen has.</summary>
    static unsafe (uint, uint) Screens()
    {
        if (!SDL3.SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_VIDEO)) return (1920, 1080);
        var mode = SDL3.SDL_GetDesktopDisplayMode(SDL3.SDL_GetPrimaryDisplay()); return mode == null ? (1920, 1080) : ((uint)(mode->w * mode->pixel_density) & ~1u, (uint)(mode->h * mode->pixel_density) & ~1u);
    }

    /// <summary>`Rider`: the game itself, on the whole screen; `-window` keeps it in a window. Keys: W and S more and less, Shift sprints, Space sprints with all the effort there is, C coast, A and D steer, Enter, Backspace, Down turns round, Up, Tab. J jogs in front of the camera, Shift and J measures anew. L steers by leaning on the bike. `-note FILE` keeps a diary of a jogging try-out, `-free` doesn't wait for the screen.</summary>
    public static int Window(string[] args)
    {
        string save = Start.Option(args, "-save") ?? Path.Combine(Report.Home, "rider.save"), home = Path.GetDirectoryName(Path.GetFullPath(save))!;        // settings lie beside the rider they belong to
        // before anything reads or writes the rider: what is damaged comes back, whoever was chosen last time comes in, and what is there is kept once more
        var safe = new Keepsafe(save, Start.Option(args, "-save") == null ? Report.Afar : null, Sapien.Core.Log.Warn);
        string? refused = args.FirstOrDefault(Report.Brought) is { } brought ? safe.Offer(brought) : null, mended = safe.Open() ?? refused; safe.KeepBoth("start"); double kept = 0;
        string self = Path.Combine(home, "person.json"); var person = Person.Load(self); bool whole = !args.Contains("-window") && (args.Contains("-full") || person.Wants.Whole);
        Nvidia.Ask(Start.Option(args, "-nvidia")); Gpu.Without = Start.Option(args, "-lacks"); float falls = Start.Number(args, "-falls", 0);        // both for trials: a card that can't, and a fault after so many seconds
        var (wide, high) = Screens(); bool small = high < 1160; int across = Math.Min(small ? 1600 : 1920, wide > 0 ? (int)wide * 9 / 10 : 1600); if (Start.Option(args, "-size") is { } sized) across = int.Parse(sized.Split('x')[0]); using var window = new Window("RS Rider", across, across * 9 / 16, whole, !args.Contains("-free")) { OwnEscape = true, Free = true };
        // the picture is as large as the screen, or half as large on a very fine one, so that the interface keeps whole pixels
        (Renderer.Width, Renderer.Height) = !whole || high < 700 ? (small ? 1600u : 1920u, small ? 900u : 1080u) : high > 1650 ? (wide / 2, high / 2) : (wide, high);
        void Share() => Renderer.Drawn = View.Share(Start.Option(args, "-drawn") ?? (Nvidia.Dlss ? "0.667" : person.Wants.EveryPixel ? person.Wants.Share.ToString() : null)); Share();
        var needs = Sapien.Engine.Window.Needs();
        using var gpu = new Gpu(false, Start.Option(args, "-card"), needs.names, needs.count); Share();        // again: this card may not take DLSS
        window.Attach(gpu); Report.Begin(gpu, person);
        var driven = Start.Option(args, "-drive") is { } lines ? new Driven(lines, args.Contains("-body"), args.Contains("-alone")) : null;
        var legs = new KeyLegs(); var play = Start.Game(args, legs, save, person, null, driven?.Radio);
        Report.AtTheLast(() => play.Bike.DisposeAsync().AsTask().Wait(3000));        // the trainer goes light, whatever happened
        using var foot = new OnFoot(play.Bike, Path.Combine(home, "jog.json"), driven != null ? _ => new Driven.Blind() : null);
        using var note = Start.Option(args, "-note") is { } to ? new FootNote(to, foot, play.Bike) : null;
        var wants = person.Wants; var begin = new Begin(play.Bike, foot, legs, person.Mode) { Play = play, Grey = play.Level == null, Wants = wants, Hero = play.Hero }; begin.Show(); if (!File.Exists(save)) begin.Meet(wants.HalfName, wants.HalfPage);
        var view = new View(gpu, play, 1, foot, begin, wants); var screen = view.Screen; if (driven != null) (driven.Play, driven.Foot, driven.Begin, driven.View) = (play, foot, begin, view); else play.Bike.Start(); bool again = false;
        using var noise = new Noise(play, Path.Combine(Start.Content, "sound")) { Feet = () => view.Strides }; if (!args.Contains("-silent")) noise.Open(); (view.Screen.Slams, view.Screen.Music) = (noise.Slam, noise.Music);
        // the coach gives way to whoever tells a quest, and is silent while nobody rides
        var coach = screen.Coach = new Coach(Start.Content) { Say = (line, urgent) => noise.Say(line, Talk.Coach, urgent), Quest = () => noise.SpeakingAs(Talk.Quest) || play.Said != null, Busy = () => noise.SpeakingAs(Talk.Coach) };
        void Remember() => (person with { Wants = wants, Kilograms = play.Bike.Rider.Kilograms, Ftp = play.Bike.Rider.Ftp, Mode = begin.At, Bike = play.Bike.Settings }).Save(self);
        if (wants.JustRide) play.JustRide(); play.Doors = () => { wants.JustRide = play.JustRiding; Remember(); };
        void Leave() { if (!screen.Sums()) Finish(); }
        void Finish() { screen.Pane = Old.Pane.None; play.Sheet = play.Reading = false; play.Training.End(); if (play.Company != null) play.Routes.Leave(); play.Anew(); play.Keep(); Remember(); foot.StopLean(); foot.Leave(); begin.Show(); Extras.Each("the end of a ride", p => p.Rode()); }
        bool asked = wants.Whole; void Want() { noise.Volume(wants); if (coach.How != wants.Coach && (coach.How = wants.Coach) == Talks.Off) noise.Quiet(Talk.Coach); if (wants.Whole != asked) window.Full = asked = wants.Whole; (play.Game.Grade, play.Game.EatsAlone, play.BanksAlone) = (Grade.Of(wants.Level), wants.EatsAlone, wants.BanksAlone); (play.KeysRide, play.KeysFree, play.Unguided) = (wants.KeysRide, wants.KeysFree, wants.Unguided); (play.SteerBike, play.SteerFoot, play.SteerKeys) = (wants.SteerBike, wants.SteerFoot, wants.SteerKeys); play.Travel(wants.AutoTravel, false); play.Sky.Choose(wants.Weather, wants.Season); play.Sky.Lightning = wants.Lightning; }
        play.Guided = false; play.Travelled = () => { wants.AutoTravel = play.Travels; Remember(); }; Want(); screen.Changed = () => { Want(); Remember(); }; (screen.Leaves, screen.Finished) = (Leave, Finish); (screen.Safe, screen.Restarts) = (safe, () => again = true); screen.Reports = () => Report.Save(play.Bike); screen.Tested = text => Report.Keep(text); (screen.Leans, screen.Lean) = (() => foot.Leans, foot.ToggleLean);
        play.KeysChosen = (free, lost) => { (wants.KeysFree, wants.Unguided, wants.KeysAsked) = (free, lost, true); Remember(); };
        begin.Swapped = to => { play.Swap(to); Remember(); };
        var session = new Session { Args = args, Home = home, Play = play, View = view, Foot = foot, Begin = begin, Wants = wants, Noise = noise, Remember = Remember, Down = k => window.Down.Contains(k) }; Extras.Each("the start", p => p.Open(session));
        var clock = Stopwatch.StartNew(); double was = 0, told = 0; bool sent = false; int drawn = 0; if (mended != null) screen.Say(mended);
        var fit = new Fit(wants, $"{gpu.Name} {Renderer.Width}x{Renderer.Height}", Start.Option(args, "-drawn") != null || Nvidia.Dlss || !view.Fills);
        Sapien.Calm.Begin();        // no cleaning of memory in the middle of a ride; again while the first pages are open
        while (!window.Closed && !again && !(fit.Again && begin.Open && !play.Testing))
        {
            Sapien.Calm.Tend(begin.Open);
            if (driven == null && (begin.Open ? 60 : wants.Frames) is > 0 and var most) window.Rest((Nvidia.Frames ? 2d : 1d) / most - (clock.Elapsed.TotalSeconds - was));        // a made-up frame counts too
            if (falls > 0 && clock.Elapsed.TotalSeconds > falls) throw new InvalidOperationException("a fault made on purpose");
            Nvidia.Begin();
            if (Nvidia.Frames) { drawn++; if (clock.Elapsed.TotalSeconds - told > 5) { var (shown, wrong) = Nvidia.Count(); double took = clock.Elapsed.TotalSeconds - told; Console.WriteLine($"{drawn / took:0} FPS drawn, {shown / took:0} shown{(wrong != 0 ? $", NVIDIA says {wrong}" : "")}"); (told, drawn) = (clock.Elapsed.TotalSeconds, 0); } }
            window.Read(); if (driven != null) { driven.Hand(window); if (driven.Waits) continue; driven.Body(); }
            bool Down(SDL_Scancode k) => window.Down.Contains(k);
            bool Hit(SDL_Scancode k) => window.Pressed.Contains(k);
            // every other key of the ride stands with the part it belongs to
            if (session.Rides && !play.Testing) foreach (var k in Extras.Keys) if (Hit(k.Key) && k.Shift == (Down(SDL_Scancode.SDL_SCANCODE_LSHIFT) || Down(SDL_Scancode.SDL_SCANCODE_RSHIFT)) && k.May?.Invoke() != false) k.Act();
            foot.Jogger.Free = !play.Need.Must; foot.Jogger.Road = play.OpenRoad && !begin.Open && screen.Pane == Old.Pane.None || screen.Pane == Old.Pane.Try;
            bool asks = foot.Asks;
            if (asks && Hit(SDL_Scancode.SDL_SCANCODE_RETURN)) foot.Yes(false); else if (foot.Now == OnFoot.Page.Ask && Hit(SDL_Scancode.SDL_SCANCODE_M)) foot.Yes(true);
            if (Hit(SDL_Scancode.SDL_SCANCODE_ESCAPE)) { if (foot.Now != OnFoot.Page.None) foot.Leave(); else if (begin.Open) { if (!screen.ShutFirst() && !begin.Back()) break; } else if (!screen.Escape()) Leave(); }
            if (!begin.Open && !play.Testing) foreach (var (key, tab) in s_tabs) if (Hit(key)) screen.Toggle(tab);
            view.Hand = view.Hand.With(new() { At = window.Point, Down = window.Fire, Pressed = window.FirePressed, Released = window.FireReleased, Right = window.AimPressed, Wheel = window.Wheel, Typed = window.Typed, Erase = window.Back }); window.Wheel = 0;
            bool walks = !begin.Open && !play.Testing && Walks(play, window, Down, driven != null ? Driven.Tick : (float)Math.Min(clock.Elapsed.TotalSeconds - was, 0.1));
            (legs.More, legs.Less, legs.Sprint, legs.Coast) = (Down(SDL_Scancode.SDL_SCANCODE_W), Down(SDL_Scancode.SDL_SCANCODE_S), Down(SDL_Scancode.SDL_SCANCODE_SPACE) && (begin.Open || !play.SpaceReads(Hit, Down)), Down(SDL_Scancode.SDL_SCANCODE_C));
            play.ByKeys = !begin.Open && play.Bike.Pretend == legs && play.Bike.Body == null; play.Runs = legs.Sprint || Down(SDL_Scancode.SDL_SCANCODE_LSHIFT) || Down(SDL_Scancode.SDL_SCANCODE_RSHIFT); if (walks) (legs.More, legs.Less, legs.Sprint, legs.Effort) = (false, false, false, 0); (legs.Alone, legs.From, legs.To) = play.ByKeys ? play.Unmoved() : (0, 0, 0);
            float left = Down(SDL_Scancode.SDL_SCANCODE_A) || Down(SDL_Scancode.SDL_SCANCODE_LEFT) || Down(SDL_Scancode.SDL_SCANCODE_PAGEUP) ? 1 : 0, right = Down(SDL_Scancode.SDL_SCANCODE_D) || Down(SDL_Scancode.SDL_SCANCODE_RIGHT) || Down(SDL_Scancode.SDL_SCANCODE_PAGEDOWN) ? 1 : 0;
            if (!begin.Open) play.SideKeys(Hit, Down, ref left, ref right); bool answered = !begin.Open && !asks && !play.Testing && play.AnswerKeys(Hit, Down, ref left, ref right); if (walks) left = right = 0;
            screen.SteersByKey = right != left; play.Bike.Steer(right - left, Down(SDL_Scancode.SDL_SCANCODE_B) ? 1 : play.ByKeys ? legs.Brake : 0);
            window.Writing = begin.Open && begin.Writing;
            if (begin.Open && begin.Writing)
            {
                begin.Type(window.Typed, window.Back); foreach (var (key, press) in Keys) if (key is SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_DOWN && Hit(key)) begin.Press(press); while (play.Bike.TryPress(out var other)) begin.Press(other);
            }
            else if (begin.Open)
            {
                void Front(Press press) { if (!screen.PressFirst(press)) begin.Press(press); }
                if (Hit(SDL_Scancode.SDL_SCANCODE_LEFT) || Hit(SDL_Scancode.SDL_SCANCODE_A)) Front(Press.Left); if (Hit(SDL_Scancode.SDL_SCANCODE_RIGHT) || Hit(SDL_Scancode.SDL_SCANCODE_D)) Front(Press.Right);
                foreach (var (key, press) in Keys) if (Hit(key)) Front(press); while (play.Bike.TryPress(out var clicked)) Front(clicked);
            }
            else if (!asks && !answered) foreach (var (key, press) in Keys) if (Hit(key) && !(walks && key is SDL_Scancode.SDL_SCANCODE_UP or SDL_Scancode.SDL_SCANCODE_DOWN)) play.Bike.Press(press);
            double now = clock.Elapsed.TotalSeconds, before = was; if (now - kept > 1200) { kept = now; if (!begin.Open) safe.Keep(); } float dt = driven != null ? Driven.Tick : (float)Math.Min(now - was, 0.1); was = now;
            foot.Step(dt); bool opened = begin.Open; begin.Step(dt); if (opened && !begin.Open) { bool legless = !begin.HasBike && begin.At == Mode.Bike; play.AsksKeys = legless && !wants.KeysAsked; play.StartsFree = legless && wants.KeysAsked; (wants.HalfName, wants.HalfPage) = ("", default); Remember(); } begin.Ride(!play.Testing && (legs.More || legs.Sprint || sent)); sent = false; if (!begin.Open && foot.Now is not (OnFoot.Page.Ask or OnFoot.Page.Light or OnFoot.Page.Setup) /* the world waits behind these windows, or the first talk goes by unseen */) { play.Step(dt); if (foot.Now == OnFoot.Page.None) coach.Step(play, dt); } var wish = play.Wish; Timing? drew = null; if (driven is { Draws: false }) driven.Unseen(); else drew = view.Frame(dt, window); driven?.Look(); sent = play.Wish != null && play.Wish != wish; if (begin.Ready) { fit.Frame(drew?.Gpu ?? 0, dt); if (fit.Told is { } word) { Remember(); if (!begin.Open) play.Put(word); } } Report.Frame(dt, play, !begin.Open); noise.Frame(view.Ear, view.Looks, dt, begin.Open || play.Testing); note?.Frame((float)(now - before)); Extras.Each("a frame", p => p.Frame(dt));
        }
        view.Finish();
        // whoever never got through the first pages is still new next time, and goes on where they were
        if (begin.New) (wants.HalfName, wants.HalfPage) = (play.Hero.Name, begin.Page); else { play.Training.End(); play.Settle(); for (int i = 0; i < 8 && !play.Keep(); i++) Thread.Sleep(250); }        // the last chance: a virus scanner lets go again
        Remember(); Extras.Each("the end", p => p.Close()); safe.KeepBoth("end");
        play.Bike.DisposeAsync().AsTask().Wait(3000);        // the trainer goes flat before we go
        safe.Wait();
        // another rider was chosen, or the card is too slow and draws fewer pixels from now on: once more from the start
        if ((again || fit.Again && begin.Open) && !window.Closed && Environment.ProcessPath is { } program) { var next = new ProcessStartInfo(program); foreach (string a in args) if (!Report.Brought(a)) next.ArgumentList.Add(a); Process.Start(next); }
        return 0;
    }
    /// <summary>The tabs of the side panel on the keys above the numbers.</summary>
    static readonly (SDL_Scancode, Old.Tab)[] s_tabs =
    [
        (SDL_Scancode.SDL_SCANCODE_F1, Old.Tab.Combat), (SDL_Scancode.SDL_SCANCODE_F2, Old.Tab.Skills), (SDL_Scancode.SDL_SCANCODE_F3, Old.Tab.Quests), (SDL_Scancode.SDL_SCANCODE_F4, Old.Tab.Worn), (SDL_Scancode.SDL_SCANCODE_F5, Old.Tab.Prayer), (SDL_Scancode.SDL_SCANCODE_F6, Old.Tab.Magic),
        (SDL_Scancode.SDL_SCANCODE_F7, Old.Tab.Company), (SDL_Scancode.SDL_SCANCODE_F8, Old.Tab.People), (SDL_Scancode.SDL_SCANCODE_F9, Old.Tab.Rider), (SDL_Scancode.SDL_SCANCODE_F10, Old.Tab.Settings), (SDL_Scancode.SDL_SCANCODE_F11, Old.Tab.Emotes), (SDL_Scancode.SDL_SCANCODE_F12, Old.Tab.Workouts), (SDL_Scancode.SDL_SCANCODE_M, Old.Tab.Music),
    ];
    static System.Numerics.Vector2 s_point;
    /// <summary>W, A, S and D walk, the arrows and the middle button turn the eye, as far as <see cref="Play.RambleKeys"/> lets them.</summary>
    static bool Walks(Play play, Window window, Func<SDL_Scancode, bool> down, float dt)
    {
        float Of(SDL_Scancode less, SDL_Scancode more) => (down(more) ? 1 : 0) - (down(less) ? 1 : 0);
        bool asks = play.Choices.Length > 0; float turns = asks ? 0 : Of(SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Scancode.SDL_SCANCODE_RIGHT) * 2.4f * dt, tips = asks ? 0 : Of(SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_DOWN) * 1.2f * dt;
        if (window.Middle) { var by = window.Point - s_point; turns += by.X * 5; tips += by.Y * 2.5f; } s_point = window.Point;
        return play.RambleKeys(new(Of(SDL_Scancode.SDL_SCANCODE_A, SDL_Scancode.SDL_SCANCODE_D), Of(SDL_Scancode.SDL_SCANCODE_S, SDL_Scancode.SDL_SCANCODE_W)), turns, tips, dt);
    }
    /// <summary>What no part may have for itself.</summary>
    public static IEnumerable<SDL_Scancode> Taken => [.. s_tabs.Select(t => t.Item1), .. Play.Numbers, .. Keys.Select(k => k.Item1), SDL_Scancode.SDL_SCANCODE_ESCAPE, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Scancode.SDL_SCANCODE_RIGHT, SDL_Scancode.SDL_SCANCODE_PAGEUP, SDL_Scancode.SDL_SCANCODE_PAGEDOWN,
        SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_A, SDL_Scancode.SDL_SCANCODE_S, SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_B, SDL_Scancode.SDL_SCANCODE_C, SDL_Scancode.SDL_SCANCODE_SPACE, SDL_Scancode.SDL_SCANCODE_LSHIFT];
    static readonly (SDL_Scancode, Press)[] Keys =
    [
        (SDL_Scancode.SDL_SCANCODE_RETURN, Press.Ok), (SDL_Scancode.SDL_SCANCODE_E, Press.Ok), (SDL_Scancode.SDL_SCANCODE_BACKSPACE, Press.Back), (SDL_Scancode.SDL_SCANCODE_DOWN, Press.UTurn), (SDL_Scancode.SDL_SCANCODE_UP, Press.Up),
        (SDL_Scancode.SDL_SCANCODE_Q, Press.Action1), (SDL_Scancode.SDL_SCANCODE_F, Press.Action2), (SDL_Scancode.SDL_SCANCODE_TAB, Press.Map), (SDL_Scancode.SDL_SCANCODE_R, Press.Action3), (SDL_Scancode.SDL_SCANCODE_MINUS, Press.ShiftDown), (SDL_Scancode.SDL_SCANCODE_EQUALS, Press.ShiftUp), (SDL_Scancode.SDL_SCANCODE_KP_MINUS, Press.ShiftDown), (SDL_Scancode.SDL_SCANCODE_KP_PLUS, Press.ShiftUp),
    ];
}
