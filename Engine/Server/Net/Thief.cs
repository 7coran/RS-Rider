using System.Numerics;
using Sapien.City;
using Sapien.Combat;

namespace Sapien.Online;

/// <summary>
/// Where a thief runs: along the city's ways, away from whoever is after it, up on the roofs' boardwalks when one is in reach. It never strikes. Faster than
/// somebody who only sprints and slower than somebody who keeps their speed; with nobody near it stops for breath, so a chase lost is found again.
/// </summary>
/// <param name="ours">Where this server has the word; it turns round at the edge.</param>
public sealed class Thief(Fight fight, Ways ways, uint seed, Func<Vector3, bool>? ours = null)
{
    const float Run = 8.2f, Walk = 2f, Spurt = 13f, Afraid = 45f, Cornered = 7f;
    const int Hz = 60, SpurtTicks = 50, SpurtRest = 7 * Hz;
    int[] _way = [];
    int _next, _planned, _spurtUntil, _spurtAgain;
    uint _dice = seed | 1u;
    /// <summary>For tests: how far it has run, and how much of that on something high.</summary>
    public float Ran { get; private set; }
    /// <summary>It has just begun to run for its life.</summary>
    public bool Spurts(int tick) => tick < _spurtUntil;

    int Dice(int n) { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return (int)(_dice % (uint)n); }

    /// <summary>Metres a second along the ground.</summary>
    public Vector3 Step(Sparrer who, int tick)
    {
        var at = who.Body.Place;
        Body? after = null; float near = Afraid;
        foreach (var b in fight.Bodies)
            if (b.Seat != null && !b.Dead && !b.Untouchable && Vector3.Distance(b.Feet, at) is var d && d < near) (after, near) = (b, d);
        if (near < Cornered && tick >= _spurtAgain) (_spurtUntil, _spurtAgain) = (tick + SpurtTicks, tick + SpurtRest);
        bool ahead = after != null && _next < _way.Length && near < 14f && Vector3.Dot(Flat(after.Feet - at), Flat(ways.At[_way[_next]] - at)) > 0f;
        if (_next >= _way.Length || ahead && tick > _planned + 45) Plan(at, after, tick);
        if (ours != null && _next < _way.Length && !ours(ways.At[_way[_next]])) Plan(at, null, tick);
        // on to the next point, from the last one that is passed
        while (_next < _way.Length && Vector3.DistanceSquared(ways.At[_way[_next]] with { Y = 0f }, at with { Y = 0f }) < 0.5f) _next++;
        if (_next >= _way.Length || ours != null && !ours(ways.At[_way[_next]])) return default;
        var to = (ways.At[_way[_next]] - at) with { Y = 0f };
        float speed = tick < _spurtUntil ? Spurt : after != null ? Run : Walk, far = to.Length();
        Ran += speed / Hz;
        return to / far * MathF.Min(speed, far * Hz);
    }

    static Vector3 Flat(Vector3 v) => v with { Y = 0f };

    void Plan(Vector3 at, Body? after, int tick)
    {
        (_planned, _next) = (tick, 0);
        int here = ways.Near(at, 12f);
        if (here < 0) { _way = []; return; }
        // now and then up: a point well above that is not beyond whoever is after it
        for (int i = 0; i < 60; i++)
        {
            int up = Dice(ways.At.Length);
            var p = ways.At[up];
            if (p.Y < at.Y + 5f || Vector3.DistanceSquared(p, at) > 110f * 110f || after != null && Vector3.Distance(p, after.Feet) < Vector3.Distance(p, at)) continue;
            if (ways.Find(here, up, 200f) is not { Length: > 1 } way || after != null && Towards(way, at, after.Feet)) continue;
            _way = way;
            return;
        }
        _way = after != null ? ways.Away(here, after.Feet, 90f) : ways.Find(here, Neighbour(here), 60f) ?? [];
        // a dead end: past them
        if (after != null && _way.Length < 3) _way = ways.Find(here, Neighbour(here), 150f) ?? [];
    }

    bool Towards(int[] way, Vector3 at, Vector3 danger)
    {
        for (int i = 0; i < way.Length && Vector3.DistanceSquared(ways.At[way[i]], at) < 400f; i++) if (Vector3.DistanceSquared(ways.At[way[i]], danger) < 25f) return true;
        return false;
    }

    /// <summary>Some point a few dozen stretches off.</summary>
    int Neighbour(int p)
    {
        for (int i = 0; i < 25; i++) if (ways.First[p + 1] > ways.First[p]) p = ways.To[ways.First[p] + Dice(ways.First[p + 1] - ways.First[p])];
        return p;
    }
}
