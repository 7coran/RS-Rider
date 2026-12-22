using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Mobs;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>What creatures have to be told about somebody who is where they live.</summary>
struct FoeGuest
{
    /// <summary>Can be seen and hurt here now.</summary>
    public bool Here;
    /// <summary>Taken for one of their own.</summary>
    public bool Friend;
    /// <summary>Carries a light.</summary>
    public bool Lantern;
    /// <summary>How far their steps carry, 1 = as usual.</summary>
    public float Loud;
}

/// <summary>The place a <see cref="FoeGround"/> is in, as far as it differs from others: who is there, how light it is, what a death means.</summary>
interface IFoePlace
{
    /// <summary>Everybody who is there, dead or alive.</summary>
    void Visitors(List<Body> into);
    FoeGuest Of(Body who);
    /// <summary>What a player has summoned is there.</summary>
    bool Holds(Vector3 at);
    /// <summary>How well somebody standing there can be seen, 0 to 1.</summary>
    float Light(Vector3 at, ReadOnlySpan<Vector3> lanterns);
    /// <summary>One of the smugglers was hurt by them. True: that changed what they are taken for.</summary>
    bool Turned(Body by);
    void Died(Body creature, MobKind kind, Vector3 at);
    /// <summary>This player's game is told of the creatures here.</summary>
    bool Tells(Body who);
}

/// <summary>
/// Creatures of <see cref="FoeStage"/> somewhere in the world of a <see cref="Fight"/>, whether in the dungeon or on a street, given a plan of the place.
/// Players' steps, shots and light reach the creatures; a creature is a body in the fight, and its blows are the fight's.
/// </summary>
sealed class FoeGround
{
    /// <summary>Creatures know everybody by a seat: the first are for players, the rest for what players have summoned, which they see, hear and attack too.</summary>
    const int Seats = 16, BeastSeats = 12;
    /// <summary>Metres between two footsteps at a run and how far a quiet step carries.</summary>
    const float Stride = 2.3f, QuietStep = 4f;
    /// <summary>How well a player can be seen is worked out this often (ticks).</summary>
    const int LookEvery = 6;

    struct Seat
    {
        public Body? Who;
        public FoeGuest As;
        public Vector3 At;
        public float Walked, Falling, Light;
        public bool Grounded;
    }

    /// <summary>What the fight does to a creature, handed on to its mind.</summary>
    sealed class Mind(FoeStage stage, int foe, Vector3 origin) : IMind
    {
        public readonly int Foe = foe;
        public readonly FoeStage Stage = stage;
        void IMind.Slow(float fraction, float seconds) => Stage.Slow(Foe, fraction, seconds);
        void IMind.Pin(float seconds) => Stage.Pin(Foe, seconds);
        void IMind.Shove(Vector3 velocity) => Stage.Break(Foe, BreakRules.ControlPoints);      // they hold on to the floor, but it costs them their blow
        void IMind.Break(int points) => Stage.Break(Foe, points);
        bool IMind.Stands(ref HitboxFrame f, int tick)
        {
            if (!Stage.TryGet(Foe, out var s)) return false;
            Volumes(ref f, FoeShape.Of(in s, tick), s.Yaw, origin);
            return true;
        }
    }

    readonly Fight _fight;
    readonly IFoePlace _place;
    readonly ISolids _bullets;
    /// <summary>Where the plan's own zero lies in the world.</summary>
    readonly Vector3 _origin;
    readonly List<Body> _visitors = [];
    readonly Seat[] _seats = new Seat[Seats];
    readonly Thralls.Thrall?[] _beasts = new Thralls.Thrall?[BeastSeats];
    readonly float[] _padded = new float[BeastSeats];
    readonly Vector3[] _lanterns = new Vector3[Seats];
    readonly Dictionary<int, Body> _bodies = [];
    readonly Dictionary<int, ulong> _foughtBy = [];
    Task<FoeWorld>? _building;
    uint _seed;

    /// <summary>The creatures, once their ways through the plan have been worked out (a second or so).</summary>
    public FoeStage? Foes { get; private set; }
    /// <summary>What creatures do that others see or hear, in the world's coordinates; with the number of its body.</summary>
    public Action<FoeEvent, int>? Seen;
    /// <summary>How many there are, the dead who still lie there included.</summary>
    public int Count => _bodies.Count;

