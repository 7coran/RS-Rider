using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// The people nearest to the eye as rays meet them: a rounded block for every larger bone, in the place the bone has this frame. That is enough for what they
/// keep from the ground (the dark right under their feet) and for the shadows that lamps throw of them. raybodies.comp writes the blocks into the ray tree's list.
/// </summary>
sealed unsafe class RayBodies
{
    public const int Most = 48, Blocks = 18;
    const float Reach = 40;

    /// <summary>One person of this frame: their row among the moving, their first block and how many, where they go in the list, and what a ray is told it met.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Job { public uint Who, First, Count, To, What; }
    /// <summary>What raybodies.comp needs to know, in front of the jobs.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Head { public ulong Blocks, Into, Shape; }

    /// <summary>From the rounded cube to the body as it was made, and the bone it hangs on.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Part { public Row3 At; public uint Bone, Pad0, Pad1, Pad2; }

    readonly Gpu _g; readonly Scene _scene;
    readonly Memory _blocks, _jobs; readonly ulong _into, _shape;
    readonly Dictionary<object, (uint first, uint count, uint what)> _made = [];
    readonly List<(float far, int who)> _near = [];
    /// <summary>For FineFrame.</summary>
    public ulong Jobs => _jobs.Address;
    public uint Count { get; private set; }

    /// <param name="into">The list of the ray tree.</param>
    /// <param name="shape">The tree of <see cref="Rounded"/>.</param>
    public RayBodies(Gpu gpu, Scene scene, ulong into, ulong shape)
    {
        (_g, _scene, _into, _shape) = (gpu, scene, into, shape);
        var all = new List<Part>();
        if (scene.People is { } people) foreach (var m in people.Models) Add(m, m.Parts.Where(p => p.shape != null).Select(p => (p.shape.Triangles, p.shape.TriangleCount, p.material, p.levels)));
        else Add(scene, Enumerable.Range(scene.FirstBody, scene.BodyObjects).Select(i => (scene.Objects[i], scene.BoundsList[i])).Select(o => (o.Item1.Triangles, o.Item1.TriangleCount, o.Item1.Material, o.Item2.Levels)));
        _blocks = gpu.Put(all);
        _jobs = gpu.Room((ulong)(sizeof(Head) + Most * sizeof(Job)));

        void Add(object of, IEnumerable<(uint first, uint count, uint material, uint levels)> parts)
        {
            // a middling level: the coarsest that still has everything
            var list = parts.Where(p => p.levels != 0).ToArray();
            if (list.Length == 0) return;
            uint most = list.Max(p => p.levels), level = 1u << Math.Min(BitOperations.Log2(most), 2);
            var points = new List<Vector3>?[256];
            var colour = Vector3.Zero; float weight = 0;
            var tris = CollectionsMarshal.AsSpan(scene.Triangles);
            foreach (var (first, count, material, levels) in list)
            {
                if ((levels & level) == 0) continue;
                var c = scene.Materials[(int)material].Colour;
                colour += new Vector3(c.X, c.Y, c.Z) * count; weight += count;
                foreach (uint v in tris.Slice((int)first * 3, (int)count * 3))
                {
                    int at = 2 * ((int)v - scene.Skinned);
                    if (at < 0 || at + 1 >= scene.Skins.Count) continue;
                    uint bones = scene.Skins[at], weights = scene.Skins[at + 1];
                    int best = 0;
                    for (int b = 1; b < 4; b++) if ((weights >> 8 * b & 255) > (weights >> 8 * best & 255)) best = b;
                    (points[bones >> 8 * best & 255] ??= []).Add(scene.Vertices[(int)v].At);
                }
            }
            var blocks = points.Select((p, bone) => (p, bone)).Where(p => p.p is { Count: >= 12 }).Select(p => (block: Block(p.p!), p.bone)).Where(b => b.block.size > 0.05f).OrderByDescending(b => b.block.size).Take(Blocks).ToArray();
            // the materials' colours are only half the story, their maps darken them
            var k = Vector3.Clamp(Vector3.SquareRoot(colour / MathF.Max(weight, 1) * 0.5f), Vector3.Zero, Vector3.One) * 127;
            _made[of] = ((uint)all.Count, (uint)blocks.Length, 1u << 23 | (uint)k.X << 14 | (uint)k.Y << 7 | (uint)k.Z);
            all.AddRange(blocks.Select(b => new Part { At = b.block.row, Bone = (uint)b.bone }));
        }
    }

