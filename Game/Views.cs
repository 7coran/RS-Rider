using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// For whoever works on the picture. `Rider views OUT -level DIR`: the same few places as the player sees them, in as many kinds of light as asked for, without playing up to them.
/// `Rider pace OUT.csv -level DIR`: rides through the whole level without a window and writes how many frames a second it made, and what each step took on the card.
/// </summary>
static class Views
{
    /// <summary>A name, the place of the road map to start from and the one to look towards.</summary>
    static readonly (string Name, string From, string To)[] Places =
    [
        ("square", "palace", "square"), ("palace", "square", "palace"), ("street", "smithy", "square"), ("gate", "crossroads", "east_gate"), ("woods", "woods", "west_gate"), ("river", "barbarians", "lum_bridge"),
        ("farm", "farm", "farmhouse"), ("wild", "ditch", "ash_mid"), ("lava", "lava_w", "fork1"), ("alley", "alley", "runes"), ("bridge", "lum_bridge", "barbarians"),
    ];

    /// <summary>One kind of light: "plain", "still" (worked out ahead), "fine", "exact" (hundreds of rays a pixel) or a number of Fine's parts, an hour, "still@dusk", then changes of the mood: "fine+Haze=2".</summary>
    static void Light(Play play, View view, string kind)
    {
        string[] part = kind.Split('+', 2), hour = part[0].Split('@'); part[0] = hour[0]; view.At = null; var weather = Weather.Clear; var season = Season.Summer; float flash = 0;
        // "still@night-rain", "still@snow", "still@dusk-fog-autumn", "still@storm-flash": a lightning right ahead, at its brightest
        foreach (string word in hour.Skip(1).SelectMany(h => h.Split('-'))) if (word == "flash") flash = 1; else if (Enum.TryParse(word, true, out Weather w)) weather = w; else if (Enum.TryParse(word, true, out Season s)) season = s; else view.At = Enum.Parse<Hour>(word, true);
        play.Sky.Show(weather, season, flash, MathF.Atan2(play.Riding.Ahead.X, play.Riding.Ahead.Z) + 0.25f);
        // "still-calm": without the calm places; "still-side": with steps side by side, which are off as a rule
        string[] turns = part[0].Split('-'); part[0] = turns[0]; view.Does = turns.Skip(1).Aggregate(Fine.Usual, (all, t) => all ^ Enum.Parse<Fine.Ways>(t, true));
        view.Try = part[0] switch { "plain" => 0, "still" => Fine.Still, "fine" => Fine.Play, "exact" => Fine.Truth, var n => uint.Parse(n) };
        view.Mood = part.Length > 1 ? part[1].Replace('+', ',') : null;
    }

    static void Stand(Play play, string from, string to)
    {
        int a = Array.IndexOf(play.Roads.Nodes, from), b = Array.IndexOf(play.Roads.Nodes, to); if (a < 0 || b < 0) throw new ArgumentException($"No such place: {(a < 0 ? from : to)}");
        var way = play.Roads.Far(b); var r = play.Riding;
        // out of the place along the road that leads there soonest, twelve metres on, so that no junction stands in the picture
        int road = Enumerable.Range(0, play.Roads.All.Length).Where(i => play.Roads.All[i].From == a || play.Roads.All[i].To == a).MinBy(i => way[play.Roads.All[i].From == a ? play.Roads.All[i].To : play.Roads.All[i].From] + play.Roads.All[i].Length);
        var on = play.Roads.All[road]; (r.Road, r.Forward) = (road, on.From == a); float along = MathF.Min(12, on.Length * 0.4f); r.Along = r.Forward ? along : on.Length - along; r.Move(0.01f, 0, 1 / 60f);
    }

