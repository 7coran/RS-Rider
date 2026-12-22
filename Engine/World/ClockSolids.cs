using System.Numerics;
using JoltPhysicsSharp;

namespace Sapien.World;

/// <summary>Where a thing stands and how it is turned, in any way. The three directions have length 1 and right angles between them.</summary>
public readonly record struct Frame(Vector3 Right, Vector3 Up, Vector3 Ahead, Vector3 At)
{
    public Vector3 Turn(Vector3 v) => Right * v.X + Up * v.Y + Ahead * v.Z;
    public Vector3 Back(Vector3 v) => new(Vector3.Dot(v, Right), Vector3.Dot(v, Up), Vector3.Dot(v, Ahead));
    /// <summary>A place of the thing's own space, in the world; and the other way.</summary>
    public Vector3 Out(Vector3 p) => Turn(p) + At;
    public Vector3 In(Vector3 p) => Back(p - At);
}

/// <summary>
/// Solid things that travel by the clock alone, like a city's carts and boats: where each is follows from the tick. So a body can meet them at any
/// tick, also one that is played again, and server and players agree without a word sent. Any number of threads may ask at once; nothing is allocated
/// after a thread's first question.
/// </summary>
public abstract class ClockSolids : IDisposable
{
    /// <summary>How many ticks' places are kept, and how far beyond a thing's own size a body asks about it.</summary>
    const int Kept = 128;
    const float Around = 4f;

    sealed class Moment { public int Tick = int.MinValue; public required Frame[] Frames; public required bool[] There; }

    sealed class Kind { public required Block Block; public required Vector3 Middle; public required float Reach; }

    readonly Moment[] _moments = new Moment[Kept];
    readonly Kind[] _kinds;
    readonly int[] _of;

    /// <param name="kinds">The shapes of each kind of thing, in its own space.</param>
    /// <param name="of">Each thing's kind.</param>
    protected ClockSolids(Shape[][] kinds, int[] of)
    {
        _of = of;
        _kinds = Array.ConvertAll(kinds, Made);
        for (int i = 0; i < Kept; i++) _moments[i] = new() { Frames = new Frame[of.Length], There = new bool[of.Length] };
    }

    static Kind Made(Shape[] shapes)
    {
        var points = new List<Vector3>(); var triangles = new List<IndexedTriangle>();
        foreach (var s in shapes)
        {
            int first = points.Count;
            points.AddRange(s.Points);
            for (int i = 0; i < s.Corners.Length; i += 3) triangles.Add(new(first + s.Corners[i], first + s.Corners[i + 1], first + s.Corners[i + 2], 0, (uint)s.Surface));
        }
        Vector3 low = points[0], high = low;
        foreach (var p in points) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
        return new() { Block = Block.Of(points.ToArray(), triangles.ToArray()), Middle = (low + high) / 2, Reach = (high - low).Length() / 2 };
    }

    public int Count => _of.Length;

    /// <summary>Where a thing is on a tick, worked out from nothing else; false when it is not in the world.</summary>
    protected abstract bool Work(int thing, int tick, out Frame at);

    /// <summary>Where a thing is on a tick; false when it is not in the world.</summary>
    public bool Where(int thing, int tick, out Frame at)
    {
        var m = _moments[(uint)tick % Kept];
        while (true)
        {
            if (Volatile.Read(ref m.Tick) != tick) Fill(m, tick);
            at = m.Frames[thing];
            bool there = m.There[thing];
            // somebody else may have written another tick here meanwhile
            Thread.MemoryBarrier();
            if (Volatile.Read(ref m.Tick) == tick) return there;
        }
    }

    void Fill(Moment m, int tick)
    {
        lock (m)
        {
            if (m.Tick == tick) return;
            Volatile.Write(ref m.Tick, int.MinValue);
            Thread.MemoryBarrier();
            for (int i = 0; i < _of.Length; i++) m.There[i] = Work(i, tick, out m.Frames[i]);
            Volatile.Write(ref m.Tick, tick);
        }
    }

