using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Accounts;
using Sapien.Combat;

namespace Sapien.Social
{
    /// <summary>A player as the others know them.</summary>
    public sealed class Person
    {
        /// <summary>Null when they stand on another server of the same world (Crowd.Abroad.cs).</summary>
        public Body Body;
        /// <summary>The character's number, theirs for good.</summary>
        public long Character;
        public string Name;
        public byte Class;
        /// <summary>The account's number. Never told to other players.</summary>
        public long Account;
        /// <summary>Friends and who is not heard; the account's.</summary>
        public Contacts Contacts;
        /// <summary>Their party, on the server that decides about it.</summary>
        public Party Party { get; internal set; }
        /// <summary>The number of their party wherever that is decided, on the server where they stand. 0 = none.</summary>
        public int Number { get; internal set; }

        /// <summary>For somebody elsewhere: which server has them, -1 while they are on the way between two; their body's number; and how they are.</summary>
        internal int At = -1, FarId, WaySince;
        internal bool FarInDungeon, SaidInDungeon;
        internal Vitals Vitals;
        public int Id => Body?.Id ?? FarId;

        internal Person AskedBy;
        /// <summary>The invitation is to a guild, not a party.</summary>
        internal bool AskedGuild;
        /// <summary>Which guild's house, and who asked, by the number the house knows them by.</summary>
        internal long AskedHouse;
        internal ulong AskedWho;
        /// <summary>When, and which server wants to hear the answer.</summary>
        internal int AskedAt, AskedFrom;
        internal float Breath = TalkRules.AtOnce;
        internal string Last = "";
        internal Channel LastTo;
        internal int LastAt = int.MinValue / 2, PointedAt = int.MinValue / 2, AliveNumber;
        internal bool InDungeon => Body == null ? FarInDungeon : Body.Goods is { InRaid: true };
    }

    /// <summary>
    /// Everybody on a server, for each other: names, parties, talking. Lives on the server's own thread, is told what players write
    /// (<see cref="Hear"/>) and writes back through <see cref="Write"/>. Nothing a player sends is believed: everything is asked of here.
    /// </summary>
    public sealed partial class Crowd
    {
        /// <summary>Metres within which somebody can be asked by pointing at them. By name there is no limit.</summary>
        public const float AskReach = 40f;
        /// <summary>Ticks between two words on how the others of a party are.</summary>
        public const int PulseEvery = 15;

        readonly List<Person> _all = new();
        readonly Dictionary<Body, Person> _of = new();
        readonly List<Party> _parties = new();
        readonly byte[] _page = new byte[LetterWriter.Most];
        int _number = Party.First, _tick;

        /// <summary>A letter to somebody. The bytes are only good during the call.</summary>
        public delegate void Post(Body to, ReadOnlySpan<byte> letter);
        public Post Write = (_, _) => { };

        public IReadOnlyList<Person> All => _all;
        public Person Find(Body b) => _of.GetValueOrDefault(b);
        public Person Find(string name) { foreach (var p in _all) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p; return null; }

        // ---------------------------------------------------------------- coming and going

        /// <summary>From here on accounts that are nobody's are numbered.</summary>
        const long Nobodys = 1L << 48;

        /// <param name="account">0 = nobody's: lists are kept only as long as they are here.</param>
        /// <param name="crossed">They come over the border from another server, and have been in the world all the time.</param>
        public Person Join(Body body, long character, string name, byte kind, long account = 0, Contacts contacts = null, bool crossed = false)
        {
            // over a border the body brings the number of its party along
            int number = crossed && body.Party >= Party.First ? body.Party : 0;
            var p = new Person
            {
                Body = body, Character = character, Name = name, Class = kind, AliveNumber = body.Party >= Party.First ? Fight.Alone(body) : body.Party,
                Account = account != 0 ? account : Nobodys + character, Contacts = contacts ?? new(), At = _which,
            };
            if (_far.TryGetValue(character, out var far)) Unplace(far);
            _all.Add(p);
            _of[body] = p;
            _here[character] = p;
            if (!crossed) CameOrWent(p, Told.CameOnline);
            Guilds.Enter(p);
            Announce(p, !crossed);
            if (_inParty.TryGetValue(character, out var party)) Back(party, party.Find(character), p);
            else if (Elsewhere(number)) Belong(p, number);
            else
            {
                body.Party = p.AliveNumber;
                // who comes from another server may still have a party of that one on the screen
                NoList(p);
            }
            Uninvite(p);
            return p;
        }

