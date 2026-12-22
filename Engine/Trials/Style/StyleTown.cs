using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Sapien.Engine;

/// <summary>Look in look.glsl: how one style looks at one time of day.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct StyleLook
{
    public Vector4 Fog, Corner, Rim, Top, Low, Rays, Cloud, Disc, Up, Down, Side, Dye, Own;
    public float FogStart, Glow, Lit, Wet, Gain, Calm, Eclipse, Stars, Exposure, Bloom, BloomFrom, Haze, Pad0, Pad1, Pad2;
    public uint Style;
    public Fires Fire;
    public Standing Feet;
}

[System.Runtime.CompilerServices.InlineArray(8)] struct Fires { Vector4 _first; }
[System.Runtime.CompilerServices.InlineArray(24)] struct Standing { Vector4 _first; }

/// <summary>A style or a variant of one: which of the shaders' styles it is based on, whose pictures it looks for first, and whose shapes stand in place of the base's.</summary>
sealed record StyleKind(string Name, string Base, string[] Maps, string Shapes)
{
    /// <summary>The first of the variant's own pictures there is, or the base style's.</summary>
    public string Pick(string maps, string what, string? other = null) => Maps.Select(m => $"style/{m}_{what}").FirstOrDefault(m => File.Exists($"{maps}/{m}.bc7")) ?? other ?? $"style/{Base}_{what}";
}

/// <summary>One time of day of a style, as Docs/Trials/pc/scene/looks.py gives it.</summary>
sealed record StyleTime(string Name, StyleKind Kind, StyleLook Look, Vector3 Sun, Vector3 SunColour, Vector3 Lamp, Mood Mood)
{
    /// <summary>The styles the shaders know, by number. Others in looks.json are variants of one of them.</summary>
    public static readonly string[] Styles = ["grim", "eclipse", "painted"];

    public static StyleTime[] Read(JsonElement looks) => looks.EnumerateArray().Select(l =>
    {
        float F(string n, float other = 0) => !l.TryGetProperty(n, out var v) ? other : v.ValueKind switch { JsonValueKind.True => 1, JsonValueKind.False => 0, _ => v.GetSingle() };
        Vector3 V(string n) { var a = l.GetProperty(n); return new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle()); }
        Vector4 C(string n, float w = 1) { if (!l.TryGetProperty(n, out _)) return new(0, 0, 0, w); var c = V(n) / 255; var s = Scene.Srgb(c.X, c.Y, c.Z); return new(s.X, s.Y, s.Z, w); }
        const float Open = 0.6f;          // of the sky's light that reaches down into a street
        Vector4 up = C("up") * F("upPower") * Open, down = C("down") * F("upPower") * Open;
        string style = l.GetProperty("style").GetString()!;
        string own = l.TryGetProperty("base", out var b) ? b.GetString()! : style;
        var kind = new StyleKind(style, own, l.TryGetProperty("maps", out var maps) ? [.. maps.EnumerateArray().Select(m => m.GetString()!)] : [], l.TryGetProperty("shapes", out var shapes) ? shapes.GetString()! : "");
        var disc = l.TryGetProperty("disc_at", out _) ? V("disc_at") : new Vector3(1, 0.36f, -0.17f);
        var way = Vector3.Normalize(V("way"));
        bool drawn = l.TryGetProperty("disc_at", out _) || F("eclipse") > 0 || F("night") > 0;
        var sun = C("sun") * F("sunPower") / MathF.PI; var lamp = C("lamp") * F("lampPower") / (4 * MathF.PI * MathF.PI);
        return new StyleTime($"{style}_{l.GetProperty("time").GetString()}", kind, new()
        {
            Fog = C("fog", F("fogThick")), Corner = C("corner", F("cornerPower")), Rim = C("rim", F("rimPower")), Top = C("top"), Low = C("low"), Rays = C("rays"), Cloud = C("cloud", F("clouds")),
            Disc = new(drawn ? Vector3.Normalize(disc) : -way, F("eclipse") > 0 ? 0.075f : F("disc", 0.03f)), Up = up, Down = down, Side = Vector4.Lerp(up, down, 0.4f), Dye = C("dye"), Own = new(F("cobbles"), F("real"), F("soot"), F("stones", 1)),
            FogStart = F("fogStart"), Glow = F("glow"), Lit = F("lit"), Wet = F("wet"), Gain = F("gain", 1), Calm = F("calm"), Eclipse = F("eclipse"), Stars = F("stars"),
            Exposure = F("exposure"), Bloom = F("bloom"), BloomFrom = F("bloomFrom"), Haze = F("haze"), Pad0 = F("heroLift", 1), Pad1 = F("heroSilver"), Style = (uint)Array.IndexOf(Styles, own),
        }, -way, new(sun.X, sun.Y, sun.Z), new(lamp.X, lamp.Y, lamp.Z), new Mood
        {
            SunWay = -way, Painted = new(sun.X, sun.Y, sun.Z), Adapt = 0, Clouds = 0, SunSize = F("sunSize", 0.02f), FogThick = F("fogThick") * F("fineFog", 1), FogHeight = F("fogHeight", 14), FogColour = Vector3.One, FogFar = 130,
            Exposure = 1, ExposeLow = MathF.Pow(2, F("fineExposure", F("exposure"))), ExposeHigh = MathF.Pow(2, F("fineExposure", F("exposure"))), Bloom = F("fineBloom", 0.06f),
            Contrast = F("contrast", 1.15f), Saturation = F("saturation", 1.2f), Tint = l.TryGetProperty("tint", out _) ? V("tint") : Vector3.One, ShadowTint = l.TryGetProperty("shadowTint", out _) ? V("shadowTint") : Vector3.One, LampPower = F("fineLamps", 1),
        });
    }).ToArray();
}

