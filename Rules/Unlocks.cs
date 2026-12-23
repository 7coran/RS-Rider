namespace Rider.Rules;

/// <summary>What a level changes. Each is one number that the rules really use, looked up here and nowhere else, so what the page says is what happens.</summary>
public enum Gift : byte { Second, Save, Speed, Find, Purse, Heals, Lasts, Arrows, Spirit, Weak, Opens, Great, Finish, Carry, Back, Sharp, Bites, Struck, Grab, Breath, Down, Bones, Bounty, Coins, Luck, Roll, Lead, Grow, Seed, Stalk, Cheap, Warms }

/// <param name="Each">What one step adds. A skill's gifts take turns, so every level brings one of them a step further.</param>
/// <param name="Bump">What a named milestone adds on top.</param>
/// <param name="As">How the number is written.</param>
/// <param name="Says">The line for a new level, {0} is the number.</param>
public sealed record Number(Gift Gift, string Name, float From, float Each, float Bump, string As, string Says)
{
    public string Write(float v) => v.ToString(As, System.Globalization.CultureInfo.InvariantCulture);
    public string Line(float v) => string.Format(Says, Write(v));
}

/// <summary>What every level of every skill is good for.</summary>
public static class Unlocks
{
    /// <summary>The levels with a named milestone: between the metals, and on them too for skills that no metal belongs to. The late ones have more, see <see cref="s_long"/>.</summary>
    static readonly int[] s_between = [5, 15, 25, 35, 46, 57, 69, 81, 90], s_all = [5, 10, 15, 20, 25, 30, 35, 41, 46, 52, 57, 63, 69, 72, 81, 90];

    static Number Speed(string verb) => new(Gift.Speed, "Quicker hands", 0, 0.005f, 0.01f, "0.0%", verb + " {0} faster");
    static Number Find(string what, int from, string of = "") => new(Gift.Find, what, from, -1, -1, "0", what + " in one of {0}" + of);
    /// <summary>The same as a share, for what is done less often.</summary>
    static Number Share(string what, float from, string of) => new(Gift.Find, what, from, 0.001f, 0.004f, "0.0%", what + " with {0} of " + of);
    static Number Save(string what) => new(Gift.Save, "Nothing used up", 0, 0.01f, 0.02f, "0%", what + " free {0} of the time");
    static Number Second(string what) => new(Gift.Second, "Two at once", 0, 0.01f, 0.02f, "0%", "Second " + what + " {0} of the time");

