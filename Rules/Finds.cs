namespace Rider.Rules;

/// <summary>What turns up while doing something else. Kept in the bag until it is opened (<see cref="Adventure.Open(string)"/>).</summary>
/// <param name="Look">What only this can hold, once in <see cref="Finds.LookIn"/>.</param>
public sealed record Find(string Id, string Name, Skill Skill, string Look, string Says);

public static class Finds
{
    public const int LookIn = 20;
    public static readonly Find[] List =
    [
        new("find_geode", "Geode", Skill.Mining, "bell_geode", "It rattles. Rocks shouldn't."),
        new("find_nest", "Bird's nest", Skill.Woodcutting, "hat_nest", "Nobody home. Now or ever."),
        new("find_box", "Dripping box", Skill.Fishing, "flag_sock", "Somebody sank this for a reason."),
        new("find_purse", "Somebody's purse", Skill.Thieving, "hat_fez", "They'd want you to have it. Probably."),
        new("find_pannier", "Lost pannier", Skill.Agility, "bell_glove", "It fell off a cyclist faster than you."),
        new("find_lunch", "Stolen lunch", Skill.Hunter, "hat_ears", "The fox stole it first."),
        new("find_jar", "Buried jar", Skill.Farming, "flag_scarecrow", "Pickles, or an heirloom. Or both."),
        new("find_parcel", "Somebody else's parcel", Skill.Smithing, "cape_parcel", "You signed for it. Morally it's yours."),
    ];
    static readonly Dictionary<string, Find> s_by = List.ToDictionary(f => f.Id);
    public static Find Of(string id) => s_by[id];
    /// <summary>Whoever makes things gets parcels, everybody else has their own.</summary>
    public static Find Of(Skill s) => List.FirstOrDefault(f => f.Skill == s) ?? s_by["find_parcel"];

    /// <summary>What is in it for somebody of this tier: some coins, one or two useful things, now and then a look.</summary>
    public static List<(string Item, int Count)> Inside(string id, int tier, Func<float> roll)
    {
        string n = tier.ToString(); int worth = Items.Of("ore" + n).Value;
        // gems, rings and other people's teeth: nobody here can use them, so they are told in coins
        List<(string, int)> got = [("coins", (int)(worth * (id is "find_geode" or "find_purse" ? 2.5f + 4 * roll() : 1 + 2 * roll())))];
        (string, int)[] some = id switch
        {
            "find_geode" => [("ore" + n, 4), ("bar" + n, 2), ("rune" + n, 20), ("essence", 15)],
            "find_nest" => [("seed" + n, 2), ("seed" + n, 1), ("feather", 25), ("log" + n, 4)],
            "find_box" => [("dish" + n, 4), ("fish" + n, 6), ("rune" + n, 20), ("arrow" + n, 40)],
            "find_purse" => [("seed" + n, 1), ("pie" + n, 2), ("potion" + n, 1), ("rune" + n, 15)],
            "find_pannier" => [("potion" + n, 1), ("dish" + n, 3), ("seed" + n, 1), ("arrow" + n, 30)],
            "find_lunch" => [("pie" + n, 3), ("raw" + n, 4), ("feather", 20), ("seed" + n, 1)],
            "find_jar" => [("herb" + n, 2), ("seed" + n, 2), ("pie" + n, 3), ("essence", 15)],
            _ => [("herb" + n, 2), ("hide" + n, 3), ("log" + n, 4), ("seed" + n, 1), ("rune" + n, 20)],
        };
        got.Add(some[(int)(roll() * some.Length) % some.Length]);
        if (roll() < 0.35f) got.Add(some[(int)(roll() * some.Length) % some.Length]);
        if (roll() < 1f / LookIn) got.Add((Of(id).Look, 1));
        return got;
    }
}

/// <param name="Of">A skill's name or a boss's id.</param>
public sealed record Pet(string Id, string Name, string Of);

/// <summary>One for every skill and every boss. They do nothing, very well.</summary>
public static class Pets
{
    static readonly string[] s_skill =
    [
        "Kettlebell with eyes", "Pigeon, returned to sender", "Rabbit that saw the hat", "Tortoise, unbothered", "Leech with a plan", "Church mouse, lapsed", "Something in a jar", "Squirrel with a stopwatch", "Magpie, out on bail",
        "A rock. Just a rock", "Anvil on wheels", "Beaver with opinions", "Spider, freelance", "Lobster that got away", "Small floating eye", "Goose", "Fish in a helmet", "Moth with a problem", "Hedgehog, armed", "Snail on something",
        "Worm in management", "Fox who knows", "Woodlouse, landlord",
    ];
    static readonly string[] s_boss = ["Toll Collector's piggy bank", "Reginald junior, also undrafted", "Barry's smaller Barry", "Museum cat, do not touch", "The Landlady's mould", "Bruin's therapist, a bee", "The fourth triplet", "A light breeze"];
    public static readonly Pet[] List = [.. Enum.GetValues<Skill>().Select(s => new Pet(Id(s), s_skill[(int)s], s.ToString())), .. Enumerable.Range(1, 8).Select(b => new Pet("pet_gate" + b, s_boss[b - 1], "gate" + b))];
    public static string Id(Skill s) => "pet_" + s.ToString().ToLowerInvariant();

    /// <summary>Hours of a skill that its pet takes on average, luck aside. After so many without it, it is three times as likely.</summary>
    public static double Hours(double level) => 45 - 0.3 * level;
    /// <summary>The same for a boss, in times beaten.</summary>
    public static int Kills(int slayer) => 40 - slayer / 5;
}