/// <summary>The lived-in street of the style trial (Docs/Trials/pc/scene): houses, stalls, trees, people and the cathedral at its end, painted in one style.</summary>
sealed partial class Scene
{
    public const uint Town = 64, Body = 65, Leaves = 66;
    /// <summary>For each vertex of the style street: open sky, surface, a number per part, sway, a byte each. Empty in other scenes.</summary>
    public readonly List<uint> What = [];
    /// <summary>Which of the shaders' styles the street has (StyleTime.Styles).</summary>
    public uint StyleNumber;
    /// <summary>Maps that repeat beyond their edges.</summary>
    public readonly HashSet<int> Repeats = [];
    /// <summary>Where the street's lamps and fires stand, and how strong each is.</summary>
    public readonly List<Vector4> Lights = [];
    /// <summary>Where fires burn, and how tall.</summary>
    public readonly List<Vector4> Burning = [];
    /// <summary>Feet and legs on the street, and how wide each is: the ground is darkest right under them, which shadow maps and corner shading are too coarse for.</summary>
    public readonly List<Vector4> Feet = [];

    sealed record Painted3(Raw Mesh, uint[] What);

    /// <param name="cast">Which of the extra figures in places.json stand there too: a view may want an enemy where another wants an empty street.</param>
    /// <param name="without">Shapes that are left out: the player's own body in the first person.</param>
    public static Scene Street(string folder, string maps, StyleKind kind, string cast = "", string[]? without = null) => new(folder, maps, kind, cast, without ?? []);

