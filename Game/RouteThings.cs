using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What a route lays on the road: sacks, coins, mud, and the cart behind the bike. Shapes of our own, worked out here, until modelled ones arrive.</summary>
sealed class RouteThings
{
    /// <summary>Triangles with their own flat normals: boards, stones, a lathe.</summary>
    sealed class Solid
    {
        readonly List<Vector3> _at = [], _normal = []; readonly List<int> _tris = [];
        public Solid Face(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            var flat = Vector3.Cross(b - a, c - a); if (flat.LengthSquared() < 1e-12f) return this;
            if (Vector3.Dot(flat, na + nb + nc) < 0) (b, c, nb, nc) = (c, b, nc, nb);
            int n = _at.Count; _at.AddRange([a, b, c]); _normal.AddRange([na, nb, nc]); _tris.AddRange([n, n + 1, n + 2]); return this;
        }
        public Solid Board(Vector3 middle, Vector3 size)
        {
            Vector3 h = size / 2;
            for (int axis = 0; axis < 3; axis++) foreach (float s in new[] { -1f, 1f })
            {
                Vector3 n = default, u = default, v = default; n[axis] = s; u[(axis + 1) % 3] = 1; v[(axis + 2) % 3] = 1; Vector3 c = middle + n * h, a = u * h, b = v * h;
                Face(c - a - b, c + a - b, c + a + b, n, n, n).Face(c - a - b, c + a + b, c - a + b, n, n, n);
            }
            return this;
        }
        /// <summary>Turned round the upright axis: how wide at which height, from the bottom up.</summary>
        public Solid Lathe(Vector2[] shape, int round, Func<float, float>? wide = null)
        {
            Vector3 P(Vector2 p, int k) { float a = k * MathF.Tau / round, w = p.X * (wide?.Invoke(a) ?? 1); return new(MathF.Cos(a) * w, p.Y, MathF.Sin(a) * w); }
            Vector3 N(int i, int k) { var d = shape[Math.Min(i + 1, shape.Length - 1)] - shape[Math.Max(i - 1, 0)]; float a = k * MathF.Tau / round; return Vector3.Normalize(new Vector3(MathF.Cos(a) * d.Y, -d.X, MathF.Sin(a) * d.Y) + new Vector3(0, 1e-5f, 0)); }
            for (int i = 0; i + 1 < shape.Length; i++) for (int k = 0; k < round; k++)
            {
                Vector3 a = P(shape[i], k), b = P(shape[i], k + 1), c = P(shape[i + 1], k + 1), d = P(shape[i + 1], k);
                Face(a, b, c, N(i, k), N(i, k + 1), N(i + 1, k + 1)).Face(a, c, d, N(i, k), N(i + 1, k + 1), N(i + 1, k));
            }
            return this;
        }
        /// <summary>A broken stone: a ball with every corner pushed in or out.</summary>
        public Solid Stone(Vector3 middle, float size, int seed)
        {
            const int Round = 7, High = 5;
            Vector3 P(int i, int k)
            {
                k %= Round; float up = i * MathF.PI / High, a = (k + (i & 1) * 0.5f) * MathF.Tau / Round, rough = i is 0 or High ? 0.9f : 0.82f + 0.3f * MathF.Abs(MathF.Sin(seed * 7.3f + i * 12.9f + k * 78.2f) * 43.7f % 1);
                return middle + new Vector3(MathF.Sin(up) * MathF.Cos(a) * 1.1f, MathF.Cos(up) * 0.85f, MathF.Sin(up) * MathF.Sin(a)) * size * rough;
            }
            void F(Vector3 a, Vector3 b, Vector3 c) { var n = Vector3.Cross(b - a, c - a); if (n.LengthSquared() < 1e-10f) return; n = Vector3.Normalize(n); if (Vector3.Dot(n, a - middle) < 0) n = -n; Face(a, b, c, n, n, n); }
            for (int i = 0; i < High; i++) for (int k = 0; k < Round; k++) { F(P(i, k), P(i, k + 1), P(i + 1, k + 1)); F(P(i, k), P(i + 1, k + 1), P(i + 1, k)); }
            return this;
        }
        public Raw Made => new([.. _at], [.. _normal], new Vector2[_at.Count], [.. _tris]);
    }

