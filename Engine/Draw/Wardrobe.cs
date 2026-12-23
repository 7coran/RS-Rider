using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>What somebody has on: for each of <see cref="Wardrobe.Slots"/> a byte, 1 + the number of the set or 0 for none; and for hair, beard, horns and the rest a byte: 0 the race's first, 255 none, any other a number that <see cref="Wardrobe.Named"/> knows.</summary>
readonly record struct Clothes(ulong Gear, uint Picks)
{
    public Clothes With(int slot, int set) => this with { Gear = Gear & ~(255ul << 8 * slot) | (ulong)(byte)(set + 1) << 8 * slot };
    public int Set(int slot) => (int)(Gear >> 8 * slot & 255) - 1;
    public int Pick(int kind) => (int)(Picks >> 8 * kind & 255);
}

/// <summary>
/// Dresses people while the game runs. Close up a body, its hair and each piece of armour are shapes of their own, shared by everybody of that race who
/// wears them; from a few metres on whoever is dressed alike is one shape, made here of all they wear, as long as the room allows it.
///
/// One thread of its own reads, fits, joins and copies. The frame says who wears what and how large they are on the screen (People.Clothes.cs) and takes
/// a <see cref="Look"/> once it is on the card; until then people go on as they were. Room is given back when no frame can still draw what was in it, and
/// when it runs short everybody is taken a little coarser (<see cref="Squeeze"/>).
/// </summary>
sealed unsafe class Wardrobe : IDisposable
{
    public static readonly string[] Slots = ["helm", "shoulders", "torso", "arms", "legs", "boots", "back", "cape"];
    static readonly string[] Kinds = ["hair", "beard", "horns"];       // and the rest

    /// <summary>What is fetched before it is needed, and how much longer it is kept.</summary>
    public const float Early = 1.2f, Late = 1.5f;
    /// <summary>From this step on all of one piece of armour is one shape, and from the next one pictures give way to their average colour.</summary>
    const int Whole = 2, Flat = 3;
    /// <summary>Metres: a step that may be off by more than this is thinned out as one figure, without what nobody can see (<see cref="Joined"/>).</summary>
    const float Fine = 0.0025f;
    /// <summary>From here on hair and beards, whose pictures have holes, are part of the figure too, and brows and lashes are left out.</summary>
    const float Afar = 0.019f;
    /// <summary>An outfit is one shape at the steps where that has fewer triangles, and as long as those shapes take less than this share of the room.</summary>
    const int MostJoined = 24000;
    const float JoinedShare = 0.5f;
    const long MostRead = 160 << 20;

    // ---- what there is

    sealed class File
    {
        public required Model Model;
        public required string Slot;
        public GearNote? Note;
        public uint[] Tones = [];
        public bool[] Plain = [];
        /// <summary>The colour from afar; 0 for w where a material can't do without its picture close up.</summary>
        public Vector4[] Average = [];
        /// <summary>Whose picture has holes in it, but lets no light through.</summary>
        public bool[] Holes = [];
        public readonly Dictionary<Body, uint[]> To = [];
        public PartNote[] Parts => Model.About.Parts;
        public bool Fits(string race) => Model.About.Body == race || Model.About.Fits.Contains(race);
    }

    sealed class Body
    {
        public required string Name;
        public required Motion.Skeleton Bones;
        public required File Skin;
        public File? Head;
        public (OwnNote note, File file)[] Own = [];
        public float[] Errors = [];
        public int Steps => Errors.Length;
        /// <summary>The finest skin with nothing but its points and weights: what gear hides is told by them.</summary>
        public Level?[]? Points;
    }

    /// <summary>The same shape for the same parts of a file on the same body: one of its levels, or from 100 on all parts at a step of the body's.</summary>
    readonly record struct Key(object What, Body? On, long Parts, int Level, int Hidden);

    sealed class Piece
    {
        public uint Vertex, Cluster, Corner, Triangle, Vertices, Clusters, Corners, Triangles;
        public Shape? Shape;                    // none: all of it lies under something
        public int Users;
        public long Used;
        public bool Joined;
        public long Bytes => Cost(Vertices, Clusters, Corners, Triangles);
    }

    sealed class Step { public required Piece[] Pieces; public required (Shape shape, uint material)[] Parts; public bool Joined; }

    /// <summary>What of an outfit is on the card: the shapes of each step of the body's ladder, or null.</summary>
    public sealed class Look
    {
        public required (Shape shape, uint material)[]?[] Steps;
        public int First => Array.FindIndex(Steps, s => s != null);
    }

