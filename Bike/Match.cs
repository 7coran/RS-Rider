using Rider.Bike.Signals;

namespace Rider.Bike;

/// <summary>
/// The hill that makes an effort the natural one. A trainer that tells the speed of its wheel lets us see which gear the chain is in; from that follows how steep it has to
/// feel for wanted legs (a cadence) to give a wanted effort. The rider still does it: push harder and there is more, ease and there is less. What a trainer brakes differently from
/// our sums, for it knows another weight for instance, is learnt while riding.
/// </summary>
public sealed class Match
{
    float off, told, steady;
    /// <summary>The cadence these legs like, for work that doesn't care.</summary>
    public float Usual { get; private set; } = 82;
    /// <summary>-1: this can't be had in this gear, an easier one is needed. 1: a harder one.</summary>
    public int Shift { get; private set; }

    static float Force(float slope, float speed, float mass) => mass * RideModel.Gravity * (slope + Machine.Rolling) + .5f * Machine.Wind * speed * speed;

    public void Learn(float dt, float watts, float cadence, float speed, float slope, float mass)
    {
        if (cadence < 40 || speed < 1.5f || watts < 25) { steady = 0; return; }
        Usual += (Math.Clamp(cadence, 60, 100) - Usual) * Math.Min(1, dt / 45);
        // the brake follows an order a second or two late, and what it tells is smoothed on top
        steady = MathF.Abs(slope - told) > .002f ? 0 : steady + dt; if (steady == 0) told = slope;
        if (steady < 2.5f) return;
        off += (Math.Clamp((watts / speed - Force(slope, speed, mass)) / (mass * RideModel.Gravity), -.04f, .04f) - off) * Math.Min(1, dt / 5);
    }

    /// <param name="gear">Turns of the wheel for one of the cranks.</param>
    public float Slope(float watts, float cadence, float gear, float wheel, float mass, float steepest)
    {
        float speed = Math.Clamp(cadence > 0 ? cadence : Usual, 45, 115) / 60 * gear * wheel;
        float s = (watts / speed - Force(0, speed, mass)) / (mass * RideModel.Gravity) - off;
        Shift = s < -.05f ? -1 : s > steepest + .01f ? 1 : 0;
        return Math.Clamp(s, -.05f, steepest);
    }
    public void Rest() => Shift = 0;
}

/// <summary>Hears a derailleur without any wire: the wheel suddenly turns another number of times for one of the cranks.</summary>
public sealed class Levers
{
    float level, was, still;
    /// <summary>1 when the chain has gone to a harder gear, -1 to an easier one, once each time.</summary>
    public int Step(float dt, float ratio, bool turning)
    {
        if (!turning || ratio <= 0) { still = 0; return 0; }
        // it has to stay where it went: legs that give way for a moment change nothing for as long as the chain pulls
        if (was == 0 || MathF.Abs(ratio / was - 1) > .012f) { was = ratio; still = 0; return 0; }
        still += dt; if (still < .9f) return 0;
        if (level == 0) { level = ratio; return 0; }
        float by = ratio / level; if (MathF.Abs(by - 1) < .05f) { level += (ratio - level) * Math.Min(1, dt / 10); return 0; }
        level = ratio; return by > 1 ? 1 : -1;
    }
}
