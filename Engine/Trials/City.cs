using System.Numerics;
using System.Text.Json;

namespace Sapien.Engine;

/// <summary>
/// The planned city (GfxCity.BuildPlan on the graphics branch), built the same way from the same files: ground, water and 2,523 stand-in
/// buildings of carved wall pieces with their levels of detail. The players are added by <see cref="Characters"/>.
/// </summary>
sealed partial class Scene
{
    const float CityBay = 7.36f;
    /// <summary>x, y and z of every street lamp.</summary>
    public float[] StreetLamps = [];

    /// <param name="folder">kit.bytes, city_plan.json and city_ground.bytes.</param>
    /// <param name="trees">Packs with nature/ in them (tools/trees.py): a tree beside every few street lamps.</param>
    public static Scene City(string folder, string maps, string? trees = null) => new(folder, maps, trees, true);

    Scene(string folder, string maps, string? trees, bool _)
    {
        _maps = maps;
        (SunMap, Split, ShadowFar, ShadowLevels, ShadowLift) = (StreetCrowd.ShadowMap, StreetCrowd.ShadowSplit, StreetCrowd.ShadowFar, 2, 2);
        SunReach = 1600;
        var pieces = ReadKit($"{folder}/kit.bytes");
        // NaveBuilder.TuckEnds
        foreach (var (name, levels) in pieces)
            if (name.StartsWith("I_aisle"))
                foreach (var m in levels)
                    for (int i = 0; i < m.At.Length; i++)
                        if (m.At[i].Y > 0.35f && (m.At[i].X < -0.001f || m.At[i].X > CityBay + 0.001f)) m.At[i].Z += 0.05f;
        using var plan = JsonDocument.Parse(File.ReadAllText($"{folder}/city_plan.json"));
        BuildCity(plan.RootElement, pieces);
        Ground($"{folder}/city_ground.bytes");
        var water = Add(Flat([new(-2000, 0, -2000), new(-2000, 0, 2000), new(2000, 0, 2000), new(2000, 0, -2000)]));
        Place(water, Material(Plain, Srgb(0.05f, 0.08f, 0.09f), None, None, 0.92f, None), Pose.Still, None, 0);
        StreetLamps = plan.RootElement.GetProperty("lamps").EnumerateArray().SelectMany(l => new[] { l.GetProperty("x").GetSingle(), l.GetProperty("y").GetSingle(), l.GetProperty("z").GetSingle() }).ToArray();
        if (trees != null) Trees(trees);
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);
    }

    void Trees(string packs)
    {
        const int Most = 150;
        var kinds = Directory.GetFiles($"{packs}/nature", "*.pack").Order(StringComparer.Ordinal).Select(f => new Core.Model(Core.Pack.Open(f, out string? why) ?? throw new InvalidDataException($"{f}: {why}"))).ToArray();
        int step = Math.Max(StreetLamps.Length / 3 / Most, 1);
        for (int i = 0; i * step * 3 < StreetLamps.Length; i++)
        {
            int l = i * step * 3;
            PutModel(kinds[i % kinds.Length], packs, Pose.Yaw(i * 137.5f, new(StreetLamps[l] + 2, StreetLamps[l + 1] - 4, StreetLamps[l + 2] + 2)).Scaled(0.75f));
        }
        if (Colours.Count > 0) Colours.AddRange(new uint[Vertices.Count - Colours.Count]);
    }

    // ---- the city: GfxCity.Building and BuildPlan

    static readonly (string mesh, float height) Tri = ("I_tri", 3.32f), Clr = ("I_clr", 5.88f), Wall = ("I_aisle7_K4", 12.28f);
    static readonly ((string mesh, float height)[] storeys, float roof)[] Kinds =
        [([Wall], 5), ([Wall, Tri], 6), ([Wall, Clr], 8), ([Wall, Wall, Tri], 7), ([Wall, Wall, Wall, Clr], 16)];
    static readonly string[] Cards = ["I_aisle7_K4", "I_tri", "I_clr", "I_arc"];
    static readonly int[] PieceLevel = [0, 1, 3];

    sealed class Buffer
    {
        readonly List<Vector3> _at = [], _normal = [];
        readonly List<Vector2> _uv = [];
        readonly List<int> _tris = [];
        public Vector3 From;

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0 = 0, float v0 = 0, float u1 = 0, float v1 = 0)
        {
            int n = _at.Count;
            _at.AddRange([a + From, b + From, c + From, d + From]);
            _uv.AddRange([new(u0, 1 - v0), new(u0, 1 - v1), new(u1, 1 - v1), new(u1, 1 - v0)]);
            var face = Vector3.Normalize(Vector3.Cross(c - a, d - b));
            _normal.AddRange([face, face, face, face]);
            _tris.AddRange([n, n + 1, n + 2, n, n + 2, n + 3]);
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int n = _at.Count;
            _at.AddRange([a + From, b + From, c + From]);
            _uv.AddRange([default, default, default]);
            var face = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            _normal.AddRange([face, face, face]);
            _tris.AddRange([n, n + 1, n + 2]);
        }

        public bool Empty => _tris.Count == 0;
        public Raw Made => new(_at.ToArray(), _normal.ToArray(), _uv.ToArray(), _tris.ToArray());
    }

    static Raw Flat(Vector3[] p)
    {
        var b = new Buffer();
        b.Quad(p[0], p[1], p[2], p[3]);
        return b.Made;
    }

    static IEnumerable<(Vector3 corner, Vector3 along, float yaw, int bays)> Walls(int w, int d)
    {
        float x = w * CityBay / 2, z = d * CityBay / 2;
        yield return (new(-x, 0, -z), Vector3.UnitX, 0, w);
        yield return (new(x, 0, -z), Vector3.UnitZ, -90, d);
        yield return (new(x, 0, z), -Vector3.UnitX, 180, w);
        yield return (new(-x, 0, z), -Vector3.UnitZ, 90, d);
    }

    static void Roof(Buffer b, float x, float z, float y, float rise)
    {
        if (x >= z)
        {
            Vector3 p = new(-x + z * 0.4f, y + rise, 0), q = new(x - z * 0.4f, y + rise, 0);
            b.Quad(new(-x, y, -z), p, q, new(x, y, -z));
            b.Quad(new(x, y, z), q, p, new(-x, y, z));
            b.Triangle(new(x, y, -z), q, new(x, y, z));
            b.Triangle(new(-x, y, z), p, new(-x, y, -z));
        }
        else
        {
            Vector3 p = new(0, y + rise, -z + x * 0.4f), q = new(0, y + rise, z - x * 0.4f);
            b.Quad(new(x, y, -z), p, q, new(x, y, z));
            b.Quad(new(-x, y, z), q, p, new(-x, y, -z));
            b.Triangle(new(-x, y, -z), p, new(x, y, -z));
            b.Triangle(new(x, y, z), q, new(-x, y, z));
        }
    }

    static void Box(Buffer b, float x, float z, float top)
    {
        b.Quad(new(-x, 0, -z), new(-x, top, -z), new(x, top, -z), new(x, 0, -z));
        b.Quad(new(x, 0, -z), new(x, top, -z), new(x, top, z), new(x, 0, z));
        b.Quad(new(x, 0, z), new(x, top, z), new(-x, top, z), new(-x, 0, z));
        b.Quad(new(-x, 0, z), new(-x, top, z), new(-x, top, -z), new(-x, 0, -z));
    }

    sealed record Building(List<(Shape shape, uint material, Pose pose, uint levels)> Parts, Vector3 Centre, float Size);

    void BuildCity(JsonElement plan, Dictionary<string, Raw[]> pieces)
    {
        var shapes = new Dictionary<(string, int), Shape>();
        foreach (var (mesh, _) in new[] { Wall, Tri, Clr })
            foreach (int l in PieceLevel) shapes[(mesh, l)] = Add(pieces[mesh][l]);
        var stone = new[] { Wall, Tri, Clr }.ToDictionary(p => p.mesh, p =>
            Material(Carved, Vector4.One, Map($"city/{p.mesh}_c", true), Map($"city/{p.mesh}_o", false), 0.2f, None));
        uint roof = Material(Plain, Srgb(0.16f, 0.19f, 0.23f), None, None, 0.3f, None), dark = Material(Bare, Srgb(0.02f, 0.022f, 0.03f), None, None, 0, None);
        uint far = Material(Clothed, Vector4.One, Map("city/far_c", true), Map("city/far_n", false), 0.2f, None);
        var made = new Dictionary<(int, int, int, int), Building>();

        Building Make(int kind, int w, int d, int street)
        {
            var parts = new List<(Shape, uint, Pose, uint)>();
            var k = Kinds[kind];
            var from = new Vector3(w * CityBay / 2, 0, d * CityBay / 2);
            Buffer flat = new() { From = from }, back = new() { From = from };
            float top = k.storeys.Sum(s => s.height), hx = w * CityBay / 2, hz = d * CityBay / 2;
            int side = 0;
            foreach (var (corner, along, yaw, bays) in Walls(w, d))
            {
                bool carved = (street & 1 << side++) != 0;
                for (int b = 0; b < bays; b++)
                {
                    float y = 0;
                    foreach (var (mesh, height) in k.storeys)
                    {
                        var at = corner + along * (b * CityBay) + Vector3.UnitY * y;
                        if (carved) for (int l = 0; l < PieceLevel.Length; l++) parts.Add((shapes[(mesh, PieceLevel[l])], stone[mesh], Pose.Yaw(yaw, at + from), 1u << l));
                        float card = Array.IndexOf(Cards, mesh) * 0.25f + 0.002f;
                        Vector3 next = along * CityBay, up = Vector3.UnitY * height;
                        foreach (var into in carved ? new[] { flat } : [flat, back]) into.Quad(at, at + up, at + up + next, at + next, card, 0.002f, card + 0.246f, 0.998f);
                        y += height;
                    }
                }
            }
            Buffer core = new() { From = from }, cap = new() { From = from };
            Box(core, hx - 0.75f, hz - 0.75f, top);
            Roof(cap, hx + 0.3f, hz + 0.3f, top - 0.05f, k.roof);
            parts.Add((Add(core.Made), dark, Pose.Still, 7));
            parts.Add((Add(cap.Made), roof, Pose.Still, 15));
            if (street != 15) parts.Add((Add(back.Made), far, Pose.Still, 7));
            parts.Add((Add(flat.Made), far, Pose.Still, 8));
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (var (s, _, p, _) in parts)
                for (int i = 0; i < 8; i++)
                {
                    var c = p.Move(new((i & 1) == 0 ? s.Lo.X : s.Hi.X, (i & 2) == 0 ? s.Lo.Y : s.Hi.Y, (i & 4) == 0 ? s.Lo.Z : s.Hi.Z));
                    lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
                }
            var size = hi - lo;
            return new(parts, (lo + hi) / 2, MathF.Max(size.X, MathF.Max(size.Y, size.Z)));
        }

        foreach (var h in plan.GetProperty("houses").EnumerateArray())
        {
            float F(string n) => h.GetProperty(n).GetSingle();
            int I(string n) => h.GetProperty(n).GetInt32();
            var key = (I("kind"), I("across"), I("deep"), I("street"));
            if (!made.TryGetValue(key, out var b)) b = made[key] = Make(key.Item1, key.Item2, key.Item3, key.Item4);
            float a = F("facing") * MathF.PI / 180, tall = Kinds[key.Item1].storeys.Sum(s => s.height);
            Vector3 ahead = new(-MathF.Cos(a), 0, -MathF.Sin(a)), right = new(ahead.Z, 0, -ahead.X);
            Vector3 stretch = new(F("w") / (key.Item2 * CityBay), F("tall") / tall, F("d") / (key.Item3 * CityBay));
            Pose turn = new(right * stretch.X, Vector3.UnitY * stretch.Y, ahead * stretch.Z, Vector3.Zero);
            turn = turn with { At = new Vector3(F("x"), F("y"), F("z")) - turn.Turn(new(key.Item2 * CityBay / 2, 0, key.Item3 * CityBay / 2)) };
            Groups.Add(new() { Centre = turn.Move(b.Centre), Size = b.Size * MathF.Max(stretch.X, MathF.Max(stretch.Y, stretch.Z)), Cuts = new(0.9f, 0.42f, 0.2f, 0.006f) });
            foreach (var (shape, material, pose, levels) in b.Parts) Place(shape, material, turn.Then(pose), (uint)Groups.Count - 1, levels, material == dark ? NoShadow : 0);
        }
            }

    void Ground(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        int w = r.ReadInt32(), d = r.ReadInt32();
        float x0 = r.ReadSingle(), z0 = r.ReadSingle(), cell = r.ReadSingle();
        var h = new float[w * d];
        for (int i = 0; i < h.Length; i++) h[i] = r.ReadSingle();
        float H(int x, int z) => h[Math.Clamp(z, 0, d - 1) * w + Math.Clamp(x, 0, w - 1)];
        uint cobbles = Material(Plain, Srgb(0.27f, 0.26f, 0.25f), None, None, 0.55f, None);
        const int Tiles = 8;
        for (int t = 0; t < Tiles * Tiles; t++)
        {
            int xa = (w - 1) * (t % Tiles) / Tiles, xb = (w - 1) * (t % Tiles + 1) / Tiles, za = (d - 1) * (t / Tiles) / Tiles, zb = (d - 1) * (t / Tiles + 1) / Tiles, row = xb - xa + 1;
            var at = new List<Vector3>(); var normal = new List<Vector3>(); var tris = new List<int>();
            for (int z = za; z <= zb; z++)
                for (int x = xa; x <= xb; x++)
                {
                    at.Add(new(x0 + x * cell, H(x, z), z0 + z * cell));
                    normal.Add(Vector3.Normalize(new(H(x - 1, z) - H(x + 1, z), 2 * cell, H(x, z - 1) - H(x, z + 1))));
                    if (x == xb || z == zb) continue;
                    int n = at.Count - 1;
                    tris.AddRange([n, n + row, n + row + 1, n, n + row + 1, n + 1]);
                }
            Place(Add(new(at.ToArray(), normal.ToArray(), new Vector2[at.Count], tris.ToArray())), cobbles, Pose.Still, None, 0);
        }
    }
}
