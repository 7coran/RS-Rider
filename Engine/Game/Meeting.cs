using System.Net;
using System.Numerics;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>
/// A server and a second, scripted player in this program, all in the game's own time: to see and film two players meeting without
/// starting three programs. Everything goes through real packets on a made-up line.
/// </summary>
sealed class Meeting : IDisposable
{
    const double Tock = 1 / 60.0;
    readonly PretendLine _line;
    readonly PretendLine.End _door;
    readonly GameServer _server;
    readonly Link _other;
    readonly Social.Circle _circle = new();
    int _met;
    readonly RaidMate? _mate;
    readonly TwoGrounds? _below;
    readonly TradeScript? _trader;
    readonly ItemRequests _asked = new();
    TradeNews _trade;
    Goods _goods;
    double _tick;
    int _friend;

    public double Now => _line.Now;
    public SocketAddress Door => _door.At;
    public PretendLine.End Open() => _line.Open();

    public Meeting(ISolids solids, Vector3 at, float yaw, double delay, Twist rules, DungeonPlace? under = null, bool raids = false, bool trades = false)
    {
        _line = new PretendLine(1, delay, delay * 0.1, 0.01);
        _door = _line.Open();
        // the server and either player have their own dungeon doors, as they would on three computers
        _below = under == null ? null : new TwoGrounds(solids, under);
        _server = new GameServer(_door, _below != null ? _below : solids, at, yaw, 1, rules, true, under: under);
        if (raids) _server.Host.Joined += b => b.Party = 1;     // parties go in by one way
        var his = under == null || !raids ? null : new TwoGrounds(solids, under);
        _other = new Link(Open(), Door, his != null ? his : solids, GameServer.Ticket(true)) { Scene = PracticeGround.Scene(solids, at, yaw) };
        _circle.Write = letter => _other.Write(letter);
        if (trades)
        {
            _trader = new((op, a, b) => _asked.Ask(TradeEdit.Index(op), a, b), 3, 6, true);
            // something to trade: main gear nobody has worn
            _server.Host.Joined += b =>
            {
                var rng = new LootRng((ulong)b.Id + 40);
                var worn = b.Goods.Goods.Gear;
                for (int i = 0; i < 6; i++) b.Goods.Give(LootRoller.RollGear(ref rng, 12 + 2 * i, (Rarity)(1 + i % 4), in worn));
                b.Goods.Goods.Wallet.AddCores(24);
            };
        }
        if (his != null) _mate = new(under!, _other, () => _server.Realm.Players.FirstOrDefault(b => b.Id != _other.Me)?.Feet) { Ground = his };
    }

    public void Step(double seconds)
    {
        // characters are loaded in real time, and this line's time is made up: give them some until both are in
        if (_server.Host.Players < 2) Thread.Sleep(1);
        _line.Now += seconds;
        if (_line.Now >= _tick) { _tick += Tock; _server.Host.Step(_line.Now); }
        _other.Poll(_line.Now);
        while (_other.Due(_line.Now))
        {
            var ev = default(PlayerEvents);
            _other.Step(_line.Now, _mate != null ? _mate.Hands(_other.Tick) : Hands(_other.Tick), null, ref ev);
        }
        _other.Show(_line.Now);
        while (_other.Next(out _)) { }
        while (_other.Read(out var letter)) _circle.Read(letter);
        Talk();
    }

    /// <summary>Asks the first player into a party, says yes when asked, and talks.</summary>
    void Talk()
    {
        if (_other.State != LinkState.Playing || _friend == 0) return;
        if (_circle.AskedBy != "") _circle.Answer(true);
        switch (_met++)
        {
            case 30: if (_circle.Count == 0) _circle.Ask(_friend); break;
            case 90: _circle.Say(Social.Channel.Say, "Well met. That is a long way to walk for a bow."); break;
            case 150: _circle.Say(Social.Channel.Zone, "Two of us at the gate, room for three more."); break;
        }
    }

    /// <summary>Goes round the other player, a few metres off, looking at them, hops now and then, and shoots at the targets behind.</summary>
    PlayerInput Hands(int tick)
    {
        var input = default(PlayerInput);
        var me = _other.Mine.Position;
        if (_trader != null)
        {
            _other.Owned(ref _goods);
            _other.Traded(ref _trade);
            _asked.Answered(_trade.Ack);
        }
        if (_friend == 0) foreach (int id in _other.InSight) if (_other.Get(id, out var o) && o.Side == Combat.Side.Players) _friend = id;
        bool shoots = _trader == null && tick / 150 % 2 == 1;
        Vector3? to = null;
        if (!shoots && _other.Get(_friend, out var friend)) to = friend.Feet;
        else foreach (int id in _other.InSight) if (_other.Get(id, out var o) && o.Side == Combat.Side.Monsters && !o.Is(Seen.Dead)) { to = o.Feet; break; }
        if (to is not { } at) return input;
        var eye = me + Vector3.UnitY * PlayerSim.HeadHeight;
        var d = at + Vector3.UnitY * 1.2f - eye;
        float flat = new Vector2(d.X, d.Z).Length();
        input.SetYaw(MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
        input.SetPitch(-MathF.Atan2(d.Y, flat) * Maths.ToDegrees);
        input.SetAimOrigin(eye);
        if (_trader != null)
        {
            input.SetMove(new(0f, flat > 3f ? 0.6f : 0f));
            _trader.Step(in _trade, in _goods, flat < 4f ? _friend : 0, tick);
            _asked.Send(_trade.Ack, ref input.EditIndex, ref input.EditValue);
            return input;
        }
        if (shoots) { input.Held = Buttons.Shooter | Buttons.Aim | Buttons.Fire; if (tick % 60 == 0) input.Fire.Set(); }
        else input.SetMove(new(0.8f, flat > 5f ? 0.6f : flat < 4f ? -0.6f : 0f));
        if (!shoots && tick % 80 == 0) input.Jump.Set();
        return input;
    }

    /// <summary>How the second player fared in the dungeon.</summary>
    public string? Report => _mate == null ? null : $"The second player: {(_mate.Out ? "out again" : _mate.Inside ? "inside" : "never got in")}, {_mate.Ticks / 60} s inside, {_mate.Together / 60} s of them with the first in sight, {_mate.Creatures} creatures at most";

    public void Dispose() { _other.Dispose(); _server.Dispose(); _mate?.Dispose(); _below?.Dispose(); }
}
