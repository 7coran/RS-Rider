using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Sapien.Engine;

[StructLayout(LayoutKind.Sequential)] struct Bounds { public Vector4 Sphere; public uint Group, Levels; }
[StructLayout(LayoutKind.Sequential)] struct Group { public Vector3 Centre; public float Size; public Vector4 Cuts; public Vector4 More = new(float.MaxValue); public uint InSun0 = 0xffffffff, InSun1 = 0xffffffff; public Group() { } }
[StructLayout(LayoutKind.Sequential)] struct Material { public Vector4 Colour; public uint Kind, Map, Facing, Extra; public float Smoothness; public uint Pad0, Pad1, Pad2, GlowMap, Pad3, Pad4, Pad5; }
[StructLayout(LayoutKind.Sequential)] struct Placed { public Vector4 X, Y, Z; public uint Clusters, ClusterCount, Triangles, TriangleCount, Material, Bones, Flags, Body; }
[StructLayout(LayoutKind.Sequential)] struct Row3 { public Vector4 X, Y, Z; }
[StructLayout(LayoutKind.Sequential)] struct Lamp { public Vector3 At; public float Range; public Vector3 Colour; public float Closest; }

/// <summary>Two clips, each between two frames, and how far the first has faded in: poses.comp. The last line only for people.comp: a third clip for the upper body.</summary>
[StructLayout(LayoutKind.Sequential)] struct Moving { public uint A, B; public float T; public uint C, D; public float U, Fade; public uint Bones; public Vector4 X, Y, Z, Sphere; public uint Flags, Pad0, Pad1, Pad2; public uint E, G; public float V; public uint Over; }
sealed record PoseData(float[] Frames, Vector3[] Rest);

sealed record Shape(uint Clusters, uint ClusterCount, uint Triangles, uint TriangleCount, Vector3 Centre, float Radius, Vector3 Lo, Vector3 Hi);
sealed record Raw(Vector3[] At, Vector3[] Normal, Vector2[] Uv, int[] Tris);

/// <summary>A place and a way to turn and stretch, as the three rows the card uses.</summary>
readonly record struct Pose(Vector3 Right, Vector3 Up, Vector3 Ahead, Vector3 At)
{
    public static readonly Pose Still = new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
    public Vector3 Turn(Vector3 d) => Right * d.X + Up * d.Y + Ahead * d.Z;
    public Vector3 Move(Vector3 p) => Turn(p) + At;
    public Pose Then(Pose inner) => new(Turn(inner.Right), Turn(inner.Up), Turn(inner.Ahead), Move(inner.At));
    public float Widest => MathF.Max(Right.Length(), MathF.Max(Up.Length(), Ahead.Length())) * Leans;
    /// <summary>1 while its three sides stand square to each other; else how much wider than its longest side it may stretch something.</summary>
    public float Leans { get { float c = MathF.Abs(Vector3.Dot(Right, Up)) + MathF.Abs(Vector3.Dot(Right, Ahead)) + MathF.Abs(Vector3.Dot(Up, Ahead)), l = MathF.Max(Right.LengthSquared(), MathF.Max(Up.LengthSquared(), Ahead.LengthSquared())); return c < 1e-3f * l ? 1 : MathF.Sqrt(1 + c / l); } }
    /// <summary>Turned over as in a mirror: its triangles run the other way round.</summary>
    public bool Mirrored => Vector3.Dot(Vector3.Cross(Right, Up), Ahead) < 0;

    public static Pose Turned(Quaternion q, Vector3 at) => new(Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q), at);
    public Pose Scaled(float s) => new(Right * s, Up * s, Ahead * s, At);

    /// <summary>Unity's Quaternion.Euler(0, degrees, 0).</summary>
    public static Pose Yaw(float degrees, Vector3 at)
    {
        float a = degrees * MathF.PI / 180, c = MathF.Cos(a), s = MathF.Sin(a);
        return new(new(c, 0, -s), Vector3.UnitY, new(s, 0, c), at);
    }
}

