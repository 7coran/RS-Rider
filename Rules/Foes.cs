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
}

/// <param name="Level">Gear and skill of this level meet it as equals.</param>
/// <param name="Seconds">How long it stands up to an equal riding at an hour's best.</param>
/// <param name="Bite">Share of an equal's health that its small hits take while it stands.</param>
/// <param name="Every">Seconds between big blows.</param>
/// <param name="Seal">Number of the seal it leaves, from 1; 0 is no gate boss.</param>
/// <param name="Needs">Seals needed before it can be fought at all.</param>
public sealed record Foe(string Id, string Name, int Level, float Seconds, float Bite, float Every, Blow[] Blows, Style Weak = Style.Melee, int Seal = 0, int Needs = 0, string Says = "")
{
    public float Health => Fight.Dps(Fight.Par(Level)) * Seconds;
    public bool Boss => Seal > 0;
}

public static class Foes
{
    static readonly Blow[] Easy = [Blow.Ease], Mixed = [Blow.Ease, Blow.SweepLeft, Blow.SweepRight], All = [Blow.Ease, Blow.Break, Blow.SweepLeft, Blow.SweepRight];
    /// <summary>Who lives where stands in Places. Names of models are mapped in Content/names.json, never here.</summary>
    public static readonly Foe[] List =
    [
        new("rat", "Giant rat", 1, 25, 0.10f, 14, Easy),
        new("goblin", "Goblin", 3, 30, 0.15f, 13, Easy, Style.Magic),
        new("thug", "Mugger", 7, 38, 0.2f, 13, Easy),
        new("guard", "Varrock guard", 12, 45, 0.25f, 13, Mixed, Style.Magic),
        new("dark_wizard", "Dark wizard", 16, 45, 0.28f, 12, Mixed, Style.Ranged),
        new("gate1", "The Toll Troll", 14, 180, 0.7f, 14, Mixed, Style.Magic, 1, 0, "Exact change only."),
        new("skeleton", "Skeleton", 22, 50, 0.3f, 13, Mixed),
        new("zombie", "Zombie", 26, 60, 0.3f, 14, All, Style.Magic),
        new("gate2", "Sir Reginald the Undrafted", 27, 210, 0.75f, 13, Mixed, Style.Melee, 2, 1, "On your left. ON YOUR LEFT."),
        new("bear", "Grizzly bear", 30, 55, 0.32f, 13, All, Style.Ranged),
        new("hill_giant", "Hill giant", 34, 60, 0.33f, 14, All, Style.Ranged),
        new("ice_warrior", "Ice warrior", 38, 60, 0.35f, 13, Mixed, Style.Magic),
        new("gate3", "Barrelchest Barry", 38, 240, 0.8f, 13, All, Style.Ranged, 3, 2, "Do you even lift?"),
        new("green_dragon", "Green dragon", 46, 75, 0.4f, 13, All, Style.Ranged),
        new("chaos_druid", "Chaos druid", 43, 60, 0.36f, 12, Mixed, Style.Melee),
        new("gate4", "The Archaeologist", 49, 270, 0.85f, 12, All, Style.Ranged, 4, 3, "This belongs in MY shed."),
        new("lesser_demon", "Lesser demon", 53, 75, 0.4f, 13, All, Style.Magic),
        new("revenant", "Revenant", 58, 70, 0.42f, 12, All, Style.Magic),
        new("gate5", "Scorpia's Landlady", 60, 300, 0.9f, 12, All, Style.Ranged, 5, 4, "You're not getting that deposit back."),
        new("greater_demon", "Greater demon", 65, 80, 0.42f, 12, All, Style.Magic),
        new("black_dragon", "Black dragon", 70, 90, 0.45f, 12, All, Style.Ranged),
        new("gate6", "Callisto, Off His Meds", 74, 330, 0.95f, 12, All, Style.Melee, 6, 5, "RAWR. Sorry. Reflex."),
        new("lava_dragon", "Lava dragon", 79, 95, 0.45f, 12, All, Style.Ranged),
        new("gate7", "The Triplets", 84, 380, 1.0f, 11, All, Style.Ranged, 7, 6, "Mum says it's OUR turn on the lava."),
        new("chaos", "The Chaos Elemental", 92, 440, 1.05f, 11, All, Style.Magic, 8, 7, "I used to be a cloud."),
    ];
    static readonly Dictionary<string, Foe> s_by = List.ToDictionary(f => f.Id);
    public static Foe Of(string id) => s_by[id];
    public static bool Knows(string id) => s_by.ContainsKey(id);
}
