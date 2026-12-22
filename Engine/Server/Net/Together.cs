using System.Numerics;
using Sapien.City;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>What several people do at once in an open event: fires that must all burn, a ribbon everybody wants, a barge that needs company.</summary>
public sealed partial class EventGround
{
    /// <summary>A fire goes on burning so long after somebody left it, and is lit from this near.</summary>
    public const int BurnTicks = 10 * Hz;
    public const float FireReach = 2.5f;
    /// <summary>The ribbon is taken by a touch; a new holder is safe for a moment. Slower than this for as long as <see cref="SlipTicks"/> and it slips away.</summary>
    public const float Touch = 2f, KeepSpeed = 4.5f;
    public const int SafeTicks = 2 * Hz, SlipTicks = 3 * Hz;
    /// <summary>A barge moves while somebody is within <see cref="Company"/> of it, and raiders within <see cref="Bars"/> slow it.</summary>
    public const float BargeSpeed = 3.2f, Company = 40f, Bars = 30f;
    const int LiesTicks = 30 * Hz;

    /// <summary>What only these events need.</summary>
    sealed class Shared
    {
        public ThingTicks Burns; public readonly Person?[] Lit = new Person?[ThingPlaces.Size];
        public Person? Holder, Last; public int Taken, Slow, Lay, Hurts, Falls; public readonly Dictionary<long, float> Held = [];
        public float Yaw; public int Raiders; public bool Lies = true;
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    // ---------------------------------------------------------------- fires

    /// <summary>One or two people have more fires than hands; from three on somebody is free to keep the raiders off.</summary>
    static int FiresFor(int helpers) => Math.Clamp(2 + helpers / 2, 2, ThingPlaces.Size);

    void Fires(Live l, int tick)
    {
        var s = l.Shared;
        foreach (var p in _people)
        {
            if (p.Body.Dead || !l.Event.Inside(p.Body.Feet)) continue;
            for (int i = 0; i < l.Things; i++)
                // told again only once a second, or every tick would be news
                if (Vector3.DistanceSquared(p.Body.Feet, l.At[i]) < FireReach * FireReach && s.Burns[i] < tick + BurnTicks - Hz) (s.Burns[i], s.Lit[i]) = (tick + BurnTicks, p);
        }
        if (tick % Hz != 0) return;
        for (int want = FiresFor(l.Event.Helpers(tick)); l.Things < want; l.Things++) l.At[l.Things] = Apart(l);
        bool all = true;
        for (int i = 0; i < l.Things; i++) all &= s.Burns[i] > tick;
        if (all) l.Event.Moved(1f);
        // paid is whoever stands at one or was the last at one that still burns
        foreach (var p in _people)
        {
            bool helps = false;
            for (int i = 0; i < l.Things; i++) helps |= s.Burns[i] > tick && (s.Lit[i] == p || !p.Body.Dead && Vector3.DistanceSquared(p.Body.Feet, l.At[i]) < FireReach * FireReach);
            if (helps) l.Event.Helped(p.Who, Help.Stand, 1f, 0f, tick);
        }
    }

    /// <summary>A spot for one more fire, as far from the others as there is.</summary>
    Vector3 Apart(Live l)
    {
        Vector3 best = default; float far = -1f;
        for (int k = 0; k < 10; k++)
        {
            var at = Spot(l, 16f, 28f);
            // not up on a stall
            var middle = l.Event.Plan.Middle;
            float near = MathF.Abs(at.Y - middle.Y) < 0.6f + Flat(at, middle) * 0.05f ? 99f : 0f;
            for (int i = 0; i < l.Things; i++) near = MathF.Min(near, Vector3.Distance(at, l.At[i]));
            if (near > far) (best, far) = (at, near);
        }
        return best;
    }

    // ---------------------------------------------------------------- the ribbon

