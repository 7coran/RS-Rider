using System.Numerics;
using System.Text.Json;

namespace Sapien.World;

/// <summary>Makes a level file out of a NAME.level.json (Engine/FORMAT.md) and the collision shapes of the models it names.</summary>
public static class FromModels
{
    /// <summary>What stands in the level but not in its file: it moves, opens or breaks. Give it to <see cref="MovingSolids"/>.</summary>
    public sealed record Loose(string Model, string Name, string Kind, string Room, string When, Vector3 At, float Yaw);

    /// <param name="json">The level's own text.</param>
    /// <param name="shapes">A model's collision shapes in its own space.</param>
    /// <param name="loose">Kinds of items that are handed back instead, such as "gate" and "breaks".</param>
    public static List<Loose> Build(string json, Func<string, IReadOnlyList<Shape>> shapes, string path, params string[] loose)
    {
        using var text = JsonDocument.Parse(json);
        var level = text.RootElement;
        if (Word(level, "format") != "sapien.level") throw new InvalidDataException("This is not a level");
        var b = new LevelBuilder(Word(level, "name"), (int)Number(level, "square", 128));
        var left = new List<Loose>(); var known = new Dictionary<string, IReadOnlyList<Shape>>();
        foreach (var i in List(level, "items"))
        {
            if (i.TryGetProperty("solid", out var solid) && !solid.GetBoolean()) continue;
            string model = Word(i, "model"), kind = Word(i, "kind"), when = Word(i, "when"), room = Word(i, "room"), name = Word(i, "name");
            if (loose.Contains(kind)) { left.Add(new(model, name, kind, room, when, Point(i, "at"), Number(i, "yaw", 0))); continue; }
            if (!known.TryGetValue(model, out var s)) known[model] = s = shapes(model);
            if (s.Count > 0) b.Add(name.Length > 0 ? name : model, kind, s, Stands(i), room, when);
        }
        b.Head.Places = [.. List(level, "places").Select(p => new Place(Word(p, "name"), Word(p, "kind"), Word(p, "service"), Word(p, "say"), Word(p, "room"), Point(p, "at"), Number(p, "yaw", 0), Number(p, "radius", 1),
            Word(p, "when"), p.TryGetProperty("data", out var d) ? d.Clone() : null))];
        b.Head.Spawns = [.. b.Head.Places.Where(p => p.Kind == "spawn").Select(p => new Spawn(p.Name, "arrive", p.At, p.Yaw))];
        b.Write(path);
        return left;
    }

    /// <summary>From an item's own space to the level's.</summary>
    public static Matrix4x4 Stands(JsonElement item)
    {
        var size = Vector3.One;
        if (item.TryGetProperty("scale", out var s)) size = s.ValueKind == JsonValueKind.Array ? Vector(s) : new(s.GetSingle());
        var turn = item.TryGetProperty("turn", out var q) ? Matrix4x4.CreateFromQuaternion(new(q[0].GetSingle(), q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle())) : Matrix4x4.CreateRotationY(Number(item, "yaw", 0) * MathF.PI / 180);
        return Matrix4x4.CreateScale(size) * turn * Matrix4x4.CreateTranslation(Point(item, "at"));
    }

    /// <summary>The surface that a COL_ name's material stands for; stone when it is none we know.</summary>
    public static Surface Made(string material) => Enum.TryParse<Surface>(material, true, out var s) && s != Surface.None ? s : Surface.Stone;

    static Vector3 Vector(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
    static Vector3 Point(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? Vector(v) : default;
    static string Word(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
    static float Number(JsonElement e, string name, float other) => e.TryGetProperty(name, out var v) ? v.GetSingle() : other;
    static IEnumerable<JsonElement> List(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.EnumerateArray() : [];
}
