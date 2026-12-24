namespace Rider.Bike.Pack;

/// <summary>One set of rules by which watts become metres. Its number stands on everything ridden under it.</summary>
public sealed record Rules(int Version, string Since, string Says);

/// <summary>Somebody on a bike, as far as the air and the hill are concerned.</summary>
/// <param name="Mass">Rider and bike, kilograms.</param><param name="DragArea">Square metres, on the hoods.</param>
public readonly record struct Build(float Mass, float DragArea = RideModel.DragArea)
{
    /// <summary>A larger body meets more air, but not in step with its weight: heavy riders are quick on the flat and light ones uphill.</summary>
    public static Build Of(float rider, float bike = 9) => new(rider + bike, RideModel.DragArea * MathF.Pow(rider / 75, .55f));
}

/// <summary>What is under and around the wheels at one place.</summary>
/// <param name="Slope">Rise over run.</param><param name="Rolling">Rolling resistance, see <see cref="RideModel.Rolling"/>.</param>
/// <param name="Head">Wind in the face, metres a second; below 0 from behind.</param><param name="Side">Wind from the left, below 0 from the right.</param>
public readonly record struct Under(float Slope, float Rolling = .0045f, float Head = 0, float Side = 0);

/// <summary>
/// Speed from power for riding in company. Alone and without wind it gives to the last bit what <see cref="RideModel"/> gives, so nothing ridden alone changed with it. It has no clock and
/// no chance in it: the same watts on the same road are the same metres, on every computer. Whoever changes a number here or in <see cref="Air"/> adds a line to <see cref="History"/>.
/// </summary>
public static class Physics
{
    public static readonly Rules[] History =
    [
        new(1, "2026-12-22", "Weight, slope, rolling and air. Behind one wheel you save a third of the wind, in a group a little more."),
        new(2, "2026-12-24", "Alone: the same as before. In company the wind you save depends on who is ahead, how close and how many, by published measurements. Side wind moves the shelter over. Corners have a speed limit."),
    ];
    public static Rules Now => History[^1]; public static int Version => Now.Version;

    /// <summary>Metres a second squared sideways that a careful rider allows themselves on good dry ground: about 24 degrees of lean. Tyres would hold nearly twice that.</summary>
    public const float Corners = 4.4f;
    /// <summary>The same for the brakes, long before a wheel lifts.</summary>
    public const float Brakes = 3;
    const float Slice = 1 / 60f, Walk = 1.2f;

    /// <summary>How much of the dry road's hold is left on this ground, 0 to 1. Judged, not measured: nobody has published it for road tyres on cobbles.</summary>
    /// <param name="wet">0 to 1.</param>
    public static float Grip(Surface s, float wet) => s switch
    {
        Surface.Paved => 1, Surface.Cobbles => .85f, Surface.Wood => .8f, Surface.Dirt => .75f, Surface.Gravel => .6f, Surface.Grass => .6f, Surface.Sand => .4f, Surface.Mud => .4f, Surface.Snow => .3f, _ => 1,
    } * (1 - .35f * Math.Clamp(wet, 0, 1));
    /// <summary>Wet roads roll a little worse: water has to be pushed aside.</summary>
    public static float Rolling(Surface s, float wet) => RideModel.Rolling(s) * (1 + .15f * Math.Clamp(wet, 0, 1));

    /// <summary>Newtons against the rider at this speed.</summary>
    /// <param name="share">Of the wind that somebody alone would meet, from <see cref="Air.Share"/>.</param>
    public static float Against(float speed, in Build b, in Under u, float share)
    {
        float along = 1 / MathF.Sqrt(1 + u.Slope * u.Slope), air = speed + u.Head, all = MathF.Sqrt(air * air + u.Side * u.Side);
        return b.Mass * RideModel.Gravity * along * (u.Slope + u.Rolling) + .5f * RideModel.Air * b.DragArea * share * air * all;
    }
    /// <summary>The watts that hold this speed here; below 0 it rolls by itself.</summary>
    public static float Hold(float speed, in Build b, in Under u, float share) => Against(speed, b, u, share) * speed / RideModel.DrivetrainShare;

    /// <param name="brake">Metres a second squared taken off by the brakes.</param>
    public static float Step(float speed, float dt, float watts, in Build b, in Under u, float share, float brake = 0)
    {
        if (!(dt > 0)) return speed; dt = Math.Min(dt, 1); watts = float.IsFinite(watts) ? Math.Clamp(watts, 0, 2500) : 0; speed = float.IsFinite(speed) ? Math.Clamp(speed, 0, RideModel.Fastest) : 0;
        for (float left = dt; left > 1e-6f; left -= Slice)
        {
            float h = Math.Min(left, Slice), force = watts * RideModel.DrivetrainShare / Math.Max(speed, Walk) - Against(speed, b, u, share);
            speed = Math.Clamp(speed + (force / (b.Mass * 1.02f) - brake) * h, 0, RideModel.Fastest);
        }
        return speed;
    }
    /// <summary>The speed these watts come to on a long road like this.</summary>
    public static float Settled(float watts, in Build b, in Under u, float share)
    {
        float low = 0, high = RideModel.Fastest; for (int i = 0; i < 24; i++) { float v = (low + high) / 2; if (Hold(v, b, u, share) > watts) high = v; else low = v; }
        return low;
    }
    /// <summary>What the air saved (below 0) is worth as a slope: the only way a trainer can be told of it.</summary>
    public static float AsSlope(float speed, in Build b, in Under u, float share) => Math.Clamp((Against(speed, b, u, share) - Against(speed, b, u with { Head = 0, Side = 0 }, 1)) / (b.Mass * RideModel.Gravity), -.04f, .05f);
}