    public sealed class Outfit
    {
        public required PersonModel Model;
        public required Clothes Clothes;
        /// <summary>The frame's own.</summary>
        public Look? Look;
        public float Taller;
        /// <summary>How often nobody had it on when the frame looked, one after the other.</summary>
        public int Unworn;
        /// <summary>From the frame to the loading: how tall the nearest who wears it is on the screen, 0 when nobody does.</summary>
        public volatile float Tall;
        // the loading's own
        internal object? Of;
        internal int Idle;
        internal float Now;
    }

    sealed class Made
    {
        public required Body Body;
        public Step?[] Have = [];
        public List<File> Gear = [];
        public string[] Slots = [];
        public List<File> Own = [];
        public int Hidden = -1;                // into _hidden; -1 none
        public int Helm = -1;                  // into _helms; -1 for none that closes anything
        public bool Known;
    }

    sealed class Change { public required Outfit Outfit; public Look? Look; public ulong Time; public required List<Piece> Off; }

    readonly Scene _scene;
    readonly Sending _to;
    readonly Dictionary<PersonModel, Body> _bodies = [];
    readonly List<string> _sets = [];
    readonly Dictionary<(int slot, int set), File[]> _gear = [];
    readonly List<Pack> _packs = [];
    readonly uint _joined;

    /// <summary>Goes from a kind (0 hair, 1 beard, 2 horns, 3 the rest) and a number that is not 0 to the piece's file name.</summary>
    public Func<int, int, string?> Named = (_, _) => null;
    public readonly uint VertexRoom, ClusterRoom, CornerRoom, TriangleRoom;
    readonly Room _vertices, _clusters, _corners, _triangles;
    /// <summary>The most shapes somebody can have on at one step.</summary>
    public int MostParts { get; }

    static long Cost(uint vertices, uint clusters, uint corners, uint triangles) => vertices * 36L + clusters * 48L + corners * 4L + triangles * 16L;
    public long Bytes => Cost(VertexRoom, ClusterRoom, CornerRoom, TriangleRoom);
    public long Used => Cost(_vertices.Used, _clusters.Used, _corners.Used, _triangles.Used);

