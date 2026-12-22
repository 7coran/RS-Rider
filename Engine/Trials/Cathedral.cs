using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Sapien.Engine;

/// <summary>A building's vertex besides Vertex: common.glsl.</summary>
[StructLayout(LayoutKind.Sequential)] struct Corner { public uint What, HalfSlab; }
[StructLayout(LayoutKind.Sequential)] struct Paint { public uint Colours, Shapes, Flags; public float Size, Shine, Bump, Weather, Colourful, Tone, Worn; }
[StructLayout(LayoutKind.Sequential)] struct AirBox { public Vector3 Lo; public float Cell; public Vector3 PerMetre; public float Pad; }

/// <summary>Building in common.glsl.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct BuildingData
{
    public ulong Corners, Paints;
    public Vector4 X, Y, Z;
    public AirBox Inside, Outside;
    public Vector3 Day; public uint Clouds; public Vector3 Glow; public float Pad0; public Vector3 SkyUp; public float Pad1; public Vector3 SkySide; public float Pad2; public Vector3 SkyDown; public float Pad3;
}

/// <summary>One of the four 3D pictures of the light in a building's air.</summary>
sealed record AirPicture(int X, int Y, int Z, bool Bright, byte[] Texels);

/// <summary>What a finished building brings besides shapes: how its stones are painted, and the light in its air.</summary>
sealed class House
{
    public readonly List<Corner> Corners = [];
    public readonly List<Paint> Paints = [];
    public AirPicture[] Air = [];
    public BuildingData Data;
    public Vector3 Sun, SunColour, Sky;
    /// <summary>Where lamps burn. Their light is in the air already: this is for flames, glow and whatever else wants to be lit by them.</summary>
    public readonly List<(Vector3 At, Vector3 Colour)> Flames = [];
}

/// <summary>How bright the day outside and the lamps inside are.</summary>
readonly record struct Hour(float Day, float Lamps, float Exposure = 3.45f);

/// <summary>
/// The painted cathedral, inside and out, from the kit that Blender/cathedral/kit.py and pack.py write: kit.bytes (shapes with up to three
/// levels), layout.json (parts and where they stand), light.bytes (light in the air) and BC7 pictures. Its stone works its colour out: building.glsl.
/// </summary>
sealed partial class Scene
{
    public const uint Masonry = 7, WindowGlass = 8;
    public const uint OutOfDoors = 4;
    const uint Courses = 1, Slabs = 2, OwnColour = 8, Lantern = 16;
    public House? Finished;
    /// <summary>Maps that repeat for ever, as tiling surfaces do.</summary>
    public readonly HashSet<uint> Endless = [];

    readonly HashSet<string> _mirrored = [];
    /// <summary>The average colour of each surface, for light that bounces: the stone's own colour is worked out in the shader.</summary>
    static readonly Dictionary<string, Vector4> Average = new()
    {
        ["limestone"] = new(0.42f, 0.37f, 0.29f, 1), ["ashlar"] = new(0.42f, 0.37f, 0.29f, 1), ["marble"] = new(0.09f, 0.09f, 0.1f, 1),
        ["oak"] = new(0.3f, 0.19f, 0.09f, 1), ["slate"] = new(0.09f, 0.1f, 0.11f, 1), ["lead"] = new(0.2f, 0.21f, 0.22f, 1),
    };

    public static Scene Cathedral(string kit, Hour hour) => new(kit, hour);

