using System.Numerics;
using Rider.Bike;

namespace Rider.Game;

/// <summary>
/// A ride without a route: a way that goes on for ever and needs no hand. It prefers roads that weren't ridden for the longest time, goes from the town to the Wilderness
/// and back, never turns round in the road where it goes on, and once a hand takes another road it goes on from there. The land is nearly flat, so hills are made up, as on
/// routes: they lie in the metres ridden and not in the roads, and so whatever way is taken they are where the screen has said.
/// </summary>
public sealed class Wander
{
    /// <summary>Metres ridden in town and in the Wilderness before it draws to the other.</summary>
    public const float InTown = 1500, InWild = 1100;
    /// <summary>Metres after which a road is as good as new.</summary>
    const float New = 2600, Again = 900;
    /// <summary>Metres of the world that are always known ahead, and how far one look goes.</summary>
    const float Known = 700, Look = 560;

    readonly Play _play; readonly Roads _roads; ulong _dice;
    /// <summary>Roads by direction: twice the road, and one more against it.</summary>
    readonly int[][] _next; readonly bool[] _wild, _blind; readonly bool _both; readonly float[] _toTown, _toWild, _last;
    readonly List<int> _way = [];
    /// <summary>Metres ridden on it, ever.</summary>
    public float Metres { get; private set; }

    public Wander(Play play, ulong seed)
    {
        (_play, _roads, _dice) = (play, play.Roads, seed * 0x9E3779B97F4A7C15 + 0x1234567); int n = _roads.All.Length; _next = new int[n * 2][]; _wild = new bool[n]; _last = new float[n]; _blind = new bool[n * 2]; Array.Fill(_last, -1e6f);
        for (int s = 0; s < n * 2; s++) { int at = End(s); int[] on = [.. Enumerable.Range(0, n * 2).Where(t => Begins(t) == at && t / 2 != s / 2)]; _next[s] = on.Length > 0 ? on : [s ^ 1]; }
        // roads that end somewhere are left to hands: turning round in the road is nobody's idea of a ride
        for (bool more = true; more;) { more = false; for (int s = 0; s < n * 2; s++) if (_next[s].Any(Ends) && _next[s].Any(t => !Ends(t))) { _next[s] = [.. _next[s].Where(t => !Ends(t))]; more = true; } else if (!Ends(s) && _next[s].All(t => t != (s ^ 1) && Ends(t))) { _blind[s] = more = true; } }
        for (int i = 0; i < n; i++) _wild[i] = _roads.Wild(_roads.All[i].Where(_roads.All[i].Length / 2).At);
        _both = _wild.Any(w => w) && _wild.Any(w => !w); _toTown = To(false); _toWild = To(true);
        for (int i = 0; i < 9; i++) Roll();
    }
    /// <summary>Whether whoever rides in there has to come out the same way.</summary>
    bool Ends(int s) => _blind[s] || _next[s] is [var only] && only == (s ^ 1);
    int Begins(int s) => s % 2 == 0 ? _roads.All[s / 2].From : _roads.All[s / 2].To; int End(int s) => s % 2 == 0 ? _roads.All[s / 2].To : _roads.All[s / 2].From; float Long(int s) => _roads.All[s / 2].Length;
    float Roll() { _dice ^= _dice << 13; _dice ^= _dice >> 7; _dice ^= _dice << 17; return (_dice >> 40) / (float)(1 << 24); }
    /// <summary>Metres from every junction to the nearest road of a kind.</summary>
    float[] To(bool wild)
    {
        var far = new float[_roads.At.Length]; Array.Fill(far, float.MaxValue); var line = new PriorityQueue<int, float>();
        for (int i = 0; i < _wild.Length; i++) if (_wild[i] == wild) foreach (int e in new[] { _roads.All[i].From, _roads.All[i].To }) if (far[e] > 0) { far[e] = 0; line.Enqueue(e, 0); }
        while (line.TryDequeue(out int at, out float d)) if (d <= far[at]) foreach (var r in _roads.All) if (r.From == at || r.To == at) { int o = r.From == at ? r.To : r.From; if (d + r.Length < far[o]) { far[o] = d + r.Length; line.Enqueue(o, far[o]); } }
        return far;
    }

    int Now => _play.Riding.Road * 2 + (_play.Riding.Forward ? 0 : 1);
    /// <summary>Metres of the world to the end of the road under the wheels.</summary>
    float Left { get { var r = _play.Riding; return r.Forward ? _roads.All[r.Road].Length - r.Along : r.Along; } }

