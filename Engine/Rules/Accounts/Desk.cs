using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Sapien.Abilities;
using Sapien.Player;

namespace Sapien.Accounts
{
    public enum DeskWish : byte { None, List, Make, Rename, Delete, BringBack, IsFree }

    /// <summary>
    /// Where a player chooses among their characters, before they are in the world: a list, and making, renaming, deleting and bringing back.
    /// One wish at a time. A yes comes only once the store has it, so what a player was told is true after a crash too. Whatever a wish says is
    /// checked here; the player's computer is never believed. On the game's thread, stepped by the <see cref="Roster"/>.
    /// </summary>
    public sealed class Desk
    {
        /// <summary>Most characters in one answer: it has to fit a packet.</summary>
        const int APage = 6;

        readonly Roster _roster;
        readonly IRecordStore _store;
        /// <summary>Seconds, any clock: when the player was last heard of.</summary>
        internal double HeardAt;
        internal readonly Account Who;
        /// <summary>It serves nobody any more: the player went into the world, or came to another desk.</summary>
        public bool Closed { get; internal set; }
        DeskWish _wish;
        byte[] _words, _answer;
        Task<bool> _asking;
        Task _tidying;
        int _stored;
        readonly List<byte> _gone = new List<byte>();

        internal Desk(Roster roster, IRecordStore store, Account who, double now) => (_roster, _store, Who, HeardAt) = (roster, store, who, now);

        /// <summary>The player is still there. Without a word for a while the desk closes by itself.</summary>
        public void Here(double now) => HeardAt = now;
        public void Leave() => HeardAt = double.NegativeInfinity;

        /// <summary>A wish, as <see cref="DeskWords"/> writes them. One that comes while another is being seen to is dropped.</summary>
        public void Ask(ReadOnlySpan<byte> words)
        {
            if (_words != null) return;
            _answer = null;
            _words = words.ToArray();
            _wish = words.Length > 0 && words[0] <= (byte)DeskWish.IsFree ? (DeskWish)words[0] : DeskWish.None;
        }

        /// <summary>The answer to the last wish, once.</summary>
        public bool Say(out byte[] answer)
        {
            answer = _answer;
            _answer = null;
            return answer != null;
        }

        /// <summary>Something of it is still on its way to the store.</summary>
        public bool Busy => _words != null || _tidying is { IsCompleted: false };

        void Done(Verdict v, byte number = 0) => (_words, _asking, _stored, _answer) = (null, null, 0, new[] { (byte)_wish, (byte)v, number });

        /// <param name="book">The account's list, which this server has now.</param>
        /// <param name="playing">Their character in the world, if there is one.</param>
        internal void Step(AccountSave book, AccountSave.Entry playing)
        {
            if (_tidying is { IsCompleted: false }) return;
            if (_tidying is { IsFaulted: true }) _roster.Log?.Invoke($"names of account {Who.Id} could not be put in order: {_tidying.Exception.InnerException.Message}");
            else if (_gone.Count > 0 && _tidying != null)
            {
                book.Characters.RemoveAll(e => _gone.Contains(e.Number));
                _roster.Keeper.Changed(RecordKey.Account(Who.Id));
            }
            _gone.Clear();
            _tidying = null;
            if (_words == null) return;
            if (_stored != 0)
            {
                if (!_roster.Keeper.IsStored(_stored)) return;
                byte number = _number;
                Done(Verdict.Ok, number);
                Tidy(book);
                return;
            }
            try { See(book, playing); }
            catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException or FormatException) { Done(Verdict.Nonsense); }
        }

        byte _number;
        void Keep(byte number)
        {
            _number = number;
            _roster.Keeper.Exchanged(RecordKey.Account(Who.Id));
            _stored = _roster.Keeper.ThisTick;
        }

        /// <summary>After what the list says is stored: names nobody goes by any more are free, and what was deleted long ago is gone.</summary>
        internal void Tidy(AccountSave book)
        {
            var names = new List<OwnName>();
            var gone = new List<long>();
            long now = _roster.Now();
            _gone.Clear();
            foreach (var e in book.Characters)
            {
                if (e.Deleted == 0 || now - e.Deleted < AccountSave.Kept) names.Add(new OwnName(Names.Fold(e.Who.Name), AccountSave.KeyOf(Who.Id, e).Id));
                else { gone.Add(AccountSave.KeyOf(Who.Id, e).Id); _gone.Add(e.Number); }
            }
            var (store, server, account) = (_store, _roster.Server, Who.Id);
            _tidying = Task.Run(() => store.Tidy(server, account, names, gone));
        }

