using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Sapien.Core;

namespace Sapien.Bake;

/// <summary>Content to packs: `Sapien bake CONTENT PACKS [-only TEXT] [-again]`. Only what changed is made again.</summary>
public sealed class Baker(string content, string packs, bool again = false)
{
    /// <summary>Goes up when the same file would bake to something else.</summary>
    const int Recipe = 17;
    /// <summary>A mesh used once is joined with its neighbours of the same material and cut into pieces this wide, in metres.</summary>
    const float PieceWidth = 12;
    static readonly HashSet<string> Ahead = ["people", "creatures", "gear", "held", "clips"];

    readonly Pictures _pictures = new(packs);

    /// <summary>Returns how many failed. One broken file never stops the others.</summary>
    public int Run(string? only)
    {
        var watch = Stopwatch.StartNew();
        int made = 0, kept = 0, failed = 0;
        // side by side; a big building can take a gigabyte or two on the way
        long room = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 30;
        var ways = new ParallelOptions { MaxDegreeOfParallelism = (int)Math.Clamp(room / 3, 1, Environment.ProcessorCount) };
        var files = Directory.EnumerateFiles(content, "*.glb", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(files, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), ways, file =>
        {
            string name = NameOf(file);
            if (only != null && !name.Contains(only)) return;
            try { if (Bake(file, name)) Interlocked.Increment(ref made); else Interlocked.Increment(ref kept); }
            catch (Exception e) { Interlocked.Increment(ref failed); Log.Fail($"{name}: {e.Message}"); if (Environment.GetEnvironmentVariable("TRACE") != null) Log.Say(e.ToString()); }
        });
        foreach (string file in Directory.EnumerateFiles(content, "*.level.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = "levels/" + Path.GetFileName(file)[..^".level.json".Length];
            if (only != null && !name.Contains(only)) continue;
            try { if (LevelBake.Bake(file, name, packs, again)) made++; else kept++; }
            catch (Exception e) { failed++; Log.Fail($"{name}: {e.Message}"); }
        }
        Log.Say($"{made} baked, {kept} unchanged, {failed} failed, {_pictures.New} new pictures, {watch.Elapsed.TotalSeconds:0.0} s");
        return failed;
    }

    /// <summary>city/tavern/tavern.glb is city/tavern; people/redorc_m/head.glb is people/redorc_m/head.</summary>
    string NameOf(string file)
    {
        string path = Path.GetRelativePath(content, file).Replace('\\', '/')[..^4];
        int slash = path.LastIndexOf('/');
        return slash > 0 && path[..slash].EndsWith("/" + path[(slash + 1)..]) ? path[..slash] : path;
    }

    bool Bake(string file, string name)
    {
        string to = Path.Combine(packs, name + ".pack");
        string source;
        string kind = name.Split('/')[0];
        using (var f = File.OpenRead(file)) source = $"{Recipe} {Convert.ToHexStringLower(SHA256.HashData(f))}";
        if (kind == "people") source += " steps down to 250";
        string beside = Path.ChangeExtension(file, ".json");
        byte[]? gear = kind == "gear" && File.Exists(beside) ? File.ReadAllBytes(beside) : null;
        if (gear != null) source += " " + Convert.ToHexStringLower(SHA256.HashData(gear));
        OwnNote[] own = [];
        if (kind == "people" && File.Exists(beside))
        {
            using var told = JsonDocument.Parse(File.ReadAllBytes(beside));
            if (told.RootElement.TryGetProperty("pieces", out var pieces)) own = pieces.Deserialize<OwnNote[]>(Notes.Way)!;
            if (own.Length > 0) source += " " + string.Join(' ', own.Select(o => $"{o.File}:{string.Join('+', o.Under)}{(o.Default ? "!" : "")}"));
        }
        if (!again) using (var old = Pack.Open(to, out _)) if (old != null && old.Note<ModelNote>().Source == source) return false;
        var watch = Stopwatch.StartNew();
        var s = new Source(file, Ahead.Contains(kind), kind == "people");
        double read = watch.Elapsed.TotalSeconds;
        var materials = s.Materials(_pictures, Path.GetDirectoryName(file)!);
        double pictures = watch.Elapsed.TotalSeconds - read;
        var parts = Parts(s, materials).AsParallel().AsOrdered().Select(p => (p, levels: Levels(p, materials[p.Material].CutOut > 0))).ToArray();

        var notes = new List<PartNote>();
        var places = new List<Matrix4x4>();
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var (p, levels) in parts)
        {
            var (a, b) = p.Whole ?? Shapes.Box(p.Mesh.At);
            notes.Add(new()
            {
                Name = p.Name, Material = p.Material, Errors = [.. levels.Select(l => l.error)], Below = p.Hand != null ? [.. p.Hand.Select(h => h.Below)] : [], Triangles = [.. levels.Select(l => l.level.Local.Length)],
                Coloured = levels[0].level.Colour.Length > 0,
                Lo = [a.X, a.Y, a.Z], Hi = [b.X, b.Y, b.Z], Skinned = p.Skinned, Without = p.Without, Places = p.Places.Count,
            });
            places.AddRange(p.Places);
            foreach (var m in p.Places)
                for (int i = 0; i < 8; i++) { var c = Vector3.Transform(new((i & 1) == 0 ? a.X : b.X, (i & 2) == 0 ? a.Y : b.Y, (i & 4) == 0 ? a.Z : b.Z), m); lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c); }
        }
        if (parts.Length == 0) lo = hi = Vector3.Zero;

