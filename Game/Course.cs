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
    readonly record struct Map(Piece On, Piece Next, Piece Back1, Piece Back2, Piece Back3, int Known);
    Map _map; bool _begun; float _along;
    Vector3 _off, _offPace; float _turned, _turnedPace, _side, _sidePace, _reach = 3, _lean, _leanPace, _spun, _spunPace, _leans, _leansPace, _drift, _driftPace, _yaw; double _heading;

    public Vector3 At { get; private set; }
    public float Yaw { get; private set; }
    /// <summary>How sharply it bends to the right, in radians a metre.</summary>
    public float Bend { get; private set; }
    /// <summary>Radians to the right, as much as a rider at this speed needs to stay up in this bend.</summary>
    public float Lean => _lean + _leans;
    /// <summary>0 to 1: the bike is being turned round on the spot, to the side of the sign.</summary>
    public float Rounds;
    /// <summary>Nobody leans further than this, however fast they come round a corner of the old town. And no bike turns quicker than so many radians a second.</summary>
    const float Most = 0.44f, Quickest = 3.2f; const int Samples = 40;

    /// <summary>Somewhere else at once: nothing glides from where it was.</summary>
    public void Forget() => _begun = false;

    /// <param name="next">The road after this one.</param>
    /// <param name="along">Metres from where this road is entered.</param>
    /// <param name="across">Metres to the right of the middle.</param>
    /// <param name="hand">-1 to 1, what the rider asks for: the bike answers with a little lean before anything else happens.</param>
    public void Step(Piece on, Piece next, float along, float across, float hand, float metres, float dt)
    {
        float pace = dt > 1e-5f ? metres / dt : 0; Map was = _map, map = was with { On = on, Next = next }; float before = along;
        if (!_begun) map = new(on, next, on, on, on, 0);
        else if (on != was.On)
        {
            if (on.Road == was.On.Road && on != was.Next)
            {
                // turned round in the road: what was ahead is behind now, and the bike goes on turning the way it began to
                map = new(on, next, new(was.Next.Road, !was.Next.Forward), on, on, 1); before = roads.All[on.Road].Length - along; float half = _spun < 0 ? -MathF.PI : MathF.PI, by = _spun - half; _turned += by; _yaw += by; _turnedPace += _spunPace; (_spun, _spunPace, Rounds) = (0, 0, 0);
            }
            else { map = new(on, next, was.On, was.Back1, was.Back2, Math.Min(was.Known + 1, 3)); before = _along + metres; }
        }
        if (!_begun) (_off, _offPace, _turned, _turnedPace, _side, _sidePace, _lean, _leanPace, _leans, _leansPace, _spun, _spunPace, _drift, _driftPace, _reach) = (default, default, 0, 0, across, 0, 0, 0, 0, 0, 0, 0, 0, 0, Reach(pace));
        // the faster, the further ahead one begins to turn in
        _reach += (Reach(pace) - _reach) * (1 - MathF.Exp(-dt * 1.5f));
        var here = Mean(map, along, _reach); double heading = Math.Atan2(here.Way.X, here.Way.Z);
        if (_begun && map != was)
        {
            // another road was chosen than the one it was already turning into, or the one after the next comes into sight: the line on the new map isn't quite the old one, and the bike goes over from one to the other
            var old = Mean(was, before, _reach); float turn = on.Road == was.On.Road && on != was.On && on != was.Next ? -1 : 1, apart = Vector3.Distance(old.At, here.At); if (apart > 12) { _begun = false; Step(on, next, along, across, hand, metres, dt); return; }
            _off += old.At - here.At; _offPace += (old.Way * turn - here.Way) * pace; var way = old.Way * turn; float off = (float)Math.IEEERemainder(Math.Atan2(way.X, way.Z) - heading, Math.Tau); _turned += off; _yaw += off; _turnedPace += Math.Clamp((old.Bend - here.Bend) * pace, -Quickest, Quickest); _heading += (turn < 0 ? Math.PI : 0) - off;
        }
        // whoever comes over with a lot of way has more to ride out
        float time = 0.24f + 0.03f * MathF.Min(12, _offPace.Length()); Settle(ref _off.X, ref _offPace.X, 0, time, dt); Settle(ref _off.Y, ref _offPace.Y, 0, 0.24f, dt); Settle(ref _off.Z, ref _offPace.Z, 0, time, dt);
        float r = MathF.Abs(Rounds); Settle(ref _spun, ref _spunPace, MathF.PI * 0.9f * MathF.Sign(Rounds) * r * r * (3 - 2 * r), 0.12f, dt); float had = _sidePace; Settle(ref _side, ref _sidePace, across, 0.22f, dt);
        // in a corner back into where one came from the line all but stands still while it goes round in a moment: the bike takes its time for that
        float line = _begun ? (float)Math.IEEERemainder(heading - _heading, Math.Tau) : 0, may = Quickest * dt, goes = Math.Clamp(line, -may, may); _turned -= line - goes; if (!_begun) _yaw = 0; else _yaw -= line - goes;
        Settle(ref _turned, ref _turnedPace, 0, 0.26f + 0.24f * MathF.Min(MathF.Abs(_turned), 3), dt);
        if (dt > 1e-5f && MathF.Abs(goes + _turned - _yaw) > may) { float all = MathF.CopySign(may, goes + _turned - _yaw); _turned = _yaw + all - goes; _turnedPace = (all - goes) / dt; }
        (_heading, _yaw, _map, _along, _begun) = (heading, _turned, map, along, true);
        // the bike points where it goes, also while it crosses the road
        Settle(ref _drift, ref _driftPace, pace > 0.5f ? MathF.Atan2(_sidePace, MathF.Max(pace, 2)) : 0, 0.14f, dt);
        float points = (float)heading + _turned + _spun; At = here.At + new Vector3(MathF.Cos(points), 0, -MathF.Sin(points)) * _side + _off; Yaw = points + _drift; Bend = here.Bend;
        // one leans a moment before the bend, and into every push to the side
        float bends = Mean(map, along + pace * 0.24f, _reach).Bend, push = pace * pace * bends + (dt > 1e-5f ? (_sidePace - had) / dt : 0); Settle(ref _lean, ref _leanPace, Most * MathF.Tanh(MathF.Atan(push / 9.81f) / Most), 0.18f, dt);
        Settle(ref _leans, ref _leansPace, hand * 0.09f * MathF.Min(1, pace / 3), 0.09f, dt);
    }
    static float Reach(float pace) => Math.Clamp(1.6f + 0.55f * pace, 1.6f, 6);

    /// <summary>A weight on a spring that never swings past, the same for every length of frame.</summary>
    /// <param name="time">About how many seconds it lags.</param>
    public static void Settle(ref float now, ref float pace, float to, float time, float dt)
    {
        float w = 2 / time, x = now - to, e = MathF.Exp(-w * dt), k = (pace + w * x) * dt; pace = (pace - w * k) * e; now = to + (x + k) * e;
    }

    /// <summary>The road's place, how that moves for every metre (less than one in a corner), and its bend, meant over so many metres to both sides with weights that rise and fall like a wave.</summary>
    (Vector3 At, Vector3 Way, float Bend) Mean(in Map map, float along, float reach)
    {
        Vector3 at = default, way = default, turns = default; float all = 0, step = 2 * reach / Samples, k = MathF.PI / reach; var mid = Where(map, along);
        for (int i = 0; i <= Samples; i++)
        {
            float s = -reach + i * step; var (sin, cos) = MathF.SinCos(k * s); float w = 1 + cos, end = i is 0 or Samples ? 0.5f : 1; var p = Where(map, along + s) - mid;
            at += p * (w * end); way += p * (k * sin * end); turns += p * (-k * k * cos * end); all += w * end;
        }
        way /= all; turns /= all; float flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
        return (mid + at / all, way, (way.Z * turns.X - way.X * turns.Z) / MathF.Max(flat * flat * flat, 0.05f));
    }
    Vector3 Where(in Map map, float along)
    {
        if (along < 0)
        {
            var p = map.On; for (int i = 0; i < map.Known; i++) { p = i == 0 ? map.Back1 : i == 1 ? map.Back2 : map.Back3; along += roads.All[p.Road].Length; if (along >= 0) return On(p, along); }
            // behind everything that is known: straight back
            var (start, from) = roads.All[p.Road].Where(p.Forward ? 0 : roads.All[p.Road].Length); return start + (p.Forward ? from : -from) * along;
        }
        float length = roads.All[map.On.Road].Length; if (along <= length) return On(map.On, along);
        along -= length; float more = roads.All[map.Next.Road].Length; if (along <= more) return On(map.Next, along);
        var (end, ahead) = roads.All[map.Next.Road].Where(map.Next.Forward ? more : 0); return end + (map.Next.Forward ? ahead : -ahead) * (along - more);
    }
    Vector3 On(Piece p, float along) { var r = roads.All[p.Road]; return r.Where(p.Forward ? along : r.Length - along).At; }
}
