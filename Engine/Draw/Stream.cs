using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Core;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>One thing as rays meet it: its number among the objects, its triangles, and where it stands.</summary>
readonly record struct RayPlace(uint Object, uint Triangles, uint TriangleCount, uint Material, Pose At);
/// <summary>What stood at Off is gone, Rays stand at On.</summary>
readonly record struct RayNews(uint Off, uint On, RayPlace[] Rays);

/// <summary>
/// Draws a level (Core.LevelNote) that is larger than the card. The simple shapes of whole buildings are always there; the parts of a building come in steps
/// from coarse to fine as the camera nears, and leave when their room is wanted for something else.
///
/// One thread of its own decides, reads, unpacks and copies, on the card's copy queue where it has one. The frame only switches things on and off: it copies
/// the bounds of what has arrived (24 bytes an object) and clears those of what it replaces, both before anything is picked, so nothing is ever missing or
/// there twice. Room is given back once no frame in flight can still read it.
///
/// It never fails for lack of room: then everything is taken a little coarser (<see cref="Squeeze"/>) until it fits.
/// </summary>
sealed unsafe class Stream : IDisposable
{
    /// <summary>How much further than needed a level is fetched, and how much further still before it is let go.</summary>
    const float Early = 1.15f, Late = 1.4f;
    const float Pixel = 1 / 1080f;
    /// <summary>Half of the staging room: what one copy carries at most.</summary>
    const ulong Load = 8 << 20;
    /// <summary>So many loads are on their way at once.</summary>
    const int Under = 8;
    /// <summary>What one look round fetches at most: so many pieces, or so many packed bytes.</summary>
    const int Together = 64, TogetherBytes = 1 << 20;
    /// <summary>What a frame copies of new bounds at most, in bytes, unless one thing alone is more.</summary>
    const int Switch = 512 << 10;

    /// <summary>Metres: the light doesn't miss what is smaller, and there is a lot of it.</summary>
    const float SmallestForRays = 0.3f;
    /// <summary>Metres that what rays meet may be off by, as the bake counts it, which is far more than most of its corners move.</summary>
    const float RoughForRays = 0.03f;
    /// <summary>Both for each metre from the camera: how far off it may be there, and how small a thing rays pass by.</summary>
    const float RoughWithRays = 0.002f, SmallWithRays = 0.01f;

    /// <summary>One run in each kind of room: where it starts and how long it is.</summary>
    record struct Run(uint Vertex, uint Cluster, uint Corner, uint Triangle, uint Vertices, uint Clusters, uint Corners, uint Triangles);

    sealed class Piece
    {
        /// <summary>One run for all its shapes, or one for each where no gap is long enough for all: a cathedral that comes late finds only small ones.</summary>
        public Run[] Runs = [];
        public Shape?[] Shapes = [];
    }

    sealed class Thing
    {
        public required Model Model;
        public Place[] Places = [];
        public uint[] Materials = [];
        public Piece? Far;
        public Piece?[] Steps = [];
        /// <summary>For each step that may be there: the nearest distance at which it is enough, before the camera's opening and the item's stretch.</summary>
        public float[] Enough = [];
        public float PartsWithin;
        /// <summary>With so many of the steps there, from none on, the distance from which the simple shapes are enough.</summary>
        public float[] FarEnough = [];
        /// <summary>How many of the first steps are finer simple shapes, which take the parts' place from close by to far away.</summary>
        public int Middle;
        /// <summary>What a step takes of each kind of room; -1 is the simple shape that is always here.</summary>
        public int[] Count(int step) => step < 0 ? Model.About.Counts[^1] : step < Middle ? Model.About.Counts[step + Model.Steps] : Model.About.Counts[step - Middle];
        public int Have, Want;
        /// <summary>By section: what each of its shapes takes of each kind of room, once it has been read.</summary>
        public readonly Dictionary<string, (uint vertices, uint clusters, uint corners, uint triangles)[]> Sizes = [];
        public float Urgency;
        public readonly List<int> Items = [];
    }

    struct Item
    {
        public Pose At;
        public Vector3 Middle;
        public float Radius, Stretch, Far, Rough;
        public int Thing, Shown, Number;             // Shown: -1 nothing, 0 the simple shape alone, 1 and on the steps up to that one
        public uint First, Count, Group, Groups, Flags;
        public Vector3 Lo, Hi;                       // round all that is in the lists for it
        public float Off;                            // how far the finest shape in the lists may be from the true one, in metres
        public float RaysFrom;                       // how far away the camera was when its shapes for rays were chosen
    }

    /// <summary>One switch in the lists the card picks from; whole or not at all.</summary>
    sealed class Change
    {
        public Bounds[] On = []; public int Count; public uint First;
        public uint OffFirst, OffCount, OffGroup, OffGroups;
        public Piece? Off;
        public ulong Time;
        public RayPlace[] Rays = [];
        public Vector3 Lo, Hi;          // round what was there and what comes: far shapes may stick out of their model a little
        public float By;                // how far what was there may have been from the true shape, in metres; 0 when it only gets coarser
    }

    readonly Gpu _g;
    readonly Vk _vk;
    readonly Scene _scene;
    readonly Thing[] _things;
    readonly Item[] _items;
    readonly Room _vertices, _clusters, _corners, _triangles, _objects, _groups;
    readonly uint _objects0, _groups0;
    (ulong vertices, ulong clusters, ulong corners, ulong triangles) _before;
    Memory _toVertices, _toColours, _toClusters, _toCorners, _toLocal, _toTriangles, _toObjects, _toGroups, _toBounds;
    readonly ConcurrentQueue<Change> _changes = [];
    readonly ConcurrentQueue<(ulong frame, Change change)> _gone = [];
    /// <summary>Changes on their way through the frame and back; room may still come back while there are any.</summary>
    int _under;
    Change? _next;

    readonly Thread _thread;
    readonly AutoResetEvent _look = new(false);
    readonly Lock _eyeLock = new();
    Vector3 _eye, _way; float _open = 1.7f;
    bool _eyeKnown;
    volatile bool _stop;
    Exception? _failed;
    ulong _done;
    uint _top;
    int _round, _settled;
    // Finer than this didn't fit at this spot although the sizes said so: gaps between the pieces. And whether nothing may stay for longer than it is needed, because the room is short.
    float _least = 1; Vector3 _leastAt, _seenFrom; bool _strict;

