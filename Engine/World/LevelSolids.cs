using System.Numerics;
using System.Runtime.InteropServices;
using JoltPhysicsSharp;
using JoltShape = JoltPhysicsSharp.Shape;

namespace Sapien.World;

/// <summary>
/// A level's collision, loaded by district on threads of its own. A server calls <see cref="LoadAll"/>; a player's game calls
/// <see cref="Follow"/> every tick. Each district is a small world by itself, asked in a fixed order, so answers never depend on
/// what was loaded first, and one can come or go while others are being asked.
/// </summary>
public sealed class LevelSolids : ISolids, IDisposable
{
    /// <summary>Stands for a district with nothing solid in it.</summary>
    static readonly Block s_empty = new() { System = null!, Mesh = null!, Body = default };

    /// <summary>How long a dropped district is kept, in case a thread is still asking it.</summary>
    const long KeepMs = 5000;

    readonly Level _level;
    public Level Level => _level;
    readonly DistrictInfo[] _info;
    readonly Block?[] _blocks;
    /// <summary>For each square of the level, the districts that reach into it, lowest first.</summary>
    readonly int[][] _near;
    readonly float _x, _z, _size;
    readonly int _nx, _nz;

    readonly object _lock = new();
    readonly bool[] _busy;
    /// <summary>For each building, whether it is there in this run.</summary>
    readonly bool[] _there;
    readonly List<int> _wanted = [];
    readonly List<Block> _dropped = [];
    readonly (float when, int district)[] _order;
    readonly Thread[] _threads;
    bool _stop;
    Exception? _failed;

    /// <summary>Districts in memory now.</summary>
    public int Loaded { get { int n = 0; foreach (var b in _blocks) if (b != null) n++; return n; } }

    /// <param name="chosen">What this run has of the things that are only there in some ("Library:2", see <see cref="Building.When"/>).
    /// Left out: the first arrangement of everything.</param>
    /// <param name="loose">Buildings of this kind are left out, because they can change: see <see cref="MovingSolids"/>.</param>
    public LevelSolids(Level level, int threads = 2, IReadOnlySet<string>? chosen = null, string? loose = null)
    {
        _level = level;
        _there = Array.ConvertAll(level.Head.Buildings, b => (loose == null || b.Kind != loose) && (b.When.Length == 0 || (chosen?.Contains(b.When) ?? b.When.EndsWith(":1", StringComparison.Ordinal))));
        _info = level.Head.Districts;
        _blocks = new Block?[_info.Length];
        _busy = new bool[_info.Length];
        _order = new (float, int)[_info.Length];
        (_x, _z, _size, _nx, _nz) = (level.Head.X, level.Head.Z, level.DistrictSize, level.Head.DistrictsX, level.Head.DistrictsZ);
        var near = new List<int>[_info.Length];
        for (int i = 0; i < near.Length; i++) near[i] = [];
        for (int i = 0; i < _info.Length; i++)
            for (int z = Row(_info[i].Low.Z); z <= Row(_info[i].High.Z); z++)
                for (int x = Column(_info[i].Low.X); x <= Column(_info[i].High.X); x++) near[z * _nx + x].Add(i);
        _near = Array.ConvertAll(near, l => l.ToArray());
        _threads = new Thread[threads];
        for (int i = 0; i < threads; i++)
        {
            _threads[i] = new Thread(Work) { IsBackground = true, Name = "districts", Priority = ThreadPriority.BelowNormal };
            _threads[i].Start();
        }
    }

    int Column(float x) => Math.Clamp((int)((x - _x) / _size), 0, _nx - 1);
    int Row(float z) => Math.Clamp((int)((z - _z) / _size), 0, _nz - 1);

    // ---------------------------------------------------------------- loading

    /// <summary>Loads the whole level and waits for it.</summary>
    public void LoadAll() => Parallel.For(0, _info.Length, () => new District(), (i, _, d) => { Load(i, d); return d; }, _ => { });

    /// <summary>Loads what is within <paramref name="around"/> metres and waits for it: for arriving somewhere new.</summary>
    public void LoadAt(Vector3 at, float around)
    {
        var d = new District();
        for (int i = 0; i < _info.Length; i++) if (Away(i, at) <= around) Load(i, d);
    }

