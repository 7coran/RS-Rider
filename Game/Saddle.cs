using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// One rider and their bike from picture to picture: everything about them that takes its time. The legs' numbers come in steps, bends begin at a corner and hills at a kink;
/// here they turn into somebody who leans in, gets up, eases, breathes and puts a foot down. For the picture alone: nothing reads it back.
/// </summary>
sealed class Saddle
{
    /// <summary>What is known about somebody riding.</summary>
    /// <param name="Turned">Radians the cranks have been turned in all.</param> <param name="Effort">Of what the legs hold for an hour.</param> <param name="Speed">Metres a second as ridden, not in the small world.</param>
    /// <param name="Lean">Radians to the right.</param> <param name="Bend">Radians to the right a metre, here.</param> <param name="Aside">Radians to the right that the road some metres ahead lies.</param>
    /// <param name="Slope">Of the ground and of what is only in the legs.</param> <param name="Rough">0 smooth to 1 a dirt road.</param>
    public readonly record struct Ridden(float Turned, float Effort, float Speed, float Lean, float Bend, float Aside, float Slope, float Rough);
    /// <summary>Between the axles.</summary>
    const float Base = 0.95f;
    /// <summary>A number that glides.</summary>
    struct Glide { public float Now; float _pace; public void To(float want, float time, float dt) => Course.Settle(ref Now, ref _pace, want, time, dt); public void Set(float to) => (Now, _pace) = (to, 0); }

    bool _begun; float _turned, _turn, _goal, _coasts, _least, _rolls, _far, _wave, _breath, _still, _wants, _since; bool _rests, _up; int _side, _foot, _hold;
    Glide _spin, _effort, _steer, _lean, _look, _low, _stand, _drive, _rest, _grip, _down, _work, _front, _back, _soft, _knee;

    /// <summary>As the bike and its rider are now.</summary>
    public Bicycle.Seat Seat; /// <summary>Radians the bike leans to the right, and the cranks as they are seen.</summary>
    public float Lean { get; private set; } public float Turn => _turn;
    /// <summary>For trials: how fast the cranks go round, radians a second.</summary>
    public float Spin => _spin.Now;
    /// <summary>Somebody else, or somewhere else: nothing glides from where it was.</summary>
    public void Forget() => _begun = false;