    /// <summary>1 when everything has the detail it should; larger when all of it is taken that much coarser because the room is short.</summary>
    public float Squeeze { get; private set; } = 1;
    /// <summary>Places in the lists of objects and groups beyond the scene's own, and room for geometry in the same way.</summary>
    public readonly uint ObjectRoom, GroupRoom, VertexRoom, ClusterRoom, CornerRoom, TriangleRoom;
    /// <summary>How far the card has to look through the objects.</summary>
    public uint ObjectTop => Volatile.Read(ref _top);
    public bool Coloured { get; }
    public long Read { get; private set; }
    public string State => $"{_things.Count(t => t.Have > 0)} of {_things.Length} models near, {Used >> 20} of {Bytes >> 20} MB, {_objects.Used} objects, squeeze {Squeeze:0.00}, {Read >> 20} MB read";
    /// <summary>Which models take the most memory, and which send the most triangles for this look, as the card would pick them if nothing hid anything and all had the detail it should: how many, how many pixels they are large, and how often as one simple shape.</summary>
    public IEnumerable<string> Heaviest(Vector3 eye, Vector3 ahead, int most)
    {
        ahead = Vector3.Normalize(ahead);
        var rows = new List<(string name, long triangles, double pixels, int near, int far)>();
        foreach (var t in _things)
        {
            var a = t.Model.About;
            var row = (name: a.Name, triangles: 0L, pixels: 0.0, near: 0, far: 0);
            foreach (int i in t.Items)
            {
                ref var it = ref _items[i];
                var way = it.Middle - eye; float d = way.Length();
                int shown = Wanted(t, it, eye, 0, _open, 1, out _, out _);
                if (Hidden(i) || shown < 0 || d > it.Radius && Vector3.Dot(way, ahead) < d * MathF.Cos(MathF.Min(0.9f + MathF.Asin(it.Radius / d), MathF.PI))) continue;
                double wide = 2 * it.Radius / Math.Max(d, it.Radius) * _open / 2 / Pixel;
                row.pixels += wide * wide * 0.4;
                float all = 2 * d / _open / it.Stretch;
                if (a.Far.Length > 0 && all > t.PartsWithin * 2 || shown <= t.Middle)
                {
                    row.far++;
                    foreach (var f in a.Far) row.triangles += f.Triangles[Enough(f.Errors, all, (Corner(a.Hi) - Corner(a.Lo)).Length())];
                    continue;
                }
                row.near++;
                int place = 0;
                foreach (var p in a.Parts)
                    for (int k = 0; k < p.Places; k++, place++)
                    {
                        var at = t.Places[place]; var mid = (Corner(p.Lo) + Corner(p.Hi)) / 2;
                        var there = it.At.Move(new Vector3(Vector4.Dot(at.X, new(mid, 1)), Vector4.Dot(at.Y, new(mid, 1)), Vector4.Dot(at.Z, new(mid, 1))));
                        float size = (Corner(p.Hi) - Corner(p.Lo)).Length();
                        row.triangles += p.Triangles[Math.Max(Enough(p.Errors, 2 * (there - eye).Length() / _open / it.Stretch, size), p.Errors.Length - shown + t.Middle)];
                    }
            }
            if (row.triangles > 0) rows.Add(row);
        }
        yield return $"{rows.Sum(r => r.triangles)} triangles if nothing hid anything";
        foreach (var r in rows.OrderByDescending(r => r.triangles).Take(most)) yield return $"{r.name}: {r.triangles} triangles on some {r.pixels:0} pixels, {r.near} near, {r.far} as one shape";

        // and what takes the memory
        var room = _things.Select(t =>
        {
            int want = 0;
            foreach (int i in t.Items) if (!Hidden(i)) want = Math.Max(want, Wanted(t, _items[i], eye, 0, _open, 1, out _, out _));
            long bytes = 0;
            for (int k = -1; k < want; k++) { var c = t.Count(k); bytes += Cost((uint)c[0], (uint)c[1], (uint)c[2], (uint)c[3]); }
            return (t.Model.About.Name, bytes, want, of: t.Steps.Length, items: t.Items.Count);
        }).OrderByDescending(r => r.bytes).ToArray();
        yield return $"{room.Sum(r => r.bytes) >> 20} MB would give everything the detail it should have";
        foreach (var r in room.Take(most)) yield return $"{r.Name}: {r.bytes >> 20} MB, {r.want} of {r.of} steps, {r.items} times in the level";

        static Vector3 Corner(float[] v) => new(v[0], v[1], v[2]);
        static int Enough(float[] errors, float away, float size) { int l = errors.Length - 1; while (l > 0 && errors[l] > (away - size / 2) * Pixel) l--; return l; }
        bool Hidden(int i) => Volatile.Read(ref _hidden[i]);
    }

    static long Cost(uint vertices, uint clusters, uint corners, uint triangles) => vertices * 28L + clusters * 48L + corners * 4L + triangles * 16L;
    long Used => Cost(_vertices.Used, _clusters.Used, _corners.Used, _triangles.Used);
    long Bytes => Cost(VertexRoom, ClusterRoom, CornerRoom, TriangleRoom);

    /// <summary>One of the levels it draws.</summary>
    /// <param name="Name">Its pack, "levels/undercroft".</param>
    /// <param name="At">Where its own zero lies in the world.</param>
    /// <param name="Chosen">Which arrangement each place stands in: "Library:2" and so on (Level.Arranged). None: every one in its first.</param>
    /// <param name="Leave">Kinds of items to leave out, because the game moves them.</param>
    /// <param name="Changes">Every arrangement is kept ready, for <see cref="Arrange"/>.</param>
    /// <param name="More">Models the game shows and hides itself with <see cref="Show(int, bool)"/>, numbered from <see cref="FirstMore"/>; hidden at first.</param>
    /// <param name="Again">The level a second time: for the kind of each item and its middle, where else it is to stand, turned over or leaning as may be (what carries it there), and how many pixels its shapes may be off (1 as everywhere). Its own place and its lamps are left to another part.</param>
    public sealed record Part(string Name, Vector3 At = default, IReadOnlySet<string>? Chosen = null, IReadOnlyCollection<string>? Leave = null, bool Changes = false, IReadOnlyList<(string Model, Pose At)>? More = null, Func<string?, Vector3, IEnumerable<(Pose By, float Rough)>>? Again = null);

    /// <summary>An item as the game may ask for it, in the world.</summary>
    public readonly record struct Known(int Number, string Kind, string Name, string? When, Vector3 At);

    sealed class Set { public int First, Count, More; public bool On = true; public IReadOnlySet<string>? Chosen; public LevelLamp[] Lamps = []; }
    readonly Set[] _sets;
    readonly string?[] _when, _kind, _name;
    /// <summary>By item. Written by the game, read by the loading thread: a round late is early enough.</summary>
    readonly bool[] _shut, _hidden;

    /// <param name="scene">Gets the level's materials; not yet sent to the card.</param>
    /// <param name="budget">Bytes on the card for geometry.</param>
    public Stream(Gpu gpu, Scene scene, string packs, string level, long budget, IReadOnlySet<string>? chosen = null, IReadOnlyCollection<string>? leave = null)
        : this(gpu, scene, packs, [new(level, default, chosen, leave)], budget) { }

