using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Sapien.Core;
using StbImageWriteSharp;

namespace Rider.Game;

/// <summary>
/// Where a body can stand off the roads and how high it is there, a quarter of a metre a cell: NAME.walk beside the world file, worked out from the finished level by `Rider walk`.
/// The rules ask it without the level or a card. Every free cell can be walked to from a road; nobody has to know about floors, there is one a cell.
/// </summary>
sealed class Walk
{
    public const float Cell = 0.25f;
    /// <summary>Metres after which <see cref="Room"/> stops counting.</summary>
    public const float Far = 2;
    const int Magic = 0x314B4C57; const short Shut = short.MinValue;
    /// <summary>The highest step a body takes, the deepest it goes down, what it needs over the floor and to each side, and how deep it wades.</summary>
    const float Up = 0.45f, Down = 0.6f, Tall = 1.8f, Body = 0.3f, Wade = 0.4f;

    readonly int _nx, _nz; readonly float _x0, _z0;
    /// <summary>Centimetres for each cell, <see cref="Shut"/> where nobody can stand.</summary>
    readonly short[] _high;
    /// <summary>For each cell the nearest one that is shut, and the nearest that is free; -1 when there is none at all.</summary>
    readonly int[] _shut, _free;

    Walk(int nx, int nz, float x0, float z0, short[] high) { (_nx, _nz, _x0, _z0, _high) = (nx, nz, x0, z0, high); _shut = Nearest(nx, nz, i => high[i] == Shut); _free = Nearest(nx, nz, i => high[i] != Shut); }

    /// <summary>The corners of the grid, x and z. Outside nothing is free.</summary>
    public (Vector2 Lo, Vector2 Hi) Bounds => (new(_x0, _z0), new(_x0 + _nx * Cell, _z0 + _nz * Cell));

    /// <summary>The middle of a body may be here. How wide the body is, <see cref="Room"/> knows.</summary>
    public bool Free(float x, float z) => At(x, z) is >= 0 and var i && _high[i] != Shut;

    /// <summary>For each cell the air over the floor in steps of 5 cm; 0 where there is only sky, or more than 12 m.</summary>
    byte[] _air = [];
    /// <summary>How high the ceiling is over a free place, or null under the sky and where nobody can stand.</summary>
    public float? Roof(float x, float z) => _air.Length > 0 && At(x, z) is >= 0 and var i && _high[i] != Shut && _air[i] > 0 ? _high[i] * 0.01f + _air[i] * 0.05f : null;

    /// <summary>The floor: smooth between free cells, and from the nearest free one where there is none.</summary>
    public float Height(float x, float z)
    {
        float fx = Math.Clamp((x - _x0) / Cell - 0.5f, 0, _nx - 1.01f), fz = Math.Clamp((z - _z0) / Cell - 0.5f, 0, _nz - 1.01f); int i = (int)fx, k = (int)fz, near = _free[(int)(fz + 0.5f) * _nx + (int)(fx + 0.5f)]; fx -= i; fz -= k;
        if (near < 0) return 0; float mine = _high[near] / 100f, sum = 0, all = 0;
        for (int c = 0; c < 4; c++)
        {
            short h = _high[(k + c / 2) * _nx + i + c % 2]; if (h == Shut) continue;
            float w = (c % 2 == 0 ? 1 - fx : fx) * (c / 2 == 0 ? 1 - fz : fz); sum += h / 100f * w; all += w;
        }
        return all > 0.01f ? sum / all : mine;
    }

    /// <summary>Metres to the edge of the nearest cell that is shut, at most <see cref="Far"/>; 0 in one.</summary>
    public float Room(float x, float z) => Toward(x, z).Room;
    /// <summary>The same, and which way that edge lies (length 1, or 0 when nothing is near or one stands in it): sliding along it is moving without that part.</summary>
    public (float Room, Vector2 Way) Toward(float x, float z)
    {
        int at = At(x, z); if (at < 0 || _high[at] == Shut) return (0, default); float best = Far; Vector2 way = default; int cx = at % _nx, cz = at / _nx;
        // the nearest of this cell's middle need not be the nearest from here, but then it is a neighbour's
        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
        {
            if (cx + dx < 0 || cz + dz < 0 || cx + dx >= _nx || cz + dz >= _nz) { best = 0; continue; }
            int s = _shut[(cz + dz) * _nx + cx + dx]; if (s < 0) continue; float lx = _x0 + s % _nx * Cell, lz = _z0 + s / _nx * Cell;
            var to = new Vector2(Math.Clamp(x, lx, lx + Cell) - x, Math.Clamp(z, lz, lz + Cell) - z); float far = to.Length(); if (far < best) (best, way) = (far, far > 1e-5f ? to / far : default);
        }
        return (best, way);
    }

