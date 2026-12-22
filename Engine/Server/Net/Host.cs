using System.Diagnostics;
using System.Net;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Online;

/// <summary>Somebody who wants in. The game fills in who they are, or says no.</summary>
public sealed class Arrival
{
    /// <summary>What their game sent along: a sign-in ticket.</summary>
    public byte[] Ticket = [];
    internal Visitor? Who;
    /// <summary>
    /// Do they hold the seal that belongs to the ticket (<see cref="Papers.Seal"/>)? A ticket counts as used only after a yes. From then on
    /// the connection's key has the seal in it, so they know in turn that this server is the one the ticket is for.
    /// </summary>
    public bool Proves(ReadOnlySpan<byte> seal) => Who != null && Who.Proves(seal);
    public PlayerKit Kit;
    public Vector3 Place;
    public float Yaw;
    public int Party, Health = 100;
    public Worn Worn;
    /// <summary>With a yes: they are this body, which stands here already. Whoever steered it until now is sent away. Nothing else above counts then.</summary>
    public Body? TakeOver;
    /// <summary>With a yes: they do not come into the world yet, but talk to this first. Nothing else above counts then.</summary>
    public IDesk? Desk;
    /// <summary>There is no room for one more body.</summary>
    public bool Full { get; internal set; }
    /// <summary>With a no: what they are told. <see cref="Refusal.None"/> tells them nothing yet; they ask again four times a second.</summary>
    public Refusal Why = Refusal.NotAllowed;
    /// <summary>With a no: they are to knock there instead, by themselves, with this ticket.</summary>
    public IPEndPoint? GoTo;
    public byte[] Pass = [];
}

/// <summary>
/// The server's side: a <see cref="Fight"/> with players who come over the internet. Every tick it takes their input, moves them on all
/// threads, lets the game move its creatures, settles the fight and tells every player what they may know: their own mistakes, their own
/// numbers, and who and what is near, the near and the looked-at more often. Everything is called from one thread unless said otherwise.
/// </summary>
public sealed partial class Host : IFightWatcher, IDisposable
{
    public readonly Fight Fight;
    public readonly ISolids Solids;
    /// <summary>The tick that was last done.</summary>
    public int Tick { get; private set; } = 1000;

    /// <summary>May they come in? Called when somebody knocks; set nothing and they stand at the origin with bare hands.</summary>
    public Func<Arrival, bool> Admit = _ => true;
    public Action<Body>? Joined, Left;
    /// <summary>
    /// The line of this player went dead without a goodbye. Yes: their body stays, doing nothing, until they take it over
    /// (<see cref="Arrival.TakeOver"/>) or the game calls <see cref="Drop"/>.
    /// </summary>
    public Func<Body, bool>? Stays;
    /// <summary>Creatures and everything else of the game that moves: after the players, before the fight is settled.</summary>
    public Action<int>? Move;
    /// <summary>Hears of the fight too, beside the players: noises, summons, tracking, for the game's own rules.</summary>
    public IFightWatcher? Also;
    public IZiplineSet? Ropes;
    public int MostPlayers = 200;
    /// <summary>The highest number of bodies any server can have.</summary>
    public const int MostEver = Protocol.MostBodies;
    /// <summary>
    /// This server's name, told to whoever knocks: guests make a code for it and no other (<c>Accounts.GuestKey</c>). It is worked out from
    /// the server's key, so nobody can take it over. It stays the same as long as <see cref="Key"/> does.
    /// </summary>
    public ulong Name => Greeting.NameOf((_lasting ?? _fresh).Public);
    /// <summary>A key to be known again by, from <see cref="NewKey"/>. Keep it where nobody else reads it. Without one the name is new at every start.</summary>
    public byte[]? Key { init => _lasting = value != null ? new KeyHalf(value) : null; }
    public static byte[] NewKey() { using var half = new KeyHalf(); return half.Keep(); }
    /// <summary>Agreeing on a key with a newcomer takes a third of a thousandth of a second: at most so many a tick, taking turns by address. The others wait.</summary>
    public int NewcomersATick = 4;