    public Stream(Gpu gpu, Scene scene, string packs, IReadOnlyList<Part> parts, long budget)
    {
        (_g, _vk, _scene) = (gpu, gpu.Vk, scene);
        string level = string.Join(" and ", parts.Select(p => p.Name));
        var abouts = new LevelNote[parts.Count];
        var lists = new LevelNote.Item[parts.Count][];
        var numbers = new Dictionary<string, int>();
        int Model(string name) { if (!numbers.TryGetValue(name, out int n)) numbers[name] = n = numbers.Count; return n; }
        for (int l = 0; l < parts.Count; l++)
        {
            using var pack = Pack.Open($"{packs}/{parts[l].Name}.pack", out string? why) ?? throw new InvalidDataException($"{parts[l].Name}: {why}");
            abouts[l] = LevelNote.Of(pack);
            lists[l] = MemoryMarshal.Cast<byte, LevelNote.Item>(pack.Read("items")).ToArray();
            foreach (ref var i in lists[l].AsSpan()) i.Model = Model(abouts[l].Models[i.Model]);
            foreach (var m in parts[l].More ?? []) Model(m.Model);
        }
        bool There(int l, in LevelNote.Item i) => parts[l].Changes
            ? !(i.Kind >= 0 && parts[l].Leave is { } leave && leave.Contains(abouts[l].Names[i.Kind]))
            : abouts[l].There(i, parts[l].Chosen, parts[l].Leave);
        // a model that is missing or broken leaves its places empty, and says so
        var models = numbers.OrderBy(n => n.Value).Select(n => n.Key).ToArray().AsParallel().AsOrdered().Select(m =>
        {
            var p = Pack.Open($"{packs}/{m}.pack", out string? no);
            if (p != null) try { return new Model(p); } catch (Exception e) { no = e.Message; p.Dispose(); }
            return null;
        }).ToArray();
        int missing = models.Count(m => m == null);
        if (missing > 0) Log.Warn($"{level}: {missing} of {models.Length} models are not there; their places stay empty");
        var known = new Dictionary<string, uint>();
        var number = new int[models.Length];
        var asked = new bool[models.Length];
        for (int l = 0; l < parts.Count; l++)
        {
            foreach (var i in lists[l]) if (There(l, i)) asked[i.Model] = true;
            foreach (var m in parts[l].More ?? []) asked[numbers[m.Model]] = true;
        }
        var things = new List<Thing>();
        for (int i = 0; i < models.Length; i++)
        {
            number[i] = -1;
            if (models[i] is not { } m) continue;
            if (!asked[i] || m.About.Counts.Length == 0) { m.Pack.Dispose(); continue; }
            number[i] = things.Count;
            var a = m.About;
            Coloured |= a.Parts.Any(p => p.Coloured);
            uint[] tones = [.. a.Materials.Select((n, k) =>
            {
                bool coloured = k == a.Materials.Length - 1 && a.Far.Length > 0 ? true : a.Parts.Any(p => p.Material == k && p.Coloured);
                string key = System.Text.Json.JsonSerializer.Serialize(n with { Name = "" }) + coloured;
                if (known.TryGetValue(key, out uint had)) return had;
                uint made = scene.MadeMaterial(n, packs);
                return known[key] = coloured ? scene.Coloured(made) : made;
            })];
            int middle = a.Middle;
            var t = new Thing { Model = m, Places = m.Places(), Materials = tones, Middle = middle, Steps = new Piece?[m.Steps + middle], Enough = new float[m.Steps + middle] };
            for (int step = 0; step < m.Steps; step++)
                foreach (var p in a.Parts)
                {
                    int l = Math.Max(p.Errors.Length - 1 - step, 0);         // the finest there is with this step
                    if (l == 0) continue;
                    float size = Size(p);
                    t.Enough[step + middle] = MathF.Max(t.Enough[step + middle], p.Below.Length > 0 ? size / MathF.Max(p.Below[l - 1], 1e-4f) : (p.Errors[l] / Pixel + size / 2) / 2);
                }
            if (a.Far.Length > 0)
            {
                Coloured = true;
                float Within(int level) => (a.Far.Max(f => f.Errors[level]) / Pixel + (new Vector3(a.Hi) - new Vector3(a.Lo)).Length() / 2) / 2;
                t.PartsWithin = Within(0);
                t.FarEnough = [.. Enumerable.Range(0, middle + 1).Select(s => Within(middle - s))];
                for (int s = 0; s < middle; s++) t.Enough[s] = t.FarEnough[s + 1];
            }
            things.Add(t);
        }
        _things = [.. things];
        var items = new List<Item>();
        List<string?> when = [], kind = [], name = [];
        int line = 0;
        void Put(int model, in Pose at, float far, uint flags, float rough = 1)
        {
            int n = number[model]; var t = _things[n]; var a = t.Model.About;
            Vector3 lo = new(a.Lo), hi = new(a.Hi);
            t.Items.Add(items.Count);
            items.Add(new() { At = at, Middle = at.Move((lo + hi) / 2), Stretch = at.Widest / rough, Rough = rough, Radius = (hi - lo).Length() / 2 * at.Widest, Far = far == 0 ? float.MaxValue : far, Thing = n, Shown = -1, Number = line, Flags = flags });
        }
        _sets = new Set[parts.Count];
        for (int l = 0; l < parts.Count; l++)
        {
            var (part, about) = (parts[l], abouts[l]);
            var set = _sets[l] = new() { First = items.Count, Chosen = part.Chosen };
            string? Word(int n) => n < 0 ? null : about.Names[n];
            foreach (var i in lists[l])
            {
                line++;
                if (!There(l, i) || number[i.Model] < 0) continue;
                Pose at = new(new(i.At.X.X, i.At.Y.X, i.At.Z.X), new(i.At.X.Y, i.At.Y.Y, i.At.Z.Y), new(i.At.X.Z, i.At.Y.Z, i.At.Z.Z), new Vector3(i.At.X.W, i.At.Y.W, i.At.Z.W) + part.At); uint flags = (i.Flags & LevelNote.NoShadow) != 0 ? Scene.NoShadow : 0;
                if (part.Again is { } again)
                {
                    var a = _things[number[i.Model]].Model.About;
                    foreach (var (by, rough) in again(Word(i.Kind), at.Move((new Vector3(a.Lo) + new Vector3(a.Hi)) / 2))) { var to = by.Then(at); Put(i.Model, to, i.Far, flags | (to.Mirrored ? Scene.Mirrored : 0) | (to.Leans > 1.001f ? Scene.Leans : 0), rough); when.Add(Word(i.When)); kind.Add(Word(i.Kind)); name.Add(Word(i.Name)); }
                    continue;
                }
                Put(i.Model, at, i.Far, flags);
                when.Add(Word(i.When)); kind.Add(Word(i.Kind)); name.Add(Word(i.Name));
            }
            set.More = items.Count;
            foreach (var m in part.More ?? [])
            {
                line++;
                int n = numbers[m.Model];
                if (number[n] < 0) throw new InvalidDataException($"{part.Name}: the game wants to show {m.Model}, which is not there");
                Put(n, m.At with { At = m.At.At + part.At }, 0, 0);
                when.Add(null); kind.Add(null); name.Add(m.Model);
            }
            set.Count = items.Count - set.First;
            set.Lamps = part.Again != null ? [] : [.. about.Lamps.Where(q => part.Changes || LevelNote.There(q.When, part.Chosen)).Select(q => q with { At = [q.At[0] + part.At.X, q.At[1] + part.At.Y, q.At[2] + part.At.Z] })];
        }
        _items = [.. items];
        (_when, _kind, _name) = ([.. when], [.. kind], [.. name]);
        (_shut, _hidden) = (new bool[_items.Length], new bool[_items.Length]);
        foreach (var set in _sets) { Array.Fill(_shut, true, set.More, set.First + set.Count - set.More); Sort(set); }
        // of a level that changes, its lamps are the game's
        scene.LevelLamps = new(parts.SelectMany((p, l) => p.Changes ? [] : _sets[l].Lamps));

        // as much room as everything together takes, or the budget, in the same shares
        ulong v = 1, c = 1, k2 = 1, tr = 1, ob = 1, gr = 1, widest = 0;
        foreach (var t in _things)
        {
            foreach (int[] n in t.Model.About.Counts) { v += (ulong)n[0]; c += (ulong)n[1]; k2 += (ulong)n[2]; tr += (ulong)n[3]; }
            var a = t.Model.About;
            ulong one = (ulong)(a.Parts.Sum(p => (long)p.Places * p.Errors.Length) + a.Far.Sum(f => f.Errors.Length));
            ob += (ulong)t.Items.Count * one; widest = Math.Max(widest, one);
            gr += (ulong)t.Items.Count * (ulong)(t.Places.Length + 1);
        }
        double all = v * 28.0 + c * 48.0 + k2 * 4.0 + tr * 16.0, share = Math.Min(1.2, budget / all);       // a small level gets more than all of it takes, for Fit leaves some free
        uint Of(ulong n, uint most) => (uint)Math.Min(n * share + 4096, most);
        (VertexRoom, ClusterRoom, CornerRoom, TriangleRoom) = (Of(v, 1u << 30), Of(c, 1u << 28), Of(k2, 1u << 30), Of(tr, 1u << 29));
        // while a thing is switched, its old places and its new ones are both taken
        (ObjectRoom, GroupRoom) = ((uint)Math.Min(ob + widest * 4 + 64, 1 << 20), (uint)Math.Min(gr + widest * 4 + 64, 1 << 19));
        (_vertices, _clusters, _corners, _triangles, _objects, _groups) = (new(VertexRoom), new(ClusterRoom), new(CornerRoom), new(TriangleRoom), new(ObjectRoom), new(GroupRoom));
        (_objects0, _groups0) = ((uint)scene.Objects.Count, (uint)scene.Groups.Count);
        Log.Say($"{level}: {_items.Length} items of {_things.Length} models, {all / (1 << 20):0} MB of geometry in all ({v * 28 >> 20} corners, {c * 48 >> 20} clusters, {k2 * 4 >> 20} their corners, {tr * 16 >> 20} triangles), room for {Bytes >> 20} MB");
        _thread = new(Work) { IsBackground = true, Name = "Loading", Priority = ThreadPriority.BelowNormal };
        gpu.Closing += Dispose;
    }