        /// <summary>Their place in a party is kept for a while.</summary>
        /// <param name="crossing">Only over the border: nobody has gone.</param>
        public void Leave(Body body, bool crossing = false)
        {
            Guilds.Leave(body);
            if (!_of.Remove(body, out var p)) return;
            _all.Remove(p);
            if (_here.GetValueOrDefault(p.Character) == p) _here.Remove(p.Character);
            _sought.RemoveAll(s => s.who == p);
            if (crossing && Send != null)
            {
                To(Everyone, Word.Going, w => w.Write(p.Character));
                OnTheWay(p.Character, p.Name, p.Class, p.Account, p.Id);
                return;
            }
            To(Everyone, Word.Gone, w => { w.Write(p.Character); Unheard(w, p); });
            foreach (var o in _all) if (o.AskedBy == p) o.AskedBy = null;
            CameOrWent(p, Told.WentOffline);
            if (p.Party is { } party) Away(party, party.Find(p.Character));
        }

        void Away(Party party, Member m)
        {
            if (m.Here is { } p) p.Party = null;
            (m.Here, m.AwaySince, party.Changed) = (null, _tick, true);
            Tell(party, Told.LineLost, m.Name);
            // whoever is still here leads
            if (party.Leader == m && party.Members.Find(o => o.Here != null) is { } next) Lead(party, next);
        }

        public void Step(int tick)
        {
            _tick = tick;
            Guilds.Step(tick);
            foreach (var p in _all)
            {
                p.Breath = MathF.Min(TalkRules.AtOnce, p.Breath + 1f / (60f * TalkRules.Every));
                if (p.AskedBy is { } by && tick - p.AskedAt > Party.AskedFor) { p.AskedBy = null; Tell(by, Told.NoAnswer, p.Name); Uninvite(p); }
            }
            StepAbroad();
            for (int i = _parties.Count - 1; i >= 0; i--)
            {
                var party = _parties[i];
                for (int k = party.Members.Count - 1; k >= 0; k--)
                    if (party.Members[k] is { Here: null } gone && tick - gone.AwaySince > Party.KeptFor) { Out(party, gone); Tell(party, Told.Went, gone.Name); }
                if (Over(party)) continue;
                if (party.Changed) { party.Changed = false; foreach (var m in party.Members) if (m.Here is { } p) List(party, p); }
                if ((tick + party.Number) % PulseEvery == 0) Pulse(party);
            }
        }

        // ---------------------------------------------------------------- what players write

        public void Hear(Body from, ReadOnlySpan<byte> letter)
        {
            if (Find(from) is not { } p || letter.Length > LetterWriter.Most) return;
            var r = new LetterReader(letter);
            switch (r.About)
            {
                case About.Say: { var to = (Channel)r.Byte(); string words = r.Rest(); if (!r.Bad) Say(p, to, words); break; }
                case About.Whisper: { string name = r.Words(), words = r.Rest(); if (!r.Bad) Whisper(p, name, words); break; }
                case About.WhoAre: Names(p, ref r); break;
                case About.AskIn: { int id = r.Int(); string name = r.Words(); if (!r.Bad) Ask(p, id, name); break; }
                case About.Answer: { bool yes = r.Byte() == 1; if (!r.Bad) Answer(p, yes); break; }
                case About.Go or About.SendOut or About.MakeLeader or About.TakeRole or About.Point:
                    if (r.About == About.Go && p.InDungeon) Tell(p, Told.InDungeon);
                    else if (Elsewhere(p.Number)) Forward(p, letter);
                    else Order(p, r);
                    break;
                case About.Turn: { var page = (Page)r.Byte(); int at = r.Byte(); if (!r.Bad) Turn(p, page, at); break; }
                case About.Befriend: { string name = r.Words(); if (!r.Bad) Add(p, name, true); break; }
                case About.Ignore: { string name = r.Words(); if (!r.Bad) Add(p, name, false); break; }
                case About.Unfriend: { string name = r.Words(); if (!r.Bad) Drop(p, name, true); break; }
                case About.Unignore: { string name = r.Words(); if (!r.Bad) Drop(p, name, false); break; }
                case About.NoteOn: { string name = r.Words(), note = r.Words(); if (!r.Bad) Note(p, name, note); break; }
                case >= About.Found and <= About.TripStart: Guilds.Hear(p, ref r); break;
            }
        }