    readonly IWire _wire;
    readonly Crew _crew;
    readonly int _most;
    readonly List<Guest> _guests = [];
    readonly Dictionary<SocketAddress, Guest> _byAddress = [];
    readonly Guest?[] _guestOf;
    readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    readonly KeyHalf _fresh = new();
    readonly KeyHalf? _lasting;
    /// <summary>Whose papers were read, by their cookie.</summary>
    readonly Dictionary<ulong, Visitor> _visitors = [];
    /// <summary>Cookies that a connection was made with. Never again: the same key would start twice.</summary>
    readonly HashSet<ulong> _spent = [];
    /// <summary>Knocks with a good cookie whose papers are not read yet.</summary>
    readonly List<(ulong cookie, uint salt, int whose, SocketAddress from, byte[] knock)> _waiting = [];
    readonly List<int> _served = [];
    double _servedAt = double.MinValue;
    /// <summary>When the next tick runs, on the clock of <see cref="Listen"/>.</summary>
    double _next;

    /// <param name="most">How many bodies there is room for, players, creatures and the neighbours' copies together.</param>
    public Host(IWire wire, ISolids solids, int threads = 1, int most = 2048)
    {
        if (most is < 2 or > Protocol.MostBodies) throw new ArgumentOutOfRangeException(nameof(most));
        (_wire, Solids, _crew, _most) = (wire, solids, new Crew(threads), most);
        Fight = new Fight(solids, this) { Each = _crew.For };
        Ropes = new Fight.Ropes(Fight, []);
        for (int i = 0; i < _looks.Length; i++) _looks[i] = new int[most * Look.Words];
        _deep = new bool[most];
        (_changed, _changedBefore, _generation, _rounds, _hidden, _feet) = (new int[most], new int[most], new int[most], new int[most], new bool[most], new Vector3[most]);
        _copyOf = new Copy?[most];
        _idAt = new int[most];
        (_who, _worn, _outfit) = (new Body?[most], new Worn[most], new int[most]);
        (_px, _py, _pz, _velocity, _seenAt) = (new float[most + 8], new float[most + 8], new float[most + 8], new Vector3[most], new Vector3[most]);
        Array.Fill(_px, Nowhere);
        (_looksBytes, _sudden) = (new int[most], new int[most]);
        (_hidAt, _born, _leftAt, _actTick, _act, _looksNews) = (new int[most], new int[most], new int[most], new int[most], new int[most], new int[most]);
        (_order, _place, _guestOf, _rows) = (new int[most], new uint[most], new Guest?[most], GC.AllocateArray<ulong>(most * Protocol.Kept * 4, true));
    }

    public int Players => _guests.Count;

    /// <summary>Where the time of a tick goes, smoothed over about a second.</summary>
    public Times Spent;
    /// <summary>
    /// When a tick takes nearly all the time there is, every player is told every second tick instead of every one. The world still runs
    /// sixty ticks a second and takes every input: far better than everybody in slow motion.
    /// </summary>
    public bool MayTakeTurns = true;
    public bool InTurns { get; private set; }
    /// <summary>How much of a sixtieth of a second a tick takes.</summary>
    double _took;
    int _turnsUntil;

    public struct Times
    {
        /// <summary>Milliseconds: taking in what came, moving players, the game's own part, settling the fight, making everybody's looks and packs, telling everybody.</summary>
        public double Listening, Moving, Game, Fighting, Looking, Telling;
        internal void Add(long listening, long moving, long game, long fighting, long looking, long telling)
        {
            static void Into(ref double at, long ticks) => at += (ticks * 1e3 / Stopwatch.Frequency - at) / 60;
            Into(ref Listening, listening); Into(ref Looking, looking);
            Into(ref Moving, moving); Into(ref Game, game); Into(ref Fighting, fighting); Into(ref Telling, telling);
        }
        public override readonly string ToString() => $"listening {Listening:F2} ms, moving {Moving:F2}, game {Game:F2}, fighting {Fighting:F2}, looks and packs {Looking:F2}, telling {Telling:F2}";
    }

    /// <summary>What everybody sees of this body besides where it is and what it does.</summary>
    /// <remarks>A player's <see cref="Worn.Dress"/> comes from what they own by itself (<see cref="Outfit"/>), once they own something.</remarks>
    public void Dress(Body b, in Worn worn) { if (Spot(b) is var spot and not 0) _worn[spot] = worn; }
    /// <summary>What <see cref="Dress"/> put on last, a player's gear included.</summary>
    public Worn WornBy(Body b) => _worn[SpotOf(b.Id)];