    static readonly Dictionary<Skill, (Number[] Numbers, string[] Names)> s_of = new()
    {
        [Skill.Attack] = ([new(Gift.Spirit, "Spirit for a blow met", 0.34f, 0.002f, 0.004f, "0.0%", "Met blows fill {0} spirit"), new(Gift.Weak, "Against the weak style", 0.2f, 0.001f, 0.002f, "0.0%", "Weak spots hurt {0} more"), new(Gift.Opens, "First strike", 0, 0.001f, 0.002f, "0.0%", "First strike does {0} extra")],
            ["Eyes open", "Good grip", "Footwork", "Elbow room", "Cold steel", "Second guess", "Dirty trick", "Old hand", "No wasted breath"]),
        [Skill.Strength] = ([new(Gift.Great, "Great hit, in seconds of blows", 14, 0.04f, 0.1f, "0.00", "Great hit worth {0} seconds"), new(Gift.Finish, "Finisher opens at", 0.18f, 0.0005f, 0.001f, "0.00%", "Finisher opens at {0}"), new(Gift.Carry, "Strong back", 0, 0.05f, 0.05f, "0.00 kg", "Carries {0} more")],
            ["Porridge", "Jar opener", "Leg day", "Second leg day", "Door carrier", "Thick neck", "Tight sleeves", "Piano mover", "Grunt", "Bigger grunt", "Tree hugger", "Wall leaner", "Ox envy", "Bridge lifter", "Quiet giant", "Gravity's problem"]),
        [Skill.Ranged] = ([new(Gift.Back, "Arrows picked up again", 0, 0.01f, 0.01f, "0%", "Arrows come back {0}"), new(Gift.Sharp, "Good arrows", 0.1f, 0.001f, 0.002f, "0.0%", "Good arrows hit {0} harder"), new(Gift.Bites, "Small hits dodged", 0, 0.001f, 0.002f, "0.0%", "Small hits hurt {0} less")],
            ["Straight feathers", "Squint", "Wax", "Wind sense", "Long draw", "Sleeping string", "Bad intentions", "Hawk's cousin", "Horizon"]),
        [Skill.Magic] = ([new(Gift.Back, "Runes that stay", 0, 0.01f, 0.01f, "0%", "Runes stay {0} of the time"), new(Gift.Sharp, "Good runes", 0.1f, 0.001f, 0.002f, "0.0%", "Good runes hit {0} harder"), new(Gift.Coins, "Low alchemy", 0, 0.005f, 0.01f, "0.0%", "Alchemy: foes' coins {0} up")],
            ["Clean sleeves", "Longer words", "Louder words", "Fingers crossed", "Beard, pending", "Footnotes", "Big hat energy", "Tenure", "Laws of nature, revised"]),
        [Skill.Defence] = ([new(Gift.Struck, "Big blows softened", 0, 0.002f, 0.004f, "0.0%", "Big blows hurt {0} less"), new(Gift.Bites, "Small hits softened", 0, 0.001f, 0.002f, "0.0%", "Small hits hurt {0} less"), new(Gift.Grab, "Seconds to break a grab", 2, -0.01f, -0.03f, "0.00", "Grabs break in {0} seconds")],
            ["Flinch less", "Thick skin", "Elbow pads", "Chin down", "Low centre", "Dented, fine", "Wide stance", "Wall behaviour", "Unimpressed"]),
        [Skill.Hitpoints] = ([new(Gift.Heals, "Food heals more", 0, 0.004f, 0.005f, "0.0%", "Food heals {0} more"), new(Gift.Down, "Seconds on the ground", 20, -0.1f, -0.2f, "0.0", "Up again after {0} seconds"), new(Gift.Lasts, "Potions last, in seconds", 600, 2, 5, "0", "Potions last {0} seconds")],
            ["Breakfast", "Second breakfast", "Good liver", "Iron stomach", "Thick blood", "Big lungs", "Nine lives, used two", "Sleeps well", "No appendix", "Two kidneys", "Slow pulse", "Old scars", "Doctor's puzzle", "Expensive insurance", "Rude health", "Unreasonable"]),
        [Skill.Prayer] = ([new(Gift.Breath, "Last breath gives back", 0.1f, 0.009f, 0.002f, "0.0%", "Last breath gives {0} health"), new(Gift.Bones, "Bones and prayers teach more", 0, 0.005f, 0.01f, "0.0%", "Bones teach {0} more"), Share("Parcel", 0.03f, "prayers")],
            ["Clean knees", "Indoor voice", "Candle budget", "Back row", "Front row", "On the list", "Knows a saint", "Owed a favour", "Good acoustics", "Halo, second-hand", "Direct line", "Hold music", "Small miracle", "Backstage pass", "Reserved pew", "First name terms"]),
        [Skill.Slayer] = ([new(Gift.Bounty, "Harder on contract foes", 0, 0.001f, 0.002f, "0.0%", "Contract foes hurt {0} more"), new(Gift.Coins, "Coins from contract foes", 0, 0.01f, 0.02f, "0%", "Contract foes carry {0} more"), new(Gift.Luck, "Rare things from contract foes", 0, 0.01f, 0.01f, "0%", "Contract rares {0} likelier")],
            ["Paperwork", "Business cards", "Rubber gloves", "Invoice pad", "Bigger bag", "Known to the clerk", "Quiet shoes", "No witnesses", "Repeat customer", "Cleaning deposit", "Own parking space", "Expense account", "Notorious", "Feared by geese", "Company horse", "Last thing they see"]),
        [Skill.Agility] = ([new(Gift.Carry, "Packs better", 0, 0.05f, 0.07f, "0.00 kg", "Bags hold {0} more"), new(Gift.Roll, "Rolls faster", 0, 0.001f, 0.002f, "0.0%", "Rolls {0} faster"), new(Gift.Lead, "Head start (m)", 0, 0.2f, 0.4f, "0.0", "Chasers start {0} metres back"), Find("Lost pannier", 34, " kilometres")],
            ["Tied laces", "Loose hips", "Short cut", "Good line", "Late brakes", "No brakes", "Cat landing", "Downhill lungs", "Wind's nephew"]),
        [Skill.Thieving] = ([new(Gift.Purse, "Fuller pockets", 0, 0.02f, 0.03f, "0%", "Pockets hold {0} more"), Speed("Steals"), Find("Purse", 44)],
            ["Soft shoes", "Innocent face", "Long sleeves", "Third hand", "Local accent", "Fake moustache", "Real moustache", "Inside man", "Plausible denial"]),
        [Skill.Mining] = ([Second("ore"), Speed("Digs"), Find("Geode", 44)],
            ["Swing from hips", "Good headlamp", "Seam nose", "Forearms", "Canary friend", "Dwarf's nod", "Rock whisperer", "Deep lungs", "Mountain owes you"]),
        [Skill.Smithing] = ([Save("Metal"), Speed("Smelts"), new(Gift.Cheap, "The smith's discount", 0, 0.003f, 0.005f, "0.0%", "Bought gear {0} cheaper"), Find("Parcel", 40)],
            ["Hot hands", "Own hammer", "Good bellows", "Burnt eyebrows", "Ring of steel", "Apprentice, unpaid", "Second anvil", "Metal hums back", "Forge of one"]),
        [Skill.Woodcutting] = ([Second("log"), Speed("Chops"), Find("Bird's nest", 44)],
            ["Sharp edge", "Better swing", "Plaid shirt", "Reads the grain", "Squirrel truce", "Knows which way", "Timber voice", "Forest banned you", "Trees faint"]),
        [Skill.Crafting] = ([Save("Hide"), Speed("Stitches"), new(Gift.Purse, "Crafts sell for more", 0, 0.02f, 0.03f, "0%", "Crafts sell {0} higher"), Find("Parcel", 40)],
            ["Thimble", "Straight seams", "Good scissors", "Hidden pocket", "Signed pieces", "Waiting list", "Artist's prices", "Museum calls", "Retrospective"]),
        [Skill.Cooking] = ([Save("Food"), Speed("Cooks"), new(Gift.Heals, "Meals fill better", 0, 0.005f, 0.01f, "0.0%", "Meals heal {0} more"), Find("Parcel", 48)],
            ["Salt", "Also pepper", "Clean pan", "Tastes as you go", "Shouts 'Chef'", "Secret sauce", "First star", "Second star", "Refuses the third"]),
        [Skill.Runecraft] = ([Second("batch"), Speed("Crafts"), Save("Essence"), Find("Parcel", 48)],
            ["Steady altar", "Fine chisel", "Old chant", "Correct chant", "Glows slightly", "Hums at night", "Altar knows you", "Talks to rocks", "Rocks talk back"]),
        [Skill.Fishing] = ([Second("fish"), Speed("Reels"), Find("Sunk box", 44)],
            ["Dry socks", "Better bait", "Patient face", "Reads water", "Own stool", "Lies about size", "No longer lying", "Fish avoid you", "The sea nods"]),
        [Skill.Firemaking] = ([new(Gift.Warms, "Seconds of warmth a log", 90, 1, 3, "0", "A log warms {0} seconds"), Speed("Burns"), Save("Logs"), Find("Parcel", 36)],
            ["Dry matches", "Good kindling", "Windbreak", "Marshmallow stick", "Wet wood, whatever", "No eyebrows", "Fire brigade's file", "Stares into it", "It stares back"]),
        [Skill.Fletching] = ([new(Gift.Arrows, "Arrows from one log", 25, 1, 1, "0", "{0} arrows from a log"), Speed("Carves"), Save("Logs"), Find("Parcel", 36)],
            ["Sharp knife", "Few splinters", "Straight eye", "Glue that holds", "Quick knots", "Knife trick", "Goose contract", "Bow maker's thumb", "Never misses floor"]),
        [Skill.Herblore] = ([Save("Herb"), Speed("Brews"), new(Gift.Lasts, "Potions last longer, in seconds", 0, 5, 10, "0", "Potions last {0} seconds longer"), Find("Parcel", 36)],
            ["Clean glass", "Nose plugs", "Measured pinch", "Legal, mostly", "Steady drip", "Own label", "Tested on yourself", "Tastes colours", "Doping control nods"]),
        [Skill.Farming] = ([Second("pick"), new(Gift.Grow, "Crops grow faster", 0, 0.01f, 0.02f, "0%", "Crops grow {0} faster"), new(Gift.Seed, "Seeds come back", 0.2f, 0.01f, 0.02f, "0%", "Seeds come back {0}"), Find("Buried jar", 40, " picks")],
            ["Muddy boots", "Good compost", "Better compost", "Strong opinions", "Rain knee", "Feud with moles", "Prize marrow", "Blue ribbon", "Subsidised"]),
        [Skill.Hunter] = ([Second("catch"), new(Gift.Stalk, "Seconds in its shadow", 32, -0.2f, -0.6f, "0.0", "Tires prey in {0} seconds"), Share("Lunch", 0.06f, "prey")],
            ["Soft tread", "Downwind", "Broken twig", "Reads droppings", "Eats nothing blue", "Still as post", "Thinks like fox", "Smells like fox", "Fox asks you"]),
        [Skill.Construction] = ([Save("Planks"), Speed("Builds"), new(Gift.Cheap, "Cheaper builders", 0, 0.005f, 0.01f, "0.0%", "Builders cost {0} less"), Share("Parcel", 0.04f, "loads")],
            ["Two nails", "Spirit level", "Level spirit", "Measures twice", "Cuts once", "No spare screws", "Planning permission", "Load-bearing smile", "Architect cries"]),
    };

