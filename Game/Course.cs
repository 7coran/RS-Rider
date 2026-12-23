using System.Numerics;

namespace Rider.Game;

/// <summary>
/// The line somebody really rides through a map of straight pieces and corners: every point of it is the mean of the road a few metres behind and ahead, so that place, heading and the
/// bend itself all change without a jerk, and corners are cut the way one cuts them. Straight roads stay exactly where they are.
/// It never lags behind the road and doesn't depend on how many frames there are; only a road chosen at the last moment, or turning round, is caught up with over some tenths of a second.
/// </summary>
sealed class Course(Roads roads)
{
    /// <summary>One road, and which way it is ridden.</summary>
    public readonly record struct Piece(int Road, bool Forward);
    readonly Piece[] _behind = new Piece[4]; int _known; Piece _on; bool _begun;
    Vector3 _at, _off, _offPace; float _turned, _turnedPace, _side, _sidePace, _reach = 3, _lean, _leanPace; double _heading;

    public Vector3 At { get; private set; }
    public float Yaw { get; private set; }
    /// <summary>How sharply it bends to the right, in radians a metre.</summary>
    public float Bend { get; private set; }
    /// <summary>Radians to the right, as much as a rider at this speed needs to stay up in this bend.</summary>
    public float Lean => _lean;
    /// <summary>Nobody leans further than this, however fast they come round a corner of the old town.</summary>
    const float Most = 0.44f; const int Samples = 40;

    /// <summary>Somewhere else at once: nothing glides from where it was.</summary>
    public void Forget() => _begun = false;

    /// <param name="next">The road after this one.</param>
    /// <param name="along">Metres from where this road is entered.</param>
    /// <param name="across">Metres to the right of the middle.</param>
    public void Step(Piece on, Piece next, float along, float across, float metres, float dt)
    {
        float pace = dt > 1e-5f ? metres / dt : 0;
        if (_begun && on != _on)
        {
            if (on.Road == _on.Road) { _known = 0; _turned += MathF.PI; _side = -_side; _sidePace = -_sidePace; }       // turned round in the road
            else { for (int i = _behind.Length - 1; i > 0; i--) _behind[i] = _behind[i - 1]; _behind[0] = _on; _known = Math.Min(_known + 1, _behind.Length); }
        }
        _on = on; if (!_begun) (_known, _off, _offPace, _turned, _turnedPace, _side, _sidePace, _lean, _leanPace, _reach) = (0, default, default, 0, 0, across, 0, 0, 0, Reach(pace));
        // the faster, the further ahead one begins to turn in
        _reach += (Reach(pace) - _reach) * (1 - MathF.Exp(-dt * 1.5f));
        var (at, way, _) = Mean(on, next, along, _reach); double heading = Math.Atan2(way.X, way.Z);
        if (_begun)
        {
            // a jump of the road under the wheels is ridden out, not jumped
            var jump = _at + new Vector3((float)Math.Sin(_heading), 0, (float)Math.Cos(_heading)) * metres - at; float far = jump.Length(), swing = (float)Math.IEEERemainder(_heading - heading, Math.Tau);
            if (far > 6 + metres) { _begun = false; Step(on, next, along, across, metres, dt); return; }
            if (far > 0.15f + metres * 0.5f) _off += jump;
            if (MathF.Abs(swing) > 0.12f + metres && MathF.Abs(swing) < 3) _turned += swing;
        }
        (_at, _heading, _begun) = (at, heading, true);
        Settle(ref _off.X, ref _offPace.X, 0, 0.22f, dt); Settle(ref _off.Y, ref _offPace.Y, 0, 0.22f, dt); Settle(ref _off.Z, ref _offPace.Z, 0, 0.22f, dt); Settle(ref _turned, ref _turnedPace, 0, 0.28f, dt);
        float before = _sidePace; Settle(ref _side, ref _sidePace, across, 0.22f, dt);
        // the bike points where it goes, also while it crosses the road
        float drift = pace > 0.5f ? MathF.Atan2(_sidePace, MathF.Max(pace, 2)) : 0;
        var right = new Vector3((float)Math.Cos(heading), 0, -(float)Math.Sin(heading)); At = at + right * _side + _off; Yaw = (float)heading + _turned + drift;
        // one leans a moment before the bend, and into every push to the side
        var (_, _, bends) = Mean(on, next, along + pace * 0.18f, _reach); Bend = Mean(on, next, along, _reach).Bend;
        float push = pace * pace * bends + (dt > 1e-5f ? (_sidePace - before) / dt : 0), lean = Most * MathF.Tanh(MathF.Atan(push / 9.81f) / Most); Settle(ref _lean, ref _leanPace, lean, 0.13f, dt);
    }
    static float Reach(float pace) => Math.Clamp(1.6f + 0.55f * pace, 1.6f, 6);

    /// <summary>A weight on a spring that never swings past, the same for every length of frame.</summary>
    /// <param name="time">About how many seconds it lags.</param>
    public static void Settle(ref float now, ref float pace, float to, float time, float dt)
    {
        float w = 2 / time, x = now - to, e = MathF.Exp(-w * dt), k = (pace + w * x) * dt; pace = (pace - w * k) * e; now = to + (x + k) * e;
    }

    /// <summary>The road's place, direction and bend, meant over so many metres to both sides with weights that rise and fall like a wave.</summary>
    (Vector3 At, Vector3 Way, float Bend) Mean(Piece on, Piece next, float along, float reach)
    {
        Vector3 at = default, way = default, turns = default; float all = 0, step = 2 * reach / Samples, k = MathF.PI / reach; var mid = Where(on, next, along);
        for (int i = 0; i <= Samples; i++)
        {
            float s = -reach + i * step; var (sin, cos) = MathF.SinCos(k * s); float w = 1 + cos, end = i is 0 or Samples ? 0.5f : 1; var p = Where(on, next, along + s) - mid;
            at += p * (w * end); way += p * (k * sin * end); turns += p * (-k * k * cos * end); all += w * end;
        }
        way /= all; turns /= all; float flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
        return (mid + at / all, flat > 1e-4f ? way / flat : Vector3.UnitZ, (way.Z * turns.X - way.X * turns.Z) / MathF.Max(flat * flat * flat, 0.05f));
    }
    Vector3 Where(Piece on, Piece next, float along)
    {
        for (int i = 0; along < 0; i++) { if (i >= _known) return On(on, 0, along, i); along += roads.All[_behind[i].Road].Length; if (along >= 0) return At_(_behind[i], along); }
        float length = roads.All[on.Road].Length; if (along <= length) return At_(on, along);
        along -= length; float more = roads.All[next.Road].Length; if (along <= more) return At_(next, along);
        var (end, ahead) = roads.All[next.Road].Where(next.Forward ? more : 0); return end + (next.Forward ? ahead : -ahead) * (along - more);
    }
    /// <summary>Behind everything that is known: straight back.</summary>
    Vector3 On(Piece on, float _, float over, int known) { var p = known == 0 ? on : _behind[known - 1]; var r = roads.All[p.Road]; var (at, ahead) = r.Where(p.Forward ? 0 : r.Length); return at + (p.Forward ? ahead : -ahead) * over; }
    Vector3 At_(Piece p, float along) { var r = roads.All[p.Road]; return r.Where(p.Forward ? along : r.Length - along).At; }
}