/// <summary>
/// The cathedral nave Unity was measured on (NaveBuilder and NaveTrial), built from the same files: twelve bays of 24 pieces with their
/// levels of detail and baked light, two end walls, 24 lamps. Things that stand still are first in every list; what moves
/// (<see cref="Characters"/>, the player's own hands) comes after <see cref="Still"/> and is sent again each frame.
/// </summary>
sealed partial class Scene
{
    public const int Bays = 12;
    public const uint None = uint.MaxValue, NoShadow = 1, OnlyShadow = 2, OwnView = 4, Holes = 8, Mirrored = 16, Leans = 32, Sways = 64, Stirs = 128, Stays = 256, Lawn = 512;
    /// <summary>The part of an object's flags that says which of two faces in the same place is seen (ToClip in common.glsl), for things that do not always get the same place in the lists.</summary>
    public static uint Turn(int item, int part, int place) => (uint)((item * 7L + part * 3L + place) % 63 + 1) << 26;
    public const uint Plain = 0, Stone = 1, Polished = 2, Clothed = 3, Bare = 4, Carved = 5, Painted = 6;

    public readonly List<Vertex> Vertices = [];
    public readonly List<uint> Skins = [];                 // two a vertex: four bones, four weights
    public readonly List<Cluster> ClusterList = [];
    public readonly List<uint> ClusterVertices = [], LocalTriangles = [], Triangles = [];
    public readonly List<Bounds> BoundsList = [];
    int _corners;
    /// <summary>How many corners the shapes here have, also after <see cref="Loaded"/>.</summary>
    public int Corners => Math.Max(_corners, Vertices.Count);
    /// <summary>The renderer stands and every shape and movement lies on the card: the half gigabyte they take here goes back. No shape can be added after this.</summary>
    public void Loaded()
    {
        _corners = Vertices.Count; Give(Vertices); Give(Skins); Give(Colours); Give(ClusterVertices); Give(LocalTriangles); Give(Triangles); if (People != null) Give(People.Frames);
        static void Give<T>(List<T> list) { list.Clear(); list.TrimExcess(); }
    }
    public readonly List<Placed> Objects = [];
    public readonly List<Group> Groups = [];
    public readonly List<Material> Materials = [];
    public readonly List<(string file, bool colour)> Maps = [];
    public readonly List<Lamp> Lamps = [];
    /// <summary>A level's own, of which each frame takes the ones that matter.</summary>
    public LevelLamps? LevelLamps;
    /// <summary>For a level under the ground, which has no sun: the light everywhere, and what is seen where nothing stands. Linear.</summary>
    public (Vector3 Everywhere, Vector3 Nothing)? Below;
    public static readonly (Vector3, Vector3) Underground = (new(0.035f, 0.04f, 0.05f), new(0.002f, 0.002f, 0.003f));
    /// <summary>A faint light from one side below ground, so that steps and corners can be told apart where no lamp reaches.</summary>
    public static readonly Vector3 Glimmer = new(0.05f, 0.058f, 0.075f);
    /// <summary>What moves: rows of bones, written by the processor each frame.</summary>
    public Row3[] Bones = [];
    /// <summary>A level that comes and goes round the camera, beside what the lists above hold for good.</summary>
    public Stream? Stream;
    /// <summary>Characters whose bones the card works out itself (poses.comp): every frame of every clip, and what each body does now.</summary>
    public PoseData? Poses;
    public Moving[] Moving = [];
    /// <summary>With <see cref="Moving"/>: from here on the bones are written by the processor all the same (the player's own hands).</summary>
    public int OwnBones = int.MaxValue;
    public uint SunMap = 2048, ShadowLevels = 3;
    /// <summary>The light and the air this place has: Light/Fine.cs.</summary>
    public Mood Mood = new();
    public float Split = 20, ShadowFar = 80;
    /// <summary>How far kept sun maps reach, metres; 0 for a scene that ends within ShadowFar.</summary>
    public float SunReach;
    /// <summary>How many of a sun map's texels a surface is lifted before it asks for its shadow: keeps wide low-sun ground and roofs free of stripes.</summary>
    public float ShadowLift;
    /// <summary>The first vertex with bones; the ones after it all have them.</summary>
    public int Skinned;
    /// <summary>How many objects and groups never move.</summary>
    public int Still, StillGroups;
    /// <summary>Objects that rays of light pass through: a lantern round its own light.</summary>
    public readonly HashSet<int> NoRays = [];
    /// <summary>Bodies the card stands up by itself from <see cref="Moving"/>: their first object and group, and how many objects each has.</summary>
    public int FirstBody, FirstBodyGroup, BodyObjects;
    /// <summary>The first so many bodies have <see cref="BodyObjects"/> each, because they change clothes; everybody after them only <see cref="PlainObjects"/>.</summary>
    public int FullBodies, PlainObjects;
    public int BodyRoom(int who) => who < FullBodies ? BodyObjects : PlainObjects;
    /// <summary>The first object of a body; that of nobody, one after the last, is where they all end.</summary>
    public int BodyAt(int who) => FirstBody + Math.Min(who, FullBodies) * BodyObjects + Math.Max(who - FullBodies, 0) * PlainObjects;
    /// <summary>Which big kinds of surface it has, for the programs that colour pixels: 16 the style street, 32 finished buildings, 64 things from the bake,
    /// 128 the player's own hands, 256 the nave's stone, 512 pieces with carved maps, times 4096 which style the street has, times 65536 which look is on trial. A level loaded round the camera may bring any, and people change clothes.</summary>
    public uint Surfaces
    {
        get
        {
            uint kinds = Stream != null ? 32u | 64 | 128 | 256 | 512 : People != null ? 64u : 0;
            if (What.Count > 0) kinds |= StyleNumber << 12;
            kinds |= Look << 16;
            foreach (var m in Materials) kinds |= m.Kind is 7 or 8 ? 32u : m.Kind is 1 or 2 ? 256u : m.Kind == 5 ? 512u : m.Kind >= 64 ? 16u : m.Kind >= 16 ? 64u : 0;
            foreach (var o in Objects) if ((o.Flags & OwnView) != 0) return kinds | 128;
            return kinds;
        }
    }
    public readonly float Bay;
    public float Length => Bays * Bay;

