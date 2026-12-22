using System.Numerics;
using Sapien.World;

namespace Sapien.Engine;

/// <summary>
/// A level as it collides, in plain greys: ground, buildings, trees and lamp posts straight from the level file, so what one sees is
/// exactly what one bumps into. Finished models take the place of these shapes as they arrive.
/// </summary>
sealed partial class Scene
{
    /// <param name="level">None: it has finished models, which come by themselves.</param>
    /// <param name="under">A dungeon beneath it, moved by <paramref name="origin"/>.</param>
    public static Scene Grey(Level? level, string maps, Level? under = null, Vector3 origin = default) => new(level, maps, under, origin);

    /// <summary>What of the dungeon stands only in some runs ("Library:2"), and the objects it is made of.</summary>
    public readonly Dictionary<string, List<int>> Sometimes = [];
    readonly Dictionary<int, Vector4> _spheres = [];

    /// <summary>Shows what stands in this run and hides the rest of <see cref="Sometimes"/>.</summary>
    public void Arrange(IReadOnlySet<string> chosen)
    {
        var bounds = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(BoundsList);
        foreach (var (when, objects) in Sometimes)
            foreach (int o in objects) { _spheres.TryAdd(o, bounds[o].Sphere); bounds[o].Sphere = chosen.Contains(when) ? _spheres[o] : new(0, 0, 0, -1e9f); }
    }

