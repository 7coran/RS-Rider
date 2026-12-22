using System.Net;
using System.Numerics;
using Sapien.Accounts;
using Sapien.Combat;
using Sapien.Online;
using Sapien.Player;
using Sapien.Twists;
using Sapien.World;
using Sapien.Dungeon;

namespace Sapien.Game;

/// <summary>A server for the game as it stands: one level, players who may shoot each other, and targets to practise on. No window.</summary>
sealed class GameServer : IDisposable
{
    public const int Port = 7777;
    public readonly Host Host;
    public readonly Realm Realm;
    readonly Roster _roster;
    readonly string _level;
    Resident? _enters;
    /// <summary>What a player has summoned goes by this and its <see cref="BodyKind"/>; a dungeon's creatures start at 256.</summary>
    const int Beasts = FoeWire.Beasts;

    /// <summary>The body of somebody who went into a beast looks like them: this and their race, 32 more for a woman.</summary>
    const int Husks = FoeWire.Husks;
    static Worn Husk(Worn of) => of with { Kind = (ushort)(Husks + (of.Kind & 31) + (of.Kind >> 8 != 0 ? 32 : 0)), Flags = Seen.Grounded | Seen.Down };
    /// <summary>Is it such a body, and then of what race and sex (<see cref="Worn.Person"/>)?</summary>
    public static bool IsHusk(in Other o, out ushort person)
    {
        int k = o.Kind - Husks;
        person = !o.Player && k is >= 0 and < 64 ? Worn.Person((byte)(k & 31), k >= 32) : (ushort)0;
        return !o.Player && k is >= 0 and < 64;
    }
    /// <summary>What walks there, if it is not a person, a target or a dungeon's creature.</summary>
    public static BodyKind Beast(in Other o) => !o.Player && o.Kind is > Beasts and < Husks ? (BodyKind)(o.Kind - Beasts) : BodyKind.Person;
    int _came;

    /// <summary>What a scripted player's game says when it knocks: a guest nobody has seen before.</summary>
    public static byte[] Ticket(bool gunner) => new Who(gunner ? ["-gunner"] : [], false).Guest(0);

