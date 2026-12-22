namespace Rider.Rules;

/// <param name="Says">What it is, for whoever stands in the empty plot.</param>
public sealed record Room(string Id, string Name, int Grades, string Says);
/// <param name="Level">Construction needed.</param>
/// <param name="Tier">Kind of planks and bars.</param>
public readonly record struct Cost(int Level, int Tier, int Loads, int Bars, int Coins, int Seals);

/// <summary>A house of one's own: the place where logs, bars and coins end up. Every grade of every room does something, and says what.</summary>
public static class Home
{
    public static readonly Room[] Rooms =
    [
        new("hearth", "Hearth", 8, "Sit down first. Ride later, better."),
        new("shed", "Bike shed", 6, "The only room anybody will be shown."),
        new("kitchen", "Kitchen", 6, "Where lunches are packed and regretted."),
        new("garden", "Garden", 6, "Mud, with a plan."),
        new("workshop", "Workshop", 8, "Every tool twice. One is always lost."),
        new("chapel", "Chapel", 5, "Seats two and a grudge."),
        new("vault", "Vault", 6, "The Exchange is nicer to people with a door this thick."),
        new("trophies", "Trophy hall", 8, "Heads on walls. Yours to follow, some say."),
    ];
    public static Room Of(string id) => Array.Find(Rooms, r => r.Id == id) ?? throw new ArgumentException("no such room: " + id);
    static readonly int[] s_coins = [150, 600, 2_500, 10_000, 40_000, 180_000, 700_000, 1_000_000];
    static int Tier(Room r, int grade) => (int)MathF.Round((grade - 1) * 7f / (r.Grades - 1));

    /// <summary>What this grade asks for, before any discount.</summary>
    public static Cost Cost(string room, int grade)
    {
        var r = Of(room); if (grade < 1 || grade > r.Grades) throw new ArgumentException($"{room} has no grade {grade}");
        int t = Tier(r, grade);
        // the hall is for heads: each step wants the next boss
        return new(Tiers.All[t].Level, t, 3 + t, 1 + t / 2, s_coins[t], room == "trophies" ? grade : 0);
    }

    // what each does, in numbers: the rules read them here and so does the text
    public const float Rested = 0.15f;
    public static float RestMinutes(int grade) => grade * 3;
    public static float Kilos(int grade) => grade * 0.5f;
    public static int Bites(int grade) => grade;
    public static int Beds(int grade) => Math.Min(grade, 3);
    public static float Soil(int grade) => Math.Max(0, grade - 3) * 0.1f;
    public static float Tools(int grade) => grade * 0.01f;
    public static float Pews(int grade) => grade * 0.04f;
    public static float Credit(int grade) => grade * 0.2f;
    public static float Heads(int grade) => grade * 0.02f;

    public static string Does(string room, int grade) => grade < 1 ? "Nothing yet" : FormattableString.Invariant(room switch
    {
        "hearth" => $"First {RestMinutes(grade):0} minutes of a ride teach {Rested:0%} more",
        "shed" => $"Bags hold {Kilos(grade):0.0} kg more",
        "kitchen" => $"Pack {Bites(grade)} more meals for the road",
        "garden" => grade <= 3 ? (FormattableString)$"{Beds(grade)} patches at home" : $"{Beds(grade)} patches at home, crops {Soil(grade):0%} faster",
        "workshop" => $"{Tools(grade):0%} more often nothing is used up",
        "chapel" => $"Bones and prayers teach {Pews(grade):0%} more",
        "vault" => $"The Exchange sells you {Credit(grade):0%} more",
        "trophies" => $"Everything rare is {Heads(grade):0%} likelier",
        _ => throw new ArgumentException("no such room: " + room),
    });
}
