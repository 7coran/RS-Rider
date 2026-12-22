namespace Rider.Rules;

public enum Kind : byte { Coin, Raw, Made, Food, Rune, Loot, Token }

/// <param name="Weight">Kilograms on the bike: a full bag is felt on every hill.</param>
/// <param name="Heals">Share of nothing: health points a bite gives.</param>
public sealed record Item(string Id, string Name, Kind Kind, int Value, float Weight = 0.5f, int Heals = 0, int Level = 1);

public static class Items
{
    static readonly string[] s_ore = ["copper", "iron", "coal", "mithril", "adamant", "rune", "dragon", "hell"];
    static readonly string[] s_oreName = ["Copper ore", "Iron ore", "Steel ore", "Mithril ore", "Adamantite ore", "Runite ore", "Dragon scale ore", "Hellstone"];
    static readonly string[] s_log = ["Logs", "Oak logs", "Willow logs", "Maple logs", "Yew logs", "Magic logs", "Elder logs", "Cursed logs"];
    static readonly string[] s_food = ["Rat kebab", "Cooked beef", "Meat pie", "Stew", "Swamp eel", "Grilled shark", "Manta wrap", "Dubious barbecue"];
    static readonly string[] s_cut = ["Rat meat", "Raw beef", "Mystery mince", "Stew bits", "Raw eel", "Raw shark", "Raw manta", "Demon ribs"];
    static readonly string[] s_rune = ["Air rune", "Earth rune", "Fire rune", "Chaos rune", "Nature rune", "Death rune", "Blood rune", "Wrath rune"];

    public static readonly Dictionary<string, Item> All = Make();
    static Dictionary<string, Item> Make()
    {
        var all = new List<Item> { new("coins", "Coins", Kind.Coin, 1, 0), new("bones", "Bones", Kind.Raw, 8, 0.4f), new("big_bones", "Big bones", Kind.Raw, 60, 0.8f, 0, 30), new("dragon_bones", "Dragon bones", Kind.Raw, 400, 1.2f, 0, 50), new("essence", "Rune essence", Kind.Raw, 6, 0.8f) };
        for (int t = 0; t < 8; t++)
        {
            int level = Tiers.All[t].Level, worth = (int)(12 * Math.Pow(2.1, t));
            var tier = Tiers.All[t];
            all.Add(new("ore" + t, s_oreName[t], Kind.Raw, worth, 1.5f, 0, level));
            all.Add(new("bar" + t, tier.Metal + " bar", Kind.Made, worth * 3, 1.2f, 0, level));
            all.Add(new("log" + t, s_log[t], Kind.Raw, worth, 1.2f, 0, level));
            all.Add(new("hide" + t, tier.Hide, Kind.Raw, worth, 0.8f, 0, level));
            all.Add(new("raw" + t, s_cut[t], Kind.Raw, worth / 2 + 1, 0.3f, 0, level));
            all.Add(new("food" + t, s_food[t], Kind.Food, worth, 0.3f, 6 + (int)(level * 0.42f), level));
            all.Add(new("rune" + t, s_rune[t], Kind.Rune, worth / 2 + 1, 0.05f, 0, level));
            // what the Wilderness is for: worth much, weighs much, and only counts once it is home
            all.Add(new("relic" + t, new[] { "Dented trophy", "Stolen cutlery", "Saint's toenail", "Royal chamber pot", "Demon's diary", "Cursed bidet", "Dragon's dentures", "God's own bicycle bell" }[t], Kind.Loot, worth * 25, 4 + t, 0, level));
        }
        return all.ToDictionary(i => i.Id);
    }
    public static Item Of(string id) => All[id];
}

public static class Jobs
{
    public static readonly Job[] List = Make();
    static Job[] Make()
    {
        var all = new List<Job>();
        for (int t = 0; t < 8; t++)
        {
            int l = Tiers.All[t].Level; var m = Tiers.All[t];
            all.Add(new("mine" + t, Skill.Mining, Items.Of("ore" + t).Name, l, 14 + t * 2, [], ("ore" + t, 1)));
            all.Add(new("chop" + t, Skill.Woodcutting, Items.Of("log" + t).Name, l, 14 + t * 2, [], ("log" + t, 1)));
            all.Add(new("smelt" + t, Skill.Smithing, m.Metal + " bar", l, 14 + t, [("ore" + t, 2)], ("bar" + t, 1)));
            all.Add(new("cook" + t, Skill.Cooking, Items.Of("food" + t).Name, l, 10, [("raw" + t, 1)], ("food" + t, 1)));
            all.Add(new("runes" + t, Skill.Runecraft, Items.Of("rune" + t).Name, l, 8, [("essence", 1)], ("rune" + t, 2 + t / 2)));
            all.Add(new("steal" + t, Skill.Thieving, new[] { "Cake stall", "Drunk's pockets", "Silk stall", "Guard's sandwich", "Museum gift shop", "Bank queue", "Palace silver", "The cult's tip jar" }[t], l, 20, [], ("coins", (int)(14 * Math.Pow(1.75, t)))));
            all.Add(new("craft" + t, Skill.Crafting, m.Hide + " padding", l, 12, [("hide" + t, 1)], ("coins", (int)(10 * Math.Pow(1.7, t)))));
        }
        all.Add(new("bury0", Skill.Prayer, "Bones", 1, 6, [("bones", 1)], ("coins", 0)));
        all.Add(new("bury1", Skill.Prayer, "Big bones", 30, 8, [("big_bones", 1)], ("coins", 0)));
        all.Add(new("bury2", Skill.Prayer, "Dragon bones", 55, 10, [("dragon_bones", 1)], ("coins", 0)));
        return [.. all];
    }
    static readonly Dictionary<string, Job> s_by = List.ToDictionary(j => j.Id);
    public static Job Of(string id) => s_by[id];

    /// <summary>What one piece of gear is made from, and the skill that makes it at the same level as wearing it.</summary>
    public static ((string Item, int Count)[] In, Skill Skill) Recipe(in Gear g)
    {
        string t = g.Tier.ToString();
        int n = g.Slot switch { Slot.Weapon => 8, Slot.Body => 12, Slot.Helm => 5, Slot.Frame => 14, _ => 8 };
        if (g.Slot >= Slot.Frame) return ([("bar" + t, n), ("log" + t, n / 2)], Skill.Smithing);
        return g.Style switch
        {
            Style.Melee => ([("bar" + t, n)], Skill.Smithing),
            Style.Ranged => (g.Slot == Slot.Weapon ? [("log" + t, n * 2)] : [("hide" + t, n)], Skill.Crafting),
            _ => (g.Slot == Slot.Weapon ? [("log" + t, n), ("rune" + t, 60)] : [("hide" + t, n / 2), ("rune" + t, 60)], Skill.Runecraft),
        };
    }
}