        /// <summary>What one of a party wants of it, on the server that decides about it, wherever they stand.</summary>
        void Order(Person p, LetterReader r)
        {
            switch (r.About)
            {
                case About.AskIn: { r.Int(); string name = r.Words(); if (!r.Bad) Ask(p, 0, name); break; }
                case About.Say: { r.Byte(); string words = r.Rest(); if (!r.Bad) SayToParty(p, words); break; }
                case About.Go: Go(p); break;
                case About.SendOut: if (Led(p, r.Byte()) is { } out_ && out_.Here != p) SendOut(p.Party, out_); break;
                case About.MakeLeader: if (Led(p, r.Byte()) is { Here: not null } next) { Lead(p.Party, next); Tell(p.Party, Told.NewLeader, next.Name); } break;
                case About.TakeRole: { int role = r.Byte(); if (!r.Bad && role <= (int)Role.Striker && p.Party?.Find(p.Character) is { } m && m.Role != (Role)role) { m.Role = (Role)role; p.Party.Changed = true; } break; }
                case About.Point: { var at = r.Place(); if (!r.Bad) Point(p, at); break; }
            }
        }

        // ---------------------------------------------------------------- names

        /// <summary>Inside a dungeon a stranger's name is not known; whoever stands on their own there stays a stranger.</summary>
        static bool Knows(Person p, Person of) => p == of || p.Number != 0 && p.Number == of.Number || !p.InDungeon && !of.InDungeon;
        public const string Stranger = "A stranger";

        void Names(Person p, ref LetterReader r)
        {
            var w = new LetterWriter(_page, About.Names);
            for (int n = 0; n < 24 && r.More; n++)
            {
                int id = r.Short() & 0xffff;
                if (r.Bad) return;
                if (Someone(id) is not { } of) continue;
                w.Short(id);
                w.Words(Knows(p, of) ? of.Name : "");
            }
            if (w.Done.Length > 1) Write(p.Body, w.Done);
        }

        // ---------------------------------------------------------------- talking

        void Say(Person p, Channel to, string said)
        {
            string words = TalkRules.Clean(said);
            if (words.Length == 0 || to > Channel.Zone) return;
            if (to == Channel.Party && p.Number == 0) { Tell(p, Told.NoParty); return; }
            if (to == Channel.Guild && Guilds.HouseOf(p.Body) == 0) { Tell(p, Told.NoGuild); return; }
            if (to == Channel.Zone && p.InDungeon) { Tell(p, Told.NotHere); return; }
            if (!MaySpeak(p, to, words)) return;
            long guild = to == Channel.Guild ? Guilds.HouseOf(p.Body) : 0;
            if (to == Channel.Party)
            {
                if (!Elsewhere(p.Number)) { SayToParty(p, words); return; }
                var w = new LetterWriter(_page, About.Say);
                w.Byte((int)to); Long(ref w, words);
                Forward(p, w.Done);
                return;
            }
            var at = p.Body.Feet;
            foreach (var o in _all)
                if (Hears(o, to, guild, at, p.InDungeon) && !o.Contacts.Ignores(p.Account)) Say(o, to, Knows(o, p) ? p.Name : Stranger, p.Id, words);
            // a dungeon is whole on one server
            if (p.InDungeon && to != Channel.Guild) return;
            To(to is Channel.Say or Channel.Yell ? NextDoor : Everyone, Word.Said, w =>
            {
                w.Write((byte)to); w.Write(guild); w.Write(p.Account); w.Write(p.Name); w.Write((ushort)p.Id); w.Write(at.X); w.Write(at.Y); w.Write(at.Z); w.Write(p.InDungeon); w.Write(words);
            });
        }

