using Rider.Rules;

namespace Rider.Game;

/// <summary>Something good to do right now, for the first page and the windows that offer the same: one press, and the rider is on the way to it.</summary>
/// <param name="Line">What it is or gives, and roughly how long it takes; one plain line of at most 48 letters.</param>
/// <param name="Icon">A picture of Content/look/osrs.</param>
public sealed record Quick(string Name, string Line, string Icon, Action Go);

/// <summary>The two doors of the first page. Behind both lies the same world; who only rides is left in peace by it.</summary>
public sealed partial class Play
{
    /// <summary>Only riding: no quests, no offers, nobody who starts anything.</summary>
    public bool JustRiding { get; private set; }
    /// <summary>Off for a ride, at once.</summary>
    public void JustRide() { JustRiding = true; if (Routes.Now == RouteRide.Stage.None && Wish == null) Do(Quiet()); }
    /// <summary>Into the game with all it has.</summary>
    public void Adventure() => JustRiding = false;

    /// <summary>What there is to ride today, the best first.</summary>
    public Quick[] QuickRides()
    {
        List<Quick> all = [];
        if (Routes.Book.Waits is { } w && Routes.All.FirstOrDefault(r => r.Id == w.Route) is { } left) all.Add(new(left.Name, $"Go on at {w.Share * 100:0}%", "map_route", () => Routes.Begin(left, true)));
        if (Routes.Today is { } today) all.Add(One(today, "Today's route"));
        foreach (var r in Routes.All.Where(r => Routes.Open(r) && r.Of == null && r != Routes.Today).Take(3)) all.Add(One(r, "Route"));
        return [.. all.Take(3)];
        Quick One(Route r, string kind) => new(r.Name, $"{kind}, {Routes.Lay(r).Length / 1000:0.0} km", "map_route", () => Routes.Begin(r));
    }
    /// <summary>What there is to do besides, the best first.</summary>
    public Quick[] QuickDeeds()
    {
        List<Quick> all = [];
        if (Game.Journal.Running.Select(r => r.Item1).FirstOrDefault() is { } on) all.Add(new(on.Name, "Go on with this quest", "map_quest", () => { if (Goal is { } g) Do(g); }));
        else if (Game.Journal.Offers.FirstOrDefault() is { } fresh && Roads.Spots.FirstOrDefault(s => s.Kind == "talk" && s.What == fresh.Giver) is { } who) all.Add(new(fresh.Name, "A new quest", "map_quest", () => Do(who)));
        foreach (string what in new[] { "mine", "chop", "fish" }) if (Roads.Spots.Where(s => s.What == what && Offered(s) != null).MinBy(s => System.Numerics.Vector3.Distance(s.At, Riding.At)) is { } at) all.Add(new(at.Say, "Skill", $"map_{(what == "chop" ? "wood" : what)}", () => Do(at)));
        return [.. all.Take(3)];
    }
    Spot Quiet() => Roads.Spots.Where(s => s.Kind == "place").DefaultIfEmpty(Roads.Spots[0]).MaxBy(s => System.Numerics.Vector3.Distance(s.At, Riding.At))!;
}
