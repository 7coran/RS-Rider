namespace Rider.Game;

/// <summary>Which hour it is, the same for whoever draws it and whoever makes it sound.</summary>
static class Daytime
{
    /// <summary>On a route its own hours pass, everywhere else the clock.</summary>
    public static Hour Now(Play p) => p.Routes.Now == RouteRide.Stage.None ? Clock(p.Time) : p.Routes.Track!.Route.HourAt(p.Routes.Metres / p.Routes.Track.Length);
    /// <summary>On a route: whether this lap has rain. The weather everywhere else: <see cref="Sky"/>.</summary>
    public static bool? Rains(Play p) => p.Routes.Now == RouteRide.Stage.None ? null : p.Routes.Track!.Now(p.Routes.Metres).What == Luck.Rain;
    /// <summary>The hour when nobody rides a route: an hour makes a day, most of it bright (coran, 23 December).</summary>
    static Hour Clock(double seconds) => (seconds / 60 % 60) switch { < 33 => Hour.Day, < 40.5 => Hour.Dusk, < 52.5 => Hour.Night, _ => Hour.Dawn };
}