    /// <summary>The game's own four numbers for this player's eyes only.</summary>
    public void Tell(Body player, Worn.Four mine) { if (GuestOf(player) is { } g) _numbers[player.Id] = g.Numbers = mine; }
    readonly Dictionary<int, Worn.Four> _numbers = [];

    /// <summary>Tells whoever is near of something that happened, or whoever it names wherever they are. From <see cref="Move"/>; the tick is filled in.</summary>
    public void Say(Happening what) { what.Tick = Tick; _happened.Add(what); }

    /// <summary>Back on their feet, there.</summary>
    public void Revive(Body player, Vector3 at, float yaw)
    {
        player.Seat.Kit.Dead = false;
        player.Seat.State = PlayerState.At(at, yaw, in player.Seat.Kit);
        player.Health = player.MaxHealth;
    }

    public void SendAway(Body player) { if (GuestOf(player) is { } g) { Refuse(g.Address, g.Salt, Refusal.SentAway); Leave(g); } else Drop(player); }

    /// <summary>Takes a body that <see cref="Stays"/> out of the world.</summary>
    public void Drop(Body player)
    {
        if (!_alone.Remove(player)) return;
        Left?.Invoke(player);
        Fight.Remove(player);
    }

    /// <summary>The server stops.</summary>
    public void SendAllAway()
    {
        while (_guests.Count > 0) SendAway(_guests[^1].Body);
        while (_alone.Count > 0) Drop(_alone[^1]);
        _wire.Flush();
    }

    /// <summary>Whether somebody steers this body now.</summary>
    public bool Steered(Body player) => GuestOf(player) != null;

    /// <summary>
    /// This player goes on at another server: their game knocks there by itself, with this ticket. They leave here at once. The ticket
    /// is for the player alone: nobody else is told.
    /// </summary>
    public void SendOn(Body player, IPEndPoint to, ReadOnlySpan<byte> ticket)
    {
        if (GuestOf(player) is not { } g) { Drop(player); return; }
        SayWay(g.Address, Way(to, ticket, g.Line));
        Leave(g);
    }

    void SayWay(SocketAddress who, byte[] way)
    {
        _wire.Send(way, who);
        _sentOn[who] = (way, Tick + 20 * Protocol.TicksPerSecond);
    }

    static byte[] Way(IPEndPoint to, ReadOnlySpan<byte> ticket, Cipher line)
    {
        var way = new byte[Link.MostWay];
        var w = new BitWriter(way);
        w.U(Protocol.GoOn, 8); w.U(0, 32);
        Span<byte> address = stackalloc byte[16];
        to.Address.TryWriteBytes(address, out int n);
        w.U((uint)n, 5);
        foreach (byte b in address[..n]) w.U(b, 8);
        w.U((uint)to.Port, 16); w.U((uint)ticket.Length, 9);
        foreach (byte b in ticket) w.U(b, 8);
        return way[..line.Close(way, w.Finish())];
    }
    /// <summary>What to say again to somebody who was sent on and still talks to us.</summary>
    readonly Dictionary<SocketAddress, (byte[] way, int until)> _sentOn = [];
    readonly List<Body> _alone = [];

    Guest? GuestOf(Body b) => GuestAt(b.Id) is { } g && g.Body == b ? g : null;

    // ---------------------------------------------------------------- the clock

    /// <summary>Ticks at 60 a second until told to stop.</summary>
    public void Run(CancellationToken stop)
    {
        var watch = Stopwatch.StartNew();
        double Now() => watch.Elapsed.TotalSeconds;
        _next = Now();
        _origin = Stopwatch.GetTimestamp() - watch.ElapsedTicks;
        while (!stop.IsCancellationRequested)
        {
            double left;
            while ((left = _next - Now()) > 0)
            {
                if (left > 0.0004) _wire.Wait(Math.Min(left - 0.0002, 0.002));
                Listen(Now());
            }
            Step(Now());
        }
    }

