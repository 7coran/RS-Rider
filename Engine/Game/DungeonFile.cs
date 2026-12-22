using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sapien.Dungeon;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// Turns an exported dungeon (NAME.level.json with its models, and the plan its creatures think with) into what the game loads:
/// NAME.level, NAME.plan.json. Lamps and locked doors are written down as places, because rules ask for them by name.
/// </summary>
static class DungeonFile
{
    public static int Make(string content, string name, string plan, string dir)
    {
        var clock = Stopwatch.StartNew();
        var level = JsonNode.Parse(File.ReadAllText($"{content}/levels/{name}/{name}.level.json"))!;
        var places = level["places"]!.AsArray();
        var known = ReadPlan(plan);
        int door = 0;
        foreach (var i in level["items"]!.AsArray())
        {
            if ((string?)i!["kind"] != "gate") continue;
            var at = i["at"]!.AsArray();
            // the plan has the doors in the order of their keys
            int key = Array.FindIndex(known.gates, g => g.kind == "door" && Inside(g, (float)at[0]!, (float)at[1]! + 1f, (float)at[2]!));
            if (key < 0) throw new InvalidDataException($"The plan has no locked door where {i["name"]} hangs");
            var g = known.gates[key];
            places.Add(new JsonObject { ["name"] = (string?)i["name"], ["kind"] = "door", ["at"] = at.DeepClone(), ["data"] = new JsonObject { ["key"] = key, ["lo"] = Row(g.lo), ["hi"] = Row(g.hi) } });
            door++;
        }
        foreach (var l in level["lamps"]!.AsArray())
            places.Add(new JsonObject
            {
                ["name"] = "Lamp", ["kind"] = "lamp", ["at"] = l!["at"]!.DeepClone(), ["radius"] = (float)l["range"]!, ["room"] = (string?)l["room"] ?? "", ["when"] = (string?)l["when"] ?? "",
                ["data"] = new JsonObject { ["fixed"] = (bool?)l["fixed"] ?? false },
            });
        // what breaks stays whole until the game can break it
        string file = Path.Combine(dir, $"{level["name"]}.level");
        FromModels.Build(level.ToJsonString(), m => Glb.Shapes($"{content}/{m}/{m[(m.LastIndexOf('/') + 1)..]}.glb"), file, "gate");
        File.Copy(plan, Path.Combine(dir, $"{level["name"]}.plan.json"), true);
        StoneOnPlan.Run(Path.Combine(dir, (string)level["name"]!), true);
        Console.WriteLine($"{level["name"]}: {door} locked doors, {places.Count} places, {new FileInfo(file).Length / 1e6:0.0} MB, {clock.Elapsed.TotalSeconds:0.0} s");
        return 0;
    }

    static bool Inside(DungeonPlan.Door g, float x, float y, float z) => x >= g.lo[0] - 0.5f && x <= g.hi[0] + 0.5f && y >= g.lo[1] && y <= g.hi[1] && z >= g.lo[2] - 0.5f && z <= g.hi[2] + 0.5f;
    static JsonArray Row(float[] v) => new(v.Select(f => (JsonNode)f).ToArray());

    public static DungeonPlan ReadPlan(string file) => JsonSerializer.Deserialize<DungeonPlan>(File.ReadAllText(file), new JsonSerializerOptions { IncludeFields = true })!;

    public static void WritePlan(DungeonPlan plan, string file) => File.WriteAllText(file, JsonSerializer.Serialize(plan, new JsonSerializerOptions { IncludeFields = true }));
}
