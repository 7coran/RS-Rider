namespace Rider.Rules;

/// <summary>How a foe's big blow is met. Each is something legs or hands do.</summary>
public enum Blow : byte
{
    /// <summary>Stop pushing as it lands, and it goes over your head. This is the rest in the interval.</summary>
    Ease,
    /// <summary>It has hold of the back wheel: push hard for a few seconds to tear loose.</summary>
    Break,
    /// <summary>It covers one side of the road: steer to the other.</summary>
    SweepLeft, SweepRight,
    /// <summary>The bosses' own, and those of superior foes. Hold one power, neither more nor less.</summary>
    Brace,
    /// <summary>It leans on the bike: big gear, slow and strong.</summary>
    Grind,
    /// <summary>It rides beside you: outspin it.</summary>
    Spin,
    /// <summary>It blows in your face for a good while: into it, all the way through.</summary>
    Gust,
}

/// <param name="Level">Gear and skill of this level meet it as equals.</param>
/// <param name="Seconds">How long it stands up to an equal riding at an hour's best.</param>
/// <param name="Bite">Share of an equal's health that its small hits take while it stands.</param>
/// <param name="Every">Seconds between big blows.</param>
/// <param name="Seal">Number of the seal it leaves, from 1; 0 is no gate boss.</param>
/// <param name="Needs">Seals needed before it can be fought at all.</param>
/// <param name="Own">The blow it is known for: a boss below half its health uses it every other time.</param>
/// <param name="Cry">What it says with it.</param>
public sealed record Foe(string Id, string Name, int Level, float Seconds, float Bite, float Every, Blow[] Blows, Style Weak = Style.Melee, int Seal = 0, int Needs = 0, string Says = "", Blow? Own = null, string Cry = "")
{
    /// <summary>The much tougher kind that turns up now and then on Hard and Elite.</summary>
    public bool Superior { get; init; }
    public float Health => Fight.Dps(Fight.Par(Level)) * Seconds;
    public bool Boss => Seal > 0;
    /// <summary>The combat level to show over its head: a rider with the same number is about its equal.</summary>
    public int Combat => 1 + (int)(Level * 1.15f);
}

