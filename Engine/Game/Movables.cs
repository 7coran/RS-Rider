using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>What moves in the city, stands where the game wants it or is held in a hand: city/moving/NAME of the content (Blender/city/moving.py).</summary>
enum Movable
{
    CartWheel, CoachWheelBack, CoachWheelFront, CartSacks, CartBarrels, CartCrates, CartWool, Coach, RowingBoat, Oar, FishingBoat, Sail, SailFurled, BargeCrates, BargeCloth, BargeSacks,
    Chest, ChestLid, Workbench, DoorFrame, DoorLeaf, Hammer, Sword, Ladle, Shovel, Mug, Crate, Lute, LootSack, Book, Count,
}

/// <summary>
/// Finished models in places that change every frame, the way <see cref="Boxes"/> are plain ones: a store of free places that whatever is put this
/// frame takes in turn. Made with the scene, after everything that stands still and after the bodies.
/// </summary>
sealed class Movables
{
    /// <summary>One part: where in the thing it sits, what it is made of, its shapes from the finest on and the share of the screen's height down to which each is drawn.</summary>
    sealed record Part(Pose At, uint Material, Shape[] Shapes, float[] Cuts, Vector3 Middle, float Size);

    readonly Scene _scene;
    readonly Part[]?[] _made = new Part[]?[(int)Movable.Count];
    readonly int _first, _count;
    int _used, _shown;
    /// <summary>Where the picture is taken from, and how much one sees at a metre's distance from its bottom to its top.</summary>
    public Vector3 Eye;
    public float Tall = 1.15f;

    public Movables(Scene scene, string packs, int count)
    {
        _scene = scene;
        for (int i = 0; i < _made.Length; i++) _made[i] = Read(packs, File((Movable)i));
        if (Array.TrueForAll(_made, m => m == null)) Log.Warn($"No city/moving in {packs}: carts, boats and tools are plain boxes. Sapien bake CONTENT {packs} -only city/moving");
        (_first, _count) = (scene.Objects.Count, count);
        var none = new Shape(0, 0, 0, 0, default, 0, default, default);
        for (int i = 0; i < count; i++) { scene.Place(none, 0, Pose.Still, Scene.None, 1); Hide(i); }
    }

    /// <summary>CartWheel is cart_wheel.</summary>
    static string File(Movable m) => "city/moving/" + string.Concat(m.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    Part[]? Read(string packs, string name)
    {
        using var pack = Pack.Open($"{packs}/{name}.pack", out _);
        if (pack == null) return null;
        var model = new Model(pack);
        var about = model.About;
        var materials = about.Materials.Select(m => _scene.MadeMaterial(m, packs)).ToArray();
        var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
        var places = model.Places();
        var made = new List<Part>();
        int first = 0;
        for (int p = 0; p < about.Parts.Length; p++)
        {
            var part = about.Parts[p];
            int levels = part.Errors.Length;
            var shapes = Enumerable.Range(0, levels).Select(l => _scene.Add(steps[levels - 1 - l][p]!, null)).ToArray();
            Vector3 lo = new(part.Lo), hi = new(part.Hi);
            for (int i = 0; i < part.Places; i++)
            {
                var r = places[first + i];
                var at = new Pose(new(r.X.X, r.Y.X, r.Z.X), new(r.X.Y, r.Y.Y, r.Z.Y), new(r.X.Z, r.Y.Z, r.Z.Z), new(r.X.W, r.Y.W, r.Z.W));
                float size = (hi - lo).Length() * at.Widest;
                var cuts = Scene.Ladder(part, default, size, at.Widest);
                made.Add(new(at, materials[part.Material], shapes, [cuts.Cuts.X, cuts.Cuts.Y, cuts.Cuts.Z, cuts.Cuts.W, cuts.More.X, cuts.More.Y, cuts.More.Z, cuts.More.W], at.Move((lo + hi) / 2), size));
            }
            first += part.Places;
        }
        return [.. made];
    }

    void Hide(int i) => CollectionsMarshal.AsSpan(_scene.BoundsList)[_first + i].Sphere = new(0, 0, 0, -1e9f);

    public void Begin() => _used = 0;

    /// <summary>False when there is no such model: then the caller shows something plain. Each part takes one place, in the detail this distance needs.</summary>
    public bool Put(Movable what, in Pose at)
    {
        if (_made[(int)what] is not { } made) return false;
        var objects = CollectionsMarshal.AsSpan(_scene.Objects);
        var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList);
        foreach (var p in made)
        {
            // as objects.comp chooses for everything that stands still
            float share = 2f * p.Size / (MathF.Max(Vector3.Distance(at.Move(p.Middle), Eye), 0.1f) * Tall);
            int level = 0;
            while (level < p.Shapes.Length && share < p.Cuts[level]) level++;
            if (level == p.Shapes.Length) continue;
            if (_used == _count) { if (!_full) Log.Warn($"More than {_count} parts of moving things"); _full = true; return true; }
            int i = _first + _used++;
            var shape = p.Shapes[level];
            var pose = at.Then(p.At);
            var rows = Scene.Rows(pose);
            objects[i] = new()
            {
                X = rows.X, Y = rows.Y, Z = rows.Z, Clusters = shape.Clusters, ClusterCount = shape.ClusterCount, Triangles = shape.Triangles, TriangleCount = shape.TriangleCount,
                Material = p.Material, Bones = Scene.None, Body = Scene.None,
            };
            bounds[i] = new() { Sphere = new(pose.Move(shape.Centre), shape.Radius * pose.Widest), Group = Scene.None, Levels = 1 };
        }
        return true;
    }
    bool _full;

    public void End() { for (int i = _used; i < _shown; i++) Hide(i); _shown = _used; }
}