    /// <param name="key">What this server is known again by (<see cref="Host.NewKey"/>); null = new at every start.</param>
    /// <param name="players">At most so many at once.</param>
    /// <param name="roster">Keeps the characters; null = everybody is forgotten when the server stops.</param>
    public GameServer(IWire wire, ISolids solids, Vector3 at, float yaw, int threads, Twist rules, bool open = false, Roster? roster = null, string level = "", byte[]? key = null, DungeonPlace? under = null, Level? events = null, int players = 200, Realm.Land? land = null)
    {
        (_roster, _level) = (roster ?? new Roster(new LocalStore(), "", null, true, level), level);
        // room for as many creatures again; beside a neighbour also for copies of its people
        Host = new Host(wire, solids, threads, Math.Clamp(players * (land != null ? 4 : 2) + 512, 2048, Host.MostEver))
        {
            MostPlayers = players,
            FrightReach = 35, Key = key,
            SecretBelow = under == null ? float.NegativeInfinity : DungeonPlace.Ceiling,
            Admit = a =>
            {
                var answer = _roster.Ask(a.Ticket, Sapien.Game.Realm.Clock, out var who, seal => a.Proves(seal));
                if (answer == Answer.AtDesk) { a.Desk = new AtDesk(who.Desk); return true; }
                if (answer != Answer.Come)
                {
                    a.Why = answer switch { Answer.Wait => Refusal.None, Answer.BadTicket => Refusal.BadTicket, Answer.Elsewhere => Refusal.Elsewhere, _ => Refusal.NotAllowed };
                    if (answer == Answer.Elsewhere && IPEndPoint.TryParse(who.GoTo ?? "", out var there)) (a.GoTo, a.Pass) = (there, who.Pass);
                    return false;
                }
                if (who.Body != null) { a.TakeOver = who.Body; return true; }
                if (a.Full) { a.Why = Refusal.Full; return false; }
                a.Kit = Realm.Kit(who);
                // where they left, or beside each other, a few steps apart
                int k = _came++ % 10;
                var start = Realm.On(solids, at, yaw, (k + 1) / 2 * (k % 2 == 0 ? 2f : -2f), 0f) + Vector3.UnitY * 0.1f;
                (a.Place, a.Yaw) = Realm.Place(who, level) ?? (start, yaw);
                (_enters, _home) = (who, (start, yaw));
                a.Worn.Kind = who.Save.Figure.Kind;
                who.Save.Figure.Pack(a.Worn.Shape);
                return true;
            },
        };
        if (land != null) Host.Share(land.Which, land.Of);
        Realm = new(Host.Fight, at, yaw, rules, open, _roster, under, land == null ? null : land.Ours) { Steered = Host.Steered, Drop = b => Host.Drop(b) };
        (Host.Joined, Host.Left, Host.Move, Host.Stays) = (Join, Realm.Leave, Move, Realm.Stays);
        if (land != null)
        {
            Realm.Beside(Host, land);
            foreach (var side in land.Sides) Host.Beside(side.Line, p => land.Beyond(side, p), side.Door);
        }
        // a line so bad that letters pile up loses them: every list is told again when its window asks
        Realm.Crowd.Write = (to, letter) => Host.Write(to, letter);
        Host.Heard = (from, letter) => Realm.Crowd.Hear(from, letter);
        _roster.SendOut = Host.SendAway;
        _roster.SendOn = (b, address, pass) => { if (IPEndPoint.TryParse(address, out var there)) Host.SendOn(b, there, pass); else Host.SendAway(b); };
        Realm.FoeSeen = (ground, e, by) =>
        {
            // the body itself tells of these, to whoever may know of it
            if (e.Kind is FoeEventKind.Came or FoeEventKind.Gone or FoeEventKind.Healed) return;
            Host.Say(FoeWire.Pack(in e, by, ground.Sits(e.Seat)?.Id ?? 0));
        };
        if (events != null) { Realm.Hold(events, Host.Tick + 90 * 60); Host.Also = Realm.Events; }
    }
    (Vector3 at, float yaw) _home;
    readonly List<Body> _moving = [];

    void Join(Body b)
    {
        (b.Seat.Kit.Home, b.Seat.Kit.HomeYaw) = _home;
        Realm.Join(b, _enters);
        // their own body for their own eyes; the others see it by what was given at the door
        var mine = new Worn.Four();
        _enters!.Save.Figure.Pack(mine);
        Host.Tell(b, mine);
        _enters = null;
    }

    /// <summary>This player goes on at another server, at this place of its level. False when they can't now.</summary>
    public bool Cross(Body player, int server, Vector3 at, float yaw) => _roster.Cross(player, server, _level, at, yaw);

    /// <summary>
    /// Empties this server without anybody losing their game: everybody goes on at that server, those in a dungeon as soon as they come out.
    /// For a new version of the game, or a machine that needs rest.
    /// </summary>
    public void MoveAllTo(int server, string address) => _roster.MoveTo = (server, address);

    void Move(int tick)
    {
        Realm.Step(tick);
        if (_roster.MoveTo is { } next && tick % 30 == 0)
        {
            _moving.Clear();
            foreach (var b in Realm.Players) _moving.Add(b);
            foreach (var b in _moving) Cross(b, next.server, b.Feet, b.Seat.State.Motor.ViewYaw);
        }
        foreach (var t in Realm.Targets)
        {
            var worn = new Worn { Flags = t.Grounded ? Seen.Grounded : 0 };
            // read again in NetLink.See
            (worn.Dress[0], worn.Dress[1]) = (t.Body.Level, t is Sparrer raider ? raider.Shows : 0);
            Host.Dress(t.Body, worn);
        }
        if (Realm.Events != null) foreach (var b in Realm.Events.Stones()) Host.Dress(b, new() { Kind = (ushort)(Beasts + (int)b.Kind), Flags = Seen.Grounded });
        foreach (var t in Host.Fight.Thralls.All) Host.Dress(t.Body, t.Husk ? Husk(Host.WornBy(t.Owner)) : new() { Kind = (ushort)(Beasts + (int)t.Kind), Flags = t.Grounded ? Seen.Grounded : 0 });
        foreach (var ground in Realm.FoeGrounds)
            if (ground.Foes is { } foes) foreach (ref readonly var s in foes.States)
                if (ground.BodyOf(s.Id) is { } b) Host.Dress(b, FoeWire.Pack(in s, b.Level));
    }

