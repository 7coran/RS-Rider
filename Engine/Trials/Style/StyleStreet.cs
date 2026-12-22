using System.Diagnostics;
using System.Numerics;
using System.Text.Json;

namespace Sapien.Engine;

/// <summary>
/// The style street in our engine. "style OUT -only grim_day_play,..." takes pictures (each is the mean of a few frames that differ by less than a
/// pixel, which is what smooth edges over time settle to when the camera stands still); "-bench" walks the street and writes the FPS of each look.
/// </summary>
sealed class StyleStreet(Gpu gpu, string data, Action<string, byte[]> save)
{
    static readonly Way Full = new() { Style = true, Sun = true, Lamps = true, Corners = true, HalfCorners = true };

    public int Run(string[] args, string dir, string? only)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string folder = Path.Combine(data, "style");
        using var json = JsonDocument.Parse(File.ReadAllText($"{folder}/looks.json"));
        var looks = StyleTime.Read(json.RootElement.GetProperty("looks"));
        var views = json.RootElement.GetProperty("views").EnumerateArray().Select(v => { Vector3 P(string n) { var a = v.GetProperty(n); return new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle()); } return (name: v.GetProperty("name").GetString()!, at: P("at"), to: P("to"), fov: v.GetProperty("fov").GetSingle(), gun: v.TryGetProperty("gun", out var g) ? g.GetString() : null, cast: v.TryGetProperty("cast", out var c) ? c.GetString()! : "", without: v.TryGetProperty("without", out var w) ? w.EnumerateArray().Select(x => x.GetString()!).ToArray() : []); }).ToArray();
        var way = Full with { Mesh = !args.Contains("-nomesh"), Fine = !args.Contains("-plain") && gpu.Rays, Parts = uint.Parse(Option("-parts") ?? $"{Fine.Everything & ~Fine.Glass}"), KeepSun = !args.Contains("-nokeep") };
        int smooth = int.Parse(Option("-smooth") ?? "8");
        bool bench = args.Contains("-bench");
        // a scene for each look, and another where a view has its own cast
        var all = looks.SelectMany(l => bench ? [(look: l, view: views[0])] : views.Select(v => (look: l, view: v))).Where(p => only == null || only.Split(',').Any(o => (bench ? p.look.Name : $"{p.look.Name}_{p.view.name}").StartsWith(o)));
        foreach (var wanted in all.GroupBy(p => (p.look.Kind.Name, p.view.cast)))
        {
            var (kind, (_, first)) = (wanted.First().look.Kind, wanted.First());
            var watch = Stopwatch.StartNew();
            var scene = Scene.Street(folder, Path.Combine(data, "maps"), kind, first.cast, first.without);
            var hands = wanted.Any(p => p.view.gun != null) ? new HandsView(scene, Path.Combine(data, "firstperson"), name => kind.Pick(Path.Combine(data, "maps"), name, "firstperson/" + name)) : null;
            var renderer = new Renderer(gpu, scene, bench ? 2 : 0);
            Console.WriteLine($"{kind.Name}: {scene.Objects.Count} objects, {scene.Triangles.Count / 3} stored triangles, {gpu.Used >> 20} MB on the card, ready in {watch.Elapsed.TotalSeconds:0.0} s");
            foreach (var (look, view) in wanted)
            {
                if (way.Fine) renderer.UseFine();
                renderer.Show(look);
                if (way.Fine && !bench) { var fine = renderer.Fine!; (fine.ProbesNow, fine.ProbeRays, fine.GatherRays) = (6912, 64, uint.Parse(Option("-rays") ?? "2")); }
                if (bench)
                {
                    for (int round = 1; round <= int.Parse(Option("-rounds") ?? "1"); round++) Bench(renderer, look.Name, round, Path.Combine(dir, "style.csv"), way, float.Parse(Option("-seconds") ?? "14"));
                    continue;
                }
                save($"{look.Name}_{view.name}.png", Still(renderer, view.at, view.to, view.fov, way with { Effects = view.gun != null }, smooth, hands, view.gun, out var t));
                Console.WriteLine($"{look.Name}_{view.name}: {t.Counts.Triangles} triangles sent");
            }
        }
        return 0;
    }

    static byte[] Still(Renderer r, Vector3 at, Vector3 to, float fov, Way way, int smooth, HandsView? hands, string? gun, out Timing timing)
    {
        r.Cut();
        float near = gun == null ? 0.1f : Game.Near;      // the gun starts right at the eye
        var eye = Renderer.Camera(at, to - at, fov, near, 0);
        int[]? sum = null;
        Hold(hands, gun, eye, r);
        var sparks = r.Sparks.ToArray();        // drawing uses them up, and the moment stands still
        timing = default;
        if (way.Fine)
        {
            // the finer lighting gathers itself over the frames, and smooths the edges as it goes
            for (int i = 0; i < smooth; i++) { r.Draw(eye with { Time = 10 + i * 0.004f }, way); r.Finish(); r.Sparks.Clear(); r.Sparks.AddRange(sparks); }
            r.Draw(eye with { Time = 10 + smooth * 0.004f }, way);
            timing = r.Finish();
            r.Sparks.Clear();
            return r.Read();
        }
        r.Draw(eye, way); r.Draw(eye, way);
        for (int i = 1; i <= smooth; i++)
        {
            static float Halton(int i, int b) { float f = 1, v = 0; for (; i > 0; i /= b) { f /= b; v += f * (i % b); } return v; }
            float x = (Halton(i, 2) - 0.5f) * 2 / (eye.Fx * Renderer.Width), y = (Halton(i, 3) - 0.5f) * 2 / (eye.Fy * Renderer.Height);
            r.Draw(smooth == 1 ? eye : Renderer.Camera(at, eye.Ahead + eye.Right * x + eye.Up * y, fov, near, 0), way);
            timing = r.Finish();
            var one = r.Read();
            sum ??= new int[one.Length];
            for (int k = 0; k < one.Length; k++) sum[k] += one[k];
        }
        return sum!.Select(v => (byte)((v + smooth / 2) / smooth)).ToArray();
    }

    // the rifle in hand for a second and a half, "fire": with a shot just leaving it, "aim": along its sights
    static void Hold(HandsView? hands, string? gun, in Eye eye, Renderer r)
    {
        r.Sparks.Clear();
        if (hands == null || gun == null) return;
        hands.Rig.Take(FirstPerson.Held.Rifle);
        int lamps = r.Lamps.Count;
        for (int i = 0; i <= 360; i++)
        {
            r.Sparks.Clear(); r.Lamps.RemoveRange(lamps, r.Lamps.Count - lamps);
            hands.Step(new() { Dt = 1 / 240f, ReloadTime = -1, Grounded = true, Aim = gun == "aim" ? Math.Clamp(i / 60f - 1, 0, 1) : 0, Shots = gun == "fire" && i == 359 ? 1 : 0, TriggerHeld = gun == "fire" && i >= 356 }, default, in eye, r);
        }
        // the flash lights the hands and the ground near by, but must not wash out whoever is shot at
        for (int i = lamps; i < r.Lamps.Count; i++) r.Lamps[i] = r.Lamps[i] with { Colour = r.Lamps[i].Colour * 0.45f, Range = 4 };
    }

    // up the high street behind the player's eyes and back, looking about
    static void Bench(Renderer r, string name, int round, string file, Way way, float seconds)
    {
        if (!File.Exists(file)) File.WriteAllText(file, "row,round,fps,fps_1pct_low,gpu_us," + string.Join(",", Renderer.Steps.Select(s => s.Replace(' ', '_') + "_us")) + "," + SlowFrames.Columns(Renderer.Steps) + "," + Fine.Columns + "\n");
        var frames = new List<double>(100000);
        var steps = new double[Renderer.Steps.Length]; var slow = new SlowFrames(steps.Length);
        double card = 0; int timed = 0;
        r.Cut();
        long begin = Stopwatch.GetTimestamp(), before = begin;
        while (true)
        {
            float now = (float)Stopwatch.GetElapsedTime(begin).TotalSeconds - 2;
            if (now >= seconds && frames.Count > 2) break;
            float t = MathF.Max(now, 0) / seconds, along = t < 0.5f ? t * 2 : 2 - t * 2, turn = MathF.Sin(t * 12) * 0.35f;
            var time = r.Draw(Renderer.Camera(new(-14.6f + along * 70, 2.75f, -7.2f), new((t < 0.5f ? 1 : -1) * MathF.Cos(turn), 0.02f, MathF.Sin(turn)), 60, 0.1f, now), way);
            long after = Stopwatch.GetTimestamp();
            if (now >= 0) { if (frames.Count == 0) r.Fine?.Restart(); frames.Add(Stopwatch.GetElapsedTime(before, after).TotalSeconds); if (time is { } k) { card += k.Gpu; for (int i = 0; i < steps.Length; i++) steps[i] += k.Steps[i]; slow.Add(k.Steps); timed++; } }
            before = after;
        }
        r.Finish();
        frames.Sort();
        double fps = frames.Count / frames.Sum(), low = Street.Slowest(frames);
        File.AppendAllText(file, $"{name},{round},{fps:0},{low:0},{card / timed * 1000:0},{string.Join(",", steps.Select(s => (s / timed * 1000).ToString("0")))},{slow.Means()},{Fine.Means(way.Fine ? r.Fine : null)}\n");
        Console.WriteLine($"{name}: {fps:0} FPS, slowest 1% {low:0}");
    }
}
