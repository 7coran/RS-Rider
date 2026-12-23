using System.Numerics;
using Sapien.Core;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>Where people's bodies come from: the packs of content/people and content/gear, made by <c>Sapien bake</c>.</summary>
sealed partial class People
{
    readonly Dictionary<string, PersonModel> _bare = [];
    readonly Dictionary<string, PersonModel> _dressed = [];
    /// <summary>Steps of detail at which body, head and gear are drawn as pieces of their own.</summary>
    const int Apart = 2;
    const uint None = Scene.None;
    static readonly uint[] Same = [.. Enumerable.Range(0, 256).Select(i => (uint)i)];

    /// <summary>A race's body with its head and what it wears; the same outfit is made once. Skin that lies wholly under gear is left out.</summary>
    /// <param name="race">Like redorc_m. <paramref name="gear"/>: like gear/paladin/torso; pieces without a fit for this body are left out.</param>
    public PersonModel Race(string packs, string race, params string[] gear) => Made(packs, race, true, gear);

    /// <summary>The same with weapons of its own (packs like creatures/raiders/axe: grip at the origin, z along the blade, y the edge).</summary>
    public PersonModel Armed(string packs, string race, string[] gear, string main, string? off)
    {
        var plain = Made(packs, race, true, gear);
        string key = $"{race}|{string.Join('|', gear)}|{main}|{off}";
        if (_dressed.TryGetValue(key, out var made)) return made;
        made = new PersonModel { Made = plain.Made, Far = plain.Far, FirstFrame = plain.FirstFrame, Detail = plain.Detail, InHand = plain.InHand, Errors = plain.Errors, Steps = plain.Steps };
        made.Parts.AddRange(plain.Parts);
        foreach (var (name, side) in new[] { (off, 0), (main, 1) })
        {
            if (name == null) continue;
            var thing = Thing(packs, name);
            for (int i = 0; i < thing.Length; i++)
                foreach (var (shape, material, errors, _) in thing[i])
                    if (Steps(plain.Errors, errors, errors.Length - 1 - i) is not 0 and var seen) made.Arms.Add((shape, material, seen, side));
        }
        Models.Add(made);
        return _dressed[key] = made;
    }

    /// <summary>At which of a body's steps a thing shows its level <paramref name="l"/>.</summary>
    static uint Steps(float[] body, float[] thing, int l)
    {
        uint seen = 0;
        for (int s = 0; s < Math.Min(body.Length, 8); s++) if (Nearest(thing, body[s]) == l) seen |= 1u << s;
        return seen;
    }

    /// <summary>A race's body for <see cref="Wear"/>: only the coarse steps, bare, for as long as the <see cref="Wardrobe"/> has nothing yet for whoever has it.</summary>
    public PersonModel Bare(string packs, string race) => Made(packs, race, true, [], false, 5);

    /// <summary>A creature's body, moved by <see cref="Show(int, ReadOnlySpan{Rows}, Vector3, float, bool)"/>. <paramref name="name"/>: its pack, like foes/bruiser.</summary>
    public PersonModel Creature(string packs, string name) => Made(packs, name, false, []);

    readonly Dictionary<string, (Shape shape, uint material, float[] errors, int part)[][]> _things = [];

    /// <summary>A thing out of its pack, once for everybody who carries one: its parts at each of its levels, the coarsest first.</summary>
    (Shape shape, uint material, float[] errors, int part)[][] Thing(string packs, string name)
    {
        if (_things.TryGetValue(name, out var made)) return made;
        using var pack = Open(packs, name);
        if (pack == null) { Log.Warn($"{name} is not in {packs}"); return _things[name] = []; }
        var m = new Model(pack);
        var materials = m.About.Materials.Select(k => _scene.MadeMaterial(k, packs)).ToArray();
        return _things[name] = [.. Enumerable.Range(0, m.Steps).Select(i => m.Step(i).Select((level, k) => (level, k)).Where(l => l.level is { Cuts.Length: > 0 })
            .Select(l => (_scene.Hung(l.level!.OnOneBone(), null, new uint[Math.Max(m.About.Bones.Length, 1)]), materials[m.About.Parts[l.k].Material], m.About.Parts[l.k].Errors, l.k)).ToArray())];
    }

    static string? Finished(Held what) => what switch { Held.Rifle => "held/rifle", Held.Pistol => "held/pistol", Held.Bow => "held/bow", _ => null };

