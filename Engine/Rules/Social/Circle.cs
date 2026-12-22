using System;
using System.Collections.Generic;
using System.Numerics;

namespace Sapien.Social
{
    /// <summary>One of the party, as the others see them on their screens.</summary>
    public struct Friend
    {
        /// <summary>Their number in the fight, 0 while they are away.</summary>
        public int Id;
        public string Name;
        public byte Class;
        public Role Role;
        public Mood Mood;
        public int Health, MaxHealth, Level;
        /// <summary>0 to 1.</summary>
        public float Mana;
        public Vector3 At;
    }

    /// <summary>The player's side of a <see cref="Crowd"/>: what was written to them, kept in order, and the letters they write.</summary>
    public sealed partial class Circle
    {
        /// <summary>A letter to the server. The bytes are only good during the call.</summary>
        public delegate void Post(ReadOnlySpan<byte> letter);
        public Post Write = _ => { };

        /// <summary>The leader comes first. Empty without a party.</summary>
        public readonly Friend[] Party = new Friend[Social.Party.Most];
        public int Count { get; private set; }
        /// <summary>This player's own place in it.</summary>
        public int Mine { get; private set; }
        public bool Leads => Count > 0 && Mine == 0;
        /// <summary>Goes up when somebody came, went or changed their role.</summary>
        public int Version { get; private set; }

        /// <summary>Who asks this player into their party, or "".</summary>
        public string AskedBy { get; private set; } = "";
        public int AskedParty { get; private set; }
        public int AskedFor { get; private set; }
        /// <summary>The guild they ask into, or "" when it is their party.</summary>
        public string AskedGuild { get; private set; } = "";

        /// <summary>How, who, their number in the fight, the words.</summary>
        public Action<Channel, string, int, string> Heard = (_, _, _, _) => { };
        public Action<Told, string> Told = (_, _) => { };
        /// <summary>A place in the party and the place in the world it pointed at.</summary>
        public Action<int, Vector3> Pointed = (_, _) => { };

        readonly byte[] _page = new byte[LetterWriter.Most];

        public void Read(ReadOnlySpan<byte> letter)
        {
            var r = new LetterReader(letter);
            switch (r.About)
            {
                case About.Heard:
                {
                    var how = (Channel)r.Byte(); int id = r.Short() & 0xffff; string name = r.Words(), words = r.Rest();
                    if (!r.Bad) Heard(how, name, id, words);
                    break;
                }
                case About.Names:
                    while (r.More) { int id = r.Short() & 0xffff; string name = r.Words(); if (!r.Bad && _known.ContainsKey(id)) _known[id] = new() { Name = name, SeenAt = _now, AskedAt = _now }; }
                    break;
                case About.Invited: (AskedBy, AskedParty, AskedFor, AskedGuild) = (r.Words(), r.Byte(), r.Byte(), r.Words()); break;
                case About.PartyIs:
                {
                    int count = Math.Min(r.Byte(), Party.Length), mine = r.Byte();
                    var before = (Friend[])Party.Clone();
                    for (int i = 0; i < count; i++)
                    {
                        int id = r.Short() & 0xffff; string name = r.Words(); byte kind = (byte)r.Byte(); var role = (Role)r.Byte();
                        Friend f = default;
                        foreach (var b in before) if (b.Name == name) f = b;
                        (f.Id, f.Name, f.Class, f.Role) = (id, name, kind, role);
                        if (id == 0) f.Mood = Mood.Away;
                        Party[i] = f;
                    }
                    for (int i = count; i < Party.Length; i++) Party[i] = default;
                    (Count, Mine, Version) = (count, mine, Version + 1);
                    if (count > 0 && AskedGuild == "") AskedBy = "";
                    break;
                }
                case About.PartyPulse:
                {
                    if (r.Byte() != Count) break;
                    for (int i = 0; i < Count; i++)
                    {
                        ref var f = ref Party[i];
                        f.Mood = (Mood)r.Byte();
                        if ((f.Mood & Mood.Away) != 0) continue;
                        (f.Health, f.MaxHealth, f.Mana, f.Level, f.At) = (r.Short(), r.Short(), r.Byte() / 255f, r.Byte(), r.Place());
                    }
                    break;
                }
                case About.Pointed: { int who = r.Byte(); var at = r.Place(); if (!r.Bad && who < Count) Pointed(who, at); break; }
                case About.FriendsAre: ReadList(ref r, Friends, true); break;
                case About.IgnoredAre: ReadList(ref r, Ignored, false); break;
                case About.GuildIs: ReadGuild(ref r); break;
                case About.GuildFolk: ReadFolk(ref r); break;
                case About.WeekIs or About.BookIs or About.LockerIs or About.TripIs or About.HomeIs: ReadGuildPage(ref r); break;
                case About.Told: { var what = (Told)r.Byte(); string name = r.Words(); if (!r.Bad) Told(what, name); break; }
            }
        }

