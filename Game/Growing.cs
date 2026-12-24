using Sapien.Engine;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sapien.Core;

namespace Rider.Game;

/// <summary>What the wind moves in the finished level, known by its pictures: the leaves of trees, and (less) what grows on the ground and up the walls. The seasons ask here too: which leaves turn and fall, and where each tree stands (NAME.trees beside the world file).</summary>
static class Growing
{
    const string Leaves = """
        e3858e21c79eee20 93aa35ab1b754b90 17322d2c86569888 eddc8f7eb9e82152 2675ad9fd0528b20 5a8fbd12bc2d6e3e eedbea01a7a0e66a de1aadc73a7cdc49 6dcf585db66a1d09
        f85e1c3e45610db6 56c69a878c96239e eb9fb50392fd7aae 39ebdc86bc851488 746d922a33cd0b5a 183ecbd32d497921 b00a617964578771 d6ae92712c526c20 180b12934b3349ac
        337b01a9b3302e08 0529695ed8a2f8b3 0732e8c1992266cb f8a0534215fac3e6 bbe732607dc28a1c 8569567522f1693e f3e4e76f8457e1b1 c614c3df89b88155 bc2a12ef60a4608c
        3e58a859e8a533c3 7cd39933b83c7040 b3371bace97c009f 3960f61c7b0fd9b1 56f8efc001db2549 32aeb49e2cd412b1 92ba642f63af25fe b378adcc83469e7d 67493e41695d194a
        e154305d5f4a4617
        """;
    const string Plants = """
        9902730119422f75 70b8ca7863ee341a 2b3e63b2feaa9b4d 616ad22d1eb039b1 706b3c071c970d38 71c37ff9405b43a7 ddd2970e67077c07 5b87962511855165 951d0f670690a54b
        9422bf90d46f2dc5 ffcc5c3a3205fb70 daa0c8c654ee244f a8fa8c44b39a842b 21ceb94939acb395 506a7fe03d76a987 dfaa79e262816f91 b70be95880bf75d1 0496ff749ab27911
        1238d7a3ab35a7d9 ec87bf387ca1cab1 d0a9f3c4457fe94b 7eb7d6428b7d70c4 35cf60abb4d8079e 0f94ccba5bb1d602 de88eef5d4a2e26b bd72c81d45400670 7508c16828738173
        f29d093b366f40f6 cde549fd0494bcc8 958dfa2a50b8a8dc fb82be92147d8920 90635c6ed08b4024 759786ee0587a4ba 49a4b7a05565f231 db84b25f9405a226 4b9998e4ec002664
        44de46bfcef6ff4d b7cc3cc96ae82355 302e07a1e1c70796 ebbf6bfddf74050b ad8e6d418241f91f 26cbaf4699142826 adc99c12f4b356af 26ef1b578c0fe1e5 662ea6b026a7b080
        a6f9e36cc41a7bc5 b03b4c164aad708c 9c32281073b15575 522272110445d7be 4d2fd196aeff47b5 e1e5cdb10bdd2915 53beea0e6d483fe5 a0cbfa9c42cef5a2 b69881108dad8ba1
        beaaeebaf6289429 5bb49f97fb5e1386 2ea1190969822556 10c8da27ce4a07e9 666e23fbaffe4070 c522285ee01f9efe c8db16da8cead41e d0fdc5a1eca93765
        """;

    /// <summary>Of those above: firs, yew hedges and palms, which stay green, and holly.</summary>
    const string Evergreen = "67493e41695d194a c614c3df89b88155 7cd39933b83c7040 f3e4e76f8457e1b1 bc2a12ef60a4608c 3e58a859e8a533c3 bbe732607dc28a1c d6ae92712c526c20 35cf60abb4d8079e";
    /// <summary>Up the walls: red in autumn, and it stays.</summary>
    const string Ivy = "ffcc5c3a3205fb70 daa0c8c654ee244f a8fa8c44b39a842b 21ceb94939acb395 d0a9f3c4457fe94b 7eb7d6428b7d70c4";
    /// <summary>Lies on the water, where no wind moves it.</summary>
    const string Lilies = "97e5b4eb34ee555b b6885debff5570dd 37e7122fbf2c4695";
    static string[] Of(string all) => all.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    static readonly HashSet<string> s_all = [.. (Leaves + " " + Plants).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];
    /// <summary>Whether something painted with this picture is a leaf or a plant.</summary>
    public static bool Is(string? picture) => picture != null && s_all.Contains(picture);

    /// <summary>Before the level's materials are made.</summary>
    public static void Tell(Scene scene, string level, string world)
    {
        // the numbers: LEAFY and the others in common.glsl
        foreach (string p in Of(Leaves)) (scene.Blows[p], scene.Turns[p]) = (true, 1);
        foreach (string p in Of(Plants)) (scene.Blows[p], scene.Turns[p]) = (false, 2);
        foreach (string p in Of(Evergreen)) scene.Turns[p] = 3; foreach (string p in Of(Ivy)) scene.Turns[p] = 4; foreach (string p in Of(Lilies)) scene.Turns[p] = 2;
        var trees = Trees(world); var models = Items(level, world).GroupBy(i => i.Model).ToDictionary(g => g.Key.Split('/')[^1], g => g.First().At);
        scene.Marks = name => !models.TryGetValue(name.Split('/')[^1], out var at) || name.Contains("/g") ? null : middle => Mark(trees, middle + at);
    }

