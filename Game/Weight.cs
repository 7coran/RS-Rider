using System.Numerics;
using Rider.Bike;

namespace Rider.Game;

/// <summary>
/// How speed answers the legs, the brakes and the road. What the legs are worth is worked out as ever (<see cref="Rider.Bike.RideModel"/>); a heavy bike with somebody on it follows a quarter of a second behind, so every push
/// has a beginning and an end, and nobody gets a metre more or less for it.
/// </summary>
public sealed partial class Play
{
    /// <summary>Metres a second that anybody reaches who turns the pedals, however tired and however steep.</summary>
    const float Crawl = 1.4f;
    /// <summary>Seconds that the bike follows its legs by, and the cranks what the trainer tells of them.</summary>
    const float Heavy = 0.25f;
    /// <summary>Brakes let go below this many metres a second, so that the last half metre is a soft one.</summary>
    const float Soft = 0.6f;
    /// <summary>Speed as the legs have earned it; <see cref="Speed"/> follows.</summary>
    float _earned, _gains, _spins, _brake, _brakes, _rolls, _lifted;
    /// <summary>Down to walking pace, for a counter.</summary>
    bool _slows;
    /// <summary>How fast the cranks turn, in turns a minute: what the trainer says in steps, as legs do it.</summary>
    public float Spin { get; private set; }

    /// <summary>Stands still at once, for scripts.</summary>
    public void Halt() => Speed = _earned = _gains = 0;
    /// <returns>Metres ridden in this step.</returns>
    float Moves(float dt, bool stands)
    {
        if (Company is { } with && !stands) return Along(with, dt);
        if (Rambled(dt) is { } walked) return walked;
        bool pedals = Now.Pedalling && Now.Brake < 0.1f; Glide(ref _brake, ref _brakes, Now.Brake, 0.15f, dt); if (_brake < 0.001f) _brake = 0;
        var road = Routes.Feels(Track.Under(Roads, Riding.At), Game.Fight != null ? 0.5f : 0, 0); float push = Now.Watts / Bike.Rider.FtpInUse, metres = 0, still = -1; var legs = Routes.Legs; if (ByKeys) (legs, push) = (legs with { OnFoot = true, Walks = !Runs }, pedals ? Strolls : 0);
        // other ground comes under one wheel after the other
        if (!legs.OnFoot) { _rolls += (RideModel.Rolling(road.Surface) - RideModel.Rolling(Surface.Paved) - _rolls) * (1 - MathF.Exp(-dt * MathF.Max(Speed, 1))); road = road with { Surface = Surface.Paved, ExtraSlope = road.ExtraSlope + _rolls }; }
        // the sign shows early enough to stop for it, so the first pushes carry the rider right up to the rocks
        if (stands && !Paused && Now.Pedalling && Game.Work != null && Bench is { } bench) still = ToBench(bench.At) / (Pace * Hero.Roll * Swift);
        // without legs nobody rolls away down a hill while something is read
        float hard = Paused ? 8 : stands ? 4 : ByKeys && Now.Cadence < 1 && Unmoved().Effort == 0 ? 3 : 0; if (Speed <= 1) _slows = false;
        Swift += ((legs.OnFoot && Routes.Now != RouteRide.Stage.On ? Helps(legs.Walks) : 1) - Swift) * (1 - MathF.Exp(-dt / 0.5f));
        for (float left = dt; left > 1e-6f; left -= 1 / 120f)
        {
            float h = MathF.Min(left, 1 / 120f), v = _earned;
            if (still - metres - Trails is > 0.02f and var far)
            {
                // the speed from which two metres a second squared end exactly there, falling away more gently the closer it is
                const float B = 2; float at = MathF.Sqrt(1 + 2 * B * far) - 1, want = MathF.Min(4, at);
                _earned = MathF.Max(0, v + Math.Clamp((want - v) / 0.2f - (at < 4 ? want * B / (want + 1) : 0), -5, 1.6f) * h);
            }
            else if (hard > 0 || _slows) _earned = v < 0.01f ? 0 : v - MathF.Max(hard, _slows ? 4 : 0) * v / (v + Soft) * h;
            else
            {
                _earned = legs.Step(v, h, push, road, _brake * v / (v + Soft));
                if (pedals && _earned < Crawl) _earned = MathF.Max(_earned, v + MathF.Min(2, (Crawl - v) / 0.4f) * h); else if (_earned < 0.01f) _earned = 0;
            }
            metres += Glide(ref Speed, ref _gains, _earned, Heavy, h);
        }
        if (_earned == 0 && Speed < 0.003f) Speed = _gains = 0;
        return metres * Hero.Roll * Swift;
    }
    /// <summary>How much further each metre of somebody on foot goes while nothing is timed, so that walking, jogging and the keys get about the city as fast as a bike at the same effort. 1 on a bike, and on every route and race: those keep their own times on foot.</summary>
    public float Swift { get; private set; } = 1;
    /// <summary>What an easy effort makes of a bike in town with this rider's own legs, in metres a second; a beginner's is rounded up a little.</summary>
    float Rolls1 { get { var r = Bike.Rider; if (_own != (r.FtpInUse, r.Mass)) (_own, _rolls1) = ((r.FtpInUse, r.Mass), Math.Clamp(RideModel.Settled(Strolls * r.FtpInUse, r.Mass, BikeAsk.Road(0, Surface.Cobbles)), 5.5f, 8)); return _rolls1; } }
    (float, float) _own; float _rolls1;
    float Helps(bool walks) => MathF.Max(1, Rolls1 / (Strolls * Rider.Body.RunModel.HourPace * Rider.Body.RunModel.Reach * (walks ? Rider.Body.RunModel.Walk : 1)) * (ByKeys && !walks ? 1.4f : 1));
    /// <summary>Metres that the bike still goes though its legs have earned no more.</summary>
    float Trails => Heavy * Speed + Heavy * Heavy / 4 * _gains;
    /// <summary>Metres of this world until the workbench is three metres off, or as near as the road leads; below 0 there or past it.</summary>
    float ToBench(Vector3 at)
    {
        var to = at - Riding.At; float ahead = Vector3.Dot(to, Riding.Ahead), beside = MathF.Sqrt(MathF.Max(0, to.LengthSquared() - ahead * ahead));
        return ahead - MathF.Max(MathF.Sqrt(MathF.Max(0, 9 - beside * beside)), 0.577f * beside);
    }

