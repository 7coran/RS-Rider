using System.Numerics;
using Rider.Rules;
using Rider.Body;

namespace Rider.Game;

/// <summary>
/// Walking wherever there is room, by W, A, S and D. Whoever does it has a place of their own instead of a road and metres along it; the ride's own place then is on the nearest road all the same, so that whatever
/// asks for a road goes on working, but looked at from where they really are. A click, a route, a trip or a hunt leads back to the roads on the shortest walk; W, A, S or D take over again.
/// </summary>
public sealed partial class Play
{
    /// <summary>W, A, S and D walk freely instead of following the roads: chosen in the options.</summary>
    public bool KeysFree;
    /// <summary>The way isn't shown: no strokes on the road, no light over the goal, no arrow and no signs. What there is to do is still told.</summary>
    public bool Unguided;
    /// <summary>Somebody walks freely now. They stay off the roads until something leads them.</summary>
    public bool Rambles { get; private set; }
    /// <summary>On the way back to the road, by itself.</summary>
    public bool Returns => _back1 != null;
    /// <summary>Where the eye of whoever walks freely looks to, and how far down, in radians.</summary>
    public float EyeYaw, EyeDown = Down1; public const float Down1 = 0.4f;
    /// <summary>What they work at stands there; told by whoever draws it.</summary>
    public Func<Spot, Vector3>? Stands2;

    const float Broad = 0.3f, Quickly = 0.1f; Vector2 _keys; double _turnedAt = -10; Vector3 _free1; float _heading; bool _faces, _let; float _off; List<Vector2>? _back1; int _backAt; float _backFor; RouteRide.Stage _knew; Track? _knewIt; Walk? _walk; bool _looked;
    Walk? Walk1 { get { if (!_looked) (_looked, _walk) = (true, Walk.Of(Path.GetFileName(Roads.RouteFile)[..^".routes".Length])); return _walk; } }

    internal Walk? Walks1 => Walk1;

    bool MayRamble => KeysFree && ByKeys && Company == null && !JustRiding && !Menu.Shown && Routes.Now != RouteRide.Stage.On && !(Routes.Now != RouteRide.Stage.None && Routes.Kept) && Game.Doing is not (Doing.Hunting or Doing.Hunted) && Walk1 != null;
    /// <summary>The held keys: x to the right, y ahead, and how the eye turns and tips.</summary>
    /// <returns>They walk, so they are nothing else.</returns>
    public bool RambleKeys(Vector2 held, float turns, float tips, float dt)
    {
        // away from the work by the same keys: only by a press that came after it began, so that nobody walks up to a tree and off again
        if (Game.Doing != Doing.Working) (_let, _off) = (false, 0); else if (held == default) (_let, _off) = (true, 0); else if (_let && MayRamble && !Talks && (_off += dt) > 0.25f) { _let = false; Away(); }
        _keys = held; bool wants = held != default && Game.Doing == Doing.Riding && MayRamble; if (wants && !Rambles) Ramble();
        if (Rambles && (turns != 0 || tips != 0)) { EyeYaw = MathF.IEEERemainder(EyeYaw + turns, MathF.Tau); EyeDown = Math.Clamp(EyeDown + tips, 0.02f, 1.25f); if (turns != 0) _turnedAt = Time; }
        return Rambles && Game.Doing == Doing.Riding;
    }
    /// <summary>Off on one's own: whatever led waits.</summary>
    public void Ramble()
    {
        if (Rambles || !MayRamble) return;
        bool back = _back1 != null; if (Wish != null) Wish = null; if (Tour.Goes) Tour.Hold(true); (_knew, _knewIt, _back1, _reached, _does) = (Routes.Now, Routes.Track, null, null, false); Fresh();
        if (!back) _free1 = Riding.At; _free1 = Stand(_free1); _heading = Riding.Yaw; Rambles = true; Riding.NotHere();
    }
    /// <summary>The nearest place to one where a body has room.</summary>
    Vector3 Stand(Vector3 at)
    {
        var w = Walk1!; for (float r = 0; r < 6; r += 0.25f) for (int i = 0; i < (r == 0 ? 1 : 16); i++) { float a = i * MathF.Tau / 16, x = at.X + r * MathF.Sin(a), z = at.Z + r * MathF.Cos(a); if (w.Room(x, z) > (r < 1 ? 0.1f : Broad)) return new(x, w.Height(x, z), z); }
        return at;
    }