    // ---- what the game shows and hides; one thread

    /// <summary>The number of a level's first <see cref="Part.More"/>; the others follow.</summary>
    public int FirstMore(int level) => _sets[level].More;
    /// <summary>All lamps of a level, in the world, those of every arrangement too if it <see cref="Part.Changes"/>.</summary>
    public IReadOnlyList<LevelLamp> LampsOf(int level) => _sets[level].Lamps;
    public IEnumerable<Known> ItemsOf(int level, string kind)
    {
        for (int i = _sets[level].First; i < _sets[level].More; i++) if (_kind[i] == kind) yield return new(i, kind, _name[i] ?? "", _when[i], _items[i].At.At);
    }

    /// <summary>Shows or hides one item.</summary>
    public void Show(int item, bool on)
    {
        if (_shut[item] == !on) return;
        _shut[item] = !on;
        foreach (var s in _sets) if (item >= s.First && item < s.First + s.Count) { Sort(s, item); break; }      // no lambda: asked for hundreds of things a frame, it would leave garbage at each
        Unsettle();
    }

    /// <summary>Shows a whole level or none of it. What is not shown costs nothing to draw.</summary>
    public void ShowLevel(int level, bool on) { if (_sets[level].On == on) return; _sets[level].On = on; Sort(_sets[level]); Unsettle(); }

    /// <summary>Another arrangement of a level that <see cref="Part.Changes"/>.</summary>
    public void Arrange(int level, IReadOnlySet<string>? chosen) { _sets[level].Chosen = chosen; Sort(_sets[level]); Unsettle(); }

    void Sort(Set s) { for (int i = s.First; i < s.First + s.Count; i++) Sort(s, i); }
    void Sort(Set s, int i) => Volatile.Write(ref _hidden[i], _shut[i] || !s.On || !LevelNote.There(_when[i], s.Chosen));

    static float Size(PartNote p) => (new Vector3(p.Hi) - new Vector3(p.Lo)).Length();

