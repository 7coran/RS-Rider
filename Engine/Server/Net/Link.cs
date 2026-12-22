using System.Net;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Online;

public enum LinkState : byte { Joining, Playing, Refused, Lost,
    /// <summary>The server sends this player on: knock at <see cref="Link.GoTo"/> with <see cref="Link.Pass"/>.</summary>
    SentOn }

/// <summary>
/// A player's side. It runs the player's own ticks at once, just early enough that their input is at the server in time; puts them right
/// when the server saw something else; and shows everybody else a moment ago, where they really were. One thread.
///
///     link.Poll(now);                                                   // every picture: what has come
///     while (link.Due(now)) link.Step(now, input, pictures, ref ev);    // 60 a second
///     link.Show(now);                                                   // the moment this picture shows
///     link.Feet; link.InSight + link.Get; link.Next; link.Things        // what to draw
/// </summary>
public sealed partial class Link : IDisposable
{
    /// <summary>An input is said this many times, so that single lost packets cost nothing.</summary>
    internal const int Repeats = 4;
    /// <summary>Longest word of where to go on: an address and a ticket.</summary>
    internal const int MostWay = 32 + Protocol.MostTicket + Cipher.Tag;
    const int Past = 128;
    const double Tock = 1.0 / Protocol.TicksPerSecond;

    internal static readonly PlayerState Fresh = new() { Motor = MotorState.Initial, Gun = GunRules.Fresh };

    public LinkState State { get; private set; }
    public Refusal Refusal { get; private set; }
    /// <summary>Where to go on, and the ticket to show there, once <see cref="LinkState.SentOn"/>.</summary>
    public IPEndPoint? GoTo { get; private set; }
    public byte[] Pass { get; private set; } = [];
    /// <summary>My id in the fight, 0 before the first news.</summary>
    public int Me { get; private set; }
    /// <summary>The tick that <see cref="Step"/> runs next.</summary>
    public int Tick { get; private set; }
    public ref readonly PlayerState Mine => ref _mine;
    public ref readonly PlayerKit Kit => ref _kit.Now;
    /// <summary>My health, Rhythm and hits, as the server says.</summary>
    public ref readonly Private Private => ref _private.Now;
    /// <summary>All this player owns, once each time it changed.</summary>
    public bool Owned(ref Loot.Goods goods)
    {
        if (!_goodsNews) return false;
        (_goodsNews, goods) = (false, _goods.Now);
        return true;
    }

    /// <summary>This player's raid kit and run, and how it stands in the dungeon they are in or in front of, once each time something changed.</summary>
    public bool Raided(ref Loot.RaidGoods goods, ref Loot.RaidScene scene)
    {
        if (!_raidNews) return false;
        _raidNews = false;
        if (_raid != null) goods = _raid.Now;
        if (_run != null) scene = _run.Now;
        return true;
    }

    /// <summary>The trade this player is in or was asked for, once each time it changed.</summary>
    public bool Traded(ref Loot.TradeNews news)
    {
        if (!_tradeNews) return false;
        (_tradeNews, news) = (false, _trade!.Now);
        return true;
    }
    /// <summary>The newest word on the auction hall's page and the mailbox, once each.</summary>
    public bool Marketed(ref Market.MarketNews news)
    {
        if (!_marketNews) return false;
        (_marketNews, news) = (false, _market!.Now);
        return true;
    }
    /// <summary>What this player's senses and their party's have found, once each time it changed.</summary>
    public bool Sensed(ref Senses.SenseSlots news)
    {
        if (!_senseNews) return false;
        (_senseNews, news) = (false, _senses!.Now);
        return true;
    }
    /// <summary>The newest word on this account's bank, once each; from when they first come near one.</summary>
    public bool Banked(ref Loot.BankNews news)
    {
        if (!_bankNews) return false;
        (_bankNews, news) = (false, _bank!.Now);
        return true;
    }

    /// <summary>What there is to know of races and events, once each time it changed.</summary>
    public bool Heard(ref Courses.Doings doings)
    {
        if (!_doingsNews) return false;
        (_doingsNews, doings) = (false, _doings!.Now);
        return true;
    }

