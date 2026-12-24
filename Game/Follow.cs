using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// The eye behind the rider. It glides: everything it does hangs on springs that never swing past, the same at every number of frames. From where it looks isn't decided from one frame to the
/// next but along the road, a way of its own of a dozen metres that is known before the rider gets there (<see cref="Plan"/>): it leans over to the freer side of a street, turns into
/// a bend as slowly as the bend allows, and where a wall will come between it and the rider after all it is already closer when that happens.
/// </summary>
sealed class Follow(Play play, Ground land, bool town, Old.Wants wants)
{
    /// <summary>Where the eye can be, metres behind the rider and up, the usual one first. tools/net/roads.py picks among the same ones for every place of the road.</summary>
    public static readonly Vector2[] Eyes = [new(5.5f, 3), new(5.5f, 2.3f), new(4.2f, 2.4f), new(5.5f, 4.4f), new(3.4f, 2.9f), new(3, 2.1f)];
    /// <summary>The eye, what it looks at, which way is up for it, and how many degrees it sees from top to bottom.</summary>
    public Vector3 At { get; private set; } public Vector3 Look { get; private set; } public Vector3 Up { get; private set; } = Vector3.UnitY; public float Wide => _wide;

    const float Usual = 58, Lag = 0.16f, Turning = 0.2f, Least = 1.3f;
    bool _cut = true; float _dt; Vector3 _was, _moves, _slip, _slipPace, _mid, _midPace; Vector2 _from, _fromPace;
    float _yaw, _yawPace, _lead, _leadPace, _far, _farPace, _high, _highPace, _lift, _liftPace, _slope, _slopePace, _tip, _tipPace, _side, _sidePace, _pull, _pullPace, _round, _roundPace, _roundTo, _roll, _rollPace, _wide = Usual, _widePace, _slow, _workYaw; bool _fast, _pushes, _leapt;

    /// <summary>The next frame has it where it belongs, without a way there.</summary>
    public void Cut() => _cut = true;

