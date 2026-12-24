using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sapien.Core;

/// <summary>A corner as the card reads it. Normal: two shorts, folded onto an octahedron.</summary>
[StructLayout(LayoutKind.Sequential)] public struct Corner { public Vector3 At; public uint Normal; public Vector2 Uv; }

/// <summary>
/// Up to 64 corners and 124 triangles. Counts: corners, then triangles from bit 8. Bones: up to four that move it, a byte each and 255 for none;
/// all ones when there are more, 0 when it stands still.
/// </summary>
[StructLayout(LayoutKind.Sequential)] public struct Cut { public Vector3 Centre; public float Radius; public Vector3 Axis; public float Cutoff; public uint Corners, Triangles, Counts, Bones; }

/// <summary>One level of detail of one part. Numbers count from the level's own first corner and triangle.</summary>
public sealed class Level
{
    public Corner[] Corners = [];
    /// <summary>Two a corner, four bones and four weights as bytes; empty when it stands still.</summary>
    public uint[] Skin = [];
    /// <summary>One a corner, red first, linear; empty when all are white.</summary>
    public uint[] Colour = [];
    /// <summary>The free bytes of COLOR_1; empty without.</summary>
    public uint[] Free = [];
    /// <summary>The second UV set; empty without.</summary>
    public Vector2[] Uv2 = [];
    /// <summary>On a player's body: which point of the shared skin each corner is, for gear that hides skin; empty on everything else.</summary>
    public uint[] Points = [];
    public Cut[] Cuts = [];
    /// <summary>Corners of the clusters, one a place; the card finds triangles with them.</summary>
    public uint[] CutCorners = [];
    /// <summary>A triangle each: three bytes, each a cluster's own corner.</summary>
    public uint[] Local = [];
    /// <summary>The same triangles in the same order with their true corners, for the colours.</summary>
    public uint[] Triangles = [];

    public void Write(BinaryWriter w)
    {
        w.Put(Corners); w.Put(Skin); w.Put(Colour); w.Put(Free); w.Put(Uv2); w.Put(Points); w.Put(Cuts); w.Put(CutCorners); w.Put(Local); w.Put(Triangles);
    }

    public static Level Read(BinaryReader r) => new()
    {
        Corners = r.Take<Corner>(), Skin = r.Take<uint>(), Colour = r.Take<uint>(), Free = r.Take<uint>(), Uv2 = r.Take<Vector2>(), Points = r.Take<uint>(), Cuts = r.Take<Cut>(), CutCorners = r.Take<uint>(), Local = r.Take<uint>(),
        Triangles = r.Take<uint>(),
    };

    /// <summary>The same level, moved by bone 0 as one stiff piece.</summary>
    public Level OnOneBone()
    {
        var skin = new uint[Corners.Length * 2];
        for (int i = 1; i < skin.Length; i += 2) skin[i] = 255;
        return new() { Corners = Corners, Skin = skin, Colour = Colour, Free = Free, Uv2 = Uv2, Points = Points, Cuts = Cuts, CutCorners = CutCorners, Local = Local, Triangles = Triangles };
    }

    /// <summary>The same level without the triangles that lie wholly under gear: <paramref name="hidden"/> has a yes for each covered point of the skin.</summary>
    public Level Without(bool[] hidden)
    {
        if (Points.Length == 0) return this;
        return Without(corner => Points[corner] < hidden.Length && hidden[Points[corner]]);
    }

