namespace Rider.Rules;

public enum Kind : byte { Coin, Raw, Made, Food, Rune, Loot, Token, Potion, Ammo, Look, Seed, Load, Find }

/// <param name="Weight">Kilograms on the bike: a full bag is felt on every hill.</param>
/// <param name="Heals">Share of nothing: health points a bite gives.</param>
public sealed record Item(string Id, string Name, Kind Kind, int Value, float Weight = 0.5f, int Heals = 0, int Level = 1);

public static class Items
{
    static readonly string[] s_ore = ["copper", "iron", "coal", "mithril", "adamant", "rune", "dragon", "hell"];
    static readonly string[] s_oreName = ["Copper ore", "Iron ore", "Steel ore", "Mithril ore", "Adamantite ore", "Runite ore", "Dragon scale ore", "Hellstone"];
    static readonly string[] s_log = ["Logs", "Oak logs", "Willow logs", "Maple logs", "Yew logs", "Magic logs", "Elder logs", "Cursed logs"];
    static readonly string[] s_food = ["Rat kebab", "Cooked beef", "Meat pie", "Stew", "Pulled unicorn", "Giant drumstick", "Dragon jerky", "Dubious barbecue"];
    static readonly string[] s_cut = ["Rat meat", "Raw beef", "Mystery mince", "Stew bits", "Unicorn shoulder", "Giant leg", "Dragon tail", "Demon ribs"];
    static readonly string[] s_rune = ["Air rune", "Earth rune", "Fire rune", "Chaos rune", "Nature rune", "Death rune", "Blood rune", "Wrath rune"];

    static readonly string[] s_fish = ["Shrimps", "Trout", "Salmon", "Lobster", "Swordfish", "Monkfish", "Shark", "Manta ray"];
    static readonly string[] s_herb = ["Guam", "Marrentill", "Tarromin", "Harralander", "Ranarr", "Snapdragon", "Cadantine", "Torstol"];
    static readonly string[] s_potion = ["Flat energy drink", "Suspicious isotonic", "Beetroot shot", "Pre-workout", "Quadruple espresso", "Ranarr smoothie", "Team doctor's special", "What the pros have"];
    static readonly string[] s_crop = ["Potatoes", "Onions", "Cabbage", "Sweetcorn", "Strawberries", "Watermelon", "Snape grass", "Hell peppers"];
    static readonly string[] s_pie = ["Baked potato", "Onion soup", "Cabbage rolls", "Corn chowder", "Strawberry tart", "Watermelon steak", "Green mash", "Pepper pot of regret"];
    static readonly string[] s_plank = ["Planks", "Oak planks", "Willow beams", "Maple boards", "Yew beams", "Magic boards", "Elder beams", "Cursed boards"];
    static readonly string[] s_scroll = ["Clue scroll (easy)", "Clue scroll (medium)", "Clue scroll (hard)", "Clue scroll (elite)"];

