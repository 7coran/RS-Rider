using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Sapien.Engine;
using StbImageWriteSharp;

// OwnEngine check|pictures|bench|street|hands|play|game OUTDIR [options]; see README.md. Only play and game open a window, and only -sound makes a sound.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length > 0 && args[0] == "desk") return Sapien.Game.DeskRun.Run(args);
if (args.Length > 0 && args[0] == "visit") return Sapien.Game.Visitor.Run(args);
if (args.Length == 4 && args[0] == "serve") return Session.Serve(args[1], int.Parse(args[2]), int.Parse(args[3]));
if (args.Length >= 3 && args[0] == "bake") { int o = Array.IndexOf(args, "-only"); return new Sapien.Bake.Baker(args[1], args[2], args.Contains("-again")).Run(o > 0 ? args[o + 1] : null) == 0 ? 0 : 2; }
if (args.Length == 5 && args[0] == "dungeon") return Sapien.Game.DungeonFile.Make(args[1], args[2], args[3], args[4]);
if (args.Length == 4 && args[0] == "level") return Sapien.Game.LevelFile.Make(args[1], args[2], args[3]);
if (args.Length > 0 && args[0] == "host") return Sapien.Game.GameServer.Run(args);
if (args.Length > 1 && args[0] == "highstreet") return args.Contains("-walk") ? Sapien.Game.HighStreetWalk.Run(args[1]) : Sapien.Game.HighStreet.Make(args[1]);
if (args.Length > 1 && args[0] == "ways") return Sapien.Game.StoneOnPlan.Run(args[1], args.Contains("-write"));
if (args.Length < 2) { Console.WriteLine("OwnEngine check|pictures|bench|street|style|play OUTDIR [-data DIR] [-rounds N] [-only TEXT] [-card NAME] [-validate]\nhands: -script FILE [-moments 1,2] [-fine [-mood SunSize=0.02,FogThick=0.01]]: films the first person weapons\nstreet: the street crowd's FPS, or [-pictures [-moments 2,9]] or [-check]\nplay: [-window 1600x900] [-vsync] [-headless [-seconds N] [-moments 2,5,8 | -measure]] [-shaders DIR]\ninterface: the interface's finished screens as pictures: [-only NAME] [-back PICTURE] [-bench]\ngame: the game in the city, or in another level: [-level NAME [-arrangement K]] [-window 1600x900] [-vsync] [-sound] [-gunner] [-shooter] [-at PLACE] [-lag TICKS] [-join ADDRESS | -meet] [-headless [-moments 1,3,5]]\nhost: a server for the game, without a window: [-data DIR] [-port 7777] [-at PLACE] [-here]\ndungeon CONTENT NAME PLAN.json DIR: a dungeon's level file, ready for the game"); return 1; }
string mode = args[0], dir = args[1];
string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
int Number(string key, int fallback) => int.TryParse(Option(key), out int v) ? v : fallback;
float Seconds(string key, float fallback) => float.TryParse(Option(key), out float v) ? v : fallback;
string data = Option("-data") ?? Path.Combine(AppContext.BaseDirectory, "data");
string? only = Option("-only");
Directory.CreateDirectory(dir);
if (mode is "game" or "play") Sapien.Core.CrashNote.Watch(Path.Combine(dir, "logs"), !args.Contains("-headless") || args.Contains("-lose-card"), args);
if (!args.Contains("-after-loss")) Gpu.LoseAfter = Number("-lose-card", 0);