        bool Hears(Person o, Channel to, long guild, Vector3 at, bool inside) => to switch
        {
            Channel.Guild => guild != 0 && Guilds.HouseOf(o.Body) == guild,
            Channel.Zone => !o.InDungeon,
            Channel.Yell => o.InDungeon == inside && Vector3.DistanceSquared(o.Body.Feet, at) <= TalkRules.YellReach * TalkRules.YellReach,
            _ => o.InDungeon == inside && Vector3.DistanceSquared(o.Body.Feet, at) <= TalkRules.SayReach * TalkRules.SayReach,
        };

        void SayToParty(Person p, string words)
        {
            if (p.Party == null) return;
            foreach (var m in p.Party.Members) if (m.Here is { } o) Say(o, Channel.Party, p.Name, p.Id, words);
        }

        void Whisper(Person p, string name, string said)
        {
            string words = TalkRules.Clean(said);
            if (words.Length == 0) return;
            if (Someone(name) is not { } to) { Tell(p, Told.NobodyThere, name); return; }
            if (to == p) { Tell(p, Told.Yourself); return; }
            if (!MaySpeak(p, Channel.Whisper, words)) return;
            // whoever is not heard is not told so
            if (to.Body == null) To(to.At, Word.Whisper, w => { w.Write(to.Character); w.Write(p.Account); w.Write(p.Name); w.Write((ushort)p.Id); w.Write(words); });
            else if (!to.Contacts.Ignores(p.Account)) Say(to, Channel.Whisper, p.Name, p.Id, words);
            Say(p, Channel.Sent, to.Name, to.Id, words);
        }

        bool MaySpeak(Person p, Channel to, string words)
        {
            float cost = to == Channel.Zone ? TalkRules.ZoneCost : 1f;
            if (p.Breath < cost) { Tell(p, Told.TooFast); return false; }
            if (to == p.LastTo && words == p.Last && _tick - p.LastAt < TalkRules.SameWithin * 60) { Tell(p, Told.SameAgain); return false; }
            p.Breath -= cost;
            (p.Last, p.LastTo, p.LastAt) = (words, to, _tick);
            return true;
        }

        void Say(Person to, Channel how, string name, int id, string words)
        {
            var w = new LetterWriter(_page, About.Heard);
            w.Byte((int)how); w.Short(id); w.Words(name); Long(ref w, words);
            Bring(to, w.Done);
        }

        /// <summary>Words can be longer than 255 bytes, so they go in pieces.</summary>
        internal static void Long(ref LetterWriter w, string words)
        {
            for (int i = 0; i < words.Length;)
            {
                int n = Math.Min(60, words.Length - i);
                if (i + n < words.Length && char.IsHighSurrogate(words[i + n - 1])) n--;
                w.Words(words.Substring(i, n));
                i += n;
            }
        }

        // ---------------------------------------------------------------- parties

        void Ask(Person p, int id, string name)
        {
            var who = id != 0 ? Someone(id) : Someone(name);
            if (who == null) { Tell(p, Told.NobodyThere, name); return; }
            if (id != 0 && !((who.Body?.Feet ?? Where(id)) is { } at && Vector3.Distance(at, p.Body.Feet) <= AskReach)) { Tell(p, Told.TooFar, who.Name); return; }
            if (who == p) { Tell(p, Told.Yourself); return; }
            // a party is what one came in with: strangers inside have truces instead
            if (p.InDungeon) { Tell(p, Told.InDungeon); return; }
            if (Elsewhere(p.Number))
            {
                var w = new LetterWriter(_page, About.AskIn);
                w.Int(0); w.Words(who.Name);
                Forward(p, w.Done);
                return;
            }
            int number = p.Party?.Number ?? 0, people = p.Party?.Members.Count ?? 1;
            if (p.Party?.Find(who.Character) != null) { Tell(p, Told.AlreadyTogether, who.Name); return; }
            if (p.Party != null && p.Party.Leader.Here != p) { Tell(p, who.Number != 0 ? Told.HasParty : Told.NotLeader, who.Name); return; }
            if (people >= Party.Most) { Tell(p, who.Number != 0 ? Told.HasParty : Told.PartyFull, who.Name); return; }
            if (who.Body == null) { To(who.At, Word.Invite, w => { w.Write(who.Character); w.Write(p.Character); w.Write(people); w.Write(number); }); return; }
            if (MayAsk(p, who, number)) Invite(p, who, "", people, _which);
        }