    Scene(Level? level, string maps, Level? under, Vector3 origin)
    {
        _maps = maps;
        (SunMap, Split, ShadowFar, ShadowLevels, ShadowLift) = (StreetCrowd.ShadowMap, StreetCrowd.ShadowSplit, StreetCrowd.ShadowFar, 2, 2);
        if (level == null) (SunMap, Split, ShadowFar) = (2048, 20, 120);
        uint Tone(float r, float g, float b, float shine = 0.1f) => Material(Plain, Srgb(r, g, b), None, None, shine, None);
        var ground = new uint[(int)Surface.Bone + 1];
        Array.Fill(ground, Tone(0.42f, 0.41f, 0.39f));
        ground[(int)Surface.Street] = Tone(0.52f, 0.51f, 0.50f);
        ground[(int)Surface.Square] = Tone(0.60f, 0.58f, 0.55f);
        ground[(int)Surface.Green] = Tone(0.38f, 0.43f, 0.34f);
        ground[(int)Surface.Yard] = Tone(0.46f, 0.45f, 0.43f);
        ground[(int)Surface.RiverBed] = Tone(0.30f, 0.31f, 0.30f);
        uint[] walls = [Tone(0.62f, 0.60f, 0.57f), Tone(0.55f, 0.54f, 0.53f), Tone(0.66f, 0.62f, 0.56f), Tone(0.50f, 0.51f, 0.54f)];
        uint roof = Tone(0.30f, 0.32f, 0.36f, 0.25f), old = Tone(0.46f, 0.45f, 0.42f), wood = Tone(0.40f, 0.34f, 0.28f), leaves = Tone(0.33f, 0.40f, 0.30f), iron = Tone(0.16f, 0.17f, 0.19f, 0.4f);

        var d = new District();
        for (int i = 0; i < (level?.Head.Districts.Length ?? 0); i++)
        {
            level!.Read(i, d);
            Land(level.Corner(i), level.Head.Cell, d, ground);
            Houses(level, d, walls, roof, old, wood);
        }
        if (level?.Head.Water is { } water)
        {
            var quad = Add(Flat([new(-3000, water, -3000), new(-3000, water, 3000), new(3000, water, 3000), new(3000, water, -3000)]));
            Place(quad, Material(Plain, Srgb(0.10f, 0.14f, 0.16f), None, None, 0.9f, None), Pose.Still, None, 0);
        }
        var post = Add(Box(Vector3.One));
        var crown = Add(Crown());
        foreach (var p in level?.Head.Props ?? [])
        {
            bool tree = p.Kind == "Tree";
            float s = p.Scale;
            Groups.Add(new() { Centre = p.At + Vector3.UnitY * (tree ? 4.5f * s : 2), Size = tree ? 9 * s : 4, Cuts = new(0.006f, float.MaxValue, float.MaxValue, float.MaxValue) });
            uint group = (uint)Groups.Count - 1;
            var turn = Pose.Yaw(p.Yaw, p.At);
            Pose Stand(Vector3 size, float y) => new(turn.Right * size.X, Vector3.UnitY * size.Y, turn.Ahead * size.Z, p.At + Vector3.UnitY * y);
            if (tree)
            {
                Place(post, wood, Stand(new(0.4f * s, 4 * s, 0.4f * s), 2 * s), group, 1);
                Place(crown, leaves, Stand(new(2.6f * s, 3.4f * s, 2.6f * s), 6 * s), group, 1);
            }
            else
            {
                Place(post, iron, Stand(new(0.12f, 3.6f, 0.12f), 1.8f), group, 1);
                Place(post, iron, Stand(new(0.42f, 0.55f, 0.42f), 3.8f), group, 1);
            }
        }
        var later = under == null ? [] : Halls(under, origin, wood, iron);
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);
        foreach (var (when, shape, tone) in later)
        {
            if (!Sometimes.TryGetValue(when, out var list)) Sometimes[when] = list = [];
            list.Add(Objects.Count);
            Place(shape, tone, Pose.Still with { At = origin }, None, 0);
        }
    }

    /// <summary>A dungeon's walls and furniture, a grey for each thing they are made of. Hands back what is not there in every run.</summary>
    List<(string when, Shape shape, uint tone)> Halls(Level level, Vector3 origin, uint wood, uint iron)
    {
        uint Tone(float r, float g, float b, float shine = 0.1f) => Material(Plain, Srgb(r, g, b), None, None, shine, None);
        uint wall = Tone(0.50f, 0.49f, 0.47f), floor = Tone(0.40f, 0.39f, 0.37f), bone = Tone(0.68f, 0.64f, 0.55f), cloth = Tone(0.42f, 0.30f, 0.28f), water = Tone(0.12f, 0.17f, 0.19f, 0.9f), glass = Tone(0.35f, 0.42f, 0.42f, 0.8f);
        uint Of(Surface s, bool top) => s switch { Surface.Wood or Surface.Tree => wood, Surface.Metal => iron, Surface.Bone => bone, Surface.Cloth => cloth, Surface.Water or Surface.RiverBed => water, Surface.Glass => glass, _ => top ? floor : wall };
        var later = new List<(string, Shape, uint)>();
        var parts = new Dictionary<uint, Buffer>();
        var d = new District();
        for (int k = 0; k < level.Head.Districts.Length; k++)
        {
            level.Read(k, d);
            int vertex = 0, corner = 0;
            for (int i = 0; i < d.Pieces;)
            {
                int building = d.Piece[i].Building;
                parts.Clear();
                for (; i < d.Pieces && d.Piece[i].Building == building; i++)
                {
                    ref var p = ref d.Piece[i];
                    for (int t = 0; t < p.Triangles; t++)
                    {
                        Vector3 At(int c) => d.Vertex[vertex + d.Corner[corner + t * 3 + c]];
                        Vector3 a = At(0), b = At(1), e = At(2), n = Vector3.Cross(b - a, e - a);
                        if (n.LengthSquared() < 1e-10f) continue;
                        uint tone = Of(p.Surface, n.Y > 0.7f * n.Length());
                        if (!parts.TryGetValue(tone, out var into)) parts[tone] = into = new();
                        into.Triangle(a, b, e);
                    }
                    vertex += p.Vertices; corner += p.Triangles * 3;
                }
                if (level.Head.Buildings[building].Kind == "breaks") continue;     // DungeonView draws those that still stand
                string when = level.Head.Buildings[building].When;
                foreach (var (tone, part) in parts)
                {
                    var shape = Add(part.Made);
                    if (when.Length > 0) { later.Add((when, shape, tone)); continue; }
                    Groups.Add(new() { Centre = shape.Centre + origin, Size = shape.Radius * 1.4f, Cuts = new(0.006f, float.MaxValue, float.MaxValue, float.MaxValue) });
                    Place(shape, tone, Pose.Still with { At = origin }, (uint)Groups.Count - 1, 1);
                }
            }
        }
        return later;
    }

    /// <summary>One district's ground in four finenesses, the coarser ones with a hanging edge that hides the seam.</summary>
    void Land(Vector3 corner, float cell, District d, uint[] tones)
    {
        if (d.Columns < 2) return;
        int nx = d.Columns, nz = d.Rows;
        float H(int x, int z) => d.Heights[Math.Clamp(z, 0, nz - 1) * nx + Math.Clamp(x, 0, nx - 1)];
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < nx * nz; i++) { lo = MathF.Min(lo, d.Heights[i]); hi = MathF.Max(hi, d.Heights[i]); }
        Vector3 size = new((nx - 1) * cell, hi - lo, (nz - 1) * cell);
        Groups.Add(new() { Centre = corner + new Vector3(size.X / 2, (lo + hi) / 2, size.Z / 2), Size = MathF.Max(size.X, size.Z), Cuts = new(0.9f, 0.4f, 0.2f, 0) });
        uint group = (uint)Groups.Count - 1;
        for (int l = 0; l < 4; l++)
        {
            int step = 1 << l;
            var patches = new Dictionary<uint, (List<Vector3> at, List<Vector3> normal, List<int> tris, Dictionary<int, int> known)>();
            int Snap(int v, int n) => Math.Min(v, n - 1);
            for (int z = 0; z < nz - 1; z += step)
                for (int x = 0; x < nx - 1; x += step)
                {
                    uint tone = tones[(int)d.Surfaces[Snap(z + step / 2, nz) * nx + Snap(x + step / 2, nx)]];
                    if (!patches.TryGetValue(tone, out var p)) patches[tone] = p = ([], [], [], []);
                    int Corner(int i, int j, float drop = 0)
                    {
                        (i, j) = (Snap(i, nx), Snap(j, nz));
                        int key = (j * nx + i) * 2 + (drop > 0 ? 1 : 0);
                        if (p.known.TryGetValue(key, out int known)) return known;
                        p.at.Add(corner + new Vector3(i * cell, H(i, j) - drop, j * cell));
                        p.normal.Add(Vector3.Normalize(new(H(i - 1, j) - H(i + 1, j), 2 * cell, H(i, j - 1) - H(i, j + 1))));
                        return p.known[key] = p.at.Count - 1;
                    }
                    int a = Corner(x, z), b = Corner(x + step, z), c = Corner(x, z + step), e = Corner(x + step, z + step);
                    p.tris.AddRange([a, c, b, b, c, e]);
                    if (l == 0) continue;
                    float drop = step * 1.5f;
                    void Edge(int x0, int z0, int x1, int z1) { int t = Corner(x0, z0), u = Corner(x1, z1), v = Corner(x1, z1, drop), w = Corner(x0, z0, drop); p.tris.AddRange([t, u, v, t, v, w]); }
                    if (z == 0) Edge(x, z, x + step, z);
                    if (z + step >= nz - 1) Edge(x + step, z + step, x, z + step);
                    if (x == 0) Edge(x, z + step, x, z);
                    if (x + step >= nx - 1) Edge(x + step, z, x + step, z + step);
                }
            foreach (var (tone, p) in patches) Place(Add(new(p.at.ToArray(), p.normal.ToArray(), new Vector2[p.at.Count], p.tris.ToArray())), tone, Pose.Still, group, 1u << l);
        }
    }

    void Houses(Level level, District d, uint[] walls, uint roof, uint old, uint wood)
    {
        int vertex = 0, corner = 0;
        for (int i = 0; i < d.Pieces;)
        {
            int building = d.Piece[i].Building;
            Buffer sides = new(), tops = new();
            string kind = level.Head.Buildings[building].Kind;
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            for (; i < d.Pieces && d.Piece[i].Building == building; i++)
            {
                ref var p = ref d.Piece[i];
                // a dungeon's stone only says what is solid, its looks are the models
                if ((p.Flags & Piece.Drawn) != 0 || kind == "room")
                    for (int t = 0; t < p.Triangles; t++)
                    {
                        Vector3 At(int k) => d.Vertex[vertex + d.Corner[corner + t * 3 + k]];
                        Vector3 a = At(0), b = At(1), c = At(2), n = Vector3.Cross(b - a, c - a);
                        if (n.LengthSquared() < 1e-10f) continue;
                        (n.Y > 0.25f * n.Length() ? tops : sides).Triangle(a, b, c);
                        lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(b, c))); hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(b, c)));
                    }
                vertex += p.Vertices; corner += p.Triangles * 3;
            }
            if (hi.X < lo.X) continue;
            var size = hi - lo;
            Groups.Add(new() { Centre = (lo + hi) / 2, Size = MathF.Max(size.X, MathF.Max(size.Y, size.Z)), Cuts = new(0.004f, float.MaxValue, float.MaxValue, float.MaxValue) });
            bool house = kind is "House" or "Landmark";
            uint wall = house ? walls[building * 7 % walls.Length] : kind == "Pier" ? wood : kind == "Ruin" ? old : walls[1];
            if (!sides.Empty) Place(Add(sides.Made), wall, Pose.Still, (uint)Groups.Count - 1, 1);
            if (!tops.Empty) Place(Add(tops.Made), house ? roof : wall, Pose.Still, (uint)Groups.Count - 1, 1);
        }
    }

    /// <summary>A round head of eight sides, two wide and two high.</summary>
    static Raw Crown()
    {
        var b = new Buffer();
        (float r, float y)[] rings = [(0, -1), (0.8f, -0.55f), (1, 0), (0.7f, 0.6f), (0, 1)];
        for (int i = 0; i < 8; i++)
            for (int k = 0; k < rings.Length - 1; k++)
            {
                Vector3 P(int ring, int side) { float a = side * MathF.PI / 4; return new(rings[ring].r * MathF.Sin(a), rings[ring].y, rings[ring].r * MathF.Cos(a)); }
                Vector3 p = P(k, i), q = P(k, i + 1), r = P(k + 1, i + 1), s = P(k + 1, i);
                if (k > 0) b.Triangle(p, r, q);
                if (k < rings.Length - 2) b.Triangle(p, s, r);
            }
        return b.Made;
    }
}

