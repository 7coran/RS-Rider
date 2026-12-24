using System.Numerics;
using System.Runtime.InteropServices;
using Rider.Rules;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// Models of our own (tools/models makes them, Content/models holds them baked), for whatever moves or changes while playing. A <see cref="Thing"/> is a place that shows one of
/// them: which one, where and in which metal can change from frame to frame. Coarser levels come by distance, as for everything that stands still.
/// </summary>
sealed class Things
{
    /// <summary>One shape of one material, from the finest level on, with the share of the screen's height down to which each is drawn. Tone: see <see cref="Tones"/>, 0 is its own.</summary>
    internal sealed record Part(Sapien.Engine.Pose At, uint Material, int Tone, Shape[] Shapes, float[] Cuts, Vector3 Middle, float Size);
    public sealed class Made { internal Part[] Parts = []; public Vector3 Lo, Hi; }

    readonly Scene _scene; readonly string _packs; readonly Dictionary<string, Made> _made = []; public readonly Tones Tones;
    /// <summary>Where the picture is taken from, and how much one sees at a metre's distance from its bottom to its top.</summary>
    public Vector3 Eye; public float Tall = 1.1f;

    Things(Scene scene, string packs) => (_scene, _packs, Tones) = (scene, packs, new(scene, packs));
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Scene, Things> s_all = [];
    /// <summary>The one store of a scene; null where the models are missing, and then the caller draws something plain.</summary>
    public static Things? Of(Scene scene)
    {
        if (s_all.TryGetValue(scene, out var t)) return t; string packs = Path.Combine(AppContext.BaseDirectory, "Content", "models");
        if (!File.Exists(Path.Combine(packs, "bike", "tiers.pack"))) return null;
        t = new(scene, packs); s_all.Add(scene, t);
        return t;
    }
    /// <param name="trim">0 the metal itself, 1 what trims it.</param>
    public uint Metal(int tier, int trim) => Tones[1 + trim, tier];

    public bool Has(string name) => File.Exists($"{_packs}/{name}.pack");
    /// <summary>A model by its name, read once. Has to be asked for before the first picture.</summary>
    public Made Get(string name)
    {
        if (_made.TryGetValue(name, out var known)) return known;
        using var pack = Pack.Open($"{_packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
        var model = new Model(pack); var about = model.About; var materials = about.Materials.Select((m, k) => { uint made = _scene.MadeMaterial(m, _packs); _scene.AnyHoles |= Scene.MayHaveHoles(_scene.Materials[(int)made]); return about.Parts.Any(p => p.Material == k && p.Coloured) ? _scene.Coloured(made) : made; }).ToArray(); var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray(); var places = model.Places(); var parts = new List<Part>(); int first = 0;
        for (int p = 0; p < about.Parts.Length; p++)
        {
            var part = about.Parts[p]; int levels = part.Errors.Length; var shapes = Enumerable.Range(0, levels).Select(l => _scene.Add(steps[levels - 1 - l][p]!, null)).ToArray(); Vector3 lo = new(part.Lo), hi = new(part.Hi);
            for (int i = 0; i < part.Places; i++)
            {
                var r = places[first + i]; var at = new Sapien.Engine.Pose(new(r.X.X, r.Y.X, r.Z.X), new(r.X.Y, r.Y.Y, r.Z.Y), new(r.X.Z, r.Y.Z, r.Z.Z), new(r.X.W, r.Y.W, r.Z.W)); float size = (hi - lo).Length() * at.Widest; var c = Scene.Ladder(part, default, size, at.Widest);
                parts.Add(new(at, materials[part.Material], Tones.Of(about.Materials[part.Material].Name), shapes, [c.Cuts.X, c.Cuts.Y, c.Cuts.Z, c.Cuts.W, c.More.X, c.More.Y, c.More.Z, c.More.W], at.Move((lo + hi) / 2), size));
            }
            first += part.Places;
        }
        return _made[name] = new() { Parts = [.. parts], Lo = new(about.Lo), Hi = new(about.Hi) };
    }

    /// <summary>A place for one of these models, whichever; it shows nothing until something is put there.</summary>
    public Thing Place(params Made[] either) { var thing = new Thing(this, _scene, either.Max(m => m.Parts.Length)); All.Add(thing); return thing; }
    /// <summary>Every place there is, for <see cref="Taker"/>; and a model by its name and back, of those that were read.</summary>
    public readonly List<Thing> All = []; public Made? Known(string name) => _made.GetValueOrDefault(name); public string? Called(Made made) { foreach (var (name, m) in _made) if (m == made) return name; return null; }

    public sealed class Thing
    {
        readonly Things _of; readonly Scene _scene; readonly int _first, _count; int _shown;
        /// <summary>Drawn even between the eye and the rider, where leaves and small things give way.</summary>
        public bool Stays;
        /// <summary>What it shows now and where; and whether it stands in the level for good.</summary>
        public (Made What, Sapien.Engine.Pose At, int Tier, uint? All)? Now { get; private set; } public bool Still;
        internal Thing(Things of, Scene scene, int count)
        {
            (_of, _scene, _first, _count) = (of, scene, scene.Objects.Count, count); var none = new Shape(0, 0, 0, 0, default, 0, default, default);
            for (int i = 0; i < count; i++) scene.Place(none, 0, Sapien.Engine.Pose.Still, Scene.None, 1); _shown = count; Hide();
        }
        public void Hide() { var b = CollectionsMarshal.AsSpan(_scene.BoundsList); for (int i = 0; i < _shown; i++) b[_first + i].Sphere = new(0, 0, 0, -1e9f); _shown = 0; Now = null; }

        /// <param name="tier">0 to 7: the metal its metal parts are of.</param>
        /// <param name="all">One tone for all of it.</param>
        public void Put(Made what, in Sapien.Engine.Pose at, int tier = 0, uint? all = null)
        {
            var objects = CollectionsMarshal.AsSpan(_scene.Objects); var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList); int used = 0; Now = (what, at, tier, all);
            foreach (var p in what.Parts)
            {
                if (used == _count) break; float share = 2f * p.Size * at.Widest / (MathF.Max(Vector3.Distance(at.Move(p.Middle), _of.Eye), 0.1f) * _of.Tall); int level = 0;
                while (level < p.Shapes.Length && share < p.Cuts[level]) level++;
                if (level == p.Shapes.Length) continue;
                int i = _first + used++; var shape = p.Shapes[level]; var pose = at.Then(p.At); var rows = Scene.Rows(pose);
                objects[i] = new() { X = rows.X, Y = rows.Y, Z = rows.Z, Clusters = shape.Clusters, ClusterCount = shape.ClusterCount, Triangles = shape.Triangles, TriangleCount = shape.TriangleCount, Material = all ?? (p.Tone > 0 ? _of.Tones[p.Tone, tier] : p.Material), Bones = Scene.None, Body = Scene.None, Flags = all == null && Scene.MayHaveHoles(_scene.Materials[(int)p.Material]) ? Scene.Holes : 0 }; if (Stays) objects[i].Flags |= Scene.Stays;
                bounds[i] = new() { Sphere = new(pose.Move(shape.Centre), shape.Radius * pose.Widest), Group = Scene.None, Levels = 1 };
            }
            for (int i = used; i < _shown; i++) bounds[_first + i].Sphere = new(0, 0, 0, -1e9f);
            _shown = used;
        }
    }
}
