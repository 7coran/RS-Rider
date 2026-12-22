using System.Numerics;
using Sapien.City;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>
/// A box too hot to hold for long, from one square to another. Hands heat while they hold it and cool while they do not, so two who throw it to
/// each other never stop, and one alone throws it ahead and runs after it. Raiders want it back.
/// </summary>
public sealed partial class EventGround
{
    /// <summary>Seconds until hands are too hot to hold on, and until they are quite cool again. Hands hotter than <see cref="CoolEnough"/> take nothing.</summary>
    public const float HoldSeconds = 7f, CoolSeconds = 9f, CoolEnough = 0.5f;
    /// <summary>Metres: a throw to a friend one looks at, a throw onto the ground, taking it by touch, and bringing it there.</summary>
    public const float PassReach = 16f, ThrowReach = 9f, BoxReach = 1.8f, There = 5f;
    /// <summary>Half the angle in which a friend counts as looked at, and how far off its way it may be and still have come closer.</summary>
    const float PassAngle = 30f, OffWay = 30f;
    /// <summary>Nobody takes it again within this of having thrown it, and where nobody gets to it does not stay.</summary>
    const int ThrownTicks = 20, StrandedTicks = 20 * Hz;

    void Haul(Live l, int tick)
    {
        var (s, e) = (l.Shared, l.Event);
        if (!e.Plan.Strongbox) foreach (var p in _people) p.Heat = Math.Clamp(p.Heat + (p == s.Holder ? 1f / HoldSeconds : -1f / CoolSeconds) / Hz, 0f, 1f);
        if (s.Holder is { } has)
        {
            var body = has.Body;
            if (!_people.Contains(has) || body.Dead || body.Goods is { InRaid: true } || Guild.Depths.Within(body.Feet)) Lay(l, body.Feet, tick);
            else if (has.Heat >= 1f || e.Plan.Strongbox && body.Hurts != s.Hurts && tick > s.Taken + FirmTicks) Lay(l, body.Feet, tick);
            else if (body.Seat.Input.Interact.IsSet && tick > s.Taken) Throw(l, has, tick);
            else if (tick % Hz == 0) e.Helped(has.Who, Help.Stand, 1f, 0f, tick);
            s.Hurts = body.Hurts;
        }
        else if (tick - s.Lay > StrandedTicks) (l.At[0], s.Lay) = (Along(e.Plan.Route, e.Done, out _), tick);
        if (s.Holder == null)
        {
            Person? next = null; float near = BoxReach;
            foreach (var p in _people)
                if (p.Heat <= CoolEnough && !(p == s.Last && tick < s.Lay + ThrownTicks) && !p.Body.Dead && p.Body.Goods is not { InRaid: true } && Vector3.Distance(p.Body.Feet, l.At[0]) is var d && d < near) (next, near) = (p, d);
            if (next != null) Take(l, next, tick);
        }
        e.Plan.Middle = s.Holder?.Body.Feet ?? l.At[0];
        if (tick % 10 != 0) return;
        // it has come as far as the point of its way that it is nearest to, and only its end is the end
        var way = e.Plan.Route;
        float far = MathF.Min(Reached(way, e.Plan.Middle, e.Done), e.Needed - 1f);
        if (Vector3.Distance(e.Plan.Middle, way[^1]) < There) far = e.Needed;
        e.Moved(far - e.Done);
        // whoever it has left behind goes home
        for (int i = l.Creatures.Count - 1; i >= 0; i--)
            if (l.Creatures[i] is var c && Flat(c.Body.Place, e.Plan.Middle) > e.Plan.Radius + 10f) { _fight.Remove(c.Body); Gone?.Invoke(c); l.Creatures.RemoveAt(i); }
    }

    static void Take(Live l, Person p, int tick) => (l.Shared.Holder, l.Shared.Last, l.Shared.Taken, l.Shared.Hurts, l.Things) = (p, p, tick, p.Body.Hurts, 0);