        /// <summary>On the server where the one stands who is asked.</summary>
        bool MayAsk(Person p, Person who, int number)
        {
            if (who.Number != 0) { Tell(p, who.Number == number ? Told.AlreadyTogether : Told.HasParty, who.Name); return false; }
            if (who.AskedBy != null) { Tell(p, Told.Busy, who.Name); return false; }
            return true;
        }

        /// <param name="guild">Its name, or "" for a party.</param>
        internal void Invite(Person p, Person who, string guild, int people, long house, ulong by)
        {
            Invite(p, who, guild, people, _which);
            (who.AskedHouse, who.AskedWho) = (house, by);
        }
        void Invite(Person p, Person who, string guild, int people, int from)
        {
            Tell(p, Told.AskedThem, who.Name);
            if (who.Contacts.Ignores(p.Account)) return;
            (who.AskedBy, who.AskedAt, who.AskedGuild, who.AskedFrom) = (p, _tick, guild != "", from);
            var w = new LetterWriter(_page, About.Invited);
            w.Words(p.Name); w.Byte(Math.Min(255, people)); w.Byte(Party.AskedFor / 60); w.Words(guild);
            Write(who.Body, w.Done);
        }

        void Uninvite(Person p) { var w = new LetterWriter(_page, About.Invited); w.Words(""); w.Byte(0); w.Byte(0); w.Words(""); Write(p.Body, w.Done); }

        void Answer(Person p, bool yes)
        {
            // whoever asked may have crossed a border since
            if (p.AskedBy is not { } asked) return;
            p.AskedBy = null;
            if (yes && p.AskedGuild) { Guilds.Into(p.AskedHouse, p.AskedWho, p); return; }
            if (Someone(asked.Character) is not { } by) return;
            if (!yes) { Tell(by, Told.SaidNo, p.Name); return; }
            if (p.Number != 0) return;
            if (p.InDungeon) { Tell(p, Told.InDungeon); return; }
            if (p.AskedFrom != _which) To(p.AskedFrom, Word.Answered, w => { w.Write(p.Character); w.Write(by.Character); w.Write(yes); });
            else Answered(p, by, yes);
        }

        /// <summary>On the server that asked for somebody, which decides about the party from now on.</summary>
        void Answered(Person p, Person by, bool yes)
        {
            if (!yes || p.Party != null) return;
            if (by.InDungeon) { Tell(p, Told.InDungeon); return; }
            // they have joined another party themselves meanwhile
            if (by.Party == null && by.Number != 0) { Tell(p, Told.HasParty, by.Name); return; }
            var party = by.Party;
            if (party == null)
            {
                party = new Party { Number = _number++ };
                _parties.Add(party);
                Into(party, by);
            }
            else if (party.Members.Count >= Party.Most) { Tell(p, Told.PartyFull); return; }
            Into(party, p);
            Tell(party, Told.CameIn, p.Name);
        }

        void Into(Party party, Person p)
        {
            party.Members.Add(new() { Character = p.Character, Name = p.Name, Class = p.Class, Role = p.Class == (byte)SkillClass.Healing ? Role.Mender : Role.Any, Here = p });
            (p.Party, party.Changed) = (party, true);
            _inParty[p.Character] = party;
            Belong(p, party.Number);
        }

