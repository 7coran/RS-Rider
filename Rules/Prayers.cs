namespace Rider.Rules;

public enum Helps : byte { Attack, Strength, Ranged, Magic, Defence, Spirit, Bites, Keeps, Sweeps, Over, Grabs, Breath, Smites, Lasts }

/// <param name="Id">Its picture is prayer_ID.</param>
/// <param name="Drains">Points a minute of fighting.</param>
/// <param name="Group">Only one of a group is said at a time. The great ones are in all of the groups they take the place of.</param>
public sealed record Prayer(string Id, string Name, int Level, float Drains, string Group, string Says, params (Helps What, float Much)[] Does);

/// <summary>
/// Prayers are switched on and off at any time, and cost points only while somebody fights. There are as many points as Prayer levels; bones, an altar and a
/// bank fill them up again. They are small on purpose: a prayer makes a fight easier, but a boss still wants the level it wants.
/// </summary>
public static class Prayers
{
    const string Swords = "attack,strength", All = "attack,strength,ranged,magic,defence";
    public static readonly Prayer[] List =
    [
        new("thick_skin", "Thick Skin", 1, 3, "defence", "Defence counts 1% more.", (Helps.Defence, 0.01f)),
        new("burst_of_strength", "Burst of Strength", 4, 3, "strength,ranged,magic", "Swords hit as with 1% more strength.", (Helps.Strength, 0.01f)),
        new("clarity", "Clarity of Thought", 7, 3, "attack,ranged,magic", "Swords hit as with 1% more attack.", (Helps.Attack, 0.01f)),
        new("sharp_eye", "Sharp Eye", 8, 3, Swords + ",ranged,magic", "Bows count 1% more.", (Helps.Ranged, 0.01f)),
        new("mystic_will", "Mystic Will", 9, 3, Swords + ",ranged,magic", "Staffs count 1% more.", (Helps.Magic, 0.01f)),
        new("rock_skin", "Rock Skin", 10, 6, "defence", "Defence counts 2% more.", (Helps.Defence, 0.02f)),
        new("superhuman", "Superhuman Strength", 13, 6, "strength,ranged,magic", "Swords hit as with 2% more strength.", (Helps.Strength, 0.02f)),
        new("improved_reflexes", "Improved Reflexes", 16, 6, "attack,ranged,magic", "Swords hit as with 2% more attack.", (Helps.Attack, 0.02f)),
        new("rapid_restore", "Rapid Restore", 19, 2, "restore", "A blow met well fills a fifth more of the special attack.", (Helps.Spirit, 0.2f)),
        new("rapid_heal", "Rapid Heal", 22, 2, "heal", "Food heals a tenth more.", (Helps.Bites, 0.1f)),
        new("protect_item", "Protect Item", 25, 1, "item", "One more thing stays with you if you fall in the Wilderness.", (Helps.Keeps, 1)),
        new("hawk_eye", "Hawk Eye", 26, 6, Swords + ",ranged,magic", "Bows count 2% more.", (Helps.Ranged, 0.02f)),
        new("mystic_lore", "Mystic Lore", 27, 6, Swords + ",ranged,magic", "Staffs count 2% more.", (Helps.Magic, 0.02f)),
        new("steel_skin", "Steel Skin", 28, 10, "defence", "Defence counts 3% more.", (Helps.Defence, 0.03f)),
        new("ultimate_strength", "Ultimate Strength", 31, 10, "strength,ranged,magic", "Swords hit as with 3% more strength.", (Helps.Strength, 0.03f)),
        new("incredible_reflexes", "Incredible Reflexes", 34, 10, "attack,ranged,magic", "Swords hit as with 3% more attack.", (Helps.Attack, 0.03f)),
        new("protect_magic", "Protect from Magic", 37, 9, "protect", "A sweep that hits you takes a third less.", (Helps.Sweeps, 1 / 3f)),
        new("protect_missiles", "Protect from Missiles", 40, 9, "protect", "A blow you should have eased under takes a third less.", (Helps.Over, 1 / 3f)),
        new("protect_melee", "Protect from Melee", 43, 9, "protect", "A grab you don't break takes a third less.", (Helps.Grabs, 1 / 3f)),
        new("eagle_eye", "Eagle Eye", 44, 10, Swords + ",ranged,magic", "Bows count 3% more.", (Helps.Ranged, 0.03f)),
        new("mystic_might", "Mystic Might", 45, 10, Swords + ",ranged,magic", "Staffs count 3% more.", (Helps.Magic, 0.03f)),
        new("redemption", "Redemption", 49, 6, "protect", "The prayer of the last breath gives half as much again.", (Helps.Breath, 0.5f)),
        new("smite", "Smite", 52, 12, "protect", "Every blow met well takes 2% off the foe.", (Helps.Smites, 0.02f)),
        new("preserve", "Preserve", 55, 2, "preserve", "Potions run out a third slower.", (Helps.Lasts, 1 / 3f)),
        new("chivalry", "Chivalry", 60, 14, All, "Swords count 3% more, defence 3%.", (Helps.Attack, 0.03f), (Helps.Strength, 0.03f), (Helps.Defence, 0.03f)),
        new("piety", "Piety", 70, 18, All, "Swords count 4% more, defence 4%.", (Helps.Attack, 0.04f), (Helps.Strength, 0.04f), (Helps.Defence, 0.04f)),
        new("rigour", "Rigour", 74, 18, All, "Bows count 4% more, defence 4%.", (Helps.Ranged, 0.04f), (Helps.Defence, 0.04f)),
        new("augury", "Augury", 77, 18, All, "Staffs count 4% more, defence 4%.", (Helps.Magic, 0.04f), (Helps.Defence, 0.04f)),
    ];
    static readonly Dictionary<string, Prayer> s_by = List.ToDictionary(p => p.Id);
    public static bool Knows(string id) => s_by.ContainsKey(id);
    public static Prayer Of(string id) => s_by[id];

    /// <summary>Points for a bone, by its kind, and for a minute at an altar.</summary>
    public const float Bone = 4, Altar = 10;

    /// <summary>Switches one on, and off whatever it can't be said together with; or switches it off. False when the level or the points are missing.</summary>
    public static bool Switch(Hero h, string id)
    {
        if (h.Praying.Remove(id)) return true;
        var p = Of(id); if (h[Skill.Prayer] < p.Level || h.PrayerLeft <= 0) return false;
        string[] mine = p.Group.Split(','); h.Praying.RemoveWhere(o => Of(o).Group.Split(',').Any(mine.Contains)); h.Praying.Add(id);
        return true;
    }
    public static float Of(Hero h, Helps what) { float sum = 0; foreach (string id in h.Praying) foreach (var (w, much) in s_by[id].Does) if (w == what) sum += much; return sum; }
    /// <summary>What a second of fighting costs. The last point ends them all.</summary>
    /// <returns>True when that has just happened.</returns>
    public static bool Drain(Hero h, float seconds)
    {
        if (h.Praying.Count == 0) return false;
        foreach (string id in h.Praying) h.PrayerLeft -= s_by[id].Drains / 60 * seconds;
        if (h.PrayerLeft > 0) return false;
        h.PrayerLeft = 0; h.Praying.Clear(); return true;
    }
    public static void Fill(Hero h, float points = float.MaxValue) => h.PrayerLeft = MathF.Min(h[Skill.Prayer], h.PrayerLeft + points);
}