public static class Foes
{
    static readonly Blow[] Easy = [Blow.Ease], Mixed = [Blow.Ease, Blow.SweepLeft, Blow.SweepRight], All = [Blow.Ease, Blow.Break, Blow.SweepLeft, Blow.SweepRight];
    /// <summary>Who lives where stands in Places. Names of models are mapped in Content/names.json, never here.</summary>
    public static readonly Foe[] List =
    [
        new("rat", "Giant rat", 1, 25, 0.10f, 14, Easy),
        new("imp", "Imp", 3, 30, 0.15f, 13, Easy, Style.Magic),
        new("thug", "Mugger", 7, 38, 0.2f, 13, Easy),
        new("guard", "City guard", 12, 45, 0.25f, 13, Mixed, Style.Magic),
        new("dark_wizard", "Dark wizard", 16, 45, 0.28f, 12, Mixed, Style.Ranged),
        new("gate1", "The Toll Collector", 14, 180, 0.7f, 14, [.. Mixed, Blow.Brace], Style.Magic, 1, 0, "Exact change only.", Blow.Brace, "Exact. Change. ONLY."),
        new("skeleton", "Skeleton", 22, 50, 0.3f, 13, Mixed),
        new("barbarian", "Barbarian", 26, 60, 0.3f, 14, All, Style.Magic),
        new("gate2", "Sir Reginald the Undrafted", 27, 210, 0.75f, 13, [.. Mixed, Blow.Spin], Style.Melee, 2, 1, "On your left. ON YOUR LEFT.", Blow.Spin, "Try to keep up, peasant!"),
        new("bear", "Grizzly bear", 30, 55, 0.32f, 13, All, Style.Ranged),
        new("unicorn", "Unicorn", 34, 60, 0.33f, 14, All, Style.Ranged),
        new("zombie", "Zombie", 38, 60, 0.35f, 13, Mixed, Style.Magic),
        new("gate3", "Barrelchest Barry", 38, 240, 0.8f, 13, [.. All, Blow.Grind], Style.Ranged, 3, 2, "Do you even lift?", Blow.Grind, "SPOT ME!"),
        new("ghost", "Ghost", 43, 60, 0.36f, 12, Mixed, Style.Magic),
        new("black_knight", "Black knight", 46, 75, 0.4f, 13, All, Style.Ranged),
        new("gate4", "The Curator", 49, 270, 0.85f, 12, [.. All, Blow.Brace], Style.Ranged, 4, 3, "You break it, you ARE it.", Blow.Brace, "Nobody. Touch. Anything."),
        new("moss_giant", "Moss giant", 51, 72, 0.4f, 13, All, Style.Magic),
        new("black_unicorn", "Black unicorn", 53, 75, 0.4f, 13, All, Style.Magic),
        new("ice_giant", "Ice giant", 55, 72, 0.41f, 13, All, Style.Melee),
        new("hill_giant", "Hill giant", 58, 70, 0.42f, 12, All, Style.Magic),
        new("gate5", "The Landlady", 61, 300, 0.9f, 12, [.. All, Blow.Grind, Blow.Gust], Style.Ranged, 5, 4, "You're not getting that deposit back.", Blow.Grind, "Rent is due. With interest."),
        new("lesser_demon", "Lesser demon", 62, 78, 0.42f, 12, All, Style.Ranged),
        new("dark_mage", "Mage of the pit", 65, 80, 0.42f, 12, All, Style.Ranged),
        new("ankou", "Ankou", 68, 78, 0.44f, 12, Mixed, Style.Melee),
        new("champion", "Skeleton champion", 70, 90, 0.45f, 12, All, Style.Melee),
        new("green_dragon", "Green dragon", 72, 95, 0.45f, 13, All, Style.Ranged),
        new("gate6", "Bruin, Off His Meds", 74, 330, 0.95f, 12, [.. All, Blow.Spin, Blow.Grind], Style.Melee, 6, 5, "RAWR. Sorry. Reflex.", Blow.Spin, "Run. I don't want to, but I'll like it."),
        new("foreman", "Giant foreman", 76, 95, 0.45f, 12, All, Style.Ranged),
        new("hellhound", "Hellhound", 79, 85, 0.46f, 11, All, Style.Melee),
        new("gate7", "The Triplets", 82, 440, 1.62f, 11, [.. All, Blow.Spin, Blow.Grind, Blow.Brace], Style.Melee, 7, 6, "Mum says it's OUR turn on the bike.", Blow.Grind, "Everybody on the back!"),
        new("greater_demon", "Greater demon", 85, 100, 0.47f, 12, All, Style.Magic),
        new("black_dragon", "Black dragon", 90, 115, 0.48f, 12, All, Style.Ranged),
        new("gate8", "The Headwind", 93, 440, 1.2f, 11, [.. All, Blow.Brace, Blow.Gust], Style.Magic, 8, 7, "I have been in your face since the day you started.", Blow.Gust, "Go home. It is warm there."),
    ];
    /// <summary>Who turns round instead of the usual one, and what they are known for.</summary>
    static readonly Dictionary<string, (string Name, Blow Own, string Cry)> s_better = new()
    {
        ["imp"] = ("Imp in middle management", Blow.Spin, "Quick sync? QUICK SYNC!"), ["thug"] = ("Mugger with a mortgage", Blow.Grind, "Variable rate, mate!"), ["guard"] = ("Sergeant Overtime", Blow.Brace, "Hold it right there."),
        ["dark_wizard"] = ("Dark wizard (tenured)", Blow.Brace, "Have you read my paper?"), ["skeleton"] = ("Big-boned skeleton", Blow.Grind, "It's genetic!"), ["barbarian"] = ("Barbarian in therapy", Blow.Brace, "I'm setting a boundary."),
        ["bear"] = ("Bear with a podcast", Blow.Gust, "And another thing..."), ["unicorn"] = ("Unicorn, director's cut", Blow.Spin, "Neigh. With feeling."), ["zombie"] = ("Gluten-free zombie", Blow.Grind, "Is that brain organic?"),
        ["ghost"] = ("Your ex's ghost", Blow.Brace, "You always do this."), ["black_knight"] = ("Black knight, divorced", Blow.Grind, "She got the castle!"), ["black_unicorn"] = ("Black unicorn, 3 a.m.", Blow.Spin, "One more place, come on!"),
        ["hill_giant"] = ("Hill giant's mum", Blow.Gust, "WHAT did you do to my boy?"), ["dark_mage"] = ("Mage of the deeper pit", Blow.Brace, "Do not breathe. Or do."), ["champion"] = ("Skeleton world champion", Blow.Spin, "Personal best coming up!"),
        ["foreman"] = ("The regional manager", Blow.Gust, "Let's circle back. TO YOU."),
        ["moss_giant"] = ("Moss giant, artisanal", Blow.Grind, "Locally sourced!"), ["ice_giant"] = ("Ice giant on a cleanse", Blow.Gust, "Have you TRIED cold plunges?"), ["lesser_demon"] = ("Demon of minor inconvenience", Blow.Spin, "Your session has expired!"),
        ["ankou"] = ("Ankou with a gym tan", Blow.Brace, "Skin day was yesterday."), ["green_dragon"] = ("Carbon neutral dragon", Blow.Gust, "I OFFSET this!"), ["hellhound"] = ("Hellhound who was told to stay", Blow.Spin, "Who's a good boy? NOT YOU."),
        ["greater_demon"] = ("The even greater demon", Blow.Grind, "There's been a reorganisation."), ["black_dragon"] = ("Black dragon, final draft", Blow.Brace, "As per my last fire."),
    };
    public static bool HasBetter(string id) => s_better.ContainsKey(id);
    /// <summary>The superior kind of a foe: half again as long, harder, with a blow of its own, and everything it leaves is better.</summary>
    public static Foe Better(Foe f) => s_better.TryGetValue(f.Id, out var b) ? f with { Name = b.Name, Seconds = f.Seconds * 1.6f, Bite = f.Bite * 1.4f, Blows = [.. f.Blows, b.Own], Own = b.Own, Cry = b.Cry, Says = b.Cry, Superior = true } : f;
    static readonly Dictionary<string, Foe> s_by = List.ToDictionary(f => f.Id);
    public static Foe Of(string id) => s_by[id];
    public static bool Knows(string id) => s_by.ContainsKey(id);
}