    int At(float x, float z) { int i = (int)MathF.Floor((x - _x0) / Cell), k = (int)MathF.Floor((z - _z0) / Cell); return i < 0 || k < 0 || i >= _nx || k >= _nz ? -1 : k * _nx + i; }

    /// <summary>For each cell the nearest one that is so: two sweeps that hand it on from neighbour to neighbour, right to a small part of a cell.</summary>
    static int[] Nearest(int nx, int nz, Func<int, bool> so)
    {
        var near = new int[nx * nz]; for (int i = 0; i < near.Length; i++) near[i] = so(i) ? i : -1;
        void Try(int i, int x, int z, int dx, int dz)
        {
            if (x + dx < 0 || x + dx >= nx || z + dz < 0 || z + dz >= nz || near[i + dz * nx + dx] is not (>= 0 and var o)) return;
            static int Sq(int a) => a * a; if (near[i] is < 0 and var _ || Sq(o % nx - x) + Sq(o / nx - z) < Sq(near[i] % nx - x) + Sq(near[i] / nx - z)) near[i] = o;
        }
        for (int z = 0; z < nz; z++) { for (int x = 0; x < nx; x++) { int i = z * nx + x; Try(i, x, z, -1, 0); Try(i, x, z, 0, -1); Try(i, x, z, -1, -1); Try(i, x, z, 1, -1); } for (int x = nx - 1; x >= 0; x--) Try(z * nx + x, x, z, 1, 0); }
        for (int z = nz - 1; z >= 0; z--) { for (int x = nx - 1; x >= 0; x--) { int i = z * nx + x; Try(i, x, z, 1, 0); Try(i, x, z, 0, 1); Try(i, x, z, 1, 1); Try(i, x, z, -1, 1); } for (int x = 0; x < nx; x++) Try(z * nx + x, x, z, -1, 0); }
        return near;
    }

    // ---- the file