    void Settle(ref float now, ref float pace, float to, float time) { if (_cut) (now, pace) = (to, 0); else Course.Settle(ref now, ref pace, to, time, _dt); }
    static Vector3 Way(float yaw) => new(MathF.Sin(yaw), 0, MathF.Cos(yaw));
    static float Between(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    // ---- whoever walks freely turns the eye by hand

    bool _free2; float _mix; Vector3 _mixAt, _mixLook, _near2, _nearPace;
    /// <summary>One frame of the eye. Between the road and walking freely it glides over instead of jumping.</summary>
    public void Step(float dt)
    {
        var p = play; bool free = p.Rambles, cut = _cut; var had = p.Riding.At;
        if (free != _free2) { _free2 = free; if (!cut) (_mix, _mixAt, _mixLook) = (1, At - had, Look - had); if (free) { if (!cut) p.EyeYaw = MathF.Atan2(Look.X - At.X, Look.Z - At.Z); else p.EyeYaw = p.Riding.Yaw; p.EyeDown = Play.Down1; } _cut = true; }
        if (free) Freely(dt); else Road(dt);
        if (_mix > 0) { _mix = MathF.Max(0, _mix - dt / 0.6f); float k = _mix * _mix * (3 - 2 * _mix); (At, Look) = (Vector3.Lerp(At, had + _mixAt, k), Vector3.Lerp(Look, had + _mixLook, k)); }
    }
    float _down = -1;
    void Freely(float dt)
    {
        var p = play; _dt = dt; var at = p.Riding.At; if (Vector3.Distance(at, _near2) > 25) _cut = true; Settle(ref _near2.X, ref _nearPace.X, at.X, 0.06f); Settle(ref _near2.Y, ref _nearPace.Y, at.Y, 0.15f); Settle(ref _near2.Z, ref _nearPace.Z, at.Z, 0.06f);
        // a foe is to be seen beside them, not behind them
        if (p.Game.Fight != null) p.EyeYaw += Between(p.EyeYaw, p.Riding.Yaw) * (1 - MathF.Exp(-dt * 3));
        float yaw = p.EyeYaw, usual = p.Game.Fight != null ? 6.2f : 5.2f;
        // under a ceiling it looks less steeply down, before it comes near
        float down = p.EyeDown, room = 0; for (float d = p.EyeDown; ; d -= 0.2f) { d = MathF.Max(d, MathF.Min(p.EyeDown, 0.05f)); float r = Clear(_near2 + Vector3.UnitY * 1.45f, Way(yaw) * -MathF.Cos(d) + Vector3.UnitY * MathF.Sin(d), new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)) * 0.3f, usual); if (r > room + 0.3f) (room, down) = (r, d); if (room > 3 || d <= 0.05f) break; }
        if (_cut || _down < 0) _down = down; else _down += (down - _down) * (1 - MathF.Exp(-dt * 7)); float c = MathF.Cos(_down), s = MathF.Sin(_down); Settle(ref _far, ref _farPace, room, room < _far ? 0.08f : 0.45f);
        var head = _near2 + Vector3.UnitY * 1.45f; var eye = head + (Way(yaw) * -c + Vector3.UnitY * s) * _far; float floor = land.Height(eye.X, eye.Z); if (floor - at.Y < 1.5f) eye.Y = MathF.Max(eye.Y, floor + 0.4f);
        (At, Look, Up) = (eye, head + Way(yaw) * (0.12f * _far), Vector3.UnitY); Settle(ref _wide, ref _widePace, Usual, 0.7f); (_slow, _begun, _cut) = (p.Speed, false, false);
    }
    void Road(float dt)
    {
        var p = play; var r = p.Riding; var g = p.Game; _dt = dt; float sway = wants.Sway, speed = p.Speed, pace = speed * Play.Pace; bool works = g.Work != null;
        // where the line of the road jumps under the wheels, the eye glides on
        var move = r.At - _was; _was = r.At; if (move.Length() > 25) _cut = true; if (_cut) (_slip, _slipPace, _moves) = (default, default, r.Ahead * pace);
        else { var jump = move - _moves * dt; _leapt = jump.Length() > (_leapt ? 0.25f : 0.03f + 60 * dt * dt); if (_leapt) _slip -= jump; else if (dt > 0) _moves = move / dt; }
        Settle(ref _slip.X, ref _slipPace.X, 0, 0.4f); Settle(ref _slip.Y, ref _slipPace.Y, 0, 0.4f); Settle(ref _slip.Z, ref _slipPace.Z, 0, 0.4f); var seen = r.At + _slip;
        // a rider who speeds up pulls away from this, one who brakes comes nearer to it
        if (_cut) _slow = speed; else _slow += (speed - _slow) * (1 - MathF.Exp(-dt * 0.9f)); float surge = (speed - _slow) * sway;
        Settle(ref _side, ref _sidePace, works ? 1 : 0, 1.1f); Settle(ref _slope, ref _slopePace, r.Slope, 0.5f); Settle(ref _tip, ref _tipPace, p.Routes.Hill, 1.1f);
        Settle(ref _pull, ref _pullPace, p.Routes is { Now: RouteRide.Stage.On, Track: { } track } && track.Cart(p.Routes.Metres) > 0 ? 1.3f : 0, 1.1f);
        float on = Known(r);
        // under branches and eaves the eye comes closer, or goes over or under them, a little before it gets there
        if (!works || _cut) { Vector2 from = default; for (int i = 0; i < 9; i++) from += _way[Behind - 1 + i].Eye; Settle(ref _from.X, ref _fromPace.X, from.X / 9, 0.5f); Settle(ref _from.Y, ref _fromPace.Y, from.Y / 9, 0.5f); }

        // the plan knows no lag, so what the spring here is late by is read further on; it only has to soften plans that changed
        float want = Planned(on + pace * Turning), off = Between(_yaw, want), most = MathF.Max(1.5f, MathF.Abs(off)); float was = _yaw, more = MathF.Min(most, MathF.Abs(_yawPace) + 8 * dt); Settle(ref _yaw, ref _yawPace, _yaw + off, Turning);
        if (!_cut && MathF.Abs(_yawPace) > more) { _yawPace = Math.Clamp(_yawPace, -more, more); _yaw = was + _yawPace * dt; }
        // into the bend, and a little towards the road that a hand has chosen, long before it is there
        float lead = Math.Clamp(Between(want, Chord(on + 4 + pace * 0.3f)) * 0.3f, -0.12f, 0.12f);
        if (r.Picked) { var road = play.Roads.All[r.Next.Road]; var there = road.Where(r.Next.Forward ? MathF.Min(6, road.Length) : MathF.Max(0, road.Length - 6)).At - r.At; if (there.X * there.X + there.Z * there.Z > 4) lead = Math.Clamp(Between(want, MathF.Atan2(there.X, there.Z)) * 0.5f, -0.2f, 0.2f); }
        Settle(ref _lead, ref _leadPace, lead, 0.35f);
        float side = Math.Clamp(_side, 0, 1); side = side * side * (3 - 2 * side); float straight = _yaw + side * Between(_yaw, Work(r));
        float usual = g.Fight != null ? 6 : g.Doing == Doing.Hunted ? 6.6f : 5.5f + sway * (Math.Clamp(_slow, 0, 13) * 0.15f - 0.8f) + _pull; usual = (usual + Math.Clamp(surge * 0.3f, -0.5f, 0.9f) + Math.Clamp(_slope, -0.12f, 0.15f) * 4) * _from.X / Eyes[0].X;
        Round(r, straight, usual, speed, works); Settle(ref _round, ref _roundPace, _roundTo, 0.7f); float heading = straight + _round; var way = Way(heading);
        // how near must it be by when, and so how near already now?
        float room = usual, now = usual; if (works || speed < 0.5f) room = now = Room(r.At, heading, usual); else (room, now) = Soon(r, on, pace, heading, usual);
        float had = _far, came = _farPace - 32 * dt; Settle(ref _far, ref _farPace, room, room > _far ? 0.6f : now < _far - 0.4f ? 0.2f : 0.3f);
        // quick, but never with a jerk
        if (!_cut && _farPace < came) (_far, _farPace) = (had + came * dt, came);
        // near to them it looks down more steeply; at speed it is lower and further, which makes the road run
        float close = Math.Clamp((usual - _far) / 3, 0, 1), high = _from.Y - sway * _from.Y / 3 * (_slow < 4 ? 0.25f * (1 - _slow / 4) : 0.35f * Math.Clamp((_slow - 5) / 7, 0, 1)); Settle(ref _high, ref _highPace, high + (MathF.Min(high, 2.4f) - high) * close - (town ? 0.5f : 0.9f) * _side, 0.45f);

        // it hangs on a point that runs along with the rider, a little to the inside of a bend
        var mid = seen + Way(_yaw) * ((sway > 0 ? _slow : speed) * Play.Pace * Lag);
        if (_cut) (_mid, _midPace) = (seen, Way(_yaw) * pace); else { Settle(ref _mid.X, ref _midPace.X, mid.X, Lag); Settle(ref _mid.Y, ref _midPace.Y, seen.Y, 0.25f); Settle(ref _mid.Z, ref _midPace.Z, mid.Z, Lag); }
        // close to them the same metres would be far beside the middle of the picture
        var hangs = seen + (_mid - seen) * Math.Clamp(_far / 5, 0, 1); hangs.Y = _mid.Y;
        // a hill that is only in the legs tips the picture like a real one: the road ahead comes up, the eye behind drops back
        var at = hangs - way * _far; at.Y += _high + _far * (_tip - _slope); float floor = land.Height(at.X, at.Z); Settle(ref _lift, ref _liftPace, MathF.Max(0, floor + 1.1f - at.Y), 0.2f); at.Y = MathF.Max(at.Y + _lift, floor + 0.4f);
        (At, Look) = (at, hangs + Way(heading + _lead * (1 - side)) * (5 - 2.3f * close - (town ? 3 : 5) * _side) + Vector3.UnitY * (-0.1f + 0.4f * _side + _slope * 4 - 5 * _tip));

        Settle(ref _roll, ref _rollPace, works ? 0 : Math.Clamp(r.Lean * 0.08f, -0.035f, 0.035f) * sway, 0.35f); Up = Vector3.UnitY + Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Look - At)) * _roll;
        // wider only in steps with rest between them: every change of width has the engine draw half of its shadows again
        _fast = speed > (_fast ? 8 : 10); _pushes = speed > 4 && p.Now.Effort > (_pushes ? 1.1f : 1.4f); float wide = Usual + sway * ((_fast ? 2.5f : 0) + (_pushes ? 3.5f : 0));
        Settle(ref _wide, ref _widePace, wide, 0.7f); if (MathF.Abs(_wide - wide) < 0.02f && MathF.Abs(_widePace) < 0.1f) (_wide, _widePace) = (wide, 0);
        _cut = false;
    }

    /// <summary>How far from their head the eye can be along a line of its own, also under a ceiling.</summary>
    float Clear(Vector3 head, Vector3 back, Vector3 side, float far)
    {
        var end = head + back * (far + 0.25f); float free = MathF.Min(land.Free(head, end), MathF.Max(land.Free(head, end - side), land.Free(head, end + side))); free = free >= 1 ? far : free * (far + 0.25f) - 0.25f;
        // the walls know no ceilings, the map of where one walks does; over a table it is as high as beside it
        if (play.Walks1 is { } walk) { float roof = float.MaxValue; for (float a = 0; a < free; a += 0.2f) { var p = head + back * a; if (walk.Free(p.X, p.Z)) roof = walk.Roof(p.X, p.Z) ?? float.MaxValue; if (p.Y > roof - 0.25f) { free = a - 0.2f; break; } } }
        return MathF.Max(0.9f, free);
    }

    /// <summary>How far behind somebody there the eye can be: straight, and on one side of that at least, so that it doesn't just slip through between two things.</summary>
    float Room(Vector3 at, float yaw, float far)
    {
        var head = at + Vector3.UnitY * 1.5f; var way = Way(yaw); var end = head - way * (far + 0.2f); var side = new Vector3(way.Z, 0, -way.X) * 0.4f;
        float a = land.Free(head, end - side), b = land.Free(head, end), c = land.Free(head, end + side), free = MathF.Min(b, MathF.Max(a, c)); return free >= 1 ? far : MathF.Max(Least, free * (far + 0.2f) - 0.2f);
    }

    /// <summary>Right up against a wall it would see their back only: who stands or works is looked at from the nearest side that has room.</summary>
    void Round(Riding r, float straight, float far, float speed, bool works)
    {
        if (!works && speed > 0.5f) { _roundTo = 0; return; }
        const float Enough = 2; float best = Room(r.At, straight, far); if (_roundTo != 0 && best > Enough + 0.6f) _roundTo = 0;
        if (Room(r.At, straight + _roundTo, far) >= Enough) return; _roundTo = 0;
        for (int i = 1; i <= 5; i++) for (int s = -1; s <= 1; s += 2) { float worth = Room(r.At, straight + s * i * 0.4f, far) - i * 0.25f; if (worth > best + 0.4f) (best, _roundTo) = (worth, s * i * 0.4f); }
    }

    /// <summary>At work the eye goes round until what is worked at lies behind the rider: the pit, the furnace, the man with the pestle; and beside them while the bike stands and turns a millstone.</summary>
    float Work(Riding r)
    {
        if (play.Game.Work == null) return _workYaw; float slow = MathF.Sin((float)play.Time * 0.12f);
        if (town && play.Bench is { } work && land.Beside(work).At - r.At is var there && new Vector2(there.X, there.Z).LengthSquared() > 4)
        {
            there = Vector3.Normalize(there with { Y = 0 }); var aside = new Vector3(there.Z, 0, -there.X) * (Vector3.Dot(new(there.Z, 0, -there.X), r.Ahead) < 0 ? 1 : -1);
            var to = there * 0.86f + aside * (0.5f + 0.12f * slow); return _workYaw = MathF.Atan2(to.X, to.Z);
        }
        return _workYaw = r.Yaw + 1.9f + 0.25f * slow;
    }

    // ---- the eye's own way along the road

    /// <summary>One place of the way, a metre from the last: the road there, the line that is ridden, which way it goes, how much room there is behind it on every side, and from where it will be looked at.</summary>
    struct Place { public int Road; public bool Forward; public float Along, Chord, Yaw; public Vector3 Raw, At; public Vector2 Eye; public int Mid; }
    const int Behind = 8, Ahead = 24, All = Behind + Ahead + 1, Fixed = Behind + 6, Half = 4, Sides = 12; const float Bin = 6 * MathF.PI / 180, Far = 6;
    readonly Place[] _way = new Place[All]; readonly float[] _rooms = new float[All * (2 * Sides + 1)], _cost = new float[All * (2 * Sides + 1)]; readonly sbyte[] _back = new sbyte[All * (2 * Sides + 1)]; bool _begun;

    /// <summary>Brings the known way up to where the rider is.</summary>
    /// <returns>Which place of it they are at, with the part to the next.</returns>
    float Known(Riding r)
    {
        int at = -1; for (int i = 0; i < All && _begun && !_cut; i++) if (_way[i].Road == r.Road && _way[i].Forward == r.Forward && MathF.Abs(_way[i].Along - r.Along) <= 1.01f && (r.Forward ? r.Along - _way[i].Along : _way[i].Along - r.Along) >= -0.01f && (at < 0 || Math.Abs(i - Behind) < Math.Abs(at - Behind))) at = i;
        // before the first whole metre of a road the last place still belongs to the road before
        for (int i = 1; i < All && at < 0 && _begun && !_cut; i++) if (_way[i].Road == r.Road && _way[i].Forward == r.Forward && (_way[i - 1].Road != r.Road || _way[i - 1].Forward != r.Forward) && (r.Forward ? _way[i].Along - r.Along : r.Along - _way[i].Along) is >= 0 and <= 1.01f && i <= Behind + 4) at = i - 1;
        if (at < 0 || at > Behind + 6) { Begin(r); at = Behind; }
        for (; at > Behind; at--) { Array.Copy(_way, 1, _way, 0, All - 1); Array.Copy(_rooms, 2 * Sides + 1, _rooms, 0, _rooms.Length - (2 * Sides + 1)); Go(All - 1); Measure(All - 1 - 2 * Half); Plan(Fixed); }
        // another turn was taken than the one that was planned for
        for (int i = Behind + 1; i < All && Knows(r); i++) if (_way[i].Road != _way[i - 1].Road || _way[i].Forward != _way[i - 1].Forward) { if (_way[i - 1].Road == r.Road && _way[i - 1].Forward == r.Forward && (_way[i].Road != r.Next.Road || _way[i].Forward != r.Next.Forward)) { for (int k = i; k < All; k++) Go(k); int from = Math.Max(1, i - 2 * Half); Measure(from); Plan(Math.Max(Behind, from - 1)); } break; }
        var here = _way[at]; var next = _way[at + 1]; float part = here.Road == r.Road && here.Forward == r.Forward ? MathF.Abs(r.Along - here.Along) : 1 - MathF.Abs(next.Along - r.Along); return at + Math.Clamp(part, 0, 1);
    }

    /// <summary>In the frame in which a road is entered, the rider's next one is still that road itself.</summary>
    static bool Knows(Riding r) => r.Next.Road != r.Road || r.Next.Forward != r.Forward;

    /// <summary>All of it anew, from where the rider is: at the start, after turning round, or put somewhere else.</summary>
    void Begin(Riding r)
    {
        var road = play.Roads.All[r.Road]; float sign = r.Forward ? 1 : -1;
        for (int i = 0; i <= Behind; i++) { float along = r.Along - sign * (Behind - i), on = Math.Clamp(along, 0, road.Length); var (at, way) = road.Where(on); _way[i] = new() { Road = r.Road, Forward = r.Forward, Along = along, Raw = at + way * (along - on), Eye = Eyes[road.Eye(on, r.Forward)] }; }
        for (int i = Behind + 1; i < All; i++) Go(i);
        _begun = true; Measure(0); for (int i = 0; i <= Behind; i++) _way[i].Yaw = _way[i].Chord; Plan(Behind);
    }

    /// <summary>One place a metre after the one before it, on the next road where this one ends.</summary>
    void Go(int i)
    {
        var all = play.Roads.All; var was = _way[i - 1]; var (on, forward, along) = (was.Road, was.Forward, was.Along + (was.Forward ? 1 : -1)); float over = forward ? along - all[on].Length : -along;
        if (over > 0) { (on, forward) = After(on, forward); over = MathF.Min(over, all[on].Length); along = forward ? over : all[on].Length - over; }
        _way[i] = new() { Road = on, Forward = forward, Along = along, Raw = all[on].Where(along).At, Eye = Eyes[all[on].Eye(along, forward)] };
    }
    /// <summary>The road after one: the one that will be taken if it is the rider's, then the route's, or else the straightest.</summary>
    (int Road, bool Forward) After(int on, bool forward)
    {
        var r = play.Riding; if (on == r.Road && forward == r.Forward && Knows(r)) return (r.Next.Road, r.Next.Forward);
        if (play.Routes is { Now: RouteRide.Stage.On, Track: { } track }) { int leg = track.LegAt(play.Routes.Metres); for (int i = leg + 1; i < Math.Min(leg + 7, track.Legs.Length); i++) if (track.Legs[i - 1].Road == on && track.Legs[i - 1].Forward == forward) return (track.Legs[i].Road, track.Legs[i].Forward); }
        var all = play.Roads.All; int node = forward ? all[on].To : all[on].From; var way = all[on].Where(forward ? all[on].Length : 0).Ahead * (forward ? 1 : -1); var best = (on, !forward); float straight = -2;
        for (int i = 0; i < all.Length; i++) for (int e = 0; e < 2 && i != on; e++) if ((e == 0 ? all[i].From : all[i].To) == node && Vector3.Dot(way, all[i].Where(e == 0 ? 0 : all[i].Length).Ahead * (e == 0 ? 1 : -1)) is var s && s > straight) (best, straight) = ((i, e == 0), s);
        return best;
    }

    /// <summary>Works out the line, its direction and the room behind it, from one place on.</summary>
    void Measure(int from)
    {
        for (int i = Math.Max(0, from); i < All; i++)
        {
            Vector3 sum = default; float n = 0; for (int k = Math.Max(0, i - Half); k <= Math.Min(All - 1, i + Half); k++) { float w = 1 + MathF.Cos((k - i) * MathF.PI / (Half + 1)); sum += _way[k].Raw * w; n += w; }
            var way = _way[Math.Min(All - 1, i + 2)].Raw - _way[Math.Max(0, i - 2)].Raw; way.Y = 0; float right = MathF.Min(Riding.Mine, play.Roads.All[_way[i].Road].Room(_way[i].Along) is var (a, b) && _way[i].Forward ? b : a);
            _way[i].At = sum / n + (way.LengthSquared() > 0.1f ? Vector3.Normalize(new(way.Z, 0, -way.X)) * right : default);
        }
        for (int i = Math.Max(0, from); i < All; i++)
        {
            var to = _way[Math.Min(All - 1, i + Half)].At - _way[Math.Max(0, i - Half)].At; ref var q = ref _way[i]; q.Chord = to.X * to.X + to.Z * to.Z > 4 ? MathF.Atan2(to.X, to.Z) : i > 0 ? _way[i - 1].Chord : play.Riding.Yaw; q.Mid = (int)MathF.Round(q.Chord / Bin);
            for (int k = -Sides; k <= Sides; k++) _rooms[i * (2 * Sides + 1) + k + Sides] = Room(q.At, (q.Mid + k) * Bin, Far);
        }
    }

    /// <summary>
    /// From which side every place is best looked at: with as much room as can be had, as near to straight behind as that allows, and never turning by more than twelve degrees in a metre. The first ones
    /// stay as they were decided, so that nothing which is about to be seen changes any more.
    /// </summary>
    void Plan(int from)
    {
        const int N = 2 * Sides + 1, Round = 60; Array.Fill(_cost, float.MaxValue); int start = Math.Clamp(Turned((int)MathF.Round(_way[from].Yaw / Bin) - _way[from].Mid), -Sides, Sides); _cost[from * N + start + Sides] = 0;
        static int Turned(int bins) => bins - Round * (int)MathF.Round(bins / (float)Round);
        for (int i = from + 1; i < All; i++)
        {
            int moved = Turned(_way[i - 1].Mid - _way[i].Mid); bool any = false;
            for (int k = 0; k < N; k++)
            {
                float had = _cost[(i - 1) * N + k]; if (had == float.MaxValue) continue;
                for (int turn = -2; turn <= 2; turn++)
                {
                    int to = k + moved + turn; if (to < 0 || to >= N) continue; float aside = (to - Sides) * Bin, cost = had + 0.25f * turn * turn + (Far - _rooms[i * N + to]) + 1.5f * aside * aside;
                    if (cost < _cost[i * N + to]) (_cost[i * N + to], _back[i * N + to], any) = (cost, (sbyte)k, true);
                }
            }
            // the road turned right back
            if (!any) for (int k = 0; k < N; k++) if (_cost[(i - 1) * N + k] is var had && had < _cost[i * N + Sides]) (_cost[i * N + Sides], _back[i * N + Sides]) = (had, (sbyte)k);
        }
        int at = 0; for (int k = 1; k < N; k++) if (_cost[(All - 1) * N + k] < _cost[(All - 1) * N + at]) at = k;
        for (int i = All - 1; i > from; i--) { _way[i].Yaw = (_way[i].Mid + at - Sides) * Bin; at = _back[i * N + at]; }
    }

    /// <summary>The planned side at a place between two, with its steps smoothed out over some metres.</summary>
    float Planned(float at)
    {
        at = Math.Clamp(at, 0, All - 1); float mid = _way[(int)(at + 0.5f)].Yaw, sum = 0, all = 0;
        for (int i = Math.Max(0, (int)MathF.Ceiling(at - Half)); i <= Math.Min(All - 1, (int)(at + Half)); i++) { float w = 1 + MathF.Cos((i - at) * MathF.PI / Half); sum += w * Between(mid, _way[i].Yaw); all += w; }
        return mid + sum / all;
    }
    float Chord(float at) { at = Math.Clamp(at, 0, All - 1.01f); int i = (int)at; return _way[i].Chord + (at - i) * Between(_way[i].Chord, _way[i + 1].Chord); }
    Vector3 Line(float at) { at = Math.Clamp(at, 0, All - 1.01f); int i = (int)at; return Vector3.Lerp(_way[i].At, _way[i + 1].At, at - i); }

    /// <summary>How far away the eye may be if it is to be near enough whenever something comes between, over the next second or so, as they ride right now; and how far it may be this moment.</summary>
    (float Then, float Now) Soon(Riding r, float on, float pace, float heading, float far)
    {
        // they ride beside the line the plan was made for, and it looks from beside the side that was planned: that stays so for a while
        var chord = Way(Chord(on)); float beside = Vector3.Dot(r.At - Line(on), new(chord.Z, 0, -chord.X)), off = Between(Planned(on), heading);
        for (int i = 0; i < Steps; i++) { float t = i * Apart, at = on + pace * t; chord = Way(Chord(at)); _free[i] = Room(i == 0 ? r.At : Line(at) + new Vector3(chord.Z, 0, -chord.X) * beside, i == 0 ? heading : Planned(at) + off * MathF.Exp(-t * 3), far); }
        // what is past in a moment, a post or a trunk, is let pass
        float now = far, then = far; for (int i = 0; i < Steps; i++) { float free = MathF.Min(Past(i), MathF.Min(Past(i - 1), Past(i + 1))); if (i == 0) now = free; then = MathF.Min(then, free + MathF.Max(0, i * Apart - 0.3f) * 5); }
        return (then, now); float Past(int i) { i = Math.Clamp(i, 0, Steps - 1); return MathF.Max(_free[i], MathF.Max(_free[Math.Max(0, i - 1)], _free[Math.Min(Steps - 1, i + 1)])); }
    }
    const int Steps = 12; const float Apart = 0.1f; readonly float[] _free = new float[Steps];
}
