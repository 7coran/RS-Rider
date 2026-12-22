using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Sapien.Combat;

namespace Sapien.Social
{
    // A world on several servers: everybody knows who is in it, and a party, a whisper and the guild's talk reach across all of them.
    //
    // Who decides: about a player, the server where they stand; about a party, the server where it was made, for as long as it lasts (its number
    // says which). There the members who stand elsewhere are people like any other, only without a body: what they write is sent there, and what is written to them goes
    // where they are. What was lost while a line between servers was broken is found by comparing sums, and told again.
    public sealed partial class Crowd
    {
        enum Word : byte { Here, Gone, Going, Sum, TellAll, All, ForYou, From, Belong, BelongNot, Refuse, Alive, Invite, Answered, Whisper, Said, InviteToGuild }

        /// <summary>Everybody; and only the servers next door.</summary>
        public const int Everyone = 255, NextDoor = 254;
        /// <summary>Ticks between two sums; without one after which a server's people count as gone; and how long somebody may be on the way between two.</summary>
        const int SumEvery = 120, SilentFor = 600, WayFor = 600;

        /// <summary>To another server, by its place in the row, or <see cref="Everyone"/>, or <see cref="NextDoor"/>.</summary>
        public Action<int, byte[]> Send { get; private set; }
        /// <summary>Where a body stands that is only seen here and belongs to a neighbour.</summary>
        public Func<int, Vector3?> Where = _ => null;

        int _which, _row = 1;
        readonly Dictionary<long, Person> _here = new(), _far = new();
        readonly Dictionary<string, Person> _farByName = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, Person> _farById = new();
        /// <summary>The parties made here, by their people.</summary>
        readonly Dictionary<long, Party> _inParty = new();
        readonly List<(long who, int since)> _between = new();
        Server[] _servers = Array.Empty<Server>();
        struct Server { public int HeardAt, People; public long Sum; public bool Known; }

        /// <summary>One of several servers side by side. Before anybody comes in.</summary>
        public void Beside(int which, int of, Action<int, byte[]> send)
        {
            (_which, _row, Send, _servers) = (which, of, send, new Server[of]);
            _number = Party.First + which * PartOfNumbers;
        }
        int PartOfNumbers => (int.MaxValue - Party.First) / _row;
        /// <summary>The server that decides about a party.</summary>
        int HomeOf(int number) => (number - Party.First) / PartOfNumbers;
        bool Elsewhere(int number) => number != 0 && HomeOf(number) != _which;

        /// <summary>How many people of other servers are known here.</summary>
        public int Far => _far.Count;

        Person Someone(long character) => _here.GetValueOrDefault(character) ?? _far.GetValueOrDefault(character);
        Person Someone(string name) => Find(name) ?? _farByName.GetValueOrDefault(name);
        Person Someone(int id) { foreach (var o in _all) if (o.Body.Id == id) return o; return _farById.GetValueOrDefault(id); }

        internal Person Anybody(int id, string name) => id != 0 ? Someone(id) : Someone(name);

        /// <summary>Into a guild, and they stand on another server: whether they can be asked is known there.</summary>
        internal void InviteFar(Person p, Person who, string guild, int people, long house, ulong by)
        {
            if (who.At < 0) { Tell(p, Told.OneMoment); return; }
            To(who.At, Word.InviteToGuild, w => { w.Write(who.Character); w.Write(p.Character); w.Write(guild); w.Write(people); w.Write(house); w.Write(by); });
        }

        void Bring(Person p, ReadOnlySpan<byte> letter)
        {
            if (p.Body != null) { Write(p.Body, letter); return; }
            if (p.At < 0) return;       // on the way: told again when they have arrived
            var bytes = letter.ToArray();
            To(p.At, Word.ForYou, w => { w.Write(p.Character); w.Write((ushort)bytes.Length); w.Write(bytes); });
        }

        void To(int server, Word word, Action<BinaryWriter> what)
        {
            if (Send == null || server == _which) return;
            using var to = new MemoryStream();
            using var w = new BinaryWriter(to);
            w.Write((byte)word);
            what(w);
            w.Flush();
            Send(server, to.ToArray());
        }

        // ---------------------------------------------------------------- who is where

        static long Sum(Person p, int id) => unchecked((p.Character * 0x7FFFFFFF + id) * 6364136223846793005L);

        void Tell(BinaryWriter w, Person p)
        {
            w.Write(p.Character); w.Write(p.Name); w.Write(p.Class); w.Write(p.Account); w.Write((ushort)p.Id); w.Write(p.InDungeon);
        }

