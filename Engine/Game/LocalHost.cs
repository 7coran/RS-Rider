using System.Numerics;
using Sapien.Accounts;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>
/// A server for one player inside the game itself, stepped by the player's own ticks. <c>up</c> and <c>down</c> hold news back by
/// so many ticks each way, to feel and test a line without having one.
/// </summary>
sealed class LocalHost : ILink, IFightWatcher
{
    const int Kept = 64;
    public readonly Fight Fight;
    readonly Body _me;
    readonly int _up, _down;
    readonly PlayerInput[] _inputs = new PlayerInput[Kept];
    readonly OwnNews[] _own = new OwnNews[Kept];
    readonly List<BodyNews>[] _seen = new List<BodyNews>[Kept];
    readonly Queue<Note> _notes = new();
    readonly Queue<(int tick, Goods goods)> _goods = new();
    public readonly Realm Realm;
    readonly Queue<(int tick, RaidGoods goods, RaidScene scene)> _raids = new();
    readonly Queue<(int tick, Doings doings)> _doings = new();
    readonly Queue<(int tick, Senses.SenseSlots news)> _senses = new();
    int _sent, _tick, _told, _goodsTold, _raidTold, _sceneTold, _doingsTold, _bankTold, _marketTold, _sensesTold;

    public LocalHost(ISolids solids, Vector3 at, float yaw, in PlayerKit kit, Twist rules, int up = 0, int down = 0, int start = 600, Roster? roster = null, Resident? who = null, string level = "", DungeonPlace? under = null)
    {
        (_up, _down, _sent, _tick, _told) = (up, down, start, start - up, start - up);
        for (int i = 0; i < Kept; i++) _seen[i] = [];
        Fight = new Fight(solids, this);
        MotorSimulation.Ziplines = new Fight.Ropes(Fight, []);
        Realm = new(Fight, at, yaw, rules, true, roster, under);
        Realm.FoeSeen = (ground, e, by) => { if (ground.Tells(_me)) Say(new() { Kind = NoteKind.Foe, Tick = _tick, By = by, Foe = e with { Foe = (ushort)by }, At = e.At }); };
        var home = at + Vector3.UnitY * 0.1f;
        var (from, facing) = who != null ? Realm.Place(who, level) ?? (home, yaw) : (home, yaw);
        _me = Fight.AddPlayer(from, facing, who != null ? Realm.Kit(who) : kit);
        (_me.Seat.Kit.Home, _me.Seat.Kit.HomeYaw) = (home, yaw);
        Realm.Crowd.Write = (to, letter) => { if (to == _me) _letters.Enqueue((_tick, letter.ToArray())); else _others?.Post(to, letter); };
        Realm.Join(_me, who);
    }

    Companions? _others;
    /// <summary>Made-up players round this one, to see and try what takes several.</summary>
    public void Accompany()
    {
        // made-up guilds are kept nowhere
        Realm.Crowd.Guilds = new(Realm.Crowd) { Sites = Realm.Crowd.Guilds.Sites, Descend = Realm.Crowd.Guilds.Descend };
        _others = new(Fight, Realm.Crowd, _me, _me.Feet, _me.Seat.State.Motor.ViewYaw);
    }

    readonly Queue<(int tick, byte[] letter)> _letters = new();
    public bool Write(ReadOnlySpan<byte> letter) { Realm.Crowd.Hear(_me, letter); return true; }
    public bool Read(out byte[]? letter)
    {
        bool any = _letters.TryPeek(out var l) && l.tick <= Arrived;
        letter = any ? _letters.Dequeue().letter : null;
        return any;
    }

    RaceStore? _store;
    /// <summary>Races are read from a file now, and written whenever something about them changed.</summary>
    public void Keep(RaceStore store) { store.Load(); _store = store; }

    public OwnNews First => new() { State = _me.Seat.State, Kit = _me.Seat.Kit, Health = _me.Health, MaxHealth = _me.MaxHealth };
    public int Me => _me.Id;
    public Body Player => _me;
    public Figure Figure { get; set; }
    public int StartTick => _tick + _up + 1;
    public void Dispose()
    {
        _store?.Save();
        MotorSimulation.Ziplines = null;
        Realm.Leave(_me);
        if (Realm.Roster?.Finish() == false) Console.Error.WriteLine("The last seconds of this character could not be saved");
    }

    public void Send(int tick, in PlayerInput input) => (_inputs[tick % Kept], _sent) = (input, tick);

    public void Poll()
    {
        while (_tick < _sent - _up) Step(++_tick);
    }