    /// <summary>Several of one kind: each frame takes as many as it needs, the others are out of sight.</summary>
    sealed class Pile(Moved moved, Shape shape, uint tone, int count)
    {
        readonly int[] _all = [.. Enumerable.Range(0, count).Select(_ => moved.Add(shape, tone))]; int _used, _shown;
        public void Begin() => _used = 0;
        public void Put(in Pose at) { if (_used < _all.Length) moved.Put(_all[_used++], at); }
        public void End() { for (int i = _used; i < _shown; i++) moved.Hide(_all[i]); _shown = _used; }
    }

    const float Wheel = 0.28f, Bar = 1.22f;
    readonly Pile _sacks, _cords, _coins, _wood, _iron, _tyres, _spokes; readonly Pile[] _mud, _ore; readonly Pile[] _every; Vector3 _cart; bool _behind;

    public RouteThings(Scene scene, Moved moved)
    {
        uint T(float r, float g, float b, float shine) => scene.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);
        Pile P(Raw raw, uint tone, int count) => new(moved, scene.Add(raw), tone, count);
        uint gold = T(1f, 0.76f, 0.20f, 0.65f), hemp = T(0.62f, 0.45f, 0.27f, 0.08f), wood = T(0.44f, 0.30f, 0.18f, 0.12f), iron = T(0.20f, 0.20f, 0.21f, 0.5f), mud = T(0.20f, 0.135f, 0.08f, 0.55f), ore = T(0.38f, 0.29f, 0.25f, 0.25f);

        // a sack tied at the neck
        _sacks = P(new Solid().Lathe([new(0, 0), new(0.13f, 0.005f), new(0.18f, 0.05f), new(0.195f, 0.12f), new(0.175f, 0.20f), new(0.11f, 0.27f), new(0.045f, 0.305f), new(0.05f, 0.325f), new(0.085f, 0.375f), new(0.05f, 0.365f), new(0, 0.34f)], 18, a => 1 + 0.05f * MathF.Sin(a * 3) + 0.03f * MathF.Sin(a * 7 + 1)).Made, hemp, 10);
        _cords = P(new Bicycle.Mesh().Ring(default, 0.05f, 0.022f, 18, 6).Made, gold, 10);
        // a coin on its edge, with a rim
        _coins = P(new Solid().Lathe([new(0, -0.016f), new(0.155f, -0.016f), new(0.156f, -0.026f), new(0.19f, -0.026f), new(0.196f, -0.018f), new(0.196f, 0.018f), new(0.19f, 0.026f), new(0.156f, 0.026f), new(0.155f, 0.016f), new(0, 0.016f)], 32).Made, gold, 10);
        _mud = [.. Enumerable.Range(0, 3).Select(s => P(new Solid().Lathe([new(0.74f, -0.06f), new(0.62f, -0.008f), new(0.45f, 0.010f), new(0, 0.016f)], 26, a => 1 + 0.16f * MathF.Sin(a * 2 + s * 2) + 0.10f * MathF.Sin(a * 3 + s * 5) + 0.05f * MathF.Sin(a * 7 + s)).Made, mud, 9))];

