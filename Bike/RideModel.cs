namespace Rider.Bike;

/// <summary>Speed from power. The same input always gives the same speed: no clock and no chance, so rules may replay it.</summary>
public static class RideModel
{
    public const float Gravity = 9.80665f, Air = 1.2f, DrivetrainShare = .97f;
    /// <summary>Drag area of a rider on the hoods, in square metres.</summary>
    public const float DragArea = .34f;
    /// <summary>The share of the wind somebody right in front takes away.</summary>
    public const float FullDraft = .33f;
    public const float Fastest = 28;
    const float Slice = 1 / 60f;

    /// <summary>Rolling resistance. Off the road is clearly slower but never a crawl.</summary>
    public static float Rolling(Surface s) => s switch
    {
        Surface.Paved => .0045f, Surface.Cobbles => .0085f, Surface.Wood => .006f, Surface.Dirt => .010f, Surface.Grass => .016f,
        Surface.Gravel => .012f, Surface.Sand => .030f, Surface.Mud => .035f, Surface.Snow => .025f, _ => .0045f,
    };

    /// <param name="speed">Metres a second now.</param>
    /// <param name="mass">Rider and bike and what they carry, in kilograms.</param>
    /// <param name="brake">0 to 1.</param>
    /// <returns>Metres a second after <paramref name="dt"/> seconds; never below 0, the bike does not roll backwards.</returns>
    public static float Step(float speed, float dt, float watts, float mass, in BikeAsk road, float brake = 0)
    {
        speed = float.IsFinite(speed) ? Math.Clamp(speed, 0, Fastest) : 0;
        if (!(dt > 0)) return speed;
        dt = Math.Min(dt, 1); // a hitch must not throw the rider down the road
        watts = float.IsFinite(watts) ? Math.Clamp(watts, 0, 2500) : 0;
        mass = RiderProfile.Safe(mass, 30, 500, 84);
        var slope = Clean(road.Slope + road.ExtraSlope, -.35f, .35f);
        var along = 1 / MathF.Sqrt(1 + slope * slope);
        var hill = mass * Gravity * slope * along;
        var roll = mass * Gravity * along * Rolling(road.Surface);
        var drag = .5f * Air * DragArea * (1 - FullDraft * Clean(road.Draft, 0, 1));
        var stop = Clean(brake, 0, 1) * mass * 5;
        for (var left = dt; left > 1e-6f; left -= Slice)
        {
            var h = Math.Min(left, Slice);
            // below walking pace power would mean endless force, so the push is held at what legs can do
            var push = watts * DrivetrainShare / Math.Max(speed, 1.2f);
            var against = roll + drag * speed * speed + stop;
            var force = push - hill;
            if (speed <= 0 && force <= against) return 0; // standing: friction holds, and nobody rolls backwards
            speed = Math.Clamp(speed + (force - against) / (mass * 1.02f) * h, 0, Fastest);
        }
        return speed;
    }

    /// <summary>The speed this power ends up at on this road.</summary>
    public static float Settled(float watts, float mass, in BikeAsk road)
    {
        float v = 5;
        for (var i = 0; i < 600; i++) v = Step(v, 1, watts, mass, road);
        return v;
    }

    internal static float Clean(float v, float lo, float hi) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : 0;
}
