using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Sapien.Combat;
using Sapien.Guild;
using Sapien.Loot;

namespace Sapien.Social
{
    /// <summary>
    /// Guilds on one server. What a guild may do is said by <see cref="House"/>, which is changed in one place only: on the server that holds it
    /// (<see cref="IGuildBooks"/>). Everything a member wants therefore goes there as a letter, also when that is this very server, and the answer
    /// comes back to their account. For looking at, everybody uses <see cref="See"/>.
    ///
    ///     what a player clicks -> Hear -> Ask (a wish) -> AtHouse, where the house is held -> Answer -> AtAccount, where they play
    ///
    /// Play counts by itself: <see cref="Belongings.Did"/> fills the week's share of the account, and what gathered goes to the house every two
    /// minutes. What the house can't use comes back and builds their home.
    /// </summary>
    public sealed partial class GuildHall
    {
        /// <summary>Ticks between two letters about what somebody did, two looks at a guild's house, and until a house nobody here belongs to is let go.</summary>
        const int PlayedEvery = 120 * 60, LookEvery = 30 * 60, LetGoAfter = 60 * 60;
        /// <summary>Metres from a guild plot that still count as at the house.</summary>
        public const float AtHouseReach = 45f;

        /// <summary>A member's wish. It begins with who asks: account, person, name. Stable order: letters outlive a server.</summary>
        enum Wish : byte { None, Come, Go, Rank, TakeLead, Raise, Hand, Played, Vote, Fetch, Put, Take, Tidy, Named, CameBack }
        /// <summary>What the house answers an account.</summary>
        enum Reply : byte { None, Said, Welcome, Farewell, Unused, Thing, Chest }

        /// <summary>Somebody here whose account is kept.</summary>
        sealed class Guest
        {
            public Person P;
            public long Account;
            public ulong Who;
            public Membership Of;
            public HouseAccount Own;
            /// <summary>What was kept can't be read by this version: it is left as it is.</summary>
            public bool Unread;
            public Action<Deed> Did;
            /// <summary>Effort and deeds the house has not been told of.</summary>
            public int Pending;
            public readonly int[] Deeds = new int[Enum.GetValues(typeof(WeekDeed)).Length];
            public bool Dirty;
            /// <summary>Their windows know which guild they are in.</summary>
            public bool Told;
            public int WroteAt, FullAt = int.MinValue / 2;
            public HandWork Hands;
            public (int, int, int) HomeTold = (-1, 0, 0);
            public long House => Of.House;
        }

        /// <summary>A house somebody here belongs to, as held here or as last looked at.</summary>
        sealed class Known
        {
            public long Number;
            public House Is;
            public byte[] From;
            public int LookedAt = int.MinValue / 2, NeededAt;
            // what the guild's people here have heard of
            public int Tier = -1, Paid = -1;
            public long Raising;
        }

        readonly Crowd _crowd;
        readonly LocalBooks _local;
        public readonly IGuildBooks Books;
        readonly Dictionary<Body, Guest> _here = new();
        readonly Dictionary<long, Known> _known = new();
        readonly List<Known> _some = new();
        readonly List<Guest> _old = new();
        int _tick;

        /// <summary>The guild plots of this level. Where there are none, everywhere is at the house.</summary>
        public Vector3[] Sites = Array.Empty<Vector3>();

        /// <param name="books">Where houses are kept; null = nowhere.</param>
        public GuildHall(Crowd crowd, IGuildBooks books = null)
        {
            _crowd = crowd;
            Books = books ?? (_local = new LocalBooks { Clock = () => crowd.Clock() });
            Books.Opened = Opened;
            Books.Write = house => HouseSave.Write(_known[house].Is);
            Books.AtHouse = AtHouse;
            Books.AtAccount = AtAccount;
        }

        long Now => Books.Now;

        // ---------------------------------------------------------------- people

        internal void Enter(Person p)
        {
            _local?.Come(p.Body, p.Account);
            var (account, person) = Books.Who(p.Body);
            if (account == 0) return;
            var g = new Guest { P = p, Account = account, Who = (ulong)person, Of = Books.Of(p.Body), WroteAt = _tick };
            if (g.Of.Own.Length > 0) g.Unread = HouseAccount.Read(g.Of.Own, (ulong)account, Now, out g.Own) != CharacterSave.ReadResult.Ok;
            g.Own ??= new HouseAccount((ulong)account, Now);
            if (p.Body.Goods is { } goods) goods.Did += g.Did = deed => Did(g, deed);
            _here[p.Body] = g;
            if (g.House != 0) Need(g.House);
        }