        var body = new Solid(); for (int i = 0; i < 5; i++) body.Board(new(-0.24f + i * 0.12f, 0.33f, 0), new(0.115f, 0.03f, 0.86f));
        foreach (float x in new[] { -0.315f, 0.315f }) { for (int i = 0; i < 2; i++) body.Board(new(x, 0.405f + i * 0.115f, 0), new(0.025f, 0.108f, 0.88f)); foreach (float z in new[] { -0.36f, 0.36f }) body.Board(new(x * 1.06f, 0.44f, z), new(0.035f, 0.28f, 0.05f)); }
        foreach (float z in new[] { -0.43f, 0.43f }) for (int i = 0; i < 2; i++) body.Board(new(0, 0.405f + i * 0.115f, z), new(0.61f, 0.108f, 0.025f));
        _wood = P(body.Board(new(0, 0.30f, 0), new(0.62f, 0.05f, 0.08f)).Made, wood, 1);
        _iron = P(new Bicycle.Mesh().Tube([new(-0.40f, Wheel, 0), new(0.40f, Wheel, 0)], [0.03f]).Tube([new(0, 0.30f, 0), new(0, 0.30f, 0.5f), new(-0.06f, Wheel + 0.01f, 0.72f), new(-0.10f, Wheel + 0.02f, Bar)], [0.034f, 0.03f]).Made, iron, 1);
        _tyres = P(new Bicycle.Mesh().Ring(default, Wheel - 0.018f, 0.036f, 48, 8).Made, iron, 2);
        var spokes = new Bicycle.Mesh().Tube([new(-0.03f, 0, 0), new(0.03f, 0, 0)], [0.07f]); for (int i = 0; i < 8; i++) { float a = i * MathF.Tau / 8; spokes.Tube(default, new(0, MathF.Cos(a) * (Wheel - 0.03f), MathF.Sin(a) * (Wheel - 0.03f)), 0.024f, 0.018f, 6); }
        _spokes = P(spokes.Made, wood, 2);
        _ore = [.. Enumerable.Range(0, 3).Select(s => P(new Solid().Stone(default, 0.125f, s + 1).Made, ore, 5))];
        _every = [_sacks, _cords, _coins, .. _mud, _wood, _iron, _tyres, _spokes, .. _ore];
    }

    public void Begin() { foreach (var p in _every) p.Begin(); }
    public void End(bool cart) { _behind = cart; foreach (var p in _every) p.End(); }

    public void Coin(Vector3 at, float degrees) { var p = Pose.Yaw(degrees, at + Vector3.UnitY * 0.24f); _coins.Put(new(p.Right, p.Ahead, -p.Up, p.At)); }
    public void Sack(in Pose pose) { _sacks.Put(pose); var at = pose.Move(new(0, 0.308f, 0)); _cords.Put(new(pose.Up, pose.Right, -pose.Ahead, at)); }
    public void Mud(in Pose pose, int kind) => _mud[(kind % 3 + 3) % 3].Put(pose);

    /// <summary>The cart rolls after the bike on a bar: it cuts corners and stands on its own piece of ground, like a real one.</summary>
    /// <param name="hitch">The bike's rear axle.</param>
    public void Cart(Vector3 hitch, Vector3 way, float kilos, float turned, Func<Vector3, float> ground)
    {
        var back = _cart - hitch; back.Y = 0;
        if (!_behind || back.Length() > 3 || Vector3.Dot(back, way) > 0) back = -way with { Y = 0 };
        _cart = hitch + Vector3.Normalize(back) * Bar; _cart.Y = ground(_cart);
        // from its own axle up or down to the bike's
        var ahead = Vector3.Normalize(hitch - Vector3.UnitY * (Wheel + 0.02f) - _cart); var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)); var pose = new Pose(right, Vector3.Cross(ahead, right), ahead, _cart);
        _wood.Put(pose); _iron.Put(pose);
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, turned); foreach (float x in new[] { -0.385f, 0.385f }) { var w = pose.Then(Pose.Turned(q, new(x, Wheel, 0))); _tyres.Put(w); _spokes.Put(w); }
        int lumps = Math.Clamp((int)(kilos / 5), 4, 15);
        for (int i = 0; i < lumps; i++) { int row = i % 6, high = i / 6; _ore[i % 3].Put(pose.Then(Pose.Yaw(i * 77, new((row % 2 - 0.5f) * (0.27f - high * 0.05f), 0.44f + high * 0.17f, (row / 2 - 1) * (0.26f - high * 0.05f) + (high & 1) * 0.05f)))); }
    }
}