        int middle = 0; var far = kind == "looks" ? [] : Far(parts, materials, lo, hi, out middle);
        if (far.Count > 0) materials = [.. materials, new() { Name = "far", Rough = 0.85f }];

        var sections = new List<(string, byte[])>();
        byte[] Bytes(Action<BinaryWriter> write) { using var m = new MemoryStream(); using (var w = new BinaryWriter(m)) write(w); return m.ToArray(); }
        void Rows(BinaryWriter w, IEnumerable<Matrix4x4> all) { foreach (var m in all) foreach (float x in new[] { m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43 }) w.Write(x); }
        sections.Add(("places", Bytes(w => Rows(w, places))));
        int steps = parts.Length == 0 ? 0 : parts.Max(p => p.levels.Count);
        var fits = s.Fits.Order(StringComparer.Ordinal).ToArray();
        var counts = new List<int[]>();
        static int[] Count(IEnumerable<Level> all) => [all.Sum(l => l.Corners.Length), all.Sum(l => l.Cuts.Length), all.Sum(l => l.CutCorners.Length), all.Sum(l => l.Local.Length)];
        for (int step = 0; step < steps; step++)
        {
            var now = parts.Where(p => step < p.levels.Count).Select(p => (p.p, p.levels[^(step + 1)])).ToArray();
            counts.Add(Count(now.Select(x => x.Item2.level)));
            sections.Add(($"g{step}", Bytes(w => { foreach (var (_, l) in now) l.level.Write(w); })));
            foreach (string body in fits)
                sections.Add(($"g{step}.{body}", Bytes(w =>
                {
                    foreach (var (_, l) in now)
                    {
                        var (at, normal) = l.mesh.Fits.TryGetValue(body, out var f) ? f : (l.mesh.At, l.mesh.Normal);
                        var cuts = (Cut[])l.level.Cuts.Clone();
                        Shapes.Measure(l.level, at, cuts);
                        w.Put(at); w.Put([.. normal.Select(Shapes.Fold)]); w.Put(cuts);
                    }
                })));
        }
        for (int step = 0; step < middle; step++)
        {
            int l = middle - 1 - step;
            counts.Add(Count(far.Select(f => f.levels[l])));
            sections.Add(($"mid{step}", Bytes(w => { foreach (var (_, levels) in far) levels[l].Write(w); })));
        }
        counts.Add(Count(far.SelectMany(f => f.levels[middle..])));
        if (far.Count > 0) sections.Add(("far", Bytes(w => { foreach (var (_, levels) in far) foreach (var l in levels[middle..]) l.Write(w); })));
        if (s.Bones.Count > 0) sections.Add(("bones", Bytes(w => { Rows(w, s.Rest); Rows(w, s.Back); })));
        if (s.Clips.Count > 0)
            sections.Add(("clips", Bytes(w =>
            {
                foreach (var m in s.Clips.SelectMany(c => c.locals))
                {
                    Matrix4x4.Decompose(m, out _, out var turn, out var at);
                    foreach (float x in new[] { at.X, at.Y, at.Z, turn.X, turn.Y, turn.Z, turn.W }) w.Write(x);
                }
            })));
        if (s.Solids.Count > 0) sections.Add(("solids", Bytes(w => { foreach (var (_, m) in s.Solids) { w.Put(m.At); w.Put(m.Tris); } })));