    /// <summary>One tick, and says when the next is due. <see cref="Run"/> does this; a test does it in made-up time.</summary>
    public void Step(double now)
    {
        // the start, or the machine slept: carry on from here instead of running after the clock
        if (_next == 0 || now - _next > (_neighbours.Count > 0 ? 1 : 0.25)) _next = now;
        long begin = Stopwatch.GetTimestamp();
        Listen(now);
        Tick++;
        double due = _next;
        _next += 1.0 / Protocol.TicksPerSecond;

        long t0 = Stopwatch.GetTimestamp();
        _crew.For(_guests.Count, i =>
        {
            Bring(i, false);
            var g = _guests[i];
            g.Open(Tick, due);
            g.Prepare(Tick, Fight.Twists);
            MotorSimulation.Ziplines = Ropes;
            g.Body.Seat.Step(Tick, Solids);
        });
        foreach (var b in _alone)
        {
            float yaw = b.Seat.State.Motor.ViewYaw;
            b.Seat.Input = default;
            b.Seat.Input.SetYaw(yaw);
            MotorSimulation.Ziplines = Ropes;
            b.Seat.Step(Tick, Solids);
        }
        long t1 = Stopwatch.GetTimestamp();
        // before the game's own part: what that does and hurts is told as well
        _happened.Clear();
        _thingsNew.Clear();
        HearLetters();
        Move?.Invoke(Tick);
        long t2 = Stopwatch.GetTimestamp();
        Fight.Step(Tick);
        MeetNeighbours(now);
        long t3 = Stopwatch.GetTimestamp();
        ForgetAlarms();
        Publish();
        long told = Stopwatch.GetTimestamp();
        _crew.For(_guests.Count, i =>
        {
            Bring(i, true);
            var g = _guests[i];
            if (InTurns && (Tick + g.Body.Id & 1) != 0 && g.Greeted >= 0) TakeHappenings(g); else Tell(g);
        });
        Answer(now);
        _wire.Flush();
        long t4 = Stopwatch.GetTimestamp();
        Spent.Add(t0 - begin, t1 - t0, t2 - t1, t3 - t2, told - t3, t4 - told);
        // slow to change, so that players' clocks do not have to follow every moment
        _took += (Stopwatch.GetElapsedTime(begin, t4).TotalSeconds * Protocol.TicksPerSecond - _took) / 30;
        if (Tick >= _turnsUntil && InTurns != (InTurns ? _took > 0.55 : _took > 0.9) && MayTakeTurns) (InTurns, _turnsUntil) = (!InTurns, Tick + 300);
        for (int i = _guests.Count - 1; i >= 0; i--) 
        {
            var g = _guests[i];
            if (!g.Bye && now - g.HeardAt <= Protocol.Patience) continue;
            if (!g.Bye && Stays?.Invoke(g.Body) == true) { Forget(g); _alone.Add(g.Body); }
            else Leave(g);
        }
        if (_sentOn.Count > 0 && Tick % 60 == 0) foreach (var (who, (_, until)) in _sentOn) if (Tick > until) _sentOn.Remove(who);
        if (_visitors.Count > 0 && Tick % 60 == 0) foreach (var (cookie, who) in _visitors) if (now - who.At > Protocol.Patience) _visitors.Remove(cookie);
    }

    // ---------------------------------------------------------------- coming and going

    readonly byte[] _in = new byte[2048], _out = new byte[Greeting.Length];
    readonly SocketAddress _from = new(System.Net.Sockets.AddressFamily.InterNetwork);

    /// <summary>Takes in what has arrived. The more often, the better the players' clocks can be set.</summary>
    public void Listen(double now)
    {
        int n;
        while ((n = _wire.Receive(_in, _from)) > 0)
        {
            var r = new BitReader(_in, 0, n);
            uint kind = r.U(8);
            if (kind == Protocol.Hello) { Knock(ref r, n, now); continue; }
            if (kind == Protocol.Moved && !Follow(ref n, now)) continue;
            if (kind == Protocol.Wish) { Hear(n, now); continue; }
            if (_byAddress.TryGetValue(_from, out var g)) g.Post(_in.AsSpan(0, n), now);
            else if (_sentOn.TryGetValue(_from, out var on) && kind == Protocol.Input) _wire.Send(on.way, _from);
        }
        Serve(now);
    }