    /// <param name="bullets">What their shots stop at, in the plan's coordinates.</param>
    public FoeGround(Fight fight, IFoePlace place, ISolids bullets, Vector3 origin, ulong seed)
    {
        (_fight, _place, _bullets, _origin, _seed) = (fight, place, bullets, origin, (uint)seed | 1);
        fight.Watcher = new Ears(fight.Watcher, this);
        fight.Settled += Settled;
    }

    /// <summary>Everybody goes, and the ways through this plan are worked out in the background.</summary>
    public void Arrange(DungeonPlan plan)
    {
        Clear();
        Foes = null;
        uint seed = _seed += 2;
        _building = Task.Run(() => new FoeWorld(plan, Seats + BeastSeats, seed));
    }

    /// <summary>True in the one tick from which on creatures can come.</summary>
    public bool Arrived()
    {
        if (_building is not { IsCompleted: true }) return false;
        Foes = new FoeStage(_building.Result, _bullets);
        _building = null;
        return true;
    }

    /// <summary>A group comes in at a place and holds the ground within <paramref name="roams"/> metres of its home. Both in the world's coordinates.</summary>
    /// <param name="health">So many times their usual health: in the dungeon a blow or two decides, in the open a fight may last.</param>
    /// <param name="force">So many times their usual damage: the dungeon's is meant for people in armour, a few at a time.</param>
    public Squad? Come(ReadOnlySpan<MobKind> who, Vector3 at, Vector3 home, float roams, float yaw = 0f, float health = 1f, float force = 1f)
    {
        if (Foes == null || who.Length == 0) return null;
        var world = Foes.World;
        var squad = world.AddSquad(FoeCast.Of(who[0]).Faction, home - _origin, roams);
        for (int i = 0; i < who.Length; i++)
        {
            var (sin, cos) = MathF.SinCos(i * 2.4f);
            int id = world.Add(FoeCast.Of(who[i]), squad, at - _origin + new Vector3(cos, 0f, sin) * (i == 0 ? 0f : 1.2f + 0.3f * i), yaw).Id;
            _tough[id] = health;
            if (force != 1f) _force[id] = force;
        }
        return squad;
    }

    /// <summary>From a creature's volumes to the fight's.</summary>
    public static void Volumes(ref HitboxFrame f, in FoeShape s, float yaw, Vector3 o)
    {
        f.ViewDir = Maths.Look(yaw, 0f);
        f.Legs = new(o + s.LegsA, o + s.LegsB, s.LegsRadius);
        f.Torso = new(o + s.TrunkA, o + s.TrunkB, s.TrunkRadius);
        f.Head = new(o + s.TrunkB, o + s.TrunkB, s.TrunkRadius);
        f.Weak = s.Spot == 0 ? default : new(o + s.SpotA, o + s.SpotB, s.SpotRadius);
        (f.WeakFacing, f.WeakMinCos, f.WeakId) = (s.SpotFacing, s.SpotMinCos, s.Spot);
    }

    readonly Dictionary<int, float> _tough = [], _force = [];

    /// <summary>All of them gone.</summary>
    public void Clear()
    {
        foreach (var b in _bodies.Values) _fight.Remove(b);
        _bodies.Clear();
        _foughtBy.Clear();
        _tough.Clear();
        _force.Clear();
        Foes?.Clear();
    }

    /// <summary>The seat of a player among the creatures' enemies, or -1.</summary>
    public int SeatOf(Body? who)
    {
        if (who != null) for (int i = 0; i < Seats; i++) if (_seats[i].Who == who) return i;
        return -1;
    }
    /// <summary>Who has this seat among the creatures' enemies: a player, or a beast a player has summoned.</summary>
    public Body? Sits(int seat) => seat < 0 ? null : seat < Seats ? _seats[seat].Who : seat - Seats < BeastSeats ? _beasts[seat - Seats]?.Body : null;
    /// <summary>The body of a creature, by its number on the stage.</summary>
    public Body? BodyOf(int foe) => _bodies.GetValueOrDefault(foe);
    /// <summary>A creature as a player's game is told of it: by its body.</summary>
    public FoeState Told(in FoeState s, Body body) => s with { Id = (ushort)body.Id, Pos = body.Place };
    public bool Tells(Body who) => _place.Tells(who);