        void Announce(Person p, bool cameNow)
        {
            p.SaidInDungeon = p.InDungeon;
            To(Everyone, Word.Here, w => { Tell(w, p); w.Write(cameNow); if (cameNow) Unheard(w, p); });
        }

        /// <summary>Whoever is not heard by somebody is not told that they came or went.</summary>
        static void Unheard(BinaryWriter w, Person p)
        {
            var ignored = p.Contacts.Ignored;
            w.Write((byte)Math.Min(255, ignored.Count));
            for (int i = 0; i < Math.Min(255, ignored.Count); i++) w.Write(ignored[i].Account);
        }

        void TellFriends(BinaryReader r, long account, string name, Told what)
        {
            var not = new HashSet<long>();
            for (int n = r.ReadByte(); n > 0; n--) not.Add(r.ReadInt64());
            foreach (var o in _all) if (o.Contacts.IsFriend(account) && !not.Contains(o.Account)) Tell(o, what, name);
        }

        Person Place(BinaryReader r, int server)
        {
            long character = r.ReadInt64();
            var (name, kind, account, id, inside) = (r.ReadString(), r.ReadByte(), r.ReadInt64(), r.ReadUInt16(), r.ReadBoolean());
            if (_here.ContainsKey(character)) return null;      // here after all; the sums will show whether that stays so
            return Place(character, name, kind, account, id, inside, server);
        }

        Person Place(long character, string name, byte kind, long account, int id, bool inside, int server)
        {
            if (_far.TryGetValue(character, out var p)) Unplace(p);
            else p = new Person { Character = character };
            (p.Name, p.Class, p.Account, p.FarId, p.FarInDungeon, p.At) = (name, kind, account, id, inside, server);
            _far[character] = p;
            _farByName[name] = p;
            _farById[id] = p;
            if (server >= 0) { _servers[server].People++; _servers[server].Sum ^= Sum(p, id); }
            if (_inParty.TryGetValue(character, out var party)) Back(party, party.Find(character), p);
            return p;
        }

        /// <summary>Out of the lists; the person stays the same one if they are put back.</summary>
        void Unplace(Person p)
        {
            _far.Remove(p.Character);
            if (_farByName.GetValueOrDefault(p.Name) == p) _farByName.Remove(p.Name);
            if (_farById.GetValueOrDefault(p.Id) == p) _farById.Remove(p.Id);
            if (p.At >= 0) { _servers[p.At].People--; _servers[p.At].Sum ^= Sum(p, p.Id); }
        }

        void Lost(Person p)
        {
            Unplace(p);
            if (_inParty.TryGetValue(p.Character, out var party)) Away(party, party.Find(p.Character));
        }

        /// <summary>One of a party made here stands somewhere, here or not.</summary>
        void Back(Party party, Member m, Person p)
        {
            bool away = m.Here == null;
            (m.Here, m.Name, p.Party) = (p, p.Name, party);
            Belong(p, party.Number);
            // who stands elsewhere may have had the list from nobody yet
            party.Changed = true;
            if (away) Tell(party, Told.LineBack, p.Name, but: p);
        }

        void Belong(Person p, int number)
        {
            if (p.Body == null) { if (p.At >= 0) To(p.At, Word.Belong, w => { w.Write(p.Character); w.Write(number); }); return; }
            p.Number = number;
            p.Body.Party = number;
        }

        void BelongNot(Person p, int number)
        {
            if (p.Body == null) { if (p.At >= 0) To(p.At, Word.BelongNot, w => { w.Write(p.Character); w.Write(number); }); return; }
            if (p.Number != number) return;
            p.Number = 0;
            p.Body.Party = p.AliveNumber;
            NoList(p);
        }

        void NoList(Person p) { var w = new LetterWriter(_page, About.PartyIs); w.Byte(0); w.Byte(0); Bring(p, w.Done); }

        // ---------------------------------------------------------------- every tick