        void See(AccountSave book, AccountSave.Entry playing)
        {
            using var r = new BinaryReader(new MemoryStream(_words, 1, _words.Length - 1), Encoding.UTF8);
            long now = _roster.Now();
            AccountSave.Entry e;
            switch (_wish)
            {
                case DeskWish.List:
                    int from = r.ReadByte();
                    _answer = List(book, playing, from, now);
                    _words = null;
                    break;

                case DeskWish.IsFree:
                    string wanted = r.ReadString();
                    var said = Names.Check(wanted);
                    if (said != Verdict.Ok) { Done(said); break; }
                    if (Whether(() => _store.IsFree(Names.Fold(wanted))) is { } free) Done(free ? Verdict.Ok : Verdict.NameTaken);
                    break;

                case DeskWish.Make:
                    var who = new Newborn { Class = (SkillClass)r.ReadByte(), Figure = DeskWords.Body(r), Name = r.ReadString() };
                    var bad = Names.Check(who.Name);
                    if (bad == Verdict.Ok && !who.IsValid) bad = Verdict.NotABody;
                    if (bad == Verdict.Ok && (book.Free() == null || book.Next == 0)) bad = Verdict.Full;
                    if (bad != Verdict.Ok) { Done(bad); break; }
                    who.Name = Names.Written(who.Name);
                    if (Take(who.Name, book.Next) is not { } mine) break;
                    if (!mine) { Done(Verdict.NameTaken); break; }
                    Keep(book.Add(book.Free().Value, in who).Number);
                    break;

                case DeskWish.Rename:
                    e = book.Of(r.ReadByte());
                    string name = r.ReadString();
                    var no = e == null || e.Deleted != 0 ? Verdict.NotThere : e == playing ? Verdict.Playing : now - e.Renamed < AccountSave.NameStays ? Verdict.TooSoon : Names.Check(name);
                    if (no != Verdict.Ok) { Done(no); break; }
                    name = Names.Written(name);
                    if (name == e.Who.Name) { Done(Verdict.Ok, e.Number); break; }
                    if (Take(name, e.Number) is not { } got) break;
                    if (!got) { Done(Verdict.NameTaken); break; }
                    (e.Who.Name, e.Renamed) = (name, now);
                    Keep(e.Number);
                    break;

                case DeskWish.Delete:
                    e = book.Of(r.ReadByte());
                    string typed = r.ReadString();
                    var not = e == null || e.Deleted != 0 ? Verdict.NotThere : e == playing ? Verdict.Playing : Names.Fold(typed) != Names.Fold(e.Who.Name) ? Verdict.NotTheName
                        : book.Characters.Count - book.Living >= AccountSave.MostDeleted ? Verdict.Full : Verdict.Ok;
                    if (not != Verdict.Ok) { Done(not); break; }
                    e.Deleted = now;
                    Keep(e.Number);
                    break;

                case DeskWish.BringBack:
                    e = book.Of(r.ReadByte());
                    if (e == null || e.Deleted == 0 || now - e.Deleted >= AccountSave.Kept) { Done(Verdict.NotThere); break; }
                    if (book.Free() is not { } place) { Done(Verdict.Full); break; }
                    (e.Deleted, e.Place) = (0, place);
                    Keep(e.Number);
                    break;

                default:
                    Done(Verdict.Nonsense);
                    break;
            }
        }

        bool? Take(string name, byte number)
        {
            var (server, account, own) = (_roster.Server, Who.Id, new OwnName(Names.Fold(name), Who.Id << 8 | number));
            return Whether(() => _store.TakeName(server, account, own));
        }

        /// <summary>Asks the store on another thread; null until it has answered. Trouble with the store: it is asked again.</summary>
        bool? Whether(Func<bool> ask)
        {
            _asking ??= Task.Run(ask);
            if (!_asking.IsCompleted) return null;
            bool? said = _asking.IsCompletedSuccessfully ? _asking.Result : null;
            if (said == null) _roster.Log?.Invoke($"a name could not be asked for, trying again: {_asking.Exception?.InnerException?.Message}");
            _asking = null;
            return said;
        }

