using Rider.Bike.Signals;

namespace Rider.Bike;

/// <summary>What the guard knows about the rider's legs at this moment.</summary>
public struct Legs
{
    public bool Signal;
    public float Watts, Cadence, Heart;
    /// <summary>Seconds since they last pedalled.</summary>
    public float Still;
}

/// <summary>
/// Stands between the game and the trainer. Whatever the game asks, the pedals change slowly, stay within the rider's own limits, and go light when the rider stops,
/// the signal is gone or the game falls silent. Nothing reaches a trainer without passing here.
/// </summary>
public sealed class Guard
{
    public const float SlopeUp = .015f, SlopeDown = .05f, SilentAfter = 2;
    const float LowCadence = 45, GoodCadence = 62;
    float slope, watts, ceiling = 1, bogged, easy, hot, lost, usual;
    bool heartHigh, empty, holding;
    double last = double.NaN;

    /// <summary>Joules left above one-hour power, as a share.</summary>
    public float Reserve { get; private set; } = 1;
    public Easing Easing { get; private set; }

    public Order Step(double now, in BikeAsk ask, double askedAt, bool stopped, in Legs legs, RiderProfile rider, in Reach reach)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(now - last, 0, .5); last = now;
        var ftp = rider.FtpInUse;
        Tire(legs, rider, ftp, dt);
        Pulse(legs, rider, dt);

        Easing = stopped ? Easing.RiderStopped : now - askedAt > SilentAfter ? Easing.GameSilent : ask.Ease ? Easing.GameAsked : !legs.Signal ? Easing.NoSignal : Easing.None;
        if (Easing != Easing.None) return Release(dt);

        if (ask.FixedEffort > 0 && float.IsFinite(ask.FixedEffort) && reach.Power)
        {
            if (legs.Still > .8f) { Easing = Easing.NotRiding; return Release(dt); }
            if (!holding)
            {
                // the pedals have to be turning before anything pushes back, and it starts from what the legs already do
                if (legs.Cadence is > 0 and < LowCadence) { Easing = Easing.LegsBogged; return Release(dt); }
                holding = true; watts = Math.Clamp(legs.Watts, .3f * ftp, .7f * ftp); bogged = easy = 0; usual = legs.Cadence;
            }
            // a fixed power gets heavier the slower the legs turn, until they stop dead; let go before that
            // slow by itself, or much slower than these legs were turning a moment ago
            var slow = legs.Cadence > 0 && (legs.Cadence < LowCadence || legs.Cadence < usual * .75f);
            if (!slow || legs.Cadence > usual) usual += (legs.Cadence - usual) * Math.Min(1, dt / 4);
            // nearly stopped: let go completely, and come back with less if they were ground down to it. A trainer that never tells cadence shows 0 all the time and is left out
            if (legs.Cadence < 28 && usual > 40) { if (bogged > .7f) ceiling = Math.Min(ceiling, .6f); Easing = Easing.LegsBogged; return Release(dt); }
            bogged = slow ? bogged + dt : 0; easy = legs.Cadence > GoodCadence || legs.Cadence <= 0 ? easy + dt : 0;
            if (bogged > .7f) ceiling = Math.Max(.3f, ceiling - .5f * dt);
            else if (easy > 2) ceiling = Math.Min(1, ceiling + .02f * dt);
            // in a test the share means little, since the one-hour power is what is being looked for; the limit in watts still holds
            var most = Math.Min(ask.Test ? float.MaxValue : Math.Min(rider.MostEffort, 3) * ftp, Math.Min(rider.MostWatts, reach.MostWatts));
            var want = Math.Min(ask.FixedEffort * ftp, most) * ceiling;
            if (ceiling < .98f && ask.FixedEffort * ftp > most * ceiling) Easing = Easing.LegsBogged;
            if (empty && !ask.Test && want > .75f * ftp) { want = .75f * ftp; Easing = Easing.LegsEmpty; }
            if (heartHigh) { want = Math.Min(want, .45f * ftp); Easing = Easing.HeartHigh; }
            want = Math.Max(want, Math.Min(reach.LeastWatts, 50));
            var losing = legs.Cadence > 0 && legs.Cadence < usual * .9f; // no more on top while the legs are giving way
            watts = Toward(watts, want, losing ? 0 : .25f * ftp * dt, .8f * ftp * dt);
            slope = 0;
            return new(true, watts, 0);
        }

        holding = false; watts = 0; ceiling = 1;
        var whole = RideModel.Clean(ask.Slope + ask.ExtraSlope, -.35f, .35f);
        // downhill at half: a trainer cannot push the pedals, it only gets so light that legs spin out
        var felt = ask.Exact ? whole : whole * Math.Clamp(rider.HillFeel, 0, 1) * (whole < 0 ? .5f : 1);
        // sand and mud drag at the wheel; the draft and the wind are left to the speed, trainers reckon with their own
        felt += (RideModel.Rolling(ask.Surface) - RideModel.Rolling(Surface.Paved)) * .6f * Math.Clamp(rider.GroundFeel, 0, 1);
        felt = Math.Clamp(felt, -.05f, Math.Clamp(rider.SteepestFelt, 0, .2f));
        if (legs.Still > 3 && felt > 0) { felt = 0; Easing = Easing.NotRiding; } // so starting again on a hill is easy
        if (heartHigh && felt > 0) { felt = 0; Easing = Easing.HeartHigh; }
        slope = Toward(slope, felt, SlopeUp * Math.Clamp(rider.HillPace, .3f, 2) * dt, SlopeDown * dt);
        return new(false, 0, slope);
    }

    Order Release(float dt) { holding = false; watts = 0; slope = slope > 0 ? Math.Max(0, slope - .1f * dt) : 0; return new(false, 0, slope); }

    static float Toward(float v, float to, float up, float down) => to > v ? Math.Min(to, v + up) : Math.Max(to, v - down);

    /// <summary>Above one-hour power the reserve drains by what is above; below it fills again, slower the fuller it is.</summary>
    void Tire(in Legs legs, RiderProfile rider, float ftp, float dt)
    {
        var over = legs.Signal ? legs.Watts - ftp : -ftp;
        Reserve += over > 0 ? -over * dt / rider.ReserveJoules : (1 - Reserve) * -over * dt / rider.ReserveJoules;
        Reserve = Math.Clamp(Reserve, 0, 1);
        empty = Reserve < .04f || empty && Reserve < .3f;
    }

    void Pulse(in Legs legs, RiderProfile rider, float dt)
    {
        if (!(rider.HeartLimit > 0)) { heartHigh = false; hot = 0; return; }
        // losing the strap does not slow a heart: what was too high stays so for two minutes
        if (legs.Heart <= 0) { hot = 0; if (heartHigh && (lost += dt) > 120) heartHigh = false; return; }
        lost = 0;
        hot = legs.Heart > rider.HeartLimit ? hot + dt : 0; // a few beats of a bad reading are not a racing heart
        if (hot > 5) heartHigh = true; else if (legs.Heart < rider.HeartLimit * .92f) heartHigh = false;
    }
}
