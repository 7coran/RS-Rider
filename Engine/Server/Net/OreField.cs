using System.Numerics;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Player;
using Sapien.Skills;
using Sapien.World;

namespace Sapien.Online;

/// <summary>The rocks of a level that can be worked (<see cref="Ore"/>). They stand only while somebody is near. Tell it what the fight says.</summary>
public sealed class OreField
{
    /// <summary>A rock stands for whoever is this near, and is told of from half as far.</summary>
    public const float Seen = 70f;
    const int Hz = 60;

    sealed class Rock { public Vector3 At; public int Seed, Grade; public Body? Body; }
    sealed class Work { public int Strikes, Good, Last, Rests; public bool Met; }
    sealed class Stone : IMind { public void Slow(float f, float s) { } public void Pin(float s) { } public void Shove(Vector3 v) { } public void Break(int p) { } }

    readonly Fight _fight;
    readonly Rock[] _rocks;
    readonly List<(Body body, long who)> _people = [];
    readonly Dictionary<(long who, int rock), Work> _work = [];
    readonly List<(Body by, int rock, bool precise)> _struck = [];
    readonly List<Body> _standing = [];

    /// <summary>Those that stand now, for whoever shows them.</summary>
    public IReadOnlyList<Body> Standing => _standing;
    public int Count => _rocks.Length;

    public OreField(Fight fight, IReadOnlyList<Vector3> spots)
    {
        _fight = fight;
        _rocks = [.. spots.Select((at, i) => new Rock { At = at, Seed = i * 31 + 7, Grade = 1 + i % Ore.Grades })];
    }

    public void Join(Body body, long who) { body.Doings ??= new(); _people.Add((body, who)); }
    public void Leave(Body body) => _people.RemoveAll(p => p.body == body);
    public Vector3 At(int rock) => _rocks[rock].At;

    public void Hurt(Body by, Body who, in HitInfo info)
    {
        if (who.Kind != BodyKind.Rock) return;
        who.Health = who.MaxHealth;
        if (by?.Seat == null || info.Periodic) return;
        for (int i = 0; i < _rocks.Length; i++) if (_rocks[i].Body == who) { _struck.Add((by, i, info.Precise)); return; }
    }

    public void Step(int tick)
    {
        if (tick % Hz == 0) Stand((_fight.Twists & Twists.Twist.Ore) != 0);
        foreach (var r in _rocks) if (r.Body != null) r.Body.Spot = new() { Id = 1, Name = "Flaw", A = Ore.Flaw(r.Seed, r.Grade, tick), B = Ore.Flaw(r.Seed, r.Grade, tick), Radius = Ore.FlawRadius };
        foreach (var (by, i, precise) in _struck) Strike(by, i, precise, tick);
        if (_struck.Count > 0 || tick % 20 == 0) foreach (var (b, who) in _people) Tell(b, who, tick);
        _struck.Clear();
    }

    void Stand(bool on)
    {
        _standing.Clear();
        foreach (var r in _rocks)
        {
            bool near = false;
            if (on) foreach (var (b, _) in _people) near |= Vector3.DistanceSquared(b.Feet, r.At) < Seen * Seen && b.Goods is not { InRaid: true };
            if (near && r.Body == null)
            {
                r.Body = _fight.AddCreature(r.At, 0f, 100000, new Stone(), Side.Props);
                (r.Body.Shape, r.Body.Kind, r.Body.Worth, r.Body.Unpaid) = (BodyShape.Rock, BodyKind.Rock, LootSource.Boss, true);
            }
            else if (!near && r.Body != null) { _fight.Remove(r.Body); r.Body = null; }
            if (r.Body != null) _standing.Add(r.Body);
        }
    }