    // ---------------------------------------------------------------- a tick

    /// <summary>After <see cref="See"/>, and before the fight is settled.</summary>
    public void Step(int tick)
    {
        Foes!.Step(tick);
        foreach (ref readonly var e in Foes.Events) Happened(in e);
        foreach (ref readonly var s in Foes.States)
            if (_bodies.TryGetValue(s.Id, out var b)) (b.Place, b.Yaw, b.WindingUp) = (_origin + s.Pos, s.Yaw, s.State == MobState.Windup);
    }

    /// <summary>Where every player is, how well they show, and what their feet are to be heard doing.</summary>
    public void See(int tick)
    {
        var world = Foes!.World;
        _visitors.Clear();
        _place.Visitors(_visitors);
        for (int i = 0; i < Seats; i++)
        {
            ref var s = ref _seats[i];
            if (s.Who != null && _visitors.Contains(s.Who)) continue;
            if (world.Players[i].Here) world.Players[i].Here = false;       // one tick empty before anybody else may sit there
            else if (s.Who != null) { Foes.Forget(i); s = default; }
        }
        foreach (var who in _visitors)
            for (int i = 0; i < Seats && SeatOf(who) < 0; i++)
                if (_seats[i].Who == null) _seats[i] = new() { Who = who, At = who.Feet, Grounded = true };
        int lit = 0;
        foreach (ref var s in _seats.AsSpan())
        {
            if (s.Who == null) continue;
            s.As = _place.Of(s.Who);
            if (s.As.Lantern) _lanterns[lit++] = s.Who.Feet;
        }
        for (int i = 0; i < Seats; i++)
        {
            ref var s = ref _seats[i];
            if (s.Who == null) continue;
            var body = s.Who;
            ref var m = ref body.Seat.State.Motor;
            Vector3 at = body.Feet, v = m.Velocity, went = at - s.At, below = at - _origin;
            if ((tick + i) % LookEvery == 0) s.Light = _place.Light(at, _lanterns.AsSpan(0, lit));
            world.Players[i] = new PlayerView
            {
                Here = s.As.Here && !body.Dead, Pos = below, Vel = v, Yaw = m.ViewYaw, LightKnown = true, Light = s.Light, Friend = s.As.Friend,
                Tall = m.IsSliding(tick) ? 1.8f * GunnerRules.SlideHeight : 0f,
            };
            s.At = at;
            went.Y = 0f;
            float d = went.Length();
            if (d > 3f) { s.Walked = s.Falling = 0f; continue; }        // put somewhere else
            bool grounded = m.Grounded || m.OnWall;
            if (!grounded) s.Falling = MathF.Min(s.Falling, v.Y);
            else
            {
                float speed = new Vector2(v.X, v.Z).Length(), landing = s.Grounded ? 0f : StepNoise.Landing(-s.Falling, speed);
                if (landing > 0f) world.Noise(i, below, world.StepCarries(below) * s.As.Loud * landing);
                s.Falling = 0f;
                s.Walked += d;
                if (s.Walked >= Stride)
                {
                    s.Walked = 0f;
                    world.Noise(i, below, (speed > RaidLight.QuietSpeed ? world.StepCarries(below) * StepNoise.Speed(speed) : QuietStep) * s.As.Loud);
                }
            }
            s.Grounded = grounded;
        }
        SeeBeasts(tick);
    }