    /// <summary>The block round a bone's corners, along the ways they spread most, a little smaller than they reach.</summary>
    static (Row3 row, float size) Block(List<Vector3> points)
    {
        var middle = Vector3.Zero;
        foreach (var p in points) middle += p;
        middle /= points.Count;
        Vector3 a = Longest(points, middle, default), b = Longest(points, middle, a), c = Vector3.Cross(a, b);
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var p in points) { var d = p - middle; var q = new Vector3(Vector3.Dot(d, a), Vector3.Dot(d, b), Vector3.Dot(d, c)); (lo, hi) = (Vector3.Min(lo, q), Vector3.Max(hi, q)); }
        var half = Vector3.Max((hi - lo) / 2 * 0.95f, new(0.01f)); var m = (lo + hi) / 2;
        middle += a * m.X + b * m.Y + c * m.Z;
        (a, b, c) = (a * half.X, b * half.Y, c * half.Z);
        return (new() { X = new(a.X, b.X, c.X, middle.X), Y = new(a.Y, b.Y, c.Y, middle.Y), Z = new(a.Z, b.Z, c.Z, middle.Z) }, half.Length());
    }

    /// <summary>The way the points spread most, among those square to another.</summary>
    static Vector3 Longest(List<Vector3> points, Vector3 middle, Vector3 square)
    {
        var way = Vector3.Normalize(square == default ? new(0.3f, 0.9f, 0.31f) : Vector3.Cross(square, MathF.Abs(square.X) < 0.7f ? Vector3.UnitX : Vector3.UnitY));
        for (int i = 0; i < 12; i++)
        {
            var sum = Vector3.Zero;
            foreach (var p in points) { var d = p - middle; d -= square * Vector3.Dot(d, square); sum += d * Vector3.Dot(d, way); }
            if (sum.LengthSquared() < 1e-14f) break;
            way = Vector3.Normalize(sum);
        }
        return way;
    }

    /// <summary>A cube of 1 each way from the middle with soft edges.</summary>
    public static (Vector3[] at, uint[] tris) Rounded()
    {
        var at = new List<Vector3>(); var tris = new List<uint>();
        for (int side = 0; side < 6; side++)
        {
            float sign = side < 3 ? 1 : -1; int x = side % 3, y = (x + 1) % 3, z = (x + 2) % 3;
            uint first = (uint)at.Count;
            for (int i = 0; i < 9; i++)
            {
                var p = Vector3.Zero;
                (p[x], p[y], p[z]) = (sign, i % 3 - 1, i / 3 - 1);
                at.Add(p / MathF.Pow(MathF.Pow(MathF.Abs(p.X), 4) + MathF.Pow(MathF.Abs(p.Y), 4) + MathF.Pow(MathF.Abs(p.Z), 4), 0.25f));
            }
            for (uint i = 0; i < 4; i++) { uint k = first + i % 2 + i / 2 * 3; tris.AddRange([k, k + 1, k + 4, k, k + 4, k + 3]); }
        }
        return ([.. at], [.. tris]);
    }

    /// <summary>Who counts this frame; their blocks go behind the <paramref name="first"/> others. How many blocks there are.</summary>
    public uint Pick(CommandBuffer c, Vector3 eye, uint first)
    {
        _near.Clear();
        var moving = _scene.Moving;
        for (int i = 0; i < moving.Length; i++)
        {
            var s = moving[i].Sphere;
            if (s.W < 0) continue;
            float far = Vector3.DistanceSquared(new(s.X, s.Y, s.Z), eye);
            if (far < Reach * Reach) _near.Add((far, i));
        }
        if (_near.Count > Most) _near.Sort();
        byte* bytes = stackalloc byte[sizeof(Head) + Most * sizeof(Job)];
        *(Head*)bytes = new() { Blocks = _blocks.Address, Into = _into, Shape = _shape };
        var jobs = (Job*)(bytes + sizeof(Head));
        uint n = 0; Count = 0;
        for (int i = 0; i < _near.Count && Count < Most; i++)
        {
            int who = _near[i].who;
            if (!_made.TryGetValue(_scene.People != null ? (object?)_scene.People.Who(who) ?? this : _scene, out var m) || m.count == 0) continue;
            jobs[Count++] = new() { Who = (uint)who, First = m.first, Count = m.count, To = first + n, What = m.what };
            n += m.count;
        }
        if (Count > 0) _g.Vk.CmdUpdateBuffer(c, _jobs.Buffer, 0, (ulong)(sizeof(Head) + Count * sizeof(Job)), bytes);
        return n;
    }
}
