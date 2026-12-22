using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Sapien.Combat;

namespace Sapien.Accounts
{
    public enum Presence : byte
    {
        Away,
        /// <summary>On this server: <see cref="Acquaintance.Body"/>.</summary>
        Here,
        /// <summary>Playing on another server, or choosing a character.</summary>
        Elsewhere,
    }

    /// <summary>One line of a friends list as its owner sees it.</summary>
    public struct Acquaintance
    {
        public string Name, Note;
        public Presence Presence;
        /// <summary>Who they are right now, when they are here and play another character than they were met as.</summary>
        public string PlaysAs;
        public Body Body;
    }

    /// <summary>
    /// Friends and ignored people of everybody on a server (<see cref="Contacts"/> is the list that is kept). Finds people by name, in the
    /// world or not, and says who of them is playing. Nothing here waits for the database. The game's thread owns it.
    /// </summary>
    public sealed class Acquaintances
    {
        /// <summary>Ticks after which it is asked again who is playing elsewhere, for whoever looks at their list.</summary>
        const int AskEvery = 20 * 60;

        sealed class Seeking { public Body Body; public string Name; public bool Ignored; public Task<long> Found; }
        sealed class Known { public HashSet<long> Playing = new HashSet<long>(); public Task<List<long>> Asking; public int AskedAt = -AskEvery; }

        readonly Roster _roster;
        readonly IRecordStore _store;
        readonly List<Seeking> _seeking = new List<Seeking>();
        readonly Dictionary<Resident, Known> _known = new Dictionary<Resident, Known>();
        int _tick;

        /// <summary>What came of <see cref="Add"/>, some ticks later.</summary>
        public Action<Body, string, Verdict> Answered;

        internal Acquaintances(Roster roster, IRecordStore store) => (_roster, _store) = (roster, store);

        public Contacts Of(Body b) => _roster.Of(b)?.Book.Contacts;

        /// <summary>Whether this player does not want to hear from that one.</summary>
        public bool Ignores(Body b, Body from) => _roster.Of(b) is { } r && _roster.Of(from) is { } f && r.Book.Contacts.Ignores(f.Who.Id);

        /// <summary>Somebody by the name of one of their characters, wherever they are. One at a time; a second wish before the answer is refused.</summary>
        public bool Add(Body b, string name, bool ignored)
        {
            if (_roster.Of(b) == null || _seeking.Exists(s => s.Body == b)) return false;
            string folded = Names.Fold(name);
            _seeking.Add(new Seeking { Body = b, Name = name, Ignored = ignored, Found = Task.Run(() => _store.Whose(folded)) });
            return true;
        }

        /// <summary>Somebody who stands here.</summary>
        public Verdict Add(Body b, Body who, bool ignored) =>
            _roster.Of(b) is { } r && _roster.Of(who) is { } w ? r.Book.Contacts.Add(ignored, r.Who.Id, w.Who.Id, w.Entry.Who.Name, _roster.Now()) : Verdict.NotThere;

        internal void Step(int tick)
        {
            _tick = tick;
            for (int i = _seeking.Count - 1; i >= 0; i--)
            {
                var s = _seeking[i];
                if (!s.Found.IsCompleted) continue;
                _seeking.RemoveAt(i);
                if (_roster.Of(s.Body) is not { } r) continue;
                if (!s.Found.IsCompletedSuccessfully) { _roster.Log?.Invoke($"nobody could be looked up: {s.Found.Exception.InnerException.Message}"); Answered?.Invoke(s.Body, s.Name, Verdict.TooSoon); continue; }
                // as they write it themselves, when they are here
                long account = s.Found.Result >> 8;
                string name = _roster.In(account) is { } w && Names.Fold(w.Entry.Who.Name) == Names.Fold(s.Name) ? w.Entry.Who.Name : Names.Written(s.Name);
                Answered?.Invoke(s.Body, s.Name, r.Book.Contacts.Add(s.Ignored, r.Who.Id, account, name, _roster.Now()));
            }
        }

        internal void Gone(Resident r) => _known.Remove(r);

        /// <summary>The list as this player sees it now. Call it only while they look at it: that is what asks who is playing elsewhere.</summary>
        public void Rows(Body b, List<Acquaintance> to, bool ignored = false)
        {
            to.Clear();
            if (_roster.Of(b) is not { } r) return;
            var list = ignored ? r.Book.Contacts.Ignored : r.Book.Contacts.Friends;
            if (!_known.TryGetValue(r, out var known)) _known[r] = known = new Known();
            if (known.Asking is { IsCompleted: true } done)
            {
                if (done.IsCompletedSuccessfully) known.Playing = new HashSet<long>(done.Result);
                known.Asking = null;
            }
            if (!ignored && list.Count > 0 && known.Asking == null && _tick - known.AskedAt >= AskEvery)
            {
                var accounts = list.ConvertAll(c => c.Account);
                (known.AskedAt, known.Asking) = (_tick, Task.Run(() => _store.Playing(accounts)));
            }
            foreach (var c in list)
            {
                var row = new Acquaintance { Name = c.Name, Note = c.Note };
                if (ignored) { to.Add(row); continue; }
                if (_roster.In(c.Account) is { } w)
                {
                    (row.Presence, row.Body) = (Presence.Here, w.Body);
                    if (w.Entry.Who.Name != c.Name) row.PlaysAs = w.Entry.Who.Name;
                }
                else if (known.Playing.Contains(c.Account)) row.Presence = Presence.Elsewhere;
                to.Add(row);
            }
        }
    }
}
