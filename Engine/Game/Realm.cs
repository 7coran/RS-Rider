using System.Numerics;
using Sapien.Accounts;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Online;
using Sapien.Player;
using Sapien.Twists;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// The game's own part of a server beside the fight: creatures, what players own, falling and standing up again. The same for a host
/// inside the game (<see cref="LocalHost"/>) and one far away (<see cref="GameServer"/>).
/// </summary>
sealed partial class Realm
{
    /// <summary>How long the fallen lie before they stand at their home again. A street made for one fight over and over lets them go sooner.</summary>
    public int DownTicks = 240;
    /// <summary>Ticks a body stands alone after its line went dead inside a dungeon or in a fight, for its player to come back to.</summary>
    const int AloneTicks = 60 * 60;
    public readonly Fight Fight;
    /// <summary>Keeps everybody's character; null in runs that keep nothing.</summary>
    public readonly Roster? Roster;
    /// <summary>Whether somebody steers this body, and what takes one out of the world.</summary>
    public Func<Body, bool> Steered = _ => true;
    public Action<Body> Drop = _ => { };
    readonly Dictionary<Body, int> _alone = [];
    readonly List<Body> _given = [];
    public readonly PlainPlaces Places;
    public readonly List<Walker> Targets = [];
    readonly bool _open;
    /// <summary>The races of this place, laid out by players.</summary>
    public readonly RaceGround Races = new();
    readonly LootFight _loot;
    readonly TradeHall _trades = new();
    /// <summary>Everybody here for each other: names, parties, talking.</summary>
    public readonly Social.Crowd Crowd = new();
    /// <summary>Events anybody can join; null until <see cref="Hold"/>.</summary>
    public EventGround? Events { get; private set; }
    readonly Vector3 _at;
    /// <summary>The extraction dungeon, where the level has one.</summary>
    public readonly Underworld? Under;
    /// <summary>Creatures above ground, where the level has a plan for them.</summary>
    public FoeStreet? Street { get; private set; }
    /// <summary>All places with creatures that have bodies, minds and blows of <see cref="FoeStage"/>.</summary>
    public readonly List<FoeGround> FoeGrounds = [];
    /// <summary>What such creatures do that others see or hear; with the number of the body.</summary>
    public Action<FoeGround, Dungeon.FoeEvent, int>? FoeSeen;
    /// <summary>The tracking skills: who walked where, who was loud, and what that tells whom.</summary>
    public readonly Senses.SenseWorld Senses;
    readonly List<Body> _players = [];
    public IReadOnlyList<Body> Players => _players;
    readonly Dictionary<Body, int> _diedAt = [];
    readonly Dictionary<Body, long> _who = [];
    /// <summary>The first so many of the targets are this place's own; events look after theirs.</summary>
    int _own;
    /// <summary>One more creature of this place's own.</summary>
    public void Settle(Walker w) => Targets.Insert(_own++, w);

    /// <summary>Not 0: chance falls the same way every time, for scripted runs (`-seed`).</summary>
    public static ulong Seed;
    static ulong Chance() => Seed == 0 ? (ulong)Random.Shared.NextInt64() : Seed = Seed * 6364136223846793005 + 1442695040888963407;
    /// <summary>Cores in a new character's purse, ten times as many marks, six pieces of gear in the bag and four things in the Locker, to try windows with (`-gift`). 0 = nothing, as in the game.</summary>
    public static int Gift;
    static void Endow(Loot.Belongings goods)
    {
        if (Gift <= 0) return;
        var rng = new Loot.LootRng(Chance());
        goods.Give(Loot.Item.Stack(Loot.ItemCatalog.EmberCore, Gift, Loot.Rarity.Rare));
        for (int i = 0; i < 6; i++) goods.Give(Loot.LootRoller.RollGear(ref rng, 10, (Loot.Rarity)(1 + i % 3), in goods.Goods.Gear));
        if (goods.Raid is not { } raid) return;
        raid.Mine.Marks += Gift * 10;
        raid.Mine.Locker.Set(0, Loot.Wounds.New(Loot.ItemCatalog.Salve));
        for (int i = 1; i < 4; i++) raid.Mine.Locker.Set(i, Loot.RaidRules.NewKit(Loot.ItemCatalog.WeaponId((Abilities.WeaponKind)(1 + i)), (Loot.Rarity)i));
    }
    static readonly long Began = System.Diagnostics.Stopwatch.GetTimestamp();
    /// <summary>Seconds, for those who knock.</summary>
    public static double Clock => System.Diagnostics.Stopwatch.GetElapsedTime(Began).TotalSeconds;