if (Option("-drawn") is { } share) Renderer.Drawn = Math.Clamp(float.Parse(share), 0.25f, 1);
if (Option("-size")?.Split('x').Select(uint.Parse).ToArray() is { } picture) (Renderer.Width, Renderer.Height) = (picture[0], picture[1]);
Renderer.Strict = mode is not ("game" or "play") && !args.Contains("-soft");
Renderer.SmallRoom = (uint)Number("-small-room", 0);
Gpu.Dirty = args.Contains("-dirty");
if (Number("-pictures-mb", -1) is >= 0 and var room) Renderer.PictureRoom = (long)room << 20;
bool shown = mode is "play" or "game" && !args.Contains("-headless");
int[]? size = Option("-window")?.Split('x').Select(int.Parse).ToArray();
using var window = shown ? new Window("Sapien, own engine trial", size?[0] ?? 1920, size?[1] ?? 1080, size == null, args.Contains("-vsync")) : null;
var needs = shown ? Window.Needs() : default;
using var gpu = new Gpu(args.Contains("-validate"), Option("-card"), needs.names, needs.count);
window?.Attach(gpu);
Sapien.Core.CrashNote.About = $"{gpu.Name}, {mode} {Option("-level")}";
Console.WriteLine($"{gpu.Name}, mesh shaders {(gpu.Mesh != null ? "yes" : "no")}");
var views = new (string name, Vector3 at, Vector3 to, float fov, int people, Way way)[]
{
    // NaveTrial.Views
    ("nave", new(0, 1.7f, 1.5f), new(0, 8.5f, 26), 58, 0, new()), ("vault", new(0, 1.7f, 20), new(0, 26, 34), 70, 0, new()), ("wall", new(-3.2f, 6.5f, 16.5f), new(6.8f, 9.5f, 19.8f), 40, 0, new()),
    ("close", new(3.2f, 2, 17.2f), new(6.9f, 4.2f, 18.9f), 38, 0, new()), ("aisle", new(12.2f, 1.7f, 3), new(12.4f, 6, 22), 58, 0, new()), ("nave_sun", new(0, 1.7f, 1.5f), new(0, 8.5f, 26), 58, 0, new() { Sun = true }),
    ("armoured", new(0.9f, 1.5f, 9.2f), new(0, 1, 12), 45, 40, new()), ("crowd", new(0, 2.4f, 5), new(0, 1.2f, 16), 58, 40, new()),
    ("everything", new(0, 2.4f, 5), new(0, 1.2f, 16), 58, 40, new() { Sun = true, Lamps = true, Corners = true }),
};