    /// <summary>Cranks and wheel: the first go round exactly as often as the legs did, but without the trainer's steps, the second as far as the ground goes by. On its stand the back wheel is driven by the cranks and runs on without them.</summary>
    /// <param name="gone">Metres of this world.</param>
    void Turns(float dt, float gone, bool stands)
    {
        float spin = Spin; Turned += Glide(ref spin, ref _spins, Now.Cadence, Heavy, dt) / 60 * MathF.Tau; if (Now.Cadence == 0 && spin < 1) spin = _spins = 0; Spin = spin;
        bool up = stands && Speed < 0.3f; float drives = up ? Spin * 2.6f / 60 * MathF.Tau : 0; _lifted += (drives - _lifted) * (1 - MathF.Exp(-dt / (!up ? 0.12f : drives > _lifted ? 0.3f : 1.2f)));
        Wheel += gone / 0.31f + _lifted * dt;
    }

    /// <summary><see cref="Course.Settle"/>, and how much it came to on the way: to the last bit the same for every length of frame, so nothing is lost or won by following late.</summary>
    static float Glide(ref float now, ref float pace, float to, float time, float dt)
    {
        float off = now - to, before = pace; Course.Settle(ref now, ref pace, to, time, dt);
        return to * dt + time * (off - (now - to)) + time * time / 4 * (before - pace);
    }
}