    /// <param name="bodies">Those that can be dressed, by name. Before the scene goes to the card: it gets all materials there may be.</param>
    /// <param name="budget">Bytes on the card.</param>
    public Wardrobe(Gpu gpu, Scene scene, string packs, IEnumerable<(string name, PersonModel model)> bodies, long budget)
    {
        (_scene, _to) = (scene, new(gpu));
        File? Take(string name, bool gear)
        {
            string path = $"{packs}/{name}.pack";
            if (!System.IO.File.Exists(path)) return null;
            var pack = Pack.Open(path, out string? why);
            if (pack == null) { Log.Warn($"{name}: {why}"); return null; }
            _packs.Add(pack);
            var m = new Model(pack);
            var f = new File { Model = m, Note = gear ? m.Gear() ?? new() : null, Slot = "" };
            f.Tones = [.. m.About.Materials.Select((n, k) => { uint made = scene.MadeMaterial(n, packs); return m.About.Parts.Any(p => p.Material == k && p.Coloured) ? scene.Coloured(made) : made; })];
            f.Plain = [.. m.About.Materials.Select((n, k) => n is { ColourMap: null, SeeThrough: false, CutOut: 0 } && scene.Materials[(int)f.Tones[k]] is { Pad0: 0, Pad2: 0 })];
            f.Average = [.. m.About.Materials.Select(n => n.ColourMap == null ? new Vector4(n.Colour[0], n.Colour[1], n.Colour[2], 1) : n.SeeThrough || n.CutOut > 0 ? default : new(n.Average[0], n.Average[1], n.Average[2], 1))];
            f.Holes = [.. m.About.Materials.Select(n => n is { ColourMap: not null, SeeThrough: false, CutOut: > 0 })];
            return f;
        }
        foreach (var (name, model) in bodies)
        {
            if ((Take($"people/{name}/{name}", false) ?? Take($"people/{name}", false)) is not { } skin) continue;
            var own = skin.Model.About.Own.Select(n => (n, Take($"people/{name}/{n.File}", false))).Where(o => o.Item2 != null).Select(o => (o.n, o.Item2!)).ToArray();
            _bodies[model] = new() { Name = name, Bones = model.Made, Skin = skin, Head = Take($"people/{name}/head", false), Own = own, Errors = [.. skin.Parts.MaxBy(p => p.Triangles.Length == 0 ? 0 : p.Triangles[0])!.Errors.Take(8)] };
        }
        if (Directory.Exists($"{packs}/gear"))
            foreach (string folder in Directory.GetDirectories($"{packs}/gear").Order(StringComparer.Ordinal))
            {
                string set = Path.GetFileName(folder);
                for (int slot = 0; slot < Slots.Length; slot++)
                {
                    // helm and helm@snout: whichever fits
                    var files = Directory.GetFiles(folder, "*.pack").Select(f => Path.GetFileNameWithoutExtension(f)!).Where(f => f.Split('@', '_')[0] == Slots[slot]).Order(StringComparer.Ordinal).Select(f => Take($"gear/{set}/{f}", true)).OfType<File>().ToArray();
                    if (files.Length > 0) _gear[(slot, _sets.Count)] = files;
                }
                _sets.Add(set);
            }
        MostParts = (_bodies.Count == 0 ? 0 : _bodies.Values.Max(b => b.Skin.Parts.Length + (b.Head?.Parts.Length ?? 0) + b.Own.GroupBy(o => o.note.Kind).Sum(k => k.Max(o => o.file.Parts.Length))))
            + Enumerable.Range(0, Slots.Length).Sum(s => _gear.Where(g => g.Key.slot == s).Select(g => g.Value.Max(f => f.Parts.Length)).DefaultIfEmpty().Max());
        _joined = scene.MadeMaterial(new() { Name = "joined", Kind = "cloth", Rough = 0.8f }, packs);
        scene.Coloured(_joined);

        // room in the shares that what there is has
        double v = 1, c = 1, k2 = 1, tr = 1;
        foreach (var f in _bodies.Values.SelectMany(b => b.Own.Select(o => o.file).Append(b.Skin).Append(b.Head ?? b.Skin)).Concat(_gear.Values.SelectMany(g => g)))
            foreach (int[] n in f.Model.About.Counts) { v += n[0]; c += n[1]; k2 += n[2]; tr += n[3]; }
        double share = budget / (v * 36 + c * 48 + k2 * 4 + tr * 16);
        (VertexRoom, ClusterRoom, CornerRoom, TriangleRoom) = ((uint)(v * share), (uint)(c * share * 1.1), (uint)(k2 * share * 1.1), (uint)(tr * share * 1.05));
        (_vertices, _clusters, _corners, _triangles) = (new(VertexRoom), new(ClusterRoom), new(CornerRoom), new(TriangleRoom));
        _thread = new(Work) { IsBackground = true, Name = "Wardrobe", Priority = ThreadPriority.BelowNormal };
        gpu.Closing += Dispose;
    }

    public bool Dresses(PersonModel model) => _bodies.ContainsKey(model);
    /// <summary>The number of a set by its folder's name, -1 when there is none.</summary>
    public int Set(string name) => _sets.IndexOf(name);

    // ---- the frame's side

    readonly Dictionary<(PersonModel, Clothes), Outfit> _known = [];
    readonly ConcurrentQueue<Outfit> _new = [];
    readonly ConcurrentQueue<Outfit> _old = [];
    readonly ConcurrentQueue<Change> _changes = [];
    readonly ConcurrentQueue<(ulong frame, List<Piece> pieces)> _gone = [];
    readonly Queue<(long sent, List<Piece> pieces)> _leaving = [];
    Change? _next;
    ulong _done;
    int _settled;
    volatile bool _stop;
    Exception? _failed;
    readonly Thread _thread;
    readonly AutoResetEvent _look = new(false);

    /// <summary>Everybody who wears something, or did.</summary>
    public readonly List<Outfit> Outfits = [];

    public Outfit Find(PersonModel model, in Clothes clothes)
    {
        if (_known.TryGetValue((model, clothes), out var o)) return o;
        _known[(model, clothes)] = o = new() { Model = model, Clothes = clothes };
        Outfits.Add(o);
        _new.Enqueue(o);
        return o;
    }

    /// <summary>Nobody has had this on for a while.</summary>
    public void Forget(int i)
    {
        var o = Outfits[i];
        _known.Remove((o.Model, o.Clothes));
        Outfits[i] = Outfits[^1];
        Outfits.RemoveAt(Outfits.Count - 1);
        _old.Enqueue(o);
    }