    /// <summary>The same level without the triangles whose three corners are all <paramref name="Under"/> something.</summary>
    public Level Without(Func<uint, bool> Under)
    {
        var cuts = new List<Cut>(Cuts.Length); var local = new List<uint>(Local.Length); var triangles = new List<uint>(Triangles.Length);
        foreach (var c in Cuts)
        {
            uint first = (uint)local.Count;
            for (uint t = c.Triangles; t < c.Triangles + (c.Counts >> 8); t++)
            {
                if (Under(Triangles[t * 3]) && Under(Triangles[t * 3 + 1]) && Under(Triangles[t * 3 + 2])) continue;
                local.Add(Local[t]);
                for (uint k = 0; k < 3; k++) triangles.Add(Triangles[t * 3 + k]);
            }
            if (local.Count > first) cuts.Add(c with { Triangles = first, Counts = c.Counts & 255 | (uint)(local.Count - first) << 8 });
        }
        return new() { Corners = Corners, Skin = Skin, Colour = Colour, Free = Free, Uv2 = Uv2, Points = Points, Cuts = [.. cuts], CutCorners = CutCorners, Local = [.. local], Triangles = [.. triangles] };
    }
}

/// <summary>What a part of a model is on another body: the same triangles, other places.</summary>
public sealed class Fit { public Vector3[] At = []; public uint[] Normal = []; public Cut[] Cuts = []; }

/// <summary>A place, a turn and a stretch as three rows of four.</summary>
[StructLayout(LayoutKind.Sequential)] public struct Place { public Vector4 X, Y, Z; }

public sealed record MaterialNote
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "plain";
    /// <summary>Linear, with how solid it is.</summary>
    public float[] Colour { get; init; } = [1, 1, 1, 1];
    public float Rough { get; init; } = 1;
    public float Metal { get; init; }
    public float[] Glow { get; init; } = [0, 0, 0];
    /// <summary>Names of packed pictures: pictures/NAME.pack.</summary>
    public string? ColourMap { get; init; }
    public string? PackedMap { get; init; }
    public string? FacingMap { get; init; }
    public string? GlowMap { get; init; }
    public string? Dye { get; init; }
    public string? Light { get; init; }
    public string[] Masks { get; init; } = [];
    /// <summary>A shared tiling material's name, as surfaces/ashlar_a.</summary>
    public string? Surface { get; init; }
    public float[] Numbers { get; init; } = [];
    /// <summary>For the trial of whole looks (Trials/Looks): whose shader paints it (Draw/shaders/looks), and what it is there, 1 to 255; 0: drawn as anything else.</summary>
    public string? Look { get; init; }
    public int Role { get; init; }
    public bool BothSides { get; init; }
    /// <summary>Pixels of the colour map less solid than this aren't there; 0: all are.</summary>
    public float CutOut { get; init; }
    public bool SeeThrough { get; init; }
    /// <summary>What it looks like from very far, linear: the map's middle times the colour.</summary>
    public float[] Average { get; init; } = [1, 1, 1];
}

public sealed record PartNote
{
    public string Name { get; init; } = "";
    public int Material { get; init; }
    /// <summary>How far each level strays from the finest, in metres; finest first.</summary>
    public float[] Errors { get; init; } = [];
    /// <summary>Hand-made levels: the share of the screen's height under which the next one takes over. Empty when Errors decides.</summary>
    public float[] Below { get; init; } = [];
    public int[] Triangles { get; init; } = [];
    /// <summary>Whether its corners bring colours of their own.</summary>
    public bool Coloured { get; init; }
    public float[] Lo { get; init; } = [];
    public float[] Hi { get; init; } = [];
    public bool Skinned { get; init; }
    /// <summary>Left out on bodies with one of these (feet, tail) and while a piece in one of these slots is worn.</summary>
    public string[] Without { get; init; } = [];
    /// <summary>How often it stands in the model; its places follow each other in the section "places".</summary>
    public int Places { get; init; } = 1;
}