    public void Step(in Ridden r, float dt)
    {
        dt = MathF.Min(dt, 0.1f); if (!_begun) { (_turned, _turn) = (r.Turned, r.Turned % MathF.Tau); (_still, _rests, _up, _since, _side, _hold) = (0, false, false, 99, 0, 0); _effort.Set(r.Effort); _lean.Set(r.Lean); _steer.Set(0); _spin.Set(0); _stand.Set(0); _down.Set(0); _drive.Set(0); _rest.Set(0); _low.Set(0.2f); _look.Set(0); _grip.Set(0); _soft.Set(0); }
        _begun |= dt > 0; if (dt <= 0) return;
        _effort.To(r.Effort, 0.4f, dt); _lean.To(r.Lean, 0.08f, dt); float effort = _effort.Now, lean = _lean.Now;
        Cranks(r, lean, dt); float pace = MathF.Abs(_spin.Now) * (30 / MathF.PI); bool pedals = !_rests; Rises(r, effort, pace, dt);

        // the bars follow the bend, and at walking pace they never quite rest: that is how one stays up
        _wave = (_wave + dt) % 100; float slow = Math.Clamp((4 - r.Speed) / 3, 0, 1) * MathF.Min(1, 0.35f + r.Speed) * (1 - _down.Now), sways = Wave(0.45f, 0) * 0.6f + Wave(0.79f, 1.3f) * 0.4f;
        _steer.To(Math.Clamp(MathF.Atan(Base * r.Bend), -0.6f, 0.6f), 0.14f, dt);
        // the bike goes away from the leg that pushes: hardly in the saddle, clearly on the pedals, and less where a bend already lays it over
        _drive.To(pedals ? Math.Clamp(effort, 0, 2) / 2 : 0, 0.3f, dt); float stand = _stand.Now, push = MathF.Sin(_turn - 0.25f), rock = -push * _drive.Now * (0.045f * (1 - stand) + (0.09f + 0.06f * _drive.Now) * stand) * (1 - 0.65f * Math.Clamp(MathF.Abs(lean) / 0.35f, 0, 1));
        Seat.Steer = _steer.Now + 0.075f * slow * sways + rock * 0.12f;
        // in a bend the bike lies over a little more than whoever sits on it; at rest it leans onto the foot that is down
        float still = (_foot == 0 ? 1 : -1) * 0.12f * _down.Now; Seat.Over = 0.18f * lean + rock + still - 0.012f * slow * sways; Lean = lean + Seat.Over; Seat.Ground = Lean;
        Seat.Level = Math.Clamp(0.75f * lean, -0.3f, 0.3f); _look.To(Math.Clamp(r.Aside * 0.6f, -0.6f, 0.6f), 0.3f, dt); Seat.Look = _look.Now;
        _knee.To(_rests && r.Speed > 1 ? Math.Clamp(lean * 3, -1, 1) : 0, 0.3f, dt); Seat.Knee = _knee.Now;

        // lower with speed and with effort, upright where it is easy, slow or steep
        float climbs = Math.Clamp((r.Slope - 0.02f) / 0.05f, 0, 1), fast = Math.Clamp((r.Speed - 5) / 7, 0, 1); _low.To(Math.Clamp(0.10f + (pedals ? 0.60f * Math.Clamp((effort - 0.55f) / 1.1f, 0, 1) : 0) + 0.45f * fast * fast - 0.35f * climbs, 0, 1) * Math.Clamp(r.Speed / 3, 0, 1), 0.9f, dt); Seat.Low = _low.Now;
        // hands on the tops for a slow climb, down in the drops for a sprint or a fast descent
        _hold = _up || r.Speed < 1.5f ? effort > 1.6f && r.Speed > 4 && _up ? 1 : 0 : _hold switch { 1 => _low.Now > 0.55f ? 1 : 0, -1 => climbs > 0.3f && r.Speed < 7 ? -1 : 0, _ => _low.Now > 0.72f && r.Speed > 9 ? 1 : climbs > 0.7f && r.Speed < 5.5f ? -1 : 0 };
        _grip.To(_hold, 0.28f, dt); Seat.Hold = _grip.Now;
        // out of breath within some ten seconds, and long after
        float hard = Math.Clamp((effort - 0.55f) / 0.8f, 0, 1); _work.To(hard, hard > _work.Now ? 14 : 30, dt); _breath = (_breath + dt * (0.24f + 0.46f * _work.Now) * MathF.Tau) % MathF.Tau; Seat.Breath = (0.008f + 0.026f * _work.Now) * MathF.Sin(_breath);
        _down.To(_still > 1 ? 1 : 0, _still > 1 ? 0.28f : 0.24f, dt);
        (Seat.Turn, Seat.Stand, Seat.Drive, Seat.Rest, Seat.Down, Seat.Foot) = (_turn, stand, _drive.Now, _rest.Now, _down.Now, _foot);
        float Wave(float often, float from) => MathF.Sin(MathF.Tau * MathF.Round(often * 100) / 100 * _wave + from);
    }

    /// <summary>The cranks go as fast as the legs do, and never back. Without a push they roll on to where the pedals are level, or in a bend to where the outer one is down.</summary>
    void Cranks(in Ridden r, float lean, float dt)
    {
        float rate = MathF.Max(0, r.Turned - _turned) / dt; _turned = r.Turned; float before = _spin.Now;
        // legs that are giving up are as good as still; a slow but steady turn is not
        if (_rests) _least = MathF.Min(_least, rate); bool turns = rate > 0.6f && (_rests ? rate > _least * 1.2f + 0.3f : rate > 2.2f || rate > before - 0.3f); _coasts = turns ? 0 : _coasts + dt;
        if (_coasts < 0.12f) { _rests = false; if (rate > 0.6f) _spin.To(MathF.Min(rate, 20), 0.16f, dt); }
        else
        {
            // hysteresis: a slight swerve doesn't turn the feet about
            int side = r.Speed < 2 ? 0 : MathF.Abs(lean) > 0.15f ? MathF.Sign(lean) : MathF.Abs(lean) < 0.07f || _side * lean < 0 ? 0 : _side;
            if (!_rests || side != _side)
            {
                // right down at half a turn, left down at none; level at a quarter and at three. The first of them that is far enough ahead to be reached gently
                float every = side == 0 ? MathF.PI : MathF.Tau, first = side == 0 ? MathF.PI / 2 : side > 0 ? 0 : MathF.PI, from = _turn + _spin.Now * 0.22f - 0.05f; if (!_rests) _least = rate; _rolls = MathF.Max(_spin.Now, side != 0 ? 4 : 2.4f); (_rests, _side) = (true, side); _goal = first + MathF.Ceiling((from - first) / every) * every;
            }
            _spin.To(Math.Clamp((_goal - _turn) * 4, 0, _rolls), 0.1f, dt);
        }
        if (_spin.Now < 0) _spin.Set(0); float on = (before + _spin.Now) / 2 * dt; _turn += on; if (_turn > MathF.Tau * 4) (_turn, _goal) = (_turn - MathF.Tau * 4, _goal - MathF.Tau * 4);
        _rest.To(_rests ? 1 : 0, 0.22f, dt);
        // more than a second without going anywhere: a foot comes down, the one that isn't ready to push off
        _still = _rests && r.Speed < 0.15f ? _still + dt : 0; if (_down.Now < 0.02f) _foot = MathF.Sin(_turn) > 0 ? 1 : 0;
    }

