using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Accounts
{
    /// <summary>What to tell somebody who knocks.</summary>
    public enum Answer : byte
    {
        /// <summary>Not known yet: they ask again by themselves.</summary>
        Wait,
        /// <summary>Come in. With <see cref="Resident.Body"/> set they are in the world already and take that body over.</summary>
        Come,
        /// <summary>They wanted to the desk and here it is: <see cref="Resident.Desk"/>.</summary>
        AtDesk,
        /// <summary>They are on another server: send them to <see cref="Resident.GoTo"/> with <see cref="Resident.Pass"/>, or tell them when that is null.</summary>
        Elsewhere,
        BadTicket, NotAllowed,
        /// <summary>No character in that place, and they did not say whom to make.</summary>
        NoCharacter,
        /// <summary>What is stored can't be read by this server. It is left as it is.</summary>
        Damaged,
    }

    /// <summary>One account on this server, from knocking until everything is stored after leaving.</summary>
    public sealed partial class Resident
    {
        public Account Who { get; internal set; }
        public AccountSave Book { get; internal set; }
        public AccountSave.Entry Entry { get; internal set; }
        /// <summary>The character as it was last written or read.</summary>
        public CharacterSave Save { get; internal set; }
        /// <summary>Null until they are in the world.</summary>
        public Body Body { get; internal set; }
        public bool IsNew { get; internal set; }
        /// <summary>The character's number: theirs for good, on every server.</summary>
        public long Character => Key.Id;
        /// <summary>Their last server went down with them on it.</summary>
        public bool AfterCrash { get; internal set; }
        public string GoTo { get; internal set; }
        public byte[] Pass { get; internal set; } = Array.Empty<byte>();

        public Desk Desk { get; internal set; }

        internal enum Stage : byte { SigningIn, Account, Open, Naming, Character, Ready, In, Crossing, Over, Leaving, Refused }
        internal Stage At;
        internal Answer Why;
        internal Knock Knock;
        internal string Proof;
        internal Ticket Ticket;
        internal Task<Account> SigningIn;
        internal Task<string> Naming;
        internal double AskedAt;
        internal RecordKey AccountKey, Key;
        internal bool HoldsAccount, HoldsCharacter, AskAgain;
        internal int Goods, Raid, Passed, Bank, Banked, Known, Member, Dealt, StillHere;
        internal AbilityLoadout Keys;
        internal (string level, Vector3 at, float yaw)? Arrives;
    }

    /// <summary>
    /// Everybody on one game server and how they are kept: signs people in, loads their character, stores it while they play and when they
    /// leave, and sees that nobody plays twice. The game's thread owns it; nothing here waits for the database (<see cref="Keeper"/> does).
    ///
    ///     Ask when somebody knocks -> Enter when their body is in the world -> Step once a tick after everybody's goods -> Leave, or Cross
    /// </summary>
    public sealed partial class Roster : IDisposable
    {
        /// <summary>Seconds somebody who knocked may be silent before what was loaded for them is let go.</summary>
        const double Forgotten = 15;
        /// <summary>Ticks between two looks at where somebody stands: a crash puts them back by no more than this.</summary>
        const int PlaceEvery = 30 * 60;

        readonly IRecordStore _store;
        readonly TicketSeal _seal;
        readonly bool _guests;
        readonly string _level;
        readonly Dictionary<string, Resident> _knocking = new Dictionary<string, Resident>();
        readonly Dictionary<long, Resident> _byAccount = new Dictionary<long, Resident>();
        readonly Dictionary<Body, Resident> _byBody = new Dictionary<Body, Resident>();
        readonly List<Resident> _all = new List<Resident>(), _late = new List<Resident>();
        readonly CharacterSave _scratch = new CharacterSave();
        int _tick;

        public readonly Keeper Keeper;
        /// <summary>Everybody's friends and ignored people.</summary>
        public readonly Acquaintances People;
        /// <summary>Guild houses and the way to them.</summary>
        public readonly GuildBooks Guilds;
        /// <summary>The auction hall, the shelves of it that this server holds, and everybody's mailbox.</summary>
        public readonly Market.AuctionHall Market;
        public int Server => Keeper.Server;
        /// <summary>This server was declared dead: nothing it does counts any more. Send everybody away and stop.</summary>
        public bool Lost { get; private set; }
        /// <summary>Set when this server is to be emptied: whoever knocks from now on is sent to that one.</summary>
        public (int server, string address)? MoveTo;
        /// <summary>Unix seconds, for tickets.</summary>
        public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        /// <summary>Takes a player out of the world; <see cref="Leave"/> must follow from it.</summary>
        public Action<Body> SendOut;
        /// <summary>A player has crossed: send them to that address with this pass; <see cref="Leave"/> must follow from it.</summary>
        public Action<Body, string, byte[]> SendOn;
        /// <summary>Where somebody is to be written down, when it is not where they stand (inside a dungeon). Null = where they stand.</summary>
        public Func<Body, (Vector3 at, float yaw)?> PlaceFor;
        /// <summary>What people call the place somebody is at, for the list of characters.</summary>
        public Func<Body, string> WhereIs;
        public Action<string> Log;

        /// <param name="address">Where players reach this server.</param>
        /// <param name="seal">Checks tickets of the sign-in service; null where there is none.</param>
        /// <param name="guests">Lets in players known only by their computer: for somebody hosting for friends.</param>
        /// <param name="level">Name of the level this server runs.</param>
        public Roster(IRecordStore store, string address, TicketSeal seal, bool guests, string level, int patience = 20)
        {
            (_store, _seal, _guests, _level) = (store, seal, guests, level);
            Keeper = new Keeper(store, address, patience);
            People = new Acquaintances(this, store);
            Guilds = new GuildBooks(this, store);
            Market = new Market.AuctionHall(this, store);
        }

        public Resident Of(Body b) => _byBody.TryGetValue(b, out var r) ? r : null;
        public int Count => _byBody.Count;
        /// <summary>Whoever plays here with this account.</summary>
        internal Resident In(long account) => _byAccount.TryGetValue(account, out var r) && r.At == Resident.Stage.In ? r : null;

        // ---------------------------------------------------------------- coming

        /// <summary>Somebody knocks, for the first time or again.</summary>
        /// <param name="now">Any clock, in seconds.</param>
        /// <param name="proves">Asks the connection whether they hold this seal. Null = there is no connection, and they show the whole ticket.</param>
        public Answer Ask(ReadOnlySpan<byte> words, double now, out Resident r, Func<byte[], bool> proves = null)
        {
            r = null;
            if (Lost || !Knock.Read(words, out var knock)) return Answer.NotAllowed;
            if (proves != null && knock.Proof.Length != GuestKey.CodeSize)
            {
                if (_seal == null || knock.Proof.Length != TicketSeal.OpenSize) return Answer.BadTicket;
                knock.Proof = _seal.Whole(knock.Proof);
                if (!proves(knock.Proof.AsSpan(TicketSeal.OpenSize).ToArray())) return Answer.BadTicket;
            }
            string proof = Convert.ToBase64String(knock.Proof);
            if (!_knocking.TryGetValue(proof, out r))
            {
                r = new Resident { Knock = knock, Proof = proof };
                if (knock.Proof.Length == TicketSeal.Size)
                {
                    if (_seal == null || !_seal.Check(knock.Proof, Server, Now(), out r.Ticket)) return Answer.BadTicket;
                    r.Who = r.Ticket.Who;
                }
                else if (!_guests || knock.Proof.Length != GuestKey.CodeSize) return Answer.NotAllowed;
                _knocking[proof] = r;
                _all.Add(r);
            }
            r.AskedAt = now;
            if (r.At == Resident.Stage.SigningIn && !SignIn(ref r)) return Answer.Wait;
            if (knock.ToDesk && r.At is Resident.Stage.Open or Resident.Stage.In)
            {
                if (r.Desk is { Busy: true }) return Answer.Wait;
                if (r.Desk != null) r.Desk.Closed = true;
                else if (r.At == Resident.Stage.Open) { Spend(r); _knocking.Remove(r.Proof); }
                r.Desk = new Desk(this, _store, r.Who, now);
                r.Desk.Tidy(r.Book);
                return Answer.AtDesk;
            }
            if (knock.ToDesk ? r.At is Resident.Stage.Ready or Resident.Stage.Character or Resident.Stage.Naming : r.At == Resident.Stage.Open)
            {
                // the other door than last time: what was loaded for that one is let go first
                if (r.Desk is not { Busy: true }) Forget(r);
                return Answer.Wait;
            }
            switch (r.At)
            {
                case Resident.Stage.Ready:
                    return Answer.Come;
                case Resident.Stage.In:
                    if (r.Entry.Place == knock.Place) return Answer.Come;
                    SendOut?.Invoke(r.Body);        // another of their characters: this one leaves first
                    return Answer.Wait;
                case Resident.Stage.Refused:
                    Forget(r);
                    return r.Why;
                default:
                    return Answer.Wait;
            }
        }

        /// <summary>Finds out whose knock it is. True once <paramref name="r"/> is the one of that account.</summary>
        bool SignIn(ref Resident r)
        {
            if (r.Who.Id == 0)
            {
                string subject = GuestKey.Subject(r.Knock.Proof);
                r.SigningIn ??= Task.Run(() => _store.SignIn(GuestKey.Provider, subject));
                if (!r.SigningIn.IsCompleted) return false;
                if (!r.SigningIn.IsCompletedSuccessfully) { Log?.Invoke($"sign-in failed, trying again: {r.SigningIn.Exception?.InnerException?.Message}"); r.SigningIn = null; return false; }
                r.Who = r.SigningIn.Result;
            }
            if (MoveTo is { } next && _seal != null && !_byAccount.ContainsKey(r.Who.Id))
            {
                (r.GoTo, r.Pass) = (next.address, _seal.Issue(r.Who, next.server, Now()));
                (r.At, r.Why) = (Resident.Stage.Refused, Answer.Elsewhere);
                return true;
            }
            if (_byAccount.TryGetValue(r.Who.Id, out var there))
            {
                // the same person from another computer, or back with a new ticket
                if (there.At == Resident.Stage.In)
                {
                    there.AskedAt = r.AskedAt;
                    if (r.Knock.ToDesk || there.Entry.Place == r.Knock.Place) Spend(r);
                    (_, r) = (_knocking.Remove(r.Proof) | _all.Remove(r), there);
                    return true;
                }
                // the desk is left for the world, or for the desk at another computer
                if (there.At == Resident.Stage.Open) { if (there.Desk is not { Busy: true }) Forget(there); return false; }
                // Still on its way in or out: ask again. Unless it only waits for a knock that does not come any more.
                if (!there.OnTheWay && r.AskedAt - there.AskedAt > 1) Forget(there);
                return false;
            }
            _byAccount[r.Who.Id] = r;
            (r.At, r.AccountKey) = (Resident.Stage.Account, RecordKey.Account(r.Who.Id));
            Keeper.Ask(r.AccountKey);
            return true;
        }

        void Spend(Resident r) { if (r.Ticket.Once != 0) _seal.Use(in r.Ticket, Now()); }

        /// <summary>They are in the world now, with their belongings made: become the character that was loaded.</summary>
        public void Enter(Resident r, Body body)
        {
            if (r.At != Resident.Stage.Ready) throw new InvalidOperationException("not loaded yet");
            Spend(r);
            _knocking.Remove(r.Proof);
            (r.At, r.Body) = (Resident.Stage.In, body);
            _byBody[body] = r;
            if (!r.IsNew) body.Goods.Restore(r.Save);
            Attach(r);
            Keeper.Hold(r.Key, buffer => Write(r, buffer));
            Keeper.Hold(r.AccountKey, r.Book.Write);
            Seen(r);
            Here(r);
            if (!r.IsNew) { Keeper.Changed(r.AccountKey); return; }
            // the list of characters and the character itself are stored together
            Keeper.Exchanged(r.AccountKey);
            Keeper.Exchanged(r.Key);
        }

        void Here(Resident r) => (r.Entry.Played, r.Entry.Where) = (Now(), WhereIs?.Invoke(r.Body) ?? "");

        void Seen(Resident r)
        {
            var g = r.Body.Goods;
            (r.Goods, r.Raid, r.Passed, r.Bank, r.Banked, r.Keys) = (g.Version, g.Raid?.Version ?? 0, g.Passed, g.Bank.Version, g.Bank.Passed, r.Body.Seat.Kit.Loadout);
        }

        int Write(Resident r, byte[] buffer)
        {
            var s = r.Save;
            r.Body.Goods.Capture(s);
            if (r.Arrives is { } on) (s.Level, s.At, s.Yaw) = on;
            else if (PlaceFor?.Invoke(r.Body) is { } place) (s.Level, s.At, s.Yaw) = (_level, place.at, place.yaw);
            else (s.Level, s.At, s.Yaw) = (_level, r.Body.Feet, r.Body.Seat.State.Motor.ViewYaw);
            return s.Write(buffer);
        }

        // ---------------------------------------------------------------- playing

        /// <summary>Once a tick, after everything of the tick that moves belongings: whatever passed from one to another is then with both.</summary>
        public void Step(int tick, double now)
        {
            _tick = tick;
            while (Keeper.Next(out var e)) Hear(in e);
            if (Lost) return;
            People.Step(tick);
            Market.Step(tick);
            Guilds.Step(tick);
            foreach (var r in _all)
            {
                if (r.Desk != null && r.At is Resident.Stage.Open or Resident.Stage.In && Keeper.CanExchange(r.AccountKey))
                {
                    r.Desk.Step(r.Book, r.At == Resident.Stage.In ? r.Entry : null);
                    r.AskedAt = r.Desk.Busy ? now : r.Desk.HeardAt;
                    if (r.At == Resident.Stage.In && now - r.AskedAt > Forgotten) (r.Desk.Closed, r.Desk) = (true, null);
                }
                if (r.At == Resident.Stage.Naming) Name(r);
                if (r.At != Resident.Stage.In)
                {
                    if (r.At == Resident.Stage.Leaving) { if (Settled(r)) _late.Add(r); }
                    else if (!r.OnTheWay && now - r.AskedAt > Forgotten) _late.Add(r);
                    else if (r.AskAgain && tick % 60 == 0)
                    {
                        r.AskAgain = false;
                        Keeper.Ask(r.At == Resident.Stage.Account ? r.AccountKey : r.Key);
                    }
                    continue;
                }
                var g = r.Body.Goods;
                g.Unsettled = !Settled(r);
                if (r.Member != r.Book.Guild.Version) { r.Member = r.Book.Guild.Version; Keeper.Changed(r.AccountKey); }
                if (r.Known != r.Book.Contacts.Version) { r.Known = r.Book.Contacts.Version; Keeper.Changed(r.AccountKey); }
                // what went between bank and character is stored with both in one piece
                if (g.Market.Passed != r.Dealt) { r.Dealt = g.Market.Passed; Keeper.Exchanged(r.AccountKey); }
                if (g.Bank.Passed != r.Banked) Keeper.Exchanged(r.AccountKey);
                else if (g.Bank.Version != r.Bank) { Keeper.Changed(r.AccountKey); r.Bank = g.Bank.Version; }
                if (g.Passed != r.Passed) Keeper.Exchanged(r.Key);
                else if (g.Version != r.Goods || g.Raid != null && g.Raid.Version != r.Raid || tick - r.StillHere >= PlaceEvery || (tick + r.Body.Id) % 60 == 0 && !Same(in r.Body.Seat.Kit.Loadout, in r.Keys)) Keeper.Changed(r.Key);
                else continue;
                r.StillHere = tick;
                Seen(r);
                if (r.Entry.Level == g.Goods.Level) continue;
                r.Entry.Level = g.Goods.Level;
                Keeper.Changed(r.AccountKey);
            }
            foreach (var r in _late) Forget(r);
            _late.Clear();
            Keeper.EndTick();
        }

        static bool Same(in AbilityLoadout a, in AbilityLoadout b) =>
            MemoryMarshal.AsBytes(new ReadOnlySpan<AbilityLoadout>(in a)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<AbilityLoadout>(in b)));

        Resident Whose(RecordKey key) => _byAccount.TryGetValue(key.Kind == RecordKind.Account ? key.Id : key.Id >> 8, out var r) ? r : null;

        void Fetch(Resident r)
        {
            (r.At, r.Key) = (Resident.Stage.Character, AccountSave.KeyOf(r.Who.Id, r.Entry));
            Keeper.Ask(r.Key);
        }

        /// <summary>Somebody who comes without having been to the desk: the name they ask for, or one like it that is free.</summary>
        void Name(Resident r)
        {
            if (r.Naming == null)
            {
                var (server, account, wish, own) = (Server, r.Who.Id, Names.Written(r.Knock.New.Value.Name), r.Who.Id << 8 | r.Book.Next);
                r.Naming = Task.Run(() =>
                {
                    for (int turn = 0; ; turn++)
                    {
                        string name = Names.Another(wish, turn, Random.Shared);
                        if (_store.TakeName(server, account, new OwnName(Names.Fold(name), own))) return name;
                    }
                });
            }
            if (!r.Naming.IsCompleted) return;
            if (r.Naming.IsCompletedSuccessfully)
            {
                r.Entry = r.Book.Add(r.Knock.Place, r.Knock.New.Value with { Name = r.Naming.Result });
                Fetch(r);
            }
            else Log?.Invoke($"no name could be taken, trying again: {r.Naming.Exception.InnerException.Message}");
            r.Naming = null;
        }

        void Hear(in KeeperEvent e)
        {
            if (e.Key.Kind == RecordKind.Shelf && e.Kind != KeeperEventKind.Lost) { Market.Hear(in e); return; }
            if (e.Key.Kind == RecordKind.House && e.Kind != KeeperEventKind.Lost) { Guilds.Hear(in e); return; }
            var r = Whose(e.Key);
            switch (e.Kind)
            {
                case KeeperEventKind.Lost:
                    Lost = true;
                    Log?.Invoke("this server was declared dead");
                    break;
                case KeeperEventKind.Loaded when r == null || r.At != (e.Key.Kind == RecordKind.Account ? Resident.Stage.Account : Resident.Stage.Character) || e.Key != r.Key && e.Key != r.AccountKey:
                    Keeper.LetGo(e.Key);        // they gave up meanwhile
                    break;
                case KeeperEventKind.Loaded when e.Key.Kind == RecordKind.Account:
                    r.HoldsAccount = true;
                    if (!AccountSave.Read(e.Body, out var book)) { Log?.Invoke($"{e.Key} can't be read and is left alone"); Refuse(r, Answer.Damaged); break; }
                    r.Book = book;
                    if (r.Knock.ToDesk) { r.At = Resident.Stage.Open; Keeper.Hold(r.AccountKey, book.Write); break; }
                    r.Entry = book.At(r.Knock.Place);
                    if (r.Entry != null) Fetch(r);
                    else if (r.Knock.New != null && book.Next != 0 && book.Living < AccountSave.Most) r.At = Resident.Stage.Naming;
                    else Refuse(r, Answer.NoCharacter);
                    break;
                case KeeperEventKind.Loaded:
                    r.HoldsCharacter = true;
                    r.IsNew = e.Body == null;
                    r.AfterCrash = e.AfterCrash;
                    if (r.IsNew) r.Save = new CharacterSave { Name = r.Entry.Who.Name, Class = r.Entry.Who.Class, Figure = r.Entry.Who.Figure };
                    else if (CharacterSave.Read(e.Body, out var save) == CharacterSave.ReadResult.Ok) (r.Save, save.Name) = (save, r.Entry.Who.Name);    // the list says who they are now
                    else { Log?.Invoke($"{e.Key} can't be read and is left alone"); Refuse(r, Answer.Damaged); break; }
                    r.At = Resident.Stage.Ready;
                    break;
                case KeeperEventKind.Elsewhere when r != null && r.At is Resident.Stage.In or Resident.Stage.Leaving:
                    NotOurs(r);                 // they had come over a border, and then signed in at another server
                    break;
                case KeeperEventKind.SentBack or KeeperEventKind.Settled when LeftBehind(r, in e):
                    break;
                case KeeperEventKind.SentBack:
                    SentBack(r, in e);
                    break;
                case KeeperEventKind.Elsewhere when e.OwnerSilent && r != null && (r.At == Resident.Stage.Account || r.At == Resident.Stage.Character):
                    r.AskAgain = true;          // their server went down: they are ours once it is declared dead
                    break;
                case KeeperEventKind.Elsewhere when r != null && (r.At == Resident.Stage.Account || r.At == Resident.Stage.Character):
                    r.GoTo = e.OwnerName;
                    if (_seal != null) r.Pass = _seal.Issue(r.Who, e.Owner, Now()); else r.GoTo = null;
                    Refuse(r, Answer.Elsewhere);
                    break;
                case KeeperEventKind.Gone when r != null && r.At == Resident.Stage.Crossing && e.Key == r.Key && e.Owner != 0:
                    if (_seal != null && e.OwnerName != null) SendOn?.Invoke(r.Body, e.OwnerName, _seal.Issue(r.Who, e.Owner, Now()));
                    else SendOut?.Invoke(r.Body);
                    break;
                case KeeperEventKind.Letter:
                    if (e.Key.Kind != RecordKind.Account || r == null || Deaf(r) || !(e.Letter.Kind == (byte)LetterKind.Guild ? Guilds.Deliver(r, e.Letter) : Market.Deliver(r.Book.Mailbox, e.Letter))) { Keeper.NotNow(e.Letter.Id); break; }
                    Keeper.Took(e.Letter.Id);
                    Keeper.Exchanged(e.Key);
                    break;
            }
        }

        // ---------------------------------------------------------------- going

        /// <summary>A no that is told at the next knock, or never if they do not knock again.</summary>
        void Refuse(Resident r, Answer why)
        {
            Release(r);
            (r.At, r.Why) = (Resident.Stage.Refused, why);
        }

        /// <summary>Gives back what is held. Whatever was not in the world yet stays stored as it is.</summary>
        void Release(Resident r)
        {
            if (r.HoldsCharacter) Keeper.LetGo(r.Key);
            if (r.HoldsAccount) Keeper.LetGo(r.AccountKey);
            r.HoldsCharacter = r.HoldsAccount = false;
            if (_byAccount.TryGetValue(r.Who.Id, out var there) && there == r) _byAccount.Remove(r.Who.Id);
        }

        void Forget(Resident r)
        {
            Release(r);
            People.Gone(r);
            if (r.Desk != null) (r.Desk.Closed, r.Desk) = (true, null);
            if (_knocking.TryGetValue(r.Proof, out var k) && k == r) _knocking.Remove(r.Proof);
            _all.Remove(r);
        }

        /// <summary>
        /// This player leaves the world, while their body and belongings are still whole. The game has done already what leaving means (inside a
        /// dungeon: dying).
        /// </summary>
        public void Leave(Body body)
        {
            if (!_byBody.Remove(body, out var r)) return;
            if (r.At == Resident.Stage.In && !Settled(r) && !Lost) { LeaveLater(r); return; }
            if (r.At != Resident.Stage.Crossing) Here(r);
            else r.HoldsAccount = r.HoldsCharacter = false;     // both are stored, and belong to the other server
            Forget(r);
        }

        /// <summary>
        /// This player goes on at another server and stands there at this place. They hold still until all is stored, a few thousandths of a
        /// second; then <see cref="SendOn"/> is called. False inside a dungeon or while the server is unknown to the sign-in service.
        /// </summary>
        public bool Cross(Body body, int server, string level, Vector3 at, float yaw)
        {
            if (_seal == null || !_byBody.TryGetValue(body, out var r) || r.At != Resident.Stage.In || body.Goods.InRaid || body.Goods.Raid?.Riding == true) return false;
            if (!Keeper.CanExchange(r.Key) || !Keeper.CanExchange(r.AccountKey) || server == Server) return false;
            r.Arrives = (level, at, yaw);
            Here(r);
            Keeper.Cross(r.AccountKey, server, out _);
            Keeper.Cross(r.Key, server, out _);
            r.At = Resident.Stage.Crossing;
            body.Goods.Frozen = body.Seat.Kit.Dead = true;
            return true;
        }

        /// <summary>The server stops: everything is stored and free for other servers. False when the database could not be reached.</summary>
        public bool Finish(int milliseconds = 30000) => Lost || Keeper.Finish(milliseconds);

        /// <summary>Stops as a crash would.</summary>
        public void Dispose() => Keeper.Dispose();
    }
}
