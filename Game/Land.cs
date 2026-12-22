using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// A world of plain shapes over the road file, worked out from the roads alone: ground, roads, houses, walls, trees and something to know every spot by.
/// It stands in wherever a map has no finished models, so the game can always be ridden and never needs anybody's files.
/// </summary>
sealed class Land : Ground
{
    const float Grid = 2, Edge = 150;
    readonly Roads _roads; readonly Scene _s; readonly Shape _box; readonly (Vector3 At, float Half)[] _points;
    readonly float _x0, _z0; readonly int _nx, _nz; readonly float[] _height;
    readonly Vector3 _lo, _hi; readonly float _wild;
    readonly record struct Paint(uint Grass, uint Paving, uint Ash, uint Road, uint Track, uint Wall, uint Plaster, uint Roof, uint Slate, uint Wood, uint Leaf, uint Dead, uint Stone, uint Metal, uint Gold, uint Cloth, uint Skin, uint Glow);
    readonly Paint _p;

    public Land(Scene scene, Roads roads)
    {
        (_s, _roads, _box) = (scene, roads, scene.UnitBox());
        _points = [.. roads.All.SelectMany(r => r.Points.Where((_, i) => i % 2 == 0).Append(r.Points[^1]).Select(p => (p, r.Wide / 2)))];
        (_lo, _hi) = (roads.At[0], roads.At[0]);
        foreach (var (p, _) in _points) { _lo = Vector3.Min(_lo, p); _hi = Vector3.Max(_hi, p); }
        _wild = roads.WildFrom;
        uint T(float r, float g, float b, float shine = 0.08f) => scene.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);
        _p = new(T(0.40f, 0.50f, 0.27f), T(0.55f, 0.53f, 0.49f), T(0.33f, 0.29f, 0.27f), T(0.66f, 0.60f, 0.50f), T(0.47f, 0.39f, 0.31f), T(0.58f, 0.57f, 0.56f), T(0.78f, 0.71f, 0.58f), T(0.56f, 0.29f, 0.21f), T(0.33f, 0.37f, 0.44f, 0.2f),
            T(0.40f, 0.28f, 0.18f), T(0.27f, 0.43f, 0.20f), T(0.25f, 0.21f, 0.19f), T(0.48f, 0.47f, 0.46f), T(0.35f, 0.37f, 0.40f, 0.5f), T(0.86f, 0.68f, 0.24f, 0.5f), T(0.55f, 0.18f, 0.18f), T(0.80f, 0.62f, 0.48f), T(1f, 0.62f, 0.25f));