    /// <summary>Something else leads now. Back to the road by foot, or at once where a clock is about to start.</summary>
    void Led1()
    {
        Rambles = false; _keys = default; if (JustRiding || Company != null || Routes.Now == RouteRide.Stage.On || (_back1 = ToRoad()) == null) { OnRoad(); return; } (_backAt, _backFor) = (0, 0);
    }
    void OnRoad() { _back1 = null; var road = Roads.All[Riding.Road]; Riding.Put(Riding.Road, Riding.Forward, Riding.Forward ? Riding.Along : road.Length - Riding.Along); if (Riding.Goal != null && Riding.GoalBehind && Routes.Now == RouteRide.Stage.None) Riding.Around(); }

    /// <returns>Metres of the ride, before <see cref="Pace"/>; null for whoever is on a road.</returns>
    float? Rambled(float dt)
    {
        if (!Rambles && _back1 == null) return null;
        // put somewhere else meanwhile: by a spell, or by the start of a ride
        if (!Riding.Stray) { _back1 = null; if (!Rambles) return null; (_free1, _heading, EyeYaw) = (Stand(Riding.At), Riding.Yaw, Riding.Yaw); Riding.NotHere(); }
        // what began on the way back is done right there
        if (_back1 != null && Game.Doing is Doing.Working or Doing.Fighting or Doing.Down) (_back1, Rambles) = (null, true);
        if (Rambles && (!KeysFree || !ByKeys || JustRiding || Company != null || Game.Doing is Doing.Hunting or Doing.Hunted || Game.Doing == Doing.Riding && (Wish != null || Tour.Goes || Routes.Now != RouteRide.Stage.None && (Routes.Kept || (Routes.Now, Routes.Track) != (_knew, _knewIt))))) { Led1(); if (_back1 == null) return null; }
        if (_back1 != null && (Routes.Now == RouteRide.Stage.On || JustRiding || Company != null)) { OnRoad(); return null; }
        var w = Walk1!; var from = _free1; Vector2 way = default; bool still = false;
        if (_back1 is { } path)
        {
            // legs that rest stop here too
            still = !Now.Pedalling || Game.Doing != Doing.Riding || Paused; var me = new Vector2(_free1.X, _free1.Z); while (_backAt < path.Count - 1 && Vector2.Distance(path[_backAt], me) < 0.6f) _backAt++;
            var to = path[_backAt] - me; if (!still) _backFor += dt; if (_backAt == path.Count - 1 && to.Length() < 0.3f || _backFor > 45) { OnRoad(); return null; } way = to.Length() > 0.01f ? Vector2.Normalize(to) : default;
        }
        else if (Game.Doing == Doing.Riding && !Paused) way = Goes1(_keys, EyeYaw);
        else if (Game.Doing == Doing.Working && Bench is { } bench && Stands2?.Invoke(bench) is { } there)
        {
            // up to what is worked at, as far as there is room
            var to = new Vector2(there.X - _free1.X, there.Z - _free1.Z); if (to.Length() > 0.1f) _heading = Turned1(_heading, MathF.Atan2(to.X, to.Y), 8, dt); if (to.Length() > 2.2f && _stuck < 0.5f) way = Vector2.Normalize(to);
        }
        if (Game.Doing != Doing.Fighting) _faces = false; else if (!_faces) { _faces = true; _heading = Faces(); }
        bool runs = Runs && Rambles; float want = way == default || still ? 0 : Strolls * RunModel.HourPace * RunModel.Reach * (runs ? 1 : RunModel.Walk); Swift = Helps(!runs);
        _earned = Speed += (want - Speed) * (1 - MathF.Exp(-dt / Quickly)); if (want == 0 && Speed < 0.05f) _earned = Speed = 0; float far = Speed * Hero.Roll * Swift * Pace * dt;
        if (_back1 != null && !still) EyeYaw = Turned1(EyeYaw, _heading, 1.5f, dt);
        if (way != default) { _pushed = way; float to = MathF.Atan2(way.X, way.Y); _heading = Turned1(_heading, to, 12, dt); if (Rambles && Time - _turnedAt > 1.2) { float off = MathF.IEEERemainder(to - EyeYaw, MathF.Tau); if (MathF.Abs(off) < 2) EyeYaw = MathF.IEEERemainder(EyeYaw + MathF.Sin(off) * 1.1f * dt * MathF.Min(1, Speed / 2), MathF.Tau); } }
        for (float left = far; left > 1e-5f; left -= 0.1f) if (!Steps1(w, _pushed, MathF.Min(left, 0.1f))) break;
        _free1.Y += (w.Height(_free1.X, _free1.Z) - _free1.Y) * (1 - MathF.Exp(-dt * 18)); float went = new Vector2(_free1.X - from.X, _free1.Z - from.Z).Length(); _stuck = far > 0.005f && went < far * 0.2f ? _stuck + dt : way == default && Game.Doing == Doing.Working ? _stuck : 0;
        if (far > 0.005f && went < far * 0.2f) _earned = Speed *= MathF.Exp(-dt * 10);
        Riding.Strays(_free1, _heading); return went / Pace;
    }
    Vector2 _pushed; float _stuck;
    static float Turned1(float from, float to, float quick, float dt) => MathF.IEEERemainder(from + MathF.IEEERemainder(to - from, MathF.Tau) * (1 - MathF.Exp(-quick * dt)), MathF.Tau);
    static Vector2 Goes1(Vector2 keys, float yaw) { if (keys == default) return default; keys = Vector2.Normalize(keys); float s = MathF.Sin(yaw), c = MathF.Cos(yaw); return new(s * keys.Y + c * keys.X, c * keys.Y - s * keys.X); }
    /// <summary>One small step, or beside it along whatever is in the way.</summary>
    bool Steps1(Walk w, Vector2 way, float far)
    {
        float here = MathF.Min(Broad, w.Room(_free1.X, _free1.Z)) - 1e-3f;
        for (int i = 0; i < 9; i++)
        {
            float a = (i + 1) / 2 * 0.3f * (i % 2 == 0 ? 1 : -1), s = MathF.Sin(a), c = MathF.Cos(a); var to = new Vector2(way.X * c + way.Y * s, way.Y * c - way.X * s) * (far * c); float x = _free1.X + to.X, z = _free1.Z + to.Y;
            if (w.Free(x, z) && w.Room(x, z) >= here && MathF.Abs(w.Height(x, z) - w.Height(_free1.X, _free1.Z)) < 0.6f) { (_free1.X, _free1.Z) = (x, z); return true; }
        }
        return false;
    }
    /// <summary>Towards the foe that was gone up to, or whichever way has room for one.</summary>
    float Faces()
    {
        var w = Walk1!; float to = Bench is { Kind: "foe" } b && Stands2?.Invoke(b) is { } there && Vector3.Distance(there, _free1) > 1 ? MathF.Atan2(there.X - _free1.X, there.Z - _free1.Z) : _heading, best = to, least = float.MaxValue;
        for (int i = -8; i < 8; i++) { float yaw = to + i * MathF.PI / 8, room = 0; while (room < 7 && w.Free(_free1.X + MathF.Sin(yaw) * (room + 0.5f), _free1.Z + MathF.Cos(yaw) * (room + 0.5f))) room += 0.5f; float worse = (7 - room) + MathF.Abs(i) * 0.3f; if (worse < least) (least, best) = (worse, yaw); }
        return best;
    }

