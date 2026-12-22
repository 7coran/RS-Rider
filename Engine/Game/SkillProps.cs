using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>The things skills put into the world: a grenade in the air, the three plates of a folding shield, a burnt patch. Made with the scene, a few of each.</summary>
sealed class SkillProps
{
    public enum Kind { Grenade, Middle, Wing, Scorch }
    readonly record struct Bit(Shape Shape, uint Tone);
    sealed class Pool { public required Bit[] Bits; public int First, Most, Used, Shown; }

    /// <summary>Width of the shield's middle and of each wing, and its height.</summary>
    public const float Middle = 1.04f, Wing = 0.80f, High = 1.25f;
    readonly Scene _scene;
    readonly Pool[] _pools;

    /// <param name="ball">The grenade the first person hands hold, where there is one.</param>
    public SkillProps(Scene scene, (Raw shape, uint material)? ball = null)
    {
        _scene = scene;
        // colours lie in the corners of the shapes: no pictures to load
        uint paint = scene.Material(Scene.Painted, Vector4.One, Scene.None, Scene.None, 0f, Scene.None), soot = scene.Material(Scene.Bare, new(0.006f, 0.005f, 0.006f, 1f), Scene.None, Scene.None, 0.05f, Scene.None);
        Bit Made(Action<Carved> make) { var s = new Carved(); make(s); return new(scene.Add(s.Done()), paint); }
        _pools =
        [
            new() { Most = 6, Bits = [ball is { } held ? new(scene.Add(held.shape), held.material) : Made(s =>
            {
                s.Paint = Green;
                s.Add(Splinters.Turned([(0f, 0.062f), (0.022f, 0.060f), (0.040f, 0.047f), (0.050f, 0.031f), (0.0505f, 0.027f), (0.046f, 0.025f), (0.0565f, 0.022f), (0.0585f, 0.003f), (0.052f, 0.000f), (0.058f, -0.003f), (0.055f, -0.022f), (0.046f, -0.025f), (0.050f, -0.028f), (0.040f, -0.046f), (0.016f, -0.061f), (0f, -0.061f)], 1f, 0f));
                s.Paint = Steel;
                s.Box(new(0f, 0.074f, 0f), new(0.034f, 0.034f, 0.034f), 0.006f);
                s.Box(new(0.028f, 0.062f, 0f), new(0.052f, 0.008f, 0.018f), 0.002f);
                s.Bar(new(0.052f, 0.060f, 0f), new(0.066f, -0.020f, 0f), 0.010f);
                s.Paint = Brass;
                s.Box(new(0f, 0.096f, 0f), new(0.020f, 0.014f, 0.020f), 0.004f);
            })] },
            new() { Most = 6, Bits = [Made(s =>
            {
                s.Paint = Iron;
                // a slit to look through
                const float Low = 0.96f, Top = 1.03f, Slit = 0.19f;
                s.Box(new(0f, (0.06f + Low) / 2f, 0f), new(Middle - 0.06f, Low - 0.06f, 0.035f), 0.002f);
                s.Box(new(0f, (Top + High - 0.03f) / 2f, 0f), new(Middle - 0.06f, High - 0.03f - Top, 0.035f), 0.002f);
                float side = Middle / 2f - 0.03f - Slit;
                for (int i = -1; i <= 1; i += 2) s.Box(new(i * (Slit + side / 2f), (Low + Top) / 2f, 0f), new(side, Top - Low + 0.01f, 0.034f), 0.001f);
                s.Paint = Steel;
                Frame(s, Middle);
                // the leg it leans on, behind
                s.Bar(new(0f, 0.86f, -0.03f), new(0f, 0.03f, -0.46f), 0.05f);
                s.Box(new(0f, 0.02f, -0.47f), new(0.26f, 0.035f, 0.10f), 0.008f);
                s.Box(new(0f, 0.88f, -0.03f), new(0.14f, 0.12f, 0.03f), 0.008f);
                foreach (float z in (ReadOnlySpan<float>)[0.028f, -0.028f]) { s.Box(new(0f, 0.945f, z), new(0.46f, 0.03f, 0.03f), 0.006f); s.Box(new(0f, 1.045f, z), new(0.46f, 0.03f, 0.03f), 0.006f); }
                s.Bar(new(-0.46f, 0.13f, 0.024f), new(0.46f, 0.88f, 0.024f), 0.035f); s.Bar(new(0.46f, 0.13f, 0.024f), new(-0.46f, 0.88f, 0.024f), 0.035f);
                // two straps behind
                s.Paint = Leather;
                for (int i = -1; i <= 1; i += 2) { s.Box(new(i * 0.32f, 0.66f, -0.075f), new(0.045f, 0.24f, 0.016f), 0.005f); s.Bar(new(i * 0.32f, 0.77f, -0.07f), new(i * 0.32f, 0.82f, -0.015f), 0.03f); s.Bar(new(i * 0.32f, 0.55f, -0.07f), new(i * 0.32f, 0.50f, -0.015f), 0.03f); }
                s.Paint = Brass;
                Rivets(s, Middle);
                // a bell on its front, flat
                s.Box(new(0f, 0.415f, 0.05f), new(0.26f, 0.045f, 0.04f), 0.012f); s.Box(new(0f, 0.475f, 0.05f), new(0.20f, 0.08f, 0.046f), 0.014f); s.Box(new(0f, 0.55f, 0.05f), new(0.155f, 0.08f, 0.046f), 0.014f);
                s.Box(new(0f, 0.61f, 0.05f), new(0.09f, 0.05f, 0.04f), 0.012f); s.Box(new(0f, 0.38f, 0.05f), new(0.05f, 0.04f, 0.04f), 0.012f);
            })] },
            new() { Most = 12, Bits = [Made(s =>
            {
                // hinged at x = 0, reaching out along +x
                s.Paint = Iron;
                s.Box(new(Wing / 2f, High * 0.5f - 0.02f, 0f), new(Wing - 0.05f, High - 0.14f, 0.03f), 0.002f);
                s.Paint = Steel;
                for (int i = 0; i < 3; i++) s.Box(new(0f, 0.22f + 0.4f * i, 0f), new(0.055f, 0.16f, 0.075f), 0.014f);
                s.Shift = Wing / 2f;
                Frame(s, Wing);
                // the left one is the right one turned round: both faces are its front
                foreach (float z in (ReadOnlySpan<float>)[0.022f, -0.022f]) s.Box(new(0f, 0.62f, z), new(Wing - 0.08f, 0.05f, 0.02f), 0.005f);
                s.Paint = Brass;
                Rivets(s, Wing);
            })] },
            new() { Most = 8, Bits = [new(scene.Add(Patch(31)), soot)] },
        ];
        foreach (var p in _pools)
        {
            p.First = scene.Objects.Count;
            for (int i = 0; i < p.Most; i++) foreach (var b in p.Bits) scene.Place(b.Shape, b.Tone, Pose.Still, Scene.None, 1);
            for (int i = 0; i < p.Most * p.Bits.Length; i++) Hide(p.First + i);
        }
    }