    Scene(string folder, string maps, StyleKind kind, string cast, string[] without)
    {
        (_maps, StyleNumber) = (maps, (uint)Array.IndexOf(StyleTime.Styles, kind.Base));
        (SunMap, Split, ShadowFar, ShadowLevels, ShadowLift) = (2048, 18, 80, 1, 2);
        using var places = JsonDocument.Parse(File.ReadAllText($"{folder}/places.json"));
        uint Tiles(string what, bool colour)
        {
            uint first = 0;
            for (int i = 0; i < 12; i++) { uint m = Map(kind.Pick(maps, $"{what}_{i:00}"), colour); Repeats.Add((int)m); if (i == 0) first = m; }
            return first;
        }
        uint wide = Map("style/wide", false);
        Repeats.Add((int)wide);
        uint town = Material(Town, Vector4.One, Tiles("colour", true), Tiles("shape", false), 0, wide);
        var materials = new Dictionary<string, uint>();
        bool Has(string map) => File.Exists($"{maps}/{map}.bc7");
        uint Painted_(string name) => materials.TryGetValue(name, out uint m) ? m : materials[name] = Material(Body, Vector4.One, Map(kind.Pick(maps, name), true), Has($"style/{name}_lean") ? Map($"style/{name}_lean", false) : None, 0, Has(kind.Pick(maps, name + "_metal")) ? Map(kind.Pick(maps, name + "_metal"), false) : None);
        uint Card(string name) => materials.TryGetValue("card:" + name, out uint m) ? m : materials["card:" + name] = Material(Leaves, Vector4.One, Map($"style/{name}", true), None, 0, None);

        string first = kind.Shapes + ".";
        var others = kind.Shapes == "" ? [] : places.RootElement.EnumerateArray().Select(p => p[1].GetString()!).Where(m => m.StartsWith(first)).Select(m => m[first.Length..]).ToHashSet();       // what the variant builds itself
        foreach (var file in places.RootElement.EnumerateArray().GroupBy(p => p[0].GetString()!))
        {
            var kept = file.Where(p => (p.GetArrayLength() < 10 ? !without.Contains(p[1].GetString()) : p[9].GetString() == cast) && Stands(p[1].GetString()!, p[8].GetString()!) && (Name(p) is not { } who || Has(kind.Pick(maps, who == "sword" ? "hero" : who)))).ToArray();
            var wanted = kept.Select(p => p[1].GetString()!).ToHashSet();
            var tags = kept.GroupBy(p => p[1].GetString()!).ToDictionary(g => g.Key, g => g.First()[8].GetString()!);
            var read = ReadStreet($"{folder}/{file.Key}.bytes", wanted);
            var meshes = read.ToDictionary(m => m.Key, m => m.Value.Select(l => AddStreet(tags[m.Key].Contains(':') ? BothSides(l, tags[m.Key].StartsWith("body")) : l)).ToArray());
            foreach (var p in kept)
            {
                string mesh = p[1].GetString()!, tag = p[8].GetString()!;
                float F(int i) => p[i].GetSingle();
                var pose = Pose.Yaw(F(6), new(F(3), F(4), F(5))).Scaled(F(7));
                uint paint = tag.StartsWith("body:") ? Painted_(tag[5..]) : tag.StartsWith("card:") ? Card(tag[5..]) : town;
                if (mesh == "sack") Sack = (meshes[mesh][0], paint);
                int before = Objects.Count;
                if (mesh == "ground") Place(meshes[mesh][0], paint, pose, None, 0); else PlaceLevels(meshes[mesh], paint, pose, 0);
                if (tag == "lamp") Lights.Add(new(pose.Move(new(0, 3.4f, 0)), 1));
                if (tag == "fire") { Lights.Add(new(pose.Move(new(0, 1.45f, 0)), 1.5f)); Burning.Add(new(pose.Move(new(0, 0.98f, 0)), 0.85f)); }
                if (tag == "fire" || tag.StartsWith("body:") && tag != "body:sword") Stand(read[mesh][0].Mesh.At, pose);
                if (mesh is "lamp" or "lantern" or "stall_lantern") for (int i = before; i < Objects.Count; i++) NoRays.Add(i);         // their light stands inside them
                if (mesh == "stall_lantern") Lights.Add(new(pose.Move(new(0, -0.18f, 0)), 0.4f));
                if (mesh == "lantern") Lights.Add(new(pose.Move(new(0, 0.1f, -0.55f)), 0.45f));
            }
        }
        foreach (var m in materials.Values.Select(i => Materials[(int)i])) foreach (uint i in new[] { m.Map, m.Facing, m.Extra }) if (i != None) Repeats.Add((int)i);       // pictures are read bottom up, below their first row
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);

