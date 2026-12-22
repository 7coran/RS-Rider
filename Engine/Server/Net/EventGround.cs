using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Mobs;
using Sapien.Player;
using Sapien.Progression;
using Sapien.Skills;

namespace Sapien.Online;

/// <summary>
/// Events in the open, on the server: when and where one begins, its creatures and things to carry, who helped, what it pays. Tell it what the
/// fight says (<see cref="Hurt"/>, <see cref="Healed"/>), and <see cref="Step"/> it once a tick after the players have moved.
/// </summary>
public sealed partial class EventGround : IFightWatcher
{
    /// <summary>From here on players are told of it.</summary>
    public const float Told = 260f;
    /// <summary>Holding a place means standing this near to its middle; things carried are put down at half of it.</summary>
    public const float HoldRadius = 8f;
    const int MostCreatures = 24, EndTicks = 480, Hz = 60;
    static readonly MobProfile Way = Sparrer.Profile(24f, 24f, 6f);

    sealed class Person(Body body, long who) { public readonly Body Body = body; public readonly long Who = who; public Live? Carries; public float Heat; }
    sealed class Live
    {
        public int Id; public OpenEvent Event = null!; public readonly List<Sparrer> Creatures = []; public Sparrer? Strong; public Giant? Giant; public int Ended, Things, Helpers; public ThingPlaces At; public float Bearing; public Vector3 Start; public Shared Shared = new();
    }

    readonly Fight _fight;
    readonly EventPlan[] _plans;
    readonly EventClock _clock;
    readonly List<Person> _people = [];
    readonly Dictionary<Body, Person> _by = [];
    readonly List<Live> _live = [];
    readonly List<OpenEvent> _running = [];
    readonly List<(Body body, long who)> _here = [];
    readonly Vector3[] _spots = new Vector3[512];
    int _next, _lastId;
    uint _dice;

    /// <summary>A creature joined the world, or left it for good.</summary>
    public Action<Walker>? Came, Gone;
    /// <summary>Ticks of quiet between one event and the next.</summary>
    public int Quiet = 150 * Hz;
    /// <summary>Rocks to work, which need the same people and hear the same fight.</summary>
    public OreField? Ore { get; set; }
    /// <summary>The same for lamps and parcels.</summary>
    public Errands? Errands { get; set; }
    public Trails? Trails { get; set; }
    public Galleries? Galleries { get; set; }
    /// <summary>The streets, for thieves.</summary>
    public City.Ways? Ways { get; set; }
    /// <summary>Where this server has the word; null = everywhere.</summary>
    public Func<Vector3, bool>? Ours { get; set; }
    public IReadOnlyList<OpenEvent> Running => _running;

    public EventGround(Fight fight, EventPlan[] plans, int firstTick, uint seed = 1)
    {
        (_fight, _plans, _clock, _next, _dice) = (fight, plans, new EventClock(plans), firstTick, seed * 2654435761u | 1u);
    }

    public void Join(Body body, long who) { body.Doings ??= new DoingsBook(); _people.Add(_by[body] = new(body, who)); Ore?.Join(body, who); Errands?.Join(body); Trails?.Join(body); Galleries?.Join(body, who); }
    public void Leave(Body body) { _by.Remove(body); _people.RemoveAll(p => p.Body == body); Ore?.Leave(body); Errands?.Leave(body); Trails?.Leave(body); Galleries?.Leave(body); }

    float Dice() { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return (_dice & 0xFFFFFF) / (float)0x1000000; }

    // ---------------------------------------------------------------- what the fight says

    public void Hurt(Body by, Body who, int amount, int tick)
    {
        if (by == null || by == who) return;
        foreach (var l in _live)
        {
            if (l.Ended != 0) continue;
            if (l.Giant is { } giant && giant.Owns(who))
            {
                if (Whose(by) is { } helper && l.Event.Inside(by.Feet)) giant.Hurt(l.Event, by, who, helper.Who, amount, tick);
            }
            else if (Of(l, who) is { } beast)
            {
                if (Whose(by) is not { } p || !l.Event.Inside(by.Feet)) continue;
                // the strong one is the whole goal of its stage; the others only when all of them are
                bool counts = l.Event.Now.Goal is GoalKind.Slay or GoalKind.Chase && (l.Strong == null || beast == l.Strong);
                l.Event.Helped(p.Who, Help.Damage, amount, counts ? amount : 0f, tick);
            }
            else if ((Of(l, by) != null || l.Giant?.Body == by) && Whose(who) is { } hurt && !who.Dead) l.Event.Helped(hurt.Who, Help.Taken, amount, 0f, tick);
        }
    }