switch (mode)
{
    case "stream": return LevelShow.Run(gpu, Option("-packs") ?? "packs", Option("-level") ?? "levels/vespergate", Option("-from") ?? "0,60,0", Option("-to") ?? "0,10,100", Number("-mb", 1536), args.Contains("-check"), Number("-fly", 0), !args.Contains("-nomesh"), args.Contains("-under"), Number("-minutes", 0), (int)Number("-arrangement", 0), args.Contains("-fine"), Option("-mood"), (int)Number("-heaviest", 0), Save);
    case "show": return Show.Run(gpu, Option("-packs") ?? "packs", (Option("-model") ?? "").Split(','), Option("-body"), !args.Contains("-nomesh"), (uint)Number("-colours", 0), Save, Option("-mood"), Number("-frames", Option("-mood") != null ? 16 : 3), only);
    case "check": return Check();
    case "pictures": Pictures(); return 0;
    case "bench": Bench(); return 0;
    case "parade": return new Parade(gpu, data, Save).Run(args, dir);
    case "moves": return new MoveFilm(gpu, data, Save).Run(args);
    case "raiders": return new RaiderShow(gpu, Option("-packs") ?? Path.Combine(data, "packs"), Save).Run(args);
    case "foes": return new FoeLine(gpu, data, Save).Run(args);
    case "giant": return new GiantStage(gpu, data, Save).Run(args);
    case "street": return new Street(gpu, data, Save).Run(args, dir, only);
    case "style": return new StyleStreet(gpu, data, Save).Run(args, dir, only);
    case "looks": return LookSet.Run(gpu, Option("-packs") ?? "packs", Option("-set") ?? "set.json", args, only, Number("-frames", 24), Option("-mood"), Save);
    case "light": return LightTrial.Run(gpu, args, data, Save);
    case "play": return Session.Play(gpu, data, window, Save, Number("-seconds", 20), args.Contains("-measure") ? null : (Option("-moments") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToArray(), Option("-shaders"), !args.Contains("-nomesh"));
    case "hands" when args.Contains("-check"): return HandsFilm.Check(gpu, data, dir, Save, !args.Contains("-nomesh"));
    case "hands": return new HandsFilm(Option("-script")!).Play(gpu, data, dir, Save, Number("-fps", 60), Seconds("-from", 0), Seconds("-to", 1e9f), (Option("-moments") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray(), !args.Contains("-nomesh"), Seconds("-street", -1), args.Contains("-fine"), Option("-mood"));
    case "interface": return new Sapien.Game.InterfacePictures(gpu, dir).Run(only, Option("-back"), args.Contains("-bench"));
    case "game": return Sapien.Game.GameRun.Play(gpu, data, window, Save, args);
    case "cathedral": return CathedralTrial.Run(gpu, data, args, only, Save);
    default: Console.WriteLine("Unknown mode " + mode); return 1;
}

(Scene scene, Characters? people, Renderer renderer) Load(int characters, string set, int inFlight)
{
    var watch = Stopwatch.StartNew();
    var s = new Scene(Path.Combine(data, "kit"), Path.Combine(data, "maps"));
    var p = characters > 0 ? new Characters(s, Path.Combine(data, "kit", set), characters) : null;
    p?.Crowd(0); p?.Update();
    double read = watch.Elapsed.TotalSeconds;
    var r = new Renderer(gpu, s, inFlight);
    Console.WriteLine($"{characters} characters, {s.Objects.Count} objects, {s.ClusterList.Count} kinds of cluster, {s.Triangles.Count / 3} stored triangles, {gpu.Used >> 20} MB on the card, read in {read:0.0} s, ready in {watch.Elapsed.TotalSeconds:0.0} s");
    return (s, p, r);
}

void Save(string name, byte[] pixels)
{
    for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
    using var f = File.Create(Path.Combine(dir, name));
    new ImageWriter().WritePng(pixels, (int)Renderer.Width, (int)Renderer.Height, ColorComponents.RedGreenBlueAlpha, f);
}

void Pictures()
{
    foreach (var set in views.Where(v => only == null || only.Split(',').Contains(v.name)).GroupBy(v => v.people))
    {
        var (_, _, renderer) = Load(set.Key, Option("-people") ?? "char_bone_new_one", 0);
        foreach (var v in set)
        {
            renderer.Cut();
            var way = v.way with { Mesh = !args.Contains("-nomesh"), Fill = v.people > 0, KeepSun = args.Contains("-keep") };
            var eye = Renderer.Camera(v.at, v.to - v.at, v.fov, 0.3f, 0);
            int frames = 3;
            if (args.Contains("-fine")) { way = way with { Fine = true, Sun = true, Lamps = true, Corners = true, Parts = (uint)Number("-parts", (int)Fine.Everything) }; frames = Number("-frames", 24); }
            // several moods in one go: -moods "name:SunSize=0.02,FogThick=0.01;other:..."
            var moods = way.Fine ? (Option("-moods") ?? "").Split(';').Select(m => (name: m.Contains('/') ? "_" + m.Split('/')[0] : "", changes: m.Contains('/') ? m.Split('/')[1] : m)).ToArray() : [("", "")];
            foreach (var (name, changes) in moods)
            {
                var clock = Stopwatch.StartNew();
                if (way.Fine) renderer.UseFine();
                for (int i = 0; i < frames; i++)
                {
                    if (way.Fine) { var fine = renderer.Fine!; fine.Mood = fine.Own.With(changes); fine.TruthStep = (uint)Number("-step", 1); (fine.ProbesNow, fine.ProbeRays, fine.GatherRays) = ((uint)Number("-probes", 6912), (uint)Number("-probe-rays", 32), (uint)Number("-gather", 1)); }
                    // -walk: the camera comes this many metres up to the place, as in play
                    renderer.Draw(eye with { At = eye.At - eye.Ahead * (Number("-walk", 0) * (1 - (i + 1f) / frames)) }, way);
                }
                var t = renderer.Finish();
                Save(v.name + name + ".png", renderer.Read());
                if (way.Fine && args.Contains("-light")) File.WriteAllBytes(Path.Combine(dir, v.name + name + ".light"), System.Runtime.InteropServices.MemoryMarshal.AsBytes(renderer.Fine!.Light().AsSpan()).ToArray());
                Console.WriteLine($"{v.name}{name}: {t.Counts.Triangles} triangles sent; {clock.Elapsed.TotalSeconds:0.0} s for {frames} frames");
                if (way.Fine) Console.WriteLine("  " + string.Join(", ", Fine.Steps.Zip(renderer.Fine!.Taken, (n, t) => $"{n} {t:0}")));
            }
        }
    }
}

// Is the picture the same as drawing everything, seen or not? The camera walks, because hiding relies on the picture before.
int Check()
{
    int wrong = 0;
    var (scene, people, renderer) = Load(Number("-chars", 40), Option("-people") ?? "char_bone_new_one", 0);
    var full = new Way { Sun = true, Lamps = true, Corners = true };
    foreach (var v in views)
    {
        if (v.way.Corners || v.name == "nave_sun" || only != null && !only.Split(',').Contains(v.name)) continue;
        byte[] Shot(Way way, out Timing t)
        {
            renderer.Cut();
            var ahead = Vector3.Normalize(v.to - v.at);
            for (int i = way.Cull ? 3 : 0; i >= 0; i--)          // with nothing hidden there is no picture before to rely on
            {
                people?.Crowd(1 - i / 60f); people?.Update();
                renderer.Draw(Renderer.Camera(v.at - ahead * (0.3f * i), v.to - v.at, v.fov, 0.3f, 0), way);     // three steps up to the spot
            }
            t = renderer.Finish();
            return renderer.Read();
        }
        foreach (bool mesh in new[] { false, true })
        {
            // each road against itself: a mesh shader merges corners that differ only in facing, which moves the sun's shadows by a hair
            if (mesh && gpu.Mesh == null) continue;
            byte[] truth = Shot(full with { Cull = false, Mesh = mesh }, out _), a = Shot(full with { Mesh = mesh }, out var t);
            int off = 0, most = 0;
            for (int i = 0; i < a.Length; i += 4)
            {
                int d = Math.Max(Math.Abs(a[i] - truth[i]), Math.Max(Math.Abs(a[i + 1] - truth[i + 1]), Math.Abs(a[i + 2] - truth[i + 2])));
                if (d > 0) off++;
                most = Math.Max(most, d);
            }
            Console.WriteLine($"{v.name}{(mesh ? ", mesh shader" : "")}: {off} pixels differ, by {most} at most; {t.Counts.Triangles} triangles sent");
            if (off > 200) wrong++;
        }
    }
    Console.WriteLine(wrong == 0 ? "Good" : $"{wrong} pictures differ");
    return wrong == 0 ? 0 : 2;
}

// NaveTrial's route and rows: a walk to the end of the nave and back in about 14 s, at 1920 by 1080, with at most two frames waiting for the card.
void Bench()
{
    string One = "char_bone_new_one", Ten = "char_bone_new";
    var fine = new Way { Fine = true, Sun = true, Lamps = true, Corners = true };
    var rows = new (string name, int people, string set, Way way)[]
    {
        ("nave", 0, One, new()), ("nave_finest", 0, One, new() { FullDetail = true }), ("nave_sun", 0, One, new() { Sun = true }), ("nave_lamps", 0, One, new() { Lamps = true }), ("nave_corners", 0, One, new() { Corners = true }),
        ("nave_all_lights", 0, One, new() { Sun = true, Lamps = true, Corners = true }), ("crowd_one_mesh", 40, One, new()), ("everything_one_mesh", 40, One, new() { Sun = true, Lamps = true, Corners = true }),
        ("crowd_ten_pieces", 40, Ten, new()), ("everything_ten_pieces", 40, Ten, new() { Sun = true, Lamps = true, Corners = true }),
        // the finer lighting, whole and with one part left out at a time
        ("fine", 0, One, fine), ("fine_crowd", 40, One, fine), ("fine_no_rays", 0, One, fine with { Parts = Fine.Everything & ~(Fine.Gather | Fine.Mirror) }), ("fine_no_mirrors", 0, One, fine with { Parts = Fine.Everything & ~Fine.Mirror }),
        ("fine_middle", 0, One, fine with { Parts = Fine.Middle }), ("fine_low", 0, One, fine with { Parts = Fine.Low }),
        ("fine_no_clouds", 0, One, fine with { Parts = Fine.Everything & ~Fine.Clouds }),
        ("fine_no_air", 0, One, fine with { Parts = Fine.Everything & ~Fine.Fog }),
    };
    string file = Path.Combine(dir, "runs.csv");
    if (!File.Exists(file)) File.WriteAllText(file, "row,round,fps,fps_1pct_low,cpu_us,gpu_us,triangles," + string.Join(",", Renderer.Steps.Select(s => s.Replace(' ', '_') + "_us")) + "," + SlowFrames.Columns(Renderer.Steps) + "," + Fine.Columns + "\n");
    float lapSeconds = float.Parse(Option("-seconds") ?? "0");
    foreach (var load in rows.Where(r => only == null || only.Split(',').Contains(r.name)).GroupBy(r => (r.people, r.set)))
    {
        var (scene, people, renderer) = Load(load.Key.people, load.Key.set, 2);
        float length = scene.Length - 4, lap = lapSeconds > 0 ? lapSeconds : 2 * length / 12;
        for (int round = 1; round <= Number("-rounds", 2); round++)
            foreach (var row in load)
            {
                var way = row.way with { Mesh = !args.Contains("-nomesh"), Fill = row.people > 0, KeepSun = !args.Contains("-nokeep") };       // as the game does
                var frames = new List<double>(100000);
                var where = new List<(double took, float at)>(100000);
                GC.Collect();
                int cleaned = GC.CollectionCount(0);
                double cpu = 0, card = 0, triangles = 0; int timed = 0;
                var steps = new double[Renderer.Steps.Length]; var slow = new SlowFrames(steps.Length);
                float warm = lapSeconds > 0 ? 0 : round == 1 ? 4 : 1.5f;
                if (Number("-rest", 0) is > 0 and var rest) Thread.Sleep(rest * 1000);          // the card is idle here and cools
                renderer.Cut();
                long begin = Stopwatch.GetTimestamp(), before = begin;
                while (true)
                {
                    float now = (float)Stopwatch.GetElapsedTime(begin).TotalSeconds - warm;
                    if (now >= lap && frames.Count > 2) break;
                    float t = MathF.Max(now, 0) / lap, turn = t * 2 % 2, z = 2 + (turn < 1 ? turn : 2 - turn) * length;
                    people?.Crowd(now); people?.Update();
                    var time = renderer.Draw(Renderer.Camera(new(0, 1.7f, z), t < 0.5f ? new(0, 0.12f, 1) : new(0, 0.75f, -1), 60, 0.3f, now), way);
                    long after = Stopwatch.GetTimestamp();
                    if (now >= 0)
                    {
                        if (frames.Count == 0) renderer.Fine?.Restart();
                        frames.Add(Stopwatch.GetElapsedTime(before, after).TotalSeconds);
                        where.Add((frames[^1], now / lap));
                        if (time is { } k) { cpu += k.Cpu; card += k.Gpu; triangles += k.Counts.Triangles; for (int i = 0; i < steps.Length; i++) steps[i] += k.Steps[i]; slow.Add(k.Steps); timed++; }
                    }
                    before = after;
                }
                renderer.Finish();
                frames.Sort();
                double fps = frames.Count / frames.Sum(), low = Street.Slowest(frames);
                File.AppendAllText(file, $"{row.name},{round},{fps:0},{low:0},{cpu / timed * 1000:0},{card / timed * 1000:0},{triangles / timed:0},{string.Join(",", steps.Select(s => (s / timed * 1000).ToString("0")))},{slow.Means()},{Fine.Means(row.way.Fine ? renderer.Fine : null)}\n");
                // the slowest hundredth: in which tenth of the lap, to tell a heavy view from hiccups
                var tenths = new int[10];
                foreach (var (_, at) in where.OrderByDescending(w => w.took).Take(Math.Max(1, where.Count / 100))) tenths[Math.Clamp((int)(at * 10), 0, 9)]++;
                Console.WriteLine($"{row.name}: {fps:0} FPS, slowest 1% {low:0}, slowest frame {1 / frames[^1]:0}; slow ones by tenth of the lap {string.Join(" ", tenths)}; memory cleaned {GC.CollectionCount(0) - cleaned} times");
            }
    }
}