    static readonly Coat Iron = new(new(0.150f, 0.165f, 0.205f), 0.55f, 0.42f), Steel = new(new(0.34f, 0.34f, 0.36f), 0.8f, 0.55f), Brass = new(new(0.66f, 0.45f, 0.19f), 0.85f, 0.6f), Green = new(new(0.24f, 0.29f, 0.16f), 0.2f, 0.45f), Leather = new(new(0.27f, 0.17f, 0.10f), 0f, 0.3f);

    static void Frame(Carved s, float wide)
    {
        for (int i = -1; i <= 1; i += 2) s.Box(new(i * (wide / 2f - 0.03f), High / 2f + 0.01f, 0f), new(0.06f, High - 0.05f, 0.06f), 0.012f);
        s.Box(new(0f, High - 0.03f, 0f), new(wide, 0.06f, 0.066f), 0.014f);
        s.Box(new(0f, 0.07f, 0f), new(wide, 0.08f, 0.066f), 0.014f);
        // what it bites into the ground with
        for (int i = -1; i <= 1; i++) s.Box(new(i * (wide / 2f - 0.09f), 0.0f, 0f), new(0.07f, 0.10f, 0.045f), 0.016f);
    }
    static void Rivets(Carved s, float wide)
    {
        int n = (int)(wide / 0.19f);
        for (int i = 0; i <= n; i++) foreach (float y in (ReadOnlySpan<float>)[0.07f, High - 0.03f]) foreach (float z in (ReadOnlySpan<float>)[0.036f, -0.036f]) s.Box(new((i / (float)n - 0.5f) * (wide - 0.06f), y, z), new(0.026f, 0.026f, 0.016f), 0.006f);
        for (int i = 1; i < 5; i++) for (int x = -1; x <= 1; x += 2) s.Box(new(x * (wide / 2f - 0.03f), 0.07f + i * (High - 0.10f) / 5f, 0.033f), new(0.024f, 0.024f, 0.014f), 0.006f);
    }