        internal void Leave(Body body)
        {
            if (!_here.TryGetValue(body, out var g)) return;
            Tell(g);
            Forsake(g);
            if (body.Goods is { } goods) goods.Did -= g.Did;
            _here.Remove(body);
            _local?.Go(body);
        }

        /// <summary>Another hall takes over.</summary>
        internal void Close() { foreach (var p in _crowd.All) Leave(p.Body); }

        /// <summary>Everything they did is told and written down: they are about to go over to another server.</summary>
        public void Settle(Body body) { if (_here.TryGetValue(body, out var g)) Tell(g); }

        /// <summary>Their account was read again under them, so what was known of it is old.</summary>
        void Again(Guest g)
        {
            if (g.P.Body.Goods is { } goods) goods.Did -= g.Did;
            _here.Remove(g.P.Body);
            Enter(g.P);
        }

        Guest Of(Person p) => _here.GetValueOrDefault(p.Body);
        /// <summary>The number of somebody's guild, 0 = none.</summary>
        public long HouseOf(Body b) => _here.GetValueOrDefault(b)?.House ?? 0;
        /// <summary>The house of somebody's guild, for looking at. Null without one, and until it has been read.</summary>
        public House Of(Body b) => See(HouseOf(b));

        void Say(long house, Told what, string name) { foreach (var g in _here.Values) if (g.House == house) _crowd.Tell(g.P, what, name); }

        // ---------------------------------------------------------------- houses

        Known Need(long house)
        {
            if (!_known.TryGetValue(house, out var k)) _known[house] = k = new Known { Number = house };
            k.NeededAt = _tick;
            Books.Want(house);
            return k;
        }

        bool Opened(long house, byte[] bytes)
        {
            House h = new() { Id = (ulong)house };
            if (bytes != null && HouseSave.Read(bytes, out h) != CharacterSave.ReadResult.Ok) return false;
            if (!_known.TryGetValue(house, out var k)) _known[house] = k = new Known { Number = house, NeededAt = _tick };
            (k.Is, k.From) = (h, null);
            return true;
        }

        /// <summary>A house as far as this server knows it: some seconds old when another one holds it. For looking at only.</summary>
        /// <param name="look">Somebody has it open: it should be fresh.</param>
        House See(long house, bool look = false)
        {
            if (house == 0) return null;
            var k = _known.TryGetValue(house, out var known) ? known : Need(house);
            if (Books.Holds(house)) return k.Is;
            if (!look && _tick - k.LookedAt < (k.Is == null ? 60 : LookEvery)) return k.Is;
            k.LookedAt = _tick;
            if (Books.Copy(house) is { } copy && copy != k.From && HouseSave.Read(copy, out var h) == CharacterSave.ReadResult.Ok) (k.Is, k.From) = (h, copy);
            return k.Is;
        }

        internal void Step(int tick)
        {
            _tick = tick;
            foreach (var g in _here.Values)
            {
                if (tick - g.WroteAt >= PlayedEvery) Tell(g);
                if ((tick + g.P.Body.Id) % 180 == 0) Look(g);
            }
            if (tick % 60 != 0) return;
            _old.Clear();
            foreach (var g in _here.Values) if (Books.Of(g.P.Body) is { } now && now != g.Of) _old.Add(g);
            foreach (var g in _old) Again(g);
            _some.Clear();
            _some.AddRange(_known.Values);
            foreach (var k in _some)
            {
                if (tick - k.NeededAt > LetGoAfter && !_trips.ContainsKey(k.Number)) { Books.LetGo(k.Number); _known.Remove(k.Number); continue; }
                if (See(k.Number) is not { } h || h.Builders.Count == 0) continue;
                if (h.Contract.Week < HouseRules.Week(Now) && Books.Holds(k.Number)) { h.Contract.Turn(h, Now); Books.Changed(k.Number); }
                News(k);
            }
        }