    /// <summary>
    /// Call every tick with where the player is and how fast they go. Asks for everything within <paramref name="around"/> metres of
    /// their path over the next <paramref name="ahead"/> seconds, what they reach first first, and drops what lies well behind.
    /// </summary>
    public void Follow(Vector3 at, Vector3 velocity, float around = 160f, float ahead = 4f)
    {
        velocity.Y = 0;
        float speed = velocity.Length();
        int steps = 1 + (int)(speed * ahead / (_size * 0.5f)), n = 0;
        long now = Environment.TickCount64;
        lock (_lock)
        {
            if (_failed != null) throw new InvalidOperationException("a district could not be loaded", _failed);
            for (int i = 0; i < _info.Length; i++)
            {
                float when = float.MaxValue, least = float.MaxValue;
                for (int k = 0; k <= steps; k++)
                {
                    float t = ahead * k / steps, away = Away(i, at + velocity * t);
                    least = MathF.Min(least, away);
                    if (away <= around) when = MathF.Min(when, t * MathF.Max(speed, 1f) + away);
                }
                if (_blocks[i] is { } b)
                {
                    if (least <= around + _size) continue;
                    Volatile.Write(ref _blocks[i], null);
                    if (b != s_empty) { b.Left = now; _dropped.Add(b); }
                }
                else if (when < float.MaxValue && !_busy[i]) _order[n++] = (when, i);
            }
            _wanted.Clear();
            if (n > 0)
            {
                Array.Sort(_order, 0, n);
                for (int i = n - 1; i >= 0; i--) _wanted.Add(_order[i].district); // the last one is the most urgent
                Monitor.PulseAll(_lock);
            }
            for (int i = _dropped.Count - 1; i >= 0; i--)
                if (now - _dropped[i].Left > KeepMs) { Free(_dropped[i]); _dropped.RemoveAt(i); }
        }
    }

    /// <summary>Metres sideways from a spot to a district's box.</summary>
    float Away(int i, Vector3 at)
    {
        float x = MathF.Max(0, MathF.Max(_info[i].Low.X - at.X, at.X - _info[i].High.X)), z = MathF.Max(0, MathF.Max(_info[i].Low.Z - at.Z, at.Z - _info[i].High.Z));
        return MathF.Sqrt(x * x + z * z);
    }

    void Work()
    {
        var d = new District();
        while (true)
        {
            int i;
            lock (_lock)
            {
                while (_wanted.Count == 0 && !_stop) Monitor.Wait(_lock);
                if (_stop) return;
                i = _wanted[^1];
                _wanted.RemoveAt(_wanted.Count - 1);
                if (_blocks[i] != null || _busy[i]) continue;
                _busy[i] = true;
            }
            try { Load(i, d); }
            catch (Exception e) { lock (_lock) _failed = e; return; }
            lock (_lock) _busy[i] = false;
        }
    }

    void Load(int i, District d)
    {
        if (Volatile.Read(ref _blocks[i]) != null) return;
        _level.Read(i, d);
        var b = Stand(d, _level.Corner(i), _level.Head.Cell);
        if (Interlocked.CompareExchange(ref _blocks[i], b, null) != null) Free(b); // somebody else was quicker
    }

    [ThreadStatic] static Vector3[]? s_points;
    [ThreadStatic] static IndexedTriangle[]? s_triangles;

