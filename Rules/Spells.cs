namespace Rider.Rules;

public enum Casts : byte { Strike, Teleport, Bananas, Alchemy, Superheat }

/// <param name="Id">Its picture is spell_ID.</param>
/// <param name="Where">For a teleport, the place it goes to: a node of the world, "home" for where riders begin.</param>
public sealed record Spell(string Id, string Name, int Level, Casts Kind, (string Rune, int Count)[] Costs, string Says, string Where = "", float Much = 0);

/// <summary>
/// The spellbook. Combat spells are what a staff of each tier throws by itself; the others are cast by hand while the legs go on, each a small lesson in Magic.
/// They save a way or a stop, never an evening.
/// </summary>
public static class Spells
{
    static (string, int)[] R(params (int Tier, int Count)[] all) => [.. all.Select(r => ("rune" + r.Tier, r.Count))];
    static readonly string[] s_strikes = ["wind_strike", "earth_strike", "fire_strike", "chaos_bolt", "nature_blast", "death_wave", "blood_blitz", "wrath_surge"], s_names = ["Wind Strike", "Earth Strike", "Fire Strike", "Chaos Bolt", "Nature Blast", "Death Wave", "Blood Blitz", "Wrath Surge"];
    public static readonly Spell[] List =
    [
        new("home", "Varrock Home Teleport", 1, Casts.Teleport, [], "Takes you to the square. Free, once in twenty minutes of riding.", "home"),
        .. s_strikes.Select((id, t) => new Spell(id, s_names[t], Tiers.All[t].Level, Casts.Strike, [("rune" + t, 1)], $"What a staff throws with {Items.Of("rune" + t).Name.ToLowerInvariant()}s: hold steady, it aims itself.", "", t)),
        new("bones_to_bananas", "Bones to Bananas", 15, Casts.Bananas, R((1, 2), (4, 1)), "Turns up to ten bones in your bags into something to eat. Not bananas. The name is older than the budget."),
        new("low_alchemy", "Low Level Alchemy", 21, Casts.Alchemy, R((2, 3), (4, 1)), "Turns a thing into coins, three fifths of what it's worth.", "", 0.6f),
        new("varrock", "Varrock Teleport", 25, Casts.Teleport, R((0, 3), (2, 1), (3, 1)), "To the square in the middle of Varrock.", "home"),
        new("church", "Church Teleport", 31, Casts.Teleport, R((0, 3), (1, 1), (3, 1)), "To the Church of the Rider.", "church"),
        new("exchange", "Exchange Teleport", 40, Casts.Teleport, R((0, 5), (3, 1)), "To the Grand Exchange.", "exchange"),
        new("superheat", "Superheat Item", 43, Casts.Superheat, R((2, 4), (4, 1)), "Turns two ores into a bar, wherever you are."),
        new("high_alchemy", "High Level Alchemy", 55, Casts.Alchemy, R((2, 5), (4, 1)), "Turns a thing into coins, all that it's worth.", "", 1),
        new("wilderness", "Wilderness Teleport", 61, Casts.Teleport, R((2, 5), (5, 1)), "To the edge of the Wilderness. Nobody asks why.", "wild"),
    ];
    public static Spell Of(string id) => Array.Find(List, s => s.Id == id) ?? throw new ArgumentException("no such spell: " + id);

    /// <summary>Riding seconds between two free ways home, and between any two spells.</summary>
    public const double Home = 1200, Rest = 3;

    public static bool Can(Hero h, Spell s) => h[Skill.Magic] >= s.Level && s.Costs.All(c => h.Has(c.Rune) >= c.Count) && (s.Id != "home" || h.Seconds - h.HomeAt >= Home || h.HomeAt == 0);
    /// <summary>What is missing, in words, or nothing.</summary>
    public static string? Lacks(Hero h, Spell s) =>
        h[Skill.Magic] < s.Level ? $"Your Magic level is not high enough for this spell." : s.Costs.FirstOrDefault(c => h.Has(c.Rune) < c.Count) is { Rune: { } rune } ? $"You do not have enough {Items.Of(rune).Name}s to cast this spell."
        : s.Id == "home" && h.HomeAt > 0 && h.Seconds - h.HomeAt < Home ? $"You need to ride another {Math.Ceiling((Home - h.Seconds + h.HomeAt) / 60):0} minutes to cast this spell." : null;

    public static bool Alchemises(Item i) => i.Kind is Kind.Raw or Kind.Made or Kind.Food or Kind.Potion or Kind.Loot or Kind.Ammo && i.Value > 1;

    /// <summary>Casts a spell on something in the bag, or on nothing. Teleports only pay here: whoever knows the roads moves the rider.</summary>
    /// <returns>What came of it (an item and how many), or null when it can't be done.</returns>
    public static (string Item, int Count)? Cast(Hero h, Spell s, string on = "", bool free = false)
    {
        if (!Can(h, s) || s.Kind == Casts.Strike) return null;
        (string, int)? made = null;
        switch (s.Kind)
        {
            case Casts.Teleport: made = ("", 0); if (s.Id == "home") h.HomeAt = Math.Max(1, h.Seconds); break;
            case Casts.Bananas:
                int n = Math.Min(10, h.Bag.GetValueOrDefault("bones")); if (n == 0) return null;
                Hero.Add(h.Bag, "bones", -n); Hero.Add(h.Bag, "food0", n); made = ("food0", n); break;
            case Casts.Alchemy:
                if (on == "" || !Alchemises(Items.Of(on)) || h.Bag.GetValueOrDefault(on) == 0) return null;
                int coins = Math.Max(1, (int)(Items.Of(on).Value * s.Much)); Hero.Add(h.Bag, on, -1); Hero.Add(h.Bag, "coins", coins); made = ("coins", coins); break;
            case Casts.Superheat:
                if (!on.StartsWith("ore") || h.Bag.GetValueOrDefault(on) < 2 || h[Skill.Smithing] < Items.Of(on).Level) return null;
                Hero.Add(h.Bag, on, -2); Hero.Add(h.Bag, "bar" + on[3..], 1); made = ("bar" + on[3..], 1); break;
        }
        if (!free) foreach (var (rune, count) in s.Costs) h.Take(rune, count);
        return made;
    }
    /// <summary>The lesson of one cast, in points: a third of a minute's for the level the spell asks for spread over what it takes to earn its runes, so nobody trains by alchemy alone.</summary>
    public static double Teaches(Hero h, Spell s) => s.Costs.Length == 0 ? 0 : Levels.Pays(s.Level, h[Skill.Magic]) * 0.08;
}
