using System.Numerics;
using JoltPhysicsSharp;

namespace Sapien.World;

/// <summary>
/// What can change while people are inside: doors, gates, lifts, walls that break. Lies over the still world and answers for both, with
/// the nearer hit. Everything is added before the first question; after that a thing is moved, turned round the up axis, taken out or
/// put back at any time, also while others ask. Who moves things does it between two ticks, the same on server and client.
/// </summary>
public sealed class MovingSolids(ISolids still) : ISolids, IDisposable
{
    /// <summary>Where a thing stands. Replaced as a whole, so nobody ever sees half a move.</summary>
    sealed record Pose(Vector3 At, float Sin, float Cos, bool There)
    {
        public Vector3 Out(Vector3 v) => new(v.X * Cos + v.Z * Sin, v.Y, v.Z * Cos - v.X * Sin);
        public Vector3 In(Vector3 v) => new(v.X * Cos - v.Z * Sin, v.Y, v.Z * Cos + v.X * Sin);
    }

    sealed class Thing { public required Block Block; public required Vector3 Middle; public required float Reach; public required Pose Pose; }

    readonly List<Thing> _things = [];

    // things that never move lie in squares, so that hundreds of them cost no more than the few that are near
    const float Square = 8f;
    readonly Dictionary<(int, int), List<Thing>> _squares = [];
    readonly List<Thing> _moving = [];
    float _widest;

    /// <summary>Adds a thing with its shapes in its own space (a door's origin is its hinge). Returns its number.</summary>
    /// <param name="stays">It is only ever taken out and put back, never moved.</param>
    public int Add(IEnumerable<Shape> shapes, Vector3 at, float yaw, bool there = true, bool stays = false)
    {
        var points = new List<Vector3>(); var triangles = new List<IndexedTriangle>();
        foreach (var s in shapes)
        {
            int first = points.Count;
            points.AddRange(s.Points);
            for (int i = 0; i < s.Corners.Length; i += 3) triangles.Add(new(first + s.Corners[i], first + s.Corners[i + 1], first + s.Corners[i + 2], 0, (uint)s.Surface));
        }
        if (triangles.Count == 0) throw new ArgumentException("A thing without a shape");
        Vector3 low = points[0], high = low;
        foreach (var p in points) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
        var t = new Thing { Block = Block.Of(points.ToArray(), triangles.ToArray()), Middle = (low + high) / 2, Reach = (high - low).Length() / 2, Pose = Stand(at, yaw, there) };
        _things.Add(t);
        if (!stays) _moving.Add(t);
        else
        {
            var middle = t.Pose.At + t.Pose.Out(t.Middle);
            var square = (On(middle.X), On(middle.Z));
            if (!_squares.TryGetValue(square, out var list)) _squares[square] = list = [];
            list.Add(t);
            _widest = MathF.Max(_widest, t.Reach);
        }
        return _things.Count - 1;
    }

    static int On(float v) => (int)MathF.Floor(v / Square);

    static Pose Stand(Vector3 at, float yaw, bool there) { var (sin, cos) = MathF.SinCos(yaw * MathF.PI / 180); return new(at, sin, cos, there); }

    /// <summary>Moves a thing; <paramref name="yaw"/> in degrees, clockwise from above.</summary>
    public void Move(int thing, Vector3 at, float yaw) => Volatile.Write(ref _things[thing].Pose, Stand(at, yaw, _things[thing].Pose.There));

    /// <summary>Takes a thing out, or puts it back.</summary>
    public void Set(int thing, bool there) { if (_things[thing].Pose.There != there) Volatile.Write(ref _things[thing].Pose, _things[thing].Pose with { There = there }); }

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit)
    {
        bool any = still.Cast(a, b, radius, way, far, out hit);
        if (_things.Count == 0) return any;
        Vector3 at = (a + b) / 2, move = way * far;
        float half = (b - a).Length() / 2;
        var c = new Question { At = at, Move = move, Way = way, Far = far, Round = half + radius + 0.05f, Shape = Block.Capsule(radius, half * 2), Best = any ? hit.Far / far : float.MaxValue };
        foreach (var t in _moving) any |= c.Ask(t, ref hit);
        if (_squares.Count == 0) return any;
        float wide = _widest + c.Round;
        Vector3 low = Vector3.Min(at, at + move) - new Vector3(wide), high = Vector3.Max(at, at + move) + new Vector3(wide);
        for (int z = On(low.Z); z <= On(high.Z); z++)
            for (int x = On(low.X); x <= On(high.X); x++)
                if (Passes(x, z, at, way, far, wide) && _squares.TryGetValue((x, z), out var here))
                    foreach (var t in here) any |= c.Ask(t, ref hit);
        return any;
    }

    /// <summary>Whether the line comes near a square, seen from above.</summary>
    static bool Passes(int x, int z, Vector3 at, Vector3 way, float far, float wide)
    {
        float dx = (x + 0.5f) * Square - at.X, dz = (z + 0.5f) * Square - at.Z, along = Math.Clamp(dx * way.X + dz * way.Z, 0, far);
        float ox = dx - way.X * along, oz = dz - way.Z * along, near = wide + Square * 0.71f + far * MathF.Abs(way.Y);
        return ox * ox + oz * oz < near * near;
    }

    struct Question
    {
        public Vector3 At, Move, Way;
        public float Far, Round, Best;
        public JoltPhysicsSharp.Shape Shape;

        public bool Ask(Thing t, ref Touch hit)
        {
            var p = Volatile.Read(ref t.Pose);
            if (!p.There) return false;
            Vector3 to = p.At + p.Out(t.Middle) - At;
            float along = Math.Clamp(Vector3.Dot(to, Way), 0, Far), near = t.Reach + Round;
            if ((to - Way * along).LengthSquared() > near * near || !t.Block.Cast(Shape, p.In(At - p.At), p.In(Move), ref Best, out var met)) return false;
            hit = met with { Far = Best * Far, Normal = p.Out(met.Normal), Point = p.At + p.Out(met.Point) };
            return true;
        }
    }

    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Cast(from, from, 0.002f, way, far, out hit);

    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
    {
        int n = still.Overlap(a, b, radius, into);
        Vector3 at = (a + b) / 2;
        float half = (b - a).Length() / 2, round = half + radius + 0.05f;
        foreach (var t in _moving) Push(t, at, half, radius, round, into, ref n);
        if (_squares.Count == 0) return n;
        float wide = _widest + round;
        for (int z = On(at.Z - wide); z <= On(at.Z + wide); z++)
            for (int x = On(at.X - wide); x <= On(at.X + wide); x++)
                if (_squares.TryGetValue((x, z), out var here))
                    foreach (var t in here) Push(t, at, half, radius, round, into, ref n);
        return n;
    }

    static void Push(Thing t, Vector3 at, float half, float radius, float round, Span<Push> into, ref int n)
    {
        if (n == into.Length) return;
        var p = Volatile.Read(ref t.Pose);
        float near = t.Reach + round;
        if (!p.There || (p.At + p.Out(t.Middle) - at).LengthSquared() > near * near || !t.Block.Overlap(Block.Capsule(radius, half * 2), p.In(at - p.At), out var push)) return;
        into[n++] = push with { Way = p.Out(push.Way) };
    }

    public bool Ready(Vector3 at, float around) => still.Ready(at, around);

    /// <summary>Frees the things; the still world belongs to whoever made it.</summary>
    public void Dispose() { foreach (var t in _things) t.Block.Dispose(); _things.Clear(); _moving.Clear(); _squares.Clear(); }
}