public sealed record BoneNote(string Name, int Parent)
{
    /// <summary>For each bone of a model where it hangs on another body, by name. One the body hasn't got, like fingers, gives way to its parent.</summary>
    /// <param name="find">A bone's number on the body, negative when it isn't there.</param>
    public static uint[] On(BoneNote[] bones, Func<string, int> find)
    {
        var to = new uint[bones.Length];
        for (int i = 0; i < to.Length; i++)
        {
            int b = i, at = -1;
            for (int up = 0; b >= 0 && up <= bones.Length && (at = find(bones[b].Name)) < 0; up++) b = bones[b].Parent;
            to[i] = (uint)Math.Max(at, 0);
        }
        return to;
    }
}
/// <summary>Holds: the pack of what is always here, like the maul in a creature's fist; most sockets say nothing.</summary>
public sealed record SpotNote(string Name, float[] At, float[] Turn, string? Bone, string? Holds = null);
public sealed record LampNote(string Name, float[] At, float[] Colour, float Range);
public sealed record ClipNote(string Name, int First, int Frames, bool Loop, EventNote[] Events, float Metres = 0f);
public sealed record EventNote(float At, string Name);
public sealed record SolidNote(string Name, string Material, bool Convex);

/// <summary>The section "about" of a model's pack.</summary>
public sealed record ModelNote
{
    /// <summary>What it was made from; the bake leaves it alone while that stays the same.</summary>
    public string Source { get; init; } = "";
    public string Name { get; init; } = "";
    public float[] Lo { get; init; } = [];
    public float[] Hi { get; init; } = [];
    public MaterialNote[] Materials { get; init; } = [];
    public PartNote[] Parts { get; init; } = [];
    /// <summary>One simple shape for the whole model, a part for each material, in the section "far": what stands in when it is far away. Their first error is where the parts above give way.</summary>
    public PartNote[] Far { get; init; } = [];
    /// <summary>How many of the finest levels of Far are in sections of their own instead, "mid0" (the roughest of them) and on: they are loaded only while somebody is near enough to need them.</summary>
    public int Middle { get; init; }
    /// <summary>For each step from coarse to fine, then for "mid0" and on, and last for "far": corners, clusters, corners of clusters, triangles. Known before anything is read, so that loading can plan.</summary>
    public int[][] Counts { get; init; } = [];
    public BoneNote[] Bones { get; init; } = [];
    public SpotNote[] Sockets { get; init; } = [];
    public SpotNote[] Doors { get; init; } = [];
    public LampNote[] Lamps { get; init; } = [];
    public ClipNote[] Clips { get; init; } = [];
    public SolidNote[] Solids { get; init; } = [];
    /// <summary>The body it was built on, and the others it has a fit for.</summary>
    public string? Body { get; init; }
    public string[] Fits { get; init; } = [];
    /// <summary>What a body wears of its own.</summary>
    public OwnNote[] Own { get; init; } = [];
    public string[] Warnings { get; init; } = [];
}

/// <summary>Hair, horns, wings or a loincloth of a race: a file beside the body, drawn until a piece of gear in one of the slots of <paramref name="Under"/> takes its place.</summary>
public sealed record OwnNote(string File, string Kind, string[] Under, bool Default = false)
{
    /// <summary>What a body wears when nobody has chosen: the default of each kind; for a list that marks none, the first of each.</summary>
    public static IEnumerable<OwnNote> Usual(OwnNote[] own) => (own.Any(o => o.Default) ? own.Where(o => o.Default) : own).DistinctBy(o => o.Kind);

    public bool Drawn(IEnumerable<string> slots) => !slots.Any(s => Under.Contains(s.Split('_')[0]));
}

public sealed record PictureNote(string Source, int Width, int Height, int Levels, string Format, float[] Average, int TailFrom);

/// <summary>SLOT.json of a piece of gear, as it came: section "gear" of its pack.</summary>
public sealed record GearNote
{
    public sealed record SkinNote(string Mesh, int Points);
    public sealed record MountNote(float[] At, float Back);
    public string Slot { get; init; } = "";
    [JsonPropertyName("not_for")] public string[] NotFor { get; init; } = [];
    public SkinNote? Skin { get; init; }
    /// <summary>Runs of points under the piece: the first, and how many.</summary>
    public int[][] Hides { get; init; } = [];
    /// <summary>For each body, where its wings or tail start over this piece.</summary>
    public Dictionary<string, Dictionary<string, MountNote>> Mounts { get; init; } = [];