    static readonly Dictionary<string, Walk?> s_all = [];
    /// <summary>Null when the world has none.</summary>
    public static Walk? Of(string world)
    {
        lock (s_all)
        {
            if (s_all.TryGetValue(world, out var known)) return known; string file = Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".walk");
            return s_all[world] = File.Exists(file) ? Load(file) : null;
        }
    }

    static Walk Load(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file)); if (r.ReadInt32() != Magic) throw new InvalidDataException($"{file}: made by another version of `Rider walk`");
        int nx = r.ReadInt32(), nz = r.ReadInt32(); float x0 = r.ReadSingle(), z0 = r.ReadSingle(); var low = new byte[nx * nz]; var top = new byte[nx * nz]; var high = new short[nx * nz]; var air = new byte[nx * nz];
        using (var from = new BrotliStream(r.BaseStream, CompressionMode.Decompress)) { from.ReadExactly(top); from.ReadExactly(low); if (from.ReadAtLeast(air, air.Length, false) < air.Length) air = []; }
        Guess(nx, high, (i, guess) => { int d = top[i] << 8 | low[i]; return d == 0 ? Shut : (short)(guess + (d - 1 >> 1 ^ -(d - 1 & 1))); }); return new(nx, nz, x0, z0, high) { _air = air };
    }

    void Save(string file)
    {
        var low = new byte[_nx * _nz]; var top = new byte[_nx * _nz]; var high = new short[_nx * _nz];
        Guess(_nx, high, (i, guess) => { if (_high[i] == Shut) return Shut; int d = _high[i] - guess; d = (d << 1 ^ d >> 31) + 1; (top[i], low[i]) = ((byte)(d >> 8), (byte)d); return _high[i]; });
        using var w = new BinaryWriter(File.Create(file)); w.Write(Magic); w.Write(_nx); w.Write(_nz); w.Write(_x0); w.Write(_z0); w.Flush();
        using var to = new BrotliStream(w.BaseStream, CompressionLevel.SmallestSize); to.Write(top); to.Write(low); to.Write(_air);
    }

    /// <summary>Fills the heights one after another; each is told what its neighbours before it let one expect, and only what differs is kept.</summary>
    static void Guess(int nx, short[] high, Func<int, int, short> next)
    {
        int last = 200;
        for (int i = 0; i < high.Length; i++)
        {
            int a = i % nx > 0 ? high[i - 1] : Shut, b = i >= nx ? high[i - nx] : Shut, c = i % nx > 0 && i >= nx ? high[i - nx - 1] : Shut;
            int guess = a == Shut ? b == Shut ? last : b : b == Shut ? a : c == Shut ? (a + b) / 2 : Math.Clamp(a + b - c, Math.Min(a, b), Math.Max(a, b)); high[i] = next(i, guess); if (high[i] != Shut) last = high[i];
        }
    }

    // ---- working it out

    /// <summary>Something solid over a cell, from Lo to Hi. Floor: where one stands on it, NaN when it is too steep.</summary>
    record struct Slab(int Cell, float Lo, float Hi, float Floor);
    /// <summary>A place to stand and the free air over it.</summary>
    readonly record struct Stand(float Floor, float Roof);

    /// <summary>`Rider walk OUT -level DIR [-world NAME]`</summary>
    [Verb("walk")] static int Bake(string[] args)
    {
        string world = Start.Option(args, "-world") ?? "gielinor", level = Town.Find(Start.Option(args, "-level"), world) ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"); var roads = new Roads(Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".world.json"));
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, world + ".level.json"))); float side = text.RootElement.GetProperty("square").GetSingle();
        var items = text.RootElement.GetProperty("items").EnumerateArray().Select(i => { var a = i.GetProperty("at"); return (Model: i.GetProperty("model").GetString()!, Kind: i.GetProperty("kind").GetString(), At: new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle())); }).ToArray();
        var grounds = items.Where(i => i.Kind == "ground").ToArray(); float x0 = grounds.Min(g => g.At.X) - side / 2, z0 = grounds.Min(g => g.At.Z) - side / 2;
        int nx = (int)MathF.Round((grounds.Max(g => g.At.X) + side / 2 - x0) / Cell), nz = (int)MathF.Round((grounds.Max(g => g.At.Z) + side / 2 - z0) / Cell);
        int wide = (int)(side / Cell); var squares = grounds.Select(g => ((int)((g.At.X - x0) / side), (int)((g.At.Z - z0) / side))).ToHashSet();
        var rows = Enumerable.Range(0, nz).Select(_ => new List<Slab>()).ToArray(); var wet = new float[nx * nz]; Array.Fill(wet, float.NegativeInfinity); var boxed = new bool[nx * nz]; var edged = Enumerable.Range(0, nz).Select(_ => new List<Slab>()).ToArray();
        Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = 4 }, item =>
        {
            using var pack = Pack.Open(Path.Combine(level, "packs", item.Model + ".pack"), out string? why) ?? throw new InvalidDataException($"{item.Model}: {why}"); var model = new Model(pack);
            if (item.Kind == "ground") { foreach (var (note, (at, of)) in model.About.Solids.Zip(model.Solids())) for (int t = 0; t + 2 < of.Length; t += 3) if (note.Material == "earth") Solid(at[of[t]] + item.At, at[of[t + 1]] + item.At, at[of[t + 2]] + item.At); else Box(at[of[t]] + item.At, at[of[t + 1]] + item.At, at[of[t + 2]] + item.At); return; }
            var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places)
            {
                var note = model.About.Parts[p]; bool cut = model.About.Materials[note.Material].CutOut > 0; if (Fine(steps, p, note.Errors) is not { } shape) continue; for (int q = 0; q < note.Places; q++) { var r = places[place + q];
                var at = shape.Corners.Select(c => item.At + new Vector3(Vector4.Dot(r.X, new(c.At, 1)), Vector4.Dot(r.Y, new(c.At, 1)), Vector4.Dot(r.Z, new(c.At, 1)))).ToArray();
                for (int t = 0; t + 2 < shape.Triangles.Length; t += 3) if (item.Kind == "water") Water(at[shape.Triangles[t]], at[shape.Triangles[t + 1]], at[shape.Triangles[t + 2]]); else if (cut) Edged(at[shape.Triangles[t]], at[shape.Triangles[t + 1]], at[shape.Triangles[t + 2]]); else Solid(at[shape.Triangles[t]], at[shape.Triangles[t + 1]], at[shape.Triangles[t + 2]]); }
            }
        });
        for (int k = 0; k < nz; k++) rows[k].AddRange(edged[k].Where(e => boxed[k * nx + e.Cell]));
        // lava is nothing but a red on the ground's own picture, which only the photograph of the whole land shows
        if (Photo.Of(Path.Combine(level, "map.png")) is { } photo) { for (int k = 0; k < nz; k++) for (int i = 0; i < nx; i++) if (photo.At(x0 + (i + 0.5f) * Cell, z0 + (k + 0.5f) * Cell) is var (r, g, b) && r > 110 && g * 3 < r && b * 3 < r) for (int c = 0; c < 9; c++) if (i + c % 3 is > 0 and var ox && ox <= nx && k + c / 3 is > 0 and var oz && oz <= nz) wet[(oz - 1) * nx + ox - 1] = 1000; }
        else Console.WriteLine("Without map.png in the level lava can be walked on: `Rider chart` makes it");
        var walk = Around(rows, wet, nx, nz, x0, z0, roads, i => !squares.Contains((i % nx / wide, i / nx / wide))); walk.Save(args[1]); Console.WriteLine($"{args[1]}: {nx} x {nz}, {new FileInfo(args[1]).Length >> 10} KB"); return walk.Told(roads);

        static Level? Fine(Level?[][] steps, int p, float[] errors) { for (int s = 0; s < steps.Length; s++) if (steps[s][p] is { } l && (errors.Length - 1 - s is var e && (e < 0 || e >= errors.Length || errors[e] <= 0.02f) || s == steps.Length - 1 || steps[s + 1][p] == null)) return l; return null; }
        // one triangle, cut along the lines of the grid, so that a wall as thin as paper still fills the cells it runs through
        void Solid(Vector3 a, Vector3 b, Vector3 c) => Cut(a, b, c, (i, k, lo, hi, floor) => { lock (rows[k]) rows[k].Add(new(i, lo, hi, floor)); });
        // leaves let a body through, a fence painted on one flat piece does not: the level's own boxes, which are too thick to be asked for more, know which is which
        void Box(Vector3 a, Vector3 b, Vector3 c) => Cut(a, b, c, (i, k, _, _, _) => boxed[k * nx + i] = true);
        void Edged(Vector3 a, Vector3 b, Vector3 c) => Cut(a, b, c, (i, k, lo, hi, _) => { lock (edged[k]) edged[k].Add(new(i, lo, hi, float.NaN)); });
        void Water(Vector3 a, Vector3 b, Vector3 c) => Cut(a, b, c, (i, k, _, hi, _) => { lock (rows[k]) wet[k * nx + i] = MathF.Max(wet[k * nx + i], hi); });
        void Cut(Vector3 a, Vector3 b, Vector3 c, Action<int, int, float, float, float> put)
        {
            var n = Vector3.Cross(b - a, c - a); float steep = MathF.Abs(n.Y) / MathF.Max(n.Length(), 1e-12f); Span<Vector3> strip = stackalloc Vector3[12], bit = stackalloc Vector3[12], half = stackalloc Vector3[12]; Span<Vector3> whole = [a, b, c];
            int k0 = Math.Max(0, (int)((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - z0) / Cell + 0.01f)), k1 = Math.Min(nz - 1, (int)((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - z0) / Cell - 0.01f));
            for (int k = k0; k <= k1; k++)
            {
                int h = Clip(whole, half, 2, z0 + k * Cell, 1), s = Clip(half[..h], strip, 2, z0 + (k + 1) * Cell, -1); if (s < 3) continue; float lo = float.MaxValue, hi = float.MinValue; for (int i = 0; i < s; i++) { lo = MathF.Min(lo, strip[i].X); hi = MathF.Max(hi, strip[i].X); }
                for (int i = Math.Max(0, (int)((lo - x0) / Cell + 0.01f)); i <= Math.Min(nx - 1, (int)((hi - x0) / Cell - 0.01f)); i++)
                {
                    h = Clip(strip[..s], half, 0, x0 + i * Cell, 1); int m = Clip(half[..h], bit, 0, x0 + (i + 1) * Cell, -1); if (m < 3) continue; float y0 = float.MaxValue, y1 = float.MinValue; for (int j = 0; j < m; j++) { y0 = MathF.Min(y0, bit[j].Y); y1 = MathF.Max(y1, bit[j].Y); }
                    put(i, k, y0, y1, steep < 0.62f ? float.NaN : Math.Clamp(a.Y - (n.X * (x0 + (i + 0.5f) * Cell - a.X) + n.Z * (z0 + (k + 0.5f) * Cell - a.Z)) / n.Y, y0, y1));
                }
            }
        }
        static int Clip(ReadOnlySpan<Vector3> from, Span<Vector3> to, int axis, float at, float sign)
        {
            int n = 0; for (int i = 0; i < from.Length; i++) { Vector3 p = from[i], q = from[(i + 1) % from.Length]; float a = (p[axis] - at) * sign, b = (q[axis] - at) * sign; if (a >= 0) to[n++] = p; if (a < 0 != b < 0) to[n++] = Vector3.Lerp(p, q, a / (a - b)); }
            return n;
        }
    }

    /// <summary>From the roads outwards, over whatever a body can step on.</summary>
    static Walk Around(List<Slab>[] rows, float[] wet, int nx, int nz, float x0, float z0, Roads roads, Func<int, bool> outside)
    {
        var stands = new Stand[nx * nz][]; var floors = new Stand[nx * nz][];
        Parallel.For(0, nz, k =>
        {
            var row = rows[k]; row.Sort((a, b) => a.Cell != b.Cell ? a.Cell.CompareTo(b.Cell) : a.Lo.CompareTo(b.Lo)); var piles = new List<Slab>(); int at = 0;
            for (int i = 0; i < nx; i++)
            {
                piles.Clear();
                for (; at < row.Count && row[at].Cell == i; at++)
                {
                    var s = row[at]; if (piles.Count == 0 || s.Lo > piles[^1].Hi + 0.02f) { piles.Add(s); continue; }
                    // what lies together is one: its floor is the highest, and a small edge above that is stepped over
                    var p = piles[^1]; float floor = float.IsNaN(p.Floor) ? s.Floor : float.IsNaN(s.Floor) ? p.Floor : MathF.Max(p.Floor, s.Floor); piles[^1] = new(i, p.Lo, MathF.Max(p.Hi, s.Hi), floor);
                }
                var here = new List<Stand>(); var any = new List<Stand>(); float water = wet[k * nx + i];
                for (int p = 0; p < piles.Count; p++)
                {
                    float floor = piles[p].Floor; int q = p + 1; while (q < piles.Count && float.IsNaN(piles[q].Floor) && piles[q].Hi - floor <= Up) q++; float roof = q < piles.Count ? piles[q].Lo : 1000; if (float.IsNaN(floor) || piles[p].Hi - floor > Up) continue; any.Add(new(floor, floor + 1000)); if (roof - floor < Tall || water - floor > Wade) continue; here.Add(new(floor, roof));
                }
                (stands[k * nx + i], floors[k * nx + i]) = ([.. here], [.. any]);
            }
        });
        // the outermost metre, and what lies beside a square that is missing, is no place to be
        var ends = Nearest(nx, nz, outside); for (int i = 0; i < stands.Length; i++) if (Math.Min(Math.Min(i % nx, i / nx), Math.Min(nx - 1 - i % nx, nz - 1 - i / nx)) < 4 || ends[i] >= 0 && Math.Max(Math.Abs(ends[i] % nx - i % nx), Math.Abs(ends[i] / nx - i / nx)) <= 4) stands[i] = [];
        // our own signposts, gate leaves and stall, as Placed.Clear measures them
        foreach (var thing in Placed.Read())
        {
            float turn = thing.Yaw * MathF.PI / 180; bool post = thing.Model.Contains("signpost"), gate = thing.Model.Contains("gate"); var half = post ? new Vector2(0.1f) : gate ? new(2.35f, 2) : new(1.33f, 0.72f);
            for (float x = -half.X; x <= half.X; x += 0.05f) for (float z = gate ? 0 : -half.Y; z <= half.Y; z += 0.05f)
            {
                if (gate && MathF.Abs(MathF.Abs(x) - 2 - z * 0.175f) > 0.06f) continue; var e = new Vector2(x, z) * thing.Size;
                if (At(new(thing.At.X + e.X * MathF.Cos(turn) + e.Y * MathF.Sin(turn), 0, thing.At.Z + e.Y * MathF.Cos(turn) - e.X * MathF.Sin(turn))) is >= 0 and var i) stands[i] = [];
            }
        }
        var on = new Stand[nx * nz]; var state = new byte[nx * nz]; int forced = 0, rough = 0, steep = 0, tight = 0; var road = new List<int>();
        // where one rides, one walks: doors and gates are solid in the level, though the roads lead through them. The file's own heights are up to a metre off on bridges, so the floor is followed along the middle
        foreach (var r in roads.All)
        {
            float mid = float.NaN, was = 0; int lost = 0;
            for (float along = 0; along <= r.Length + 0.04f; along += 0.05f)
            {
                var (at, ahead) = r.Where(along); var (left, right) = r.Room(along); var side = Vector3.Normalize(new Vector3(ahead.Z, 0, -ahead.X)); int here = At(at);
                if (!float.IsNaN(mid)) mid += lost > 0 ? at.Y - was : 0; was = at.Y; var floor = here < 0 ? null : Closest(stands[here], at.Y, 0.3f) ?? (float.IsNaN(mid) || lost > 20 ? Closest(stands[here], at.Y, 1.6f) : Closest(floors[here], mid, 0.3f));
                (mid, lost) = floor is { } f ? (f.Floor, 0) : (float.IsNaN(mid) ? at.Y : mid, lost + 1);
                foreach (var (way, room) in new[] { (-1f, left), (1f, right) })
                {
                    // outwards, for the ground may slope across
                    float last = mid;
                    for (float off = 0; off <= room + Spare + 0.01f; off += 0.05f)
                    {
                        int i = At(at + side * off * way); if (i < 0) continue; if (state[i] != 0) { last = on[i].Floor; continue; }
                        if (Closest(stands[i], last, Up) is { } s) on[i] = s; else if (off > room + 0.06f) continue; else { on[i] = Closest(floors[i], last, Up) ?? new(last, last + 1000); forced++; }
                        last = on[i].Floor; state[i] = Road; road.Add(i);
                    }
                }
            }
        }
        // no road goes up a parapet or a rock: where one stands beside its middle, or right on it as at the Edgeville bridge, the floor there rises no faster than a step a cell from the road around it
        var low = new PriorityQueue<int, float>(road.Select(i => (i, on[i].Floor)));
        while (low.TryDequeue(out int i, out float floor)) if (floor <= on[i].Floor) foreach (int o in Beside(i, nx, nz)) if (state[o] == Road && on[o].Floor > floor + Up) { on[o] = new(floor + Up - 0.01f, floor + 1000); rough++; low.Enqueue(o, on[o].Floor); }
        int At(Vector3 p) { int x = (int)MathF.Floor((p.X - x0) / Cell), z = (int)MathF.Floor((p.Z - z0) / Cell); return x < 0 || z < 0 || x >= nx || z >= nz ? -1 : z * nx + x; }
        Stand? Closest(Stand[] of, float to, float within) { Stand? best = null; foreach (var s in of) if (MathF.Abs(s.Floor - to) < within) (best, within) = (s, MathF.Abs(s.Floor - to)); return best; }
        Flood();
        // two free cells side by side can be walked between, so where they were reached on two ways, one far over the other, the upper one's edge is shut
        for (bool more = true; more;) { more = false; for (int i = 0; i < state.Length; i++) if (state[i] == Open) foreach (int o in Beside(i, nx, nz)) if (state[o] != 0 && on[i].Floor - on[o].Floor > Down || state[o] == Road && on[o].Floor - on[i].Floor > Down) { (state[i], more) = (0, true); stands[i] = []; steep++; break; } }
        Flood();
        // nor is there a use for gaps no body fits through, or for what lies behind them
        var shut = Nearest(nx, nz, i => state[i] == 0); var fits = new bool[nx * nz]; var next = new Queue<int>(); bool Wide(int i) => shut[i] < 0 || MathF.Sqrt(Sq(shut[i] % nx - i % nx) + Sq(shut[i] / nx - i / nx)) * Cell - Cell / 2 >= Body; static float Sq(int a) => a * a;
        foreach (int i in road) { fits[i] = true; next.Enqueue(i); }
        while (next.TryDequeue(out int i)) foreach (int o in Beside(i, nx, nz)) if (!fits[o] && state[o] != 0 && Wide(o)) { fits[o] = true; next.Enqueue(o); }
        var kept = Nearest(nx, nz, i => fits[i]); for (int i = 0; i < state.Length; i++) if (state[i] == Open && (kept[i] < 0 || Sq(kept[i] % nx - i % nx) + Sq(kept[i] / nx - i / nx) > 2.1f)) { state[i] = 0; tight++; }
        Array.Clear(fits); foreach (int i in road) { fits[i] = true; next.Enqueue(i); } while (next.TryDequeue(out int i)) foreach (int o in Beside(i, nx, nz)) if (!fits[o] && state[o] != 0) { fits[o] = true; next.Enqueue(o); }
        for (int i = 0; i < state.Length; i++) if (!fits[i]) state[i] = 0;
        Console.WriteLine($"{road.Count} cells of road, {forced} of them through something solid, {rough} made lower; shut: {steep} at edges, {tight} too narrow");
        return new(nx, nz, x0, z0, [.. on.Select((s, i) => state[i] == 0 ? Shut : (short)MathF.Round(s.Floor * 100))]) { _air = [.. on.Select((s, i) => state[i] == 0 || s.Roof - s.Floor > 12.7f ? (byte)0 : (byte)MathF.Max(1, (s.Roof - s.Floor) / 0.05f))] };

        void Flood()
        {
            for (int i = 0; i < state.Length; i++) if (state[i] == Open) state[i] = 0; var next = new Queue<int>(road);
            while (next.TryDequeue(out int i)) foreach (int o in Beside(i, nx, nz))
            {
                if (state[o] != 0) continue; var here = on[i]; float near = float.MaxValue;
                foreach (var s in stands[o]) if (s.Floor - here.Floor is <= Up and >= -Down && MathF.Min(s.Roof, here.Roof) - MathF.Max(s.Floor, here.Floor) >= Tall && MathF.Abs(s.Floor - here.Floor) < near) (on[o], near) = (s, MathF.Abs(s.Floor - here.Floor));
                if (near < float.MaxValue) { state[o] = Open; next.Enqueue(o); }
            }
        }
    }
    const byte Road = 1, Open = 2; /// <summary>Metres beside where a rider's middle can be that are free as well: the road file keeps 0.4 for the rider.</summary>
    const float Spare = 0.2f;
    static IEnumerable<int> Beside(int i, int nx, int nz) { int x = i % nx, z = i / nx; if (x > 0) yield return i - 1; if (x < nx - 1) yield return i + 1; if (z > 0) yield return i - nx; if (z < nz - 1) yield return i + nx; }

    /// <summary>The level's own map (`Rider chart`), and beside it where its corner lies and how many dots a metre has.</summary>
    sealed record Photo(byte[] Dots, int Wide, int High, float X, float Z, float Fine)
    {
        public static Photo? Of(string file)
        {
            if (!File.Exists(file)) return null; using var f = File.OpenRead(file); var map = StbImageSharp.ImageResult.FromStream(f, StbImageSharp.ColorComponents.RedGreenBlueAlpha); var n = File.ReadAllText(Path.ChangeExtension(file, ".txt")).Split(' ').Select(float.Parse).ToArray();
            return new(map.Data, map.Width, map.Height, n[0], n[1], n[2]);
        }
        public (int R, int G, int B)? At(float x, float z) { int i = (int)((x - X) * Fine), k = (int)((z - Z) * Fine), m = (k * Wide + i) * 4; return i < 0 || k < 0 || i >= Wide || k >= High ? null : (Dots[m], Dots[m + 1], Dots[m + 2]); }
    }

    // ---- is it right

    /// <summary>`Rider walk-check [-world NAME]`</summary>
    [Verb("walk-check")] static int Check(string[] args) { var (walk, roads) = Asked(args); return walk.Told(roads); }
    static (Walk, Roads) Asked(string[] args) { string world = Start.Option(args, "-world") ?? "gielinor"; return (Start.Option(args, "-walk") is { } file ? Load(file) : Of(world) ?? throw new FileNotFoundException($"Content/world/{world}.walk: `Rider walk` makes it"), new Roads(Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".world.json"))); }

    int Told(Roads roads)
    {
        int bad = 0, points = 0; float off = 0, narrow = Far; Vector3 offAt = default, narrowAt = default;
        foreach (var r in roads.All)
        {
            foreach (var p in r.Points) { points++; if (!Free(p.X, p.Z)) { bad++; Console.WriteLine($"FAIL the road {roads.Nodes[r.From]} > {roads.Nodes[r.To]} is shut at {p:0.0}"); } else { if (MathF.Abs(Height(p.X, p.Z) - p.Y) > off) (off, offAt) = (MathF.Abs(Height(p.X, p.Z) - p.Y), p); if (Room(p.X, p.Z) < narrow) (narrow, narrowAt) = (Room(p.X, p.Z), p); } }
            for (float a = 0; a < r.Length; a += 0.25f) { var (at, ahead) = r.Where(a); var (left, right) = r.Room(a); var side = Vector3.Normalize(new Vector3(ahead.Z, 0, -ahead.X)); for (float o = -left; o <= right; o += 0.1f) { var p = at + side * o; if (At(p.X, p.Z) >= 0 && !Free(p.X, p.Z)) { bad++; Console.WriteLine($"FAIL {roads.Nodes[r.From]} > {roads.Nodes[r.To]} is shut {o:0.0} beside its middle at {p:0.0}"); } } }
        }
        float away = 0, wrong = 0; string who = ""; foreach (var s in roads.Spots) { int near = _free[Math.Max(0, At(s.At.X, s.At.Z))]; float far = near < 0 ? 999 : Vector2.Distance(new(s.At.X, s.At.Z), new(_x0 + (near % _nx + 0.5f) * Cell, _z0 + (near / _nx + 0.5f) * Cell)); if (far > s.Reach) { bad++; Console.WriteLine($"FAIL nobody can stand within {s.Reach:0.0} m of {s.Id}: {far:0.0} m"); } else if (far > away) (away, who) = (far, s.Id); }
        int free = _high.Count(h => h != Shut), step = 0, where = 0, lone = 0; for (int i = 0; i < _high.Length; i++) if (_high[i] != Shut) foreach (int o in Beside(i, _nx, _nz)) if (_high[o] != Shut && _high[i] - _high[o] > step) (step, where) = (_high[i] - _high[o], i);
        // all of it hangs together
        var been = new bool[_high.Length]; var next = new Queue<int>(); int first = At(roads.At[roads.Start].X, roads.At[roads.Start].Z); been[first] = true; next.Enqueue(first); while (next.TryDequeue(out int i)) foreach (int o in Beside(i, _nx, _nz)) if (_high[o] != Shut && !been[o]) { been[o] = true; next.Enqueue(o); }
        for (int i = 0; i < _high.Length; i++) if (_high[i] != Shut && !been[i]) lone++;
        // Room asks few cells; here it is held against all of them
        var dice = new Random(1); for (int n = 0; n < 20000; n++)
        {
            float x = _x0 + dice.NextSingle() * _nx * Cell, z = _z0 + dice.NextSingle() * _nz * Cell; if (!Free(x, z)) continue; int at = At(x, z); float near = Far;
            for (int dz = -9; dz <= 9; dz++) for (int dx = -9; dx <= 9; dx++) if (at % _nx + dx is >= 0 and var i && i < _nx && at / _nx + dz is >= 0 and var k && k < _nz && _high[k * _nx + i] == Shut) { float lx = _x0 + i * Cell, lz = _z0 + k * Cell; near = MathF.Min(near, Vector2.Distance(new(x, z), new(Math.Clamp(x, lx, lx + Cell), Math.Clamp(z, lz, lz + Cell)))); }
            wrong = MathF.Max(wrong, MathF.Abs(near - Room(x, z)));
        }
        if (wrong > 0.05f) { bad++; Console.WriteLine($"FAIL Room is {wrong:0.00} m wrong"); }
        Console.WriteLine($"{points} points of roads, at most {off:0.00} m over or under the floor ({offAt:0.0}), at least {narrow:0.00} m to the next wall ({narrowAt:0.0}); {roads.Spots.Length} spots, at most {away:0.0} m from a free cell ({who})");
        Console.WriteLine($"{100f * free / _high.Length:0.0} % free, {free * Cell * Cell:0} m2; highest step {step / 100f:0.00} m at {_x0 + where % _nx * Cell:0.0} {_z0 + where / _nx * Cell:0.0}; {lone} free cells hang together with nothing; Room at most {wrong:0.000} m wrong"); Console.WriteLine(bad == 0 ? "ok" : $"{bad} wrong"); return bad == 0 ? 0 : 1;
    }

    /// <summary>`Rider walk-map OUT.png [-world NAME] [-over MAP.png]`: a dot a cell, z downwards as on the level's own map; over that map, what is shut is red.</summary>
    [Verb("walk-map")] static int Map(string[] args)
    {
        var (w, roads) = Asked(args); var dots = new byte[w._nx * w._nz * 4]; void Dot(float x, float z, int size, byte r, byte g, byte b) { for (int dz = -size; dz <= size; dz++) for (int dx = -size; dx <= size; dx++) if (w.At(x + dx * Cell, z + dz * Cell) is >= 0 and var i) (dots[i * 4], dots[i * 4 + 1], dots[i * 4 + 2]) = (r, g, b); }
        for (int i = 0; i < w._high.Length; i++)
        {
            int h = w._high[i]; dots[i * 4 + 3] = 255; if (h == Shut) { (dots[i * 4], dots[i * 4 + 1], dots[i * 4 + 2]) = (38, 34, 46); continue; }
            // light from the west shows what rises
            int rise = i % w._nx > 0 && w._high[i - 1] != Shut ? h - w._high[i - 1] : 0; int c = Math.Clamp(150 + rise * 4 + h / 12, 60, 235); (dots[i * 4], dots[i * 4 + 1], dots[i * 4 + 2]) = ((byte)(c * 0.75f), (byte)c, (byte)(c * 0.6f));
        }
        if (Start.Option(args, "-over") is { } under && Photo.Of(under) is { } photo) for (int i = 0; i < w._high.Length; i++)
            if (photo.At(w._x0 + (i % w._nx + 0.5f) * Cell, w._z0 + (i / w._nx + 0.5f) * Cell) is var (r, g, b)) { bool no = w._high[i] == Shut; float dim = no ? 0.45f : 1; (dots[i * 4], dots[i * 4 + 1], dots[i * 4 + 2]) = ((byte)(r * dim + (no ? 130 : 0)), (byte)(g * dim), (byte)(b * dim)); }
        foreach (var r in roads.All) for (float a = 0; a < r.Length; a += Cell) { var p = r.Where(a).At; Dot(p.X, p.Z, 0, 240, 190, 60); }
        foreach (var s in roads.Spots) Dot(s.At.X, s.At.Z, 2, 230, 60, 60);
        using var to = File.Create(args[1]); new ImageWriter().WritePng(dots, w._nx, w._nz, ColorComponents.RedGreenBlueAlpha, to); return 0;
    }
}