    /// <summary>The few things near one body at one tick, over the still world.</summary>
    sealed class Near : ISolids
    {
        public ISolids Still = null!;
        public int Count;
        public readonly (int thing, Kind kind, Frame at)[] Things = new (int, Kind, Frame)[8];

        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit)
        {
            bool any = Still.Cast(a, b, radius, way, far, out hit);
            return Meet(a, b, radius, way, far, any ? hit.Far / far : float.MaxValue, ref hit) >= 0 || any;
        }

        /// <summary>Which of the things alone is met first, before <paramref name="best"/>, a share of the way; or -1.</summary>
        public int Meet(Vector3 a, Vector3 b, float radius, Vector3 way, float far, float best, ref Touch hit)
        {
            Vector3 at = (a + b) / 2;
            float half = (b - a).Length() / 2, round = half + radius + 0.05f;
            int first = -1;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var t = ref Things[i];
                Vector3 to = t.at.Out(t.kind.Middle) - at;
                float along = Math.Clamp(Vector3.Dot(to, way), 0, far), near = t.kind.Reach + round;
                if ((to - way * along).LengthSquared() > near * near || !t.kind.Block.Cast(Block.Capsule(radius, half * 2), t.at.In(at), t.at.Back(way * far), ref best, out var met)) continue;
                hit = met with { Far = best * far, Normal = t.at.Turn(met.Normal), Point = t.at.Out(met.Point) };
                first = i;
            }
            return first;
        }

        public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Cast(from, from, 0.002f, way, far, out hit);

        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
        {
            int n = Still.Overlap(a, b, radius, into);
            Vector3 at = (a + b) / 2;
            float half = (b - a).Length() / 2, round = half + radius + 0.05f;
            for (int i = 0; i < Count && n < into.Length; i++)
            {
                ref readonly var t = ref Things[i];
                float near = t.kind.Reach + round;
                if ((t.at.Out(t.kind.Middle) - at).LengthSquared() > near * near || !t.kind.Block.Overlap(Block.Capsule(radius, half * 2), t.at.In(at), out var push)) continue;
                push.Way = t.at.Turn(push.Way);
                // whoever arrives inside one comes out at its side, not through the street below
                if (push.Way.Y < -0.3f && push.Depth > 0.3f)
                {
                    var side = at - t.at.Out(t.kind.Middle);
                    side = Vector3.Dot(side, t.at.Right) < 0 ? -t.at.Right : t.at.Right;
                    push = new() { Way = Vector3.Normalize(new(side.X, 0, side.Z)), Depth = 0.1f };
                }
                into[n++] = push;
            }
            return n;
        }

        public bool Ready(Vector3 at, float around) => Still.Ready(at, around);
    }

    [ThreadStatic] static Near? s_near;

    Near? Beside(ISolids still, Vector3 feet, int tick)
    {
        var near = s_near ??= new();
        near.Still = still;
        var m = _moments[(uint)tick % Kept];
        while (true)
        {
            if (Volatile.Read(ref m.Tick) != tick) Fill(m, tick);
            near.Count = 0;
            for (int i = 0; i < _of.Length && near.Count < near.Things.Length; i++)
            {
                if (!m.There[i]) continue;
                var kind = _kinds[_of[i]];
                float reach = kind.Reach + Around;
                Vector3 off = m.Frames[i].At - feet;
                // cheap first: a thing's middle is never farther from its origin than its reach
                if (off.LengthSquared() > 4 * reach * reach || (m.Frames[i].Out(kind.Middle) - feet).LengthSquared() > reach * reach) continue;
                near.Things[near.Count++] = (i, kind, m.Frames[i]);
            }
            Thread.MemoryBarrier();
            if (Volatile.Read(ref m.Tick) == tick) return near.Count > 0 ? near : null;
        }
    }

    [ThreadStatic] static Near? s_along;

    /// <summary>The things a line or a ball meets on its way, however long that is.</summary>
    Near? Along(ISolids still, Vector3 from, Vector3 way, float far, float round, int tick)
    {
        var near = s_along ??= new();
        near.Still = still;
        var m = _moments[(uint)tick % Kept];
        while (true)
        {
            if (Volatile.Read(ref m.Tick) != tick) Fill(m, tick);
            near.Count = 0;
            for (int i = 0; i < _of.Length && near.Count < near.Things.Length; i++)
            {
                if (!m.There[i]) continue;
                var kind = _kinds[_of[i]];
                Vector3 to = m.Frames[i].Out(kind.Middle) - from;
                float reach = kind.Reach + round;
                if ((to - way * Math.Clamp(Vector3.Dot(to, way), 0, far)).LengthSquared() <= reach * reach) near.Things[near.Count++] = (i, kind, m.Frames[i]);
            }
            Thread.MemoryBarrier();
            if (Volatile.Read(ref m.Tick) == tick) return near.Count > 0 ? near : null;
        }
    }

    [ThreadStatic] static WithMovers? s_all;

    /// <summary>The still world with all of the things on a tick, for shots. Good until this thread's next question here.</summary>
    public ISolids All(ISolids still, int tick)
    {
        var all = s_all ??= new(still, this);
        (all.Still, all.Movers, all.Tick) = (still, this, tick);
        return all;
    }

    internal bool Cast(ISolids still, Vector3 a, Vector3 b, float radius, Vector3 way, float far, int tick, out Touch hit) =>
        (Along(still, (a + b) / 2, way, far, radius + (b - a).Length() / 2 + 0.05f, tick) ?? still).Cast(a, b, radius, way, far, out hit);

    /// <summary>The still world with everything that is near a body on a tick. Good until this thread's next question here.</summary>
    public ISolids With(ISolids still, Vector3 feet, int tick) => Beside(still, feet, tick) ?? still;

    /// <summary>Whether somebody who stood here on a tick stood on one of the things, and how far it takes them until the next.</summary>
    public bool Under(ISolids still, Vector3 feet, int tick, out Vector3 moved)
    {
        moved = default;
        if (Beside(still, feet, tick) is not { } near) return false;
        const float Round = 0.3f, Lift = 0.12f, Down = 0.24f;
        var from = feet + Vector3.UnitY * (Round + Lift);
        Touch on = default;
        int stood = near.Meet(from, from, Round, -Vector3.UnitY, Down, float.MaxValue, ref on);
        if (stood < 0 || on.Normal.Y < 0.5f) return false;
        if (still.Cast(from, from, Round, -Vector3.UnitY, Down, out var ground) && ground.Far <= on.Far) return false;
        var (thing, _, was) = near.Things[stood];
        if (!Where(thing, tick + 1, out var now)) return false;
        moved = now.Out(was.In(feet)) - feet;
        // out of the city and back in at the other end: nobody rides along
        return moved.LengthSquared() < 1f;
    }

    public void Dispose() { foreach (var k in _kinds) k.Block.Dispose(); GC.SuppressFinalize(this); }
}

/// <summary>The still world and what travels through it, as it all stands at <see cref="Tick"/>: for the camera, shots and whatever else is asked over any distance.</summary>
public sealed class WithMovers(ISolids still, ClockSolids? movers) : ISolids
{
    public ISolids Still = still;
    public ClockSolids? Movers = movers;
    public int Tick;

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) => Movers != null ? Movers.Cast(Still, a, b, radius, way, far, Tick, out hit) : Still.Cast(a, b, radius, way, far, out hit);
    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Movers != null ? Cast(from, from, 0.002f, way, far, out hit) : Still.Ray(from, way, far, out hit);
    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => (Movers?.With(Still, a, Tick) ?? Still).Overlap(a, b, radius, into);
    public bool Ready(Vector3 at, float around) => Still.Ready(at, around);
}