        static byte[] List(AccountSave book, AccountSave.Entry playing, int from, long now)
        {
            using var m = new MemoryStream();
            using var w = new BinaryWriter(m, Encoding.UTF8);
            // the last played first, the deleted at the end
            var all = new List<AccountSave.Entry>(book.Characters);
            all.Sort((a, b) => (a.Deleted != 0) != (b.Deleted != 0) ? (a.Deleted != 0 ? 1 : -1) : a.Played != b.Played ? b.Played.CompareTo(a.Played) : b.Number.CompareTo(a.Number));
            from = Math.Min(from, all.Count);
            int n = Math.Min(all.Count - from, APage);
            w.Write((byte)DeskWish.List); w.Write((byte)Verdict.Ok); w.Write((byte)all.Count); w.Write((byte)from); w.Write((byte)n);
            foreach (var e in all.GetRange(from, n))
                DeskWords.Write(w, new Listed { Number = e.Number, Place = e.Place, Who = e.Who, Level = e.Level, Where = e.Where, Played = e.Played, Playing = e == playing,
                    Left = e.Deleted == 0 ? 0 : (int)Math.Max(1, e.Deleted + AccountSave.Kept - now) });
            return m.ToArray();
        }
    }

    /// <summary>One character as the player sees it before they play.</summary>
    public struct Listed
    {
        /// <summary>For wishes; <see cref="Place"/> is what a <see cref="Knock"/> wants.</summary>
        public byte Number, Place;
        public Newborn Who;
        public int Level;
        public string Where;
        /// <summary>Unix seconds, 0 = never.</summary>
        public long Played;
        /// <summary>In the world right now, or their body still stands there.</summary>
        public bool Playing;
        /// <summary>Deleted: seconds it can still be brought back. 0 = not deleted.</summary>
        public int Left;
        public readonly bool Deleted => Left != 0;
    }

    /// <summary>How wishes and answers are written: a player's side of the <see cref="Desk"/>.</summary>
    public static class DeskWords
    {
        static byte[] Say(DeskWish wish, Action<BinaryWriter> rest)
        {
            using var m = new MemoryStream();
            using var w = new BinaryWriter(m, Encoding.UTF8);
            w.Write((byte)wish);
            rest(w);
            return m.ToArray();
        }

        public static byte[] List(int from) => Say(DeskWish.List, w => w.Write((byte)from));
        public static byte[] IsFree(string name) => Say(DeskWish.IsFree, w => w.Write(name));
        public static byte[] Rename(byte number, string name) => Say(DeskWish.Rename, w => { w.Write(number); w.Write(name); });
        public static byte[] Delete(byte number, string typed) => Say(DeskWish.Delete, w => { w.Write(number); w.Write(typed); });
        public static byte[] BringBack(byte number) => Say(DeskWish.BringBack, w => w.Write(number));
        public static byte[] Make(Newborn who) => Say(DeskWish.Make, w => Write(w, in who));

        static void Write(BinaryWriter w, in Newborn who)
        {
            Span<byte> figure = stackalloc byte[Figure.Size];
            who.Figure.Write(figure);
            w.Write((byte)who.Class);
            w.Write(figure);
            w.Write(who.Name);
        }

        internal static Figure Body(BinaryReader r)
        {
            byte[] b = r.ReadBytes(Figure.Size);
            return b.Length == Figure.Size ? Figure.Read(b) : throw new EndOfStreamException();
        }

        internal static void Write(BinaryWriter w, in Listed c)
        {
            w.Write(c.Number); w.Write(c.Place);
            Write(w, in c.Who);
            w.Write((short)c.Level); w.Write(c.Where); w.Write(c.Played); w.Write(c.Playing); w.Write(c.Left);
        }

        /// <summary>What an answer says; the number is that of the character it is about.</summary>
        public static bool Read(byte[] answer, out DeskWish wish, out Verdict verdict, out byte number)
        {
            (wish, verdict, number) = answer.Length >= 3 ? ((DeskWish)answer[0], (Verdict)answer[1], answer[2]) : default;
            return answer.Length >= 3;
        }

        /// <summary>A page of the list goes into <paramref name="to"/>. True when that was the last.</summary>
        public static bool ReadList(byte[] answer, List<Listed> to)
        {
            using var r = new BinaryReader(new MemoryStream(answer, 2, answer.Length - 2), Encoding.UTF8);
            int all = r.ReadByte(), from = r.ReadByte();
            if (from < to.Count) to.RemoveRange(from, to.Count - from);
            int here = r.ReadByte();
            for (int n = here; n > 0; n--)
                to.Add(new Listed
                {
                    Number = r.ReadByte(), Place = r.ReadByte(), Who = new Newborn { Class = (SkillClass)r.ReadByte(), Figure = Body(r), Name = r.ReadString() },
                    Level = r.ReadInt16(), Where = r.ReadString(), Played = r.ReadInt64(), Playing = r.ReadBoolean(), Left = r.ReadInt32(),
                });
            return to.Count >= all || here == 0;
        }
    }
}