        /// <summary>What the whole guild should hear, wherever the house is held.</summary>
        void News(Known k)
        {
            var h = k.Is;
            int paid = h.Contract.Paid ? h.Contract.Week : -1;
            if (k.Tier >= 0)
            {
                if (h.Tier > k.Tier) Say(k.Number, Told.HouseGrew, HouseRules.Name(h.Tier));
                if (h.RaisingEnds != k.Raising && h.Raising(Now)) Say(k.Number, Told.RaisingBegins, h.RaisingBy);
                if (paid > k.Paid) Say(k.Number, Told.WeekDone, GuildWeek.Offer(h.Id, h.Contract.Week, h.Contract.Taken).Name);
            }
            (k.Tier, k.Raising, k.Paid) = (h.Tier, h.RaisingEnds, Math.Max(k.Paid, paid));
        }

        /// <summary>Every few seconds for everybody: what their houses do for them.</summary>
        void Look(Guest g)
        {
            House h = null;
            if (g.House != 0)
            {
                Need(g.House);
                h = See(g.House);
                // a member who goes by another character now is called that
                if (h?.Member(g.Who) is { } b && b.Name != g.P.Name) Ask(g, Wish.Named);
            }
            // the house may be some seconds old when it is held elsewhere, and not know them yet
            if (!g.Told && h?.Member(g.Who) != null) { g.Told = true; State(g.P, g, h); }
            var perks = HousePerks.Best(g.Own.Perks(Now), h?.Perks(g.Who, Now) ?? default);
            // a guild's house that has not been read yet takes nothing away
            if (g.House == 0 || h != null) g.P.Body.Goods?.Raid?.Housed(in perks);
            Home(g, perks);
        }

        // ---------------------------------------------------------------- play

        void Did(Guest g, Deed deed)
        {
            int effort = g.Own.Week.Add(deed, Now);
            g.Dirty |= effort > 0;
            if (g.House == 0) { g.Own.AtHome(effort, Now); return; }
            g.Pending += effort;
            if (deed >= Deed.RunOut) g.Deeds[deed - Deed.RunOut]++;
        }

        /// <summary>Stores the account's own side, and tells the house what was done for it.</summary>
        void Tell(Guest g)
        {
            g.WroteAt = _tick;
            bool any = g.Pending > 0;
            foreach (int n in g.Deeds) any |= n > 0;
            if (any && g.House != 0)
            {
                Ask(g, Wish.Played, w => { w.Write(g.Pending); foreach (int n in g.Deeds) w.Write((ushort)n); });
                g.Pending = 0;
                Array.Clear(g.Deeds);
            }
            Keep(g);
        }

        void Keep(Guest g)
        {
            if (!g.Dirty || g.Unread) return;
            g.Dirty = false;
            g.Of.Keep(g.Own.Write());
        }

        /// <summary>Into a guild or out of one: what was not told yet builds their home.</summary>
        void Belong(Guest g, long house)
        {
            if (g.Pending > 0) { g.Own.AtHome(g.Pending, Now); g.Pending = 0; g.Dirty = true; }
            Array.Clear(g.Deeds);
            g.Of.Join(house);
            g.Told = false;
            if (house != 0) Need(house);
            Keep(g);
        }

        /// <summary>At a guild plot, and not in some dungeon below it.</summary>
        bool AtSite(Body b)
        {
            if (b.Dead || b.Goods is { InRaid: true } || Depths.Within(b.Feet)) return false;
            foreach (var s in Sites) if (Vector3.DistanceSquared(s, b.Feet) < AtHouseReach * AtHouseReach) return true;
            return Sites.Length == 0;
        }

        // ---------------------------------------------------------------- letters

        static byte[] Letter(Action<BinaryWriter> words)
        {
            var to = new MemoryStream();
            words(new BinaryWriter(to, Encoding.UTF8));
            return to.ToArray();
        }

        void Ask(Guest g, Wish wish, Action<BinaryWriter> more = null) => Ask(g, g.House, wish, more);
        void Ask(Guest g, long house, Wish wish, Action<BinaryWriter> more = null) =>
            Books.ToHouse(house, Letter(w => { w.Write((byte)wish); w.Write(g.Account); w.Write(g.Who); w.Write(g.P.Name); more?.Invoke(w); }));

        void Answer(long account, Reply reply, Action<BinaryWriter> more = null) { if (account != 0) Books.ToAccount(account, Letter(w => { w.Write((byte)reply); more?.Invoke(w); })); }
        void Answer(long account, Told what, string name = "") => Answer(account, Reply.Said, w => { w.Write((byte)what); w.Write(name); });
    }
}