    Block Stand(District d, Vector3 corner, float cell)
    {
        int most = d.Columns * d.Rows + d.Vertices, mostTriangles = Math.Max(0, d.Columns - 1) * Math.Max(0, d.Rows - 1) * 2 + d.Triangles;
        if (s_points == null || s_points.Length < most) s_points = new Vector3[most + most / 4];
        if (s_triangles == null || s_triangles.Length < mostTriangles) s_triangles = new IndexedTriangle[mostTriangles + mostTriangles / 4];
        var v = s_points; var t = s_triangles;
        int nv = 0, nt = 0;
        for (int z = 0; z < d.Rows; z++)
            for (int x = 0; x < d.Columns; x++) v[nv++] = new(corner.X + x * cell, d.Heights[z * d.Columns + x], corner.Z + z * cell);
        for (int z = 0; z < d.Rows - 1; z++)
            for (int x = 0; x < d.Columns - 1; x++)
            {
                int a = z * d.Columns + x;
                uint s = (uint)d.Surfaces[a];
                t[nt++] = new(a, a + d.Columns, a + 1, 0, s);
                t[nt++] = new(a + 1, a + d.Columns, a + d.Columns + 1, 0, s);
            }
        int fromVertex = 0, fromCorner = 0;
        foreach (ref readonly var p in d.Piece.AsSpan(0, d.Pieces))
        {
            if ((p.Flags & Piece.Solid) != 0 && ((uint)p.Building >= _there.Length || _there[p.Building]))
            {
                d.Vertex.AsSpan(fromVertex, p.Vertices).CopyTo(v.AsSpan(nv));
                for (int k = fromCorner; k < fromCorner + p.Triangles * 3; k += 3)
                    t[nt++] = new(nv + d.Corner[k], nv + d.Corner[k + 1], nv + d.Corner[k + 2], 0, (uint)p.Surface);
                nv += p.Vertices;
            }
            fromVertex += p.Vertices;
            fromCorner += p.Triangles * 3;
        }
        return nt == 0 ? s_empty : Block.Of(v.AsSpan(0, nv), t.AsSpan(0, nt));
    }

    static void Free(Block b) { if (b != s_empty) b.Dispose(); }

    public void Dispose()
    {
        lock (_lock) { _stop = true; Monitor.PulseAll(_lock); }
        foreach (var t in _threads) t.Join();
        foreach (var b in _dropped) Free(b);
        for (int i = 0; i < _blocks.Length; i++) if (Interlocked.Exchange(ref _blocks[i], null) is { } b) Free(b);
    }

    // ---------------------------------------------------------------- asking

    /// <summary>The districts that may matter to this box: those of its square, or all of them when it spans several.</summary>
    ReadOnlySpan<int> Around(Vector3 low, Vector3 high)
    {
        int x = Column(low.X), z = Row(low.Z);
        return x == Column(high.X) && z == Row(high.Z) ? _near[z * _nx + x] : _all ??= Enumerable.Range(0, _info.Length).ToArray();
    }
    int[]? _all;

    bool Meets(int i, Vector3 low, Vector3 high)
    {
        Vector3 a = _info[i].Low, b = _info[i].High;
        return low.X <= b.X && high.X >= a.X && low.Z <= b.Z && high.Z >= a.Z && low.Y <= b.Y && high.Y >= a.Y;
    }

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit)
    {
        hit = default;
        Vector3 at = (a + b) / 2, size = Vector3.Abs(b - a) / 2 + new Vector3(radius + 0.05f), move = way * far;
        Vector3 low = Vector3.Min(at, at + move) - size, high = Vector3.Max(at, at + move) + size;
        var shape = Block.Capsule(radius, (b - a).Length());
        float best = float.MaxValue;
        foreach (int i in Around(low, high))
        {
            if (!Meets(i, low, high) || Volatile.Read(ref _blocks[i]) is not { } block || block == s_empty) continue;
            if (block.Cast(shape, at, move, ref best, out var met)) hit = met with { Far = best * far };
        }
        return best < float.MaxValue;
    }

    /// <summary>2 mm thick: an exact line slips through the seams between touching roofs and walls, and bodies then hang there without ground.</summary>
    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Cast(from, from, 0.002f, way, far, out hit);

    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
    {
        Vector3 at = (a + b) / 2, size = Vector3.Abs(b - a) / 2 + new Vector3(radius + 0.05f), low = at - size, high = at + size;
        var shape = Block.Capsule(radius, (b - a).Length());
        int n = 0;
        foreach (int i in Around(low, high))
        {
            if (n == into.Length) break;
            if (!Meets(i, low, high) || Volatile.Read(ref _blocks[i]) is not { } block || block == s_empty) continue;
            if (block.Overlap(shape, at, out into[n])) n++;
        }
        return n;
    }

    public bool Ready(Vector3 at, float around)
    {
        Vector3 low = at - new Vector3(around, 0, around), high = at + new Vector3(around, 0, around);
        foreach (int i in Around(low, high))
        {
            Vector3 a = _info[i].Low, b = _info[i].High;
            if (low.X <= b.X && high.X >= a.X && low.Z <= b.Z && high.Z >= a.Z && Volatile.Read(ref _blocks[i]) == null) return false;
        }
        return true;
    }
}