    /// <summary>Up on the pedals for a sprint or for a heavy gear on a steep hill, and not back down at the first weaker stroke. Nobody stands for a whole climb.</summary>
    void Rises(in Ridden r, float effort, float pace, float dt)
    {
        _since += dt; bool climbs = r.Slope > (_up ? 0.045f : 0.06f) && effort > (_up ? 0.85f : 1) && pace < (_up ? 74 : 66) && (_up ? _since < 14 : _since > 12), sprints = effort > (_up ? 1.25f : 1.5f), want = !_rests && r.Speed > 1 && pace > 25 && (sprints || climbs);
        _wants = want == _up ? 0 : _wants + dt;
        if (_wants > (_rests ? 0 : _up ? 0.7f : 0.15f) && (_since > 1.5f || _rests)) (_up, _wants, _since) = (want, 0, 0);
        _stand.To(_up ? 1 : 0, 0.26f, dt); if (_stand.Now < 1e-4f) _stand.Set(0);
    }

    /// <summary>How high both wheels stand on the ground there, over kerbs and steps like wheels: before a step they begin to climb, and behind it they come down again.</summary>
    /// <param name="at">On the road; where that is far from the ground, as on a bridge, the road counts.</param>
    public (float Front, float Back) Wheels(Ground land, Vector3 at, Vector3 ahead, in Ridden r, float dt)
    {
        float On(float far) { var p = at + ahead * far; float h = land.Height(p.X, p.Z); return MathF.Abs(h - at.Y) < 0.8f ? h : at.Y; }
        float Wheel(float far) { float high = On(far); for (int i = 1; i < Arc.Length; i++) high = MathF.Max(high, MathF.Max(On(far + Arc[i].X), On(far - Arc[i].X)) - Arc[i].Y); return high; }
        float early = r.Speed * Play.Pace * Soon, front = Wheel(0.55f), back = Wheel(-0.4f);
        if (MathF.Abs(front - _front.Now) + MathF.Abs(back - _back.Now) > 0.8f || !_begun) { _front.Set(front); _back.Set(back); }
        // asked for a moment ahead, so that nothing lags up a hill; and no deeper in the road than a tyre gives, unless the ground jumps from one moment to the next
        float a0 = _front.Now, b0 = _back.Now; _front.To(Wheel(0.55f + early), Soon, dt); _back.To(Wheel(early - 0.4f), Soon, dt); _front.Now = MathF.Max(_front.Now, MathF.Min(front - Gives, a0 + 1.4f * dt)); _back.Now = MathF.Max(_back.Now, MathF.Min(back - Gives, b0 + 1.4f * dt)); _far = (_far + r.Speed * Play.Pace * dt) % 23;
        // stones: millimetres, long enough that they never flicker. The wheels take them one after the other, the back sits still above them
        float much = 0.0035f * r.Rough * Math.Clamp(r.Speed / 5, 0, 1), a = Stones(_far) * much, b = Stones(_far - Base) * much; _soft.To((a + b) / 2, 0.2f, dt); Seat.Heave = (b * 0.7f + a * 0.3f - _soft.Now) * 0.8f; return (_front.Now + a, _back.Now + b);
        static float Stones(float at) => 0.6f * MathF.Sin(at * MathF.Tau * 10 / 23) + 0.4f * MathF.Sin(at * MathF.Tau * 17 / 23 + 1);
    }
    /// <summary>Seconds the wheels need to take up a slope, and metres of the tyre.</summary>
    const float Soon = 0.07f, Gives = 0.015f;
    /// <summary>Points of a rim ahead of the hub, and how much higher than the lowest they are: of a wheel three times as large, or a kerb would throw the rider up within a frame.</summary>
    static readonly Vector2[] Arc = [default, new(0.1f, 0.006f), new(0.2f, 0.022f), new(0.3f, 0.05f), new(0.4f, 0.09f), new(0.5f, 0.14f)];

    /// <summary>The bike and its rider in the world, standing where the wheels do.</summary>
    public (Vector3 At, Quaternion Tilt) Stands(Vector3 at, float front, float back) => (at with { Y = back + (front - back) * 0.42f }, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.Atan((front - back) / Base)) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Lean));
}