    /// <param name="open">Anybody here may switch rules on and off (<see cref="RuleList"/>).</param>
    public Realm(Fight fight, Vector3 at, float yaw, Twist rules, bool open, Roster? roster = null, DungeonPlace? under = null, Func<Vector3, bool>? ours = null)
    {
        (Fight, Roster) = (fight, roster);
        if (ours != null) Ours = ours;
        if (roster != null) roster.PlaceFor = b => b.Goods.Raid is { } raid && (raid.Mine.Inside || raid.Riding) ? (raid.Zone.Layout.Outside, raid.Zone.Layout.OutsideYaw) : _depths?.PlaceOf(b);
        if (roster != null) Crowd.Guilds = new(Crowd, roster.Guilds);
        _at = at;
        Crowd.Known = roster?.People;
        Crowd.WhereIs = b => Races.NameOf?.Invoke(b.Feet) ?? "";
        (_open, fight.Twists, fight.Scene) = (open, rules, PracticeGround.Scene(fight.Solids, at, yaw));
        _loot = new(fight);
        if (under != null && fight.Solids is TwoGrounds both) { Under = new(under, both, fight, Chance()); Add(Under.Ground); }
        Senses = new(fight, (ushort)Chance()) { Wet = Wet };
        if (PracticeGround.Race(fight.Solids, at, yaw, rules) is { } first && Ours(first.Gates[0].Foot)) Races.Add(first, [new() { Thousandths = PracticeGround.Par(first) }]);
        Places = Around(fight.Solids, at, yaw);
        (at, yaw) = PracticeGround.Yard(at, yaw);
        bool practice = !PracticeGround.IsSlice(fight.Solids);
        for (int i = 0; practice && i < 8; i++)
        {
            float aside = (i - 3.5f) * 4f, ahead = 14f + i % 3 * 6f;
            Vector3 from = On(fight.Solids, at, yaw, aside, ahead), to = On(fight.Solids, at, yaw, aside + (i % 2 == 0 ? 5f : 0f), ahead + (i % 2 == 0 ? 0f : 5f));
            if (!Ours(from)) continue;
            var t = new WalkingTarget(fight, from, to, i % 4 == 3 ? 0f : 2.5f + i % 3, 60 + 40 * (i % 3));
            (t.Body.Level, t.Body.Worth) = (1 + i, i == 3 ? LootSource.Boss : i % 3 == 1 ? LootSource.Elite : LootSource.Creature);
            Targets.Add(t);
        }
        for (int i = 0; practice && i < 3; i++)
        {
            var home = On(fight.Solids, at, yaw, (i - 1) * 9f, 34f + i % 2 * 5f);
            if (!Ours(home)) continue;
            var s = new Sparrer(fight, home, 120 + 60 * i, 14f, 77u + (uint)i);
            (s.Body.Level, s.Body.Worth, s.Look) = (2 + i, i == 2 ? LootSource.Elite : LootSource.Creature, (Events.RaiderLook)(1 + i));
            Targets.Add(s);
        }
        _own = Targets.Count;
        Races.Finished = (b, course, time, _) => { if (time < PracticeGround.Par(course)) b.Goods?.Did?.Invoke(Guild.Deed.RaceUnderPar); };
        Crowd.Guilds.Descend = Descend;
    }

    void Add(FoeGround ground) { FoeGrounds.Add(ground); ground.Seen = (e, by) => FoeSeen?.Invoke(ground, e, by); }