    public static IReadOnlyList<Number> Of(Skill s) => s_of[s].Numbers;
    /// <summary>Where the late levels get a milestone of their own as well: they are long, and nobody should ride for evenings on end without one.</summary>
    static readonly int[] s_long = [49, 60, 75, 78, 87, 93, 96];
    static readonly Dictionary<Skill, string[]> s_late = new()
    {
        [Skill.Attack] = ["Reads shoulders", "Polite warning", "Wrong-footed them", "Bored of parrying", "Signature move", "Duel by appointment", "They bring chairs"],
        [Skill.Strength] = ["Opens pickles", "Carries the bike", "Barn, relocated", "Shirts give up", "Hugs with care", "Tides notice", "Arm-wrestles cranes"],
        [Skill.Ranged] = ["Leads the target", "One eye shut", "Both eyes shut", "Hits the echo", "Splits the last one", "Around corners, once", "Arrows say sorry"],
        [Skill.Magic] = ["Fewer explosions", "Better explosions", "Own handwriting", "Corrects the book", "Weather, briefly", "Staff of staff", "Reality, on loan"],
        [Skill.Defence] = ["Bruises politely", "Part of the wall", "Knocks bounce", "Shield has a dent", "Dent has a shield", "Listed building", "Weather-resistant"],
        [Skill.Hitpoints] = ["Walks it off", "Spare rib", "Resting face", "Second wind, bottled", "Medical curiosity", "Declined to faint", "Outlives warranties"],
        [Skill.Prayer] = ["Hums along", "Knows the verses", "Kneels in style", "Answered, eventually", "Choir of one", "Prayer answered twice", "They ask you"],
        [Skill.Slayer] = ["Repeat business", "Standard rates apply", "Trophy budget", "Monsters move house", "Retainer paid", "Bedtime story villain", "Nothing left to file"],
        [Skill.Agility] = ["Draughts itself", "What corner", "Bends the bend", "Apologises to wind", "Potholes swerve", "Leaves no shadow", "Arrives early"],
        [Skill.Thieving] = ["Borrowed ladder", "Alibi, pressed", "Steals the scene", "Guards wave", "Steals time", "Took the door", "Returned it, for fun"],
        [Skill.Mining] = ["Good dust", "Knows this wall", "Talks to seams", "Own lift", "Hill has concerns", "Finds the core", "Other side"],
        [Skill.Smithing] = ["Singes evenly", "Hits it once", "Sparks form queue", "Anvil's favourite", "Metal apologises", "Bends light, a bit", "Hammer retires"],
        [Skill.Woodcutting] = ["Good stump", "Counts the rings", "Whispers 'timber'", "Trees volunteer", "Splinters flee", "Forest takes minutes", "Axe is decorative"],
        [Skill.Crafting] = ["Matching buttons", "Invisible mending", "Pattern of own", "Cows are flattered", "Fashion week", "Copied abroad", "Too good to wear"],
        [Skill.Cooking] = ["No smoke today", "Garnish", "Sends it back", "Own tiny spoon", "Critics weep", "Smells next door", "Soup of legend"],
        [Skill.Runecraft] = ["Chalk everywhere", "Glows on purpose", "Alphabet, extended", "Scenic rune", "Prints money, nearly", "Stones take notes", "Wrote the font"],
        [Skill.Fishing] = ["Hums to worms", "Own bucket", "This big, honestly", "River knows you", "Fish write home", "Tide waits", "Sea returns calls"],
        [Skill.Firemaking] = ["One match", "No matches", "Smoke signals, fluent", "Insurance declined", "Warm personality", "Candle of doom", "Sun takes notes"],
        [Skill.Fletching] = ["Counts fingers: ten", "Curly shavings", "Whittles in sleep", "Feather accountant", "Arrow with opinions", "Perfectly pointless", "Straighter than rulers"],
        [Skill.Herblore] = ["Labels things now", "Stopped tasting", "Started again", "Fizz under control", "Grandma's rival", "Sample B missing", "Banned in nine sports"],
        [Skill.Farming] = ["Own wheelbarrow", "Names worms", "Marrow won't fit", "Rain asks first", "Soil sommelier", "Scarecrow salutes", "Outstanding"],
        [Skill.Hunter] = ["Upwind, on purpose", "Bush with boots", "Borrowed antlers", "Reads tracks aloud", "Prey leaves notes", "Hides from self", "Part of nature"],
        [Skill.Construction] = ["Left over: one screw", "Doors that shut", "Nearly square", "Fourth wall, sturdy", "Shelf holds books", "Listed, somehow", "Cathedral by Tuesday"],
    };
    static readonly Dictionary<Skill, (int Level, string Name)[]> s_named = s_of.ToDictionary(x => x.Key, x => (x.Value.Names.Length == s_all.Length ? s_all : s_between).Zip(x.Value.Names).Concat(s_long.Zip(s_late[x.Key])).OrderBy(n => n.First).ToArray());
    static int Named(Skill s, int level) => Array.FindIndex(s_named[s], n => n.Level == level);
    /// <summary>The name of what comes with this level, or nothing.</summary>
    public static string? Milestone(Skill s, int level) { int i = Named(s, level); return i < 0 ? null : s_named[s][i].Name; }

