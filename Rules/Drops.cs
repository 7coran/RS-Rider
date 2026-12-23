namespace Rider.Rules;

/// <param name="Chance">0 to 1 for what falls often; a weight among the others for what falls now and then.</param>
public readonly record struct Drop(string Item, int Count, float Chance = 1);

/// <summary>What one foe leaves. The often ones are each rolled for, of the others one comes in every <see cref="Drops.Now"/> kills, and the rare one is why somebody stays for one more.</summary>
/// <param name="Purse">How full their pockets are, 1 as usual.</param>
/// <param name="Rare">Something to be seen in, or nothing.</param>
/// <param name="Wear">A cursed piece of gear, or nothing. It asks for the level and the seals like any other.</param>
/// <param name="OneIn">Kills for one, on average, before luck is helped along.</param>
public sealed record Table(string Foe, float Purse, Drop[] Often, Drop[] Seldom, string? Rare, Gear? Wear, int OneIn);

public static class Drops
{
    public const int Now = 4;

    static Table Of(string foe, float purse, Drop[] often, Drop[] seldom, string rare, int oneIn) => new(foe, purse, often, seldom, rare, null, oneIn);
    static Table Of(string foe, float purse, Drop[] often, Drop[] seldom, Gear rare, int oneIn) => new(foe, purse, often, seldom, null, rare, oneIn);
    static Gear Cursed(Slot slot, int tier, Style style) => new(slot, tier, style, true);

