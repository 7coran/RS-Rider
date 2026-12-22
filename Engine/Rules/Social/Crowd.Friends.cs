using System;
using System.Collections.Generic;
using Sapien.Accounts;
using Sapien.Combat;

namespace Sapien.Social
{
    // Friends and whoever is not heard.
    public sealed partial class Crowd
    {
        Acquaintances _known;
        readonly List<Acquaintance> _rows = new();
        readonly List<(Person who, string name, bool friend)> _sought = new();

        /// <summary>Finds people who are not on this server, and says who of them plays on another; null = nobody can.</summary>
        public Acquaintances Known
        {
            get => _known;
            set { _known = value; if (value != null) value.Answered += Found; }
        }

        /// <summary>The name of a place, for friends who want to know where somebody is.</summary>
        public Func<Body, string> WhereIs = _ => "";

        /// <summary>Lines on one page of a list.</summary>
        const int Rows = 8;

        void Add(Person p, string name, bool friend)
        {
            name = TalkRules.Clean(name);
            if (Find(name) is { } here)
            {
                foreach (var o in List(p, friend)) if (o.Account == here.Account) { Tell(p, Told.OnListAlready, o.Name); return; }
                Answer(p, here.Name, p.Contacts.Add(!friend, p.Account, here.Account, here.Name, Clock()), friend);
            }
            else if (_known == null || name.Length is < Accounts.Names.Least or > Accounts.Names.Most) Tell(p, Told.NobodyThere, name);
            else if (!_known.Add(p.Body, name, !friend)) Tell(p, Told.TooFast);
            else _sought.Add((p, name, friend));
        }

        void Found(Body body, string name, Verdict verdict)
        {
            int at = _sought.FindIndex(s => s.who.Body == body && s.name == name);
            if (at < 0) return;
            var (who, _, friend) = _sought[at];
            _sought.RemoveAt(at);
            if (Find(body) == who) Answer(who, name, verdict, friend);
        }

        void Answer(Person p, string name, Verdict verdict, bool friend)
        {
            if (verdict != Verdict.Ok)
            {
                Tell(p, verdict switch { Verdict.Nonsense => Told.Yourself, Verdict.Full => Told.ListFull, Verdict.TooSoon => Told.TooFast, _ => Told.NobodyThere }, name);
                return;
            }
            Tell(p, friend ? Told.Befriended : Told.Ignored, name);
            // nobody is on both lists: the other one may be shorter now
            Turn(p, Page.Friends, 0);
            Turn(p, Page.Ignored, 0);
        }

        static List<Contacts.Contact> List(Person p, bool friend) => friend ? p.Contacts.Friends : p.Contacts.Ignored;
        static int Find(List<Contacts.Contact> list, string name) => list.FindIndex(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        void Drop(Person p, string name, bool friend)
        {
            var list = List(p, friend);
            int at = Find(list, name);
            if (at < 0) return;
            name = list[at].Name;
            p.Contacts.Remove(!friend, at, name);
            Tell(p, friend ? Told.Unfriended : Told.Unignored, name);
            Turn(p, friend ? Page.Friends : Page.Ignored, 0);
        }

        void Note(Person p, string name, string note)
        {
            int at = Find(p.Contacts.Friends, name);
            if (at < 0) return;
            p.Contacts.Note(false, at, p.Contacts.Friends[at].Name, TalkRules.Clean(note));
            Turn(p, Page.Friends, at / Rows);
        }

        void CameOrWent(Person p, Told what) { foreach (var o in _all) if (o != p && !p.Contacts.Ignores(o.Account) && o.Contacts.IsFriend(p.Account)) Tell(o, what, p.Name); }

        Person Here(long account) { foreach (var p in _all) if (p.Account == account) return p; return null; }

        /// <summary>One page of a list. The player's side asks for the next as long as there is one.</summary>
        void Turn(Person p, Page page, int at)
        {
            if (page >= Page.Guild) { Guilds.Turn(p, page, at); return; }
            var list = List(p, page == Page.Friends);
            _rows.Clear();
            if (page == Page.Friends) _known?.Rows(p.Body, _rows);
            var w = new LetterWriter(_page, page == Page.Friends ? About.FriendsAre : About.IgnoredAre);
            w.Byte(at); w.Byte(list.Count);
            for (int i = at * Rows; i < Math.Min(list.Count, (at + 1) * Rows); i++)
            {
                var c = list[i];
                w.Words(c.Name);
                if (page == Page.Ignored) continue;
                w.Words(c.Note);
                // whoever is not heard by them seems to be away
                var here = Here(c.Account);
                if (here != null && here.Contacts.Ignores(p.Account)) here = null;
                w.Byte(here != null ? 1 : i < _rows.Count && _rows[i].Presence == Presence.Elsewhere ? 2 : 0);
                if (here == null) continue;
                w.Words(here.Name); w.Byte(here.Class); w.Byte(here.Body.Goods?.Goods.Level ?? 1); w.Words(here.InDungeon ? "In a dungeon" : WhereIs(here.Body));
            }
            Write(p.Body, w.Done);
        }
    }
}