    void Step(int tick)
    {
        var seat = _me.Seat;
        seat.Input = _inputs[tick % Kept];
        seat.Step(tick, Fight.Solids);
        _others?.Step(tick, Fight.Solids);
        Realm.Step(tick);
        Fight.Step(tick);
        if (tick % 300 == 0) _store?.Save();
        if (_me.Goods.Version != _goodsTold) { _goodsTold = _me.Goods.Version; _goods.Enqueue((tick, _me.Goods.Goods)); }
        if (Realm.Under is { } under && _me.Goods.Raid is { } raid && (raid.Version != _raidTold || under.Zone.Version != _sceneTold))
        {
            (_raidTold, _sceneTold) = (raid.Version, under.Zone.Version);
            _raids.Enqueue((tick, raid.Mine, under.Zone.Scene));
        }
        if (_me.Doings.Version != _doingsTold) { _doingsTold = _me.Doings.Version; _doings.Enqueue((tick, _me.Doings.News)); }
        if (_me.Senses.Version != _sensesTold) { _sensesTold = _me.Senses.Version; _senses.Enqueue((tick, _me.Senses.Mine)); }
        _own[tick % Kept] = new() { Tick = tick, State = seat.State, Kit = seat.Kit, Race = (byte)Figure.Race, Woman = Figure.Female, Health = _me.Health, MaxHealth = _me.MaxHealth, Lost = _me.Twist.Lost, LostEnd = _me.Twist.LostEnd, DownEnd = _me.Twist.DownEnd };
        var all = _seen[tick % Kept];
        all.Clear();
        foreach (var t in Realm.Targets)
        {
            var raider = t is Sparrer s ? Sparrer.Read(s.Shows) : default;
            all.Add(new()
            {
                Id = t.Body.Id, Side = t.Body.Side, Feet = t.Body.Place, Velocity = t.Velocity, Yaw = t.Body.Yaw, Health = t.Body.Health, MaxHealth = t.Body.MaxHealth, Level = t.Body.Level, Grounded = t.Grounded,
                WideOpen = t.Body.Twist.WideOpen(tick), WindingUp = t.Body.WindingUp, Primed = t.Body.Rounds.Primed(tick), Raider = raider.look, Coils = raider.coils, Flies = raider.flies,
            });
        }
        if (Realm.Events != null)
            foreach (var b in Realm.Events.Stones()) all.Add(new() { Id = b.Id, Side = b.Side, Kind = b.Kind, Feet = b.Place, Yaw = b.Yaw, Health = b.Health, MaxHealth = b.MaxHealth, Level = b.Level, Grounded = true, WindingUp = b.WindingUp });
        _others?.See(all);
        foreach (var t in Fight.Thralls.All)
            all.Add(new() { Id = t.Body.Id, Side = t.Body.Side, Kind = t.Husk ? BodyKind.Person : t.Kind, Down = t.Husk, Race = t.Husk ? (byte)Figure.Race : (byte)0, Woman = t.Husk && Figure.Female, Figure = t.Husk ? Figure : default, Wears = t.Husk ? Sapien.Online.Outfit.Of(_me.Goods) : default, Feet = t.Body.Place, Yaw = t.Body.Yaw, Velocity = t.Velocity, Health = t.Body.Health, MaxHealth = t.Body.MaxHealth, Grounded = t.Grounded });
        foreach (var ground in Realm.FoeGrounds)
            if (ground.Foes is { } foes && ground.Tells(_me)) foreach (var s in foes.States)
                if (ground.BodyOf(s.Id) is { } b)
                    all.Add(new() { Id = b.Id, Side = b.Side, Feet = b.Place, Yaw = b.Yaw, Velocity = Maths.Turn(b.Yaw, new Vector3(0f, 0f, s.Ahead)), Health = b.Health, MaxHealth = b.MaxHealth, Grounded = true, Foe = ground.Told(in s, b) });
    }

    int Arrived => _tick - _down;

    public bool Own(out OwnNews news)
    {
        news = default;
        if (Arrived <= _told) return false;
        news = _own[++_told % Kept];
        return true;
    }

    public bool Owned(ref Goods goods)
    {
        bool any = false;
        while (_goods.TryPeek(out var g) && g.tick <= Arrived) { goods = g.goods; _goods.Dequeue(); any = true; }
        return any;
    }

    public bool Raided(ref RaidGoods goods, ref RaidScene scene)
    {
        bool any = false;
        while (_raids.TryPeek(out var r) && r.tick <= Arrived) { (goods, scene) = (r.goods, r.scene); _raids.Dequeue(); any = true; }
        return any;
    }
    public bool Banked(ref BankNews news)
    {
        if (_me.Goods.Bank is not { } bank || bank.Version == _bankTold) return false;
        (_bankTold, news) = (bank.Version, bank.Mine);
        return true;
    }
    public bool Marketed(ref Market.MarketNews news)
    {
        if (_me.Goods.Market is not { } market || market.Version == _marketTold) return false;
        (_marketTold, news) = (market.Version, market.Mine);
        return true;
    }
    public bool Heard(ref Doings doings)
    {
        bool any = false;
        while (_doings.TryPeek(out var d) && d.tick <= Arrived) { doings = d.doings; _doings.Dequeue(); any = true; }
        return any;
    }