    static readonly Dictionary<(Skill, Gift), float[]> s_at = Make();
    static Dictionary<(Skill, Gift), float[]> Make()
    {
        var all = new Dictionary<(Skill, Gift), float[]>();
        foreach (var (s, (numbers, _)) in s_of) for (int i = 0; i < numbers.Length; i++)
        {
            var at = new float[Levels.Most + 1]; int steps = 0, bumps = 0; int n = numbers.Length;
            for (int l = 0; l <= Levels.Most; l++)
            {
                if (l >= 2 && l % n == i) steps++;
                if (Named(s, l) is >= 0 and var m && m % n == i) bumps++;
                at[l] = numbers[i].From + numbers[i].Each * steps + numbers[i].Bump * bumps;
            }
            all[(s, numbers[i].Gift)] = at;
        }
        return all;
    }
    /// <summary>One number at one level; 0 when this skill has no such gift.</summary>
    public static float At(Skill s, Gift g, int level) => s_at.TryGetValue((s, g), out var at) ? at[Math.Clamp(level, 1, Levels.Most)] : 0;

    /// <summary>What can be made, worn, met or built from this level on.</summary>
    static List<string> Things(Skill s, int level)
    {
        List<string> all = [];
        foreach (var j in Jobs.List) if (j.Skill == s && j.Level == level && !j.Id.StartsWith("reap") && !j.Id.StartsWith("build")) all.Add(s switch { Skill.Farming => "Grow " + j.Name.ToLowerInvariant(), Skill.Hunter => "Hunt: " + j.Name.ToLowerInvariant(), _ => j.Name });
        // some gear is made a little before it is worn
        for (int k = 0; k < 8 && s is (Skill.Crafting or Skill.Fletching or Skill.Runecraft); k++)
        {
            var g = new Gear(s == Skill.Fletching ? Slot.Weapon : Slot.Body, k, s == Skill.Runecraft ? Style.Magic : Style.Ranged);
            if (Jobs.Makes(g) == level) all.Add(s == Skill.Runecraft ? $"Make {Tiers.All[k].Cloth.ToLowerInvariant()} staff and robes{Behind(k)}" : $"Make {Tiers.All[k].Hide.ToLowerInvariant()} {(s == Skill.Fletching ? "bow" : "armour")}{Behind(k)}");
        }
        int t = Array.FindIndex(Tiers.All, x => x.Level == level); if (t < 0) return all;
        var m = Tiers.All[t]; void Wear(string what) => all.Add(what + Behind(t));
        static string Behind(int tier) => Tiers.Seals(tier) is > 0 and var n ? $" ({n} seal{(n > 1 ? "s" : "")})" : "";
        switch (s)
        {
            case Skill.Attack: Wear(m.Metal + " sword"); break;
            case Skill.Ranged: Wear(m.Hide + " bow"); break;
            case Skill.Magic: Wear(m.Cloth + " staff"); break;
            case Skill.Defence: Wear($"{m.Metal} armour, {m.Hide.ToLowerInvariant()}, {m.Cloth.ToLowerInvariant()} robes"); break;
            case Skill.Agility: Wear(m.Bike + " bike parts"); break;
            case Skill.Smithing: Wear($"Make {m.Metal.ToLowerInvariant()} gear"); break;
            case Skill.Construction:
                all.Add("Build with " + Items.Of("load" + t).Name.ToLowerInvariant());
                int grades = Home.Rooms.Sum(r => Enumerable.Range(1, r.Grades).Count(g => Home.Cost(r.Id, g).Level == level)); if (grades > 0) all.Add($"Home: {grades} new thing{(grades > 1 ? "s" : "")} to build");
                break;
        }
        return all;
    }