        (_x0, _z0) = (_lo.X - Edge, _lo.Z - Edge);
        (_nx, _nz) = ((int)((_hi.X - _lo.X + 2 * Edge) / Grid) + 1, (int)((_hi.Z - _lo.Z + 2 * Edge) / Grid) + 1);
        _height = new float[_nx * _nz];
        Parallel.For(0, _nz, z => { for (int x = 0; x < _nx; x++) _height[z * _nx + x] = Rough(new(_x0 + x * Grid, 0, _z0 + z * Grid)); });
        Ground(); Streets(); City(); Trees();
        foreach (var spot in roads.Spots) Mark(spot);
    }

    static float Noise(float x, float z) => MathF.Sin(x * 0.051f + 1.3f) * MathF.Cos(z * 0.043f) + 0.5f * MathF.Sin(x * 0.13f + z * 0.09f);
    static float Flat(Vector3 a, Vector3 b) { float x = a.X - b.X, z = a.Z - b.Z; return MathF.Sqrt(x * x + z * z); }
    float ToRoad(Vector3 at) { float best = float.MaxValue; foreach (var (p, half) in _points) best = MathF.Min(best, Flat(p, at) - half); return best; }

    /// <summary>The ground follows the roads: level with the nearest one, rolling further away.</summary>
    float Rough(Vector3 at)
    {
        double sum = 0, weight = 0; float near = float.MaxValue;
        foreach (var (p, half) in _points)
        {
            float d = Flat(p, at); near = MathF.Min(near, d - half);
            double w = 1 / Math.Pow(d * d + 0.2, 2.5);
            sum += p.Y * w; weight += w;
        }
        float away = Math.Clamp((near - 2) / 40, 0, 1);
        return (float)(sum / weight) + away * (2 + 3.5f * Noise(at.X, at.Z)) - (near < 1.5f ? 0.08f : 0.02f);
    }
    public override float Height(float x, float z)
    {
        float fx = Math.Clamp((x - _x0) / Grid, 0, _nx - 1.01f), fz = Math.Clamp((z - _z0) / Grid, 0, _nz - 1.01f);
        int i = (int)fx, k = (int)fz; fx -= i; fz -= k;
        float H(int a, int b) => _height[(k + b) * _nx + i + a];
        return (H(0, 0) * (1 - fx) + H(1, 0) * fx) * (1 - fz) + (H(0, 1) * (1 - fx) + H(1, 1) * fx) * fz;
    }
    bool InCity(float x, float z) => MathF.Abs(x) < 62 && z > -48 && z < 88;

    sealed class Mesh
    {
        readonly List<Vector3> _at = [], _normal = []; readonly List<int> _tris = [];
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3? na = null, Vector3? nb = null, Vector3? nc = null)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            foreach (var (p, own) in new[] { (a, na), (b, nb), (c, nc) }) { _tris.Add(_at.Count); _at.Add(p); _normal.Add(own ?? n); }
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }
        public bool Empty => _tris.Count == 0;
        public Raw Made => new([.. _at], [.. _normal], new Vector2[_at.Count], [.. _tris]);
    }
    void Put(Mesh m, uint tone) { if (!m.Empty) _s.Place(_s.Add(m.Made), tone, Pose.Still, Scene.None, 1); }
    void Box(Pose at, Vector3 size, uint tone) => _s.Place(_box, tone, new(at.Right * size.X, at.Up * size.Y, at.Ahead * size.Z, at.At), Scene.None, 1);

    void Ground()
    {
        const int Side = 32;
        Vector3 P(int x, int z) => new(_x0 + x * Grid, _height[z * _nx + x], _z0 + z * Grid);
        Vector3 N(int x, int z) => Vector3.Normalize(new(_height[z * _nx + Math.Max(x - 1, 0)] - _height[z * _nx + Math.Min(x + 1, _nx - 1)], 2 * Grid, _height[Math.Max(z - 1, 0) * _nx + x] - _height[Math.Min(z + 1, _nz - 1) * _nx + x]));
        for (int bz = 0; bz < _nz - 1; bz += Side)
            for (int bx = 0; bx < _nx - 1; bx += Side)
            {
                Mesh grass = new(), paving = new(), ash = new();
                for (int z = bz; z < Math.Min(bz + Side, _nz - 1); z++)
                    for (int x = bx; x < Math.Min(bx + Side, _nx - 1); x++)
                    {
                        Vector3 a = P(x, z), b = P(x + 1, z), c = P(x, z + 1), d = P(x + 1, z + 1);
                        var into = a.Z + 5 * Noise(a.X * 3, a.Z) > _wild ? ash : InCity(a.X, a.Z) ? paving : grass;
                        into.Tri(a, c, b, N(x, z), N(x, z + 1), N(x + 1, z)); into.Tri(b, c, d, N(x + 1, z), N(x, z + 1), N(x + 1, z + 1));
                    }
                Put(grass, _p.Grass); Put(paving, _p.Paving); Put(ash, _p.Ash);
            }
    }

    void Streets()
    {
        int n = 0;
        foreach (var r in _roads.All)
        {
            Mesh fine = new(), rough = new();
            float lift = 0.03f + 0.006f * (n++ % 5);       // where two cross, one lies on top
            Vector3 Side(int i) { var d = r.Points[Math.Min(i + 1, r.Points.Length - 1)] - r.Points[Math.Max(i - 1, 0)]; return Vector3.Normalize(new(d.Z, 0, -d.X)) * r.Wide / 2; }
            for (int i = 0; i + 1 < r.Points.Length; i++)
            {
                Vector3 up = Vector3.UnitY * lift, a = r.Points[i] + up, b = r.Points[i + 1] + up, s = Side(i), t = Side(i + 1);
                (a.Z > _wild ? rough : fine).Quad(a - s, b - t, b + t, a + s);
            }
            Put(fine, _p.Road); Put(rough, _p.Track);
        }
        for (int i = 0; i < _roads.At.Length; i++)
        {
            var m = new Mesh(); var c = _roads.At[i] + Vector3.UnitY * 0.065f;
            float wide = _roads.All.Where(r => r.From == i || r.To == i).Max(r => r.Wide) / 2 + 0.6f;
            for (int k = 0; k < 16; k++) { Vector3 R(int j) => c + new Vector3(MathF.Sin(j * MathF.PI / 8), 0, MathF.Cos(j * MathF.PI / 8)) * wide; m.Tri(c, R(k), R(k + 1)); }
            Put(m, c.Z > _wild ? _p.Track : _p.Road);
        }
    }

    void City()
    {
        var dice = new Random(7);
        var stands = _roads.Spots.Select(s => s.At).ToArray();
        for (float z = -40; z < 84; z += 13)
            for (float x = -54; x < 58; x += 13)
            {
                var at = new Vector3(x + dice.NextSingle() * 3, 0, z + dice.NextSingle() * 3);
                float w = 7 + dice.NextSingle() * 3, d = 7 + dice.NextSingle() * 3, room = ToRoad(at);
                if (room < 4.2f || stands.Any(s => Flat(s, at) < 9)) continue;
                w = MathF.Min(w, room * 1.45f); d = MathF.Min(d, room * 1.45f);
                House(at, w, d, 4 + dice.Next(3) * 1.6f, dice.Next(2) * 90, dice.Next(3) == 0 ? _p.Slate : _p.Roof, dice.Next(3) == 0 ? _p.Wall : _p.Plaster);
            }
        // the wall, open wherever a road goes through
        void Along(Vector3 a, Vector3 b)
        {
            var way = Vector3.Normalize(b - a); float far = Vector3.Distance(a, b); float yaw = MathF.Atan2(way.X, way.Z) * 180 / MathF.PI;
            for (float t = 0; t < far; t += 4)
            {
                var at = a + way * (t + 2); if (ToRoad(at) < 2.6f) continue;
                at.Y = Height(at.X, at.Z);
                Box(Pose.Yaw(yaw, at + Vector3.UnitY * 2), new(1.6f, 6, 4.05f), _p.Wall);
                Box(Pose.Yaw(yaw, at + Vector3.UnitY * 5.4f), new(1.7f, 0.9f, 1.9f), _p.Stone);
            }
        }
        Vector3[] c = [new(-63, 0, -50), new(-63, 0, 90), new(63, 0, 90), new(63, 0, -50)];
        for (int i = 0; i < 4; i++) Along(c[i], c[(i + 1) % 4]);
        foreach (var p in c) Box(Pose.Still with { At = p with { Y = Height(p.X, p.Z) + 3.5f } }, new(5, 10, 5), _p.Stone);
    }

    void House(Vector3 at, float w, float d, float h, float yaw, uint roof, uint wall)
    {
        at.Y = Height(at.X, at.Z) - 0.4f;
        var pose = Pose.Yaw(yaw, at);
        Box(pose with { At = pose.Move(new(0, h / 2, 0)) }, new(w, h, d), wall);
        Box(pose with { At = pose.Move(new(0, 1, d / 2)) }, new(1.2f, 2.8f, 0.12f), _p.Wood);
        foreach (float x in new[] { -0.3f, 0.3f }) foreach (float side in new[] { -0.5f, 0.5f }) Box(pose with { At = pose.Move(new(x * w, h * 0.72f, side * d)) }, new(0.9f, 1.1f, 0.12f), _p.Metal);
        var m = new Mesh(); float o = 0.5f, up = h + w * 0.42f;
        Vector3 P(float x, float y, float z) => pose.Move(new(x, y, z));
        Vector3 a = P(-w / 2 - o, h - 0.2f, -d / 2 - o), b = P(w / 2 + o, h - 0.2f, -d / 2 - o), e = P(w / 2 + o, h - 0.2f, d / 2 + o), f = P(-w / 2 - o, h - 0.2f, d / 2 + o), r = P(0, up, -d / 2 - o), s = P(0, up, d / 2 + o);
        m.Quad(a, f, s, r); m.Quad(e, b, r, s); m.Tri(b, a, r); m.Tri(f, e, s); m.Quad(a, b, e, f);
        Put(m, roof);
    }

    void Trees()
    {
        var dice = new Random(11);
        for (int i = 0; i < 1500; i++)
        {
            var at = new Vector3(_lo.X - 100 + dice.NextSingle() * (_hi.X - _lo.X + 200), 0, _lo.Z - 100 + dice.NextSingle() * (_hi.Z - _lo.Z + 200));
            if (InCity(at.X, at.Z) || MathF.Abs(at.X) < 66 && at.Z > -53 && at.Z < 93 || ToRoad(at) < 2.5f + dice.NextSingle() * 4 || _roads.Spots.Any(s => Flat(s.At, at) < 9)) continue;
            at.Y = Height(at.X, at.Z);
            float s = 0.7f + dice.NextSingle() * 0.8f; var turn = Pose.Yaw(dice.Next(360), at);
            Pose Up(float y) => turn with { At = at + Vector3.UnitY * y * s };
            if (at.Z > _wild)
            {
                if (dice.Next(3) == 0) { Box(Up(0.5f), new Vector3(0.7f, 1.1f, 0.2f) * s, _p.Stone); continue; }
                if (dice.Next(2) == 0) continue;
                Box(Up(1.6f), new Vector3(0.3f, 3.4f, 0.3f) * s, _p.Dead);
                for (int k = 0; k < 4; k++) { var from = at + Vector3.UnitY * (2 + k * 0.35f) * s; float a = dice.NextSingle() * 6.28f; Stick(from, from + new Vector3(MathF.Sin(a), 0.8f, MathF.Cos(a)) * 1.2f * s, 0.12f * s, _p.Dead); }
                continue;
            }
            Box(Up(1.3f), new Vector3(0.35f, 2.8f, 0.35f) * s, _p.Wood);
            for (int k = 0; k < 3; k++) Box(Pose.Yaw(dice.Next(90), at + Vector3.UnitY * (2.9f + k * 1.1f) * s), new Vector3(2.9f - k * 0.75f, 1.2f, 2.9f - k * 0.75f) * s, _p.Leaf);
        }
    }
    void Stick(Vector3 a, Vector3 b, float thick, uint tone) { var d = b - a; float l = d.Length(); Box(Boxes.Along(d / l, (a + b) / 2), new(thick, thick, l), tone); }

    public override (Vector3 At, float Yaw) Beside(Spot spot)
    {
        Vector3 best = spot.At; float room = float.MinValue;
        for (int i = 0; i < 24; i++)
        {
            float a = i * MathF.PI / 12; var p = spot.At + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 7;
            float r = MathF.Min(ToRoad(p), 3.2f) - i * 0.001f;
            if (r > room) (best, room) = (p, r);
        }
        best.Y = Height(best.X, best.Z);
        return (best, MathF.Atan2(spot.At.X - best.X, spot.At.Z - best.Z) * 180 / MathF.PI);
    }

    public override float Tall(Spot spot) => spot.Kind == "foe" ? Dolls.Tall(spot.What) + 0.3f : 2.7f;

    void Mark(Spot spot)
    {
        var (at, yaw) = Beside(spot);
        var pose = Pose.Yaw(yaw, at);
        void B(float x, float y, float z, float w, float h, float d, uint tone) => Box(pose with { At = pose.Move(new(x, y, z)) }, new(w, h, d), tone);
        void Person(uint coat, uint hat) { B(-0.13f, 0.42f, 0, 0.18f, 0.84f, 0.2f, _p.Wood); B(0.13f, 0.42f, 0, 0.18f, 0.84f, 0.2f, _p.Wood); B(0, 1.13f, 0, 0.5f, 0.62f, 0.28f, coat); B(-0.33f, 1.1f, 0, 0.14f, 0.6f, 0.16f, coat); B(0.33f, 1.1f, 0, 0.14f, 0.6f, 0.16f, coat); B(0, 1.6f, 0, 0.26f, 0.3f, 0.26f, _p.Skin); B(0, 1.82f, 0, 0.32f, 0.2f, 0.32f, hat); }
        switch (spot.Kind, spot.What)
        {
            case ("talk", _): Person(_p.Cloth, _p.Plaster); break;
            case ("contract", _): Person(_p.Slate, _p.Dead); B(1.4f, 1, 0, 1, 1.4f, 0.1f, _p.Wood); break;
            case ("bank", _): B(0, 0.6f, 0, 4, 1.2f, 1, _p.Wood); foreach (float x in new[] { -1.9f, 1.9f }) B(x, 1.6f, 0, 0.2f, 3.2f, 0.2f, _p.Stone); B(0, 3.3f, 0, 4.6f, 0.3f, 2, _p.Gold); break;
            case (_, "mine"): for (int i = 0; i < 6; i++) B(i * 0.9f - 2.2f, 0.4f, i % 3 * 0.7f - 0.6f, 1.1f, 0.9f + i % 2 * 0.6f, 1, i % 2 == 0 ? _p.Stone : _p.Roof); break;
            case (_, "chop"): for (int i = 0; i < 4; i++) B(i * 1.2f - 1.8f, 0.3f + i % 2, 0, 0.6f, 0.6f + i % 2 * 2, 0.6f, _p.Wood); break;
            case (_, "smelt"): B(0, 0.45f, 0, 0.5f, 0.9f, 0.5f, _p.Wood); B(0, 1, 0, 1.3f, 0.35f, 0.5f, _p.Metal); B(2, 1, -0.6f, 1.6f, 2, 1.6f, _p.Stone); B(2, 0.7f, 0.22f, 0.8f, 0.7f, 0.1f, _p.Glow); break;
            case (_, "cook"): B(0, 0.5f, 0, 1.4f, 1, 1, _p.Metal); B(0, 0.4f, 0.5f, 0.8f, 0.4f, 0.06f, _p.Glow); B(0, 1.15f, 0, 0.6f, 0.35f, 0.6f, _p.Roof); break;
            case (_, "bury"): B(0, 0.5f, 0, 2, 1, 1, _p.Stone); B(0, 1.9f, 0, 0.2f, 1.8f, 0.2f, _p.Gold); B(0, 2.2f, 0, 0.9f, 0.2f, 0.2f, _p.Gold); break;
            case (_, "steal"): B(0, 0.5f, 0, 2.4f, 1, 1, _p.Wood); B(0, 2.3f, 0, 2.8f, 0.2f, 1.8f, _p.Cloth); break;
        }
    }
}