    /// <summary>Three levels of a weapon out of its pack, finest first; none when it is not there.</summary>
    /// <param name="from">So many of its finest levels are left out: nobody sees them from the outside.</param>
    (Shape, uint)[] Levels(string packs, string name, int from = 0)
    {
        using (var there = Open(packs, name)) if (there == null) return [];
        var steps = Thing(packs, name);
        return [.. Enumerable.Range(0, ArmLevels).Select(l => steps[Math.Max(steps.Length - 1 - from - l * ArmSteps, 0)]).Where(s => s.Length > 0).Select(s => (s[0].shape, s[0].material)).Distinct()];
    }

    /// <summary>An animal: a pack with a skeleton and clips of its own, like creatures/hen.</summary>
    public PersonModel Animal(string packs, string name) => Made(packs, name, false, [], true);

    PersonModel Made(string packs, string race, bool clips, string[] gear, bool animal = false, int from = 0)
    {
        string key = race + "|" + string.Join('|', gear);
        if (_dressed.TryGetValue(key, out var made)) return made;
        using var pack = Open(packs, $"people/{race}/{race}") ?? Open(packs, $"people/{race}") ?? Open(packs, race) ?? throw new FileNotFoundException($"No body {race} in {packs}");
        var body = new Model(pack);
        var finest = body.Step(body.Steps - 1);
        if (!_bare.TryGetValue(race, out var bare) && animal) _bare[race] = bare = Own(race, body);
        if (bare == null) { var bones = Skeleton(packs, race, body, finest, clips); _bare[race] = bare = clips ? Add(bones) : new() { Made = bones }; }
        var model = new PersonModel { Made = bare.Made, Beast = bare.Beast, Far = bare.Far, FirstFrame = bare.FirstFrame };

        var worn = new List<(Pack pack, Model model, GearNote note)>();
        foreach (string name in gear)
        {
            var p = Open(packs, name);
            if (p == null) { Log.Warn($"{name} is not in {packs}"); continue; }
            var g = new Model(p);
            if (g.About.Body != race && !g.About.Fits.Contains(race)) { p.Dispose(); continue; }
            worn.Add((p, g, g.Gear() ?? new()));
        }
        string[] slots = [.. worn.Select(w => w.note.Slot)];
        var helm = worn.Select(w => w.note.Closes.GetValueOrDefault(race)).FirstOrDefault(c => c != null);
        bool[] hidden = worn.Count > 0 ? GearNote.Covered([.. worn.Select(w => w.note)], race, finest, body.About.Bones) : [];

        // everything goes by the body's own ladder: at each of its steps every other part shows the coarsest of its levels that errs no more
        var main = body.About.Parts.MaxBy(p => p.Triangles.Length == 0 ? 0 : p.Triangles[0])!;
        Vector3 lo = new(main.Lo), hi = new(main.Hi);
        model.Detail = Scene.Ladder(main, default, (hi - lo).Length(), 1);
        int steps = Math.Min(main.Errors.Length, 8);
        model.Errors = main.Errors;
        from = Math.Min(from, steps - 1);
        model.Steps = steps;
        // the sun's maps have texels of 3 and 9 cm: a shadow needs no truer body than that. The near map goes up to two steps further (objects.comp)
        model.Detail.InSun0 = (uint)Math.Clamp(Nearest(main.Errors, 0.017f), 0, Math.Max(steps - 3, 0));
        model.Detail.InSun1 = (uint)Math.Clamp(Nearest(main.Errors, 0.065f), 0, steps - 1);
        model.InHand = (1u << Math.Max(steps - 1, 1)) - 1;
        // what is shown at each step, finest first
        var shown = new List<(Joined.Part part, uint material, bool plain, int id)>[steps];
        for (int s = 0; s < steps; s++) shown[s] = [];
        int ids = 0;
        Put(body, null);
        using (var p = Open(packs, $"people/{race}/head")) if (p != null) Put(new(p), new(), helm);
        foreach (var own in OwnNote.Usual(body.About.Own).Where(o => o.Drawn(slots)))   // one of each kind
            using (var p = Open(packs, $"people/{race}/{own.File}")) if (p != null) Put(new(p), new(), helm); else Log.Warn($"people/{race}/{own.File} is not in {packs}");
        foreach (var (p, g, note) in worn) { Put(g, note); p.Dispose(); }
        // Each step's shapes follow each other, finest step first. Close up the pieces keep their own materials; from the third step on what has
        // no pictures is one shape.
        var hung = new Dictionary<int, Shape>();
        uint all = None;
        for (int s = from; s < steps; s++)
        {
            // whoever has nothing finer shows this one from close up, too
            uint seen = s == from ? (2u << s) - 1 : 1u << s;
            var plain = s >= Apart ? shown[s].Where(x => x.plain).ToList() : [];
            foreach (var (part, material, _, id) in plain.Count > 1 ? shown[s].Where(x => !x.plain) : shown[s])
            {
                if (!hung.TryGetValue(id, out var shape)) hung[id] = shape = _scene.Hung(part.Level, part.Fit, part.Bones);
                model.Parts.Add((shape, material, seen));
            }
            if (plain.Count < 2) continue;
            if (all == None)
            {
                var first = _scene.Materials[(int)plain[0].material];
                all = _scene.Coloured((uint)_scene.Materials.Count, first with { Colour = Vector4.One });
            }
            model.Parts.Add((_scene.Hung(Joined.Make([.. plain.Select(x => x.part)]), null, Same), all, seen));
        }
        foreach (var s in body.About.Sockets)
        {
            if (s.Holds == null || s.Bone == null || model.Made.Find(s.Bone) is not (>= 0 and var bone) || model.Made.Bones.Length + model.Carried.Count >= Bones) continue;
            var r = Scene.Rows(Pose.Turned(new(s.Turn[0], s.Turn[1], s.Turn[2], s.Turn[3]), new(s.At)));
            uint row = (uint)(model.Made.Bones.Length + model.Carried.Count);
            model.Carried.Add((bone, new() { X = r.X, Y = r.Y, Z = r.Z }));
            var thing = Thing(packs, s.Holds);
            for (int i = 0; i < thing.Length; i++)
                foreach (var (shape, material, errors, _) in thing[i])
                    if (Steps(main.Errors, errors, errors.Length - 1 - i) is not 0 and var seen) model.CarriedParts.Add((shape, material, seen, row));
        }
        Models.Add(model);
        return _dressed[key] = model;

        void Put(Model m, GearNote? gear, GearNote.Closed? under = null)      // no gear: the skin itself
        {
            bool fits = m.About.Fits.Contains(race);
            var to = BoneNote.On(m.About.Bones, n => model.Beast != null ? Array.IndexOf(model.Beast.Bones, n) : model.Made.Find(n));
            var materials = m.About.Materials.Select(k => _scene.MadeMaterial(k, packs)).ToArray();
            for (int i = 0; i < m.Steps; i++)
            {
                var levels = m.Step(i);
                var shapes = fits ? m.StepFor(race, i) : null;
                for (int k = 0; k < levels.Length; k++)
                {
                    if (levels[k] is not { } level) continue;
                    var note = m.About.Parts[k];
                    if (gear != null && gear.Leaves(race, note, slots)) continue;
                    int l = note.Errors.Length - 1 - i;        // 0 is the finest
                    if (!Enumerable.Range(from, steps - from).Any(s => Coarsest(note, main.Errors[s]) == l)) continue;
                    if (gear == null && worn.Count > 0) level = level.Without(hidden);
                    if (under != null) level = under.Bare(level);
                    if (level.Cuts.Length == 0) continue;
                    if (level.Colour.Length > 0) materials[note.Material] = _scene.Coloured(materials[note.Material]);
                    var own = _scene.Materials[(int)materials[note.Material]];
                    var part = (new Joined.Part(level, shapes?[k], to, own.Colour), materials[note.Material], own.Map == Scene.None && own.Pad0 == 0 && own.Pad2 == 0, ids++);
                    for (int s = from; s < steps; s++) if (Coarsest(note, main.Errors[s]) == l) shown[s].Add(part);
                }
            }
        }

        static int Coarsest(PartNote p, float error) => Nearest(p.Errors, error);
    }