    /// <summary>Everybody leaves, and all is stored. False when it could not be.</summary>
    public bool Close()
    {
        Realm.Closing = true;
        Host.SendAllAway();
        return _roster.Finish();
    }

    public void Dispose() { _roster.Dispose(); Host.Dispose(); }

    sealed class Closing(Realm.Land? land) : IDisposable { public void Dispose() { foreach (var side in land?.Sides ?? []) (side.Line as IDisposable)?.Dispose(); } }

    /// <summary>
    /// <c>Sapien host [-data DIR] [-level NAME [-arrangement K]] [-at PLACE] [-port 7777] [-most 200] [-here] [-keep DIR] [-rules "-Spill +LastStand"] [-open-rules]</c>, until Ctrl+C. With <c>-here</c> only this
    /// computer can join, with <c>-open-rules</c> players may switch rules, with <c>-no-events</c> nothing happens at the squares. Characters are kept in the folder of <c>-keep</c>, or in a database when SAPIEN_DB is set; then players come with
    /// tickets of the sign-in service (SAPIEN_TICKET_SECRET), and <c>-address IP:PORT</c> is where they reach this server.
    /// With <c>-border X,Z,X,Z -half left|right -beside IP:PORT -line IP:PORT</c> it looks after one half of the place, on that side of the line from the first point to the second; the server of the
    /// other half has its door at <c>-beside</c>, and the two talk over <c>-line</c>, where the left one listens (SAPIEN_LINK_SECRET, the same 32 bytes for both).
    /// More servers in a row: all borders, from left to right with a slash between them and 300 m or more apart, and <c>-land 1</c> instead of <c>-half</c>, the strip counted from 0. A strip between two
    /// borders has two neighbours: <c>-beside LEFT/RIGHT -line LEFT/RIGHT</c>.
    /// Land cut in two directions: <c>-across X,Z/X,Z</c> besides, points through which borders go square to the first ones, in the order met from a border's second point towards its first. Lands are counted along the
    /// first row, then the next; <c>-beside</c> and <c>-line</c> name everybody whose land touches this one, corners too, in rising order. The one with the lower number listens.
    /// Asked to stop (SIGTERM, Ctrl+C) with <c>-next IP:PORT</c>, it first sends everybody on to that server, for up to <c>-wait 60</c> seconds.
    /// </summary>
    public static int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string data = Option("-data") ?? Path.Combine(AppContext.BaseDirectory, "data");
        int port = int.TryParse(Option("-port"), out int p) ? p : Port;
        int.TryParse(Option("-gift"), out Realm.Gift);
        ulong.TryParse(Option("-seed"), out Realm.Seed);
        string name = Option("-level") ?? "Vespergate", address = Option("-address") ?? $"127.0.0.1:{port}";
        string? base_ = Environment.GetEnvironmentVariable("SAPIEN_DB");
        using var level = new Level(Path.Combine(data, "levels", name + ".level"));
        using var solids = new LevelSolids(level, chosen: level.Arranged(int.TryParse(Option("-arrangement"), out int asks) ? asks : 1));
        solids.LoadAll();
        var (at, yaw) = GameRun.Arrival(level, solids, Option("-at"));
        PracticeGround.Choose(level, solids, args, false);
        using var dungeon = DungeonPlace.Find(data, level, solids);
        using var both = dungeon == null ? null : new TwoGrounds(solids, dungeon);