        // ---------------------------------------------------------------- names of people in sight

        struct Known { public string Name; public double SeenAt, AskedAt; }
        readonly Dictionary<int, Known> _known = new();
        readonly List<int> _old = new();
        double _now, _askedAt = -1;

        /// <summary>The name of somebody in sight, null until it is known, "" for a stranger who has none here. Ask every frame; numbers are given to others later, so a name is forgotten soon after its owner is out of sight.</summary>
        public string NameOf(int id)
        {
            if (!_known.TryGetValue(id, out var k)) k = new() { AskedAt = -10 };
            k.SeenAt = _now;
            _known[id] = k;
            return k.Name;
        }

        /// <summary>Once a frame, after the names were asked for.</summary>
        public void Frame(double now)
        {
            _now = now;
            if (now - _askedAt < 0.25) return;
            _askedAt = now;
            var w = new LetterWriter(_page, About.WhoAre);
            int asked = 0;
            _old.Clear();
            foreach (var (id, k) in _known)
            {
                if (now - k.SeenAt > 2) _old.Add(id);
                // a name can change its mind: who was a stranger below is somebody again above
                else if (asked < 24 && now - k.AskedAt > (k.Name == null ? 1 : k.Name == "" ? 5 : 30)) { w.Short(id); asked++; _again[asked - 1] = id; }
            }
            for (int i = 0; i < asked; i++) { var k = _known[_again[i]]; k.AskedAt = now; _known[_again[i]] = k; }
            foreach (int id in _old) _known.Remove(id);
            if (asked > 0) Write(w.Done);
        }
        readonly int[] _again = new int[24];

        // ---------------------------------------------------------------- letters

        public void Say(Channel to, string words) { var w = new LetterWriter(_page, About.Say); w.Byte((int)to); Words(ref w, words); }
        public void Whisper(string name, string words) { var w = new LetterWriter(_page, About.Whisper); w.Words(name); Words(ref w, words); }
        void Words(ref LetterWriter w, string words) { Crowd.Long(ref w, TalkRules.Clean(words)); Write(w.Done); }

        public void Ask(int id) { var w = new LetterWriter(_page, About.AskIn); w.Int(id); w.Words(""); Write(w.Done); }
        public void Ask(string name) { var w = new LetterWriter(_page, About.AskIn); w.Int(0); w.Words(name); Write(w.Done); }
        public void Answer(bool yes) { AskedBy = ""; One(About.Answer, yes ? 1 : 0); }
        public void Go() => One(About.Go, 0);
        public void SendOut(int place) => One(About.SendOut, place);
        public void MakeLeader(int place) => One(About.MakeLeader, place);
        public void TakeRole(Role role) => One(About.TakeRole, (int)role);
        public void Point(Vector3 at) { var w = new LetterWriter(_page, About.Point); w.Place(at); Write(w.Done); }
        void One(About about, int v) { var w = new LetterWriter(_page, about); w.Byte(v); Write(w.Done); }
    }
}