    Scene(string kit, Hour hour)
    {
        _maps = kit;
        (ShadowLevels, Split, ShadowFar, SunMap) = (2, 25, 140, 2048);
        var house = Finished = new();
        using var layout = JsonDocument.Parse(File.ReadAllText($"{kit}/layout.json"));
        var root = layout.RootElement;
        var parts = root.GetProperty("parts").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        string[] tiles = root.GetProperty("tiles").EnumerateArray().Select(t => t.GetString()!).ToArray();
        uint Ready(string name, bool colour, bool endless = false) { uint i = Map(name, colour, ".dds"); if (endless) Endless.Add(i); return i; }
        house.Data.Clouds = Ready("clouds", false, true);

        foreach (var p in root.GetProperty("pieces").EnumerateArray()) if (p.GetProperty("scale").EnumerateArray().Aggregate(1f, (a, v) => a * v.GetSingle()) < 0) _mirrored.Add(p.GetProperty("part").GetString()!);
        var meshes = ReadHouse($"{kit}/kit.bytes", parts);
        var paints = new Dictionary<(string, int, bool), uint>();
        foreach (var piece in root.GetProperty("pieces").EnumerateArray())
        {
            string name = piece.GetProperty("part").GetString()!;
            var part = parts[name];
            string kind = part.GetProperty("kind").GetString()!, picture = part.GetProperty("picture").GetString()!;
            bool inside = piece.GetProperty("inside").GetBoolean(), glass = kind.StartsWith("glass");
            int variant = glass ? piece.GetProperty("variant").GetInt32() : 0;
            float F(string n) => part.GetProperty(n).GetSingle();
            if (!paints.TryGetValue((name, variant, inside), out uint paint))
            {
                house.Paints.Add(PaintOf(kind, tiles, part.GetProperty("tile").GetInt32(), F, inside, Ready));
                uint look = (uint)house.Paints.Count - 1;
                paint = glass ? Material(WindowGlass, Vector4.One, Ready($"glass_{picture}_{variant}", true), None, 0, look)
                    : Material(Masonry, Average[tiles[part.GetProperty("tile").GetInt32()]], kind == "flag" ? None : Ready($"facts_{picture}", false), part.GetProperty("carved").GetBoolean() ? Ready($"facing_{picture}", false) : None, 0, look);
                if (glass) CollectionsMarshal.AsSpan(Materials)[(int)paint].Pad0 = 1;      // light goes through, coloured by the map
                paints[(name, variant, inside)] = paint;
            }
            float[] N(string n) => piece.GetProperty(n).EnumerateArray().Select(v => v.GetSingle()).ToArray();
            float[] at = N("at"), q = N("turn"), s = N("scale");
            var pose = Pose.Turned(new(q[0], q[1], q[2], q[3]), new(at[0], at[1], at[2]));
            pose = pose with { Right = pose.Right * s[0], Up = pose.Up * s[1], Ahead = pose.Ahead * s[2] };
            var levels = meshes[(name, s[0] * s[1] * s[2] < 0)];
            float[] cuts = part.GetProperty("cuts").EnumerateArray().Select(v => v.GetSingle()).ToArray();
            // a cut is the share of the screen's height that the part's longest side takes; the renderer doubles sizes as Unity's quality setting does
            float Cut(int l) => l >= levels.Length ? float.MaxValue : l == levels.Length - 1 ? 0.004f : cuts[l] * 2;
            Vector3 lo = levels[0].Lo, hi = levels[0].Hi;
            Groups.Add(new() { Centre = pose.Move((lo + hi) / 2), Size = MathF.Max(hi.X - lo.X, MathF.Max(hi.Y - lo.Y, hi.Z - lo.Z)) * pose.Widest, Cuts = new(Cut(0), Cut(1), Cut(2), Cut(3)) });
            for (int l = 0; l < levels.Length; l++) Place(levels[l], paint, pose, (uint)Groups.Count - 1, 1u << l, glass ? NoShadow : 0);
        }
        ReadAir($"{kit}/light.bytes", house, hour);
        foreach (var l in root.GetProperty("lamps").EnumerateArray())
        {
            float[] at = l.GetProperty("at").EnumerateArray().Select(v => v.GetSingle()).ToArray();
            Lamps.Add(new() { At = new(at[0], at[1], at[2]), Range = 13, Colour = new Vector3(1, 0.45f, 0.133f) * (9 * l.GetProperty("strength").GetSingle()), Closest = 0.1f });      // for the finer lighting
            house.Flames.Add((new(at[0], at[1], at[2]), house.Data.Glow * l.GetProperty("strength").GetSingle()));
        }
        (Mood.FogThick, Mood.SureSun) = (0.0018f, true);
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);
    }

    static Paint PaintOf(string kind, string[] tiles, int tile, Func<string, float> number, bool inside, Func<string, bool, bool, uint> map)
    {
        if (kind.StartsWith("glass")) return new() { Shine = kind == "glass_lamp" ? 14 : 0.28f, Flags = kind == "glass_lamp" ? Lantern : kind == "glass_out" ? OutOfDoors : 0 };
        bool own = kind is "oak" or "marble" or "slate" or "lead" or "iron";
        return new()
        {
            Colours = map($"tile_{tiles[tile]}_col", true, true), Shapes = map($"tile_{tiles[tile]}_nrm", false, true),
            Flags = (kind is "wall" or "wall_out" or "step" or "slate" ? Courses : 0) | (kind == "flag" ? Slabs : 0) | (inside ? 0 : OutOfDoors) | (own ? OwnColour : 0),
            Size = number("tileSize"), Shine = number("shine"), Bump = number("bump"), Weather = number("weather"),
            Colourful = kind == "oak" ? 0.6f : own ? 1 : 0.7f, Worn = own && kind != "slate" ? 0.1f : 0.42f,
            Tone = kind == "oak" ? (inside ? 1.2f : 0.5f) : kind == "slate" ? 0.5f : 1,      // oak: waxed indoors, grey-dark out in the weather
        };
    }

    // every part once, and once more turned inside out for its mirrored copies
    Dictionary<(string, bool mirrored), Shape[]> ReadHouse(string path, Dictionary<string, JsonElement> parts)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (new string(r.ReadChars(4)) != "CTHD") throw new InvalidDataException("Not a cathedral kit: " + path);
        static T[] Block<T>(BinaryReader r, int n) where T : unmanaged
        {
            var to = new T[n];
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(to.AsSpan()));
            return to;
        }
        var all = new Dictionary<(string, bool), Shape[]>();
        for (int k = r.ReadInt32(); k > 0; k--)
        {
            string name = Text(r);
            bool glass = parts[name].GetProperty("kind").GetString()!.StartsWith("glass");
            var levels = new Shape[r.ReadInt32()];
            var mirrored = new Shape[levels.Length];
            for (int l = 0; l < levels.Length; l++)
            {
                int n = r.ReadInt32(), t = r.ReadInt32();
                var at = Block<Vector3>(r, n); var normal = Block<Vector3>(r, n); var uv = Block<Vector4>(r, n); var what = Block<uint>(r, n); var tris = Block<int>(r, t);
                var back = (int[])tris.Clone();
                for (int i = 0; i < t; i += 3) (back[i + 1], back[i + 2]) = (back[i + 2], back[i + 1]);
                Shape Made(int[] order)
                {
                    foreach (int v in Enumerable.Range(0, n)) Finished!.Corners.Add(new() { What = what[v], HalfSlab = BitConverter.HalfToUInt16Bits((Half)uv[v].Z) | (uint)BitConverter.HalfToUInt16Bits((Half)uv[v].W) << 16 });
                    return Add(new(at, normal, Array.ConvertAll(uv, u => new Vector2(u.X, u.Y)), order));
                }
                levels[l] = Made(glass ? [.. tris, .. back] : tris);      // a window is a sheet, seen from both sides
                mirrored[l] = levels[l];
                if (glass || !_mirrored.Contains(name)) continue;
                mirrored[l] = Made(back);
                // the mirror turns the winding round again, but not the way the clusters face
                var turned = CollectionsMarshal.AsSpan(ClusterList).Slice((int)mirrored[l].Clusters, (int)mirrored[l].ClusterCount);
                foreach (ref var c in turned) c.Axis = -c.Axis;
            }
            (all[(name, false)], all[(name, true)]) = (levels, mirrored);
        }
        return all;
    }

    // three boxes of cells: inside by day, inside by lamplight, outside under an even white sky. A cell: light, where it comes from, open air or not
    static void ReadAir(string path, House house, Hour hour)
    {
        byte[] raw = File.ReadAllBytes(path);
        int from = 0;
        (int[] cells, AirBox box, float[] spots) Next()
        {
            int I() => BitConverter.ToInt32(raw, (from += 4) - 4);
            float F() => BitConverter.ToSingle(raw, (from += 4) - 4);
            int[] c = [I(), I(), I()];
            var lo = new Vector3(F(), F(), F());
            float cell = F();
            var spots = new float[c[0] * c[1] * c[2] * 7];
            System.Buffer.BlockCopy(raw, from, spots, 0, spots.Length * 4);
            from += spots.Length * 4;
            return (c, new() { Lo = lo, Cell = cell, PerMetre = Vector3.One / (new Vector3(c[0], c[1], c[2]) * cell) }, spots);
        }
        static AirPicture[] Mixed(int[] cells, float[] a, Vector3 one, float[] b, float two)
        {
            int n = a.Length / 7;
            var mean = new Half[n * 4]; var way = new byte[n * 4];
            for (int i = 0; i < n; i++)
            {
                Vector3 V(float[] s, int k) => new(s[i * 7 + k], s[i * 7 + k + 1], s[i * 7 + k + 2]);
                Vector3 x = V(a, 0) * one, y = V(b, 0) * two, all = x + y;
                float p = x.X + x.Y + x.Z, q = y.X + y.Y + y.Z;
                var w = (V(a, 3) * p + V(b, 3) * q) / MathF.Max(p + q, 1e-6f);
                for (int k = 0; k < 3; k++) { mean[i * 4 + k] = (Half)all[k]; way[i * 4 + k] = (byte)MathF.Round(Math.Clamp(w[k] * 0.5f + 0.5f, 0, 1) * 255); }
                mean[i * 4 + 3] = (Half)1; way[i * 4 + 3] = 255;
            }
            return [new(cells[0], cells[1], cells[2], true, MemoryMarshal.AsBytes(mean.AsSpan()).ToArray()), new(cells[0], cells[1], cells[2], false, way)];
        }
        static Vector3 L(float r, float g, float b) { var c = Srgb(r / 255, g / 255, b / 255); return new(c.X, c.Y, c.Z); }
        var day = Next(); var lamp = Next(); var sky = Next();
        var daylight = L(245, 255, 255) * new Vector3(1, 1, 1.13f) * hour.Day * hour.Exposure;
        house.Air = [.. Mixed(day.cells, day.spots, daylight, lamp.spots, hour.Lamps * hour.Exposure), .. Mixed(sky.cells, sky.spots, Vector3.One, sky.spots, 0)];
        ref var d = ref house.Data;
        (d.X, d.Y, d.Z) = (Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ);
        (d.Inside, d.Outside, d.Day, d.Glow) = (day.box, sky.box, daylight, new Vector3(0.75f, 0.46f, 0.22f) * hour.Lamps * 0.25f);
        (d.SkyUp, d.SkyDown) = (L(150, 185, 235) * 1.9f * hour.Day, L(150, 140, 125) * 0.5f * hour.Day);
        d.SkySide = d.SkyUp * 0.75f + d.SkyDown * 0.25f;
        (house.Sun, house.SunColour, house.Sky) = (Vector3.Normalize(new(0.62f, 0.62f, -0.55f)), new Vector3(2.1f, 1.95f, 1.7f) * hour.Day, L(128, 170, 226));
    }

    /// <summary>Where the pictures of the cathedral are taken from: views.json in the kit, eye and target in metres and the lens in millimetres of 36 mm film.</summary>
    public static IEnumerable<(string name, Eye eye)> CathedralViews(string kit)
    {
        using var file = JsonDocument.Parse(File.ReadAllText($"{kit}/views.json"));
        foreach (var v in file.RootElement.EnumerateObject())
        {
            float[] n = v.Value.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            Vector3 at = new(n[0], n[1], n[2]), to = new(n[3], n[4], n[5]);
            yield return (v.Name, Renderer.Camera(at, to - at, 2 * MathF.Atan(18f * Renderer.Height / Renderer.Width / n[6]) * 180 / MathF.PI, 0.1f, 0));
        }
    }
}

