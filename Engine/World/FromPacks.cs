using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Core;

namespace Sapien.World;

/// <summary>What baked models collide with: hand it to <see cref="FromModels.Build"/>.</summary>
public static class FromPacks
{
    /// <summary>The drawn shape that stands in for a missing collision shape strays from the finest by at most this, in metres.</summary>
    const float Near = 0.03f;

    /// <param name="packs">Where the bake put its files.</param>
    public static Func<string, IReadOnlyList<Shape>> Shapes(string packs) => name =>
    {
        using var pack = Pack.Open($"{packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
        var model = new Model(pack);
        if (model.About.Solids.Length == 0) return Drawn(model);
        return [.. model.About.Solids.Zip(model.Solids(), (note, s) => new Shape(FromModels.Made(note.Material), s.At, Corners(s.Triangles)))];
    };

    static int[] Corners(uint[] triangles) => MemoryMarshal.Cast<uint, int>(triangles).ToArray();

    static List<Shape> Drawn(Model model)
    {
        var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
        var places = model.Places();
        var made = new List<Shape>();
        int first = 0;
        for (int p = 0; p < model.About.Parts.Length; first += model.About.Parts[p++].Places)
        {
            var part = model.About.Parts[p];
            // a part's coarsest level is in step 0, its finest in the step of its last error
            int level = Math.Max(Array.FindLastIndex(part.Errors, e => e <= Near), 0);
            var shape = steps[part.Errors.Length - 1 - level][p]!;
            string kind = model.About.Materials[part.Material].Kind;
            for (int i = 0; i < part.Places; i++)
            {
                var at = places[first + i];
                Vector3 Move(Vector3 v) { var w = new Vector4(v, 1); return new(Vector4.Dot(at.X, w), Vector4.Dot(at.Y, w), Vector4.Dot(at.Z, w)); }
                made.Add(new(FromModels.Made(kind), [.. shape.Corners.Select(c => Move(c.At))], Corners(shape.Triangles)));
            }
        }
        return made;
    }
}