    /// <summary>
    /// A player whose address changed (from wifi to phone, or the router gave them another) keeps playing: whoever has their key and says something
    /// newer than all before is them. False when the packet has nothing more to say.
    /// </summary>
    bool Follow(ref int length, double now)
    {
        const int id = 4;
        length -= id;
        if (length < Cipher.Head + Cipher.Tag) return false;
        int who = BitConverter.ToInt32(_in, length);
        if (GuestAt(who) is not { } g) { HearAtDoor(who, length, now); return false; }
        if (g.Address.Equals(_from)) return true;
        // somebody else lives there, or an old packet that was held back on its way
        var packet = _in.AsSpan(0, length);
        if (_byAddress.ContainsKey(_from) || g.Line.Older(packet) || g.Line.Open(packet) == 0) return false;
        _byAddress.Remove(g.Address);
        g.Address = Address();
        g.HeardAt = now;
        _byAddress[g.Address] = g;
        return false;       // what they pressed comes again with their next packet
    }

    /// <summary>
    /// Somebody says hello. They first get a number to say back, so that nobody can fill the server with, or aim it at, addresses that
    /// are not their own; until then the server keeps nothing about them and answers with less than it got.
    /// </summary>
    void Knock(ref BitReader r, int length, double now)
    {
        uint version = r.U(16), salt = r.U(32);
        ulong said = r.L();
        if (length < 16) return;
        if (version != Protocol.Version) { Refuse(_from, salt, Refusal.OtherVersion); return; }
        if (length < Greeting.Length) return;
        ulong cookie = Cookie(salt);
        if (said != cookie)
        {
            var w = new BitWriter(_out);
            w.U(Protocol.Cookie, 8); w.U(salt, 32); w.L(cookie); w.U(_lasting != null ? 1u : 0, 8);
            foreach (byte b in _fresh.Public) w.U(b, 8);
            if (_lasting != null) foreach (byte b in _lasting.Public) w.U(b, 8);
            _wire.Send(_out.AsSpan(0, w.Finish()), _from);
            return;
        }
        if (_spent.Contains(cookie))
        {
            // said twice: the news is on its way, or the word of where to go on
            if (_sentOn.TryGetValue(_from, out var on)) _wire.Send(on.way, _from);
            else if (_callers.TryGetValue(_from, out var caller)) Say(caller);
            return;
        }
        if (_visitors.TryGetValue(cookie, out var who)) Meet(who, cookie, salt, now);
        else Wait(cookie, salt, _in.AsSpan(0, length));
    }

    void Wait(ulong cookie, uint salt, ReadOnlySpan<byte> knock)
    {
        // the address without its port
        var h = new HashCode();
        for (int i = 4; i < Math.Min(_from.Size, _from.Family == System.Net.Sockets.AddressFamily.InterNetwork ? 8 : 16); i++) h.Add(_from[i]);
        int whose = h.ToHashCode(), same = 0;
        foreach (var w in _waiting) { if (w.cookie == cookie) return; if (w.whose == whose) same++; }
        if (knock.Length > Greeting.Longest || same >= NewcomersATick * 16 || _waiting.Count >= NewcomersATick * 128) return;
        _waiting.Add((cookie, salt, whose, Address(), knock.ToArray()));
    }

    /// <summary>Reads the papers of a few who wait: first one of each address, then whoever came first.</summary>
    void Serve(double now)
    {
        if (_waiting.Count == 0 || now >= _servedAt && now - _servedAt < 0.9 / Protocol.TicksPerSecond) return;
        _servedAt = now;
        _served.Clear();
        for (int n = 0; n < NewcomersATick && _waiting.Count > 0; n++)
        {
            int next = Math.Max(0, _waiting.FindIndex(w => !_served.Contains(w.whose)));
            var (cookie, salt, whose, from, knock) = _waiting[next];
            _waiting.RemoveAt(next);
            _served.Add(whose);
            if (_visitors.Count >= 4096 || Visitor.Read(knock, salt, cookie, _fresh, _lasting) is not { } who) continue;
            _visitors[cookie] = who;
            from.Buffer.Span.CopyTo(_from.Buffer.Span);
            _from.Size = from.Size;
            Meet(who, cookie, salt, now);
        }
    }