    /// <summary>Goes on, and tells the bike which way to take if nobody else has an idea.</summary>
    /// <param name="moved">Metres ridden in this step.</param>
    public void Step(float moved)
    {
        Metres += moved; int now = Now; _last[now / 2] = Metres;
        if (_way.Count == 0 || _way[0] != now) { int at = _way.IndexOf(now, 0, Math.Min(3, _way.Count)); if (at > 0) _way.RemoveRange(0, at); else { _way.Clear(); _way.Add(now); } }
        float known = Left; for (int i = 1; i < _way.Count; i++) known += Long(_way[i]);
        while (known < Known) known += Longer(known);
        _play.Riding.Drift = new(_way[1] / 2, _way[1] % 2 == 0, 0);
    }

    readonly List<int> _try = [], _best = []; float[] _plan = [];
    /// <summary>Looks at many ways on from where the known one ends and takes the first half of the best.</summary>
    float Longer(float known)
    {
        _plan = [.. _last]; float at = Metres + Left / Play.Pace; for (int i = 1; i < _way.Count; i++) { at += Long(_way[i]) / Play.Pace; _plan[_way[i] / 2] = at; }
        float best = float.MaxValue;
        for (int k = 0; k < 140; k++)
        {
            _try.Clear(); int s = _way[^1]; float far = 0, cost = 0;
            while (far < Look)
            {
                var on = _next[s]; int take = on[0]; float least = float.MaxValue;
                // the staler a road the likelier, but every one has a chance
                foreach (int t in on) { float w = (0.25f + Stale(t / 2, at + far / Play.Pace)) * (0.2f + Roll()); if (w < least) (take, least) = (t, w); }
                float place = at + far / Play.Pace, l = Long(take); cost += l * Stale(take / 2, place); if (_both && _wild[take / 2] != Wild(place)) cost += l * 0.5f; cost += Sharp(s, take);
                _try.Add(take); far += l; s = take;
            }
            float end = at + far / Play.Pace; if (_both) cost += (Wild(end) ? _toWild : _toTown)[End(s)] * 0.8f;
            cost /= far; if (cost < best) { best = cost; _best.Clear(); _best.AddRange(_try); }
        }
        float more = 0; foreach (int s in _best) { _way.Add(s); more += Long(s); if (more > Look / 2) break; }
        return more;
        float Stale(int road, float place)
        {
            float was = _plan[road]; float here = at; foreach (int t in _try) { here += Long(t) / Play.Pace; if (t / 2 == road) was = here; }
            float age = place - was; return age < Again ? 7 - 4 * age / Again : age < New ? 3 * (New - age) / (New - Again) : 0;
        }
    }
    static bool Wild(float metres) => metres % (InTown + InWild) > InTown;
    /// <summary>Metres that a sharp corner is worth.</summary>
    float Sharp(int a, int b)
    {
        Vector3 Out(int s, bool end) { var r = _roads.All[s / 2]; bool far = end == (s % 2 == 0); var v = r.Where(far ? r.Length : 0).Ahead; return s % 2 == 0 ? v : -v; }
        var p = Out(a, true); var q = Out(b, false); float c = Vector3.Dot(p, q) / MathF.Max(1e-3f, p.Length() * q.Length()); return c < -0.3f ? 90 : c < 0.3f ? 12 : 0;
    }

    /// <summary>The way ahead as points of the world, for the map: as many metres of it as are asked for.</summary>
    public IEnumerable<Vector3> Line(float metres)
    {
        if (_way.Count == 0 || _way[0] != Now) yield break; float from = _roads.All[_way[0] / 2].Length - Left;
        foreach (int s in _way) { var r = _roads.All[s / 2]; for (float d = from; d < r.Length && metres > 0; d += 4, metres -= 4) yield return r.Where(s % 2 == 0 ? d : r.Length - d).At; from = 0; if (metres <= 0) yield break; }
    }
    /// <summary>The roads that follow, for trials.</summary>
    public IReadOnlyList<int> Way => _way;

    // ---- the hills

