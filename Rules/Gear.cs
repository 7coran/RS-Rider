namespace Rider.Rules;

public enum Slot : byte { Weapon, Body, Helm, Frame, Wheels, Drivetrain }
public enum Style : byte { Melee, Ranged, Magic }

/// <summary>A step of gear. What it takes to wear it is a level and, from the fourth on, the seal of the boss before.</summary>
public sealed record Tier(int Number, string Metal, string Hide, string Cloth, string Bike, int Level);

/// <summary>What somebody wears. Saved as slot, tier, style and whether it is a boss's own.</summary>
public readonly record struct Gear(Slot Slot, int Tier, Style Style = Style.Melee, bool Prize = false)
{
    /// <summary>Counted like levels: a full set of a tier is worth about the level it asks for.</summary>
    public float Power => 4 + Tiers.All[Tier].Level * 0.9f + (Prize ? 6 : 0);
    public string Name
    {
        get
        {
            var t = Tiers.All[Tier];
            string s = Slot switch
            {
                Slot.Weapon => Style switch { Style.Melee => t.Metal + " sword", Style.Ranged => t.Hide + " bow", _ => t.Cloth + " staff" },
                Slot.Body => Style switch { Style.Melee => t.Metal + " platebody", Style.Ranged => t.Hide + " leathers", _ => t.Cloth + " robe" },
                Slot.Helm => Style switch { Style.Melee => t.Metal + " helm", Style.Ranged => t.Hide + " hood", _ => t.Cloth + " hat" },
                Slot.Frame => t.Bike + " frame", Slot.Wheels => t.Bike + " wheels", _ => t.Bike + " drivetrain",
            };
            return Prize ? "Cursed " + char.ToLowerInvariant(s[0]) + s[1..] : s;
        }
    }
}

public static class Tiers
{
    public static readonly Tier[] All =
    [
        new(0, "Bronze", "Cowhide", "Apprentice", "Rusty", 1),
        new(1, "Iron", "Hard leather", "Wizard", "Iron", 10),
        new(2, "Steel", "Studded", "Dark", "Steel", 20),
        new(3, "Mithril", "Green dragonhide", "Mystic", "Mithril", 30),
        new(4, "Adamant", "Blue dragonhide", "Enchanted", "Adamant", 41),
        new(5, "Rune", "Red dragonhide", "Boundless", "Rune", 52),
        new(6, "Dragon", "Black dragonhide", "Ancestral", "Dragon", 63),
        new(7, "Hellforged", "Hellhide", "Abyssal", "Hellforged", 72),
    ];
    /// <summary>The best tier this level may wear, seals left aside.</summary>
    public static int For(int level) { int t = 0; while (t + 1 < All.Length && level >= All[t + 1].Level) t++; return t; }
    /// <summary>How many gate bosses must lie dead before somebody may wear this tier. The last ones cannot be bought past.</summary>
    public static int Seals(int tier) => Math.Max(0, tier - 1);
}