    public bool Sensed(ref Senses.SenseSlots news)
    {
        bool any = false;
        while (_senses.TryPeek(out var s) && s.tick <= Arrived) { news = s.news; _senses.Dequeue(); any = true; }
        return any;
    }

    public bool Next(out Note note)
    {
        if (_notes.TryPeek(out note) && note.Tick <= Arrived) { _notes.Dequeue(); return true; }
        return false;
    }

    /// <summary>One tick behind the newest news, so that there are always two ticks to draw between.</summary>
    public double Shown(double ownTick) => ownTick - _up - _down - 1;

    public void Beside(in PlayerInput input, Vector3 at, ref Bystanders near) => Fight.Beside(_me, in input, at, ref near);

    public void See(double shown, List<BodyNews> into)
    {
        into.Clear();
        int b = Math.Min((int)Math.Ceiling(shown), Arrived), a = b - 1;
        float t = Math.Clamp((float)(shown - a), 0f, 1f);
        List<BodyNews> was = _seen[((a % Kept) + Kept) % Kept], now = _seen[((b % Kept) + Kept) % Kept];
        for (int i = 0; i < now.Count; i++)
        {
            var n = now[i];
            if (i < was.Count && was[i].Id == n.Id && Vector3.DistanceSquared(was[i].Feet, n.Feet) < 9f)
            {
                n.Feet = Vector3.Lerp(was[i].Feet, n.Feet, t);
                n.Yaw = Maths.LerpAngle(was[i].Yaw, n.Yaw, t);
            }
            into.Add(n);
        }
    }

    // ---- what the fight says

    void Say(in Note n) => _notes.Enqueue(n);
    static int Id(Body? b) => b?.Id ?? 0;
    void IFightWatcher.ShotLeft(int number, in ShotLaunch shot, int tick) => Say(new() { Kind = NoteKind.ShotLeft, Tick = tick, By = shot.Who, Number = number, Shot = shot, Skill = shot.Skill });
    void IFightWatcher.ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick) => Say(new() { Kind = NoteKind.ShotEnded, Tick = tick, Number = number, At = at, Way = normal, How = how });
    void IFightWatcher.Round(Body by, Vector3 to, Body hit, int tick) => Say(new() { Kind = NoteKind.Round, Tick = tick, By = Id(by), Who = Id(hit), At = to });
    void IFightWatcher.Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick) { Say(new() { Kind = NoteKind.Hurt, Tick = tick, By = Id(by), Who = who.Id, Amount = amount, At = info.At, Way = info.Way, Marks = marks, Periodic = info.Periodic, Skill = info.Skill }); Realm.Events?.Hurt(by, who, amount, in info, tick); Frighten(info.At, tick); }
    /// <summary>Whoever stands near a fight runs. One alarm for a while and a place: people who run already need no second.</summary>
    public void Frighten(Vector3 at, int tick)
    {
        const float Reach = 35f;
        if (tick < _alarmed + 300 && Vector3.DistanceSquared(at, _alarmAt) < Reach * Reach / 4) return;
        (_alarmed, _alarmAt) = (tick, at);
        Say(new() { Kind = NoteKind.Alarm, Tick = tick, At = at, Amount = (int)Reach });
    }
    int _alarmed = int.MinValue / 2; Vector3 _alarmAt;
    void IFightWatcher.Healed(Body by, Body who, int amount, int tick) { Say(new() { Kind = NoteKind.Healed, Tick = tick, By = Id(by), Who = who.Id, Amount = amount }); Realm.Events?.Healed(by, who, amount, tick); }
    void IFightWatcher.Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick) => Say(new() { Kind = NoteKind.Channelled, Tick = tick, By = Id(from), Who = to.Id, Skill = skill, End = untilTick });
    void IFightWatcher.Placed(int slot, in Combat.Placed p, int tick) => Say(new() { Kind = NoteKind.Placed, Tick = tick, By = Id(p.By), Number = slot, Thing = p.Kind, At = p.A, B = p.B, Start = p.Start, End = p.End, Skill = p.Skill });
    void IFightWatcher.Twisted(Body by, Body who, FightMarks marks, int tick) => Say(new() { Kind = NoteKind.Twisted, Tick = tick, By = Id(by), Who = Id(who), Twists = marks });
    void IFightWatcher.CloseCall(Body who, int tick) => Say(new() { Kind = NoteKind.Twisted, Tick = tick, By = who.Id, Twists = FightMarks.CloseCall });
    void IFightWatcher.Noise(Body by, Vector3 at, float carries) { }
    void IFightWatcher.Summon(Body by, string kind, int count, float seconds, Vector3 at) { }
    void IFightWatcher.Command(Body by, Vector3 to) { }
    void IFightWatcher.Sense(Body by, ushort skill, Vector3 at, Vector3 way) { }
}