        void StepAbroad()
        {
            if (Send == null) return;
            for (int i = 0; i < _all.Count; i++)
            {
                var p = _all[i];
                if (p.InDungeon != p.SaidInDungeon) Announce(p, false);
                if (!Elsewhere(p.Number)) continue;
                int home = HomeOf(p.Number);
                if (_tick - _servers[home].HeardAt > Party.KeptFor) { BelongNot(p, p.Number); Tell(p, Told.PartyOver); continue; }
                if ((_tick + p.Id) % PulseEvery != 0) continue;
                var v = Now(p);
                To(home, Word.Alive, w =>
                {
                    w.Write(p.Character); w.Write(p.Number); w.Write((byte)v.Mood); w.Write(v.Health); w.Write(v.Most); w.Write(v.Mana); w.Write(v.Level);
                    w.Write(v.At.X); w.Write(v.At.Y); w.Write(v.At.Z);
                });
            }
            for (int i = _between.Count - 1; i >= 0; i--)
            {
                var (who, since) = _between[i];
                bool still = _far.TryGetValue(who, out var p) && p.At < 0 && p.WaySince == since;
                if (still && _tick - since <= WayFor) continue;
                _between.RemoveAt(i);
                if (still) Lost(p);
            }
            if (_tick % SumEvery != 0) return;
            long sum = 0;
            foreach (var p in _all) sum ^= Sum(p, p.Id);
            To(Everyone, Word.Sum, w => { w.Write(_all.Count); w.Write(sum); });
            for (int s = 0; s < _servers.Length; s++)
            {
                ref var server = ref _servers[s];
                if (!server.Known || _tick - server.HeardAt <= SilentFor) continue;
                server.Known = false;
                foreach (var p in new List<Person>(_far.Values)) if (p.At == s) Lost(p);
            }
            // whatever word was lost on the way to people who stand elsewhere is told again now and then
            if (_tick % (SumEvery * 4) == 0)
                foreach (var party in _parties)
                    foreach (var m in party.Members)
                        if (m.Here is { Body: null } p) { Belong(p, party.Number); List(party, p); }
        }

        /// <summary>How somebody is who stands here.</summary>
        Vitals Now(Person p)
        {
            var b = p.Body;
            ref readonly var kit = ref b.Seat.Kit.Loadout;
            return new Vitals
            {
                Mood = (b.Dead ? Mood.Dead : 0) | (p.InDungeon ? Mood.InDungeon : 0) | (!b.Dead && b.Seat.State.Skills.IsStealthed(_tick) ? Mood.Hidden : 0),
                Health = (short)Math.Clamp(b.Health, 0, 32767), Most = (short)Math.Min(32767, b.MaxHealth),
                Mana = kit.ManaMax > 0 ? (byte)Math.Clamp(b.Seat.State.Skills.Mana * 255L / kit.ManaMax, 0, 255) : (byte)0,
                Level = (byte)(b.Goods?.Goods.Level ?? 1), At = b.Feet,
            };
        }

        // ---------------------------------------------------------------- what other servers say

        /// <summary>From another server, by its place in the row. They are ours: what they say is believed, but nothing they say may stop this one.</summary>
        public void Learn(int from, byte[] what)
        {
            if (from < 0 || from >= _servers.Length || from == _which) return;
            using var r = new BinaryReader(new MemoryStream(what));
            try { Learn(from, (Word)r.ReadByte(), r); }
            catch (Exception e) when (e is EndOfStreamException or FormatException) { }
        }