    void SeeBeasts(int tick)
    {
        var world = Foes!.World;
        var all = _fight.Thralls.All;
        for (int i = 0; i < BeastSeats; i++)
        {
            if (_beasts[i] is not { } b || !b.Body.Dead && InsideOf(b)) continue;
            if (world.Players[Seats + i].Here) world.Players[Seats + i].Here = false;       // one tick empty, as with players
            else { Foes.Forget(Seats + i); _beasts[i] = null; }
        }
        for (int k = 0; k < all.Count; k++)
        {
            if (all[k].Body.Dead || !InsideOf(all[k]) || Array.IndexOf(_beasts, all[k]) >= 0) continue;
            int free = Array.IndexOf(_beasts, null);
            if (free >= 0) (_beasts[free], _padded[free]) = (all[k], 0f);
        }
        for (int i = 0; i < BeastSeats; i++)
        {
            if (_beasts[i] is not { } b || b.Body.Dead || !InsideOf(b)) continue;
            var below = b.Body.Place - _origin;
            ref var p = ref world.Players[Seats + i];
            float light = p.Here && (tick + i) % LookEvery != 0 ? p.Light : _place.Light(b.Body.Place, default);
            p = new PlayerView { Here = true, Pos = below, Vel = b.Velocity, Yaw = b.Body.Yaw, LightKnown = true, Light = light, Friend = _seats[SeatOf(b.Owner)].As.Friend, Tall = b.Kind == BodyKind.Hound ? 0.9f : 0f };
            _padded[i] += b.Velocity.Length() / 60f;
            if (_padded[i] < Stride) continue;
            _padded[i] = 0f;
            world.Noise(Seats + i, below, world.StepCarries(below) * (b.Kind == BodyKind.Colossus ? 1.5f : 0.6f));
        }
    }

    bool InsideOf(Thralls.Thrall b) => _place.Holds(b.Body.Place) && SeatOf(b.Owner) is >= 0 and var s && _seats[s].As.Here;

    /// <summary>Something loud, by a player or what is theirs.</summary>
    public void Hear(int seat, Vector3 at, float carries) { if (seat >= 0) Foes?.Noise(seat, at - _origin, carries); }

    // ---------------------------------------------------------------- blows, both ways

    void Happened(in FoeEvent e)
    {
        var body = BodyOf(e.Foe);
        var o = _origin;
        switch (e.Kind)
        {
            case FoeEventKind.Came:
                int id = e.Foe;
                var traits = Foes!.World.Foes.Find(f => f.Id == id)!.Traits;
                body = _fight.AddCreature(o + e.At, 0f, (int)(traits.Health * (_tough.Remove(id, out float times) ? times : 1f)), new Mind(Foes, e.Foe, _origin));
                (body.Worth, body.Level) = (traits.Kind == MobKind.BellWarden ? LootSource.Boss : traits.Elite ? LootSource.Elite : LootSource.Creature, 1);
                (body.Tall, body.Wide, _) = FoeShape.Build(traits.Kind);
                _bodies[e.Foe] = body;
                break;
            case FoeEventKind.Gone:
                if (body != null) { _fight.Remove(body); _bodies.Remove(e.Foe); _foughtBy.Remove(e.Foe); _force.Remove(e.Foe); }
                break;
            case FoeEventKind.Died:
                int dead = e.Foe;
                if (body != null) _place.Died(body, Foes!.World.Foes.Find(f => f.Id == dead)?.Traits.Kind ?? MobKind.None, o + e.At);
                break;
            case FoeEventKind.Blow:
                int amount = _force.TryGetValue(e.Foe, out float force) ? Math.Max(1, (int)(e.Amount * force)) : e.Amount;
                if (e.Seat >= Seats)
                {
                    if (_beasts[e.Seat - Seats] is { } beast) _fight.Settle(body, beast.Body, amount, new HitInfo { Region = HitRegion.Torso, At = o + e.At });
                    break;
                }
                if (e.Seat < 0 || _seats[e.Seat].Who is not { } who || !_seats[e.Seat].As.Here) break;
                var way = who.Feet - (body?.Feet ?? who.Feet);
                _fight.Settle(body, who, amount, new HitInfo { Region = HitRegion.Torso, At = o + e.At, Way = Maths.Unit(way with { Y = 0f }) });
                if (e.To != default) who.Shove(e.To);
                break;
            case FoeEventKind.Healed: if (body is { Dead: false }) body.Health = Math.Min(body.MaxHealth, body.Health + e.Amount); break;
            case FoeEventKind.Burnt: if (body != null) _fight.Settle(null, body, e.Amount, new HitInfo { Region = HitRegion.Torso, At = body.Centre, Way = Vector3.UnitY, Periodic = true }); break;
        }
        if (Seen == null) return;
        var told = e with { At = o + e.At, To = e.Kind == FoeEventKind.Threw ? o + e.To : e.To };
        Seen(told, body?.Id ?? 0);
    }