    /// <summary>More of them while other pieces are worn too: the key is their slots, joined by +.</summary>
    [JsonPropertyName("hides_with")] public Dictionary<string, int[][]> HidesWith { get; init; } = [];
    /// <summary>In place of Hides on bodies whose feet stay bare.</summary>
    [JsonPropertyName("hides_without_feet")] public int[][]? HidesWithoutFeet { get; init; }
    /// <summary>For a body, points to draw after all; they win over the runs of this piece only.</summary>
    public Dictionary<string, int[][]> Shows { get; init; } = [];
    [JsonPropertyName("shows_with")] public Dictionary<string, Dictionary<string, int[][]>> ShowsWith { get; init; } = [];
    /// <summary>It covers both feet, whose points are each body's own.</summary>
    public bool Feet { get; init; }
    /// <summary>For each body what sets it apart (feet, tail): a part of the piece with the same word in PartNote.Without is left out.</summary>
    public Dictionary<string, string[]> Lacks { get; init; } = [];

    /// <summary>For each body, what a helm closes off. A head is not drawn there, so no face, ear or tusk comes through it.</summary>
    public Dictionary<string, Closed> Closes { get; init; } = [];

    /// <summary>The sky round the middle of the skull in <see cref="Across"/> x <see cref="Down"/> cells, a bit each, lowest first (Blender/gearfit/headroom.py writes them).</summary>
    public sealed record Closed(float[] At, string Cells)
    {
        public const int Across = 64, Down = 32;
        /// <summary>Metres from the middle of the skull; wings and tails further off are none of a helm's business.</summary>
        public const float Reach = 0.32f;
        byte[]? _bits;
        public bool Over(Vector3 point)
        {
            _bits ??= Convert.FromBase64String(Cells);
            var d = point - new Vector3(At);
            if (d.LengthSquared() > Reach * Reach) return false;
            int across = (int)MathF.Floor((MathF.Atan2(-d.X, d.Z) / MathF.Tau + 0.5f) * Across) & Across - 1;
            int down = Math.Clamp((int)(MathF.Acos(Math.Clamp(d.Y / MathF.Max(d.Length(), 1e-9f), -1, 1)) / MathF.PI * Down), 0, Down - 1);
            int cell = down * Across + across;
            return (_bits[cell >> 3] >> (cell & 7) & 1) != 0;
        }
        /// <summary>A head, brows or lashes without what lies under the helm.</summary>
        public Level Bare(Level head) => head.Without(corner => Over(head.Corners[corner].At));
    }

    public bool Lacking(string body, string what) => Lacks.TryGetValue(body, out var l) && l.Contains(what);
    /// <summary>Whether a part isn't drawn: on this body, or while a piece it lies wholly under is worn.</summary>
    public bool Leaves(string body, PartNote part, IEnumerable<string> slots) => part.Without.Any(w => Lacking(body, w) || slots.Contains(w));