    /// <summary>May they come in? Asked again as long as the game has told them nothing.</summary>
    void Meet(Visitor who, ulong cookie, uint salt, double now)
    {
        who.At = now;
        if (_byAddress.TryGetValue(_from, out var known)) Leave(known);
        var arrival = new Arrival { Ticket = who.Ticket, Who = who, Full = _guests.Count + _alone.Count >= MostPlayers, Kit = new PlayerKit { Motor = MotorSettings.Default, Loadout = AbilityLoadout.Empty } };
        if (!Admit(arrival))
        {
            if (arrival.GoTo is { } there)
            {
                using var line = Spend(cookie, who);
                SayWay(Address(), Way(there, arrival.Pass, line));
            }
            else if (arrival.Why != Refusal.None) Refuse(_from, salt, arrival.Why);
            return;
        }
        // they would not understand a word of a server that does not know their seal
        if (who.Sealed && !who.Proven) { Refuse(_from, salt, Refusal.BadTicket); return; }
        if (arrival.Desk is { } desk) { Receive(desk, Spend(cookie, who), now); return; }
        if (arrival.TakeOver is { } mine)
        {
            if (GuestOf(mine) is { } old) { Refuse(old.Address, old.Salt, Refusal.TakenOver); Forget(old); }
            _alone.Remove(mine);
            Seat(mine, Spend(cookie, who), salt, now);
            return;
        }
        if (arrival.Full) { Refuse(_from, salt, Refusal.Full); return; }

        var body = Fight.AddPlayer(arrival.Place, arrival.Yaw, in arrival.Kit, arrival.Party);
        if (Spot(body) is var spot && spot == 0) { Fight.Remove(body); Refuse(_from, salt, Refusal.Full); return; }
        body.Health = body.MaxHealth = arrival.Health;
        body.Seat.Input.SetYaw(arrival.Yaw);
        _worn[spot] = arrival.Worn;
        _numbers.Remove(body.Id);
        Seat(body, Spend(cookie, who), salt, now);
        Joined?.Invoke(body);
    }

    /// <summary>From now on whoever just knocked steers this body.</summary>
    void Seat(Body body, Cipher line, uint salt, double now)
    {
        var address = Address();
        var g = new Guest(body, address, line, salt, _most) { HeardAt = now, Numbers = _numbers.GetValueOrDefault(body.Id) };
        _guests.Add(g);
        _byAddress[address] = _guestOf[Spot(body)] = g;
        _sentOn.Remove(address);
    }

    /// <summary>A copy of where the last packet came from.</summary>
    SocketAddress Address()
    {
        var address = new SocketAddress(_from.Family);
        _from.Buffer.Span.CopyTo(address.Buffer.Span);
        address.Size = _from.Size;
        return address;
    }

    Cipher Spend(ulong cookie, Visitor who)
    {
        _visitors.Remove(cookie);
        // a new secret makes every cookie given out so far worthless, so they need not be remembered
        if (_spent.Count >= 100_000) { _spent.Clear(); _visitors.Clear(); _waiting.Clear(); RandomNumberGenerator.Fill(_secret); }
        else _spent.Add(cookie);
        return who.Line();
    }

    ulong Cookie(uint salt)
    {
        Span<byte> what = stackalloc byte[132], hash = stackalloc byte[32];
        BitConverter.TryWriteBytes(what, salt);
        int n = Math.Min(_from.Size, 128);
        _from.Buffer.Span[..n].CopyTo(what[4..]);
        HMACSHA256.HashData(_secret, what[..(4 + n)], hash);
        return BitConverter.ToUInt64(hash) | 1;
    }

    void Refuse(SocketAddress to, uint salt, Refusal why)
    {
        var w = new BitWriter(_out);
        w.U(Protocol.Refused, 8); w.U(salt, 32); w.U((uint)why, 8);
        _wire.Send(_out.AsSpan(0, w.Finish()), to);
    }

    /// <param name="keep">They may yet come back.</param>
    void Forget(Guest g, bool keep = false)
    {
        _guests.Remove(g);
        _byAddress.Remove(g.Address);
        _guestOf[SpotOf(g.Body.Id)] = null;
        foreach (var n in _neighbours) n.Forget(g.Body.Id);
        if (!keep) g.Line.Dispose();
    }

    void Leave(Guest g)
    {
        Forget(g);
        Left?.Invoke(g.Body);
        Fight.Remove(g.Body);
    }

    public void Dispose()
    {
        foreach (var g in _guests) g.Line.Dispose();
        _fresh.Dispose(); _lasting?.Dispose();
        _crew.Dispose(); _wire.Dispose();
    }