    /// <summary>Everything this level brings, the biggest first. Never empty.</summary>
    public static IReadOnlyList<string> At(Skill s, int level)
    {
        if (level is < 2 or > Levels.Most) return [];
        var all = Things(s, level); string? name = Milestone(s, level);
        if (level == Levels.Most) all.Insert(0, s + " cape");
        foreach (var n in s_of[s].Numbers)
        {
            float was = At(s, n.Gift, level - 1), now = At(s, n.Gift, level); if (was == now) continue;
            bool named = name != null && Named(s, level) % s_of[s].Numbers.Length == Array.IndexOf(s_of[s].Numbers, n);
            if (named) all.Insert(0, $"{name}: {n.Line(now)}"); else all.Add(n.Line(now));
        }
        if (Perks.Of(s, level) is { } perk) all.Insert(0, $"{perk.Name}: {perk.Says}");
        return all;
    }

    /// <summary>The next big thing: a material, gear or a milestone. Level 0 when there is nothing left to learn.</summary>
    public static (int Level, string Text) Next(Hero h, Skill s)
    {
        for (int l = h[s] + 1; l <= Levels.Most; l++) if (l == Levels.Most || Perks.Of(s, l) != null || Milestone(s, l) != null || Things(s, l).Count > 0) return (l, At(s, l)[0]);
        return (0, "");
    }