    /// <summary>Before people are sent to the card: hands over what has arrived.</summary>
    /// <param name="finished">The last frame that is wholly drawn.</param>
    public bool Frame(People people, ulong frame, ulong finished)
    {
        if (_failed != null) throw new InvalidOperationException("Dressing stopped: " + _failed.Message, _failed);
        Volatile.Write(ref _done, finished);
        // what somebody wore is free once they were sent anew and the frames before that are drawn
        while (_leaving.TryPeek(out var l) && people.Sent >= l.sent) { _leaving.Dequeue(); _gone.Enqueue((frame, l.pieces)); }
        ulong there = _to.Arrived, time = 0;
        while ((_next ??= _changes.TryDequeue(out var q) ? q : null) is { } n && n.Time <= there)
        {
            _next = null;
            time = Math.Max(time, n.Time);
            n.Outfit.Look = n.Look;
            people.Changed(n.Outfit);
            if (n.Off.Count > 0) _leaving.Enqueue((people.Asked, n.Off));
        }
        Volatile.Write(ref _waiting, _leaving.Count);
        _to.Use(time);
        _look.Set();
        return time > 0;
    }

    /// <summary>Whether everybody has on what they should, as finely as they should. Asked between frames.</summary>
    public bool Settled => _failed != null || Asked && Volatile.Read(ref _settled) > 2 && _changes.IsEmpty && _next == null && _new.IsEmpty;
    public void Unsettle() { Asked = false; Volatile.Write(ref _settled, 0); }
    /// <summary>The frame has said what is wanted since <see cref="Unsettle"/>.</summary>
    public bool Asked;

    /// <summary>1 when everybody has the detail they should; larger when all are taken that much coarser because the room is short.</summary>
    public float Squeeze { get; private set; } = 1;
    public string State => $"{Volatile.Read(ref _worn)} outfits worn, {Used >> 20} of {Bytes >> 20} MB, {_pieces.Count} shapes, {_joinedBytes >> 20} MB of whole outfits, squeeze {Squeeze:0.00}, {Read >> 20} MB read";
    int _worn;

    /// <summary>The step of a body's ladder for somebody so tall on the screen, a share of its height as objects.comp has it.</summary>
    public static int StepAt(in Group g, int steps, float tall)
    {
        for (int i = 0; i < Math.Min(steps, 8); i++) if (tall >= (i < 4 ? g.Cuts[i] : g.More[i - 4])) return i;
        return steps - 1;
    }

    // ---- the thread's side

    Memory _toVertices, _toSkins, _toColours, _toClusters, _toCorners, _toLocal, _toTriangles;
    uint _vertex0, _cluster0, _corner0, _triangle0;

    /// <summary>Called by the renderer once its buffers stand, each with this room right behind what the scene brought.</summary>
    public void Start(Memory vertices, Memory skins, Memory colours, Memory clusters, Memory corners, Memory local, Memory triangles)
    {
        (_toVertices, _toSkins, _toColours, _toClusters, _toCorners, _toLocal, _toTriangles) = (vertices, skins, colours, clusters, corners, local, triangles);
        (_vertex0, _cluster0, _corner0, _triangle0) = ((uint)_scene.Vertices.Count, (uint)_scene.ClusterList.Count, (uint)_scene.ClusterVertices.Count, (uint)_scene.LocalTriangles.Count);
        _thread.Start();
    }

    readonly Dictionary<Key, Piece> _pieces = [];
    readonly List<Outfit> _all = [];
    readonly List<bool[]> _hidden = [];
    readonly List<GearNote.Closed> _helms = [];
    readonly Dictionary<string, int> _hides = [];
    readonly Dictionary<(File, string?, int), (Level?[] levels, Fit?[]? fits)> _read = [];
    long _readBytes, _joinedBytes, _clock;
    int _roomy;
    public long Read { get; private set; }

    void Work()
    {
        try
        {
            while (!_stop)
            {
                while (_gone.TryPeek(out var g) && g.frame < Volatile.Read(ref _done)) { _gone.TryDequeue(out g); foreach (var p in g.pieces) p.Users--; }
                while (_new.TryDequeue(out var o)) { o.Of = new Made { Body = _bodies[o.Model], Have = new Step?[_bodies[o.Model].Steps] }; _all.Add(o); }
                while (_old.TryDequeue(out var o))
                {
                    _all.Remove(o);
                    var m = (Made)o.Of!;
                    var off = m.Have.Where(h => h != null).SelectMany(h => h!.Pieces).ToList();
                    if (off.Count > 0) { Array.Clear(m.Have); Hand(o, m, off); }
                }
                if (_changes.Count < 256 && Round()) { Volatile.Write(ref _settled, 0); continue; }
                Flush();
                Interlocked.Increment(ref _settled);
                _look.WaitOne(20);
            }
        }
        catch (Exception e) { _failed = e; Log.Fail("Dressing: " + e); }
    }

