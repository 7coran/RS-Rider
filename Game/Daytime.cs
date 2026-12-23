namespace Rider.Game;

/// <summary>Which hour it is, the same for whoever draws it and whoever makes it sound.</summary>
static class Daytime
{
    /// <summary>On a route its own hours pass, everywhere else the clock.</summary>
    public static Hour Now(Play p) => p.Routes.Now == RouteRide.Stage.None ? Clock(p.Time) : p.Routes.Track!.Route.HourAt(p.Routes.Metres / p.Routes.Track.Length);
    /// <summary>Whether it rains: on a route when its lap has it, in free riding for four minutes now and then, never at the same hour twice in a row.</summary>
    public static bool Rains(Play p) => p.Routes.Now == RouteRide.Stage.None ? (p.Time / 60 % 53) is > 16 and < 20 : p.Routes.Track!.Now(p.Routes.Metres).What == Luck.Rain;
    /// <summary>The hour when nobody rides a route: forty minutes make a day, most of it bright.</summary>
    static Hour Clock(double seconds) => (seconds / 60 % 40) switch { < 22 => Hour.Day, < 27 => Hour.Dusk, < 35 => Hour.Night, _ => Hour.Dawn };
}