    /// <summary>The shortest walk to a road, half a metre a step, or null when there is none near.</summary>
    List<Vector2>? ToRoad()
    {
        const float Step = 0.5f; const int Most = 60000; var w = Walk1!; var roads = Riding.Points; Vector2 me = new(_free1.X, _free1.Z); var ends = new HashSet<(int, int)>(); (int, int) Cell(float x, float z) => ((int)MathF.Round((x - me.X) / Step), (int)MathF.Round((z - me.Y) / Step));
        foreach (var p in roads) if (MathF.Abs(p.At.X - me.X) < 90 && MathF.Abs(p.At.Z - me.Y) < 90) ends.Add(Cell(p.At.X, p.At.Z));
        var from = new Dictionary<(int X, int Z), (int X, int Z)> { [(0, 0)] = (0, 0) }; var next = new Queue<(int X, int Z)>(); next.Enqueue((0, 0)); (int X, int Z)? found = null;
        while (next.TryDequeue(out var at) && from.Count < Most)
        {
            if (ends.Contains(at)) { found = at; break; }
            for (int i = 0; i < 8; i++)
            {
                int dx = i is 0 or 4 or 5 ? 1 : i is 1 or 6 or 7 ? -1 : 0, dz = i is 2 or 4 or 6 ? 1 : i is 3 or 5 or 7 ? -1 : 0; var to = (at.X + dx, at.Z + dz); if (from.ContainsKey(to)) continue; float x = me.X + to.Item1 * Step, z = me.Y + to.Item2 * Step;
                if (w.Room(x, z) < 0.2f || !w.Free(x - dx * Step / 2, z - dz * Step / 2)) continue; from[to] = at; next.Enqueue(to);
            }
        }
        if (found is not { } end) return null; List<Vector2> path = []; for (var at = end; at != (0, 0); at = from[at]) path.Add(new(me.X + at.X * Step, me.Y + at.Z * Step)); path.Reverse(); if (path.Count == 0) path.Add(me); return path;
    }
    /// <summary>For whoever tells how far it is while walking freely: as the crow flies.</summary>
    public string FarOff => Goal == null || Unguided ? "" : $"{MathF.Round(Vector3.Distance(Goal.At, Riding.At) / 10) * 10:0} m";
}