/// <summary>Sapien cathedral OUT -data KIT [-only i_nave,front] [-check] [-corners] [-day 1.5] [-lamps 0.4] [-moods "eve/Hour=17;..." [-frames 12]]: pictures of the painted cathedral; views named i_ are indoors.</summary>
static class CathedralTrial
{
    public static int Run(Gpu gpu, string kit, string[] args, string? only, Action<string, byte[]> save)
    {
        float Number(string key, float or) { int i = Array.IndexOf(args, key); return i >= 0 ? float.Parse(args[i + 1], CultureInfo.InvariantCulture) : or; }
        string? Text(string key) { int i = Array.IndexOf(args, key); return i >= 0 ? args[i + 1] : null; }
        int wrong = 0;
        foreach (var set in Scene.CathedralViews(kit).Where(v => only == null || only.Split(',').Contains(v.name)).GroupBy(v => v.name.StartsWith("i_")))
        {
            var scene = Scene.Cathedral(kit, new(Number("-day", set.Key ? 1.5f : 1), Number("-lamps", 0.4f)));
            var renderer = new Renderer(gpu, scene, 0);
            Console.WriteLine($"{scene.Objects.Count} objects, {scene.ClusterList.Count} kinds of cluster, {scene.Triangles.Count / 3} stored triangles, {scene.Maps.Count} maps, {gpu.Used >> 20} MB on the card");
            string? moods = Text("-moods");
            if (moods != null)
                foreach (var (name, eye) in set)
                    foreach (string mood in moods.Split(';'))
                    {
                        renderer.UseFine(); renderer.Cut();
                        (renderer.Fine!.Mood, renderer.Fine.ProbesNow) = ((set.Key ? renderer.Fine.Own : renderer.Fine.Own with { FogThick = 0.0012f, SureSun = false }).With(mood[(mood.IndexOf('/') + 1)..]), 6912);
                        renderer.Fine.TruthStep = (uint)Number("-step", 1);
                        float step = Number("-pace", 0), time = 0;      // seconds from one frame to the next, for what drifts
                        for (int i = (int)Number("-frames", 12); i > 0; i--, time += step) renderer.Draw(eye with { Time = time }, new Way { Sun = true, Lamps = true, Corners = true, Fine = true, Parts = (uint)Number("-parts", Fine.Everything), Mesh = !args.Contains("-nomesh") });
                        renderer.Finish();
                        save($"{name}_{mood.Split('/')[0]}.png", renderer.Read());
                        if (args.Contains("-light")) File.WriteAllBytes(Path.Combine(args[1], $"{name}_{mood.Split('/')[0]}.light"), MemoryMarshal.AsBytes(renderer.Fine.Light().AsSpan()).ToArray());
                    }
            if (moods != null) continue;
            foreach (var (name, eye) in set)
            {
                byte[] Shot(Way way, out Timing t)
                {
                    renderer.Cut();
                    for (int i = 0; i < 3; i++) renderer.Draw(eye, way);
                    t = renderer.Finish();
                    return renderer.Read();
                }
                var way = new Way { Sun = !set.Key, Corners = args.Contains("-corners"), Mesh = !args.Contains("-nomesh") };
                byte[] shot = Shot(way, out var t);
                Console.WriteLine($"{name}: {t.Counts.Triangles} triangles sent{(t.Counts.Overflow != 0 ? ", A LIST WAS FULL" : "")}");
                save(name + ".png", shot);
                if (!args.Contains("-check")) continue;
                byte[] truth = Shot(way with { Cull = false }, out _);
                int off = 0;
                for (int i = 0; i < shot.Length; i += 4) if (Math.Abs(shot[i] - truth[i]) + Math.Abs(shot[i + 1] - truth[i + 1]) + Math.Abs(shot[i + 2] - truth[i + 2]) > 6) off++;
                Console.WriteLine($"{name}: {off} pixels differ from drawing everything");
                if (off <= 200) continue;
                wrong++;
                save(name + "_everything.png", truth);
            }
        }
        return wrong == 0 ? 0 : 2;
    }
}