    /// <summary>A burnt patch with fingers, a metre from its middle to the longest, lying flat.</summary>
    static Raw Patch(int seed)
    {
        const int Round = 34;
        var dice = new Random(seed);
        var at = new List<Vector3>(); var tris = new List<int>();
        Vector3 Edge(int i) { float a = i % Round / (float)Round * MathF.Tau; var d = new Random(seed * 97 + i % Round); float r = i % 2 == 0 ? 0.62f + 0.38f * d.NextSingle() : 0.36f + 0.14f * d.NextSingle(); return new(MathF.Sin(a) * r, 0f, MathF.Cos(a) * r); }
        for (int i = 0; i < Round; i++) { tris.AddRange([at.Count, at.Count + 1, at.Count + 2]); at.AddRange([Vector3.Zero, Edge(i), Edge(i + 1)]); }
        return new([.. at], [.. at.Select(_ => Vector3.UnitY)], new Vector2[at.Count], [.. tris]);
    }

    void Hide(int i) => CollectionsMarshal.AsSpan(_scene.BoundsList)[i].Sphere = new(0, 0, 0, -1e9f);
    public void Begin() { foreach (var p in _pools) p.Used = 0; }

    public void Put(Kind kind, in Pose at)
    {
        var p = _pools[(int)kind];
        if (p.Used >= p.Most) return;
        int i = p.First + p.Used++ * p.Bits.Length;
        var rows = Scene.Rows(at);
        foreach (var b in p.Bits)
        {
            ref var o = ref CollectionsMarshal.AsSpan(_scene.Objects)[i];
            (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z);
            CollectionsMarshal.AsSpan(_scene.BoundsList)[i++].Sphere = new(at.Move(b.Shape.Centre), b.Shape.Radius * at.Widest);
        }
    }

    public void End()
    {
        foreach (var p in _pools)
        {
            for (int i = p.Used * p.Bits.Length; i < p.Shown * p.Bits.Length; i++) Hide(p.First + i);
            p.Shown = p.Used;
        }
    }
}

/// <summary>How something is painted: its colour as on a screen, how much of it is bare metal and how smooth.</summary>
readonly record struct Coat(Vector3 Colour, float Metal, float Smooth);

/// <summary>Puts one shape together from boxes with their edges taken off, painted corner by corner: worn bright at the edges, uneven on the faces, dirty below.</summary>
sealed class Carved
{
    readonly List<Vector3> _at = [], _normal = [];
    readonly List<Vector2> _paint = [];
    /// <summary>Added to every box's place along x.</summary>
    public float Shift;
    public Coat Paint;

    public Raw Done() => new([.. _at], [.. _normal], [.. _paint], [.. Enumerable.Range(0, _at.Count)]);

    public void Box(Vector3 middle, Vector3 size, float edge, float turned = 0f) => Posed(Pose.Yaw(turned, middle), size, edge);
    public void Bar(Vector3 a, Vector3 b, float thick) => Posed(Boxes.Along(Vector3.Normalize(b - a), (a + b) / 2f), new(thick, thick, Vector3.Distance(a, b)), thick * 0.2f);
    public void Add(Raw shape) { foreach (int i in shape.Tris) Corner(shape.At[i], shape.Normal[i], 0f); }

