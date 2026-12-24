using System.Numerics;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>What the bake made, put into a scene whole: for looking at models and for tests. The game loads the same packs piece by piece.</summary>
sealed partial class Scene
{
    public const uint Made = 16;
    static readonly string[] MadeKinds = ["plain", "stone", "metal", "wood", "cloth", "leather", "skin", "hair", "glass", "foliage", "felt", "ground", "water", "gem"];

    /// <summary>The looks on trial, in the order of Draw/shaders/looks/look.glsl. A scene has one at most.</summary>
    public static readonly string[] Looks = ["", "worn", "frontier", "colony", "heroic", "canvas", "titan", "temple", "facet", "lowpoly"];
    public uint Look;
    static uint LookNumber(string name) => Array.IndexOf(Looks, name) is > 0 and var i ? (uint)i : throw new InvalidDataException("No such look: " + name);

    /// <summary>One a corner, red first; made when the first coloured model comes.</summary>
    public readonly List<uint> Colours = [];

    /// <summary>An empty scene to put models into.</summary>
    Scene(string maps) => _maps = maps;

    /// <summary>One model on a grey floor, alone or on another body.</summary>
    public static Scene Show(string packs, string[] names, string? body, out Vector3 lo, out Vector3 hi)
    {
        var s = new Scene(packs) { SunMap = 2048, ShadowLevels = 2, ShadowLift = 2, Split = 20, ShadowFar = 120 };
        (lo, hi) = (new(float.MaxValue), new(float.MinValue));
        // what is worn hides the skin under it
        var worn = new List<GearNote>();
        foreach (string name in names)
        {
            using var pack = Core.Pack.Open($"{packs}/{name}.pack", out _);
            if (pack != null && new Model(pack).Gear() is { } note) worn.Add(note);
        }
        foreach (string name in names)
        {
            using var pack = Core.Pack.Open($"{packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
            var model = new Model(pack);
            if (body != null && !model.About.Fits.Contains(body)) Log.Warn($"{name} has no fit for {body}");
            bool skin = worn.Count > 0 && name.StartsWith("people/") && !name.EndsWith("/head");
            var gear = body == null ? null : model.Gear();
            s.PutModel(model, packs, Pose.Still, model.About.Fits.Contains(body) ? body : null,
                skin ? GearNote.Covered(worn, body ?? "", model.Step(model.Steps - 1), model.About.Bones) : [], without: gear == null ? null : part => gear.Leaves(body!, part, worn.Select(w => w.Slot)));
            lo = Vector3.Min(lo, new(model.About.Lo)); hi = Vector3.Max(hi, new(model.About.Hi));
        }
        float w = MathF.Max((hi - lo).Length() * 3, 4);
        var floor = s.Add(Box(new(w, 0.2f, w)));
        s.Place(floor, s.Material(Plain, Srgb(0.42f, 0.42f, 0.42f), None, None, 0.1f, None), Pose.Still with { At = new((lo.X + hi.X) / 2, lo.Y - 0.1f, (lo.Z + hi.Z) / 2) }, None, 0);
        s.Colours.AddRange(new uint[s.Vertices.Count - s.Colours.Count]);
        // still things have no bones; a skinned model is shown in its rest pose, as it was built
        s.Skinned = s.Vertices.Count;
        (s.Still, s.StillGroups) = (s.Objects.Count, s.Groups.Count);
        return s;
    }

    /// <summary>Nothing yet, for a level that loads itself.</summary>
    public static Scene Empty(string packs) => new(packs) { SunMap = 2048, ShadowLevels = 2, ShadowLift = 2, Split = 20, ShadowFar = 120 };

    /// <summary>Everything that stands still is in the scene.</summary>
    public void Close()
    {
        Skinned = Vertices.Count;
        (Still, StillGroups) = (Objects.Count, Groups.Count);
    }

    /// <summary>A whole level at once, each item with its own copy: only to compare a loading level with.</summary>
    /// <param name="number">How many items came before, in other levels.</param>
    public void PutLevel(string packs, string level, IReadOnlySet<string>? chosen = null, IReadOnlyCollection<string>? leave = null, Vector3 origin = default, int number = 0)
    {
        using var pack = Core.Pack.Open($"{packs}/{level}.pack", out string? why) ?? throw new InvalidDataException($"{level}: {why}");
        var about = LevelNote.Of(pack);
        foreach (var i in System.Runtime.InteropServices.MemoryMarshal.Cast<byte, LevelNote.Item>(pack.Read("items")).ToArray())
        {
            number++;
            if (!about.There(i, chosen, leave)) continue;
            using var p = Core.Pack.Open($"{packs}/{about.Models[i.Model]}.pack", out _);
            if (p == null) continue;
            PutModel(new Model(p), packs, new(new(i.At.X.X, i.At.Y.X, i.At.Z.X), new(i.At.X.Y, i.At.Y.Y, i.At.Z.Y), new(i.At.X.Z, i.At.Y.Z, i.At.Z.Z), new Vector3(i.At.X.W, i.At.Y.W, i.At.Z.W) + origin), item: number);
        }
        LevelLamps = new(about.Lamps.Where(l => LevelNote.There(l.When, chosen)).Select(l => l with { At = [l.At[0] + origin.X, l.At[1] + origin.Y, l.At[2] + origin.Z] }));
        if (Colours.Count > 0) Colours.AddRange(new uint[Vertices.Count - Colours.Count]);
    }

    public void PutModel(Model model, string packs, Pose at, string? body = null, bool[]? hidden = null, int item = 0, Func<PartNote, bool>? without = null)
    {
        var about = model.About;
        var materials = about.Materials.Select(m => MadeMaterial(m, packs)).ToArray();
        var steps = Enumerable.Range(0, model.Steps).Select(i => (levels: hidden is { Length: > 0 } ? model.Step(i).Select(l => l?.Without(hidden)).ToArray() : model.Step(i), fits: body == null ? null : model.StepFor(body, i))).ToArray();
        var places = model.Places();
        int first = 0;
        uint whole = 0;
        if (about.Far.Length > 0)
        {
            Groups.Add(Whole(about, at));
            whole = (uint)Groups.Count;
            var far = model.Far();
            for (int p = 0; p < far.Length; p++)
            {
                Coloured(materials[about.Far[p].Material]);
                for (int l = 0; l < far[p].Length; l++) Place(Add(far[p][l], null), materials[about.Far[p].Material], at, whole - 1, 2u << l, Turn(item, p, 0));
            }
        }
        for (int p = 0; p < about.Parts.Length; p++)
        {
            var part = about.Parts[p];
            if (without != null && without(part)) { first += part.Places; continue; }
            int count = part.Errors.Length;
            var shapes = new Shape[count];
            for (int l = 0; l < count; l++) shapes[l] = Add(steps[count - 1 - l].levels[p]!, steps[count - 1 - l].fits?[p]);
            if (steps[count - 1].levels[p]!.Colour.Length > 0) materials[part.Material] = Coloured(materials[part.Material]);
            Vector3 lo = new(part.Lo), hi = new(part.Hi);
            for (int i = 0; i < part.Places; i++)
            {
                var r = places[first + i];
                var pose = at.Then(new(new(r.X.X, r.Y.X, r.Z.X), new(r.X.Y, r.Y.Y, r.Z.Y), new(r.X.Z, r.Y.Z, r.Z.Z), new(r.X.W, r.Y.W, r.Z.W)));
                Groups.Add(Ladder(part, pose.Move((lo + hi) / 2), (hi - lo).Length() * pose.Widest, pose.Widest));
                for (int l = 0; l < count; l++) Place(shapes[l], materials[part.Material], pose, (uint)Groups.Count - 1, 1u << l | whole << 8, (about.Materials[part.Material].Kind == "glass" ? NoShadow : 0) | Turn(item, p, i));
            }
            first += part.Places;
        }
    }

    /// <summary>When a building's parts give way to its simple shapes: level 0 is the parts themselves, 1 and on the shapes.</summary>
    internal static Group Whole(ModelNote about, in Pose at)
    {
        Vector3 lo = new(about.Lo), hi = new(about.Hi);
        var longest = about.Far.MaxBy(f => f.Errors.Length)!;
        return Ladder(longest with { Errors = [0, .. longest.Errors] }, at.Move((lo + hi) / 2), (hi - lo).Length() * at.Widest, at.Widest) with { InSun0 = 0xfffffffe, InSun1 = 0xfffffffe };
    }

    /// <summary>When which level is drawn: the coarsest whose error is less than about a pixel of a picture 1080 high.</summary>
    internal static Group Ladder(PartNote part, Vector3 centre, float size, float stretch, float rough = 1)
    {
        // rough: how many pixels it may be off
        float Pixel = rough / 1080f;
        Span<float> cuts = stackalloc float[8];
        cuts.Fill(float.MaxValue);
        int n = part.Errors.Length;
        for (int l = 0; l < n; l++)
            // twice the group's size as a share of the screen's height (objects.comp has Unity's bias of 2) when the next level's error is a pixel at the thing's near side
            cuts[l] = l == n - 1 ? 2 * Pixel : part.Below.Length > 0 ? part.Below[l] * rough : 2 * size / (part.Errors[l + 1] * stretch / Pixel + size / 2);
        return new() { Centre = centre, Size = size, Cuts = new(cuts[..4]), More = new(cuts[4..]) };
    }

    /// <summary>A new material with colours in the corners.</summary>
    internal uint Coloured(uint number, Material m) { Materials.Add(m); return Coloured(number); }

    internal uint Coloured(uint material)
    {
        if ((Materials[(int)material].Pad1 & 256) != 0) return material;
        var m = Materials[(int)material]; m.Pad1 |= 256; Materials[(int)material] = m;
        return material;
    }

    /// <summary>By the name of a colour map: materials that shine once it is dark (Fine.Dark), and whether only the bright and warm part of the picture does.</summary>
    public readonly Dictionary<string, (Vector3 Glow, bool Brightest)> AfterDark = [];
    const uint Dark = 1024, DarkBrightest = 2048, LeavesBlow = 4096, PlantsBlow = 8192;
    /// <summary>By the name of a colour map: what the wind moves, and whether it is a tree's leaves (true) or something small that grows (false).</summary>
    public readonly Dictionary<string, bool> Blows = [];
    /// <summary>By the name of a colour map: what the seasons do to it (LEAFY and the others in common.glsl).</summary>
    public readonly Dictionary<string, uint> Turns = [];
    /// <summary>For a model by its name: what to write on each cluster of it, by its middle (Fallen in common.glsl); null: nothing.</summary>
    public Func<string, Func<Vector3, uint>?>? Marks;

    internal uint MadeMaterial(MaterialNote m, string packs)
    {
        uint Of(string? picture, bool colour)
        {
            if (picture == null) return None;
            string file = $"{packs}/pictures/{picture}.pack";
            int i = Maps.FindIndex(k => k.file == file);
            if (i < 0) { i = Maps.Count; Maps.Add((file, colour)); }
            return (uint)i;
        }
        if (m.ColourMap != null && AfterDark.TryGetValue(m.ColourMap, out var lit)) m = m with { Glow = [lit.Glow.X, lit.Glow.Y, lit.Glow.Z], GlowMap = m.ColourMap }; else lit = default;
        if (m.Role > 0 && m.Look != null) Look = LookNumber(m.Look);
        float most = MathF.Max(m.Glow[0], MathF.Max(m.Glow[1], m.Glow[2]));
        uint glow = 0;
        if (most > 0)
        {
            int power = Math.Clamp((int)MathF.Ceiling(MathF.Log2(most)), -127, 127);
            float s = 255 / MathF.Pow(2, power);
            glow = (uint)MathF.Round(m.Glow[0] * s) | (uint)MathF.Round(m.Glow[1] * s) << 8 | (uint)MathF.Round(m.Glow[2] * s) << 16 | (uint)(power + 128) << 24;
        }
        Materials.Add(new()
        {
            Kind = Made + (uint)Math.Max(Array.IndexOf(MadeKinds, m.Kind), 0), Colour = new(m.Colour[0], m.Colour[1], m.Colour[2], m.Colour[3]), Map = Of(m.ColourMap, true), Facing = Of(m.FacingMap, false),
            Extra = Of(m.PackedMap, false), Smoothness = 1 - m.Rough, Pad0 = m.Kind == "glass" ? 1u : 0, Pad1 = (uint)MathF.Round(m.Metal * 255) | (m.BothSides ? Sheet : 0) | (lit.Glow != default ? Dark : 0) | (lit.Brightest ? DarkBrightest : 0) | (m.ColourMap != null && Blows.TryGetValue(m.ColourMap, out bool leaves) ? leaves ? LeavesBlow : PlantsBlow : 0) | (uint)Math.Clamp(MathF.Round(m.CutOut * 255), 0, 255) << 16 | (uint)Math.Clamp(m.Role, 0, 255) << 24, Pad2 = glow, GlowMap = most > 0 ? Of(m.GlowMap, true) : None,
            Pad3 = m.ColourMap != null && Turns.TryGetValue(m.ColourMap, out uint turns) ? turns : 0,
        });
        return (uint)Materials.Count - 1;
    }

    internal Shape Add(Level level, Fit? fit)
    {
        uint vertex = (uint)Vertices.Count, corner = (uint)ClusterVertices.Count, triangle = (uint)LocalTriangles.Count, cluster = (uint)ClusterList.Count;
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < level.Corners.Length; i++)
        {
            var c = level.Corners[i];
            if (fit != null) (c.At, c.Normal) = (fit.At[i], fit.Normal[i]);
            Vertices.Add(new() { At = c.At, Normal = c.Normal, Uv = c.Uv });
            lo = Vector3.Min(lo, c.At); hi = Vector3.Max(hi, c.At);
        }
        if (level.Colour.Length > 0) { Colours.AddRange(new uint[(int)vertex - Colours.Count]); Colours.AddRange(level.Colour); }
        foreach (var c in fit?.Cuts ?? level.Cuts)
            ClusterList.Add(new() { Centre = c.Centre, Radius = c.Radius, Axis = c.Axis, Cutoff = c.Cutoff, Vertices = c.Corners + corner, Triangles = c.Triangles + triangle, Counts = c.Counts, Pad = 0 });
        foreach (uint v in level.CutCorners) ClusterVertices.Add(v + vertex);
        LocalTriangles.AddRange(level.Local);
        foreach (uint v in level.Triangles) Triangles.Add(v + vertex);
        float r = 0;
        foreach (var c in level.Corners.Length < 100000 && fit == null ? level.Corners : []) r = MathF.Max(r, (c.At - (lo + hi) / 2).Length());
        if (r == 0) r = (hi - lo).Length() / 2;
        return new(cluster, (uint)level.Cuts.Length, triangle, (uint)level.Local.Length, (lo + hi) / 2, r * 1.0001f + 1e-4f, lo, hi);
    }
}