    /// <summary>The points of a body's skin that lie under what it wears. <paramref name="skin"/>: the body's finest levels.</summary>
    public static bool[] Covered(IReadOnlyCollection<GearNote> worn, string body, Level?[] skin, BoneNote[] bones)
    {
        int shared = worn.Select(g => g.Skin?.Points ?? 0).DefaultIfEmpty().Max(), most = shared;
        foreach (var l in skin) if (l != null) foreach (uint p in l.Points) most = Math.Max(most, (int)p + 1);
        var all = new bool[most];
        var slots = worn.Select(g => g.Slot).ToHashSet();
        foreach (var g in worn)
        {
            Take(g, g.HidesWithoutFeet is { } bare && g.Lacking(body, "feet") ? bare : g.Hides, g.Shows.GetValueOrDefault(body));
            foreach (var (others, runs) in g.HidesWith) if (others.Split('+').All(slots.Contains)) Take(g, runs, g.ShowsWith.GetValueOrDefault(others)?.GetValueOrDefault(body));
        }
        if (!worn.Any(g => g.Feet && !g.Lacking(body, "feet"))) return all;
        bool[] foot = [.. bones.Select(b => b.Name.StartsWith("Foot") || b.Name.StartsWith("Toe"))];
        foreach (var l in skin)
            for (int i = 0; l != null && i < l.Points.Length; i++)
            {
                if (l.Points[i] < shared) continue;
                uint most4 = 0, bone = 0;
                for (int b = 0; b < 32; b += 8) if ((l.Skin[i * 2 + 1] >> b & 255) is var w && w > most4) (most4, bone) = (w, l.Skin[i * 2] >> b & 255);
                if (foot[bone]) all[l.Points[i]] = true;
            }
        return all;

        void Take(GearNote g, int[][] runs, int[][]? but)
        {
            var mine = new bool[all.Length];
            Mark(g, mine, runs, true);
            if (but != null) Mark(g, mine, but, false);
            for (int i = 0; i < mine.Length; i++) all[i] |= mine[i];
        }

        static void Mark(GearNote g, bool[] points, int[][] runs, bool to)
        {
            foreach (int[] run in runs)
            {
                if (run is not [>= 0, >= 0] || run[0] + run[1] > points.Length) throw new InvalidDataException($"{g.Slot} hides points that the skin doesn't have");
                points.AsSpan(run[0], run[1]).Fill(to);
            }
        }
    }
}

/// <summary>
/// A level's pack, "levels/NAME": "about" and "items", one <see cref="Item"/> each. Models are found by name in the same folder of packs.
/// </summary>
public sealed record LevelNote
{
    [StructLayout(LayoutKind.Sequential)] public struct Item
    {
        public Place At;
        public int Model, Name, Kind, When;         // the last three: into Names, or -1
        /// <summary>Metres beyond which it isn't drawn; 0 without an end.</summary>
        public float Far;
        public uint Flags;
    }
    public const uint Inside = 1, NoShadow = 2, NotSolid = 4;
    /// <summary>Goes up when <see cref="Item"/> changes: an older pack has to be baked again.</summary>
    public const int Now = 2;

    public int Version { get; init; }
    public string Source { get; init; } = "";
    public string Name { get; init; } = "";
    public string[] Models { get; init; } = [];
    public string[] Names { get; init; } = [];
    public LevelLamp[] Lamps { get; init; } = [];
    public string[] Warnings { get; init; } = [];

    public static LevelNote Of(Pack p)
    {
        var about = p.Note<LevelNote>();
        return about.Version == Now ? about : throw new InvalidDataException($"{p.File}: baked by another version of the program, bake it again");
    }

    /// <summary>Whether something with this "when" is there. <paramref name="chosen"/>: "Library:2" and so on; none shows every place in its first arrangement.</summary>
    public static bool There(string? when, IReadOnlySet<string>? chosen) => when == null || (chosen?.Contains(when) ?? when.EndsWith(":1"));
    /// <param name="leave">Kinds of items that somebody else draws, because they move.</param>
    public bool There(in Item i, IReadOnlySet<string>? chosen, IReadOnlyCollection<string>? leave) =>
        There(i.When < 0 ? null : Names[i.When], chosen) && !(i.Kind >= 0 && leave != null && leave.Contains(Names[i.Kind]));
}
/// <param name="In">The room it belongs to: a room's lamps go out together.</param>
public sealed record LevelLamp(float[] At, float[] Colour, float Power, float Range, string? When = null, string? In = null);

public static class Notes
{
    public static readonly JsonSerializerOptions Way = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static byte[] Bytes<T>(T note) => JsonSerializer.SerializeToUtf8Bytes(note, Way);
    public static T Note<T>(this Pack p) => JsonSerializer.Deserialize<T>(p.Read("about"), Way) ?? throw new InvalidDataException(p.File + ": empty note");
}

