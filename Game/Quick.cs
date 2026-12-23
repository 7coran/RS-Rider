using Rider.Rules;

namespace Rider.Game;

/// <summary>Something good to do right now, for the first page and the windows that offer the same: one press, and the rider is on the way to it.</summary>
/// <param name="Line">What it is or gives, and roughly how long it takes; one plain line of at most 48 letters.</param>
/// <param name="Icon">A picture of Content/look/osrs.</param>
public sealed record Quick(string Name, string Line, string Icon, Action Go)
{
    /// <summary>A little more about it, for whoever has room: what it brings, in a sentence or two.</summary>
    public string More { get; init; } = "";
    /// <summary>The stops it rides to, or none when they are chosen as it begins.</summary>
    public Stop[] Stops { get; init; } = [];
}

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
    Spot Quiet() => Roads.Spots.Where(s => s.Kind == "place").DefaultIfEmpty(Roads.Spots[0]).MaxBy(s => System.Numerics.Vector3.Distance(s.At, Riding.At))!;
}