    /// <summary>Every number that this skill moves, now and a level on.</summary>
    public static List<(string Name, string Now, string Next)> Numbers(Hero h, Skill s)
    {
        int l = h[s], next = Math.Min(l + 1, Levels.Most);
        List<(string, string, string)> all = [];
        void Row(string name, Func<int, string> of) => all.Add((name, of(l), of(next)));
        static string N(double v, string f) => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
        Row("Points a minute at its best", x => N(Levels.Pays(Tiers.All[Tiers.For(x)].Level, x), "#,0"));
        switch (s)
        {
            case Skill.Attack or Skill.Strength: Row("Adds to power with a sword", x => N(x / 2.0, "0.0")); break;
            case Skill.Ranged or Skill.Magic: Row(s == Skill.Ranged ? "Adds to power with a bow" : "Adds to power with a staff", x => N(x, "0")); break;
            case Skill.Defence: Row("Adds to defence", x => N(x, "0")); break;
            case Skill.Prayer: Row("Adds to defence", x => N(x * Hero.Prayed, "0.00")); break;
            case Skill.Hitpoints: Row("Health", x => N(Fight.Hp(x), "0.0")); break;
            case Skill.Firemaking: Row("Health from warm legs", x => N(Hero.Warms(x), "0.00%")); break;
        }
        foreach (var n in s_of[s].Numbers) Row(n.Name, x => n.Write(At(s, n.Gift, x)));
        Row("Hours of it for its pet, about", x => N(Pets.Hours(x), "0.0"));
        return all;
    }
}
