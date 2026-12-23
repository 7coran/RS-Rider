using System.Diagnostics;
using System.Numerics;
using Sapien.Engine;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>`Rider settle -level DIR`: works out ahead how light bounces about in the level, for each hour a route can ask for, and puts it beside the level as NAME.light. It belongs to the level, so it never goes into git.</summary>
static class Settle
{
    /// <summary>`-hours day,dusk`, `-rays 128`, `-cell 0.5` metres between two spots, `-out FILE`.</summary>
    public static int Run(string[] args)
    {
        (Renderer.Width, Renderer.Height) = (64, 64); var clock = Stopwatch.StartNew(); void Say(string what) => Console.WriteLine($"{clock.Elapsed.TotalSeconds,5:0} s  {what}");
        string world = "gielinor", level = Town.Find(Start.Option(args, "-level"), world) ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), packs = Path.Combine(level, "packs");
        var names = Start.Option(args, "-hours")?.Split(',').Select(h => Enum.Parse<Hour>(h, true)).ToArray() ?? Enum.GetValues<Hour>(); int rays = int.Parse(Start.Option(args, "-rays") ?? "128"); float cell = float.Parse(Start.Option(args, "-cell") ?? "0.5");
        var play = Start.Game([.. args, "-plain"], new KeyLegs(), null); using var gpu = new Gpu(false, Start.Option(args, "-card"), 0, 0); var skies = Skies(gpu, names); Say($"skies for {string.Join(", ", names)}");
        var scene = Scene.Empty(packs); using var town = new Town(scene, level, world, play.Roads); var (lo, hi) = town.Edges;
        int nx = (int)((hi.X - lo.X) / cell) + 1, nz = (int)((hi.Y - lo.Y) / cell) + 1; const int Layers = 32; var ground = new float[nx * nz];
        // the ground as a wheel would feel it over some metres: a step or a kerb must not throw the spots above it about
        Parallel.For(0, nz, z => { for (int x = 0; x < nx; x++) { float sum = 0; for (int a = -2; a <= 2; a++) for (int b = -2; b <= 2; b++) sum += town.Height(lo.X + (x + a * 2) * cell, lo.Y + (z + b * 2) * cell); ground[z * nx + x] = sum / 25; } });
        var box = new Settled.Shape(lo.X, lo.Y, cell, nx, Layers, nz, 1, 30, ground); Say($"{nx} x {Layers} x {nz} spots");
        using var bake = new SettledBake(packs, "levels/" + world, box); Say("the level stands"); var hours = bake.Work(skies, rays, Say);
        string to = Start.Option(args, "-out") ?? Path.Combine(level, world + ".light"); Settled.Write(to, box, hours); Say($"{to}, {new FileInfo(to).Length >> 20} MB"); return 0;
    }

    /// <summary>The sky and the sun of each hour, drawn by the very shaders the game draws them with.</summary>
    static SettledHour[] Skies(Gpu gpu, Hour[] hours)
    {
        var scene = Scene.Empty(""); var floor = scene.Add(Scene.Box(new(4, 0.2f, 4))); scene.Place(floor, scene.Material(Scene.Plain, Scene.Srgb(0.5f, 0.5f, 0.5f), Scene.None, Scene.None, 0.1f, Scene.None), Pose.Still, Scene.None, 0); scene.Close();
        var renderer = new Renderer(gpu, scene, 0); renderer.UseFine(); var fine = renderer.Fine!; var made = fine.Mood;
        return [.. hours.Select(hour =>
        {
            // how warm the eye wants dawn and dusk is no light: only the sky's own tint of the day goes into the bake
            fine.Mood = Hours.Fine(made, hour) with { SkyTint = hour == Hour.Night ? made.SkyTint : new(1.05f, 1.2f, 1.55f) }; renderer.Cut(); var way = new Way { Sun = true, Fine = true, Parts = Fine.Low };
            for (int i = 0; i < 2; i++) { renderer.Draw(Renderer.Camera(new(0, 2, -8), new(0, 0, 1), 60, 0.1f, 1), way); renderer.Finish(); }
            Half[] bare = fine.Sheet(40, out int w), clouds = fine.Sheet(41, out int dome), shade = fine.Sheet(42, out _); int h = bare.Length / 4 / w; var (sun, colour) = fine.Now.Shining();
            Vector3 Get(Half[] a, int i) => new((float)a[i * 4], (float)a[i * 4 + 1], (float)a[i * 4 + 2]);
            Vector3 Bare(Vector3 d) { float up = MathF.Asin(Math.Clamp(d.Y, -1, 1)) / (MathF.PI / 2), e = MathF.Sign(up) * MathF.Sqrt(MathF.Abs(up)), u = MathF.Atan2(d.X, d.Z) / MathF.Tau + 0.5f; return Get(bare, Math.Clamp((int)((e * 0.5f + 0.5f) * h), 0, h - 1) * w + Math.Clamp((int)(u * w), 0, w - 1)); }
            const int S = SettledHour.Side; var sky = new Vector3[S * S]; int block = dome / S;
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                Vector3 sum = default;
                for (int j = 0; j < block; j++) for (int i = 0; i < block; i++)
                {
                    int px = x * block + i, py = y * block + j; float u = (px + 0.5f) / dome * 2 - 1, v = (py + 0.5f) / dome * 2 - 1, ex = (u + v) * 0.5f, ez = (u - v) * 0.5f; var d = Vector3.Normalize(new(ex, 1 - MathF.Abs(ex) - MathF.Abs(ez), ez));
                    int k = py * dome + px; float rise = d.Y * 6360000, air = MathF.Exp((rise - MathF.Sqrt(rise * rise + 2000f * 12720000)) / 26000), left = 1 + ((float)clouds[k * 4 + 3] - 1) * air; sum += Bare(d) * left + Get(clouds, k) * air;
                }
                sky[y * S + x] = sum / (block * block);
            }
            float through = 0; for (int i = 0; i < shade.Length; i += 4) through += (float)shade[i]; through /= shade.Length / 4;
            if (fine.Now.Clouds <= 0) through = 1; Vector3 all = default; foreach (var c in sky) all += c; all /= sky.Length;
            Console.WriteLine($"       {hour}: sky {all:0.00}, sun {colour:0.00} from {sun:0.00}, {through:P0} of it past the clouds");
            return new SettledHour(hour.ToString().ToLowerInvariant(), sun, colour * through, sky, Bare(new(0, -0.3f, 1)));
        })];
    }
}