    /// <summary>Creatures can come onto this level from now on, or rather once <see cref="FoeStreet.Ready"/> is called.</summary>
    public FoeStreet Settle(Dungeon.DungeonPlan plan)
    {
        Street = new(plan, Fight, _players, Chance());
        Add(Street.Ground);
        DownTicks = 110;
        return Street;
    }

    /// <summary>The way down for a guild's expedition. Null until the first one goes, and where there is no dungeon to have it beside.</summary>
    DepthsRun? _depths;

    Guild.HouseResult Descend(long house, Guild.Expedition trip, IEnumerable<(Body, ulong)> people)
    {
        if (Fight.Solids is not TwoGrounds) return Guild.HouseResult.NothingThere;
        // its chambers are events of their own ground, so that it needs none in the town
        if (_depths == null)
        {
            var ground = Events ??= Ground([], int.MaxValue);
            _depths = new(Fight, ground) { Ended = Crowd.Guilds.Ended };
        }
        return _depths.Start(house, trip, people, _tick, Crowd.Guilds.Books.Now);
    }
    int _tick;

    /// <summary>For trying out (`-expedition WEEK`): one player goes down alone, for a guild that is not there.</summary>
    public void Explore(Body b, int week)
    {
        long now = Guild.HouseRules.WeekStart(week + 1);
        Guild.House.Found(1, 1, "One", "Nobody", now, out var h);
        for (int i = 0; i < 30; i++) h.Builders.Add(new() { Account = (ulong)i + 2, Week = week + 1, Full = 0xff, Given = 20 * Guild.HouseRules.Share });
        h.Laid = Guild.HouseRules.Total(Guild.HouseRules.Tiers);
        var trip = new Guild.Expedition(1, week);
        trip.Join(h, 2, 1, now);
        // makes the way down; one person is refused, so the second call takes whoever comes
        Descend(1, trip, [(b, 2)]);
        if (_depths == null) return;
        _depths.Start(1, trip, [(b, 2)], _tick, Crowd.Guilds.Books.Now, true);
        b.Seat.State = PlayerState.At(Guild.Depths.Before(1, 0, 0) with { X = Guild.Depths.Middle(1, 0).X }, 0f, in b.Seat.Kit);
    }

    /// <summary>The level's own houses: bank and auction hall, and the plots where guild houses stand.</summary>
    public void Open(Level level) { Places.Open(level); Crowd.Guilds.Sites = Plots(level); }
    public static Vector3[] Plots(Level level) => [.. level.Head.Places.Where(p => p.Kind == "GuildPlot").Select(p => p.At)];

    EventGround Ground(EventPlan[] plans, int firstTick)
    {
        var g = new EventGround(Fight, plans, firstTick, (uint)(Chance() >> 33) + 1) { Came = Targets.Add, Gone = w => Targets.Remove(w) };
        foreach (var p in _players) g.Join(p, _who[p]);
        return g;
    }