    static int Wanted(Outfit o, float tall) => StepAt(o.Model.Detail, ((Made)o.Of!).Body.Steps, tall);

    /// <summary>One look round and one piece of work, the nearest first. False when there was nothing to do.</summary>
    bool Round()
    {
        _clock++;
        foreach (var o in _all) o.Now = o.Tall;
        _all.Sort(static (a, b) => b.Now.CompareTo(a.Now));
        int worn = 0;
        foreach (var o in _all)
        {
            if (o.Now > 0) { worn++; o.Idle = 0; } else o.Idle++;
            var m = (Made)o.Of!;
            int keep = o.Now > 0 ? Wanted(o, o.Now * Late / Squeeze) : o.Idle > 100 ? m.Have.Length : 0;
            bool less = false;
            for (int s = 0; s < keep; s++) less |= m.Have[s] != null;
            if (!less) continue;
            var off = new List<Piece>();
            for (int s = 0; s < keep; s++) if (m.Have[s] is { } step) { off.AddRange(step.Pieces); m.Have[s] = null; }
            Hand(o, m, off);
            return true;
        }
        Volatile.Write(ref _worn, worn);
        // something for everybody first, then what the nearest are missing
        for (int i = 0; i < worn; i++) if (Array.TrueForAll(((Made)_all[i].Of!).Have, s => s == null)) return Fetch(_all[i], ((Made)_all[i].Of!).Have.Length - 1);
        for (int i = 0; i < worn; i++)
        {
            var o = _all[i]; var m = (Made)o.Of!;
            for (int s = m.Have.Length - 1, want = Wanted(o, o.Now * Early / Squeeze); s >= want; s--) if (m.Have[s] == null) return Fetch(o, s);
        }
        if (Squeeze > 1 && ++_roomy > 100) { _roomy = 0; if (Wearing() < Bytes * 0.6f) { Squeeze = MathF.Max(1, Squeeze / 1.1f); return true; } }
        return false;
    }

    long Wearing() { long n = 0; foreach (var p in _pieces.Values) if (p.Users > 0) n += p.Bytes; return n; }

    /// <summary>Hands the frame what an outfit now looks like, and what it no longer needs.</summary>
    void Hand(Outfit o, Made m, List<Piece> off)
    {
        _ready.Add(new() { Outfit = o, Look = Array.TrueForAll(m.Have, s => s == null) ? null : new() { Steps = [.. m.Have.Select(s => s?.Parts)] }, Off = off });
        if (_ready.Count == 16) Flush();
    }

    /// <summary>What is not on its way yet: several go together.</summary>
    readonly List<Change> _ready = [];

    void Flush()
    {
        _to.Submit();
        foreach (var c in _ready) { c.Time = _to.Time; _changes.Enqueue(c); }
        _ready.Clear();
    }

    bool Fetch(Outfit o, int step)
    {
        var m = (Made)o.Of!;
        if (!m.Known) Know(o, m);
        var parts = Parts(m, step);
        var pieces = new List<Piece>(); var shapes = new List<(Shape, uint)>();
        bool Add(Piece? p, uint material)
        {
            if (p == null) return false;
            p.Users++; p.Used = _clock;
            pieces.Add(p);
            if (p.Shape != null) shapes.Add((p.Shape, material));
            return true;
        }
        // all in one, where it is small and there is room; what lets light through stays apart
        bool joined = false, all = true;
        // far off all of it together may weigh twice what the bare body does, as close as this step has to be, but no more than one triangle for each pixel:
        // where this error is one, somebody covers about 1.2 / error^2 of them, seen from in front, and half of what they have on faces away
        float error = m.Body.Errors[step];
        int goal = error < Fine ? 0 : Math.Min(2 * m.Body.Skin.Parts.Sum(p => { int l = People.Nearest(p.Errors, m.Body.Errors[step]); return l < p.Triangles.Length ? p.Triangles[l] : 0; }), (int)MathF.Max(1.2f / (error * error), 700));
        var one = step < Whole || (goal > 0 ? goal : parts.Sum(p => p.triangles)) > MostJoined || _joinedBytes > Bytes * JoinedShare ? [] : parts.Where(p => p.key.Level >= 100).ToList();
        if (one.Count > 1)
        {
            var key = new Key(o, null, 0, step, -1);
            all = joined = Add(_pieces.GetValueOrDefault(key) ?? Lay(key, Joined.Make([.. one.SelectMany(p => Raw(p.key))], goal, error), true), _joined);
            parts.RemoveAll(one.Contains);
        }
        foreach (var (key, material, _) in parts)
            all = all && Add(_pieces.GetValueOrDefault(key) ?? Lay(key, key.Level >= 100 ? Joined.Make([.. Raw(key)], goal / 6, error) : Plainly(Raw(key)), false), material);
        if (!all) { foreach (var p in pieces) p.Users--; return MakeRoom(); }
        m.Have[step] = new() { Pieces = [.. pieces], Parts = [.. shapes], Joined = joined };
        Hand(o, m, []);
        return true;
    }

