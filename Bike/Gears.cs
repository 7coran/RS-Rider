using Rider.Bike.Signals;

namespace Rider.Bike;

/// <summary>
/// Gears for a bike that has only one, or whose rider would rather not shift the real ones. The trainer is told another slope, worked out so that the pedals feel
/// the way they would in the chosen gear. Works with every trainer that follows slopes. Off by default: a bike with a derailleur has its own.
/// </summary>
public sealed class Gears
{
    /// <summary>Turns of the wheel for one of the cranks: 24 even steps of about 9%, from a mountain bike's lightest to a racer's hardest.</summary>
    static readonly float[] Ratios = [.. Enumerable.Range(0, 24).Select(i => .75f * MathF.Pow(5.5f / .75f, i / 23f))];
    public static int Count => Ratios.Length;

    public bool On { get; set; }
    public int Gear { get; private set; } = 12;
    /// <summary>The gear the chain really is in, measured from wheel and cranks.</summary>
    public float Real { get; private set; }
    public float Ratio => Ratios[Gear - 1];

    public void Shift(int by) => Gear = Math.Clamp(Gear + by, 1, Count);

    public void Measure(float cadence, float wheelSpeed, float wheel)
    {
        if (cadence < 40 || wheelSpeed < 1) return;
        var r = wheelSpeed / wheel / (cadence / 60);
        if (r is < .5f or > 7) return;
        Real = Real == 0 || MathF.Abs(r / Real - 1) > .25f ? r : Real + (r - Real) * .05f;
    }

    /// <summary>The slope to tell the trainer so that <paramref name="slope"/> feels as it would in the chosen gear.</summary>
    public float Slope(float slope, float cadence, float mass, float wheel, in Reach reach)
    {
        if (!On || Real <= 0) return slope;
        var turns = Math.Clamp(cadence, 30, 130) / 60;
        const float drag = .5f * Machine.Wind;
        float chosen = turns * Ratio * wheel, real = turns * Real * wheel, weight = mass * RideModel.Gravity;
        var force = weight * (slope + Machine.Rolling) + drag * chosen * chosen;
        var s = (force * Ratio / Real - drag * real * real) / weight - Machine.Rolling;
        return Math.Clamp(s, Math.Max(-.1f, reach.LeastSlope), Math.Min(.15f, reach.MostSlope));
    }
}

/// <summary>Power for a bike that has no power meter. Good enough to play and to compare with oneself, never with others.</summary>
public static class Guess
{
    /// <summary>An ordinary fluid trainer: the faster its roller turns, the harder it brakes.</summary>
    public static float FromWheel(float speed) => speed <= .3f ? 0 : Math.Min(11.7f * speed + .2145f * speed * speed * speed, 900);
    /// <summary>Only cadence is known: as if riding that trainer in this gear.</summary>
    public static float FromCadence(float cadence, float ratio, float wheel) => cadence < 15 ? 0 : FromWheel(cadence / 60 * ratio * wheel);
}
