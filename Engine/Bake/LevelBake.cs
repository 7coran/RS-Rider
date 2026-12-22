using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sapien.Core;

namespace Sapien.Bake;

/// <summary>NAME.level.json (FORMAT.md) to "levels/NAME": what stands where, ready to be drawn from. Collision and rules read their own files.</summary>
static class LevelBake
{
    const int Recipe = 2;

    public static bool Bake(string file, string name, string packs, bool again)
    {
        byte[] text = File.ReadAllBytes(file);
        string to = Path.Combine(packs, name + ".pack"), source = $"{Recipe} {Convert.ToHexStringLower(SHA256.HashData(text))}";
        if (!again) using (var old = Pack.Open(to, out _)) if (old != null && old.Note<LevelNote>().Source == source) return false;
        var root = JsonNode.Parse(text)!.AsObject();
        if (root["format"]?.ToString() != "sapien.level" || (int?)root["version"] != 1) throw new InvalidDataException("not a level of version 1");
        var models = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new List<string>();
        var called = new Dictionary<string, int>(StringComparer.Ordinal);
        int Called(JsonNode? n)
        {
            if (n?.ToString() is not { } s) return -1;
            if (!called.TryGetValue(s, out int at)) { called[s] = at = names.Count; names.Add(s); }
            return at;
        }
        var items = new List<LevelNote.Item>();
        var warnings = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var node in root["items"]?.AsArray() ?? [])
        {
            var o = node!.AsObject();
            string model = o["model"]?.ToString() ?? throw new InvalidDataException("an item without a model");
            if (!models.TryGetValue(model, out int m)) models[model] = m = models.Count;
            var at = Three(o["at"], Vector3.Zero);
            var turn = o["turn"] is JsonArray t ? Quaternion.Normalize(new(F(t[0]), F(t[1]), F(t[2]), F(t[3]))) : Quaternion.CreateFromAxisAngle(Vector3.UnitY, F(o["yaw"]) * MathF.PI / 180);
            var scale = o["scale"] is JsonArray ? Three(o["scale"], Vector3.One) : new Vector3(o["scale"] == null ? 1 : F(o["scale"]));
            if (!float.IsFinite(at.X + at.Y + at.Z + scale.X + scale.Y + scale.Z + turn.X + turn.W) || scale.X * scale.Y * scale.Z == 0) { warnings.Add($"{model}: a place that is not a place, left out"); continue; }
            Vector3 x = Vector3.Transform(Vector3.UnitX, turn) * scale.X, y = Vector3.Transform(Vector3.UnitY, turn) * scale.Y, z = Vector3.Transform(Vector3.UnitZ, turn) * scale.Z;
            uint flags = (On(o["inside"], false) ? LevelNote.Inside : 0) | (On(o["shadow"], true) ? 0 : LevelNote.NoShadow) | (On(o["solid"], true) ? 0 : LevelNote.NotSolid);
            items.Add(new() { At = new() { X = new(x.X, y.X, z.X, at.X), Y = new(x.Y, y.Y, z.Y, at.Y), Z = new(x.Z, y.Z, z.Z, at.Z) }, Model = m, Name = Called(o["name"]), Kind = Called(o["kind"]), When = Called(o["when"]), Far = F(o["far"]), Flags = flags });
        }
        foreach (string m in models.Keys) if (!File.Exists(Path.Combine(packs, m + ".pack"))) warnings.Add($"{m}: not baked yet, its places stay empty");
        var lamps = (root["lamps"]?.AsArray() ?? []).Select(l => new LevelLamp(Floats(l!["at"]), Floats(l["colour"]), F(l["power"]), F(l["range"]), l["when"]?.ToString(), l["room"]?.ToString())).ToArray();
        var about = new LevelNote { Version = LevelNote.Now, Source = source, Name = name, Models = [.. models.Keys], Names = [.. names], Lamps = lamps, Warnings = [.. warnings] };
        Pack.Write(to, [("about", Notes.Bytes(about)), ("items", MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(items)).ToArray())]);
        Log.Say($"{name}: {items.Count} items of {models.Count} models, {lamps.Length} lamps");
        foreach (string w in warnings.Take(5)) Log.Warn($"{name}: {w}");
        if (warnings.Count > 5) Log.Warn($"{name}: and {warnings.Count - 5} more like these");
        return true;
    }

    static float F(JsonNode? n) => n == null ? 0 : (float)n.GetValue<JsonElement>().GetDouble();
    static bool On(JsonNode? n, bool other) => n == null ? other : n.GetValue<bool>();
    static float[] Floats(JsonNode? n) => n is JsonArray a ? [.. a.Select(F)] : [];
    static Vector3 Three(JsonNode? n, Vector3 other) => n is JsonArray { Count: 3 } a ? new(F(a[0]), F(a[1]), F(a[2])) : other;
}