/// <summary>Boxes that come and go, for whatever has no model yet: arrows, traps, kegs, ropes, a bow in the hand. Made with the scene, set anew every frame.</summary>
sealed class Boxes
{
    readonly Scene _scene;
    readonly int _first, _count;
    int _used, _shown;
    /// <summary>What has a finished model; begins and ends with the boxes.</summary>
    public Movables? Models;

    public Boxes(Scene scene, int count)
    {
        (_scene, _first, _count) = (scene, scene.Objects.Count, count);
        var box = scene.UnitBox();
        for (int i = 0; i < count; i++) scene.Place(box, 0, Pose.Still, Scene.None, 1);
        for (int i = 0; i < count; i++) Hide(i);
    }

    void Hide(int i) => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.BoundsList)[_first + i].Sphere = new(0, 0, 0, -1e9f);

    public void Begin() { _used = 0; Models?.Begin(); }
    /// <summary>A finished model, or a box of about its size where it is not packed.</summary>
    public void Put(Movable what, in Pose at, Vector3 middle, Vector3 size, uint material)
    {
        if (Models?.Put(what, in at) != true) Put(at with { At = at.Move(middle) }, size, material);
    }
    /// <summary>A box round a middle, stretched along its own axes.</summary>
    public void Put(in Pose at, Vector3 size, uint material)
    {
        if (_used >= _count) return;
        int i = _first + _used++;
        var p = new Pose(at.Right * size.X, at.Up * size.Y, at.Ahead * size.Z, at.At);
        var rows = Scene.Rows(p);
        ref var o = ref System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.Objects)[i];
        (o.X, o.Y, o.Z, o.Material) = (rows.X, rows.Y, rows.Z, material);
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.BoundsList)[i].Sphere = new(at.At, size.Length() / 2);
    }

    /// <summary>A stick from a to b.</summary>
    public void Stick(Vector3 a, Vector3 b, float thick, uint material)
    {
        var d = b - a;
        float l = d.Length();
        if (l > 1e-4f) Put(Along(d / l, (a + b) / 2), new(thick, thick, l), material);
    }

    public static Pose Along(Vector3 ahead, Vector3 at)
    {
        var right = Vector3.Cross(MathF.Abs(ahead.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY, ahead);
        right = Vector3.Normalize(right);
        return new(right, Vector3.Cross(ahead, right), ahead, at);
    }

    public void End() { for (int i = _used; i < _shown; i++) Hide(i); _shown = _used; Models?.End(); }
}

sealed partial class Scene { public Shape UnitBox() => Add(Box(Vector3.One)); }