    /// <summary>From a tick on something happens now and then at the level's squares and greens, not where players come in.</summary>
    /// <param name="here">For trying out: only the one nearest to where players come in.</param>
    /// <param name="giant">Only giants, for the same.</param><param name="kind">Only those that begin with this goal.</param>
    public void Hold(Level level, int firstTick, bool here = false, bool giant = false, string? kind = null)
    {
        var plans = EventGround.Plans(Fight.Solids, level.Head.Places.Where(p => p.Kind is "Square" or "Green").Select(p => (p.Name, p.At)), _at, here ? 0f : 90f);
        string lives = System.IO.Path.ChangeExtension(level.Path, ".life.bytes");
        var city = File.Exists(lives) ? City.CityData.Read(lives) : null;
        if (city != null) plans = [.. plans, .. EventGround.Convoys(city, at => level.Head.Places.MinBy(p => Vector3.DistanceSquared(p.At, at))!.Name)];
        if (city != null) plans = [.. plans, .. EventGround.Hauls(city.Ways, [.. plans.Where(p => p.Rule == Twists.Twist.None).Select(p => (p.Name[(p.Name.IndexOf(',') + 2)..], p.Middle))])];
        plans = [.. plans.Where(p => Ours(p.Middle) && p.Route.All(Ours))];
        if (kind != null) plans = [.. plans.Where(p => p.Stages[0].Goal.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase))];
        if (kind != null) foreach (var p in plans) p.Least = 1;        // for trying out, also alone
        if (giant) plans = [.. plans.Where(p => p.Giant)];
        if (here && plans.Length > 0) plans = [plans.MinBy(p => Vector3.Distance(p.Middle, _at))!];
        Events = Ground(plans, firstTick);
        Events.Ore = new(Fight, OreField.Spots(Fight.Solids, level.Head.Places));
        Events.Ways = city?.Ways;
        Events.Ours = Ours;
        Events.Errands = new(Fight, Sapien.Events.Lamps.Of(level.Head.Name), Errands.Best(level.Head.Places).Where(p => Ours(p.at)), Events.Ways);
        Events.Trails = new(Fight, Sapien.Events.Trail.Of(level.Head.Name), level.Head.Places, Events.Ways, Sapien.Events.Lamps.Of(level.Head.Name));
        if (city != null) Events.Stand([.. EventGround.Strongboxes(city.Ways, [.. Errands.Best(level.Head.Places).Where(p => Ours(p.at))]).Where(p => p.Route.All(Ours))], [.. Events.Errands.Taken, .. Places.Chests, Places.Bench, .. Sapien.Events.Gallery.Of(level.Head.Name).Select(g => g.Start)]);
        if (city != null && Events.Strongposts == 0) Console.WriteLine("events: no room for a single strongbox");
        Events.Galleries = new(Fight, Sapien.Events.Gallery.Of(level.Head.Name));
        foreach (var p in _players) { Events.Ore.Join(p, _who[p]); Events.Errands.Join(p); Events.Trails.Join(p); Events.Galleries.Join(p, _who[p]); }
    }

    /// <summary>What somebody who comes in holds and where they stand: as they left, or null for somebody new, fallen or from another level.</summary>
    public static PlayerKit Kit(Resident who) => StartingKit.Of(who.Save.Class);
    public static (Vector3 at, float yaw)? Place(Resident who, string level) => !who.IsNew && who.Save.Health > 0 && who.Save.Level == level ? (who.Save.At, who.Save.Yaw) : null;

    /// <param name="who">Whose character this is; null = nobody's, and it is not kept.</param>
    public void Join(Body player, Resident? who = null)
    {
        long id = who?.Character ?? player.Id;
        Stand(player, id, who?.Save.Name);
        if (who != null) Roster!.Enter(who, player);
        Meet(player, who, id, who?.Save.Name);
    }

    /// <summary>They are part of everything here, and own what somebody new owns.</summary>
    void Stand(Body player, long id, string? name)
    {
        Races.Join(player, id);
        Events?.Join(player, id);
        Senses.Join(player);
        _who[player] = id;
        player.Goods = new(player, Places, Chance());
        player.Goods.Raid = new(player, Under?.Zone, Chance()) { Who = id, Name = name is { Length: > 0 } ? name : $"Stranger {id}" };
        Endow(player.Goods);
        _trades.Join(player);
        _players.Add(player);
    }

    /// <summary>The others hear of them. After the roster has them, which knows their guild.</summary>
    void Meet(Body player, Resident? who, long id, string? name, bool crossed = false) =>
        Crowd.Join(player, id, name is { Length: > 0 } ? name : "Traveller " + player.Id, (byte)(who?.Save.Class ?? 0), who?.Who.Id ?? 0, who?.Book.Contacts, crossed);

    /// <summary>The server is stopping. That is nobody's fault: whoever is inside a dungeon comes out alive next time, as after a crash.</summary>
    public bool Closing;

    /// <summary>While the body is still whole. Whoever goes from inside a dungeon has died there.</summary>
    public void Leave(Body player)
    {
        if (!Closing) player.Goods.Raid?.Gone();
        Depart(player);
        Roster?.Leave(player);
    }

    void Depart(Body player, bool crossing = false)
    {
        _trades.Leave(player);
        _depths?.Leave(player);
        Crowd.Leave(player, crossing);
        _players.Remove(player);
        Races.Leave(player);
        Events?.Leave(player);
        Senses.Leave(player);
        _who.Remove(player);
        _diedAt.Remove(player);
        _alone.Remove(player);
    }

    /// <summary>A line went dead: in a fight or a dungeon the body stays a while, so that pulling the plug saves nobody and a bad line costs nobody their life.</summary>
    public bool Stays(Body player)
    {
        if (player.Goods.Frozen || !player.Goods.InRaid && !player.Goods.InFight) return false;
        _alone[player] = 0;
        return true;
    }

    /// <summary>After the players have moved, before the fight is settled.</summary>
    public void Step(int tick)
    {
        _tick = tick;
        Events?.Step(tick);
        for (int i = 0; i < _own; i++) Targets[i].Step(tick, Fight.Solids);
        foreach (var p in _players)
        {
            if (_open) RuleList.Obey(Fight, in p.Seat.Input);
            if (!p.Dead) { _diedAt.Remove(p); continue; }
            p.Seat.Kit.Dead = true;
            if (!_diedAt.TryGetValue(p, out int at)) _diedAt[p] = tick;
            else if (tick > at + DownTicks)
            {
                _diedAt.Remove(p);
                p.Seat.Kit.Dead = false;
                p.Seat.State = PlayerState.At(p.Seat.Kit.Home, p.Seat.Kit.HomeYaw, in p.Seat.Kit);
                p.Health = p.MaxHealth;
            }
        }
        Races.Step(tick, Fight.Twists);
        _loot.Step(tick);
        _trades.Each = Fight.Each;
        _trades.Step(tick);
        Crowd.Step(tick);
        Under?.Step(tick);
        Street?.Step(tick);
        if (_depths is { } depths && Fight.Solids is TwoGrounds ground) { depths.Step(tick, Crowd.Guilds.Books.Now); ground.Depths.Follow(in depths.News); }
        Senses.Each = Fight.Each;
        Senses.Step(tick);
        foreach (var (b, since) in _alone)
        {
            if (since == 0) _alone[b] = tick;
            else if (Steered(b)) _alone.Remove(b);
            else if (tick > since + AloneTicks) _given.Add(b);
        }
        foreach (var b in _given) Drop(b);
        _given.Clear();
        Roster?.Step(tick, Clock);
    }

    bool Wet(Vector3 feet) => Under?.IsWater(feet) == true || Fight.Scene.Waters?.Top(feet.X, feet.Z, out float top) == true && feet.Y < top;

    /// <summary>A place on the ground, to the right of and ahead of another.</summary>
    public static Vector3 On(ISolids solids, Vector3 at, float yaw, float right, float ahead)
    {
        var p = at + Maths.Turn(yaw, new Vector3(right, 0f, ahead));
        return solids.Ray(p + Vector3.UnitY * 3f, -Vector3.UnitY, 12f, out var hit) && hit.Normal.Y > 0.7f ? hit.Point : p;
    }

    /// <summary>Three chests and a bench in sight of a place. The game works them out for itself, so they are not sent.</summary>
    public static PlainPlaces Around(ISolids solids, Vector3 at, float yaw)
    {
        if (PracticeGround.IsSlice(solids)) return new([], yaw, at - Vector3.UnitY * 100f);
        bool Open(Vector3 p) { var d = p - at; return !solids.Ray(at + Vector3.UnitY, Vector3.Normalize(d), d.Length() + 1f, out _); }
        Vector3 P(float right, float ahead) => On(solids, at, yaw, right, ahead);
        return new([.. new[] { P(-3f, 4f), P(-5f, 4f), P(-3f, 9f), P(3f, 9f), P(5f, 12f) }.Where(Open).Take(3)], yaw, P(6f, 4f));
    }
}