    public static readonly Table[] List =
    [
        // the first evenings: everybody leaves something to eat, and a first herb or two
        Of("rat", 0.5f, [new("bones", 1), new("raw0", 2, 0.9f), new("hide0", 1, 0.4f)], [new("herb0", 2), new("essence", 12), new("food0", 3), new("hide0", 4)], "bell_rat", 60),
        Of("imp", 0.7f, [new("bones", 1), new("rune0", 4, 0.7f), new("herb0", 1, 0.3f)], [new("essence", 15), new("rune1", 8), new("log0", 6), new("potion0", 1)], "hat_horns", 60),
        Of("thug", 1.6f, [new("bones", 1), new("food0", 1, 0.7f), new("raw0", 1, 0.6f)], [new("ore0", 8), new("ore1", 4), new("arrow0", 40), new("herb1", 2)], Cursed(Slot.Weapon, 0, Style.Melee), 60),
        Of("guard", 1.2f, [new("bones", 1), new("food1", 1, 0.7f), new("raw1", 1, 0.8f)], [new("bar1", 3), new("ore1", 8), new("arrow1", 40), new("dish1", 3)], Cursed(Slot.Body, 1, Style.Melee), 60),
        Of("dark_wizard", 1, [new("bones", 1), new("rune1", 6, 0.8f), new("essence", 5, 0.5f), new("raw1", 1, 0.8f)], [new("herb1", 3), new("rune2", 10), new("log1", 8), new("potion1", 1)], Cursed(Slot.Weapon, 1, Style.Magic), 60),
        Of("skeleton", 0.8f, [new("bones", 2), new("arrow2", 8, 0.5f), new("raw2", 1, 0.6f)], [new("ore2", 8), new("arrow2", 60), new("herb2", 2), new("big_bones", 2)], "hat_skull", 70),
        Of("barbarian", 1, [new("bones", 1), new("raw2", 2, 0.9f), new("hide2", 1, 0.6f)], [new("bar2", 3), new("log2", 10), new("food2", 5), new("herb2", 2)], Cursed(Slot.Weapon, 2, Style.Melee), 70),
        Of("bear", 0.4f, [new("big_bones", 1), new("raw3", 2, 0.9f), new("hide3", 1, 0.9f)], [new("hide3", 5), new("fish3", 6), new("herb3", 2)], "hat_bear", 70),
        Of("unicorn", 0.4f, [new("big_bones", 1), new("raw3", 2, 0.8f), new("hide3", 1, 0.8f)], [new("herb3", 4), new("potion3", 1), new("rune3", 25)], Cursed(Slot.Weapon, 3, Style.Magic), 75),
        Of("zombie", 1, [new("big_bones", 1), new("raw3", 1, 0.8f), new("herb3", 1, 0.3f)], [new("ore3", 8), new("bar3", 3), new("dish3", 4), new("essence", 40)], Cursed(Slot.Body, 3, Style.Magic), 75),
        Of("ghost", 0.6f, [new("rune4", 5, 0.8f), new("essence", 8, 0.6f), new("food3", 1, 0.8f)], [new("herb4", 3), new("rune4", 30), new("log4", 8), new("potion4", 1)], "flag_ghost", 80),
        Of("black_knight", 1.4f, [new("big_bones", 1), new("food4", 1, 0.7f), new("raw4", 1, 0.8f)], [new("bar4", 4), new("ore4", 9), new("arrow4", 70), new("herb4", 2)], Cursed(Slot.Body, 4, Style.Melee), 80),
        Of("moss_giant", 1.1f, [new("dragon_bones", 1, 0.5f), new("raw4", 2, 0.9f), new("log4", 2, 0.5f)], [new("herb4", 4), new("log4", 12), new("rune4", 35), new("dish4", 5)], Cursed(Slot.Helm, 4, Style.Magic), 80),
        Of("black_unicorn", 0.4f, [new("dragon_bones", 1, 0.5f), new("raw5", 2, 0.9f), new("hide5", 1, 0.8f)], [new("herb5", 4), new("hide5", 6), new("potion5", 1)], Cursed(Slot.Weapon, 5, Style.Ranged), 85),
        Of("ice_giant", 1.2f, [new("dragon_bones", 1), new("raw5", 1, 0.9f), new("fish5", 2, 0.6f)], [new("fish5", 8), new("ore5", 8), new("arrow5", 80), new("potion5", 1)], Cursed(Slot.Helm, 5, Style.Ranged), 85),
        Of("hill_giant", 1.2f, [new("dragon_bones", 1), new("raw5", 2, 0.9f), new("hide5", 1, 0.5f)], [new("ore5", 9), new("bar5", 4), new("log5", 4), new("dish5", 5)], Cursed(Slot.Weapon, 5, Style.Melee), 85),
        Of("lesser_demon", 1.2f, [new("dragon_bones", 1), new("rune5", 6, 0.8f), new("food5", 1, 0.7f)], [new("rune5", 40), new("bar5", 4), new("herb5", 4), new("potion5", 1)], Cursed(Slot.Body, 5, Style.Magic), 85),
        Of("dark_mage", 1.1f, [new("dragon_bones", 1), new("rune6", 6, 0.8f), new("raw6", 1, 0.9f), new("essence", 8, 0.5f)], [new("herb6", 4), new("rune6", 40), new("potion6", 1), new("log6", 3)], Cursed(Slot.Weapon, 6, Style.Magic), 90),
        Of("ankou", 1.3f, [new("dragon_bones", 2), new("rune6", 5, 0.6f), new("food6", 1, 0.7f)], [new("rune6", 40), new("essence", 90), new("herb6", 3), new("bar6", 3)], Cursed(Slot.Body, 6, Style.Magic), 90),
        Of("champion", 1.2f, [new("dragon_bones", 2), new("arrow6", 10, 0.5f), new("food6", 1, 0.8f)], [new("bar6", 4), new("ore6", 9), new("herb6", 3), new("arrow6", 90)], Cursed(Slot.Helm, 6, Style.Melee), 90),
        Of("green_dragon", 1, [new("dragon_bones", 2), new("hide6", 2, 0.9f), new("raw6", 2, 0.8f)], [new("hide6", 9), new("ore6", 9), new("potion6", 1), new("arrow6", 90)], Cursed(Slot.Body, 6, Style.Ranged), 95),
        Of("foreman", 1.5f, [new("dragon_bones", 1), new("raw7", 2, 0.9f), new("hide7", 1, 0.6f)], [new("ore7", 9), new("bar7", 4), new("log7", 3), new("herb7", 4)], Cursed(Slot.Body, 7, Style.Melee), 100),
        Of("hellhound", 0.8f, [new("dragon_bones", 2), new("raw7", 1, 0.9f), new("hide7", 1, 0.7f)], [new("hide7", 6), new("arrow7", 90), new("herb7", 3), new("dish7", 4)], Cursed(Slot.Weapon, 7, Style.Ranged), 100),
        Of("greater_demon", 1.6f, [new("dragon_bones", 2), new("rune7", 6, 0.8f), new("food7", 1, 0.8f)], [new("rune7", 45), new("bar7", 4), new("herb7", 4), new("potion7", 1)], Cursed(Slot.Weapon, 7, Style.Magic), 105),
        Of("black_dragon", 1.8f, [new("dragon_bones", 3), new("hide7", 2, 0.9f), new("raw7", 2, 0.8f)], [new("hide7", 10), new("ore7", 10), new("bar7", 5), new("potion7", 2)], Cursed(Slot.Body, 7, Style.Ranged), 110),
        // whoever holds a gate pays well, but only a few evenings long
        Of("gate1", 6, [new("big_bones", 1), new("food1", 5), new("bar1", 6), new("potion1", 1)], [new("dish1", 8), new("herb1", 6)], "hat_toll", 15),
        Of("gate2", 6, [new("big_bones", 2), new("food2", 5), new("bar2", 6), new("potion2", 1)], [new("dish2", 8), new("herb2", 6)], "hat_plume", 15),
        Of("gate3", 6, [new("big_bones", 3), new("food3", 5), new("bar3", 6), new("potion3", 1)], [new("dish3", 8), new("herb3", 6)], "bell_dumbbell", 15),
        Of("gate4", 6, [new("dragon_bones", 1), new("food4", 5), new("bar4", 6), new("potion4", 1)], [new("dish4", 8), new("herb4", 6)], "flag_painting", 15),
        Of("gate5", 6, [new("dragon_bones", 2), new("food5", 5), new("bar5", 6), new("potion5", 1)], [new("dish5", 8), new("herb5", 6)], "cape_deposit", 15),
        Of("gate6", 6, [new("dragon_bones", 3), new("food6", 5), new("bar6", 6), new("potion6", 1)], [new("dish6", 8), new("herb6", 6)], "cape_bruin", 15),
        Of("gate7", 6, [new("dragon_bones", 3), new("food7", 5), new("bar7", 6), new("potion7", 1)], [new("dish7", 8), new("herb7", 6)], "hat_triplets", 15),
        Of("gate8", 8, [new("dragon_bones", 4), new("food7", 8), new("bar7", 8), new("potion7", 2)], [new("dish7", 10), new("herb7", 8)], "cape_headwind", 15),
    ];
    /// <summary>What superior foes leave on top, and bosses now and then for whoever rides on Hard or Elite: one of these, all of the next tier.</summary>
    public static Drop[] Better(Foe f)
    {
        int t = Math.Min(7, Tiers.For(f.Level) + 1);
        return [new("bar" + t, 6), new("ore" + t, 14), new("herb" + t, 6), new("potion" + t, 2), new("log" + t, 10), new("dish" + t, 8), new("rune" + t, 60), new("arrow" + t, 100)];
    }
    static readonly Dictionary<string, Table> s_by = List.ToDictionary(t => t.Foe);
    public static Table Of(string foe) => s_by[foe];
}