    void Ribbon(Live l, int tick)
    {
        var s = l.Shared;
        if (s.Holder is { } had)
        {
            var body = had.Body;
            if (!_people.Contains(had) || body.Dead || body.Goods is { InRaid: true } || Guild.Depths.Within(body.Feet)) Drop(l, tick);
            else
            {
                l.Event.Plan.Middle = body.Feet;
                var v = body.Seat.State.Motor.Velocity;
                bool runs = new Vector2(v.X, v.Z).LengthSquared() > KeepSpeed * KeepSpeed;
                s.Slow = runs ? Math.Max(0, s.Slow - 2) : s.Slow + 1;
                if (s.Slow > SlipTicks) Drop(l, tick);
                else if (tick % Hz == 0 && runs)
                {
                    l.Event.Helped(had.Who, Help.Stand, 1f, 1f, tick);
                    s.Held[had.Who] = s.Held.GetValueOrDefault(had.Who) + 1f;
                    // whoever is close behind takes part as well
                    foreach (var p in _people) if (p != had && !p.Body.Dead && Vector3.Distance(p.Body.Feet, body.Feet) < 25f && p.Body.Seat.State.Motor.Velocity.LengthSquared() > 16f) l.Event.Helped(p.Who, Help.Stand, 1f, 0f, tick);
                }
            }
        }
        else if (tick - s.Lay > LiesTicks) (l.At[0], s.Lay) = (l.Start, tick);      // where nobody gets to: back to where it began
        if (s.Holder == null) l.Event.Plan.Middle = l.At[0];
        if (tick < s.Taken + SafeTicks) return;
        var from = s.Holder?.Body.Feet ?? l.At[0];
        Person? next = null; float near = Touch;
        foreach (var p in _people)
            if (p != s.Holder && !(s.Holder == null && p == s.Last && tick < s.Lay + SlipTicks) && !p.Body.Dead && p.Body.Goods is not { InRaid: true } && Vector3.Distance(p.Body.Feet, from) is var d && d < near) (next, near) = (p, d);
        if (next != null) (s.Holder, s.Last, s.Taken, s.Slow, l.Things) = (next, next, tick, 0, 0);
    }

    void Drop(Live l, int tick)
    {
        var s = l.Shared;
        var at = s.Holder!.Body.Feet;
        // onto whatever is under it; over water or nothing it goes back to the start
        l.At[0] = _fight.Solids.Ray(at + Vector3.UnitY, -Vector3.UnitY, 25f, out var hit) && hit.Normal.Y > 0.6f && !Guild.Depths.Within(at) ? hit.Point : l.Start;
        (s.Holder, s.Lay, s.Slow, l.Things) = (null, tick, 0, 1);
    }

    // ---------------------------------------------------------------- the barge

    void Convoy(Live l, int tick)
    {
        var (s, e) = (l.Shared, l.Event);
        e.Plan.Middle = Along(e.Plan.Route, e.Done, out s.Yaw);
        if (tick % 10 == 0)
        {
            int with = 0; s.Raiders = 0;
            foreach (var p in _people) if (!p.Body.Dead && Flat(p.Body.Feet, e.Plan.Middle) < Company && e.Inside(p.Body.Feet)) { with++; if (tick % Hz == 0) e.Helped(p.Who, Help.Stand, 1f, 0f, tick); }
            foreach (var c in l.Creatures) if (!c.Left && !c.Body.Dead && Flat(c.Body.Place, e.Plan.Middle) < Bars) s.Raiders++;
            s.Lies = with == 0;
            // whoever it has left behind goes home
            for (int i = l.Creatures.Count - 1; i >= 0; i--)
                if (l.Creatures[i] is var c && Flat(c.Body.Place, e.Plan.Middle) > e.Plan.Radius + 10f) { _fight.Remove(c.Body); Gone?.Invoke(c); l.Creatures.RemoveAt(i); }
        }
        if (!s.Lies) e.Moved(BargeSpeed / Hz * Slowed(s.Raiders, l.Helpers));
    }

    /// <summary>One raider hardly matters; as many as came for this many people stop it.</summary>
    static float Slowed(int raiders, int helpers) => MathF.Max(0f, 1f - raiders / (2f + 2f * OpenEvent.Size(helpers)));

    static Vector3 Along(Vector3[] route, float metres, out float yaw)
    {
        yaw = 0f;
        for (int i = 1; i < route.Length; i++)
        {
            var step = route[i] - route[i - 1]; float far = step.Length();
            if (far < 0.01f) continue;
            yaw = MathF.Atan2(step.X, step.Z) * Maths.ToDegrees;
            if (metres < far) return route[i - 1] + step * (metres / far);
            metres -= far;
        }
        return route[^1];
    }

    /// <summary>On a bank a little ahead of the barge, where somebody who goes along can get to soon. False: nowhere just now.</summary>
    bool Bank(Live l, out Vector3 at)
    {
        at = l.Event.Plan.Middle;
        if (Ways == null) return false;
        _near.Clear();
        foreach (var p in _people) if (!p.Body.Dead && l.Event.Inside(p.Body.Feet)) _near.Add(p);
        if (_near.Count == 0) return false;
        int from = Ways.Near(_near[(int)(Dice() * _near.Count)].Body.Feet, 12f);
        if (from < 0) return false;
        _banks.Clear();
        _banks.AddRange(Banks(Ways, Along(l.Event.Plan.Route, l.Event.Done + 25f, out _)));
        for (int i = 0; i < 6 && _banks.Count > 0; i++)
            if (_banks[(int)(Dice() * _banks.Count)] is var to && Vector3.DistanceSquared(Ways.At[to], Ways.At[from]) > 36f && Ways.Find(from, to, Detour) != null) { at = Ways.At[to]; return true; }
        return false;
    }
    readonly List<Person> _near = [];
    readonly List<int> _banks = [];
    /// <summary>Metres of street that are still "just over there".</summary>
    const float Detour = 90f;