    readonly string _maps;
    public string MapFolder => _maps;

    /// <param name="maps">Folder of packed maps (tools/bake_maps.py).</param>
    public Scene(string kit, string maps)
    {
        _maps = maps;
        var pieces = ReadKit($"{kit}/kit.bytes").ToDictionary(p => p.Key, p => p.Value.Select(Add).ToArray());
        using var layout = JsonDocument.Parse(File.ReadAllText($"{kit}/layout.json"));
        var root = layout.RootElement;
        Bay = root.GetProperty("bay").GetSingle();
        float width = root.GetProperty("width").GetSingle(), height = root.GetProperty("height").GetSingle();
        var stones = new Dictionary<string, uint>();
        for (int b = 0; b < Bays; b++)
            foreach (var p in root.GetProperty("pieces").EnumerateArray())
            {
                string mesh = p.GetProperty("mesh").GetString()!, side = p.GetProperty("side").GetString()!, key = $"{mesh}_{side}";
                if (p.GetProperty("mirror").GetBoolean()) throw new NotSupportedException("Mirrored pieces are not in this kit");
                if (!stones.TryGetValue(key, out uint stone))
                    stones[key] = stone = Material(mesh == "shaft" ? Polished : Stone, Vector4.One, Map($"{mesh}_c", true), Map($"{mesh}_o", false), 0, Map($"{key}_l", false));
                // for the finer lighting: which pieces let the sun through, and the floor's sheen
                if (mesh.StartsWith("glass")) Materials[(int)stone] = Materials[(int)stone] with { Pad0 = 1 };
                if (mesh == "floor") Materials[(int)stone] = Materials[(int)stone] with { Smoothness = 0.7f };
                if (mesh == "floor") (Mood.FogThick, Mood.SureSun) = (0.0018f, true);       // dust hangs in a hall
                var at = p.GetProperty("pos");
                var levels = pieces[mesh];
                PlaceLevels(levels, stone, Pose.Yaw(p.GetProperty("yaw").GetSingle(), new(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle() + b * Bay)), mesh.StartsWith("glass") ? NoShadow : 0);
            }
        uint wall = Material(Plain, Srgb(0.55f, 0.51f, 0.44f), None, None, 0.15f, None);
        var box = Add(Box(new(width * 2, height, 0.4f)));
        foreach (float z in new[] { -0.2f, Length + 0.2f }) Place(box, wall, Pose.Still with { At = new(0, height / 2, z) }, None, 0);
        for (int i = 0; i < Bays * 2; i++)
        {
            var c = Srgb(1, 0.72f, 0.42f) * 6;
            Lamps.Add(new() { At = new(i % 2 == 0 ? -4.6f : 4.6f, 3.2f, (i / 2 + 0.1f) * Bay), Range = 8, Colour = new(c.X, c.Y, c.Z) });
        }
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);
    }

    // a piece as Unity's LODGroup has it: its size is the longest side of the box round all levels
    void PlaceLevels(Shape[] levels, uint material, Pose p, uint flags)
    {
        float[] cuts = [0.55f, 0.22f, 0.09f, 0.004f];
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var s in levels)
            for (int i = 0; i < 8; i++)
            {
                var c = p.Move(new((i & 1) == 0 ? s.Lo.X : s.Hi.X, (i & 2) == 0 ? s.Lo.Y : s.Hi.Y, (i & 4) == 0 ? s.Lo.Z : s.Hi.Z));
                lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
            }
        float Cut(int l) => l >= levels.Length ? float.MaxValue : l == levels.Length - 1 ? cuts[^1] : cuts[l];
        var size = hi - lo;
        Groups.Add(new() { Centre = (lo + hi) / 2, Size = MathF.Max(size.X, MathF.Max(size.Y, size.Z)), Cuts = new(Cut(0), Cut(1), Cut(2), Cut(3)) });
        for (int l = 0; l < levels.Length; l++) Place(levels[l], material, p, (uint)Groups.Count - 1, 1u << l, flags);
    }

    // ---- shapes

    public static Vector4 Srgb(float r, float g, float b)
    {
        static float L(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        return new(L(r), L(g), L(b), 1);
    }

    /// <summary>Short grass and small stones near the camera. It has a place among the objects like everything a pixel can show, but nothing that picks objects ever finds it: its size is 0.</summary>
    public Grass? Grass { get; private set; }
    /// <summary>After everything that counts its own objects, before the stream, whose things lie behind all of ours: the first to come would take the grass's place, and its pixels would read a cluster that isn't there.</summary>
    public void Sow(Grass grass)
    {
        if (Stream != null) throw new InvalidOperationException("Grass is sown before the stream opens");
        uint material = Material(27, Vector4.One, None, None, 0.15f, None); grass.Object = (uint)Objects.Count; Grass = grass;        // 27: K_GROUND
        BoundsList.Add(new() { Group = None }); Objects.Add(new() { X = Vector4.UnitX, Y = Vector4.UnitY, Z = Vector4.UnitZ, Material = material, Bones = None, Flags = Lawn | NoShadow, Body = None });
    }

    static uint Pack(Vector3 n)
    {
        n /= MathF.Max(MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z), 1e-12f);
        float x = n.X, y = n.Y;
        if (n.Z < 0) (x, y) = ((1 - MathF.Abs(n.Y)) * (n.X >= 0 ? 1 : -1), (1 - MathF.Abs(n.X)) * (n.Y >= 0 ? 1 : -1));
        static uint S(float v) => (ushort)(short)MathF.Round(Math.Clamp(v, -1, 1) * 32767);
        return S(x) | S(y) << 16;
    }

    public Shape Add(Raw m)
    {
        uint vertex = (uint)Vertices.Count, corner = (uint)ClusterVertices.Count, triangle = (uint)LocalTriangles.Count, cluster = (uint)ClusterList.Count;
        var (clusters, corners, local, order) = Sapien.Engine.Clusters.Cut(m.At, m.Tris);
        for (int i = 0; i < m.At.Length; i++) Vertices.Add(new() { At = m.At[i], Normal = Pack(m.Normal[i]), Uv = m.Uv[i] });
        foreach (var c in clusters) ClusterList.Add(c with { Vertices = c.Vertices + corner, Triangles = c.Triangles + triangle });
        foreach (int v in corners) ClusterVertices.Add((uint)v + vertex);
        LocalTriangles.AddRange(local);
        foreach (int v in order) Triangles.Add((uint)v + vertex);
        Vector3 lo = m.At[0], hi = lo;
        foreach (var p in m.At) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        float r = 0;
        foreach (var p in m.At) r = MathF.Max(r, (p - (lo + hi) / 2).Length());
        return new(cluster, (uint)clusters.Count, triangle, (uint)local.Count, (lo + hi) / 2, r * 1.0001f + 1e-4f, lo, hi);
    }

    public bool Has(string map) => File.Exists($"{_maps}/{map}.bc7");

    public uint Map(string name, bool colour, string ending = ".bc7")
    {
        string file = $"{_maps}/{name}{ending}";
        int i = Maps.FindIndex(m => m.file == file);
        if (i < 0) { i = Maps.Count; Maps.Add((file, colour)); }
        return (uint)i;
    }

    /// <summary>Set by the renderer: what the card has by now can no longer grow.</summary>
    public bool Sent;

    public uint Material(uint kind, Vector4 colour, uint map, uint facing, float smoothness, uint extra)
    {
        if (Sent) throw new InvalidOperationException("Materials have to be made before the renderer");
        Materials.Add(new() { Kind = kind, Colour = colour, Map = map, Facing = facing, Smoothness = smoothness, Extra = extra, GlowMap = None });
        return (uint)Materials.Count - 1;
    }

    /// <summary>The three rows of a pose, as the card reads them.</summary>
    public static Row3 Rows(in Pose p) => new() { X = new(p.Right.X, p.Up.X, p.Ahead.X, p.At.X), Y = new(p.Right.Y, p.Up.Y, p.Ahead.Y, p.At.Y), Z = new(p.Right.Z, p.Up.Z, p.Ahead.Z, p.At.Z) };

    /// <summary>What the wind does with an object of this material: Sways, Stirs or nothing.</summary>
    public static uint Wind(in Material m) => (m.Pad1 & LeavesBlow) != 0 ? Sways : (m.Pad1 & PlantsBlow) != 0 ? Stirs : 0;
    /// <summary>Drawn by a pass that asks its colour map for every pixel, and from both sides: such an object carries the flag Holes.</summary>
    public static bool MayHaveHoles(in Material m) => (m.Pad1 & (Sheet | 255u << 16)) != 0;
    const uint Sheet = 512;
    /// <summary>Whether anything here may have holes: without it their passes are left out.</summary>
    public bool AnyHoles;

    public void Place(Shape s, uint material, Pose p, uint group, uint levels, uint flags = 0, uint bones = None)
    {
        BoundsList.Add(new() { Sphere = new(p.Move(s.Centre), s.Radius * p.Widest), Group = group, Levels = group == None ? levels | 1 : levels });        // without any level it is a free place: objects.comp
        var r = Rows(p);
        if (MayHaveHoles(Materials[(int)material])) (flags, AnyHoles) = (flags | Holes | Wind(Materials[(int)material]), true);
        Objects.Add(new()
        {
            X = r.X, Y = r.Y, Z = r.Z, Clusters = s.Clusters, ClusterCount = s.ClusterCount, Triangles = s.Triangles, TriangleCount = s.TriangleCount, Material = material, Bones = bones, Flags = flags, Body = None,
        });
    }

    internal static Raw Box(Vector3 size)
    {
        var at = new List<Vector3>(); var normal = new List<Vector3>(); var tris = new List<int>();
        foreach (var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            Vector3 u = MathF.Abs(n.Y) > 0 ? Vector3.UnitX : Vector3.UnitY, v = Vector3.Cross(n, u);
            int i = at.Count;
            foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) { at.Add((n + u * a + v * b) * size / 2); normal.Add(n); }
            tris.AddRange([i, i + 1, i + 2, i, i + 2, i + 3]);
        }
        return new(at.ToArray(), normal.ToArray(), new Vector2[at.Count], tris.ToArray());
    }

    // ---- files

    public static string Text(BinaryReader r) => new(r.ReadChars(r.ReadByte()));
    public static Vector3 V3(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    public static Raw ReadMesh(BinaryReader r, bool painted = false)
    {
        int n = r.ReadInt32(), t = r.ReadInt32();
        var at = new Vector3[n]; var normal = new Vector3[n]; var uv = new Vector2[n]; var tris = new int[t];
        for (int i = 0; i < n; i++) at[i] = V3(r);
        for (int i = 0; i < n; i++) normal[i] = V3(r);
        for (int i = 0; i < n; i++) uv[i] = painted ? new(r.ReadSingle(), r.ReadSingle()) : new(r.ReadSingle(), 1 - r.ReadSingle());       // pictures are stored top row first here
        for (int i = 0; i < t; i++) tris[i] = r.ReadInt32();
        // NaveBuilder.FaceOutwards: turn a mesh that shows its back to its own normals
        float outwards = 0, area = 0;
        for (int i = 0; i < t; i += 3)
        {
            var face = Vector3.Cross(at[tris[i + 1]] - at[tris[i]], at[tris[i + 2]] - at[tris[i]]);
            outwards += face.Length() * MathF.Sign(Vector3.Dot(face, normal[tris[i]] + normal[tris[i + 1]] + normal[tris[i + 2]]));
            area += face.Length();
        }
        if (outwards <= -0.5f * area) for (int i = 0; i < t; i += 3) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
        return new(at, normal, uv, tris);
    }

    static Dictionary<string, Raw[]> ReadKit(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (new string(r.ReadChars(4)) != "SKIT") throw new InvalidDataException("Not a nave kit: " + path);
        var all = new Dictionary<string, Raw[]>();
        for (int k = r.ReadInt32(); k > 0; k--)
        {
            string name = Text(r);
            var levels = new Raw[r.ReadInt32()];
            for (int l = 0; l < levels.Length; l++) levels[l] = ReadMesh(r);
            all[name] = levels;
        }
        return all;
    }
}