        void Go(Person p)
        {
            if (p.Party is not { } party) { Tell(p, Told.NoParty); return; }
            if (p.InDungeon) { Tell(p, Told.InDungeon); return; }
            Out(party, party.Find(p.Character));
            Tell(party, Told.Went, p.Name);
            Over(party);
        }

        /// <summary>One of the party its leader named, or null when this is not the leader.</summary>
        Member Led(Person p, int place)
        {
            if (p.Party == null) { Tell(p, Told.NoParty); return null; }
            if (p.Party.Leader.Here != p) { Tell(p, Told.NotLeader); return null; }
            return place < p.Party.Members.Count ? p.Party.Members[place] : null;
        }

        void SendOut(Party party, Member who)
        {
            if (who.Here is { InDungeon: true }) { Tell(party.Leader.Here, Told.InDungeon); return; }
            if (who.Here != null) Tell(who.Here, Told.YouWereSentOut);
            Out(party, who);
            Tell(party, Told.SentOut, who.Name);
            Over(party);
        }

        static void Lead(Party party, Member m) { party.Members.Remove(m); party.Members.Insert(0, m); party.Changed = true; }

        void Out(Party party, Member m)
        {
            party.Members.Remove(m);
            party.Changed = true;
            _inParty.Remove(m.Character);
            if (m.Here is not { } p) return;
            p.Party = null;
            BelongNot(p, party.Number);
        }

        /// <summary>Nobody is a party alone.</summary>
        bool Over(Party party)
        {
            if (party.Members.Count > 1 && party.Members.Exists(m => m.Here != null)) return false;
            if (party.Members.Count == 1 && party.Members[0].Here is { InDungeon: true }) return false;
            while (party.Members.Count > 0) { var last = party.Members[0]; Out(party, last); if (last.Here != null) Tell(last.Here, Told.PartyOver); }
            _parties.Remove(party);
            return true;
        }

        /// <summary>Who is in it: only when that changed.</summary>
        void List(Party party, Person to)
        {
            var w = new LetterWriter(_page, About.PartyIs);
            w.Byte(party.Members.Count);
            w.Byte(party.Members.FindIndex(m => m.Here == to));
            foreach (var m in party.Members) { w.Short(m.Here?.Id ?? 0); w.Words(m.Name); w.Byte(m.Class); w.Byte((int)m.Role); }
            Bring(to, w.Done);
        }

        /// <summary>How they all are, wherever they are: health, mana, level, place.</summary>
        void Pulse(Party party)
        {
            var w = new LetterWriter(_page, About.PartyPulse);
            w.Byte(party.Members.Count);
            foreach (var m in party.Members)
            {
                if (m.Here is not { } p) { w.Byte((int)Mood.Away); continue; }
                var v = p.Body != null ? Now(p) : p.Vitals;
                w.Byte((int)v.Mood); w.Short(v.Health); w.Short(v.Most); w.Byte(v.Mana); w.Byte(v.Level); w.Place(v.At);
            }
            foreach (var m in party.Members) if (m.Here is { } p) Bring(p, w.Done);
        }

        void Point(Person p, Vector3 at)
        {
            if (p.Party == null || _tick - p.PointedAt < 30) return;
            p.PointedAt = _tick;
            var w = new LetterWriter(_page, About.Pointed);
            w.Byte(p.Party.Members.FindIndex(m => m.Here == p)); w.Place(at);
            foreach (var m in p.Party.Members) if (m.Here is { } o) Bring(o, w.Done);
        }

        // ---------------------------------------------------------------- short answers

        internal void Tell(Person p, Told what, string name = "") { var w = new LetterWriter(_page, About.Told); w.Byte((int)what); w.Words(name); Bring(p, w.Done); }
        void Tell(Party party, Told what, string name, Person but = null) { foreach (var m in party.Members) if (m.Here is { } p && p != but) Tell(p, what, name); }
    }

    /// <summary>How one of a party is, as bits.</summary>
    [Flags] public enum Mood : byte { Dead = 1, InDungeon = 2, Hidden = 4, Away = 128 }
}