    // ---- which tree a leaf hangs on. The level has every tree's leaves in one heap with its neighbours', cut into pieces of about a hundred triangles

    static string FileOf(string world) => Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".trees");
    /// <summary>x and z of each tree; none without the file.</summary>
    static Vector2[] Trees(string world) => File.Exists(FileOf(world)) ? MemoryMarshal.Cast<byte, Vector2>(File.ReadAllBytes(FileOf(world))).ToArray() : [];
    static (string Model, string Kind, Vector3 At)[] Items(string level, string world)
    {
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, world + ".level.json")));
        return [.. text.RootElement.GetProperty("items").EnumerateArray().Select(i => { var a = i.GetProperty("at"); return (i.GetProperty("model").GetString()!, i.GetProperty("kind").GetString()!, new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle())); })];
    }
    static uint Mix(int a, int b) { uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u; h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; return h ^ h >> 15; }
    /// <summary>When a tree turns (8 bits) and which colour it gets (8 bits).</summary>
    static uint Kind(Vector2 tree) => Mix((int)MathF.Round(tree.X * 4), (int)MathF.Round(tree.Y * 4)) & 0xffff;
    static uint Mark(Vector2[] trees, Vector3 at)
    {
        var here = new Vector2(at.X, at.Z); float best = 4 * 4; var of = new Vector2(MathF.Round(here.X / 2) * 2, MathF.Round(here.Y / 2) * 2);
        foreach (var t in trees) if (Vector2.DistanceSquared(t, here) is var d && d < best) (best, of) = (d, t);
        return Kind(of) | Mix((int)MathF.Floor(at.X * 8), (int)MathF.Floor(at.Z * 8) * 977 + (int)MathF.Floor(at.Y * 8)) >> 16 << 16;
    }

    /// <summary>For each cell of the ground how near a tree with leaves stands, 1 beneath it and 0 nine metres off, and which colour it has: what lies on the ground in autumn.</summary>
    public static Vector2[] Ground(string world, Settled.Shape box)
    {
        var (x0, z0, cell, nx, nz) = (box.X0, box.Z0, box.Cell, box.X, box.Z); var all = new Vector2[nx * nz]; const float Far = 9;
        foreach (var t in Trees(world))
            for (int z = Math.Max(0, (int)((t.Y - Far - z0) / cell)); z < Math.Min(nz, (t.Y + Far - z0) / cell); z++) for (int x = Math.Max(0, (int)((t.X - Far - x0) / cell)); x < Math.Min(nx, (t.X + Far - x0) / cell); x++)
            {
                float near = Math.Clamp((Far - Vector2.Distance(t, new(x0 + x * cell, z0 + z * cell))) / (Far - 2), 0, 1); near *= near;
                if (near > all[z * nx + x].X) all[z * nx + x] = new(near, (Kind(t) >> 8) / 255f);
            }
        return all;
    }

    /// <summary>`Rider trees OUT -level DIR`: finds the trees again where the level's falling leaves are thickest. Run it after a change to the level.</summary>
    public static int Find(string[] args)
    {
        string world = "gielinor", level = Town.Find(Start.Option(args, "-level"), world) ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"); const float Cell = 0.25f; const int N = 4096;
        var falls = Of(Leaves).Except(Of(Evergreen)).ToHashSet(); var thick = new float[N * N]; static int To(float v) => Math.Clamp((int)((v + 512) / Cell), 8, N - 9);
        foreach (var item in Items(level, world))
        {
            using var pack = Pack.Open(Path.Combine(level, "packs", item.Model + ".pack"), out _); if (pack == null) continue; var model = new Model(pack); var about = model.About;
            if (!about.Parts.Any(p => falls.Contains(about.Materials[p.Material].ColourMap ?? ""))) continue; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < about.Parts.Length; p++) if (falls.Contains(about.Materials[about.Parts[p].Material].ColourMap ?? "") && steps.LastOrDefault(s => s[p] != null)?[p] is { } leaves)
                foreach (var c in leaves.Cuts) thick[To(c.Centre.Z + item.At.Z) * N + To(c.Centre.X + item.At.X)] += c.Counts >> 8;
        }
        // smoothed twice each way over 1.75 m, then every spot with nothing thicker within 1.5 m
        var other = new float[N * N];
        for (int round = 0; round < 4; round++) { int step = round % 2 == 0 ? 1 : N; Array.Clear(other); for (int i = 4 * N; i < N * (N - 4); i++) for (int k = -3; k <= 3; k++) other[i] += thick[i + k * step] / 7; (thick, other) = (other, thick); }
        var trees = new List<Vector2>();
        for (int z = 8; z < N - 8; z++) for (int x = 8; x < N - 8; x++)
        {
            float t = thick[z * N + x]; if (t < 6) continue; bool most = true;
            for (int dz = -6; dz <= 6 && most; dz++) for (int dx = -6; dx <= 6; dx++) if (dx * dx + dz * dz <= 36 && (dz, dx) != (0, 0)) { float o = thick[(z + dz) * N + x + dx]; if (o > t || o == t && (dz, dx).CompareTo((0, 0)) < 0) { most = false; break; } }
            if (most) trees.Add(new((x + 0.5f) * Cell - 512, (z + 0.5f) * Cell - 512));
        }
        File.WriteAllBytes(args[1], MemoryMarshal.AsBytes(trees.ToArray().AsSpan()).ToArray()); Console.WriteLine($"{trees.Count} trees"); return 0;
    }
}