    /// <summary>One that is meant for a party has more health the more of them fight it. The share it has left stays as it is.</summary>
    void Grow(Body who, int foe, int seat)
    {
        if (who.Dead || seat >= 64 || !Foes!.TryGet(foe, out var s) || FoeCast.Of(s.Kind) is not { PerPlayer: > 0f } traits) return;
        ulong had = _foughtBy.GetValueOrDefault(foe), now = had | 1ul << seat;
        if (had == now) return;
        _foughtBy[foe] = now;
        int most = (int)(traits.Health * (1f + traits.PerPlayer * (BitOperations.PopCount(now) - 1)));
        if (most <= who.MaxHealth) return;
        who.Health = Math.Max(1, (int)((long)who.Health * most / who.MaxHealth));
        who.MaxHealth = most;
    }

    void Settled(Body? by, Body who, int dealt, HitInfo info)
    {
        if (who.Mind is not Mind m || m.Stage != Foes) return;
        int seat = SeatOf(by);
        if (seat >= 0 && Foes.TryGet(m.Foe, out var s) && FoeCast.Of(s.Kind).Faction == Faction.Smugglers && _place.Turned(by!)) Foes.Player(seat).Friend = false;
        if (seat >= 0) Grow(who, m.Foe, seat);
        Foes.Health(m.Foe, who.Health / (float)who.MaxHealth, seat);
    }

    /// <summary>Passes everything on, and lets creatures hear what is loud and notice what only just missed them.</summary>
    sealed class Ears(IFightWatcher next, FoeGround under) : IFightWatcher
    {
        void Missed(Body by, Vector3 from, Vector3 to, Body? hit)
        {
            int seat = under.SeatOf(by);
            float far = Vector3.Distance(from, to);
            if (seat >= 0 && far > 0.1f) under.Foes?.Shot(seat, from - under._origin, (to - from) / far, far, hit?.Mind is Mind m ? m.Foe : -1);
        }

        public void ShotLeft(int number, in ShotLaunch shot, int tick)
        {
            next.ShotLeft(number, in shot, tick);
            float speed = shot.Velocity.Length();
            if (shot.Damage <= 0f || speed < 20f || under._fight.Find(shot.Who) is not { } by || under.SeatOf(by) < 0) return;
            var way = shot.Velocity / speed;
            Missed(by, shot.From, shot.From + way * (under._fight.Solids.Ray(shot.From, way, 60f, out var wall) ? wall.Far : 60f), null);
        }
        public void Round(Body by, Vector3 to, Body hit, int tick) { next.Round(by, to, hit, tick); Missed(by, by.Feet + Vector3.UnitY * PlayerSim.HandHeight, to, hit); }
        public void Noise(Body by, Vector3 at, float carries) { next.Noise(by, at, carries); under.Hear(under.SeatOf(by), at, carries); }

        public void ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick) => next.ShotEnded(number, at, normal, how, tick);
        public void Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick) => next.Hurt(by, who, amount, in info, marks, tick);
        public void Healed(Body by, Body who, int amount, int tick) => next.Healed(by, who, amount, tick);
        public void Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick) => next.Channelled(by, from, to, skill, untilTick, tick);
        public void Placed(int slot, in Placed thing, int tick) => next.Placed(slot, in thing, tick);
        public void Summon(Body by, string kind, int count, float seconds, Vector3 at) => next.Summon(by, kind, count, seconds, at);
        public void Command(Body by, Vector3 to) => next.Command(by, to);
        public void Sense(Body by, ushort skill, Vector3 at, Vector3 way) => next.Sense(by, skill, at, way);
        public void Twisted(Body by, Body who, Twists.FightMarks marks, int tick) => next.Twisted(by, who, marks, tick);
        public void CloseCall(Body who, int tick) => next.CloseCall(who, tick);
    }
}
