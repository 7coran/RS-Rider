using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sapien.Accounts
{
    /// <summary>
    /// The store for one machine: everything in memory, and every change added to the end of one file. Enough for a player who
    /// hosts for friends, and for tests. A write that was cut short is dropped as a whole when the file is read again.
    /// Several servers may share one object, but only one process may have the file.
    /// </summary>
    public sealed class LocalStore : IRecordStore, IDisposable
    {
        sealed class Row { public byte[] Body; public int Owner, Moves, SentBy; }
        sealed class Host { public string Name; public long Number, Spoke; public int Patience; public bool Alive; }

        enum Entry : byte { Open = 1, Batch, Claim, Close, Account, Record, Letter, Person, Name, Names }

        const uint Magic = 0x4A504153; // "SAPJ"
        const byte Form = 1;

        readonly object _gate = new object();
        readonly Dictionary<RecordKey, Row> _rows = new Dictionary<RecordKey, Row>();
        readonly Dictionary<int, Host> _hosts = new Dictionary<int, Host>();
        readonly SortedDictionary<long, Letter> _letters = new SortedDictionary<long, Letter>();
        readonly Dictionary<string, long> _accounts = new Dictionary<string, long>();
        /// <summary>Only accounts that aren't a person of their own.</summary>
        readonly Dictionary<long, long> _person = new Dictionary<long, long>();
        /// <summary>The book of this session. The file has all of it.</summary>
        public readonly List<BookLine> Book = new List<BookLine>();
        readonly Dictionary<string, long> _names = new Dictionary<string, long>();
        readonly Func<long> _clock;
        readonly string _path;
        FileStream _file;
        int _lastHost;
        long _lastAccount;

        /// <param name="path">Null keeps nothing.</param>
        /// <param name="clock">Milliseconds; tests pass their own.</param>
        public LocalStore(string path = null, Func<long> clock = null)
        {
            _clock = clock ?? (() => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency);
            if (path == null) return;
            _path = path;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            // The slimmed-down file is swapped in as the very last step, so one of the two is always whole.
            if (!File.Exists(path) && File.Exists(path + ".old")) File.Move(path + ".old", path);
            _file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            try { ReadAll(); }
            catch { _file.Dispose(); throw; }
        }

        // ------------------------------------------------------------------ what a store does

        public int Open(string name, int patience)
        {
            lock (_gate)
            {
                int id = _lastHost + 1;
                Append(Entry.Open, w => w.Write(id));
                _lastHost = id;
                _hosts[id] = new Host { Name = name, Alive = true, Spoke = _clock(), Patience = patience };
                return id;
            }
        }

        public void Close(int server)
        {
            lock (_gate)
            {
                Host h = Living(server);
                Append(Entry.Close, w => w.Write(server));
                h.Alive = false;
                Release(server);
            }
        }

        void Release(int server)
        {
            foreach (Row r in _rows.Values) if (r.Owner == server) r.Owner = 0;
        }

        public string NameOf(int server) { lock (_gate) return _hosts.TryGetValue(server, out Host h) ? h.Name : null; }

        public bool Speaks(int server) { lock (_gate) return _hosts.TryGetValue(server, out Host h) && Speaks(h); }
        bool Speaks(Host h) => h.Alive && _clock() - h.Spoke < h.Patience * 500L;

        public int Find(string name)
        {
            lock (_gate)
            {
                int found = 0;
                foreach (var (id, h) in _hosts) if (Speaks(h) && h.Name == name && id > found) found = id;
                return found;
            }
        }

        public void StillHere(int server) { lock (_gate) Living(server).Spoke = _clock(); }

        public int BuryTheDead()
        {
            lock (_gate)
            {
                int n = 0;
                foreach (Host h in _hosts.Values)
                    if (h.Alive && _clock() - h.Spoke > h.Patience * 1000L) { h.Alive = false; n++; }
                return n;
            }
        }

        Host Living(int server) =>
            _hosts.TryGetValue(server, out Host h) && h.Alive ? h : throw new NotOwnerException($"Server {server} was declared dead");

        bool Alive(int server) => _hosts.TryGetValue(server, out Host h) && h.Alive;

        public void Store(int server, Batch batch)
        {
            lock (_gate)
            {
                Host h = Living(server);
                h.Spoke = _clock();
                if (batch.Number == h.Number) return; // it had arrived after all
                if (batch.Number != h.Number + 1) throw new NotOwnerException($"Server {server} sent batch {batch.Number} after {h.Number}");
                foreach (RecordWrite w in batch.Records)
                    if (!_rows.TryGetValue(w.Key, out Row r) || r.Owner != server) throw new NotOwnerException($"Server {server} doesn't own {w.Key}");
                foreach (long id in batch.Taken)
                    if (!_letters.ContainsKey(id)) throw new NotOwnerException($"Letter {id} was used before");
                Append(Entry.Batch, w => Put(w, server, batch));
                Apply(server, batch);
            }
        }

        void Apply(int server, Batch batch)
        {
            _hosts[server].Number = batch.Number;
            foreach (RecordWrite w in batch.Records)
            {
                Row r = _rows[w.Key];
                if (w.Body != null) r.Body = w.Body;
                if (w.Leaving == Leaving.No) continue;
                r.Owner = w.Leaving == Leaving.To ? w.NextOwner : 0;
                r.Moves++;
                r.SentBy = w.Leaving == Leaving.To ? server : 0;
            }
            foreach (Letter l in batch.Sent) _letters.Add(l.Id, l);
            foreach (long id in batch.Taken) _letters.Remove(id);
            Book.AddRange(batch.Book);
        }

        public Claimed Claim(int server, RecordKey key)
        {
            lock (_gate)
            {
                Living(server);
                _rows.TryGetValue(key, out Row r);
                if (r != null && r.Owner != server && Alive(r.Owner)) return new Claimed { Result = ClaimResult.Elsewhere, Owner = r.Owner };
                bool crashed = r != null && r.Owner != 0 && r.Owner != server;
                if (r == null || r.Owner != server)
                {
                    Append(Entry.Claim, w => { w.Write(server); Put(w, key); });
                    if (r == null) _rows[key] = r = new Row();
                    r.Owner = server;
                    r.Moves++;
                    r.SentBy = 0;
                }
                return new Claimed { Body = r.Body, Owner = server, Moves = r.Moves, SentBy = r.SentBy, AfterCrash = crashed };
            }
        }

        public Claimed Look(RecordKey key)
        {
            lock (_gate)
                return _rows.TryGetValue(key, out Row r) ? new Claimed { Body = r.Body, Owner = Alive(r.Owner) ? r.Owner : 0, Moves = r.Moves, SentBy = r.SentBy } : default;
        }

        /// <summary>For tests: every letter that has not been used.</summary>
        internal List<Letter> AllLetters() { lock (_gate) return new List<Letter>(_letters.Values); }

        public List<Letter> Mail(int server)
        {
            lock (_gate)
            {
                Living(server);
                var mail = new List<Letter>();
                foreach (Letter l in _letters.Values)
                    if (!Alive(l.LiesOn) && _rows.TryGetValue(l.To, out Row r) && r.Owner == server) mail.Add(l);
                return mail;
            }
        }

        void OwnsAccount(int server, long account)
        {
            Living(server);
            if (!_rows.TryGetValue(RecordKey.Account(account), out Row r) || r.Owner != server) throw new NotOwnerException($"Server {server} doesn't own account {account}");
        }

        public bool TakeName(int server, long account, OwnName name)
        {
            lock (_gate)
            {
                OwnsAccount(server, account);
                if (_names.TryGetValue(name.Folded, out long whose)) return whose == name.Character;
                Append(Entry.Name, w => { w.Write(name.Folded); w.Write(name.Character); });
                _names[name.Folded] = name.Character;
                return true;
            }
        }

        public long Whose(string folded) { lock (_gate) return _names.TryGetValue(folded, out long who) ? who : 0; }
        public List<long> Playing(List<long> accounts) { lock (_gate) return accounts.FindAll(a => _rows.TryGetValue(RecordKey.Account(a), out Row r) && Alive(r.Owner)); }
        public bool IsFree(string folded) { lock (_gate) return !_names.ContainsKey(folded); }

        public void Tidy(int server, long account, List<OwnName> names, List<long> gone)
        {
            lock (_gate)
            {
                OwnsAccount(server, account);
                bool same = gone.TrueForAll(id => !_rows.ContainsKey(RecordKey.Character(id)));
                foreach (var (name, id) in _names) if (id >> 8 == account && !names.Contains(new OwnName(name, id))) same = false;
                if (same) return;
                Append(Entry.Names, w =>
                {
                    w.Write(account);
                    w.Write(names.Count);
                    foreach (OwnName n in names) { w.Write(n.Folded); w.Write(n.Character); }
                    w.Write(gone.Count);
                    foreach (long id in gone) w.Write(id);
                });
                Tidy(account, names, gone);
            }
        }

        void Tidy(long account, List<OwnName> names, List<long> gone)
        {
            foreach (var (name, id) in new List<KeyValuePair<string, long>>(_names)) if (id >> 8 == account && !names.Contains(new OwnName(name, id))) _names.Remove(name);
            foreach (long id in gone) if (_rows.TryGetValue(RecordKey.Character(id), out Row r) && !Alive(r.Owner)) _rows.Remove(RecordKey.Character(id));
        }

        public Account SignIn(string provider, string subject, string owner = null)
        {
            lock (_gate)
            {
                long id = IdOf(provider + ":" + subject);
                if (owner != null && owner != subject) Join(id, PersonOf(IdOf(provider + ":" + owner)));
                return new Account { Id = id, Person = PersonOf(id) };
            }
        }

        long IdOf(string who)
        {
            if (_accounts.TryGetValue(who, out long id)) return id;
            id = _lastAccount + 1;
            Append(Entry.Account, w => { w.Write(who); w.Write(id); });
            return _accounts[who] = _lastAccount = id;
        }

        long PersonOf(long account) => _person.TryGetValue(account, out long p) ? p : account;

        public void OnePerson(long account, long other)
        {
            lock (_gate)
            {
                long a = PersonOf(account), b = PersonOf(other), into = Math.Min(a, b), gone = Math.Max(a, b);
                if (a == b) return;
                foreach (long id in new List<long>(_accounts.Values)) if (PersonOf(id) == gone) Join(id, into);
            }
        }

        public void OwnPerson(long account) { lock (_gate) Join(account, account); }

        void Join(long account, long person)
        {
            if (PersonOf(account) == person) return;
            Append(Entry.Person, w => { w.Write(account); w.Write(person); });
            SetPerson(account, person);
        }

        void SetPerson(long account, long person)
        {
            if (person == account) _person.Remove(account); else _person[account] = person;
        }

        /// <summary>Everything there is, as one moment. For checks and tools.</summary>
        public void Each(Action<RecordKey, byte[]> record, Action<Letter> letter)
        {
            lock (_gate)
            {
                foreach (var r in _rows) record(r.Key, r.Value.Body);
                foreach (Letter l in _letters.Values) letter(l);
            }
        }

        // ------------------------------------------------------------------ the file: [length, checksum, entry] again and again

        void Append(Entry kind, Action<BinaryWriter> write)
        {
            if (_file == null)
            {
                if (_path != null) throw new ObjectDisposedException(nameof(LocalStore));
                return;
            }
            long at = _file.Position;
            try
            {
                Append(_file, kind, write);
                _file.Flush(true);
            }
            catch
            {
                // Half an entry must not stand in front of the next one.
                _file.SetLength(at);
                _file.Position = at;
                throw;
            }
        }

        static void Append(Stream to, Entry kind, Action<BinaryWriter> write)
        {
            var m = new MemoryStream();
            var w = new BinaryWriter(m, Encoding.UTF8);
            w.Write((byte)kind);
            write(w);
            int n = (int)m.Length;
            var head = new BinaryWriter(to, Encoding.UTF8, true);
            head.Write(n);
            head.Write(Sum(m.GetBuffer(), n));
            head.Write(m.GetBuffer(), 0, n);
            head.Flush();
        }

        void ReadAll()
        {
            var r = new BinaryReader(_file, Encoding.UTF8, true);
            if (_file.Length < 5) Begin(_file);
            else if (r.ReadUInt32() != Magic) throw new InvalidDataException($"{_path} isn't a save file");
            else if (r.ReadByte() > Form) throw new InvalidDataException($"{_path} was written by a newer version of the game");
            long good = _file.Position, live = 0;
            while (_file.Length - good >= 8)
            {
                int n = r.ReadInt32();
                uint sum = r.ReadUInt32();
                if (n <= 0 || n > _file.Length - _file.Position) break;
                byte[] body = r.ReadBytes(n);
                if (Sum(body, n) != sum) break;
                Replay(new BinaryReader(new MemoryStream(body), Encoding.UTF8));
                good = _file.Position;
            }
            if (good < _file.Length)
            {
                // Keep what can't be read: the cut end of a write is nothing, but a damaged middle should be looked at.
                File.Copy(_path, _path + ".damaged", true);
                _file.SetLength(good);
            }
            _file.Position = good;
            foreach (Host h in _hosts.Values) h.Alive = false; // whoever wrote this has stopped
            foreach (Row row in _rows.Values) live += 64 + (row.Body?.Length ?? 0);
            if (good > 1 << 20 && good > live * 4) Slim();
        }

        static void Begin(FileStream f)
        {
            f.SetLength(0);
            var w = new BinaryWriter(f, Encoding.UTF8, true);
            w.Write(Magic);
            w.Write(Form);
            w.Flush();
        }

        void Replay(BinaryReader r)
        {
            switch ((Entry)r.ReadByte())
            {
                case Entry.Open:
                    _lastHost = r.ReadInt32();
                    _hosts[_lastHost] = new Host { Alive = true };
                    break;
                case Entry.Close:
                    int closed = r.ReadInt32();
                    _hosts[closed].Alive = false;
                    Release(closed);
                    break;
                case Entry.Claim:
                    int by = r.ReadInt32();
                    RecordKey key = Key(r);
                    if (!_rows.TryGetValue(key, out Row row)) _rows[key] = row = new Row();
                    row.Owner = by;
                    row.Moves++;
                    row.SentBy = 0;
                    break;
                case Entry.Batch:
                    int server = r.ReadInt32();
                    Apply(server, ReadBatch(r));
                    Book.Clear();
                    break;
                case Entry.Account:
                    string who = r.ReadString();
                    _accounts[who] = r.ReadInt64();
                    _lastAccount = Math.Max(_lastAccount, _accounts[who]);
                    break;
                case Entry.Person:
                    SetPerson(r.ReadInt64(), r.ReadInt64());
                    break;
                case Entry.Name:
                    string name = r.ReadString();
                    _names[name] = r.ReadInt64();
                    break;
                case Entry.Names:
                    long account = r.ReadInt64();
                    var names = new List<OwnName>();
                    for (int n = r.ReadInt32(); n > 0; n--) names.Add(new OwnName(r.ReadString(), r.ReadInt64()));
                    var gone = new List<long>();
                    for (int n = r.ReadInt32(); n > 0; n--) gone.Add(r.ReadInt64());
                    Tidy(account, names, gone);
                    break;
                case Entry.Record:
                    _rows[Key(r)] = new Row { Owner = r.ReadInt32(), Moves = r.ReadInt32(), Body = Bytes(r) };
                    break;
                case Entry.Letter:
                    Letter l = ReadLetter(r);
                    _letters[l.Id] = l;
                    break;
            }
        }

        /// <summary>Write only what is current into a new file. The old one, with the whole book, stays beside it.</summary>
        void Slim()
        {
            string fresh = _path + ".new";
            using (var f = new FileStream(fresh, FileMode.Create, FileAccess.Write))
            {
                Begin(f);
                foreach (int id in _hosts.Keys) Append(f, Entry.Open, w => w.Write(id));
                foreach (var row in _rows)
                    Append(f, Entry.Record, w => { Put(w, row.Key); w.Write(row.Value.Owner); w.Write(row.Value.Moves); Put(w, row.Value.Body); });
                foreach (Letter l in _letters.Values) Append(f, Entry.Letter, w => Put(w, l));
                foreach (var a in _accounts) Append(f, Entry.Account, w => { w.Write(a.Key); w.Write(a.Value); });
                foreach (var n in _names) Append(f, Entry.Name, w => { w.Write(n.Key); w.Write(n.Value); });
                foreach (var p in _person) Append(f, Entry.Person, w => { w.Write(p.Key); w.Write(p.Value); });
                f.Flush(true);
            }
            _file.Dispose();
            File.Delete(_path + ".old");
            File.Move(_path, _path + ".old");
            File.Move(fresh, _path);
            _file = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            _file.Position = _file.Length;
        }

        static void Put(BinaryWriter w, RecordKey k) { w.Write((byte)k.Kind); w.Write(k.Id); }
        static RecordKey Key(BinaryReader r) => new RecordKey((RecordKind)r.ReadByte(), r.ReadInt64());

        static void Put(BinaryWriter w, byte[] b)
        {
            w.Write(b?.Length ?? -1);
            if (b != null) w.Write(b);
        }

        static byte[] Bytes(BinaryReader r)
        {
            int n = r.ReadInt32();
            return n < 0 ? null : r.ReadBytes(n);
        }

        static void Put(BinaryWriter w, Letter l) { w.Write(l.Id); Put(w, l.To); w.Write(l.Kind); Put(w, l.Body); w.Write(l.LiesOn); }
        static Letter ReadLetter(BinaryReader r) => new Letter { Id = r.ReadInt64(), To = Key(r), Kind = r.ReadByte(), Body = Bytes(r), LiesOn = r.ReadInt32() };

        static void Put(BinaryWriter w, int server, Batch b)
        {
            w.Write(server);
            w.Write(b.Number);
            w.Write(b.Records.Count);
            foreach (RecordWrite x in b.Records) { Put(w, x.Key); Put(w, x.Body); w.Write((byte)x.Leaving); w.Write(x.NextOwner); }
            w.Write(b.Sent.Count);
            foreach (Letter l in b.Sent) Put(w, l);
            w.Write(b.Taken.Count);
            foreach (long id in b.Taken) w.Write(id);
            w.Write(b.Book.Count);
            foreach (BookLine l in b.Book) { Put(w, l.From); Put(w, l.To); w.Write(l.Item); w.Write(l.Count); w.Write(l.Reason); }
        }

        static Batch ReadBatch(BinaryReader r)
        {
            var b = new Batch { Number = r.ReadInt64() };
            for (int n = r.ReadInt32(); n > 0; n--)
                b.Records.Add(new RecordWrite { Key = Key(r), Body = Bytes(r), Leaving = (Leaving)r.ReadByte(), NextOwner = r.ReadInt32() });
            for (int n = r.ReadInt32(); n > 0; n--) b.Sent.Add(ReadLetter(r));
            for (int n = r.ReadInt32(); n > 0; n--) b.Taken.Add(r.ReadInt64());
            for (int n = r.ReadInt32(); n > 0; n--)
                b.Book.Add(new BookLine { From = Key(r), To = Key(r), Item = r.ReadUInt64(), Count = r.ReadInt32(), Reason = r.ReadByte() });
            return b;
        }

        /// <summary>FNV-1a: tells an entry cut short or scrambled, nothing more.</summary>
        static uint Sum(byte[] bytes, int n)
        {
            uint h = 2166136261;
            for (int i = 0; i < n; i++) h = (h ^ bytes[i]) * 16777619;
            return h;
        }

        public void Dispose()
        {
            lock (_gate) { _file?.Dispose(); _file = null; }
        }
    }
}