    /// <summary>The coarsest level that errs no more than this.</summary>
    internal static int Nearest(float[] errors, float error)
    {
        int l = 0;
        while (l + 1 < errors.Length && errors[l + 1] <= MathF.Max(error, 1e-4f) * 1.2f) l++;
        return l;
    }

    /// <summary>An animal's skeleton and clips, their frames beside those of the races.</summary>
    PersonModel Own(string name, Model body)
    {
        var bones = body.About.Bones;
        if (bones.Length > Bones) throw new InvalidDataException($"{name} has {bones.Length} bones; People.Bones is {Bones}");
        static (Vector3, Quaternion) Taken(Core.Place r) => (new(r.X.W, r.Y.W, r.Z.W), Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(r.X.X, r.Y.X, r.Z.X, 0, r.X.Y, r.Y.Y, r.Z.Y, 0, r.X.Z, r.Y.Z, r.Z.Z, 0, 0, 0, 0, 1))));
        var locals = body.Clips();
        foreach (var c in body.About.Clips) if (c.Metres <= 0f && c.Name is "walk" or "run") Log.Warn($"{name}: the clip {c.Name} doesn't say how many metres it covers");
        Vector3 lo = new(body.About.Lo), hi = new(body.About.Hi);
        var beast = new Beast(name, [.. bones.Select(b => b.Name)], [.. bones.Select(b => b.Parent)], [.. body.Bones().rest.Select(Taken)],
            [.. body.About.Clips.Select(c => new Beast.Made(c.Name, c.Loop, c.Metres, locals[(c.First * bones.Length)..((c.First + c.Frames) * bones.Length)]))], hi.Y, MathF.Max(hi.X - lo.X, hi.Z - lo.Z));
        var model = new PersonModel { Beast = beast, FirstFrame = Frames.Count };
        Frames.AddRange(beast.Frames);
        return model;
    }

    static Pack? Open(string packs, string name) => File.Exists($"{packs}/{name}.pack") ? Pack.Open($"{packs}/{name}.pack", out _) : null;

    /// <summary>The skeleton as the pack has it; how thick the trunk and forearms are is read off the skin.</summary>
    static Skeleton Skeleton(string packs, string race, Model body, Level?[] finest, bool worn)
    {
        var bones = body.About.Bones;
        var (rest, _) = body.Bones();
        var names = bones.Select(b => b.Name).ToList();
        var parents = bones.Select(b => b.Parent < 0 ? null : bones[b.Parent].Name).ToList();
        var places = rest.ToList();
        var skins = finest.Where(l => l != null).Select(l => (l!, bones)).ToList();
        // what a body has of its own may bring bones the skin itself has no use for: the fans of feathered wings
        foreach (var own in body.About.Own.DistinctBy(o => o.Kind))
            using (var pack = Open(packs, $"people/{race}/{own.File}"))
            {
                if (pack == null) continue;
                var more = new Model(pack);
                var there = more.Bones().rest;
                for (int i = 0; i < more.About.Bones.Length; i++)
                    if (more.About.Bones[i] is { Parent: >= 0 } b && !names.Contains(b.Name)) { names.Add(b.Name); parents.Add(more.About.Bones[b.Parent].Name); places.Add(there[i]); }
                // a body in pieces is as thick as its clothes: arms stay out of them. A part of few triangles has fewer levels than its neighbours, so each is asked for its own finest
                for (int k = 0; k < more.About.Parts.Length; k++) if (more.Step(more.About.Parts[k].Errors.Length - 1)[k] is { Skin.Length: > 0 } level) skins.Add((level, more.About.Bones));
            }
        var made = new Skeleton(race, names, parents, [.. places.Select(r => new Vector3(r.X.W, r.Y.W, r.Z.W))], [.. places.Select(r => Motion.Skeleton.AxesAlong(new(r.X.Y, r.Y.Y, r.Z.Y)))]);
        var at = new List<Vector3>(); var bone = new List<int>();
        foreach (var (level, own) in skins)
            for (int i = 0; i < level.Corners.Length; i++)
            {
                uint which = level.Skin[2 * i], weights = level.Skin[2 * i + 1];
                int most = 0;
                for (int b = 1; b < 4; b++) if ((weights >> 8 * b & 255) > (weights >> 8 * most & 255)) most = b;
                at.Add(level.Corners[i].At); bone.Add(made.Find(own[(int)(which >> 8 * most & 255)].Name));
            }
        Measure.Shape(made, [.. at], [.. bone]);
        return worn ? made.WithWorn() : made;
    }

    /// <summary>The armoured knight there has been from the start (char.bytes), turned to face ahead, until the races' own bodies are packed for the engine.</summary>
    public PersonModel Knight(string folder, string name = "knight")
    {
        using var r = new BinaryReader(File.OpenRead($"{folder}/char.bytes"));
        if (new string(r.ReadChars(4)) != "SCHR") throw new InvalidDataException("Not a character: " + folder);
        // with the coarser bodies of tools/small_bodies.py, for people far away and for shadows
        using var more = File.Exists($"{folder}/more_levels.bytes") ? new BinaryReader(File.OpenRead($"{folder}/more_levels.bytes")) : null;
        if (more != null && (new string(more.ReadChars(4)) != "SMOR" || more.ReadInt32() != 1)) throw new InvalidDataException("Not levels for one mesh: " + folder);
        static Vector3 Ahead(Vector3 v) => new(-v.X, v.Y, -v.Z);
        var bones = new string[r.ReadInt32()];
        var joints = new Vector3[bones.Length];
        for (int i = 0; i < bones.Length; i++) (bones[i], joints[i]) = (Scene.Text(r), Ahead(Scene.V3(r)));
        string? Parent(string bone) => Bone.Names.ToList().IndexOf(bone) is var b and >= 0 ? Bone.Parent[b] < 0 ? null : Bone.Names[Bone.Parent[b]] : "Hips";
        var plain = new Skeleton(name, bones, [.. bones.Select(Parent)], joints);
        var made = plain.WithWorn();
        var model = Add(made);
        // the cuts are those of Characters
        model.Detail = more == null ? new() { Size = 2.6f, Cuts = new(0.35f, 0.12f, 0.01f, float.MaxValue) }
            : new() { Size = 2.6f, Cuts = new(0.735f, 0.37f, 0.195f, 0.115f), More = new(0.071f, 0.035f, 0.002f, float.MaxValue), InSun0 = 3, InSun1 = 5 };
        model.InHand = more == null ? 7u : 31u;
        Models.Add(model);
        var to = bones.Select(b => (uint)made.Find(b)).ToArray();
        string set = Path.GetFileName(folder);
        for (int k = r.ReadInt32(); k > 0; k--)
        {
            string part = Scene.Text(r);
            uint material = _scene.Material(Scene.Clothed, Vector4.One, _scene.Map($"{set}/{part}_c", true), _scene.Map($"{set}/{part}_n", false), 0.15f, File.Exists($"{_scene.MapFolder}/{set}/{part}_m.bc7") ? _scene.Map($"{set}/{part}_m", false) : Scene.None);
            int l = 0;
            for (int levels = r.ReadInt32(); levels > 0; levels--) Level(r, Scene.ReadMesh(r), material);
            uint painted = more == null ? 0 : _scene.Material(Scene.Painted, Vector4.One, Scene.None, Scene.None, 0, Scene.None);
            for (int levels = more?.ReadInt32() ?? 0; levels > 0; levels--) { more!.ReadSingle(); Level(more, Scene.ReadMesh(more, true), painted); }

            void Level(BinaryReader r, Raw m, uint material)
            {
                for (int i = 0; i < m.At.Length; i++) (m.At[i], m.Normal[i]) = (Ahead(m.At[i]), Ahead(m.Normal[i]));
                var skin = new (uint, uint)[m.At.Length];
                for (int i = 0; i < skin.Length; i++)
                {
                    uint b = r.ReadUInt32(), mine = 0;
                    Vector4 w = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int j = 0; j < 4; j++) mine |= to[b >> 8 * j & 255] << 8 * j;
                    skin[i] = (mine, Characters.Weights(w));
                }
                model.Parts.Add((_scene.Hung(m, skin), material, 1u << l++));
            }
        }
        return model;
    }
}