    /// <summary>Points to stand on beside the water, no further up than a jump down.</summary>
    static IEnumerable<int> Banks(Ways ways, Vector3 at)
    {
        for (int i = 0; i < ways.At.Length; i++) if (ways.At[i].Y - at.Y is > -0.4f and < 7f && Flat(ways.At[i], at) < 36f) yield return i;
    }

    /// <summary>Stretches of a city's river with banks to run along, one plan each.</summary>
    /// <param name="near">What a place is called.</param>
    const int LeastBanks = 5;
    public static IEnumerable<EventPlan> Convoys(CityData city, Func<Vector3, string> near, float length = 250f, float apart = 60f)
    {
        var taken = new List<Vector3>();
        foreach (var m in city.Movers)
        {
            if (m.Kind is not ("barge" or "ferry" or "fishing")) continue;
            var good = Array.ConvertAll(m.Points, p => Banks(city.Ways, p).Take(LeastBanks).Count() == LeastBanks);
            for (int from = 0; from < m.Points.Length; from++)
            {
                var way = new List<Vector3> { m.Points[from] };
                float far = 0f;
                for (int i = from; i < m.Points.Length && far < length; i++)
                {
                    if (!good[i] || taken.Exists(t => Flat(t, m.Points[i]) < apart)) break;
                    if (i > from) far += Vector3.Distance(way[^1], m.Points[i]);
                    if (i > from) way.Add(m.Points[i]);
                }
                if (far < length) continue;
                if (!Followed(city.Ways, way)) continue;
                taken.AddRange(way);
                from += way.Count - 1;
                yield return new()
                {
                    Name = $"The barge, {near(way[0])}", Middle = way[0], Radius = 65f, Rule = Twist.Convoy, Route = [.. way],
                    Stages = [new() { Goal = GoalKind.Convoy, Amount = far, Fixed = true, Seconds = 300, EndsIfLost = true, Words = "Go along with it, and clear its banks" }],
                };
            }
        }
    }

    /// <summary>Is there a way along one of its banks, never far from it and without long detours?</summary>
    static bool Followed(Ways ways, List<Vector3> route)
    {
        foreach (int start in Banks(ways, route[0]).Where((_, i) => i % 4 == 0).Take(12))
        {
            int here = start, i = 5;
            for (; i < route.Count; i += 5)
            {
                int next = -1; float least = float.MaxValue;
                foreach (int b in Banks(ways, route[i]).OrderBy(b => Vector3.DistanceSquared(ways.At[b], ways.At[here])).Take(6))
                    if (ways.Find(here, b, Detour) is { } way && Long(ways, way) is var d && d < least) (next, least) = (b, d);
                if (next < 0 || least > Detour) break;
                here = next;
            }
            if (i >= route.Count) return true;
        }
        return false;
    }
    static float Long(Ways ways, int[] way) { float d = 0f; for (int i = 1; i < way.Length; i++) d += Vector3.Distance(ways.At[way[i - 1]], ways.At[way[i]]); return d; }

    /// <summary>Several fires, all at once.</summary>
    public static EventPlan Beacons(string name, Vector3 middle) => new()
    {
        Name = $"Signal fires, {name}", Middle = middle, Radius = 45f, Rule = Twist.Fires,
        Stages = [new() { Goal = GoalKind.Fires, Amount = 30f, Fixed = true, Seconds = 240, Words = "Keep every fire burning at once" }, Kill(1200f, "They saw it. Drive them off"), new() { Goal = GoalKind.Fires, Amount = 40f, Fixed = true, Seconds = 240, EndsIfLost = true, Words = "Once more, until help comes" }],
    };

    /// <summary>One runs, the others are after them.</summary>
    public static EventPlan Tag(string name, Vector3 middle) => new()
    {
        Name = $"The ribbon, {name}", Middle = middle, Radius = 70f, Rule = Twist.Ribbon, Least = 2,
        Stages = [new() { Goal = GoalKind.Ribbon, Amount = 90f, Fixed = true, Seconds = 240, Words = "Take it by a touch, and keep running" }],
    };
}