        void Learn(int from, Word word, BinaryReader r)
        {
            switch (word)
            {
                case Word.Here:
                {
                    var p = Place(r, from);
                    if (r.ReadBoolean() && p != null) TellFriends(r, p.Account, p.Name, Told.CameOnline);
                    break;
                }
                case Word.Gone:
                {
                    if (_far.GetValueOrDefault(r.ReadInt64()) is not { } p || p.At != from) break;
                    Lost(p);
                    TellFriends(r, p.Account, p.Name, Told.WentOffline);
                    break;
                }
                case Word.Going:
                {
                    if (_far.GetValueOrDefault(r.ReadInt64()) is not { } p || p.At != from) break;
                    OnTheWay(p.Character, p.Name, p.Class, p.Account, p.Id);
                    break;
                }
                case Word.Sum:
                {
                    ref var s = ref _servers[from];
                    (s.HeardAt, s.Known) = (_tick, true);
                    if (r.ReadInt32() != s.People || r.ReadInt64() != s.Sum) To(from, Word.TellAll, _ => { });
                    break;
                }
                case Word.TellAll: To(from, Word.All, w => { w.Write(_all.Count); foreach (var p in _all) Tell(w, p); }); break;
                case Word.All:
                {
                    var there = new HashSet<long>();
                    for (int n = r.ReadInt32(); n > 0; n--) if (Place(r, from) is { } p) there.Add(p.Character);
                    foreach (var p in new List<Person>(_far.Values)) if (p.At == from && !there.Contains(p.Character)) Lost(p);
                    break;
                }
                case Word.ForYou:
                {
                    var p = Someone(r.ReadInt64());
                    if (p != null && (p.Body != null || p.At != from)) Bring(p, r.ReadBytes(r.ReadUInt16()));
                    break;
                }
                case Word.From:
                {
                    if (Someone(r.ReadInt64()) is not { } p) break;
                    int number = r.ReadInt32();
                    if (p.Party?.Number != number) { BelongNot(p, number); break; }
                    Order(p, new LetterReader(r.ReadBytes(r.ReadUInt16())));
                    break;
                }
                case Word.Belong:
                {
                    long who = r.ReadInt64();
                    int number = r.ReadInt32();
                    if (_here.GetValueOrDefault(who) is not { } p) break;
                    // they are in another one by now
                    if (p.Number != 0 && p.Number != number) To(from, Word.Refuse, w => { w.Write(who); w.Write(number); });
                    else Belong(p, number);
                    break;
                }
                case Word.BelongNot: { if (_here.GetValueOrDefault(r.ReadInt64()) is { } p) BelongNot(p, r.ReadInt32()); break; }
                case Word.Refuse:
                {
                    long who = r.ReadInt64();
                    if (!_inParty.TryGetValue(who, out var party) || party.Number != r.ReadInt32()) break;
                    var m = party.Find(who);
                    Out(party, m);
                    Tell(party, Told.Went, m.Name);
                    Over(party);
                    break;
                }
                case Word.Alive:
                {
                    long who = r.ReadInt64();
                    int number = r.ReadInt32();
                    if (!_inParty.TryGetValue(who, out var party) || party.Number != number) { To(from, Word.BelongNot, w => { w.Write(who); w.Write(number); }); break; }
                    if (_far.GetValueOrDefault(who) is not { } p) break;
                    p.Vitals = new Vitals { Mood = (Mood)r.ReadByte(), Health = r.ReadInt16(), Most = r.ReadInt16(), Mana = r.ReadByte(), Level = r.ReadByte(), At = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
                    break;
                }
                case Word.Invite:
                {
                    if (_here.GetValueOrDefault(r.ReadInt64()) is not { } who || Someone(r.ReadInt64()) is not { } by) break;
                    int people = r.ReadInt32(), number = r.ReadInt32();
                    if (MayAsk(by, who, number)) Invite(by, who, "", people, from);
                    break;
                }
                case Word.Answered:
                {
                    if (Someone(r.ReadInt64()) is { } p && Someone(r.ReadInt64()) is { } by) Answered(p, by, r.ReadBoolean());
                    break;
                }
                case Word.InviteToGuild:
                {
                    if (_here.GetValueOrDefault(r.ReadInt64()) is not { } who || Someone(r.ReadInt64()) is not { } by || Guilds == null) break;
                    var (guild, people, house, asks) = (r.ReadString(), r.ReadInt32(), r.ReadInt64(), r.ReadUInt64());
                    if (guild == "") break;
                    if (Guilds.NotToAsk(who) is { } no) Tell(by, no, who.Name);
                    else if (who.AskedBy != null) Tell(by, Told.Busy, who.Name);
                    else Invite(by, who, guild, people, house, asks);
                    break;
                }
                case Word.Whisper:
                {
                    if (_here.GetValueOrDefault(r.ReadInt64()) is not { } to) break;
                    long account = r.ReadInt64();
                    if (!to.Contacts.Ignores(account)) Say(to, Channel.Whisper, r.ReadString(), r.ReadUInt16(), r.ReadString());
                    break;
                }
                case Word.Said:
                {
                    var how = (Channel)r.ReadByte();
                    var (guild, account, name, id) = (r.ReadInt64(), r.ReadInt64(), r.ReadString(), r.ReadUInt16());
                    var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    bool inside = r.ReadBoolean();
                    string words = r.ReadString();
                    foreach (var o in _all)
                        if (Hears(o, how, guild, at, inside) && !o.Contacts.Ignores(account)) Say(o, how, o.InDungeon || inside ? Stranger : name, id, words);
                    break;
                }
            }
        }

        void OnTheWay(long character, string name, byte kind, long account, int id)
        {
            Place(character, name, kind, account, id, false, -1).WaySince = _tick;
            _between.Add((character, _tick));
        }

        /// <summary>To the server that decides about their party.</summary>
        void Forward(Person p, ReadOnlySpan<byte> letter)
        {
            var bytes = letter.ToArray();
            To(HomeOf(p.Number), Word.From, w => { w.Write(p.Character); w.Write(p.Number); w.Write((ushort)bytes.Length); w.Write(bytes); });
        }
    }

    /// <summary>How one of a party is, for the others.</summary>
    struct Vitals { public Mood Mood; public short Health, Most; public byte Mana, Level; public Vector3 At; }
}
