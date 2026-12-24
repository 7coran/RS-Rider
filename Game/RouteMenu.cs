using Rider.Bike;

namespace Rider.Game;

/// <summary>The list of routes: left and right go through it, OK rides, Back closes. Leaning on the bars does the same as pressing, and the bike holds its road meanwhile.</summary>
public sealed class RouteMenu(RouteRide routes, Play play)
{
    public bool Shown { get; private set; }
    public int At { get; private set; } public readonly List<Route> List = [];
    bool _leant; readonly Dictionary<string, (Pay Pay, float Easy, float Silver, float Gold)> _told = []; Mover _for;

    /// <summary>What OK does with the route in the middle.</summary>
    public string Does => List[At] is var r && routes.Now != RouteRide.Stage.None && r.Is(routes.Track!.Route) ? "Stop here, it waits for you" : !routes.Open(r) ? routes.Shut(r) : routes.Book.Left(r.Id) is { } w ? $"Go on at {w.Share * 100:0}%" : "Ride it";

    public void Open()
    {
        if (routes.All.Count + routes.Outings.Count == 0) return;
        List.Clear(); List.AddRange(routes.Outings); List.AddRange(routes.All.Where(r => r.Of == null || routes.Finishes(r.Of) > 0));
        string? want = routes.Now != RouteRide.Stage.None ? routes.Track!.Route.Id : routes.Book.Waits?.Route ?? routes.Ready?.Id ?? routes.Today?.Id;
        At = Math.Max(0, List.FindIndex(r => r.Id == want)); Shown = true; _leant = true;
        if (_for != routes.Legs) { _for = routes.Legs; _told.Clear(); }
    }
    /// <summary>Opens it at one route.</summary>
    public void Find(Route r) { Open(); int at = List.IndexOf(r); if (at >= 0) At = at; }
    public void Close() => Shown = false;
    /// <returns>Whether the button was meant for the list.</returns>
    public bool Press(Press p)
    {
        if (!Shown) return false;
        switch (p)
        {
            case Bike.Press.Left: Turn(-1); break;
            case Bike.Press.Right: Turn(1); break;
            case Bike.Press.Back or Bike.Press.Map: Close(); break;
            case Bike.Press.Ok:
                var r = List[At];
                if (routes.Now != RouteRide.Stage.None && r.Is(routes.Track!.Route)) { routes.Leave(); Close(); }
                else if (r.Minutes > 0) { play.SetOut(r); Close(); } else if (routes.Begin(r, routes.Book.Waits?.Route == r.Id)) Close();
                break;
        }
        return true;
    }
    public void Lean(float steer) { if (!Shown) return; if (_leant) { if (MathF.Abs(steer) < 0.25f) _leant = false; } else if (MathF.Abs(steer) > 0.6f) { _leant = true; Turn(Math.Sign(steer)); } }
    void Turn(int by) => At = (At + by + List.Count) % List.Count;

    /// <summary>What a route asks of this rider and gives them, worked out when it is first looked at.</summary>
    public (Pay Pay, float Easy, float Silver, float Gold) Told(Route r)
    {
        if (_told.TryGetValue(r.Id, out var t)) return t;
        return _told[r.Id] = routes.Tell(r);
    }
}