        // grim_x stands in that style only; festive_x everywhere but there; Painted fantasy has its own houses; SET.x is a variant's own shape, in place of x
        bool Stands(string mesh, string tag)
        {
            if (mesh.Contains('.')) return kind.Shapes != "" && mesh.StartsWith(first);
            if (others.Contains(mesh)) return false;
            return StyleTime.Styles.FirstOrDefault(s => mesh.StartsWith(s + "_")) is { } own ? own == kind.Base : kind.Base == "painted" ? tag != "house" : kind.Base != "grim" || !mesh.StartsWith("festive_");
        }
        static string? Name(JsonElement p) => p[8].GetString()!.StartsWith("body:") ? p[8].GetString()![5..] : null;
    }


    // the lowest corners of a figure, gathered into one spot for each foot
    void Stand(Vector3[] corners, Pose pose)
    {
        List<Vector4> feet = [];
        float low = corners.Min(c => c.Y);
        foreach (var at in corners)
        {
            if (at.Y > low + 0.1f) continue;
            var p = pose.Move(at);
            int i = feet.FindIndex(f => Vector2.DistanceSquared(new(f.X / f.W, f.Z / f.W), new(p.X, p.Z)) < 0.17f * 0.17f);
            if (i < 0) feet.Add(new(p, 1)); else feet[i] += new Vector4(p, 1);
        }
        int most = feet.Count == 0 ? 0 : (int)feet.Max(f => f.W);
        foreach (var f in feet) if (f.W > most * 0.12f) Feet.Add(new(f.X / f.W, pose.Move(Vector3.Zero).Y, f.Z / f.W, 0.17f));
    }

    /// <summary>The street's own tied sack, for what falls there.</summary>
    public (Shape shape, uint material)? Sack { get; private set; }

    Shape AddStreet(Painted3 m) { What.AddRange(m.What); return Add(m.Mesh); }

    // leaves and thin clothes are seen from behind too
    static Painted3 BothSides(Painted3 m, bool turnNormals)
    {
        var (at, normal, uv, tris) = m.Mesh;
        int n = at.Length;
        var back = new int[tris.Length];
        for (int i = 0; i < tris.Length; i += 3) (back[i], back[i + 1], back[i + 2]) = (tris[i] + n, tris[i + 2] + n, tris[i + 1] + n);
        return new(new([.. at, .. at], turnNormals ? [.. normal, .. normal.Select(v => -v)] : [.. normal, .. normal], [.. uv, .. uv], [.. tris, .. back]), [.. m.What, .. m.What]);
    }

    static Dictionary<string, Painted3[]> ReadStreet(string path, HashSet<string> wanted)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (new string(r.ReadChars(4)) != "STRT") throw new InvalidDataException("Not a street kit: " + path);
        var all = new Dictionary<string, Painted3[]>();
        T[] Many<T>(int n) where T : unmanaged { var a = new T[n]; r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(a.AsSpan())); return a; }
        for (int k = r.ReadInt32(); k > 0; k--)
        {
            string name = Text(r);
            var levels = new Painted3[r.ReadInt32()];
            for (int l = 0; l < levels.Length; l++)
            {
                int n = r.ReadInt32(), t = r.ReadInt32();
                r.ReadByte();
                if (!wanted.Contains(name)) { r.BaseStream.Seek(n * 36L + t * 4L, SeekOrigin.Current); continue; }
                var (at, normal, uv, what) = (Many<Vector3>(n), Many<Vector3>(n), Many<Vector2>(n), Many<uint>(n));
                levels[l] = new(new(at, normal, uv, Many<int>(t)), what);
            }
            if (wanted.Contains(name)) all[name] = levels;
        }
        return all;
    }
}
