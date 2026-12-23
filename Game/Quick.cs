using Rider.Rules;

namespace Rider.Game;

/// <summary>Something good to do right now, for the first page and the windows that offer the same: one press, and the rider is on the way to it.</summary>
/// <param name="Line">What it is or gives, and roughly how long it takes; one plain line of at most 48 letters.</param>
/// <param name="Icon">A picture of Content/look/osrs.</param>
public sealed record Quick(string Name, string Line, string Icon, Action Go);

/// <summary>What the door "Adventure" offers. The other door is in JustRide.cs.</summary>
public sealed partial class Play
{
    /// <summary>What there is to do besides, the best first.</summary>
    public Quick[] QuickDeeds()
    {
        List<Quick> all = [];
        if (Game.Journal.Running.Select(r => r.Item1).FirstOrDefault() is { } on) all.Add(new(on.Name, "Go on with this quest", "map_quest", () => { if (Goal is { } g) Do(g); }));
        else if (Game.Journal.Offers.FirstOrDefault() is { } fresh && Roads.Spots.FirstOrDefault(s => s.Kind == "talk" && s.What == fresh.Giver) is { } who) all.Add(new(fresh.Name, "A new quest", "map_quest", () => Do(who)));
        foreach (string what in new[] { "mine", "chop", "fish" }) if (Roads.Spots.Where(s => s.What == what && Offered(s) != null).MinBy(s => System.Numerics.Vector3.Distance(s.At, Riding.At)) is { } at) all.Add(new(at.Say, "Skill", $"map_{(what == "chop" ? "wood" : what)}", () => Do(at)));
        return [.. all.Take(3)];
    }
}