    public void Healed(Body by, Body who, int amount, int tick)
    {
        if (by == null || by == who || Whose(by) is not { } p || who.Seat == null) return;
        foreach (var l in _live) if (l.Ended == 0 && l.Event.Inside(who.Feet)) l.Event.Helped(p.Who, Help.Heal, amount, 0f, tick);
    }

    static Sparrer? Of(Live l, Body b) { if (b.Seat != null) return null; foreach (var c in l.Creatures) if (c.Body == b) return c; return null; }
    Person? Whose(Body b) => _by.GetValueOrDefault(b);

    void IFightWatcher.Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick) => Hurt(by, who, amount, in info, tick);
    public void Hurt(Body by, Body who, int amount, in HitInfo info, int tick) { Ore?.Hurt(by, who, in info); Galleries?.Hurt(by, who, in info, tick); Hurt(by, who, amount, tick); }
    void IFightWatcher.ShotLeft(int number, in ShotLaunch shot, int tick) { }
    void IFightWatcher.ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick) { }
    void IFightWatcher.Round(Body by, Vector3 to, Body hit, int tick) { }
    void IFightWatcher.Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick) { }
    void IFightWatcher.Placed(int slot, in Placed thing, int tick) { }
    void IFightWatcher.Noise(Body by, Vector3 at, float carries) { }
    void IFightWatcher.Summon(Body by, string kind, int count, float seconds, Vector3 at) { }
    void IFightWatcher.Command(Body by, Vector3 to) { }
    void IFightWatcher.Sense(Body by, ushort skill, Vector3 at, Vector3 way) { }

    // ---------------------------------------------------------------- a tick

    public void Step(int tick)
    {
        Ore?.Step(tick);
        Errands?.Step(tick);
        Trails?.Step(tick);
        Galleries?.Step(tick);
        Boxes(tick);
        if (tick >= _next && tick % (2 * Hz) == 0)
        {
            int n = 0;
            foreach (var p in _people) if (n < _spots.Length && !p.Body.Dead && p.Body.Goods is not { InRaid: true } && !Guild.Depths.Within(p.Body.Feet)) _spots[n++] = p.Body.Feet;
            _clock.Rules = Ways != null ? _fight.Twists : _fight.Twists & ~(Twists.Twist.Thieves | Twists.Twist.Convoy | Twists.Twist.HotBox);
            int pick = _clock.Pick(_spots.AsSpan(0, n), _running, tick);
            if (pick >= 0) Begin(_plans[pick], tick);
        }
        for (int i = _live.Count - 1; i >= 0; i--) Step(_live[i], tick);
        if (tick % (Hz / 3) == 0) foreach (var p in _people) Tell(p, tick);
        else foreach (var l in _live) if (l.Giant is { News: true }) { foreach (var p in _people) if (Vector3.DistanceSquared(p.Body.Feet, l.Event.Plan.Middle) < Told * Told) Tell(p, tick); }
        foreach (var l in _live) if (l.Giant != null) l.Giant.News = false;
    }

    /// <summary>Giants, their bells and rocks with ore: what stands and never walks.</summary>
    public List<Body> Stones() { _stones.Clear(); if (Ore != null) _stones.AddRange(Ore.Standing); foreach (var l in _live) l.Giant?.All(_stones); return _stones; }
    readonly List<Body> _stones = [];

    /// <summary>Starts one now, wherever it is.</summary>
    public OpenEvent Begin(EventPlan plan, int tick)
    {
        // these take their middle along, so they need a plan of their own
        if (plan.Stages[0].Goal is GoalKind.Chase or GoalKind.Ribbon or GoalKind.Convoy or GoalKind.Haul) plan = new() { Name = plan.Name, Middle = plan.Middle, Radius = plan.Radius, Seconds = plan.Seconds, Part = plan.Part, Rule = plan.Rule, Own = plan.Own, Strongbox = plan.Strongbox, Terms = plan.Terms, Route = plan.Route, Stages = plan.Stages };
        var l = new Live { Id = ++_lastId, Event = new OpenEvent(plan, tick), Bearing = Dice() * 360f, Start = plan.Middle };
        _live.Add(l);
        _running.Add(l.Event);
        if (!plan.Part && !plan.Own) _next = int.MaxValue;
        Stage(l, tick);
        return l.Event;
    }

    void Step(Live l, int tick)
    {
        foreach (var c in l.Creatures) c.Step(tick, _fight.Solids);
        if (l.Ended != 0)
        {
            if (tick < l.Ended + EndTicks) return;
            foreach (var c in l.Creatures) { _fight.Remove(c.Body); Gone?.Invoke(c); }
            l.Giant?.Gone();
            _live.Remove(l);
            _running.Remove(l.Event);
            if (!l.Event.Plan.Part && !l.Event.Plan.Own) _next = tick + Quiet;
            return;
        }
        var e = l.Event;
        if (tick % Hz == 0) Second(l, tick);
        if (e.Now.Goal == GoalKind.Chase && l.Strong is { Body.Dead: false } runs) e.Plan.Middle = runs.Body.Place;
        switch (e.Now.Goal)
        {
            case GoalKind.Carry or GoalKind.Unshell: Carry(l, tick); break;
            case GoalKind.Fires: Fires(l, tick); break;
            case GoalKind.Ribbon: Ribbon(l, tick); break;
            case GoalKind.Convoy: Convoy(l, tick); break;
            case GoalKind.Haul: Haul(l, tick); break;
        }
        if (l.Giant is { } giant)
        {
            _here.Clear();
            foreach (var p in _people) if (e.Inside(p.Body.Feet)) _here.Add((p.Body, p.Who));
            giant.Step(e, _here, l.Helpers, tick);
            if (giant.Open) (giant.Body.MaxHealth, giant.Body.Health) = (Math.Max(1, (int)MathF.Ceiling(e.Needed)), Math.Clamp((int)MathF.Ceiling(e.Needed - e.Done), 1, Math.Max(1, (int)MathF.Ceiling(e.Needed))));
        }
        if (l.Strong is { } s && !s.Body.Dead)
        {
            // it lasts exactly as long as its stage: more helpers, more of it
            s.Body.MaxHealth = Math.Max(1, (int)MathF.Ceiling(e.Needed));
            s.Body.Health = Math.Clamp((int)MathF.Ceiling(e.Needed - e.Done), 1, s.Body.MaxHealth);
        }
        if (!e.Step(tick)) return;
        if (e.State == EventState.Running) { Stage(l, tick); return; }
        l.Ended = tick;
        l.Things = 0;
        foreach (var c in l.Creatures) c.Leave();
        if (l.Giant is { } fallen) { fallen.Leave(); if (e.State == EventState.Won) fallen.Body.Health = 0; }
        foreach (var p in _people) if (p.Carries == l) p.Carries = null;
        if (!e.Plan.Part) foreach (var (who, medal) in e.Paid(tick)) if (_people.Find(p => p.Who == who) is { Body.Goods: { } goods } p)
        {
            Pay(p.Body, goods, medal, e.Plan.Terms == BoxTerms.Plain ? 1f : HarderPays);
            if (e.State == EventState.Won) goods.Did?.Invoke(l.Giant != null ? Guild.Deed.GiantFelled : Guild.Deed.EventWon);
        }
    }

    /// <summary>Experience as for so many creatures of one's own level, and a pile of one's own beside one. Its
    /// creatures pay nothing themselves: they keep coming, and would be the quickest way to a level there is.</summary>
    static void Pay(Body body, Belongings goods, Medal medal, float more = 1f)
    {
        int level = goods.Goods.Level;
        goods.AddXp((int)(XpCurve.KillXp(level) * (medal == Medal.Gold ? 25 : medal == Medal.Silver ? 15 : 6) * more));
        if (more > 1f && medal >= Medal.Silver) goods.GiveShards(Rarity.Rare, medal == Medal.Gold ? 2 : 1);
        // what lies on the floor of a dungeon belongs to the run
        if (!goods.InRaid) goods.Drop(medal == Medal.Gold ? LootSource.Boss : medal == Medal.Silver ? LootSource.Elite : LootSource.Creature, goods.EnemyLevel(level), body.Feet);
    }

    void Stage(Live l, int tick)
    {
        var now = l.Event.Now;
        if (l.Strong is { } was) { was.Leave(); l.Strong = null; }
        (l.Things, l.Shared) = (0, new());
        if (l.Event.Plan.Giant)
        {
            l.Giant ??= new(_fight, l.Event.Plan.Middle, _dice);
            l.Giant.Body.Level = Level(l);
            l.Giant.Stage(now.Goal == GoalKind.Slay, tick);
        }
        else if (now.Goal == GoalKind.Slay && now.Strong)
        {
            l.Strong = Add(l, (int)now.Amount, 34f, 4f, LootSource.Boss);
            l.Strong.Stays = true;
        }
        else if (now.Goal == GoalKind.Chase)
        {
            l.Strong = Add(l, (int)now.Amount, 0f, 6f, LootSource.Elite);
            (l.Strong.Stays, l.Strong.Look) = (true, RaiderLook.Climber);
            if (Ways != null) l.Strong.Runs = new(_fight, Ways, _dice, Ours);
        }
        if (now.Goal is GoalKind.Carry or GoalKind.Unshell)
        {
            l.Things = ThingPlaces.Size;
            for (int i = 0; i < l.Things; i++) l.At[i] = Spot(l, 16f, 30f);
        }
        else foreach (var p in _people) if (p.Carries == l) p.Carries = null;
        if (now.Goal == GoalKind.Haul) { (l.At[0], l.At[1], l.Things, l.Shared.Lay) = (l.Start, l.Event.Plan.Route[^1], 1, tick); foreach (var p in _people) p.Heat = 0f; }
        if (now.Goal == GoalKind.Ribbon) (l.At[0], l.Things, l.Shared.Lay) = (l.Start, 1, tick);
        if (now.Goal == GoalKind.Fires) for (int want = FiresFor(l.Event.Helpers(tick)); l.Things < want; l.Things++) l.At[l.Things] = Apart(l);
        Fill(l, tick);
    }

    void Second(Live l, int tick)
    {
        var e = l.Event;
        if (e.Now.Goal == GoalKind.Hold)
            foreach (var p in _people)
                if (!p.Body.Dead && Vector3.DistanceSquared(p.Body.Feet, e.Plan.Middle) < HoldRadius * HoldRadius) e.Helped(p.Who, Help.Stand, 1f, 1f, tick);
        Fill(l, tick);
    }

    /// <summary>Enough creatures for those who help, and not all of them at once.</summary>
    void Fill(Live l, int tick)
    {
        var now = l.Event.Now;
        if (now.Goal is GoalKind.Chase or GoalKind.Ribbon) { l.Helpers = l.Event.Helpers(tick); return; }
        int want = (int)MathF.Round(OpenEvent.Size(l.Helpers = l.Event.Helpers(tick)) * (now.Strong || l.Giant != null ? 1f : now.Goal == GoalKind.Slay ? 3f  : l.Event.Plan.Strongbox ? l.Event.Plan.Terms == BoxTerms.Hunted ? 4f : 2f : now.Goal == GoalKind.Haul ? 1.5f : 2f)) + (now.Goal == GoalKind.Haul ? 0 : 1), have = 0;
        foreach (var c in l.Creatures) if (c != l.Strong && !c.Left) have++;
        for (int i = 0; i < 3 && have < Math.Min(want, MostCreatures); i++, have++)
        {
            // along a river the next one comes from wherever there is a bank
            if (now.Goal == GoalKind.Convoy && !Bank(l, out l.Start)) return;
            Add(l, 130, 16f, 6f + Dice() * 9f, LootSource.Creature);
        }
    }

    Sparrer Add(Live l, int health, float damage, float far, LootSource worth)
    {
        var c = new Sparrer(_fight, Spot(l, far, far + 3f), health, damage, _dice, Way);
        (c.Body.Level, c.Body.Worth, c.Body.Unpaid) = (Level(l), worth, true);
        c.Look = worth == LootSource.Boss ? RaiderLook.Captain : (RaiderLook)(1 + l.Creatures.Count % 3);
        l.Creatures.Add(c);
        Came?.Invoke(c);
        return c;
    }

    /// <summary>The middle of the levels of those inside; the world meets everybody at their own level anyway.</summary>
    int Level(Live l)
    {
        int n = 0, sum = 0;
        foreach (var p in _people) if (p.Body.Goods != null && l.Event.Inside(p.Body.Feet)) (n, sum) = (n + 1, sum + p.Body.Goods.Goods.Level);
        return n > 0 ? sum / n : 1;
    }

    /// <summary>Open ground around the middle, each further round than the one before.</summary>
    Vector3 Spot(Live l, float from, float to)
    {
        if (l.Event.Now.Goal == GoalKind.Convoy) return l.Start;
        // for a strongbox they wait where it will come by: whoever only runs would leave them all behind
        var middle = l.Event.Plan.Strongbox && l.Event.Now.Goal == GoalKind.Haul ? Along(l.Event.Plan.Route, l.Event.Done + 26f, out _) : l.Event.Plan.Middle;
        if (middle != l.Event.Plan.Middle) (from, to) = (2f, 9f);
        for (int i = 0; i < 24; i++)
        {
            l.Bearing += 137.5f;
            // nothing free that far out: nearer
            float far = float.Lerp(from, to, Dice()) * (1f - i / 32f);
            if (Ground(_fight.Solids, middle, l.Bearing, far, out var at)) return at;
        }
        return middle;
    }

    /// <summary>A place to stand so far from a middle, seen from there.</summary>
    internal static bool Ground(ISolids solids, Vector3 middle, float bearing, float far, out Vector3 at)
    {
        at = middle;
        var way = Maths.Turn(bearing, Vector3.UnitZ);
        var eye = middle + Vector3.UnitY * 1.6f;
        if (solids.Ray(eye, way, far + 1f, out _) || !solids.Ray(eye + way * far + Vector3.UnitY * 2f, -Vector3.UnitY, 9f, out var hit) || hit.Normal.Y < 0.8f) return false;
        at = hit.Point;
        return MathF.Abs(at.Y - middle.Y) < 4f;
    }

    void Carry(Live l, int tick)
    {
        var middle = l.Event.Plan.Middle;
        foreach (var p in _people)
        {
            if (p.Carries != null && p.Carries != l) continue;
            if (p.Body.Dead) { p.Carries = null; continue; }
            var feet = p.Body.Feet;
            if (!l.Event.Inside(feet)) { p.Carries = null; continue; }
            if (p.Carries != null)
            {
                if (Vector3.DistanceSquared(feet, middle) > HoldRadius * HoldRadius / 4f) continue;
                p.Carries = null;
                if (l.Giant is { } giant) giant.Did(l.Event, p.Body, p.Who, GiantJob.Embers, tick); else l.Event.Helped(p.Who, Help.Deed, 1f, 1f, tick);
                continue;
            }
            for (int i = 0; i < l.Things && p.Carries == null; i++)
                if (Vector3.DistanceSquared(feet, l.At[i]) < 1.8f * 1.8f) (p.Carries, l.At[i]) = (l, Spot(l, 16f, 30f));
        }
    }

    // ---------------------------------------------------------------- what players are told

    void Tell(Person p, int tick)
    {
        Live? near = null;
        float nearest = Told;
        foreach (var l in _live) if (Vector3.Distance(l.Event.Plan.Middle, p.Body.Feet) is var d && d < nearest) (near, nearest) = (l, d);
        var n = new EventNews();
        if (near is { Event: var e })
        {
            var now = e.Now;
            n = new()
            {
                Id = near.Id, Middle = e.Plan.Middle, Radius = e.Plan.Radius, Goal = now.Goal, State = e.State, Medal = e.MedalOf(p.Who, near.Ended != 0 ? near.Ended : tick), Stage = (byte)Math.Min(e.StageAt + 1, e.Plan.Stages.Length),
                Stages = (byte)e.Plan.Stages.Length, Progress = (byte)(e.Progress * 200f), Inside = e.Inside(p.Body.Feet), People = (short)near.Helpers, Ends = near.Ended != 0 ? near.Ended : e.StageEnds,
                Name = ShortText.Of(e.Plan.Name), Words = ShortText.Of(now.Words), Things = (byte)near.Things, ThingsAt = near.At, Carries = p.Carries == near || near.Shared.Holder == p, Burns = near.Shared.Burns, Holder = near.Shared.Holder?.Body.Id ?? 0, Held = now.Goal == GoalKind.Haul ? e.Plan.Strongbox ? (byte)(FragileFalls - near.Shared.Falls) : (byte)(p.Heat * 20f) : (byte)Math.Min(255f, near.Shared.Held.GetValueOrDefault(p.Who)),
                Yaw = near.Shared.Yaw, Raiders = (byte)Math.Min(255, near.Shared.Raiders), Lies = near.Shared.Lies, Strong = near.Strong?.Body.Id ?? 0, Giant = near.Giant?.Tell(e, p.Body, tick) ?? default, Strongbox = e.Plan.Strongbox, Terms = e.Plan.Terms,
            };
        }
        Offers(p.Body, ref n, tick);
        ref var told = ref p.Body.Doings.News.Event;
        if (Plain<EventNews>.Same(in told, in n)) return;
        told = n;
        p.Body.Doings.Version++;
    }

    // ---------------------------------------------------------------- plans

    /// <summary>One event for every place wide and level enough, of several kinds in turn. Leaves out what is too near to <paramref name="quiet"/>.</summary>
    public static EventPlan[] Plans(ISolids solids, IEnumerable<(string name, Vector3 at)> places, Vector3 quiet, float apart = 90f)
    {
        var plans = new List<EventPlan>();
        int plain = 0, n = 0;
        foreach (var (name, at) in places)
        {
            if (Vector3.Distance(at, quiet) < apart || !solids.Ray(at + Vector3.UnitY * 2f, -Vector3.UnitY, 6f, out var floor)) continue;
            int open = 0;
            for (int i = 0; i < 24; i++) if (Ground(solids, floor.Point, i * 15f, i % 2 == 0 ? 12f : 18f, out _)) open++;
            if (open < 14) continue;
            var (title, stages) = Kinds[plain++ % Kinds.Length];
            plans.Add(new() { Name = $"{title}, {name}", Middle = floor.Point, Radius = 45f, Stages = stages });
            if (n % 3 == 0) plans.Add(Theft(name, floor.Point)); else if (n % 3 == 1) plans.Add(Beacons(name, floor.Point)); else plans.Add(Tag(name, floor.Point));
            n++;
            // room for a giant, above it too
            if (open >= 20 && !solids.Ray(floor.Point + Vector3.UnitY, Vector3.UnitY, 14f, out _)) plans.Add(Colossal(name, floor.Point));
        }
        return [.. plans];
    }

    /// <summary>One thief, no fight: it is about keeping up. Its place is wherever the thief is.</summary>
    public static EventPlan Theft(string name, Vector3 middle) =>
        new() { Name = $"Stop the thief, {name}", Middle = middle, Radius = 70f, Rule = Twists.Twist.Thieves, Stages = [new() { Goal = GoalKind.Chase, Strong = true, Amount = 1500f, Seconds = 270, EndsIfLost = true, Words = "It runs. Keep up and bring it down" }] };

    /// <summary>Three times the shell, three times the heart. A heart not finished in time closes again, and keeps its wounds.</summary>
    public static EventPlan Colossal(string name, Vector3 middle)
    {
        Stage shell = new() { Goal = GoalKind.Unshell, Amount = 3f, Seconds = 420, EndsIfLost = true, Words = "Open its shell: three jobs at once" };
        Stage heart = new() { Goal = GoalKind.Slay, Amount = 1200f, Seconds = 40, Again = true, Words = "It kneels. Strike the heart" };
        return new() { Name = $"The giant, {name}", Middle = middle, Radius = 45f, Giant = true, Rule = Twists.Twist.Giants, Seconds = 900, Stages = [shell, heart, shell, heart, shell, heart] };
    }

    internal static Stage Kill(float health, string words) => new() { Goal = GoalKind.Slay, Amount = health, Seconds = 240, Words = words };
    internal static Stage Strong(float health) => new() { Goal = GoalKind.Slay, Strong = true, Amount = health, Seconds = 240, EndsIfLost = true, Words = "Bring down their strongest" };
    internal static Stage Hold(float seconds) => new() { Goal = GoalKind.Hold, Amount = seconds, Seconds = 240, Words = "Hold the middle" };
    internal static Stage Carry(float things, string words = "Carry the crates to the middle") => new() { Goal = GoalKind.Carry, Amount = things, Seconds = 240, Words = words };

    static readonly (string title, Stage[] stages)[] Kinds =
    [
        ("Raiders", [Kill(1800f, "Drive them off"), Strong(1600f)]),
        ("Stolen goods", [Carry(8f), Hold(35f), Strong(1200f)]),
        ("Last line", [Hold(50f), Kill(1400f, "Drive them off"), Strong(1200f)]),
        ("Ambush", [Kill(1200f, "Break the ambush"), Carry(6f), Kill(1400f, "Drive off the rest")]),
    ];
}