/// <summary>
/// A model's pack. Sections: "about"; "places" (every part's, one after the other); "g0", "g1", ... geometry from coarse to fine: g0 holds the coarsest
/// level of every part, so it alone is a whole model; "far" (see ModelNote.Far); "g0.BODY" the same for another body; "bones" (rest places, then the way back);
/// "clips" (30 a second, each bone's place and turn from its parent); "solids"; "gear" (GearNote).
/// </summary>
public sealed class Model(Pack pack)
{
    public readonly Pack Pack = pack;
    public readonly ModelNote About = pack.Note<ModelNote>();
    public int Steps => _steps ??= About.Parts.Length == 0 ? 0 : About.Parts.Max(p => p.Errors.Length);
    int? _steps;

    /// <summary>Null when it is no gear or came without notes.</summary>
    public GearNote? Gear() => Pack.Has("gear") ? JsonSerializer.Deserialize<GearNote>(Pack.Read("gear"), Notes.Way) : null;

    public Place[] Places() => MemoryMarshal.Cast<byte, Place>(Pack.Read("places")).ToArray();

    /// <summary>The collision shapes, in the order of About.Solids, in the model's own space.</summary>
    public (Vector3[] At, uint[] Triangles)[] Solids()
    {
        if (About.Solids.Length == 0) return [];
        using var r = new BinaryReader(new MemoryStream(Pack.Read("solids")));
        return [.. About.Solids.Select(_ => (r.Take<Vector3>(), r.Take<uint>()))];
    }

    /// <summary>For each part its level at this step, or null when it has none so fine. Step 0 is the coarsest.</summary>
    public Level?[] Step(int step)
    {
        using var r = new BinaryReader(new MemoryStream(Pack.Read($"g{step}")));
        return About.Parts.Select(p => step < p.Errors.Length ? Level.Read(r) : null).ToArray();
    }

    /// <summary>For each part of About.Far its levels, finest first; those in "mid", those in "far", or all of them.</summary>
    public Level[][] Far(bool middle = true, bool far = true)
    {
        if (About.Far.Length == 0) return [];
        Level[][] Of(string section, Func<PartNote, int> count) { using var r = new BinaryReader(new MemoryStream(Pack.Read(section))); return [.. About.Far.Select(p => Enumerable.Range(0, count(p)).Select(_ => Level.Read(r)).ToArray())]; }
        var mids = About.Far.Select((_, f) => Enumerable.Range(0, middle ? About.Middle : 0).Select(l => Of($"mid{About.Middle - 1 - l}", _ => 1)[f][0]).ToArray());
        var fars = far ? Of("far", p => p.Errors.Length - About.Middle) : [.. About.Far.Select(_ => Array.Empty<Level>())];
        return [.. mids.Zip(fars, (a, b) => a.Concat(b).ToArray())];
    }

    public Fit?[] StepFor(string body, int step)
    {
        using var r = new BinaryReader(new MemoryStream(Pack.Read($"g{step}.{body}")));
        return About.Parts.Select(p => step < p.Errors.Length ? new Fit { At = r.Take<Vector3>(), Normal = r.Take<uint>(), Cuts = r.Take<Cut>() } : null).ToArray();
    }

    /// <summary>All clips one after the other as About.Clips counts them: for each frame every bone's place and turn from its parent.</summary>
    public (Vector3 At, Quaternion Turn)[] Clips()
    {
        if (About.Clips.Length == 0) return [];
        var n = MemoryMarshal.Cast<byte, float>(Pack.Read("clips"));
        var all = new (Vector3, Quaternion)[n.Length / 7];
        for (int i = 0; i < all.Length; i++) { var x = n.Slice(i * 7, 7); all[i] = (new(x[0], x[1], x[2]), new(x[3], x[4], x[5], x[6])); }
        return all;
    }

    public (Place[] rest, Place[] back) Bones()
    {
        var all = MemoryMarshal.Cast<byte, Place>(Pack.Read("bones"));
        return (all[..(all.Length / 2)].ToArray(), all[(all.Length / 2)..].ToArray());
    }
}
