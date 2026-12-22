using System.Numerics;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>
/// Creatures of the dungeon's kind on open ground: a level that brings a plan of itself (levels/NAME.plan.json, in the level's own coordinates)
/// can have groups come in and hold it. Everybody within the plan is their enemy; what they leave behind is what any enemy above ground leaves.
/// </summary>
sealed class FoeStreet : IFoePlace
{
    /// <summary>Metres round the plan within which players still count as there.</summary>
    const float Edge = 6f;

    public readonly FoeGround Ground;
    public readonly DungeonPlan Plan;
    readonly IReadOnlyList<Body> _players;
    readonly Vector3 _low, _high;
    readonly ISolids _solids;
    /// <summary>How well somebody can be seen there: 1 by day.</summary>
    public float Daylight = 1f;
    /// <summary>Called in the tick from which on groups can come (<see cref="FoeGround.Come"/>), and again after <see cref="Again"/>.</summary>
    public Action<FoeStreet>? Ready;
    /// <summary>Called every tick once they can come: for whoever decides when the next group does.</summary>
    public Action<int>? Each;
    bool _ready;

    public FoeStreet(DungeonPlan plan, Fight fight, IReadOnlyList<Body> players, ulong seed)
    {
        (Plan, _players, _solids) = (plan, players, fight.Solids);
        (_low, _high) = (new(float.MaxValue), new(float.MinValue));
        foreach (var a in plan.air) (_low, _high) = (Vector3.Min(_low, new(a.lo[0], a.lo[1], a.lo[2])), Vector3.Max(_high, new(a.hi[0], a.hi[1], a.hi[2])));
        (_low, _high) = (_low - new Vector3(Edge), _high + new Vector3(Edge, 200f, Edge));
        Ground = new(fight, this, fight.Solids, default, seed);
        Ground.Arrange(plan);
    }

    /// <summary>The plan beside a level's file, or null when it has none.</summary>
    public static DungeonPlan? PlanOf(string data, string level)
    {
        string file = Path.Combine(data, "levels", level + ".plan.json");
        return File.Exists(file) ? DungeonFile.ReadPlan(file) : null;
    }

    bool Within(Vector3 at) => Vector3.Min(at, _low) == _low && Vector3.Max(at, _high) == _high;

    void IFoePlace.Visitors(List<Body> into) { foreach (var p in _players) if (Within(p.Feet)) into.Add(p); }
    FoeGuest IFoePlace.Of(Body who) => new() { Here = true, Loud = 1f };
    bool IFoePlace.Holds(Vector3 at) => Within(at);
    float IFoePlace.Light(Vector3 at, ReadOnlySpan<Vector3> lanterns) => Daylight;
    bool IFoePlace.Turned(Body by) => false;
    bool IFoePlace.Tells(Body who) => true;
    void IFoePlace.Died(Body creature, MobKind kind, Vector3 at) { }

    /// <summary>Everybody goes, and the fight can be laid out afresh.</summary>
    public void Again() { Ground.Clear(); _ready = Ground.Foes != null; }

    public void Step(int tick)
    {
        if (Ground.Arrived())
        {
            _ready = true;
            // the plan here is cut from the level in boxes a hand's breadth wide: good enough to walk by, not to look through a market stall
            var solids = _solids;
            Ground.Foes!.World.Eyes = (a, b) => { var d = b - a; float l = d.Length(); return l < 0.01f || !solids.Ray(a, d / l, l, out _); };
        }
        if (Ground.Foes == null) return;
        Ground.See(tick);
        if (_ready) { _ready = false; Ready?.Invoke(this); }
        Each?.Invoke(tick);
        Ground.Step(tick);
    }
}