    /// <summary>Called by the renderer once its buffers stand, each with this stream's room behind what the scene brought.</summary>
    public void Start(Memory vertices, Memory colours, Memory clusters, Memory corners, Memory local, Memory triangles, Memory bounds, Memory objects, Memory groups, int frames)
    {
        (_toVertices, _toColours, _toClusters, _toCorners, _toLocal, _toTriangles, _toBounds, _toObjects, _toGroups) = (vertices, colours, clusters, corners, local, triangles, bounds, objects, groups);
        // a place is counted from the moment it is taken, before its things have come: until then it has to be off, and new memory holds anything
        ulong own = (ulong)_scene.BoundsList.Count * (ulong)sizeof(Bounds);
        if (bounds.Size > own) _g.Once(c => _vk.CmdFillBuffer(c, bounds.Buffer, own, Vk.WholeSize, 0));
        _before = ((ulong)_scene.Vertices.Count, (ulong)_scene.ClusterList.Count, (ulong)_scene.ClusterVertices.Count, (ulong)_scene.LocalTriangles.Count);
        if ((ulong)_scene.Triangles.Count != _before.triangles * 3) throw new InvalidOperationException("Both lists of triangles must be equally long");
        if (_scene.People?.Wardrobe is { } w) _before = (_before.vertices + w.VertexRoom, _before.clusters + w.ClusterRoom, _before.corners + w.CornerRoom, _before.triangles + w.TriangleRoom);
        _slots = [.. Enumerable.Range(0, frames).Select(_ => _g.Room(4 << 20, true))];
        // new room holds whatever was there before, and a place without a level is a free one: objects.comp looks at all up to the last in use
        _g.Once(c => _vk.CmdFillBuffer(c, bounds.Buffer, _objects0 * (ulong)sizeof(Bounds), ObjectRoom * (ulong)sizeof(Bounds), 0));
        _staging = _g.Room(Load * Under, true);
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var make = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        Gpu.Check(_vk.CreateSemaphore(_g.Device, &make, null, out _clock));
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _g.CopyFamily, Flags = CommandPoolCreateFlags.ResetCommandBufferBit };
        Gpu.Check(_vk.CreateCommandPool(_g.Device, &pool, null, out _pool));
        fixed (CommandBuffer* c = _commands)
        {
            var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = _pool, Level = CommandBufferLevel.Primary, CommandBufferCount = Under };
            Gpu.Check(_vk.AllocateCommandBuffers(_g.Device, &info, c));
        }
        _thread.Start();
    }

    // ---- the frame's side

    Memory[] _slots = [];
    /// <summary>The boxes of what was switched since somebody last emptied this.</summary>
    public readonly List<(Vector3 lo, Vector3 hi, float by)> Switches = [];
    ulong _waited;
    readonly List<uint> _came = [];

    /// <summary>Before anything is picked: switches on what has arrived. </summary>
    public void Frame(CommandBuffer c, ulong frame, int slot, Eye eye, ulong finished)
    {
        if (_failed != null) throw new InvalidOperationException("Loading stopped: " + _failed.Message, _failed);
        lock (_eyeLock) { _way = _eyeKnown ? eye.At - _eye : default; _eye = eye.At; _open = eye.Fy; _eyeKnown = true; }
        Volatile.Write(ref _done, finished);
        int used = 0; _came.Clear();
        ulong time = 0, there;
        Gpu.Check(_vk.GetSemaphoreCounterValue(_g.Device, _clock, &there));
        while ((_next ??= _changes.TryDequeue(out var q) ? q : null) is { } n)
        {
            if (n.Time > there) break;      // still on its way
            int size = n.Count * sizeof(Bounds);
            if (used > 0 && used + size > Switch || used + size > (int)_slots[slot].Size) { if (used == 0) throw new InvalidOperationException("One thing has too many parts"); break; }
            if (size > 0)
            {
                n.On.AsSpan(0, n.Count).CopyTo(new Span<Bounds>((byte*)_slots[slot].Mapped + used, n.Count));
                var copy = new BufferCopy((ulong)used, n.First * (ulong)sizeof(Bounds), (ulong)size);
                _vk.CmdCopyBuffer(c, _slots[slot].Buffer, _toBounds.Buffer, 1, &copy);
                System.Buffers.ArrayPool<Bounds>.Shared.Return(n.On);
                used += size; _came.Add(n.First);
            }
            if (n.OffCount > 0 && _came.Contains(n.OffFirst)) _g.Wait(c);        // came and goes again in one frame: first the one, then the other, or it would stay
            if (n.OffCount > 0) _vk.CmdFillBuffer(c, _toBounds.Buffer, n.OffFirst * (ulong)sizeof(Bounds), n.OffCount * (ulong)sizeof(Bounds), 0);
            time = Math.Max(time, n.Time);
            if (_g.Rays) Tell(n);
            _gone.Enqueue((frame, n));
            _next = null;
            Switched++; if (n.Lo.X <= n.Hi.X) Switches.Add((n.Lo, n.Hi, n.By));
        }
        if (time > _waited)
        {
            // signalled already; waiting for it is what makes the copies visible to this queue
            _waited = time;
            var clock = _clock; var stage = PipelineStageFlags.AllCommandsBit;
            var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, WaitSemaphoreValueCount = 1, PWaitSemaphoreValues = &time };
            var wait = new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, WaitSemaphoreCount = 1, PWaitSemaphores = &clock, PWaitDstStageMask = &stage };
            _g.Submit(wait, default);
        }
        _look.Set();
    }

    /// <summary>What rays meet of the things that stand now, by their first object; and what changed since somebody last asked. Only on cards that trace rays.</summary>
    public readonly Dictionary<uint, RayPlace[]> Standing = [];
    public readonly List<RayNews> News = [];
    /// <summary>Whether anybody takes the news.</summary>
    public bool Heard;

    void Tell(Change n)
    {
        if (n.OffCount > 0) Standing.Remove(n.OffFirst);
        if (n.Rays.Length > 0) Standing[n.First] = n.Rays;
        if (!Heard) return;
        if (n.OffCount > 0 || n.Rays.Length > 0) News.Add(new(n.OffCount > 0 ? n.OffFirst : Scene.None, n.First, n.Rays));
    }

    /// <summary>How many things were switched on or off so far.</summary>
    public int Switched { get; private set; }

    /// <summary>Whether everything the last frame's camera asks for is there and switched on. Asked between frames; two looks in a row without work say yes.</summary>
    public bool Settled => _failed != null || Volatile.Read(ref _settled) > 2 && _changes.IsEmpty && _next == null;
    public void Unsettle() => Volatile.Write(ref _settled, 0);

    // ---- the thread's side

    Memory _staging;
    Silk.NET.Vulkan.Semaphore _clock;
    CommandPool _pool;
    readonly CommandBuffer[] _commands = new CommandBuffer[Under];
    readonly ulong[] _sent = new ulong[Under];
    ulong _time;
    int _half;
    ulong _filled;
    bool _open2;

    void Work()
    {
        try
        {
            while (!_stop)
            {
                Collect();
                bool worked = _eyeKnown && Round();
                if (worked) { Volatile.Write(ref _settled, 0); continue; }
                if (_eyeKnown) Volatile.Write(ref _settled, _settled + 1);
                _look.WaitOne(20);
            }
        }
        catch (Exception e) { _failed = e; Log.Fail("Loading: " + e); }
    }

    void Collect()
    {
        while (_gone.TryPeek(out var g) && g.frame < Volatile.Read(ref _done))
        {
            _gone.TryDequeue(out g);
            _under--;
            var n = g.change;
            _objects.Give(n.OffFirst - (n.OffCount > 0 ? _objects0 : 0), n.OffCount);
            _groups.Give(n.OffGroup - (n.OffGroups > 0 ? _groups0 : 0), n.OffGroups);
            if (n.Off != null) Give(n.Off);
        }
    }

    void Give(Piece p) { foreach (var r in p.Runs) Give(r); }

    void Give(in Run r)
    {
        if (r.Vertex != Room.Full) _vertices.Give(r.Vertex, r.Vertices);
        if (r.Cluster != Room.Full) _clusters.Give(r.Cluster, r.Clusters);
        if (r.Corner != Room.Full) _corners.Give(r.Corner, r.Corners);
        if (r.Triangle != Room.Full) _triangles.Give(r.Triangle, r.Triangles);
    }

    /// <summary>One look round and one piece of work. False when there was nothing to do.</summary>
    bool Round()
    {
        Vector3 eye, way; float open;
        lock (_eyeLock) (eye, way, open) = (_eye, _way, _open);
        _seenFrom = eye;
        foreach (var t in _things) (t.Want, t.Urgency) = (0, 0);
        // where the camera will be in half a second counts as well; a jump is no way
        float ahead = MathF.Min(way.Length() * 60, 40);
        if (_round % 8 == 0) Fit(eye, ahead, open);
        for (int i = 0; i < _items.Length; i++)
        {
            ref var it = ref _items[i];
            var t = _things[it.Thing];
            if (Volatile.Read(ref _hidden[i])) continue;
            if (t.Far == null && t.Model.About.Far.Length > 0) t.Urgency = 1e9f;
            int want = Wanted(t, it, eye, ahead, open, Squeeze, out float middle, out float near);
            if (want > t.Want) t.Want = want;
            // the simple shapes come first, then whatever is missing the most detail
            if (want > t.Have) t.Urgency = MathF.Max(t.Urgency, (t.Have == 0 ? 1e3f : 1) * (t.Have == 0 ? 1 : t.Enough[t.Have - 1]) / MathF.Max(near, 0.01f) + (t.Have == 0 ? it.Radius / MathF.Max(middle, 1) : 0));
        }

        // things already here whose items should show more or less
        bool any = false, full = false;
        _round++;
        for (int i = 0; i < _items.Length && _changes.Count < 4096; i++)
        {
            ref var it = ref _items[i];
            var t = _things[it.Thing];
            int want = Volatile.Read(ref _hidden[i]) ? -1 : Math.Min(Wanted(t, it, eye, ahead, open, Squeeze, out _, out _), t.Have);
            if (want == 0 && t.Far == null) want = -1;
            if (want == it.Shown && (want < 0 || !OldRays(it, eye))) continue;
            if (!Show(ref it, t, want, eye)) { full = true; break; }
            any = true;
        }
        if (any) Flush();
        // places in the lists come back with the changes that are on their way; only when none are is the room really short
        if (full) { if (_under > 0) _look.WaitOne(5); else Tighter(eye, ahead, open); return true; }

        // small pieces share a copy: with one each, the loader does nothing but wait for the card
        long read = Read; int got = 0;
        for (; got < Together && Read - read < TogetherBytes; got++)
        {
            Thing? next = null;
            foreach (var t in _things) if (t.Urgency > 0 && (next == null || t.Urgency > next.Urgency)) next = t;
            if (next == null) break;
            bool simple = next.Urgency >= 1e8f;
            int step = next.Have, own = step - next.Middle;
            var about = next.Model.About;
            var p = simple ? Fill(next, next.Count(-1), "far", about.Far.Sum(f => f.Errors.Length - about.Middle), null)
                : own < 0 ? Fill(next, next.Count(step), $"mid{step}", about.Far.Length, null)
                : Fill(next, next.Count(step), $"g{own}", about.Parts.Length, about.Parts.Select(x => own < x.Errors.Length).ToArray());
            if (p == null)
            {
                if (got > 0) break;
                if (_under > 0) _look.WaitOne(5);     // room is on its way back
                else if (!Clear(next.Count(simple ? -1 : step))) Tighter(eye, ahead, open);
                return true;
            }
            if (simple) next.Far = p;
            else { next.Steps[step] = p; next.Have++; }
            next.Urgency = 0;       // its next step waits for the next look round
        }
        if (got > 0) { Flush(); return true; }
        _strict = false;
        return Fit(eye, ahead, open) || any;
    }

    static float Away(in Item it, Vector3 eye) => MathF.Max((it.Middle - eye).Length() - it.Radius, 10);

    /// <summary>What rays meet is chosen for a distance, and again when that has halved or trebled.</summary>
    bool OldRays(in Item it, Vector3 eye) => Heard && Away(it, eye) is var now && (now * 2 < it.RaysFrom || now > it.RaysFrom * 3);

    /// <summary>Nothing stays finer than it has to be only because it was. For comparing pictures: where the camera came from no longer counts.</summary>
    public bool Exact { get => Volatile.Read(ref _exact); set => Volatile.Write(ref _exact, value); }
    bool _exact;

    int Wanted(Thing t, in Item it, Vector3 eye, float ahead, float open, float squeeze, out float middle, out float near)
    {
        middle = (it.Middle - eye).Length();
        float scale = squeeze / (open * it.Stretch), whole = MathF.Max(middle - ahead, 0) * scale;
        near = MathF.Max(middle - it.Radius - ahead, 0) * scale;
        int soon = Steps(t, it, near / Early, whole / Early, middle);
        if (it.Shown < soon || _strict || Exact) return soon;
        return Math.Min(it.Shown, Steps(t, it, near / Late, whole / Late, middle / Late));
    }

    /// <summary>Whether what this squeeze asks for fits into this share of the room.</summary>
    bool Fits(Vector3 eye, float ahead, float open, float squeeze, double share = 0.9)
    {
        Span<long> sum = stackalloc long[4];
        foreach (var t in _things)
        {
            int want = 0;
            foreach (int i in t.Items)
            {
                if (Volatile.Read(ref _hidden[i])) continue;
                ref var it = ref _items[i];
                float middle = (it.Middle - eye).Length(), scale = squeeze / (open * it.Stretch * Early);
                want = Math.Max(want, Steps(t, it, MathF.Max(middle - it.Radius - ahead, 0) * scale, MathF.Max(middle - ahead, 0) * scale, middle));
            }
            for (int s = 0; s < 4; s++) { for (int k = 0; k < want; k++) sum[s] += t.Count(k)[s]; sum[s] += t.Count(-1)[s]; }
        }
        return sum[0] < VertexRoom * share && sum[1] < ClusterRoom * share && sum[2] < CornerRoom * share && sum[3] < TriangleRoom * share;
    }

    /// <summary>As much detail as fits here, in steps of a tenth. True when that changed.</summary>
    bool Fit(Vector3 eye, float ahead, float open)
    {
        if ((eye - _leastAt).Length() > 30) _least = 1;
        float was = Squeeze, now = MathF.Max(was, _least);
        while (now < Most && !Fits(eye, ahead, open, now)) now *= 1.1f;
        if (now == was) while (now > _least && Fits(eye, ahead, open, MathF.Max(now / 1.1f, _least), 0.85)) now = MathF.Max(now / 1.1f, _least);
        Squeeze = now;
        return now != was;
    }

    /// <summary>How many steps an item needs at this distance; near and middle are already divided by the camera's opening and the stretch.</summary>
    static int Steps(Thing t, in Item it, float near, float middle, float metres)
    {
        if (metres - it.Radius > it.Far) return -1;
        if (t.Model.About.Far.Length > 0) 
        {
            for (int s = 0; s < t.FarEnough.Length; s++) if (middle > t.FarEnough[s]) return s;
        }
        else if (middle * 2 * Pixel > it.Radius * 2 / (it.Stretch * it.Rough * it.Rough)) return -1;           // smaller than a pixel
        for (int s = t.Middle; s < t.Enough.Length; s++) if (near >= t.Enough[s]) return s + 1;
        return t.Enough.Length;
    }

    const float Most = 100;

    /// <summary>Something found no place and nothing can go: first what only stays to be sure must leave, then everything gets coarser.</summary>
    void Tighter(Vector3 eye, float ahead, float open)
    {
        if (_under > 0) return;
        if (!_strict) { _strict = true; return; }
        if (Fit(eye, ahead, open)) return;
        (_least, _leastAt) = (Squeeze *= 1.1f, eye);
        if (Squeeze > Most) throw new InvalidOperationException("The simplest shapes alone don't fit into the room");
    }

    /// <summary>Lets go of as much as this takes, all at once: what goes is free only when the card has finished a few frames. False when nothing can go.</summary>
    bool Clear(int[] counts)
    {
        Span<long> freed = stackalloc long[4];
        bool any = false;
        while (_changes.Count < 4096 && Evict() is { } p)
        {
            any = true;
            foreach (var r in p.Runs) { freed[0] += r.Vertices; freed[1] += r.Clusters; freed[2] += r.Corners; freed[3] += r.Triangles; }
            if (freed[0] >= counts[0] && freed[1] >= counts[1] && freed[2] >= counts[2] && freed[3] >= counts[3]) break;
        }
        return any;
    }

    /// <summary>Lets go of the finest step of the thing that needs it least. Null when everybody needs what they have.</summary>
    Piece? Evict()
    {
        Thing? worst = null;
        foreach (var t in _things) if (t.Have > t.Want && (worst == null || t.Have - t.Want > worst.Have - worst.Want)) worst = t;
        if (worst == null) return null;
        var p = worst.Steps[--worst.Have]!;
        worst.Steps[worst.Have] = null;
        foreach (int i in worst.Items) if (_items[i].Shown > worst.Have) if (!Show(ref _items[i], worst, worst.Have == 0 && worst.Far == null ? -1 : worst.Have, _seenFrom)) throw new InvalidOperationException("No room to show less");
        Flush();
        _under++;
        _changes.Enqueue(new() { Off = p });
        return p;
    }

    bool Take(uint vertices, uint clusters, uint corners, uint triangles, out Run r)
    {
        r = new(_vertices.Take(vertices), _clusters.Take(clusters), _corners.Take(corners), _triangles.Take(triangles), vertices, clusters, corners, triangles);
        if (r.Vertex != Room.Full && r.Cluster != Room.Full && r.Corner != Room.Full && r.Triangle != Room.Full) return true;
        Give(r);
        return false;
    }

    /// <summary>A place for each shape; all of them before the first copy, for what is given back must not have been written to.</summary>
    bool Scatter(Piece p, (uint vertices, uint clusters, uint corners, uint triangles)[] sizes)
    {
        var runs = new Run[sizes.Length];
        for (int i = 0; i < runs.Length; i++)
        {
            if (Take(sizes[i].vertices, sizes[i].clusters, sizes[i].corners, sizes[i].triangles, out runs[i])) continue;
            while (--i >= 0) Give(runs[i]);
            return false;
        }
        p.Runs = runs;
        return true;
    }

    /// <summary>Reads one section and sends it into room of its own. The levels in it lie one after the other as Level.Write left them. Null when there is no room.</summary>
    Piece? Fill(Thing t, int[] counts, string section, int shapes, bool[]? there)
    {
        static bool Has(Room r, int n) => r.Size - r.Used >= (uint)n;
        if (!Has(_vertices, counts[0]) || !Has(_clusters, counts[1]) || !Has(_corners, counts[2]) || !Has(_triangles, counts[3])) return null;
        var p = new Piece();
        bool whole = Take((uint)counts[0], (uint)counts[1], (uint)counts[2], (uint)counts[3], out var one);
        if (whole) p.Runs = [one];
        else if (t.Sizes.TryGetValue(section, out var known) && !Scatter(p, known)) return null;
        int size = t.Model.Pack.Sections[section].Length;
        byte* data = (byte*)NativeMemory.Alloc((nuint)size);
        try
        {
            t.Model.Pack.Read(section, new(data, size));
            Read += t.Model.Pack.Sections[section].Stored;
            p.Shapes = new Shape?[shapes];
            byte* at = data, end = data + size;
            Span<T> Next<T>() where T : unmanaged
            {
                int n = *(int*)at;
                if (n < 0 || at + 4 + (long)n * sizeof(T) > end) throw new InvalidDataException($"{t.Model.About.Name}: {section} is damaged");
                var s = new Span<T>(at + 4, n);
                at += 4 + (long)n * sizeof(T);
                return s;
            }
            if (p.Runs.Length == 0)
            {
                var sizes = new List<(uint, uint, uint, uint)>();
                for (int i = 0; i < shapes; i++)
                {
                    if (there != null && !there[i]) continue;
                    int corners = Next<Core.Corner>().Length; Next<uint>(); Next<uint>(); Next<uint>(); Next<Vector2>(); Next<uint>();
                    int cuts = Next<Cut>().Length, own = Next<uint>().Length, local = Next<uint>().Length; Next<uint>();
                    sizes.Add(((uint)corners, (uint)cuts, (uint)own, (uint)local));
                }
                at = data;
                if (!Scatter(p, t.Sizes[section] = [.. sizes])) return null;
            }
            int next = 0; var mark = _scene.Marks?.Invoke(t.Model.About.Name);
            uint v = one.Vertex, c = one.Cluster, k = one.Corner, tr = one.Triangle, sumV = 0, sumC = 0, sumK = 0, sumT = 0;
            for (int i = 0; i < shapes; i++)
            {
                if (there != null && !there[i]) continue;
                var corners = Next<Core.Corner>(); Next<uint>(); var colour = Next<uint>(); Next<uint>(); Next<Vector2>(); Next<uint>();
                var cuts = Next<Cut>(); var own = Next<uint>(); var local = Next<uint>(); var triangles = Next<uint>();
                if (!whole) (v, c, k, tr) = (p.Runs[next].Vertex, p.Runs[next].Cluster, p.Runs[next].Corner, p.Runs[next++].Triangle);
                uint v0 = (uint)_before.vertices + v, c0 = (uint)_before.clusters + c, k0 = (uint)_before.corners + k, t0 = (uint)_before.triangles + tr;
                Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
                foreach (ref var x in corners) { lo = Vector3.Min(lo, x.At); hi = Vector3.Max(hi, x.At); }
                float r = 0; var middle = (lo + hi) / 2;
                foreach (ref var x in corners) r = MathF.Max(r, (x.At - middle).LengthSquared());
                foreach (ref var x in cuts) { x.Corners += k0; x.Triangles += t0; x.Bones = mark?.Invoke(x.Centre) ?? 0; }
                foreach (ref uint x in own) x += v0;
                foreach (ref uint x in triangles) x += v0;
                Send(_toVertices, v0 * (ulong)sizeof(Vertex), MemoryMarshal.AsBytes(corners));
                if (_toColours.Size > 16 && colour.Length > 0) Send(_toColours, v0 * 4ul, MemoryMarshal.AsBytes(colour));
                Send(_toClusters, c0 * (ulong)sizeof(Cluster), MemoryMarshal.AsBytes(cuts));
                Send(_toCorners, k0 * 4ul, MemoryMarshal.AsBytes(own));
                Send(_toLocal, t0 * 4ul, MemoryMarshal.AsBytes(local));
                Send(_toTriangles, t0 * 12ul, MemoryMarshal.AsBytes(triangles));
                p.Shapes[i] = new(c0, (uint)cuts.Length, t0, (uint)local.Length, middle, MathF.Sqrt(r) * 1.0001f + 1e-4f, lo, hi);
                v += (uint)corners.Length; c += (uint)cuts.Length; k += (uint)own.Length; tr += (uint)local.Length;
                sumV += (uint)corners.Length; sumC += (uint)cuts.Length; sumK += (uint)own.Length; sumT += (uint)local.Length;
            }
            if (sumV != counts[0] || sumC != counts[1] || sumK != counts[2] || sumT != counts[3]) throw new InvalidDataException($"{t.Model.About.Name}: {section} holds something else than its note says");
        }
        finally { NativeMemory.Free(data); }
        return p;
    }

    /// <summary>Makes an item's objects anew for so many steps, and has them switched in the next frame. False without room.</summary>
    bool Show(ref Item it, Thing t, int steps, Vector3 eye)
    {
        it.RaysFrom = Away(it, eye);
        var a = t.Model.About;
        int objects = 0, groups = 0;
        bool far = steps >= 0 && t.Far != null;
        int parts = steps - t.Middle;       // how many steps of the parts themselves
        int mids = far ? Math.Clamp(steps, 0, t.Middle) : 0;
        if (far) { groups++; objects += t.Far!.Shapes.Length + mids * a.Far.Length; }
        if (parts > 0) foreach (var p in a.Parts) { groups += p.Places; objects += p.Places * Math.Min(p.Errors.Length, parts); }
        uint first = _objects.Take((uint)objects), group = _groups.Take((uint)groups);
        if (first == Room.Full || group == Room.Full)
        {
            if (first != Room.Full) _objects.Give(first, (uint)objects);
            if (group != Room.Full) _groups.Give(group, (uint)groups);
            return false;
        }
        (first, group) = (first + _objects0, group + _groups0);
        var on = System.Buffers.ArrayPool<Bounds>.Shared.Rent(Math.Max(objects, 1));
        var things = System.Buffers.ArrayPool<Placed>.Shared.Rent(Math.Max(objects, 1));
        var sets = System.Buffers.ArrayPool<Group>.Shared.Rent(Math.Max(groups, 1));
        int n = 0, g = 0;
        var rays = new List<RayPlace>();
        // one level of each thing is enough for rays
        void Meet(Shape s, uint material, in Pose at) { if (_g.Rays && s.Radius * at.Widest > MathF.Max(SmallestForRays, (at.Move(s.Centre) - eye).Length() * SmallWithRays)) rays.Add(new(first + (uint)n, s.Triangles, s.TriangleCount, material, at)); }
        void Put(Shape s, uint material, in Pose at, uint levels, uint flags)
        {
            if (Scene.MayHaveHoles(_scene.Materials[(int)material])) flags |= Scene.Holes | Scene.Wind(_scene.Materials[(int)material]);
            on[n] = new() { Sphere = new(at.Move(s.Centre), s.Radius * at.Widest), Group = group + (uint)g - 1, Levels = levels };
            var r = Scene.Rows(at);
            things[n++] = new() { X = r.X, Y = r.Y, Z = r.Z, Clusters = s.Clusters, ClusterCount = s.ClusterCount, Triangles = s.Triangles, TriangleCount = s.TriangleCount, Material = material, Bones = Scene.None, Flags = flags, Body = Scene.None };
        }
        bool simple = false;
        float off0 = MathF.Max(RoughForRays, Away(it, eye) * RoughWithRays);
        if (far)
        {
            Vector3 lo = new(a.Lo), hi = new(a.Hi);
            sets[g++] = Scene.Whole(a, it.At);
            int piece = 0, from0 = a.Middle - mids, fars = 0;
            // far enough away, rays meet the simple shapes although the picture still has the parts
            simple = parts <= 0 || a.Far.Max(f => f.Errors[from0]) * it.At.Widest < off0;
            foreach (var f in a.Far)
            {
                uint turn = Scene.Turn(it.Number, piece++, 0);
                int rough = from0;
                while (rough + 1 < f.Errors.Length && f.Errors[rough + 1] * it.At.Widest < off0) rough++;
                for (int l = from0; l < f.Errors.Length; l++)
                {
                    var shape = l < a.Middle ? t.Steps[a.Middle - 1 - l]!.Shapes[piece - 1]! : t.Far!.Shapes[fars++]!;
                    // the finest that is here stands in for all that would be finer
                    bool first0 = l == from0 && parts <= 0;
                    if (simple && l == rough) Meet(shape, t.Materials[f.Material], it.At);
                    Put(shape, t.Materials[f.Material], it.At, first0 ? (4u << l) - 1 : 2u << l, it.Flags | turn);
                }
            }
        }
        uint whole = far ? group + 1 : 0;       // one more than its number; 0 is none
        int place = 0;
        if (parts > 0)
            for (int p = 0; p < a.Parts.Length; p++)
            {
                var part = a.Parts[p];
                int levels = part.Errors.Length, finest = Math.Max(levels - parts, 0);
                Vector3 lo = new(part.Lo), hi = new(part.Hi);
                uint flags = it.Flags | (a.Materials[part.Material].Kind is "glass" or "ground" ? Scene.NoShadow : 0);        // the land: see light.comp
                for (int i = 0; i < part.Places; i++)
                {
                    var r = t.Places[place + i];
                    var at = it.At.Then(new(new(r.X.X, r.Y.X, r.Z.X), new(r.X.Y, r.Y.Y, r.Z.Y), new(r.X.Z, r.Y.Z, r.Z.Z), new(r.X.W, r.Y.W, r.Z.W)));
                    int rough = finest;
                    float off = MathF.Max(RoughForRays, ((at.Move((lo + hi) / 2) - eye).Length() - (hi - lo).Length() / 2 * at.Widest) * RoughWithRays);
                    while (rough + 1 < levels && part.Errors[rough + 1] * at.Widest < off) rough++;
                    sets[g++] = Scene.Ladder(part, at.Move((lo + hi) / 2), (hi - lo).Length() * at.Widest, at.Widest, it.Rough);
                    if (!simple) Meet(t.Steps[levels - 1 - rough + t.Middle]!.Shapes[p]!, t.Materials[part.Material], at);
                    for (int l = finest; l < levels; l++) Put(t.Steps[levels - 1 - l + t.Middle]!.Shapes[p]!, t.Materials[part.Material], at, (l == finest ? (2u << l) - 1 : 1u << l) | whole << 8, flags | Scene.Turn(it.Number, p, i));
                }
                place += part.Places;
            }
        if (n != objects || g != groups) throw new InvalidOperationException("Miscounted");
        Send(_toObjects, first * (ulong)sizeof(Placed), MemoryMarshal.AsBytes(things.AsSpan(0, n)));
        Send(_toGroups, group * (ulong)sizeof(Group), MemoryMarshal.AsBytes(sets.AsSpan(0, g)));
        System.Buffers.ArrayPool<Placed>.Shared.Return(things); System.Buffers.ArrayPool<Group>.Shared.Return(sets);
        Vector3 from = new(float.MaxValue), to = new(float.MinValue);
        foreach (ref readonly var b in on.AsSpan(0, n)) { var c = new Vector3(b.Sphere.X, b.Sphere.Y, b.Sphere.Z); var r = new Vector3(b.Sphere.W); (from, to) = (Vector3.Min(from, c - r), Vector3.Max(to, c + r)); }
        var (lo_, hi_) = it.Shown >= 0 ? (Vector3.Min(from, it.Lo), Vector3.Max(to, it.Hi)) : (from, to);
        (it.Lo, it.Hi) = (from, to);
        float left = steps < 0 ? float.MaxValue : it.At.Widest * (parts > 0 ? a.Parts.Max(p => p.Errors[Math.Max(p.Errors.Length - parts, 0)]) : t.Far != null ? a.Far.Max(f => f.Errors[a.Middle - mids]) : 0);
        float by = it.Shown < 0 || steps < 0 ? float.MaxValue : left < it.Off ? it.Off : 0;
        it.Off = left;
        _pending.Add(new() { Lo = lo_, Hi = hi_, By = by, On = on, Count = n, First = first, OffFirst = it.First, OffCount = it.Count, OffGroup = it.Group, OffGroups = it.Groups, Rays = [.. rays] });
        (it.First, it.Count, it.Group, it.Groups, it.Shown) = (first, (uint)objects, group, (uint)groups, steps);
        if (first + (uint)objects > _top) Volatile.Write(ref _top, first + (uint)objects);
        return true;
    }

    /// <summary>Changes whose copies are not on their way yet.</summary>
    readonly List<Change> _pending = [];

    // ---- copies

    void Send(Memory to, ulong at, ReadOnlySpan<byte> data)
    {
        while (data.Length > 0)
        {
            if (_filled == Load) Submit();
            if (!_open2) Begin();
            int n = (int)Math.Min((ulong)data.Length, Load - _filled);
            ulong from = (ulong)_half * Load + _filled;
            data[..n].CopyTo(new Span<byte>((byte*)_staging.Mapped + from, n));
            var copy = new BufferCopy(from, at, (ulong)n);
            _vk.CmdCopyBuffer(_commands[_half], _staging.Buffer, to.Buffer, 1, &copy);
            _filled = Math.Min(_filled + (ulong)n + 15 & ~15ul, Load);
            data = data[n..]; at += (ulong)n;
        }
    }

    void Begin()
    {
        Await(_sent[_half]);        // the last copy out of this half
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        Gpu.Check(_vk.BeginCommandBuffer(_commands[_half], &begin));
        (_open2, _filled) = (true, 0);
    }

    void Submit()
    {
        if (!_open2) return;
        var c = _commands[_half]; var clock = _clock; ulong time = ++_time;
        Gpu.Check(_vk.EndCommandBuffer(c));
        var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, SignalSemaphoreValueCount = 1, PSignalSemaphoreValues = &time };
        var s = new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, CommandBufferCount = 1, PCommandBuffers = &c, SignalSemaphoreCount = 1, PSignalSemaphores = &clock };
        _g.SubmitCopy(s);
        _sent[_half] = time;
        _half = (_half + 1) % Under;
        (_open2, _filled) = (false, 0);
    }

    /// <summary>Sends what is written, and hands over what to switch on once the card has it.</summary>
    void Flush()
    {
        Submit();
        if (_pending.Count == 0) return;
        foreach (var n in _pending) { n.Time = _time; _under++; _changes.Enqueue(n); }
        _pending.Clear();
    }

    void Await(ulong time)
    {
        if (time == 0) return;
        var clock = _clock;
        var wait = new SemaphoreWaitInfo { SType = StructureType.SemaphoreWaitInfo, SemaphoreCount = 1, PSemaphores = &clock, PValues = &time };
        Gpu.Check(_vk.WaitSemaphores(_g.Device, &wait, 240_000_000_000));        // as long as a frame may take: a slow card is no lost one
    }

    public void Dispose()
    {
        _stop = true;
        _look.Set();
        if (_thread.IsAlive) _thread.Join();
        foreach (var t in _things) t.Model.Pack.Dispose();
    }
}