    /// <summary>A stretch of the made-up land: flat when it has no slopes.</summary>
    public readonly record struct Piece(float From, float To, float[] Much, string Name) { public bool Climbs => Name != ""; }
    readonly List<Piece> _land = []; int _named = -1; bool _down;
    static readonly string[] s_names = ["Banker's Slope", "The Long Sigh", "Cabbage Rise", "Lost Boot Hill", "The Tax Rise", "Goblin's Regret", "Second Breakfast", "Old Man's Back", "Rat Catcher's Climb", "The Bad Idea", "Ham Hill", "Widow's Shortcut", "Tin Can Alley", "The Apology"];
    void Lay(float to)
    {
        while (_land.Count == 0 || _land[^1].To < to)
        {
            float from = _land.Count == 0 ? 0 : _land[^1].To; float Of(float a, float b) => a + (b - a) * Roll();
            // legs are cold at first: the first hill waits a while, and is a small one
            if (_land.Count == 0) { _land.Add(new(0, Of(700, 900), [], "")); continue; }
            if (_land[^1].Climbs) { _down = Roll() < 0.7f; if (_down) { float d = -Of(0.015f, 0.04f); _land.Add(new(from, from + Of(300, 550), [d * 0.7f, d, d * 0.8f], "")); continue; } }
            else if (_land[^1].Much.Length == 0)
            {
                bool first = _land.Count == 1; float steep = first ? 0.025f : Of(0.02f, 0.055f), l = first ? 250 : Of(220, 700) * MathF.Min(1, 0.035f / steep + 0.25f); if (_named < 0) _named = (int)(Roll() * s_names.Length);
                _land.Add(new(from, from + l, [steep * Of(0.5f, 0.8f), steep * Of(0.9f, 1.2f), steep * Of(0.7f, 1.1f), steep * Of(0.9f, 1.3f)], s_names[_named++ % s_names.Length])); continue;
            }
            _land.Add(new(from, from + Of(650, 1200), [], ""));
        }
        while (_land.Count > 2 && _land[1].To < Metres - 500) _land.RemoveAt(0);
    }
    /// <summary>The next climb, or the one under the wheels.</summary>
    public Piece Climb { get { Lay(Metres + 4000); foreach (var p in _land) if (p.Climbs && p.To > Metres) return p; return default; } }
    public Piece Here { get { Lay(Metres + 4000); foreach (var p in _land) if (p.To > Metres) return p; return default; } }

    float Share => Track.ShareFor(_play.Routes.Legs);
    float HillAt(float metres)
    {
        foreach (var p in _land)
        {
            if (metres >= p.To || p.Much.Length == 0) continue; if (metres < p.From) return 0;
            float along = (metres - p.From) / (p.To - p.From), x = along * p.Much.Length - 0.5f; int i = (int)MathF.Floor(x); float a = p.Much[Math.Clamp(i, 0, p.Much.Length - 1)], b = p.Much[Math.Clamp(i + 1, 0, p.Much.Length - 1)];
            return (a + (b - a) * (x - i)) * MathF.Min(1, MathF.Min(metres - p.From, p.To - metres) / 30);
        }
        return 0;
    }
    /// <summary>The land's own bumps are never felt steeper than this: then the climbs that have a name are the climbs.</summary>
    const float Land = 0.035f;
    static float Mixed(float hill, float ground, float share) => share * (hill + Math.Clamp(ground, -Land, Land) * (1 - MathF.Min(1, MathF.Abs(hill) / 0.02f)));
    /// <summary>The hill that is only in the legs, for whoever tips the picture.</summary>
    public float Hill { get { Lay(Metres + 4000); return HillAt(Metres) * Share; } }
    /// <summary>What the legs feel here.</summary>
    public float Slope { get { Lay(Metres + 4000); return Mixed(HillAt(Metres), _play.Riding.Slope, Share); } }
    /// <summary>The same so many metres on, for legs that take a moment.</summary>
    public float Level(float on) { Lay(Metres + 4000); return Mixed(HillAt(Metres + on), _play.Riding.Rise(on * Play.Pace, Road.Few), Share); }
    /// <summary>What they will feel, every so many metres ridden from here on; along the way that is known.</summary>
    public void Ahead(Span<float> slopes, float step)
    {
        Lay(Metres + slopes.Length * step + 100); float share = Share, from = _way.Count == 0 ? 0 : Long(_way[0]) - Left; int k = 0;
        for (int i = 0; i < slopes.Length; i++, from += step * Play.Pace)
        {
            while (k < _way.Count && from > Long(_way[k])) from -= Long(_way[k++]);
            float ground = 0; if (k < _way.Count) { var r = _roads.All[_way[k] / 2]; ground = _way[k] % 2 == 0 ? r.Slope(from) : -r.Slope(r.Length - from); }
            slopes[i] = Mixed(HillAt(Metres + i * step), ground, share);
        }
    }
}