        // a strip of the place, beside other servers: the borders, which strip, where the others are found
        Realm.Land? land = null;
        if (Option("-border") is { } border)
        {
            static float[][] Points(string? list) => list == null ? [] : [.. list.Split('/').Select(b => b.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray())];
            int which = int.TryParse(Option("-land"), out int strip) ? strip : Option("-half") == "right" ? 1 : 0;
            string[] lines = Option("-line")!.Split('/'), beside = Option("-beside")!.Split('/');
            byte[] secret = Convert.FromBase64String(Environment.GetEnvironmentVariable("SAPIEN_LINK_SECRET") ?? throw new ArgumentException("SAPIEN_LINK_SECRET is missing"));
            land = Realm.Land.Cut(Points(border), Points(Option("-across")), which, (n, listens) => new TcpBetween(IPEndPoint.Parse(lines[n]), secret, listens), n => IPEndPoint.Parse(beside[n]), dungeon);
        }
        using var closed = new Closing(land);

        IRecordStore store;
        TicketSeal? seal = null;
        byte[]? lasting = null;
        if (base_ != null)
        {
            seal = new TicketSeal(Convert.FromBase64String(Environment.GetEnvironmentVariable("SAPIEN_TICKET_SECRET") ?? throw new ArgumentException("SAPIEN_TICKET_SECRET is missing")));
            store = new PostgresStore(base_);
        }
        else
        {
            (lasting, string file) = Who.World(Option("-keep") ?? Path.Combine(Who.Mine, "hosted"));
            store = new LocalStore(file);
        }
        using var closing = store as IDisposable;
        var roster = new Roster(store, address, seal, seal == null, name) { Log = Say, WhereIs = b => GameRun.Around(level, b.Feet, level.Head.Name) };
        roster.Keeper.Trouble = e => Say($"the store does not answer: {e.Message}");
        static void Say(string what) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {what}");

        using var server = new GameServer(ManyWire.Open(port, args.Contains("-here")), both != null ? both : solids, at, yaw, land != null ? Math.Max(1, Environment.ProcessorCount / land.Of - 1) : Math.Max(1, Environment.ProcessorCount - 1),
            TwistCatalog.Parse(Option("-rules") ?? "", TwistCatalog.World), args.Contains("-open-rules"), roster, name, lasting, land == null || dungeon == null || land.Ours(dungeon.Layout.Gate) ? dungeon : null, args.Contains("-no-events") ? null : level, int.TryParse(Option("-most"), out int most) ? most : 200, land);
        server.Host.Fault = Say;
        server.Realm.Open(level);
        server.Realm.Races.NameOf = p => GameRun.Around(level, p);
        if (FoeStreet.PlanOf(data, name) is { } street) server.Realm.Settle(street);
        server.Host.Joined += b => Say($"player {b.Id} came in, {server.Host.Players} here");
        server.Host.Left += b => Say($"player {b.Id} left");
        using var stop = new CancellationTokenSource();
        string? next = Option("-next");
        double wait = double.TryParse(Option("-wait"), System.Globalization.CultureInfo.InvariantCulture, out double w) ? w : 60, until = 0;
        server.Host.Move += _ => { if (roster.Lost || until > 0 && (server.Host.Players == 0 || Realm.Clock > until)) stop.Cancel(); };
        // comes on another thread; asked a second time it stops at once
        void Stop()
        {
            if (next == null || seal == null || until > 0 || store.Find(next) is not (> 0 and var to)) { stop.Cancel(); return; }
            Say($"sending everybody on to {next}, server {to}");
            server.MoveAllTo(to, next);
            until = Realm.Clock + wait;
        }
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; Stop(); };
        using var end = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; Stop(); });
        Say($"{level.Head.Name} {(dungeon == null ? "" : "and the dungeon under it ")}is open on port {port}, server {roster.Server}");
        server.Host.Run(stop.Token);
        if (roster.Lost) { Say("another server has taken over; stopping"); return 1; }
        bool kept = server.Close();
        Say(kept ? "everybody is saved" : "the store could not be reached: the last seconds are lost");
        return kept ? 0 : 1;
    }
}