        if (gear != null) { _ = JsonSerializer.Deserialize<GearNote>(gear, Notes.Way); sections.Add(("gear", gear)); }

        var about = new ModelNote
        {
            Source = source, Name = name, Lo = [lo.X, lo.Y, lo.Z], Hi = [hi.X, hi.Y, hi.Z], Materials = materials, Parts = [.. notes], Far = [.. far.Select(f => f.note)], Middle = middle, Counts = [.. counts], Bones = [.. s.Bones], Sockets = [.. s.Sockets], Doors = [.. s.Doors], Lamps = [.. s.Lamps],
            Clips = [.. s.Clips.Select(c => c.note)], Solids = [.. s.Solids.Select(x => x.note)], Body = s.Body, Fits = fits, Own = own, Warnings = [.. s.Warnings],
        };
        sections.Insert(0, ("about", Notes.Bytes(about)));
        Pack.Write(to, sections);
        long fine = parts.Sum(p => (long)p.levels[0].level.Local.Length * p.p.Places.Count), coarse = parts.Sum(p => (long)p.levels[^1].level.Local.Length * p.p.Places.Count);
        Log.Say($"{name}: {parts.Length} parts at {places.Count} places, {fine} triangles down to {coarse}{(far.Count > 0 ? $", far {string.Join(" and ", Enumerable.Range(0, far.Max(f => f.note.Errors.Length)).Select(i => far.Sum(f => i < f.note.Triangles.Length ? f.note.Triangles[i] : 0)))}" : "")}, {materials.Length} materials, {s.Bones.Count} bones, {s.Clips.Count} clips, {new FileInfo(to).Length / 1024} KB, " +
            $"{watch.Elapsed.TotalSeconds:0.0} s (pictures {pictures:0.0})");
        foreach (string w in s.Warnings) Log.Warn($"{name}: {w}");
        return true;
    }

    /// <summary>How rough the two shapes for far away are, as shares of the model's size.</summary>
    static readonly float[] FarErrors = [1 / 260f, 1 / 100f];
    static readonly int[] MostFar = [6000, 1000];
    const int AlwaysHere = 1000;
    static readonly (float share, int most)[] Roughest = [(1 / 100f, 1000), (1 / 45f, 200)];
    /// <summary>Finer simple shapes for large buildings, at most so many, each half as rough as the one after it, and none finer than so many metres.</summary>
    const int MostMiddle = 3; const float FinestShell = 0.08f;

    /// <summary>A whole building as one shape, when it is made of so much that even its coarse parts are a burden. Its material is the one after the model's own.</summary>
    static List<(PartNote note, Level[] levels)> Far((Made part, List<(Level level, float error, Mesh mesh)> levels)[] parts, MaterialNote[] materials, Vector3 lo, Vector3 hi, out int middle)
    {
        middle = 0;
        float size = (hi - lo).Length(), cell = size * FarErrors[0];
        if (size < 1e-3f || parts.Any(p => p.part.Skinned)) return [];
        // leaves thin out by themselves (Shapes.Thinner): a skin round them would be a boulder on a stick
        long Weight(Made p) => (long)p.Mesh.Tris.Length * p.Places.Count;
        if (parts.Where(p => materials[p.part.Material].CutOut > 0).Sum(p => Weight(p.part)) > parts.Sum(p => Weight(p.part)) / 2) return [];
        // what the parts still are where the simple shape would take over
        long own = parts.Sum(p => (long)p.levels.Last(l => l.error == 0 || l.error < size / 160).level.Local.Length * p.part.Places.Count);
        if (parts.Sum(p => p.part.Places.Count) < 24 && own < 2000) return [];
        // of every part the coarsest level that is still true to a fraction of a cell
        IEnumerable<(Mesh, List<Matrix4x4>, Vector3)> Solid(float off) =>
            parts.Where(p => !materials[p.part.Material].SeeThrough).Select(p => (p.levels.Last(l => l.error == 0 || l.error < off).mesh, p.part.Places, new Vector3(materials[p.part.Material].Average)));
        var skin = Shell.Make(Solid(cell * 0.3f), lo, hi, ref cell);
        if (skin.Tris.Length == 0) return [];
        // no more triangles than the pixels it will ever cover can show, and well below its own parts, or it would be no help
        var near = Shell.Simpler(skin, cell, Math.Min(skin.Tris.Length / 3 / 16, (int)Math.Min(MostFar[0], Math.Max(own, 1000) / 2)), 20);
        var coarse = Shell.Simpler(near, size * FarErrors[1] * 0.7f, Math.Min(near.Tris.Length / 3 / 5, MostFar[1]), 5);
        var levels = new List<(Mesh mesh, float error)> { (Shell.Crisp(near), MathF.Max(size / 160, cell * 1.6f)) };      // its shading is blurred over more than its shape is off
        if (coarse.Tris.Length > 0 && coarse.Tris.Length < near.Tris.Length * 0.7f) levels.Add((Shell.Crisp(coarse), size * FarErrors[1] * 1.5f));
        // and rougher skins of their own, which no loose lath keeps large: a thousand houses on the horizon are a few dozen pixels each
        foreach (var (share, most) in Roughest)
        {
            float wide = size * share * 0.7f;
            var small = Shell.Simpler(Shell.Make(Solid(wide * 0.3f), lo, hi, ref wide), wide, most, 12);
            if (small.Tris.Length > 0 && small.Tris.Length < levels[^1].mesh.Tris.Length * 0.6f && size * share * 1.5f > levels[^1].error) levels.Add((Shell.Crisp(small), size * share * 1.5f));
        }
        // finer ones for the way in between: parts, however coarse, are too much for a palace that is a few hundred pixels wide
        for (float error = levels[0].error / 2; middle < MostMiddle && error >= FinestShell; error /= 2)
        {
            long parted = parts.Sum(p => (long)p.levels.Last(l => l.error == 0 || l.error < error).level.Local.Length * p.part.Places.Count);
            int before = levels[0].mesh.Tris.Length / 3, most = (int)Math.Min(before * 5L / 2, parted / 3);
            if (most < before * 1.5f) break;
            float fine = error * 0.9f, asked = fine;
            var closer = Shell.Make(Solid(fine * 0.3f), lo, hi, ref fine, true);
            if (fine > asked * 1.3f) break;
            var mesh = Shell.Crisp(Shell.Simpler(closer, fine, most, 20));
            if (mesh.Tris.Length / 3 > parted / 2) break;
            levels.Insert(0, (mesh, MathF.Max(error, fine * 1.1f)));
            middle++;
        }
        // what is always loaded, for every building of a city at once, is only the roughest
        while (middle < levels.Count - 1 && levels[middle].mesh.Tris.Length / 3 > AlwaysHere) middle++;
        var (a, b) = Shapes.Box(near.At);
        return [(new() { Name = "far", Material = materials.Length, Errors = [.. levels.Select(l => l.error)], Triangles = [.. levels.Select(l => l.mesh.Tris.Length / 3)], Lo = [a.X, a.Y, a.Z], Hi = [b.X, b.Y, b.Z] },
            [.. levels.Select(l => Shapes.Pack(l.mesh))])];
    }

    sealed class Made
    {
        public string Name = ""; public Mesh Mesh = new(); public int Material; public string[] Without = []; public List<Matrix4x4> Places = []; public bool Edges;
        /// <summary>Hand-made levels, finest first.</summary>
        public List<(Mesh Mesh, float Below, float Error)>? Hand;
        /// <summary>The box of all levels and materials it takes turns with: they have to change at the same moment.</summary>
        public (Vector3, Vector3)? Whole;
        public bool Skinned => Mesh.Skin != null;
    }

    /// <summary>
    /// What the card gets as one thing: a mesh that repeats is stored once; what stands alone, or is so small that a copy costs less than a list entry, is joined
    /// with its neighbours of the same material and cut into pieces of a few metres.
    /// </summary>
    static List<Made> Parts(Source s, MaterialNote[] looks)
    {
        var made = s.Pieces.Where(p => p.Lod >= 0).GroupBy(p => (p.Name, p.Places[0])).ToList().AsParallel().AsOrdered().SelectMany(thing =>
        {
            var own = new List<Made>();
            // a material may be missing from some levels, as leaves are from a tree's last one: nothing of it is drawn there
            var steps = thing.GroupBy(p => p.Lod).OrderBy(g => g.Key).Select(g => (lod: g.Key, below: g.First().Below)).ToList();
            var materials = thing.GroupBy(p => p.Material).ToList();
            bool gaps = materials.Any(m => steps.Exists(l => !m.Any(p => p.Lod == l.lod)));
            foreach (var set in materials)
            {
                var one = set.MinBy(p => p.Lod)!;
                var nothing = new Mesh { At = [one.Mesh.At[0], one.Mesh.At[0], one.Mesh.At[0]], Normal = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY], Uv = new Vector2[3], Tris = [0, 1, 2] };
                foreach (var (places, mirrored) in Sides(one.Places))
                {
                    var boxes = (one.Skinned ? set : thing.AsEnumerable()).Select(p => Shapes.Box(Turned(p.Mesh, mirrored).At)).ToList();
                    var whole = boxes.Aggregate((a, b) => (Vector3.Min(a.Item1, b.Item1), Vector3.Max(a.Item2, b.Item2)));
                    own.Add(new()
                    {
                        Name = thing.Key.Name, Material = set.Key, Without = one.Without, Places = places, Mesh = Turned(one.Mesh, mirrored),
                        Whole = whole,
                        Hand = Onwards([.. steps.Select(l => (set.FirstOrDefault(p => p.Lod == l.lod) is { } p ? Turned(p.Mesh, mirrored) : nothing, l.below))], whole, !gaps, looks[set.Key].CutOut > 0),
                    });
                }
            }
            return own;
        }).ToList();
        var alone = new Dictionary<int, List<Mesh>>();
        foreach (var set in s.Pieces.Where(p => p.Lod < 0).GroupBy(p => (p.Mesh, p.Material, without: string.Join(' ', p.Without))))
        {
            var first = set.First();
            var all = set.SelectMany(p => p.Places).ToList();
            int triangles = first.Mesh.Tris.Length / 3;
            if (first.Skinned) { made.Add(new() { Name = first.Name, Material = first.Material, Without = first.Without, Mesh = first.Mesh, Places = [Matrix4x4.Identity] }); continue; }
            if (first.Without.Length == 0 && (all.Count == 1 || triangles <= 48 && (long)triangles * all.Count < 60000 || (long)triangles * all.Count < 4000))
            {
                if (!alone.TryGetValue(first.Material, out var list)) alone[first.Material] = list = [];
                foreach (var m in all) list.Add(first.Mesh.Moved(m));
                continue;
            }
            foreach (var (places, mirrored) in Sides(all))
            {
                var pieces = Shapes.Split(Turned(first.Mesh, mirrored), PieceWidth * 2);
                foreach (var piece in pieces) made.Add(new() { Name = first.Name, Material = first.Material, Without = first.Without, Mesh = piece, Places = places, Edges = pieces.Count > 1 });
            }
        }
        foreach (var (material, list) in alone.OrderBy(a => a.Key))
        {
            var pieces = Shapes.Split(Mesh.Join(list), PieceWidth);
            for (int i = 0; i < pieces.Count; i++) made.Add(new() { Name = $"material{material}_{i}", Material = material, Mesh = pieces[i], Places = [Matrix4x4.Identity], Edges = pieces.Count > 1 });
        }
        return made;
    }

    /// <summary>The card can't draw a mirrored place, so mirrored copies share a mirrored mesh.</summary>
    static IEnumerable<(List<Matrix4x4> places, bool mirrored)> Sides(List<Matrix4x4> all)
    {
        var plain = all.Where(m => m.GetDeterminant() >= 0).ToList();
        var mirrored = all.Where(m => m.GetDeterminant() < 0).Select(m => Mirror * m).ToList();
        if (plain.Count > 0) yield return (plain, false);
        if (mirrored.Count > 0) yield return (mirrored, true);
    }
    static readonly Matrix4x4 Mirror = Matrix4x4.CreateScale(-1, 1, 1);
    static Mesh Turned(Mesh m, bool mirrored) => mirrored ? m.Moved(Mirror) : m;

    /// <summary>
    /// Hand-made levels seldom go far enough for a crowd or a whole city: below the last one the bake makes its own. Both ways of saying when a level is due
    /// (a share of the picture's height, an error in metres) are worked out for every level: see Scene.Ladder.
    /// </summary>
    static List<(Mesh, float, float)> Onwards(List<(Mesh mesh, float below)> hand, (Vector3, Vector3) box, bool more, bool cutOut)
    {
        const float Pixel = 1 / 1080f;
        var (lo, hi) = box;
        float size = (hi - lo).Length(), error = 0;
        var made = new List<(Mesh, float, float)>();
        float whole = Shapes.Area(hand[0].mesh, hand[0].mesh.Tris);
        // a level that threw scales or straps away has holes in it: ours are better
        int good = hand[0].mesh.Skin == null ? -1 : hand.FindIndex(h => Shapes.Area(h.mesh, h.mesh.Tris) < whole * 0.9f);
        if (good > 0) hand = hand[..good];
        for (int i = 0; i < hand.Count; i++)
        {
            if (i > 0) error = MathF.Max((2 * size / MathF.Max(hand[i - 1].below, 1e-3f) - size / 2) * Pixel, error + 1e-5f);
            if (i > 0 && hand[i].mesh.Skin != null) Shapes.Grow(hand[i].mesh, whole, MathF.Min(error / 2, size * Shapes.MostGrown));
            made.Add((hand[i].mesh, hand[i].below, error));
        }
        float last = hand.Count > 1 ? hand[^2].below : float.MaxValue;
        int left = Math.Max(Shapes.MostLevels - hand.Count, 0);
        var next = more && cutOut ? Shapes.Thinner(hand[^1].mesh, left) : [];
        if (more && next.Count == 0) next = [.. Shapes.Coarser(hand[^1].mesh, false).Skip(1).Take(left).Select(l => (l.mesh, l.error))];
        foreach (var (mesh, off) in next)
        {
            error = MathF.Max(off, error + 1e-5f);
            last = MathF.Min(2 * size / (error / Pixel + size / 2), last * 0.99f);
            var before = made[^1];
            made[^1] = (before.Item1, last, before.Item3);
            made.Add((mesh, 0, error));
        }
        made[^1] = (made[^1].Item1, 0, made[^1].Item3);
        return made;
    }

    static List<(Level level, float error, Mesh mesh)> Levels(Made p, bool cutOut)
    {
        if (p.Hand != null) return [.. p.Hand.Select(h => (Shapes.Pack(h.Mesh), h.Error, h.Mesh))];
        if (cutOut && Shapes.Thinner(p.Mesh, Shapes.MostLevels - 1) is { Count: > 0 } thin) return [(Shapes.Pack(p.Mesh), 0, p.Mesh), .. thin.Select(l => (Shapes.Pack(l.mesh), l.error, l.mesh))];
        return [.. Shapes.Coarser(p.Mesh, p.Edges).Select(l => (Shapes.Pack(l.mesh), l.error, l.mesh))];
    }
}