sealed partial class Scene
{
    /// <summary>A packed level that hangs on bones, their numbers changed by <paramref name="to"/>.</summary>
    public Shape Hung(Level level, Fit? fit, uint[] to)
    {
        if (Skins.Count != 2 * (Vertices.Count - Skinned)) throw new InvalidOperationException("What hangs on bones comes before everything else that moves");
        for (int i = 0; i < level.Skin.Length; i += 2) { Skins.Add(Remapped(level.Skin[i], to, false)); Skins.Add(level.Skin[i + 1]); }
        var cuts = fit?.Cuts ?? level.Cuts;
        var made = Add(level, fit);
        var clusters = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ClusterList).Slice((int)made.Clusters, (int)made.ClusterCount);
        for (int i = 0; i < clusters.Length; i++) clusters[i].Pad = cuts[i].Bones == None ? None : Remapped(cuts[i].Bones, to, true);
        return made;
    }

    /// <summary>Four bone numbers in the order of another skeleton; with <paramref name="gaps"/> 255 stays none.</summary>
    internal static uint Remapped(uint four, uint[] to, bool gaps) { uint r = 0; for (int b = 0; b < 32; b += 8) { uint one = four >> b & 255; r |= (gaps && one == 255 ? 255 : to[one]) << b; } return r; }
}
