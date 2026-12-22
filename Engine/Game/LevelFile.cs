using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// <c>Sapien level NAME.level.json PACKS DATA</c>: makes DATA/levels/NAME.level, what the game and its servers collide with, from the shapes of
/// the baked models, and puts the json beside it, from which the game draws them.
/// </summary>
static class LevelFile
{
    /// <summary>Items that are neither in the level's collision nor in its still picture. Gates: nothing opens them yet, so for now every way is open.</summary>
    public static readonly string[] Loose = ["gate"];

    public static int Make(string json, string packs, string data)
    {
        const string End = ".level.json";
        if (!json.EndsWith(End)) { Console.WriteLine($"{json} is not a NAME{End}"); return 1; }
        string name = Path.GetFileName(json)[..^End.Length], to = Path.Combine(Directory.CreateDirectory(Path.Combine(data, "levels")).FullName, name + ".level");
        string text = File.ReadAllText(json);
        var left = FromModels.Build(text, FromPacks.Shapes(packs), to, Loose);
        File.WriteAllText(to + ".json", text);
        using var level = new Level(to);
        Console.WriteLine($"{level.Head.Name}: {level.Head.Buildings.Length} models with bodies, {level.Head.Places.Length} places, {left.Count} gates left out, {new FileInfo(to).Length / 1e6:0.0} MB");
        return 0;
    }
}