    void Strike(Body by, int rock, bool precise, int tick)
    {
        long who = 0;
        foreach (var p in _people) if (p.body == by) who = p.who;
        var r = _rocks[rock];
        if (who == 0 || r.Body == null) return;
        if (!_work.TryGetValue((who, rock), out var w)) _work[(who, rock)] = w = new();
        if (tick < w.Rests || w.Last != 0 && tick < w.Last + Ore.BetweenTicks) return;
        if (w.Strikes >= Ore.Strikes || tick > w.Last + Ore.LeaveTicks) (w.Strikes, w.Good) = (0, 0);
        // a blade strikes a whole arc: what counts is where its owner looked, at what they saw then
        if (!precise)
        {
            PlayerSim.AimRay(in by.Seat.State, in by.Seat.Input, out var from, out var way);
            int seen = (int)by.Seat.Input.InterpolationTick;
            precise = Ore.Meets(r.At, Ore.Flaw(r.Seed, r.Grade, seen > tick - Fight.MaxRewindTicks && seen <= tick ? seen : tick), from, way);
        }
        w.Strikes++;
        (w.Last, w.Met) = (tick, precise);
        if (precise) w.Good++;
        if (w.Strikes < Ore.Strikes) return;
        w.Rests = tick + Ore.RestTicks;
        if (by.Goods is not { } goods) return;
        goods.GiveShards(Rarity.Common, 1);
        if (w.Good >= Ore.Strikes / 2) goods.Did?.Invoke(Guild.Deed.OreWorked);
        foreach (var (rarity, count) in Ore.Pays(w.Good, r.Grade)) goods.GiveShards(rarity, count);
    }

    void Tell(Body b, long who, int tick)
    {
        var n = new OreNews();
        float near = Seen * Seen / 4f;
        for (int i = 0; i < _rocks.Length; i++)
        {
            var r = _rocks[i];
            if (r.Body == null || Vector3.DistanceSquared(b.Feet, r.At) is var d && d >= near) continue;
            near = d;
            var w = _work.GetValueOrDefault((who, i));
            bool old = w == null || w.Strikes < Ore.Strikes && tick > w.Last + Ore.LeaveTicks || w.Strikes >= Ore.Strikes && tick >= w.Rests;
            n = new() { Body = r.Body.Id, Seed = (short)r.Seed, Grade = (byte)r.Grade, Strikes = old ? (byte)0 : (byte)w!.Strikes, Good = old ? (byte)0 : (byte)w!.Good, Done = !old && w!.Strikes >= Ore.Strikes, Met = !old && w!.Met, LastTick = old ? 0 : w!.Last };
        }
        ref var told = ref b.Doings.News.Ore;
        if (Plain<OreNews>.Same(in told, in n)) return;
        told = n;
        b.Doings.Version++;
    }

    // ---------------------------------------------------------------- where they lie

    /// <summary>Open ground at the edges of things: greens, gates, building plots, and under the bridges, where the river's bed lies open. The same every time.</summary>
    public static List<Vector3> Spots(ISolids solids, IEnumerable<Place> places, int most = 60)
    {
        var all = new List<Vector3>();
        int n = 0;
        foreach (var p in places)
        {
            int want = p.Kind switch { "Bridge" => 2, "Green" => 3, "Gate" or "Raid" => 1, "GuildPlot" => 1, _ => 0 };
            if (want == 0) continue;
            float bearing = 137.5f * n++;
            for (int i = 0; i < 48 && want > 0 && all.Count < most; i++)
            {
                bearing += 97f;
                float far = 14f + i % 6 * 6f;
                Vector3 at;
                if (p.Kind == "Bridge")
                {
                    var from = p.At + Maths.Turn(bearing, new Vector3(0f, 0f, far)) + Vector3.UnitY * 2f;
                    if (!solids.Ray(from, -Vector3.UnitY, 40f, out var bed) || bed.Point.Y > p.At.Y - 3f || bed.Normal.Y < 0.85f) continue;
                    at = bed.Point;
                }
                else if (!EventGround.Ground(solids, p.At, bearing, far, out at)) continue;
                if (!Free(solids, at) || all.Exists(o => Vector3.DistanceSquared(o, at) < 25f * 25f)) continue;
                all.Add(at);
                want--;
            }
        }
        return all;
    }

    /// <summary>Room to walk round it, and the sky above.</summary>
    static bool Free(ISolids solids, Vector3 at)
    {
        if (solids.Ray(at + Vector3.UnitY * 0.5f, Vector3.UnitY, 25f, out _)) return false;
        for (int i = 0; i < 8; i++)
        {
            var way = Maths.Turn(i * 45f, Vector3.UnitZ);
            if (solids.Ray(at + Vector3.UnitY * 0.9f, way, 3f, out _)) return false;
            if (!solids.Ray(at + way * 2f + Vector3.UnitY * 1.2f, -Vector3.UnitY, 2.4f, out _)) return false;
        }
        return true;
    }
}