    /// <summary>Down where it is; over water or nothing back onto its way.</summary>
    void Lay(Live l, Vector3 at, int tick)
    {
        var s = l.Shared;
        bool lies = _fight.Solids.Ray(at + Vector3.UnitY, -Vector3.UnitY, 25f, out var hit) && hit.Normal.Y > 0.6f && !Guild.Depths.Within(at);
        l.At[0] = lies ? hit.Point : Along(l.Event.Plan.Route, l.Event.Done, out _);
        (s.Holder, s.Lay, l.Things) = (null, tick, 1);
        if (l.Event.Plan.Terms == BoxTerms.Fragile && ++s.Falls >= FragileFalls) l.Event.Lose();
    }

    /// <summary>To whoever one looks at whose hands are cool, a stranger as well; nobody there: ahead onto the ground.</summary>
    void Throw(Live l, Person from, int tick)
    {
        var body = from.Body;
        float yaw = body.Seat.State.Motor.ViewYaw, best = PassAngle;
        Person? to = null;
        foreach (var p in _people)
        {
            if (p == from || p.Heat > CoolEnough || p.Body.Dead || p.Body.Goods is { InRaid: true }) continue;
            var d = p.Body.Centre - body.Centre;
            float far = d.Length();
            if (far > PassReach || far < 0.1f) continue;
            float off = MathF.Abs(Maths.AngleBetween(yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees));
            if (far < 2.5f) off *= 0.3f;        // right beside one it does not take much looking
            if (off < best && !_fight.Solids.Ray(body.Centre, d / far, far, out _)) (best, to) = (off, p);
        }
        if (to != null)
        {
            l.Event.Helped(from.Who, Help.Stand, 2f, 0f, tick);
            Take(l, to, tick);
            return;
        }
        var way = Maths.Turn(yaw, Vector3.UnitZ);
        var hand = body.Feet + Vector3.UnitY * 1.5f;
        float reach = _fight.Solids.Ray(hand, way, ThrowReach + 0.5f, out var wall) ? MathF.Max(0f, wall.Far - 0.7f) : ThrowReach;
        Lay(l, hand + way * reach - Vector3.UnitY, tick);
    }

    /// <summary>Metres along a way to its point nearest to a place, or <paramref name="had"/> when all of it is too far off.</summary>
    static float Reached(Vector3[] way, Vector3 at, float had)
    {
        float best = OffWay, done = had, from = 0f;
        for (int i = 1; i < way.Length; i++)
        {
            var step = way[i] - way[i - 1]; float far = step.Length();
            if (far < 0.01f) continue;
            float t = Math.Clamp(Vector3.Dot(at - way[i - 1], step) / (far * far), 0f, 1f);
            if (Vector3.Distance(at, way[i - 1] + step * t) is var d && d < best) (best, done) = (d, from + t * far);
            from += far;
        }
        return done;
    }

    /// <summary>From each square to one that is a good run away, by the shortest way through the streets.</summary>
    public static IEnumerable<EventPlan> Hauls(Ways ways, IReadOnlyList<(string name, Vector3 at)> squares, float least = 200f, float most = 420f)
    {
        for (int i = 0; i < squares.Count; i++)
        {
            int from = ways.Near(squares[i].at, 20f);
            if (from < 0) continue;
            (int[] way, float far, string name)? best = null;
            for (int k = 0; k < squares.Count; k++)
            {
                if (k == i || Vector3.Distance(squares[i].at, squares[k].at) > most || ways.Near(squares[k].at, 20f) is var to && to < 0 || ways.Find(from, to, most * 1.3f) is not { } way) continue;
                float far = Long(ways, way);
                if (far >= least && far <= most && (best == null || far < best.Value.far)) best = (way, far, squares[k].name);
            }
            if (best is not { } b) continue;
            yield return new()
            {
                Name = $"The hot box, {squares[i].name}", Middle = ways.At[from], Radius = 60f, Rule = Twist.HotBox, Route = Array.ConvertAll(b.way, p => ways.At[p]),
                Stages = [new() { Goal = GoalKind.Haul, Amount = b.far, Fixed = true, Seconds = 100 + (int)(b.far * 0.6f), EndsIfLost = true, Words = $"Bring it to {b.name}" }, Strong(1200f)],
            };
        }
    }
}