    /// <summary>`-only square,gate`, `-light plain,fine+Hour=8`, `-size 960x540`, `-interface`, `-frames N` to let the finer light settle, `-drawn 0.75` as on a finer screen, `-closer 2` the middle alone, twice as large, `-ride 8` metres a second at 120 FPS instead of standing still, `-later 40` that many more pictures afterwards, a tenth of a second apart, for what moves by itself, `-swell 0.05` degrees a frame that the view widens by, as while speeding up.</summary>
    public static int Pictures(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); var only = Start.Option(args, "-only")?.Split(','); string[] lights = (Start.Option(args, "-light") ?? "fine").Split(',');
        var size = (Start.Option(args, "-size") ?? "960x540").Split('x').Select(uint.Parse).ToArray(); (Renderer.Width, Renderer.Height) = (size[0], size[1]); if (Start.Option(args, "-drawn") is { } drawn) Renderer.Drawn = View.Share(drawn); float ride = float.Parse(Start.Option(args, "-ride") ?? "0");
        Nvidia.Ask(Start.Option(args, "-nvidia"));
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var clock = Stopwatch.StartNew();
        var play = Start.Game(args, new KeyLegs(), null); var view = new View(gpu, play, 0) { Bare = !args.Contains("-interface"), Closer = float.Parse(Start.Option(args, "-closer") ?? "1"), Swells = float.Parse(Start.Option(args, "-swell") ?? "0") }; Console.WriteLine($"begun after {clock.Elapsed.TotalSeconds:0} s"); string at = "";
        // and "fork8>lake": near the end of the road from one to the other, looking on: for the edges of the map
        foreach (var p in Places.Where(p => only == null || only.Contains(p.Name)).Concat((only ?? []).Where(o => o.Contains('>')).Select(o => (Name: o.Replace('>', '-'), From: o.Split('>')[0], To: o.Split('>')[1])))) { Go(p); foreach (string light in lights) Take(p.Name, light, $"{p.Name}-{light.Replace('=', '_').Replace(':', '_')}"); }
        // then whatever is asked for in a file, line by line, until it says "end": "square still+Exposure=1.2 NAME", or "shader finish.comp FILE.spv" to try one that was compiled anew
        if (Start.Option(args, "-ask") is { } ask) for (int done = 0; ; Thread.Sleep(200))
        {
            if (!File.Exists(ask)) continue;
            foreach (string line in File.ReadAllLines(ask).Skip(done))
            {
                done++; var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0) continue; if (w[0] == "end") return 0;
                try { if (w[0] == "shader") { view.Reload(w[1], w[2]); continue; } if (w[0].Replace('>', '-') != at) Go(w[0].Contains('>') ? (w[0].Replace('>', '-'), w[0].Split('>')[0], w[0].Split('>')[1]) : Places.First(p => p.Name == w[0])); Take(at, w[1], w[2]); } catch (Exception e) { Console.WriteLine($"{line}: {e.Message}"); }
            }
        }

        void Go((string Name, string From, string To) p)
        {
            Stand(play, p.From, p.To); if (!Places.Contains(p)) { var r = play.Riding; float long_ = play.Roads.All[r.Road].Length, off = MathF.Min(6, long_ / 2); r.Along = r.Forward ? long_ - off : off; r.Move(0.01f, 0, 1 / 60f); } play.Step(1 / 60f); clock.Restart(); at = p.Name;
            Light(play, view, "plain"); view.Cut(); for (int i = 0; i < 3; i++) view.Frame(0.3f, null);
            view.Load(); Console.WriteLine($"{p.Name}: there after {clock.Elapsed.TotalSeconds:0} s; {view.Work}");
        }
        void Take(string place, string light, string name)
        {
            double sent = 0; int timed = 0; var looks = new double[Renderer.Looks]; clock.Restart(); Light(play, view, light); if (ride > 0) { var p = Places.First(p => p.Name == place); Stand(play, p.From, p.To); play.Step(1 / 60f); view.Cut(); }
            // the clouds' pictures are made over seconds, or at once when the sun has jumped: so it does, or every weather would have the clouds of the one before
            if (view.Try != 0) { var mood = view.Mood; view.Mood = "SunWay=0.1:0.9:0.3"; view.Fresh(); view.Frame(1e-4f, null); view.Mood = mood; } view.Fresh(); int frames = light.StartsWith("plain") ? 3 : light.StartsWith("exact") ? 1 : int.Parse(Start.Option(args, "-frames") ?? "30");
            for (int i = 0; i < frames; i++) { if (ride > 0) { play.Riding.Along += (play.Riding.Forward ? ride : -ride) / 120; play.Riding.Move(1e-4f, 0, 1e-3f); } if (view.Frame(ride > 0 ? 1 / 120f : 1e-4f, null) is { } k && i > 5) { sent += k.Counts.Triangles; timed++; Add(looks, k.Counts); } }
            Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine($"{name}: {frames} frames in {clock.Elapsed.TotalSeconds:0} s, {sent / Math.Max(timed, 1):0} triangles each and {view.Blades} of grass; pieces of about a hundred: {Pieces(looks, timed)}");
            for (int i = 1, later = int.Parse(Start.Option(args, "-later") ?? "0"); i <= later; i++) { for (int k = 0; k < 6; k++) { play.Step(1 / 60f); view.Frame(1 / 60f, null); } Rides.Save(Path.Combine(dir, $"{name}-{i:00}.png"), view.Picture()); }
        }
        return 0;
    }

    /// <summary>`-seconds N` (60) for the whole way, `-light plain,fine`, `-rounds N` (2), `-size 1920x1080`, `-drawn 0.75` as with "Every pixel" switched off, `-rest N` seconds for the card to cool between rides, `-count N` that many frames of a 120th of a second each, for counting what is drawn on a slow card, `-race ID` a race instead of the way through the level.
    /// Beside the csv stands NAME.frames.csv with every single frame, to see what the slow ones have in common.</summary>
    public static int Pace(string[] args)
    {
        string file = args[1]; string[] lights = (Start.Option(args, "-light") ?? "fine").Split(','); double seconds = double.Parse(Start.Option(args, "-seconds") ?? "60"); int rest = int.Parse(Start.Option(args, "-rest") ?? "0"), counted = int.Parse(Start.Option(args, "-count") ?? "0");
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]); Renderer.Drawn = View.Share(Start.Option(args, "-drawn") ?? "1"); Nvidia.Ask(Start.Option(args, "-nvidia"));
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var race = Start.Option(args, "-race"); var who = new Somebody("pace", 200, 75, 0.74f, 1, false);
        // a race is really ridden by a made-up rider, in the time that passes, with everybody else in it
        var (play, legs) = race != null ? RouteTrial.Game([.. args, "-ftp", "200"], who, 90, 8) : (Start.Game(args, new KeyLegs(), null), null!); var robot = race != null ? new RouteRobot(play, legs, who, 4) : null; double owed = 0;
        void Once() { robot!.Step(); play.Bike.Pump(play.Time); play.Step(1 / 60f); }
        if (race != null) { foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; var of = play.Routes.All.First(x => x.Id == race); if (of.Of != null) play.Hero.Counts["route " + of.Of] = 1; for (int i = 0; i < 300; i++) Once(); play.Routes.Begin(of); for (int i = 0; i < 6000 && (play.Routes.Now != RouteRide.Stage.On || play.Routes.Metres < 8); i++) Once(); }
        var view = new View(gpu, play, 1);
        string[] stops = ["square", "smithy", "east_gate", "crossroads", "altar", "sawmill", "inn", "rat_hill", "ditch", "ash_mid", "ruins", "outlaws", "exchange", "west_gate", "woods", "barbarians"];
        var way = Way(play.Roads, stops); double length = way.Sum(w => (double)play.Roads.All[w.Road].Length);
        if (!File.Exists(file)) File.WriteAllText(file, "light,round,fps,fps_1pct_low,fps_worst,cpu_us,gpu_us,triangles," + string.Join(",", Renderer.Steps.Select(s => s.Replace(' ', '_') + "_us")) + "," + Fine.Columns + "\n");
        for (int round = 1; round <= int.Parse(Start.Option(args, "-rounds") ?? "2"); round++) foreach (string light in lights)
        {
            if (rest > 0) Thread.Sleep(rest * 1000);
            Light(play, view, light); var frames = new List<double>(200000); var at = new List<(double Took, string Where)>(200000); var steps = new double[Renderer.Steps.Length]; double cpu = 0, card = 0, sent = 0; int timed = 0; var looks = new double[Renderer.Looks];
            var each = new List<string>(200000); long came = 0, given = GC.GetTotalAllocatedBytes(); int turned = 0;
            if (race == null) Go(0); view.Cut(); view.Frame(0.016f, null); view.Load(); if (args.Contains("-no-calm")) GC.Collect(); else Sapien.Calm.Begin(); long begin = Stopwatch.GetTimestamp(), before = begin, taken = GC.GetTotalAllocatedBytes(); int cleaned = GC.CollectionCount(0); const double Warm = 2; int made = 0;
            while (true)
            {
                double now = Stopwatch.GetElapsedTime(begin).TotalSeconds - Warm; if (counted > 0) { now = made++ / 120d - 0.2; seconds = counted / 120d; } if (now >= seconds && frames.Count > 2) break;
                string where = race != null ? $"{(int)(play.Routes.Metres / 50) * 50} m" : Go(Math.Max(now, 0) / seconds * length); long after = Stopwatch.GetTimestamp(); double took = Stopwatch.GetElapsedTime(before, after).TotalSeconds; before = after; if (counted > 0) took = 1 / 120d;
                if (race != null) for (owed = Math.Min(owed + took, 0.25); owed >= 1 / 60d; owed -= 1 / 60d) Once();
                var time = view.Frame((float)Math.Clamp(took, 1e-4, 0.1), null); if (now < 0) continue;
                if (frames.Count == 0) view.Restart(); frames.Add(took); at.Add((took, where));
                if (time is { } k) { cpu += k.Cpu; card += k.Gpu; sent += k.Counts.Triangles; Add(looks, k.Counts); for (int i = 0; i < steps.Length; i++) steps[i] += k.Steps[i]; timed++; }
                // the card's times are those of a frame or two earlier, the finer light's of four
                var (nowCame, nowTurned) = view.Pictures; each.Add(string.Create(CultureInfo.InvariantCulture, $"{light},{round},{frames.Count},{where},{took * 1e6:0},{time?.Cpu * 1000 ?? 0:0},{time?.Gpu * 1000 ?? 0:0},{time?.Counts.Triangles ?? 0},{(nowCame - came) >> 10},{nowTurned - turned},{GC.CollectionCount(0)},{(GC.GetTotalAllocatedBytes() - given) >> 10},{string.Join(",", steps.Select((_, i) => ((time?.Steps[i] ?? 0) * 1000).ToString("0")))},{string.Join(",", view.Steps.Select(s => (s * 1000).ToString("0")))}")); (came, turned, given) = (nowCame, nowTurned, GC.GetTotalAllocatedBytes());
            }
            string all = Path.ChangeExtension(file, ".frames.csv"); if (!File.Exists(all)) File.WriteAllText(all, "light,round,frame,where,took_us,cpu_us,gpu_us,triangles,pictures_kb,pictures_turned,gc,memory_kb," + string.Join(",", Renderer.Steps.Concat(Fine.Steps.Select(s => "fine " + s)).Select(s => s.Replace(' ', '_') + "_us")) + "\n"); File.AppendAllLines(all, each);
            view.Finish(); frames.Sort(); double fps = frames.Count / frames.Sum(), low = Slowest(frames); timed = Math.Max(timed, 1);
            File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture, $"{light},{round},{fps:0},{low:0},{1 / frames[^1]:0},{cpu / timed * 1000:0},{card / timed * 1000:0},{sent / timed:0},{string.Join(",", steps.Select(s => (s / timed * 1000).ToString("0")))},{view.Means}\n"));
            Console.WriteLine($"{(GC.GetTotalAllocatedBytes() - taken) / Math.Max(made > 0 ? made : frames.Count, 1) >> 10} KB of memory a frame, cleaned {GC.CollectionCount(0) - cleaned} times");
            Console.WriteLine($"{light}: {fps:0} FPS, slowest 1% {low:0}, slowest frame {1 / frames[^1]:0}; {sent / timed:0} triangles, pieces {Pieces(looks, timed)}; the slow ones: {string.Join(", ", at.OrderByDescending(a => a.Took).Take(Math.Max(1, at.Count / 100)).GroupBy(a => a.Where).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Key} {g.Count()}"))}");
        }
        return 0;

        string Go(double metres)
        {
            foreach (var (road, forward) in way)
            {
                var on = play.Roads.All[road]; if (metres > on.Length) { metres -= on.Length; continue; }
                var r = play.Riding; (r.Road, r.Forward, r.Along) = (road, forward, forward ? (float)metres : on.Length - (float)metres); r.Move(1e-4f, 0, 1e-3f); return play.Roads.Nodes[forward ? on.To : on.From];
            }
            return "end";
        }
    }

    static unsafe void Add(double[] to, Counts c) { for (int i = 0; i < to.Length; i++) to[i] += c.Hard[i] + (double)c.Holes[i]; }
    /// <summary>How many pieces of about a hundred triangles went into the camera's two looks, the sun's four maps where things stand still, and its two near ones where they move.</summary>
    static string Pieces(double[] looks, int frames) => string.Join(" ", looks.Take(8).Select((n, i) => $"{(i < 2 ? "eye" : i < 6 ? "still" : "moves")}{(i < 2 ? i : i < 6 ? i - 2 : i - 6)}={n / Math.Max(frames, 1):0}"));
    static double Slowest(List<double> sorted) { int n = Math.Max(1, sorted.Count / 100); return n / sorted.TakeLast(n).Sum(); }

    /// <summary>The roads from stop to stop, each with the way it is ridden.</summary>
    static List<(int Road, bool Forward)> Way(Roads roads, string[] stops)
    {
        var way = new List<(int, bool)>(); int at = Array.IndexOf(roads.Nodes, stops[0]);
        foreach (string stop in stops.Skip(1))
        {
            int to = Array.IndexOf(roads.Nodes, stop); if (to < 0) throw new ArgumentException("No such place: " + stop); var far = roads.Far(to);
            while (at != to)
            {
                int next = Enumerable.Range(0, roads.All.Length).Where(i => roads.All[i].From == at || roads.All[i].To == at).MinBy(i => roads.All[i].Length + far[roads.All[i].From == at ? roads.All[i].To : roads.All[i].From]);
                bool forward = roads.All[next].From == at; way.Add((next, forward)); at = forward ? roads.All[next].To : roads.All[next].From;
            }
        }
        return way;
    }
}