    /// <summary>How somebody of this kind is built, for aiming. Must be what the server uses.</summary>
    public Func<Side, ushort, BodyShape> ShapeOf = (_, _) => BodyShape.Person;

    /// <summary>The level's rails and water: the same as the server's <see cref="Fight.Scene"/>.</summary>
    public MoveScene? Scene;

    readonly IWire _wire;
    SocketAddress _server;
    readonly SocketAddress _from = new(System.Net.Sockets.AddressFamily.InterNetwork);
    readonly ISolids _solids;
    readonly Func<ulong, Papers> _papersFor;
    readonly Knocking _knocking;
    readonly byte[] _in = new byte[2048], _out = new byte[1200];
    readonly uint _salt;
    double _saidAt = double.MinValue, _heardAt = double.NaN, _knockedAt = double.NaN;

    public Link(IWire wire, SocketAddress server, ISolids solids, ReadOnlySpan<byte> ticket = default) : this(wire, server, solids, Always(ticket.ToArray())) { }

    static Func<ulong, Papers> Always(Papers papers) => papers.Ticket.Length <= Protocol.MostTicket ? _ => papers : throw new ArgumentException("ticket too long");

    /// <param name="papersFor">Gives the ticket, and the seal that belongs to it, once the server has said its name (<see cref="Host.Name"/>).</param>
    public Link(IWire wire, SocketAddress server, ISolids solids, Func<ulong, Papers> papersFor)
    {
        (_wire, _server, _solids, _papersFor) = (wire, server, solids, papersFor);
        _salt = (uint)System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue);
        _knocking = new Knocking(_salt);
        _world = new SeenWorld(this);
        _ropes = new HeardRopes(this);
    }

    /// <summary>The server's name, 0 before it has answered. The same as last time: it is the same server.</summary>
    public ulong ServerName => _knocking.Name;

    public Link(IPEndPoint server, ISolids solids, ReadOnlySpan<byte> ticket = default) : this(new UdpWire(), server.Serialize(), solids, ticket) { }

    // ---------------------------------------------------------------- packets

    /// <summary>Takes in everything that has come, and knocks until the server opens.</summary>
    public void Poll(double now)
    {
        _seenNow = now;
        if (double.IsNaN(_heardAt)) _heardAt = now;
        int n;
        while ((n = _wire.Receive(_in, _from)) > 0)
        {
            if (!_from.Equals(_server)) { AtDoor(n, now); continue; }
            var r = new BitReader(_in, 0, n);
            switch (r.U(8))
            {
                case Protocol.Cookie when State == LinkState.Joining && _knocking.Cookie(ref r, _papersFor):
                    // from the first knock: with a long way it is repeated before the answer is here, and whoever starts too late is put right at every tick
                    if (!double.IsNaN(_knockedAt)) _lead = Math.Clamp((int)Math.Ceiling((now - _knockedAt) / Tock) + 2, 3, 40);
                    _knockedAt = double.NaN;
                    _saidAt = double.MinValue;
                    break;
                case Protocol.Refused when r.U(32) == _salt: (State, Refusal) = (LinkState.Refused, (Refusal)r.U(8)); break;
                case Protocol.GoOn when State is LinkState.Joining or LinkState.Playing && Open(ref r, n):
                    if (ReadWay(ref r) is { } way) (GoTo, Pass, State) = (way.to, way.pass, LinkState.SentOn);
                    break;
                case Protocol.Crowd when State == LinkState.Playing && Open(ref r, n): int tick = (int)r.U(32); if (tick > _latest - 32) ReadPacks(ref r, tick); break;
                case Protocol.News when State is LinkState.Joining or LinkState.Playing && Open(ref r, n): _heardAt = now; Read(ref r, now); break;
            }
        }
        if (State == LinkState.Joining && now - _saidAt > 0.25) { if (_saidAt == double.MinValue && _knocking.Line == null) _knockedAt = now; _saidAt = now; _wire.Send(_knocking.Knock, _server); }
        if (State is LinkState.Joining or LinkState.Playing && now - _heardAt > Protocol.Patience) State = LinkState.Lost;
    }

    /// <summary>Where the server sends a player on to, and the ticket for there.</summary>
    internal static (IPEndPoint to, byte[] pass)? ReadWay(ref BitReader r)
    {
        var address = new byte[Math.Min((int)r.U(5), 16)];
        for (int i = 0; i < address.Length; i++) address[i] = (byte)r.U(8);
        int port = (int)r.U(16);
        var pass = new byte[r.U(9)];
        for (int i = 0; i < pass.Length; i++) pass[i] = (byte)r.U(8);
        if (r.Bad || address.Length is not (4 or 16) || pass.Length > Protocol.MostTicket) return null;
        return (new IPEndPoint(new IPAddress(address), port), pass);
    }

    /// <summary>Decrypts what came; <paramref name="r"/> then stands where it starts.</summary>
    bool Open(ref BitReader r, int length)
    {
        length = Line?.Open(_in.AsSpan(0, length)) ?? 0;
        r = new BitReader(_in, Cipher.Head, length);
        return length > 0;
    }

    /// <summary>The newest tick the server has told of.</summary>
    public int Latest => _latest;
    int _latest;
    uint _before;
    /// <summary>When the server last said that it hears me.</summary>
    double _answeredAt;
    readonly Heard<PlayerKit> _kit = new();
    readonly Heard<Private> _private = new();
    readonly ParcelIn<Loot.Goods> _goods = new();
    bool _goodsNews, _raidNews, _doingsNews, _tradeNews, _bankNews, _marketNews, _senseNews;
    ParcelIn<Loot.RaidGoods>? _raid;
    ParcelIn<Loot.RaidScene>? _run;
    ParcelIn<Courses.Doings>? _doings;
    ParcelIn<Loot.TradeNews>? _trade;
    ParcelIn<Loot.BankNews>? _bank;
    ParcelIn<Market.MarketNews>? _market;
    ParcelIn<Senses.SenseSlots>? _senses;

    void Read(ref BitReader r, double now)
    {
        int tick = (int)r.U(32), me = (int)r.U(Protocol.IdBits);
        float margin = r.U(10) is var early and not 511u ? ((int)(early << 22) >> 22) / 8f : float.NaN;
        bool missed = r.B(), wrong = r.B();
        if (r.Bad || _latest != 0 && (tick <= _latest - 32 || Got(tick))) return; // so old that nobody waits for it, or here twice
        bool first = _latest == 0;
        var truth = wrong ? Plain<PlayerState>.Read(ref r, in Fresh) : default;
        if (first && (!wrong || r.Bad)) return;
        int changed = tick + 1;
        if (r.B() && _kit.Read(ref r, tick, out int since)) { changed = since; NewKit(since); }
        if (r.B()) _private.Read(ref r, tick, out _);
        switch (r.U(4))
        {
            case 1: _goodsNews |= _goods.Read(ref r); break;
            case 2: _raidNews |= (_raid ??= new()).Read(ref r); break;
            case 3: _raidNews |= (_run ??= new()).Read(ref r); break;
            case 4: _doingsNews |= (_doings ??= new()).Read(ref r); break;
            case 5: _tradeNews |= (_trade ??= new()).Read(ref r); break;
            case 6: _bankNews |= (_bank ??= new()).Read(ref r); break;
            case 7: _marketNews |= (_market ??= new()).Read(ref r); break;
            case 8: ReadDoor(ref r); break;
            case 9: _fromServer.Read(ref r); break;
            case 10: _senseNews |= (_senses ??= new()).Read(ref r); break;
        }
        if (r.B()) { var (below, more) = Letters.In.ReadSaid(ref r); if (!r.Bad) _toServer.Confirm(below, more); }
        ReadAlarms(ref r);
        if (r.Bad || _kits.Count == 0) return;

        if (first || !float.IsNaN(margin)) _answeredAt = now;
        Heed(tick, margin, missed, now);
        if (first)
        {
            (Me, State, _mine) = (me, LinkState.Playing, truth);
            (_past[tick & Past - 1], _pastTick[tick & Past - 1]) = (truth, tick);
            // nothing was pressed in the ticks between the server's and ours
            for (int t = tick + 1; t < Tick; t++) { (_inputs[t & Past - 1], _pastTick[t & Past - 1], _near[t & Past - 1]) = (Idle(), t, default); Again(t); }
        }
        else if (wrong) Correct(tick, in truth);
        else if (changed < Tick) Replay(Math.Max(changed, Tick - Past / 2) - 1);

        ReadThings(ref r);
        ReadHappenings(ref r, tick);
        ReadBodies(ref r, tick);
        // only what was understood to the end is confirmed: the rest is told again
        if (!r.Bad) Confirm(tick);
    }

    bool Got(int tick) => tick == _latest || tick < _latest && (_before & 1u << _latest - tick - 1) != 0;

    void Confirm(int tick)
    {
        if (tick > _latest)
        {
            int by = tick - _latest;
            _before = _latest == 0 || by > 32 ? 0 : (by == 32 ? 0 : _before << by) | 1u << by - 1;
            _latest = tick;
        }
        else _before |= 1u << _latest - tick - 1;
    }

    // ---------------------------------------------------------------- my own ticks

    PlayerState _mine;
    readonly PlayerState[] _past = new PlayerState[Past];
    readonly PlayerInput[] _inputs = new PlayerInput[Past];
    /// <summary>Who was in my way on each of those ticks.</summary>
    readonly Bystanders[] _near = new Bystanders[Past];
    readonly int[] _pastTick = new int[Past];
    readonly List<(int since, PlayerKit kit)> _kits = [];
    readonly SeenWorld _world;
    readonly HeardRopes _ropes;
    double _next;
    int _target;
    Vector3 _off;
    double _offAt;

    /// <summary>How often I was put right, and by how much the last time, in metres.</summary>
    public int Corrections { get; private set; }
    public float LastCorrection { get; private set; }

    void NewKit(int since)
    {
        while (_kits.Count > 0 && _kits[^1].since >= since) _kits.RemoveAt(_kits.Count - 1);
        _kits.Add((since, _kit.Now));
        if (_kits.Count > 16) _kits.RemoveAt(0);
    }

    ref readonly PlayerKit KitAt(int tick)
    {
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_kits);
        int i = all.Length - 1;
        while (i > 0 && all[i].since > tick) i--;
        return ref all[i].kit;
    }

    /// <summary>For a game that keeps its own time instead of asking <see cref="Due"/>: how much faster or slower than sixty a second it should tick, so that input comes just in time.</summary>
    public double Pace => _seenNow < _hold ? 0 : _slewLeft > 0 ? 1 / (1 - _slew) : 1;

    /// <summary>Is it time for my next tick?</summary>
    public bool Due(double now) => State == LinkState.Playing && now >= _next;

    /// <summary>
    /// Runs and sends my next tick. The moment I see the others at goes with it by itself, unless the input says one already. While the ground around me is not loaded
    /// (<see cref="ISolids.Ready"/>), give an empty input.
    /// </summary>
    /// <param name="pictures">Told what my skills do, at once and only the first time; may be null.</param>
    public void Step(double now, PlayerInput input, ISkillWorld? pictures, ref PlayerEvents ev)
    {
        TuneClock();
        TuneView(now);
        Show(now);
        StepFar();
        if (input.InterpolationTick == 0)
        {
            // said in 255ths of a tick, so aimed at in 255ths of a tick
            input.InterpolationTick = (uint)Math.Max(1, (int)Math.Floor(View) + 1);
            int part = Math.Clamp((int)((View - (input.InterpolationTick - 1)) * 255), 1, 255);
            input.InterpolationFractionPacked = (ushort)(part * 257);
            View = input.InterpolationTick - 1 + part / 255.0;
        }

        _target = input.Target;
        int k = Tick & Past - 1;
        (_inputs[k], _pastTick[k]) = (input, Tick);
        Beside(in input, _mine.Position, ref _near[k]);
        ev = default;
        MotorSimulation.Ziplines = _ropes;
        _world.Pictures = pictures ?? NoSkillWorld.Instance;
        PlayerSim.Step(ref _mine, input, in KitAt(Tick), Me, Tick, _solids, _world, true, ref ev, Scene, in _near[k]);
        _past[k] = _mine;
        Say();
        Tick++;
        _next += Tock;
        if (_slewLeft > 0) { _next -= _slew * Tock; _slewLeft--; }
        if (now - _next > 0.25) _next = now; // stood still for a while: do not run after it
    }

    /// <summary>Nothing pressed, looking on.</summary>
    PlayerInput Idle() { var i = default(PlayerInput); i.SetYaw(_mine.Motor.ViewYaw); return i; }

    void Say()
    {
        bool moved = _seenNow - _answeredAt > Protocol.MayHaveMoved;
        var w = new BitWriter(_out);
        w.U(moved ? Protocol.Moved : Protocol.Input, 8); w.U(0, 32); w.U((uint)Tick, 32); w.U((uint)_latest, 32); w.U(_before, 32);
        w.U(Plain<PlayerState>.Hash(in _mine), 16);
        SayLetter(ref w);
        var before = default(PlayerInput);
        var eye = default(Mm);
        for (int i = 0; i < Repeats; i++)
        {
            int t = Tick - i, k = t & Past - 1;
            var one = _pastTick[k] == t ? _inputs[k] : before;
            InputWire.Write(ref w, in one, in before, t, eye);
            before = one;
            eye = one.EyeMm();
        }
        int end = w.Finish();
        if (_door != null) SayAtDoor(end);
        int n = Line!.Close(_out, end);
        if (moved) { BitConverter.TryWriteBytes(_out.AsSpan(n), Me); n += 4; }
        _wire.Send(_out.AsSpan(0, n), _server);
    }

    void Again(int t)
    {
        var ev = default(PlayerEvents);
        int k = t & Past - 1;
        MotorSimulation.Ziplines = _ropes;
        PlayerSim.Step(ref _mine, _inputs[k], in KitAt(t), Me, t, _solids, NoSkillWorld.Instance, false, ref ev, Scene, in _near[k]);
        _past[k] = _mine;
    }

    /// <summary>From how I was after that tick, everything since once more.</summary>
    void Replay(int after)
    {
        if (_pastTick[after & Past - 1] != after) return;
        var before = _mine.Position;
        _mine = _past[after & Past - 1];
        for (int t = after + 1; t < Tick; t++) Again(t);
        var by = before - _mine.Position;
        LastCorrection = by.Length();
        // what is seen glides over; a leap (sent home, a gate) is a leap
        _off = LastCorrection > 3f ? default : _off + by;
    }

    void Correct(int tick, in PlayerState truth)
    {
        int k = tick & Past - 1;
        if (tick >= Tick || _pastTick[k] != tick) { _mine = truth; _off = default; if (tick >= Tick) Tick = tick + 1; (_past[k], _pastTick[k]) = (truth, tick); Corrections++; return; }
        if (Plain<PlayerState>.Same(in _past[k], in truth)) return; // put right by an earlier word already
        _past[k] = truth;
        Replay(tick);
        Corrections++;
    }

    // ---------------------------------------------------------------- the two clocks

    readonly float[] _margins = new float[64];
    readonly double[] _arrivals = new double[120];
    int _marginCount, _arrivalCount, _slewLeft, _trouble = int.MinValue / 2, _gap = int.MinValue / 2, _nextTune;
    double _slew, _behind, _hold, _seenNow;
    int _holdAgain;
    /// <summary>Ticks to run ahead of the newest news at the start: the way there and back, as the greeting took it.</summary>
    int _lead = 5;

    void Heed(int tick, float margin, bool missed, double now)
    {
        if (_latest == 0) { Tick = tick + _lead; _next = now; _behind = now / Tock - tick + 3; }
        // Far behind (the window was dragged, the machine slept): start again just ahead of the server instead of creeping back.
        else if (tick > Tick + 2) { for (int t = Math.Max(Tick, tick - 1); t < tick + _lead; t++) { (_inputs[t & Past - 1], _pastTick[t & Past - 1], _near[t & Past - 1]) = (Idle(), t, default); _past[t & Past - 1] = _mine; } Tick = tick + _lead; _next = now; _marginCount = 0; _nextTune = Tick + 90; }
        if (missed && tick > _nextTune) _trouble = Tick;
        if (!float.IsNaN(margin)) _margins[_marginCount++ & 63] = margin;
        // The server stood still, and I ran on: what I do would only count much later, or never. Wait for it.
        if (margin > 30f && tick >= _holdAgain)
        {
            double ticks = Math.Min(margin > 60f ? Math.Max(margin, Tick - tick - _lead) : margin, 300);
            _hold = _next = Math.Max(_next, now) + ticks * Tock;
            (_holdAgain, _marginCount, _slewLeft, _nextTune) = (Tick + 10, 0, 0, Tick + 30);
        }
        if (_latest != 0 && tick > _latest + 1) _gap = Tick;
        _arrivals[_arrivalCount++ % _arrivals.Length] = now / Tock - tick;
    }

    /// <summary>Early enough to be in time: a third of a tick to spare, and one tick more while packets go missing.</summary>
    void TuneClock()
    {
        int n = Math.Min(_marginCount, 40);
        if (Tick < _nextTune || n < 20) return;
        float least = float.MaxValue;
        for (int i = 1; i <= n; i++) least = Math.Min(least, _margins[_marginCount - i & 63]);
        // much too early, after the server fell behind: half as fast until that is gone
        if (least > 4f) { (_slewLeft, _slew, _nextTune, _marginCount) = ((int)least, -1, Tick + (int)least + 30, 0); return; }
        float want = (Tick - Math.Max(_trouble, _gap) < 600 ? 1f : 0f) + 0.35f, off = Math.Clamp(want - least, -4f, 12f);
        // much too late, after the way grew longer: all of it at once, an eighth faster for a while
        int over = off > 4f ? (int)(off * 8) : 20;
        (_slewLeft, _slew, _nextTune, _marginCount) = (over, Math.Abs(off) < 0.12f ? 0 : off * (off > 4f ? 1 : 0.7) / over, Tick + 70 + over, 0);
    }

    /// <summary>Show the others as late as the line demands and no later.</summary>
    void TuneView(double now)
    {
        double worst = double.MinValue, second = double.MinValue;
        for (int i = Math.Min(_arrivalCount, _arrivals.Length) - 1; i >= 0; i--)
        {
            double a = _arrivals[i];
            if (a > worst) (second, worst) = (worst, a); else if (a > second) second = a;
        }
        double want = second + 1 + (Tick - _gap < 600 ? 1 : 0);
        _behind += Math.Clamp(want - _behind, -0.02, 0.1);
    }

    /// <summary>The moment the others are shown at, in ticks of the server.</summary>
    public double View { get; private set; }
    /// <summary>How far between my last tick and the next.</summary>
    float _part;

    /// <summary>Sets the moment that is drawn. Call it before every picture.</summary>
    public void Show(double now)
    {
        View = now / Tock - _behind;
        _part = (float)Math.Clamp((now - _next) / Tock + 1, 0, 1);
        int k = Tick - 2 & Past - 1;
        var feet = _mine.Position;
        if (_pastTick[k] == Tick - 2 && Vector3.DistanceSquared(_past[k].Position, feet) < 9f)
            feet = Vector3.Lerp(_past[k].Position, feet, (float)Math.Clamp((now - _next) / Tock + 1, 0, 1));
        _off *= MathF.Exp(-(float)Math.Clamp(now - _offAt, 0, 1) * 12f);
        _offAt = now;
        Feet = feet + _off;
    }

    /// <summary>Where I am drawn: between my last two ticks, and gliding over what the server put right.</summary>
    public Vector3 Feet { get; private set; }

    public void Dispose()
    {
        if (Line is { } line && State is LinkState.Playing or LinkState.Joining)
        {
            for (int i = 0; i < 3; i++)
            {
                _out[0] = Protocol.Bye;
                _wire.Send(_out.AsSpan(0, line.Close(_out, Cipher.Head)), _server);
            }
        }
        _knocking.Dispose();
        _line?.Dispose();
        _door?.Line.Dispose();
        _wire.Dispose();
    }
}