public sealed partial class Riding
{
    /// <summary>Whoever rides isn't on the road but somewhere beside it: <see cref="At"/> is where they are, the road and the metres are the nearest of all.</summary>
    public bool Stray { get; private set; }
    (int Road, float Along, Vector3 At)[]? _points;
    /// <summary>All roads, a point a metre.</summary>
    public (int Road, float Along, Vector3 At)[] Points => _points ??= [.. _roads.All.SelectMany((r, i) => Enumerable.Range(0, (int)r.Length + 1).Select(a => (i, (float)a, r.Where(a).At)))];
    public void NotHere() => Stray = true;
    public void Strays(Vector3 at, float yaw)
    {
        int best = 0; float near = float.MaxValue; var all = Points; for (int i = 0; i < all.Length; i++) { var p = all[i]; float dx = p.At.X - at.X, dz = p.At.Z - at.Z, d = dx * dx + dz * dz; if (p.Road == Road) d = MathF.Max(0, MathF.Sqrt(d) - 0.7f) is var less ? less * less : d; if (d < near) (near, best) = (d, i); }
        bool other = all[best].Road != Road; (Road, Along) = (all[best].Road, all[best].Along); var road = _roads.All[Road]; Ahead = new(MathF.Sin(yaw), 0, MathF.Cos(yaw)); float along = Vector3.Dot(road.Where(Along).Ahead, Ahead); if (other || MathF.Abs(along) > 0.3f) Forward = along >= 0;
        (Stray, At, _yaw, Lean, Slope, Across, ToNext, _picked, _came, _held, NoRoad, _back, _first) = (true, at, yaw, 0, 0, 0, Forward ? road.Length - Along : Along, null, null, 0, 0, false, true);
        var ways = Ways(); Best = Goal == null || Planned != null ? null : ways.MinBy(Left); Next = Led(ways); Missed = 0; _line.Forget();
    }
}