    /// <summary>Throws out what nobody has worn for longest. When everything is worn, all are taken coarser.</summary>
    bool MakeRoom()
    {
        Key? oldest = null; long when = long.MaxValue;
        foreach (var (k, p) in _pieces) if (p.Users == 0 && p.Used < when && p.Used < _clock) (oldest, when) = (k, p.Used);        // not what was just laid for the outfit that found no room
        if (oldest is { } key)
        {
            _pieces.Remove(key, out var p);
            Give(p!);
            return true;
        }
        // room that is on its way back comes first
        if (_ready.Count > 0 || !_changes.IsEmpty || !_gone.IsEmpty || Volatile.Read(ref _waiting) > 0) return false;
        if (Squeeze >= 100) return false;
        Squeeze = MathF.Min(Squeeze * 1.15f, 100);
        return true;
    }
    int _waiting;

    void Give(Piece p)
    {
        _vertices.Give(p.Vertex, p.Vertices); _clusters.Give(p.Cluster, p.Clusters); _corners.Give(p.Corner, p.Corners); _triangles.Give(p.Triangle, p.Triangles);
        if (p.Joined) _joinedBytes -= p.Bytes;
    }

    // ---- what an outfit is made of

    void Know(Outfit o, Made m)
    {
        var race = m.Body;
        for (int slot = 0; slot < Slots.Length; slot++)
            if (o.Clothes.Set(slot) is >= 0 and var set && _gear.TryGetValue((slot, set), out var files) && Array.Find(files, f => f.Fits(race.Name)) is { } f) m.Gear.Add(f);
        m.Slots = [.. m.Gear.Select(f => f.Note!.Slot)];
        foreach (var kind in race.Own.GroupBy(n => n.note.Kind))
        {
            int which = Array.IndexOf(Kinds, kind.Key), pick = o.Clothes.Pick(which < 0 ? 3 : which);
            // the rest is chosen by name among all that is left; a race that hasn't got the piece shows its first
            string? name = pick is 0 or 255 ? null : Named(which < 0 ? 3 : which, pick);
            if (pick == 255 && which >= 0) continue;
            var own = kind.FirstOrDefault(n => n.note.File == name);
            if (own.file == null) own = kind.First();
            if (own.note.Drawn(m.Slots)) m.Own.Add(own.file);
        }
        if (m.Gear.Count > 0)
        {
            race.Points ??= [.. Levels(race.Skin, null, race.Skin.Model.Steps - 1).levels.Select(l => l == null ? null : new Level { Points = l.Points, Skin = l.Skin })];
            var hidden = GearNote.Covered([.. m.Gear.Select(f => f.Note!)], race.Name, race.Points, race.Skin.Model.About.Bones);
            if (m.Gear.Select(f => f.Note!.Closes.GetValueOrDefault(race.Name)).FirstOrDefault(c => c != null) is { } helm && (m.Helm = _helms.IndexOf(helm)) < 0) { m.Helm = _helms.Count; _helms.Add(helm); }
            string print = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(hidden.AsSpan())));
            if (!_hides.TryGetValue(print, out m.Hidden)) { _hides[print] = m.Hidden = _hidden.Count; _hidden.Add(hidden); }
        }
        m.Known = true;
    }

    /// <summary>The shapes of an outfit at one step of its body's ladder.</summary>
    List<(Key key, uint material, int triangles)> Parts(Made m, int step)
    {
        var all = new List<(Key, uint, int)>();
        Take(m.Body.Skin, false);
        if (m.Body.Head != null) Take(m.Body.Head, false);
        foreach (var f in m.Own) Take(f, false);
        foreach (var f in m.Gear) Take(f, true);
        return all;

        void Take(File f, bool gear)
        {
            int hidden = f == m.Body.Skin ? m.Hidden : gear ? -1 : m.Helm, triangles = 0;
            long whole = 0;
            for (int k = 0; k < f.Parts.Length; k++)
            {
                var part = f.Parts[k];
                if (part.Errors.Length == 0 || gear && f.Note!.Leaves(m.Body.Name, part, m.Slots)) continue;
                int level = People.Nearest(part.Errors, True(f, m.Body, step)), n = level < part.Triangles.Length ? part.Triangles[level] : 0;
                bool holes = f.Average[part.Material].W == 0, afar = holes && f.Holes[part.Material] && m.Body.Errors[step] >= Afar;
                if (afar && Vector3.Distance(new(part.Lo), new(part.Hi)) < 8 * m.Body.Errors[step]) continue;
                if (step >= Whole && (f.Plain[part.Material] || step >= Flat && !holes || afar)) { whole |= 1L << k; triangles += n; }
                else all.Add((new(f, m.Body, 1L << k, level, hidden), f.Tones[part.Material], n));
            }
            if (whole != 0) all.Add((new(f, m.Body, whole, 100 + step, hidden), _joined, triangles));
        }
    }

    /// <summary>How far off a file's levels may be at a step of the body's ladder: a face is what people look at, and all in it is small.</summary>
    static float True(File f, Body body, int step) => body.Errors[step] * (f == body.Head ? 0.5f : 1f);

    /// <summary>The parts of a shape as they come out of their file.</summary>
    IEnumerable<Joined.Part> Raw(Key key)
    {
        var f = (File)key.What;
        var body = key.On!;
        if (!f.To.TryGetValue(body, out var to)) f.To[body] = to = BoneNote.On(f.Model.About.Bones, n => body.Bones.Find(n));
        for (int k = 0; k < f.Parts.Length; k++)
        {
            if ((key.Parts >> k & 1) == 0) continue;
            var part = f.Parts[k];
            int level = key.Level >= 100 ? People.Nearest(part.Errors, True(f, body, key.Level - 100)) : key.Level;
            var (levels, fits) = Levels(f, f.Model.About.Fits.Contains(body.Name) ? body.Name : null, part.Errors.Length - 1 - level);
            if (levels[k] is not { } one) continue;
            if (key.Hidden >= 0) one = f == body.Skin ? one.Without(_hidden[key.Hidden]) : _helms[key.Hidden].Bare(one);
            if (one.Cuts.Length > 0) yield return new(one, fits?[k], to, f.Holes[part.Material] ? new(new Vector3(f.Model.About.Materials[part.Material].Average), 1) : f.Average[part.Material], f == body.Head);
        }
    }

    (Level?[] levels, Fit?[]? fits) Levels(File f, string? race, int step)
    {
        if (_read.TryGetValue((f, race, step), out var had)) return had;
        long bytes = f.Model.Pack.Sections[$"g{step}"].Length + (race == null ? 0 : f.Model.Pack.Sections.TryGetValue($"g{step}.{race}", out var s) ? s.Length : 0);
        if (_readBytes + bytes > MostRead) { _read.Clear(); _readBytes = 0; }
        _readBytes += bytes; Read += bytes;
        return _read[(f, race, step)] = (f.Model.Step(step), race == null ? null : f.Model.StepFor(race, step));
    }

    /// <summary>One part with its own pictures, on the body it is for. Nothing where gear hides all of it.</summary>
    static Level Plainly(IEnumerable<Joined.Part> one)
    {
        if (one.FirstOrDefault() is not { Level: { } level } p) return new();
        var (_, fit, to, _, _) = p;
        var corners = level.Corners.AsSpan().ToArray();
        if (fit != null) for (int i = 0; i < corners.Length; i++) (corners[i].At, corners[i].Normal) = (fit.At[i], fit.Normal[i]);
        var skin = level.Skin.AsSpan().ToArray();
        for (int i = 0; i < skin.Length; i += 2) skin[i] = Scene.Remapped(skin[i], to, false);
        var cuts = level.Cuts.AsSpan().ToArray();
        for (int i = 0; i < cuts.Length; i++)
        {
            var lies = fit == null ? cuts[i] : fit.Cuts[i];        // only skin loses clusters to Without(), and skin has no fit
            cuts[i] = cuts[i] with { Centre = lies.Centre, Radius = lies.Radius, Axis = lies.Axis, Cutoff = lies.Cutoff, Bones = lies.Bones == Scene.None ? Scene.None : Scene.Remapped(lies.Bones, to, true) };
        }
        return new() { Corners = corners, Skin = skin, Colour = level.Colour, Cuts = cuts, CutCorners = level.CutCorners, Local = level.Local, Triangles = level.Triangles };
    }

    // ---- onto the card

    /// <summary>Lays a shape into the room and sends it, without the corners that nothing uses. Null when there is no room.</summary>
    Piece? Lay(Key key, Level level, bool joined)
    {
        // only the corners of clusters that are still there
        var number = new uint[level.Corners.Length];
        var kept = new List<int>(level.Corners.Length);
        var own = new List<uint>(level.CutCorners.Length);
        var cuts = new Cut[level.Cuts.Length];
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = level.Cuts[i] with { Corners = (uint)own.Count };
            for (uint k = level.Cuts[i].Corners, end = k + (level.Cuts[i].Counts & 255); k < end; k++)
            {
                own.Add(Number(level.CutCorners[k]));
            }
        }
        // a cluster knows one corner a place; the triangles name the others there too, on the far side of a seam
        var triangles = new uint[level.Triangles.Length];
        for (int i = 0; i < triangles.Length; i++) triangles[i] = Number(level.Triangles[i]);
        uint Number(uint v)
        {
            if (number[v] == 0) { kept.Add((int)v); number[v] = (uint)kept.Count; }
            return number[v] - 1;
        }
        var p = new Piece { Vertices = (uint)kept.Count, Clusters = (uint)cuts.Length, Corners = (uint)own.Count, Triangles = (uint)level.Local.Length, Joined = joined, Used = _clock };
        if (cuts.Length == 0) return _pieces[key] = p;
        (p.Vertex, p.Cluster, p.Corner, p.Triangle) = (_vertices.Take(p.Vertices), _clusters.Take(p.Clusters), _corners.Take(p.Corners), _triangles.Take(p.Triangles));
        if (p.Vertex == Room.Full || p.Cluster == Room.Full || p.Corner == Room.Full || p.Triangle == Room.Full)
        {
            if (p.Vertex != Room.Full) _vertices.Give(p.Vertex, p.Vertices);
            if (p.Cluster != Room.Full) _clusters.Give(p.Cluster, p.Clusters);
            if (p.Corner != Room.Full) _corners.Give(p.Corner, p.Corners);
            if (p.Triangle != Room.Full) _triangles.Give(p.Triangle, p.Triangles);
            return null;
        }
        uint v0 = _vertex0 + p.Vertex, c0 = _cluster0 + p.Cluster, k0 = _corner0 + p.Corner, t0 = _triangle0 + p.Triangle;
        var corners = new Core.Corner[kept.Count]; var skin = new uint[2 * kept.Count]; var colour = new uint[kept.Count];
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < corners.Length; i++)
        {
            int from = kept[i];
            corners[i] = level.Corners[from];
            (skin[2 * i], skin[2 * i + 1], colour[i]) = (level.Skin[2 * from], level.Skin[2 * from + 1], level.Colour.Length > 0 ? level.Colour[from] : ~0u);
            lo = Vector3.Min(lo, corners[i].At); hi = Vector3.Max(hi, corners[i].At);
        }
        var clusters = new Cluster[cuts.Length];
        for (int i = 0; i < cuts.Length; i++) { ref var c = ref cuts[i]; clusters[i] = new() { Centre = c.Centre, Radius = c.Radius, Axis = c.Axis, Cutoff = c.Cutoff, Vertices = c.Corners + k0, Triangles = c.Triangles + t0, Counts = c.Counts, Pad = c.Bones }; }
        for (int i = 0; i < own.Count; i++) own[i] += v0;
        for (int i = 0; i < triangles.Length; i++) triangles[i] += v0;
        _to.Send<Core.Corner>(_toVertices, v0, corners);
        _to.Send<uint>(_toSkins, 2ul * (v0 - (uint)_scene.Skinned), skin);
        _to.Send<uint>(_toColours, v0, colour);
        _to.Send<Cluster>(_toClusters, c0, clusters);
        _to.Send<uint>(_toCorners, k0, CollectionsMarshal.AsSpan(own));
        _to.Send<uint>(_toLocal, t0, level.Local);
        _to.Send<uint>(_toTriangles, 3ul * t0, triangles);
        p.Shape = new(c0, p.Clusters, t0, p.Triangles, (lo + hi) / 2, (hi - lo).Length() / 2 * 1.0001f + 1e-4f, lo, hi);
        if (joined) _joinedBytes += p.Bytes;
        return _pieces[key] = p;
    }

    public void Dispose()
    {
        _stop = true;
        _look.Set();
        if (_thread.IsAlive) _thread.Join();
        foreach (var p in _packs) p.Dispose();
    }
}