    /// <summary>Even noise between 0 and 1 over places.</summary>
    static float Noise(Vector3 p)
    {
        static float At(int x, int y, int z) { uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791); h = (h ^ h >> 13) * 1274126177u; return ((h ^ h >> 16) & 0xffff) / 65535f; }
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float u = p.X - x, v = p.Y - y, w = p.Z - z, sum = 0f;
        for (int i = 0; i < 8; i++) sum += At(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2)) * ((i & 1) != 0 ? u : 1f - u) * ((i >> 1 & 1) != 0 ? v : 1f - v) * ((i >> 2) != 0 ? w : 1f - w);
        return sum;
    }

    /// <param name="worn">1 on an edge that was taken off.</param>
    void Corner(Vector3 p, Vector3 n, float worn)
    {
        p += Vector3.UnitX * Shift;
        float patch = Noise(p * 7f) * 0.6f + Noise(p * 19f + new Vector3(3f)) * 0.4f, dirt = Math.Clamp(1f - p.Y / 0.35f, 0f, 1f) * 0.45f;
        var colour = Paint.Colour * ((0.78f + 0.44f * patch) * (1f + 0.55f * worn) * (1f - dirt)) + new Vector3(0.10f, 0.085f, 0.065f) * dirt;
        static uint Part(float v) => (uint)Math.Clamp(MathF.Round(v * 255f), 0f, 255f);
        _at.Add(p); _normal.Add(n);
        _paint.Add(new(Part(colour.X) | Part(colour.Y) << 8 | Part(colour.Z) << 16, Part(MathF.Min(1f, Paint.Metal + 0.3f * worn) * (1f - dirt)) | Part(0.8f + 0.2f * patch) << 8 | Part(Paint.Smooth * (0.8f + 0.4f * patch) * (1f - 0.6f * dirt)) << 16));
    }

    void Posed(Pose at, Vector3 size, float edge)
    {
        var h = size / 2f;
        var inner = h - new Vector3(edge);
        // each corner of the box has three points, one on each of its faces
        Vector3 P(int face, float x, float y, float z) => face switch { 0 => new(x * h.X, y * inner.Y, z * inner.Z), 1 => new(x * inner.X, y * h.Y, z * inner.Z), _ => new(x * inner.X, y * inner.Y, z * h.Z) };
        void Tri(Vector3 a, Vector3 b, Vector3 c, float worn)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-18f) return;
            if (Vector3.Dot(n, a + b + c) < 0f) (b, c, n) = (c, b, -n);
            n = Vector3.Normalize(at.Turn(n));
            foreach (var p in (ReadOnlySpan<Vector3>)[a, b, c]) Corner(at.Move(p), n, worn);
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float worn)
        {
            // big faces in pieces, so that their paint can be uneven
            int across = Math.Clamp((int)(Vector3.Distance(a, b) / 0.09f), 1, 12), along = Math.Clamp((int)(Vector3.Distance(b, c) / 0.09f), 1, 14);
            if (worn > 0f) (across, along) = (1, 1);
            Vector3 At(int x, int y) => Vector3.Lerp(Vector3.Lerp(a, b, x / (float)across), Vector3.Lerp(d, c, x / (float)across), y / (float)along);
            for (int x = 0; x < across; x++) for (int y = 0; y < along; y++) { Tri(At(x, y), At(x + 1, y), At(x + 1, y + 1), worn); Tri(At(x, y), At(x + 1, y + 1), At(x, y + 1), worn); }
        }
        for (int s = -1; s <= 1; s += 2)
        {
            Quad(P(0, s, -1, -1), P(0, s, 1, -1), P(0, s, 1, 1), P(0, s, -1, 1), 0f);
            Quad(P(1, -1, s, -1), P(1, 1, s, -1), P(1, 1, s, 1), P(1, -1, s, 1), 0f);
            Quad(P(2, -1, -1, s), P(2, 1, -1, s), P(2, 1, 1, s), P(2, -1, 1, s), 0f);
            for (int t = -1; t <= 1; t += 2)
            {
                Quad(P(0, s, t, -1), P(0, s, t, 1), P(1, s, t, 1), P(1, s, t, -1), 1f);
                Quad(P(0, s, -1, t), P(0, s, 1, t), P(2, s, 1, t), P(2, s, -1, t), 1f);
                Quad(P(1, -1, s, t), P(1, 1, s, t), P(2, 1, s, t), P(2, -1, s, t), 1f);
                for (int u = -1; u <= 1; u += 2) Tri(P(0, s, t, u), P(1, s, t, u), P(2, s, t, u), 1f);
            }
        }
    }
}