    public static readonly Dictionary<string, Item> All = Make();
    /// <summary>Everything that can be eaten, the best first.</summary>
    public static readonly string[] Meals = [.. All.Values.Where(i => i.Kind == Kind.Food).OrderByDescending(i => i.Heals).Select(i => i.Id)];
    /// <summary>Only to be seen in, never worth anything in a fight. The word before the _ is where it goes: cape, hat, bell or flag.</summary>
    public static readonly string[] Looks = [.. All.Values.Where(i => i.Kind == Kind.Look).Select(i => i.Id)];
    public static string Place(string look) => look[..look.IndexOf('_')];
    static Dictionary<string, Item> Make()
    {
        var all = new List<Item> { new("coins", "Coins", Kind.Coin, 1, 0), new("bones", "Bones", Kind.Raw, 8, 0.15f), new("big_bones", "Big bones", Kind.Raw, 60, 0.25f, 0, 30), new("dragon_bones", "Dragon bones", Kind.Raw, 400, 0.4f, 0, 50), new("essence", "Rune essence", Kind.Raw, 6, 0.25f), new("feather", "Feathers", Kind.Raw, 3, 0) };
        for (int t = 0; t < 8; t++)
        {
            int level = Tiers.All[t].Level, worth = (int)(12 * Math.Pow(2.1, t));
            var tier = Tiers.All[t];
            all.Add(new("ore" + t, s_oreName[t], Kind.Raw, worth, 0.5f, 0, level));
            all.Add(new("bar" + t, tier.Metal + " bar", Kind.Made, worth * 3, 0.4f, 0, level));
            all.Add(new("log" + t, s_log[t], Kind.Raw, worth, 0.4f, 0, level));
            all.Add(new("hide" + t, tier.Hide, Kind.Raw, worth, 0.25f, 0, level));
            all.Add(new("raw" + t, s_cut[t], Kind.Raw, worth / 2 + 1, 0.1f, 0, level));
            all.Add(new("food" + t, s_food[t], Kind.Food, worth, 0.1f, 6 + (int)(level * 0.42f), level));
            all.Add(new("rune" + t, s_rune[t], Kind.Rune, 1 + (int)(worth * 0.4f / (2 + t / 2)), 0.02f, 0, level));
            // a fish asks for a longer evening than a drumstick that comes by itself, so it fills better
            all.Add(new("fish" + t, "Raw " + s_fish[t].ToLowerInvariant(), Kind.Raw, 1 + (int)(worth * 0.6f), 0.1f, 0, level));
            all.Add(new("dish" + t, s_fish[t], Kind.Food, 1 + (int)(worth * 1.1f), 0.1f, 8 + (int)(level * 0.48f), level));
            all.Add(new("herb" + t, s_herb[t], Kind.Raw, worth, 0.02f, 0, level));
            all.Add(new("potion" + t, s_potion[t], Kind.Potion, worth * 2, 0.07f, 0, level));
            all.Add(new("arrow" + t, tier.Metal + " arrows", Kind.Ammo, 1 + worth / 20, 0.005f, 0, level));
            // what the Wilderness is for: worth much, weighs much, and only counts once it is home
            all.Add(new("relic" + t, new[] { "Dented trophy", "Stolen cutlery", "Saint's toenail", "Royal chamber pot", "Demon's diary", "Cursed bidet", "Dragon's dentures", "God's own bicycle bell" }[t], Kind.Loot, worth * 25, 1.4f + 0.3f * t, 0, level));
            all.Add(new("seed" + t, s_crop[t] + ", the seed", Kind.Seed, worth * 2, 0, 0, level));
            all.Add(new("crop" + t, s_crop[t], Kind.Raw, 1 + worth * 2 / 5, 0.1f, 0, level));
            all.Add(new("pie" + t, s_pie[t], Kind.Food, worth, 0.1f, 9 + (int)(level * 0.5f), level));
            // heavy on purpose: a house is carried up the hill a few planks at a time
            all.Add(new("load" + t, s_plank[t], Kind.Load, worth * 3, 2, 0, level));
        }
        for (int t = 0; t < 4; t++) all.Add(new("scroll" + t, s_scroll[t], Kind.Token, 0, 0));
        foreach (var skill in Enum.GetValues<Skill>()) all.Add(new("cape_" + skill, skill + " cape", Kind.Look, 0, 0, 0, 99));
        foreach (var f in Finds.List) all.Add(new(f.Id, f.Name, Kind.Find, 0, 0));
        foreach (var p in Pets.List) all.Add(new(p.Id, p.Name, Kind.Look, 0, 0));
        void Look(string id, string name, int price = 0) => all.Add(new(id, name, Kind.Look, price, 0));
        // out of caskets
        Look("hat_cone", "Traffic cone"); Look("bell_goat", "Goat bell"); Look("flag_white", "White flag"); Look("hat_shower", "Shower cap"); Look("bell_duck", "Rubber duck");
        Look("cape_curtain", "Hotel curtain"); Look("hat_colander", "Holy colander"); Look("flag_pants", "Somebody's underpants"); Look("bell_church", "Actual church bell"); Look("cape_carpet", "Red carpet"); Look("hat_crown", "Crown, slightly stolen"); Look("flag_finish", "The finish line");
        // off somebody who will not need it any more
        Look("bell_rat", "Squeaky rat"); Look("hat_horns", "Imp horns"); Look("hat_skull", "Second skull"); Look("flag_ghost", "Ghost's bedsheet"); Look("hat_bear", "Bear hat"); Look("hat_toll", "Toll Collector's cap"); Look("hat_plume", "Sir Reginald's plume");
        Look("bell_dumbbell", "Barry's dumbbell"); Look("flag_painting", "The Curator's favourite"); Look("cape_deposit", "Your deposit, framed"); Look("cape_bruin", "Bruin's dressing gown"); Look("hat_triplets", "Three small hats"); Look("cape_headwind", "The tailwind");
        // only from people, each from one of them: what a job is done for
        Look("bell_tag", "Good boy's tag"); Look("flag_duck", "Duck of arms"); Look("bell_crier", "Town crier's bell"); Look("hat_chicken", "The champion, asleep"); Look("flag_mop", "Mop of shame"); Look("flag_pen", "The bank's pen, with chain");
        Look("hat_hivis", "High-vis helmet"); Look("cape_book", "The last page"); Look("hat_timothy", "Timothy"); Look("hat_halo", "Halo, on hire"); Look("hat_understudy", "Your own face, in felt"); Look("cape_complaints", "Four thousand complaints, sewn"); Look("cape_towel", "Colin's towel");
        Look("cape_fur", "Genuine Olaf"); Look("hat_apple", "Apple, never hit"); Look("flag_sandwich", "Sandwich, four thousand years old"); Look("hat_egg", "Harald, possibly"); Look("flag_potato", "Share of a potato, framed"); Look("flag_vote", "I voted"); Look("bell_squeak", "The mouse who steers"); Look("cape_season", "Season pass, gold trim"); Look("flag_correction", "Yesterday's corrections");
        // for medals on routes
        Look("bell_cow", "Cowbell"); Look("flag_lantern", "Lantern of the last"); Look("cape_dots", "Cape of many dots"); Look("cape_yellow", "Yellow cape");
        // from the chessboard
        Look("bell_pawn", "Pawn that dings"); Look("flag_fallen", "The flag that fell"); Look("hat_knight", "Knight's head, hollow"); Look("cape_board", "The board, worn");
        // out of nests, stones, boxes and other people's pockets
        Look("hat_nest", "Nest, tenant included"); Look("bell_geode", "Rock that goes ding"); Look("flag_sock", "The other sock"); Look("hat_fez", "Fez, no questions"); Look("hat_ears", "Ears, borrowed"); Look("flag_scarecrow", "Scarecrow's sleeve"); Look("bell_glove", "Glove with a bell in it"); Look("cape_parcel", "Bubble wrap");
        // off the bounty clerk
        Look("hat_peg", "Clothes peg, professional"); Look("flag_bounty", "Everyone you ever met, crossed out");
        // for sale, for whoever has too much money
        Look("bell_brass", "Brass bell", 5_000); Look("flag_silk", "Silk pennant", 25_000); Look("hat_wig", "Judge's wig", 100_000); Look("cape_ermine", "Ermine cape", 400_000); Look("bell_gold", "Solid gold bell", 1_500_000); Look("hat_gold", "Solid gold helmet, not certified", 5_000_000);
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
            all.Add(new("steal" + t, Skill.Thieving, new[] { "Cake stall", "Drunk's pockets", "Silk stall", "Guard's sandwich", "Museum gift shop", "Bank queue", "Palace silver", "The cult's tip jar" }[t], l, 20, [], ("coins", (int)(14 * Math.Pow(2, t)))));
            all.Add(new("craft" + t, Skill.Crafting, m.Hide + " padding", l, 12, [("hide" + t, 1)], ("coins", (int)(16 * Math.Pow(2.1, t))), 2.0f));
            all.Add(new("fish" + t, Skill.Fishing, Items.Of("fish" + t).Name, l, 13 + t, [], ("fish" + t, 1)));
            all.Add(new("cookcrop" + t, Skill.Cooking, Items.Of("pie" + t).Name, l, 10, [("crop" + t, 1)], ("pie" + t, 1)));
            all.Add(new("cookfish" + t, Skill.Cooking, Items.Of("dish" + t).Name, l, 10, [("fish" + t, 1)], ("dish" + t, 1)));
            all.Add(new("fire" + t, Skill.Firemaking, "Fire of " + Items.Of("log" + t).Name.ToLowerInvariant(), l, 20, [("log" + t, 1)], ("coins", 0)));
            all.Add(new("fletch" + t, Skill.Fletching, Items.Of("arrow" + t).Name, l, 20, [("log" + t, 1)], ("arrow" + t, 25), 2.2f));
            all.Add(new("brew" + t, Skill.Herblore, Items.Of("potion" + t).Name, l, 20, [("herb" + t, 1)], ("potion" + t, 1), 1.3f));
            all.Add(new("sow" + t, Skill.Farming, Items.Of("crop" + t).Name, l, 30, [("seed" + t, 1)], ("coins", 0), 2));
            all.Add(new("reap" + t, Skill.Farming, "Harvest of " + Items.Of("crop" + t).Name.ToLowerInvariant(), l, 6 + t / 2, [], ("crop" + t, 1)));
            all.Add(new("hunt" + t, Skill.Hunter, new[] { "Rabbit", "Fox", "Kebbit", "Swamp lizard", "Blue drake", "Red salamander", "Black drake", "Hellhound" }[t], l, 60, [], ("hide" + t, 2)));
            all.Add(new("build" + t, Skill.Construction, "Building with " + Items.Of("load" + t).Name.ToLowerInvariant(), l, 25, [("load" + t, 1)], ("coins", (int)(16 * Math.Pow(2.1, t))), 2));
            // foes leave hides and herbs for gear and potions, never for whole levels: this is how those are learned with empty hands
            all.Add(new("craftpot" + t, Skill.Crafting, new[] { "Lopsided cup", "Oak bowl", "Clay jug", "Glass eye", "Fine vase", "Ruby ring", "Dragonstone brooch", "Onyx teapot" }[t], l, 24, [], ("coins", (int)(12 * Math.Pow(2, t)))));
            all.Add(new("herbpick" + t, Skill.Herblore, Items.Of("herb" + t).Name, l, 45, [], ("herb" + t, 1)));
        }
        all.Add(new("mine_essence", Skill.Mining, "Rune essence", 1, 5, [], ("essence", 1)));
        for (int k = 0; k < 3; k++)
        {
            int l = new[] { 1, 30, 55 }[k]; string bones = new[] { "bones", "big_bones", "dragon_bones" }[k];
            all.Add(new("bury" + k, Skill.Prayer, Items.Of(bones).Name, l, 12 + 6 * k, [(bones, 1)], ("coins", 0), 1.8f));
            all.Add(new("bury_none" + k, Skill.Prayer, new[] { "Evening prayer", "Long prayer", "Very long prayer" }[k], l, 30, [], ("coins", 0)));
        }
        return [.. all];
    }
    static readonly Dictionary<string, Job> s_by = List.ToDictionary(j => j.Id);
    static readonly Dictionary<string, Job> s_making = List.Where(j => j.Out.Item != "coins" && j.Skill != Skill.Hunter).ToDictionary(j => j.Out.Item);
    /// <summary>The work this comes from, or nothing for what only foes and prey leave.</summary>
    public static Job? Making(string item) => s_making.GetValueOrDefault(item);
    public static Job Of(string id) => s_by[id];

    /// <summary>
    /// The level that makes a piece of gear: the one that wears it. Tailors and bow makers learn two crafts where a smith learns one, so from the sixth tier on
    /// they are let in early, by four levels, six and ten, and whoever makes staffs by three and five for the last two; or the way to a late seal takes a bow half as long again as a sword.
    /// </summary>
    public static int Makes(in Gear g) => Tiers.All[g.Tier].Level - (Recipe(g).Skill, g.Tier) switch { (Skill.Crafting or Skill.Fletching, 5) => 4, (Skill.Crafting or Skill.Fletching, 6) => 6, (Skill.Crafting or Skill.Fletching, 7) => 10, (Skill.Runecraft, 6) => 3, (Skill.Runecraft, 7) => 5, _ => 0 };

    /// <summary>What one piece of gear is made from, and the skill that makes it.</summary>
    public static ((string Item, int Count)[] In, Skill Skill) Recipe(in Gear g)
    {
        // wood has to season, so it is always that of the tier before: smiths and fletchers are no foresters
        string t = g.Tier.ToString(), wood = "log" + Math.Max(0, g.Tier - 1);
        int n = g.Slot switch { Slot.Weapon => 8, Slot.Body => 12, Slot.Helm => 5, Slot.Frame => 14, _ => 8 };
        if (g.Slot >= Slot.Frame) return ([("bar" + t, n), (wood, n / 2)], Skill.Smithing);
        return g.Style switch
        {
            Style.Melee => ([("bar" + t, n)], Skill.Smithing),
            Style.Ranged => g.Slot == Slot.Weapon ? ([(wood, n * 2)], Skill.Fletching) : ([("hide" + t, n)], Skill.Crafting),
            _ => (g.Slot == Slot.Weapon ? [(wood, n), ("rune" + t, 60)] : [("hide" + t, n / 2), ("rune" + t, 60)], Skill.Runecraft),
        };
    }
}
