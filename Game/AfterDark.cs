using System.Numerics;
using System.Text.Json;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What shines in the finished level once it gets dark: its own street lanterns and leaded windows, known by their pictures. And where the lanterns hang, for the light they throw.</summary>
static class AfterDark
{
    // the panes of a street lantern fill the lower third of its picture
    static readonly string[] s_lanterns = ["bbf7fb4b13009f20", "4b74fdf732e9450c"]; const float PanesFrom = 0.66f, PanesLeft = 0.12f;
    static readonly (string Picture, Vector3 Glow)[] s_windows =
    [
        ("2c67ac3f5d1cdf7c", new(3.2f, 1.7f, 0.65f)), ("c2601add92387891", new(3.0f, 1.8f, 0.7f)),          // yellow panes: somebody is at home
        ("bf2a1cd299b4fb5e", new(1.5f, 0.75f, 0.28f)), ("cc3557fe295f91dd", new(4.5f, 1.6f, 0.4f)),         // blue ones, with less light behind them
    ];
    static readonly (string Picture, Vector3 Glow)[] s_fires = [("a7b78bca6aa34324", new(4, 1.6f, 0.4f)), ("2d4a253f4f638f61", new(4, 1.8f, 0.5f)), ("8ac93db787ea211e", new(4, 1.8f, 0.5f))];     // ovens and forges

    /// <summary>Before the level's materials are made.</summary>
    public static void Tell(Scene scene)
    {
        foreach (string p in s_lanterns) scene.AfterDark[p] = (new(9, 5.2f, 2.1f), true);
        foreach (var (p, glow) in s_windows) scene.AfterDark[p] = (glow, false);
        foreach (var (p, glow) in s_fires) scene.AfterDark[p] = (glow, true);
    }

    static string FileOf(string world) => Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".lanterns.json");
    public static Vector3[] Lanterns(string world) => File.Exists(FileOf(world)) ? [.. JsonSerializer.Deserialize<float[][]>(File.ReadAllText(FileOf(world)))!.Select(a => new Vector3(a[0], a[1], a[2]))] : [];

    /// <summary>How far a lantern's light gets, in metres.</summary>
    public const float Reach = 14;
    /// <summary>What stands in the way of the lanterns.</summary>
    public static LampShades? Shades(string world) => LampShades.Open(FileOf(world).Replace(".lanterns.json", ".shades"), Lanterns(world).Length);
    /// <summary>`Rider shades OUT.shades -level DIR`: works that out, after `lanterns`. Needs Embree, as `settle` does.</summary>
    public static int Shade(string[] args)
    {
        const string World = "gielinor"; string level = Town.Find(Start.Option(args, "-level"), World) ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"); var lamps = Lanterns(World);
        using var bake = new SettledBake(Path.Combine(level, "packs"), "levels/" + World, new Settled.Shape(0, 0, 1000, 2, 2, 2, 1, 30, new float[4]), s_lanterns); var far = bake.Around(lamps, Reach);
        LampShades.Write(args[1], far, lamps.Length, Reach); Console.WriteLine($"{lamps.Length} lanterns, {far.Count(f => f < 255) * 100L / far.Length} % of what is around them stands in the way; {new FileInfo(args[1]).Length >> 10} KB"); return 0;
    }

    /// <summary>`Rider lanterns OUT.json -level DIR`: looks through the level's shapes for lit panes and writes down the middle of each lantern.</summary>
    public static int Find(string[] args)
    {
        string level = Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"); var found = new List<(Vector3 Sum, int Count)>();
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, "gielinor.level.json")));
        foreach (var item in text.RootElement.GetProperty("items").EnumerateArray())
        {
            var a = item.GetProperty("at"); var at = new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
            using var pack = Pack.Open(Path.Combine(level, "packs", item.GetProperty("model").GetString() + ".pack"), out _); if (pack == null) continue; var model = new Model(pack);
            if (!model.About.Materials.Any(m => s_lanterns.Contains(m.ColourMap))) continue;
            var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places)
            {
                if (!s_lanterns.Contains(model.About.Materials[model.About.Parts[p].Material].ColourMap) || steps.LastOrDefault(s => s[p] != null)?[p] is not { } shape) continue;
                for (int i = 0; i < model.About.Parts[p].Places; i++)
                    for (int t = 0; t + 2 < shape.Triangles.Length; t += 3)
                    {
                        var c = Enumerable.Range(0, 3).Select(k => shape.Corners[shape.Triangles[t + k]]).ToArray(); var uv = (c[0].Uv + c[1].Uv + c[2].Uv) / 3; uv -= new Vector2(MathF.Floor(uv.X), MathF.Floor(uv.Y));
                        if (uv.Y < PanesFrom || uv.X < PanesLeft) continue;
                        var r = places[place + i]; var m = (c[0].At + c[1].At + c[2].At) / 3; var here = at + new Vector3(Vector4.Dot(r.X, new(m, 1)), Vector4.Dot(r.Y, new(m, 1)), Vector4.Dot(r.Z, new(m, 1)));
                        int near = found.FindIndex(f => Vector3.Distance(f.Sum / f.Count, here) < 0.8f); if (near < 0) found.Add((here, 1)); else found[near] = (found[near].Sum + here, found[near].Count + 1);
                    }
            }
        }
        File.WriteAllText(args[1], "[\n" + string.Join(",\n", found.Select(f => f.Sum / f.Count).OrderBy(v => v.Z).Select(v => FormattableString.Invariant($"[{v.X:0.00},{v.Y:0.00},{v.Z:0.00}]"))) + "\n]\n");
        Console.WriteLine($"{found.Count} lanterns, {found.Min(f => f.Sum.Y / f.Count):0.0} to {found.Max(f => f.Sum.Y / f.Count):0.0} m up"); return 0;
    }
}