    // ---------------------------------------------------------------- what the fight tells

    readonly List<Happening> _happened = [];
    /// <summary>Whose the shots in the air are.</summary>
    readonly Dictionary<int, int> _flying = [];
    static int Id(Body? b) => b?.Id ?? 0;

    void IFightWatcher.ShotLeft(int number, in ShotLaunch s, int tick)
    {
        _flying[number] = s.Who;
        _happened.Add(new Happening { What = What.ShotLeft, Tick = tick, By = s.Who, Number = number, Skill = s.Skill, Weapon = s.Weapon, Style = s.Style, At = s.From, Way = s.Velocity, Gravity = s.Gravity, Seconds = s.Seconds, End = s.RopeFrom });
        Also?.ShotLeft(number, in s, tick);
    }
    void IFightWatcher.ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick)
    {
        _flying.Remove(number, out int by);
        _happened.Add(new Happening { What = What.ShotEnded, Tick = tick, By = by, Number = number, At = at, Way = normal, How = how });
        Also?.ShotEnded(number, at, normal, how, tick);
    }
    void IFightWatcher.Round(Body by, Vector3 to, Body hit, int tick)
    {
        if (by.Abroad == null && SpotOf(by.Id) is var spot and not 0) _rounds[spot]++;
        _happened.Add(new Happening { What = What.Round, Tick = tick, By = by.Id, Who = Id(hit), At = to });
        Also?.Round(by, to, hit, tick);
    }
    void IFightWatcher.Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick)
    {
        _happened.Add(new Happening { What = What.Hurt, Tick = tick, By = Id(by), Who = who.Id, Amount = amount, Skill = info.Skill, Region = info.Region, Marks = marks, Periodic = info.Periodic, At = info.At, Way = info.Way });
        if (FrightReach > 0) Frighten(info.At, FrightReach);
        Also?.Hurt(by, who, amount, in info, marks, tick);
    }
    void IFightWatcher.Healed(Body by, Body who, int amount, int tick)
    {
        _happened.Add(new Happening { What = What.Healed, Tick = tick, By = Id(by), Who = who.Id, Amount = amount, At = who.Feet });
        Also?.Healed(by, who, amount, tick);
    }
    void IFightWatcher.Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick)
    {
        _happened.Add(new Happening { What = What.Channelled, Tick = tick, By = Id(by), From = Id(from), Who = Id(to), Skill = skill, Until = untilTick, At = (from ?? by).Feet });
        Also?.Channelled(by, from, to, skill, untilTick, tick);
    }
    void IFightWatcher.Twisted(Body by, Body who, FightMarks marks, int tick)
    {
        _happened.Add(new Happening { What = What.Twisted, Tick = tick, By = Id(by), Who = Id(who), Twists = marks, At = (who ?? by).Feet });
        Also?.Twisted(by, who, marks, tick);
    }
    void IFightWatcher.CloseCall(Body who, int tick)
    {
        _happened.Add(new Happening { What = What.Twisted, Tick = tick, By = Id(who), Twists = FightMarks.CloseCall, At = who.Feet });
        Also?.CloseCall(who, tick);
    }
    void IFightWatcher.Placed(int slot, in Placed thing, int tick)
    {
        if (!_mirroring) foreach (var n in _neighbours) n.Tell(slot, in thing);
        while (_things.Count <= slot) _things.Add((default, 0));
        _thingsNew.Add(slot);
        _things[slot] = (new Thing { Kind = thing.Kind, Weapon = thing.Weapon, Skill = thing.Skill, By = Id(thing.By), Start = thing.Start, End = thing.End, A = thing.A, B = thing.B }, ++_thingNews);
        PackThing(slot);
        Also?.Placed(slot, in thing, tick);
    }
    void IFightWatcher.Noise(Body by, Vector3 at, float carries) => Also?.Noise(by, at, carries);
    void IFightWatcher.Summon(Body by, string kind, int count, float seconds, Vector3 at) => Also?.Summon(by, kind, count, seconds, at);
    void IFightWatcher.Command(Body by, Vector3 to) => Also?.Command(by, to);
    void IFightWatcher.Sense(Body by, ushort skill, Vector3 at, Vector3 way) => Also?.Sense(by, skill, at, way);
}
