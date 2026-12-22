using System;
using System.Collections.Generic;
using System.Threading;

namespace Sapien.Accounts
{
    public enum KeeperEventKind : byte
    {
        /// <summary>A record this server asked for is here: <see cref="KeeperEvent.Body"/> (null = never saved) and <see cref="KeeperEvent.AfterCrash"/>.</summary>
        Loaded,
        /// <summary>It is in use on another server: send the player to <see cref="KeeperEvent.Owner"/>, where they carry on.</summary>
        Elsewhere,
        /// <summary>A record that crossed over is now stored as ours; it can be traded with.</summary>
        Settled,
        /// <summary>The server it came from went down before the crossing was stored. Put the player back to <see cref="KeeperEvent.Body"/>.</summary>
        SentBack,
        /// <summary>A letter for a record we have. Use it and call <see cref="Keeper.Took"/> in the same tick.</summary>
        Letter,
        /// <summary>A record that was let go is stored. The player may be told they are out.</summary>
        Gone,
        /// <summary>This server no longer counts. Disconnect everybody and stop.</summary>
        Lost,
        // For the keeper itself: a batch is stored, and all mail of one round has been told.
        Stored, MailRound,
    }

    public struct KeeperEvent
    {
        public KeeperEventKind Kind;
        public RecordKey Key;
        public byte[] Body;
        public bool AfterCrash;
        public int Owner;
        /// <summary>Name of the server <see cref="Owner"/>: with Elsewhere, and with Gone after a crossing.</summary>
        public string OwnerName;
        /// <summary>With Elsewhere: that server has been silent for a while. Ask again later instead of sending anybody there.</summary>
        public bool OwnerSilent;
        public Letter Letter;
        internal int Moves;
        internal Batch Batch;
    }

    /// <summary>What travels from server to server with a crossing player.</summary>
    public struct Crossing
    {
        public RecordKey Key;
        public byte[] Body;
        public int From, Moves;
    }

    /// <summary>
    /// A game server's side of saving. The game thread owns this object: it says what changed, calls <see cref="EndTick"/> once a
    /// tick and reads <see cref="Next"/>. It never waits for the database, which other threads talk to.
    ///
    /// Two rules keep things from being copied or lost:
    /// 1. When something passes between two holders, call <see cref="Exchanged"/> for both in the same tick. Whatever is handed
    ///    over within a tick is stored together or not at all.
    /// 2. When something is lying in the world between two holders, <see cref="PutDown"/> says so and <see cref="Took"/> ends it.
    /// Everything reaches the database in the order it happened, so a crash can cost somebody their last few seconds but never
    /// leaves half an exchange. Changes that concern one record only (experience, loot from a monster) use <see cref="Changed"/>
    /// and are gathered up.
    /// </summary>
    public sealed partial class Keeper : IDisposable
    {
        /// <summary>Writes a record into the buffer and returns the length. Runs on the game thread.</summary>
        public delegate int Capture(byte[] buffer);

        sealed class Held
        {
            public RecordKey Key;
            public Capture Write;
            public int Moves;
            public bool Settled;
            /// <summary>It came over from another server, whose last word is not stored yet.</summary>
            public bool Arriving;
            /// <summary>Tick at which it must be captured at the latest; 0 = nothing changed.</summary>
            public int Due;
        }

        public const int MaxBody = 256 * 1024;

        /// <summary>Ticks a lone change may wait before it is captured (5 seconds at 60 Hz). A crash can cost about this much.</summary>
        public int GatherTicks = 300;
        /// <summary>Most lone captures in one tick, so a busy moment is spread out.</summary>
        public int CapturesPerTick = 32;

        readonly IRecordStore _store;
        readonly int _patience;
        readonly Dictionary<RecordKey, Held> _held = new Dictionary<RecordKey, Held>();
        /// <summary>Lone changes in the order they are due. One whose record was captured since no longer matches its <see cref="Held.Due"/>.</summary>
        readonly Queue<(Held record, int due)> _changed = new Queue<(Held, int)>();
        readonly HashSet<RecordKey> _now = new HashSet<RecordKey>();
        readonly Dictionary<RecordKey, int> _place = new Dictionary<RecordKey, int>();
        /// <summary>Records on their way out, whether they were asked for again meanwhile, and their count of moves once out.</summary>
        readonly Dictionary<RecordKey, (bool again, int moves)> _leaving = new Dictionary<RecordKey, (bool, int)>();
        /// <summary>
        /// Asked for once and not answered; a second answer could bring back an old state. A record can cross over to here and leave
        /// again before the answer comes. The answer is then only good if it counts more moves than this, those of its last leaving.
        /// </summary>
        readonly Dictionary<RecordKey, int> _asked = new Dictionary<RecordKey, int>();
        /// <summary>Letters told to the game. One that was used stays until no older look at the mail can bring it up again.</summary>
        readonly Dictionary<long, RecordKey> _told = new Dictionary<long, RecordKey>();
        readonly Queue<(int round, List<long> letters)> _used = new Queue<(int, List<long>)>();
        int _round;
        readonly byte[] _buffer = new byte[MaxBody];
        Batch _batch = new Batch { Order = 1 };
        int _stored;
        int _tick = 1;
        long _letter;
        bool _lost;

        // Shared with the threads, under _gate.
        readonly object _gate = new object();
        readonly Queue<KeeperEvent> _events = new Queue<KeeperEvent>();
        readonly Queue<RecordKey> _claims = new Queue<RecordKey>();
        readonly List<Crossing> _arrivals = new List<Crossing>();
        Batch _outgoing;
        bool _stop, _killed;
        /// <summary>Letters were just stored, and they may be for somebody here: the mail is looked at sooner.</summary>
        bool _posted;
        long _behindSince;

        readonly Thread _writer, _reader;

        /// <summary>This server's number in the database.</summary>
        public int Server { get; }
        public int Count => _held.Count;

        /// <summary>Blocks while the server signs on, so call it before the game starts.</summary>
        public Keeper(IRecordStore store, string name, int patience = 20)
        {
            _store = store;
            _patience = patience;
            Server = store.Open(name, patience);
            _letter = (long)Server << 32;
            _writer = new Thread(WriteLoop) { IsBackground = true, Name = "Keeper writes" };
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "Keeper reads" };
            _writer.Start();
            _reader.Start();
        }

        // ------------------------------------------------------------------ game thread

        /// <summary>Ask for a record. <see cref="KeeperEventKind.Loaded"/> or <see cref="KeeperEventKind.Elsewhere"/> follows.</summary>
        public void Ask(RecordKey key)
        {
            // Its last state isn't stored yet, and reading now would bring back an older one.
            if (_leaving.TryGetValue(key, out var out_)) { _leaving[key] = (true, out_.moves); return; }
            if (_held.ContainsKey(key) || !_asked.TryAdd(key, 0)) return;
            lock (_gate) { _claims.Enqueue(key); Monitor.PulseAll(_gate); }
        }

        /// <summary>After <see cref="KeeperEventKind.Loaded"/>: say how the record is captured. From here on it is kept.</summary>
        public void Hold(RecordKey key, Capture capture)
        {
            if (!_held.TryGetValue(key, out Held h)) throw new InvalidOperationException($"{key} isn't here");
            h.Write = capture;
        }

        public bool Has(RecordKey key) => _held.ContainsKey(key);

        /// <summary>Whether things may pass between this record and others. Only false for a moment after crossing over.</summary>
        public bool CanExchange(RecordKey key) => !_lost && _held.TryGetValue(key, out Held h) && h.Settled;

        /// <summary>Something changed that concerns nobody else.</summary>
        public void Changed(RecordKey key)
        {
            if (!_held.TryGetValue(key, out Held h) || h.Due != 0) return;
            h.Due = _tick + GatherTicks;
            _changed.Enqueue((h, h.Due));
        }

        /// <summary>Something passed to or from this record. Call it for everyone who took part, in the same tick.</summary>
        public void Exchanged(RecordKey key)
        {
            if (!CanExchange(key)) throw new InvalidOperationException($"{key} can't exchange things now");
            _now.Add(key);
        }

        /// <summary>What this tick leaves behind (<see cref="Exchanged"/>), to ask later whether it <see cref="IsStored"/>.</summary>
        public int ThisTick => _batch.Order;
        public bool IsStored(int tick) => _stored >= tick;

        /// <summary>A number nothing else has, on any server, ever.</summary>
        public long NewId() => ++_letter;

        /// <summary>Send something to a record, wherever it is. If a record of ours paid for it, call <see cref="Exchanged"/> for that too.</summary>
        public long Send(RecordKey to, byte kind, byte[] body) => Post(to, kind, body, 0);

        /// <summary>
        /// A record of ours put something down in the world. Returns the number to give to <see cref="Took"/> when somebody
        /// picks it up or it is gone for good.
        /// </summary>
        public long PutDown(RecordKey owner, byte kind, byte[] body)
        {
            Exchanged(owner);
            return Post(owner, kind, body, Server);
        }

        long Post(RecordKey to, byte kind, byte[] body, int liesOn)
        {
            var l = new Letter { Id = ++_letter, To = to, Kind = kind, Body = body, LiesOn = liesOn };
            _batch.Sent.Add(l);
            return l.Id;
        }

        /// <summary>The letter has been used, or the thing on the ground was picked up. Call <see cref="Exchanged"/> for who got it.</summary>
        public void Took(long letter)
        {
            for (int i = 0; i < _batch.Sent.Count; i++)
                if (_batch.Sent[i].Id == letter) { _batch.Sent.RemoveAt(i); return; } // put down and picked up before it was ever stored
            _batch.Taken.Add(letter);
        }

        /// <summary>No room for it, or not the time: it is offered again in a second.</summary>
        public void NotNow(long letter) => _told.Remove(letter);

        public void Note(in BookLine line) => _batch.Book.Add(line);

        /// <summary>
        /// The player left. The game has already done what leaving means (inside a dungeon: dying). <see cref="KeeperEventKind.Gone"/>
        /// follows when it is stored; only then can another server have it.
        /// </summary>
        public bool LetGo(RecordKey key)
        {
            if (!_held.TryGetValue(key, out Held h) || !h.Settled) return false;
            Leave(h, Leaving.Free, 0);
            return true;
        }

        /// <summary>
        /// The player crosses to another server. Send the result there; it may let them play at once (<see cref="Arrive"/>).
        /// False for a moment after they crossed over to here: keep them until <see cref="CanExchange"/>.
        /// </summary>
        public bool Cross(RecordKey key, int server, out Crossing crossing)
        {
            crossing = default;
            if (!_held.TryGetValue(key, out Held h) || !h.Settled || _lost || server == Server) return false;
            byte[] body = Leave(h, Leaving.To, server);
            crossing = new Crossing { Key = key, Body = body, From = Server, Moves = h.Moves + 1 };
            return true;
        }

        byte[] Leave(Held h, Leaving how, int next)
        {
            byte[] body = h.Write == null ? null : Take(h);
            Write(new RecordWrite { Key = h.Key, Body = body, Leaving = how, NextOwner = next, Moves = h.Moves + 1 });
            _held.Remove(h.Key);
            _now.Remove(h.Key);
            h.Due = 0;
            _leaving[h.Key] = (false, h.Moves + 1);
            if (_asked.ContainsKey(h.Key)) _asked[h.Key] = h.Moves + 1;
            foreach (var t in new List<KeyValuePair<long, RecordKey>>(_told))
                if (t.Value == h.Key && !_batch.Taken.Contains(t.Key)) _told.Remove(t.Key);
            return body;
        }

        /// <summary>
        /// A player arrives from another server and may play at once. What they do is stored from the moment
        /// <see cref="KeeperEventKind.Settled"/> says the other server's last word is in the database. False when this is old
        /// news: the player has signed in here, or even left again, since. Then ignore it. An arrival that still waits gives way to
        /// a newer one: the other server had them back in between and stored nothing of the first.
        /// </summary>
        public bool Arrive(in Crossing c, Capture capture)
        {
            if (!CanArrive(in c)) return false;
            _held[c.Key] = new Held { Key = c.Key, Write = capture, Moves = c.Moves, Arriving = true };
            lock (_gate)
            {
                for (int i = _arrivals.Count - 1; i >= 0; i--) if (_arrivals[i].Key == c.Key) _arrivals.RemoveAt(i);
                _arrivals.Add(c);
                Monitor.PulseAll(_gate);
            }
            return true;
        }

        public bool CanArrive(in Crossing c)
        {
            if (_lost) return false;
            if (_held.TryGetValue(c.Key, out Held h)) return h.Arriving && c.Moves >= h.Moves;
            return !_leaving.TryGetValue(c.Key, out var gone) || gone.moves < c.Moves;
        }

        /// <summary>Once at the end of every tick, when the world is whole again.</summary>
        public void EndTick()
        {
            _tick++;
            if (_lost) return;
            foreach (RecordKey key in _now)
            {
                Held h = _held[key];
                if (h.Write != null) Write(new RecordWrite { Key = key, Body = Take(h) });
            }
            _now.Clear();

            int n = 0;
            while (_changed.Count > 0 && n < CapturesPerTick)
            {
                var (h, due) = _changed.Peek();
                if (due > _tick) break;
                _changed.Dequeue();
                if (h.Due != due || h.Write == null) continue; // captured since, or gone
                if (!h.Settled) { h.Due = 0; continue; } // Settled marks it again
                Write(new RecordWrite { Key = h.Key, Body = Take(h) });
                n++;
            }

            if (_batch.IsEmpty) return;
            lock (_gate)
            {
                if (_outgoing != null) return; // the writer is busy; ours grows until it is done
                _outgoing = _batch;
                Monitor.PulseAll(_gate);
            }
            _batch = new Batch { Order = _batch.Order + 1 };
            _place.Clear();
        }

        byte[] Take(Held h)
        {
            int n = h.Write(_buffer);
            h.Due = 0;
            return _buffer.AsSpan(0, n).ToArray();
        }

        /// <summary>Only the newest body of each record is worth storing.</summary>
        void Write(in RecordWrite w)
        {
            if (_place.TryGetValue(w.Key, out int at)) _batch.Records[at] = w;
            else { _place[w.Key] = _batch.Records.Count; _batch.Records.Add(w); }
        }

        /// <summary>News for the game. Call until it returns false.</summary>
        public bool Next(out KeeperEvent e)
        {
            while (true)
            {
                lock (_gate)
                {
                    if (_events.Count == 0) { e = default; return false; }
                    e = _events.Dequeue();
                }
                switch (e.Kind)
                {
                    case KeeperEventKind.Loaded:
                        _asked.Remove(e.Key, out int left);
                        if (_held.ContainsKey(e.Key)) continue; // crossed over meanwhile
                        if (e.Moves <= left) { Ask(e.Key); continue; } // and left again: this is how it was before that
                        _held[e.Key] = new Held { Key = e.Key, Settled = true, Moves = e.Moves };
                        break;
                    case KeeperEventKind.Settled:
                        if (!_held.TryGetValue(e.Key, out Held h) || !h.Arriving || h.Moves != e.Moves) continue; // said twice when it came twice
                        (h.Settled, h.Arriving) = (true, false);
                        Changed(e.Key);
                        break;
                    case KeeperEventKind.SentBack:
                        if (!_held.TryGetValue(e.Key, out Held b) || !b.Arriving) continue;
                        (b.Settled, b.Arriving) = (true, false);
                        b.Moves = e.Moves;
                        break;
                    case KeeperEventKind.Elsewhere:
                        if (e.Moves < 0)            // it had crossed over, and then signed in elsewhere
                        {
                            if (!_held.TryGetValue(e.Key, out Held over) || !over.Arriving || over.Moves != -e.Moves) continue; // and has come again since
                            _held.Remove(e.Key);
                        }
                        else if (_asked.Remove(e.Key, out int gone) && _held.ContainsKey(e.Key)) continue;
                        else if (gone > 0) { Ask(e.Key); continue; }
                        break;
                    case KeeperEventKind.Gone:
                        if (_leaving.TryGetValue(e.Key, out var last) && last.moves == e.Moves)
                        {
                            _leaving.Remove(e.Key);
                            if (last.again) Ask(e.Key);
                        }
                        break;
                    case KeeperEventKind.Stored:
                        _stored = e.Batch.Order;
                        if (e.Batch.Taken.Count > 0) _used.Enqueue((_round + 2, e.Batch.Taken));
                        continue;
                    case KeeperEventKind.MailRound:
                        _round++;
                        while (_used.Count > 0 && _used.Peek().round <= _round)
                            foreach (long id in _used.Dequeue().letters) _told.Remove(id);
                        continue;
                    case KeeperEventKind.Letter:
                        if (!CanExchange(e.Letter.To) || _held[e.Letter.To].Write == null || !_told.TryAdd(e.Letter.Id, e.Letter.To)) continue; // it is offered again
                        break;
                    case KeeperEventKind.Lost:
                        _lost = true;
                        break;
                }
                return true;
            }
        }

        /// <summary>Seconds the database is behind the game. Refuse trades when this grows large, and tell the operators.</summary>
        public double Behind
        {
            get { lock (_gate) return _behindSince == 0 ? 0 : (Ticks - _behindSince) / 1000.0; }
        }

        static long Ticks => 1 + System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

        // ------------------------------------------------------------------ the database's threads

        void WriteLoop()
        {
            long number = 0, spoke = Ticks;
            (int server, string name) next = default;
            while (true)
            {
                Batch b;
                lock (_gate)
                {
                    if (_outgoing == null && !_stop) Monitor.Wait(_gate, 1000);
                    if (_killed || _stop && _outgoing == null) return;
                    b = _outgoing;
                    if (b != null && _behindSince == 0) _behindSince = Ticks;
                }
                try
                {
                    if (b != null)
                    {
                        if (b.Number == 0) b.Number = ++number;
                        _store.Store(Server, b);
                    }
                    else if (Ticks - spoke > _patience * 250) _store.StillHere(Server);
                    else continue;
                    spoke = Ticks;
                    if (b != null) foreach (RecordWrite w in b.Records) if (w.Leaving == Leaving.To && next.server != w.NextOwner) next = (w.NextOwner, _store.NameOf(w.NextOwner));
                }
                catch (NotOwnerException e) { Lose(e); return; }
                catch (Exception e) { Trouble?.Invoke(e); Rest(); continue; } // the same batch again, with the same number
                if (b == null) continue;
                lock (_gate)
                {
                    foreach (RecordWrite w in b.Records)
                        if (w.Leaving != Leaving.No) _events.Enqueue(new KeeperEvent { Kind = KeeperEventKind.Gone, Key = w.Key, Owner = w.NextOwner, OwnerName = w.NextOwner == next.server ? next.name : null, Moves = w.Moves });
                    _events.Enqueue(new KeeperEvent { Kind = KeeperEventKind.Stored, Batch = b });
                    _outgoing = null;
                    _posted |= b.Sent.Count > 0;
                    _behindSince = 0;
                    Monitor.PulseAll(_gate);
                }
            }
        }

        /// <summary>The database could not be reached; it is tried again. For the log.</summary>
        public Action<Exception> Trouble;

        void Rest()
        {
            lock (_gate) if (!_stop && !_killed) Monitor.Wait(_gate, 200);
        }

        void Lose(Exception e)
        {
            Trouble?.Invoke(e);
            lock (_gate)
            {
                _stop = _killed = true;
                _events.Enqueue(new KeeperEvent { Kind = KeeperEventKind.Lost });
                Monitor.PulseAll(_gate);
            }
        }

        void ReadLoop()
        {
            long mail = Ticks, funerals = Ticks, inTouch = Ticks, trouble = 0;
            while (true)
            {
                RecordKey key = default;
                Crossing[] arrivals;
                bool posted;
                lock (_gate)
                {
                    if (_claims.Count == 0 && !_stop && !(_posted && Ticks - mail > 100)) Monitor.Wait(_gate, _posted || _arrivals.Count > 0 ? 5 : 250);
                    if (_stop) return;
                    if (_claims.Count > 0) key = _claims.Peek();
                    arrivals = _arrivals.ToArray();
                    posted = _posted && Ticks - mail > 100;
                    if (posted) _posted = false;
                }
                try
                {
                    if (key.Kind != RecordKind.None)
                    {
                        Claimed c = _store.Claim(Server, key);
                        Tell(c.Result == ClaimResult.Elsewhere
                            ? new KeeperEvent { Kind = KeeperEventKind.Elsewhere, Key = key, Owner = c.Owner, OwnerName = _store.NameOf(c.Owner), OwnerSilent = !_store.Speaks(c.Owner) }
                            : new KeeperEvent { Kind = KeeperEventKind.Loaded, Key = key, Body = c.Body, AfterCrash = c.AfterCrash, Owner = Server, Moves = c.Moves });
                        lock (_gate) _claims.Dequeue();
                    }
                    foreach (Crossing a in arrivals)
                    {
                        if (!Landed(a, out KeeperEvent e)) continue;
                        Tell(e);
                        lock (_gate) _arrivals.Remove(a);
                    }
                    if (posted || Ticks - mail > 1000)
                    {
                        foreach (Letter l in _store.Mail(Server)) Tell(new KeeperEvent { Kind = KeeperEventKind.Letter, Key = l.To, Letter = l });
                        Tell(new KeeperEvent { Kind = KeeperEventKind.MailRound });
                        mail = Ticks;
                    }
                    // After the database itself was away everybody has been silent: give them all time to speak first.
                    if (trouble != 0 && Ticks - trouble > _patience * 250) inTouch = Ticks;
                    if (Ticks - funerals > _patience * 250 && Ticks - inTouch > _patience * 1000)
                    {
                        _store.BuryTheDead();
                        funerals = Ticks;
                    }
                    trouble = 0;
                }
                catch (NotOwnerException e) { Lose(e); return; }
                catch (Exception e) { Trouble?.Invoke(e); Rest(); if (trouble == 0) trouble = Ticks; }
            }
        }

        bool Landed(in Crossing a, out KeeperEvent e)
        {
            e = default;
            Claimed c = _store.Look(a.Key);
            if (c.Owner == Server && c.Moves == a.Moves && c.SentBy == a.From)
            {
                e = new KeeperEvent { Kind = KeeperEventKind.Settled, Key = a.Key, Owner = Server, Moves = c.Moves };
                return true;
            }
            if (c.Owner == a.From) return false; // the old server is still at it
            if (c.Owner != 0 && c.Owner != Server)
            {
                // The old server died and the player has signed in somewhere else since.
                e = new KeeperEvent { Kind = KeeperEventKind.Elsewhere, Key = a.Key, Owner = c.Owner, Moves = -a.Moves };
                return true;
            }
            // It died before its last word was stored. What it sent us may rest on trades that never happened. Ours already means
            // that we claimed it after the death, and lost the answer or had asked for the player ourselves.
            c = _store.Claim(Server, a.Key);
            if (c.Result != ClaimResult.Ok) return false;
            e = new KeeperEvent { Kind = KeeperEventKind.SentBack, Key = a.Key, Body = c.Body, Owner = Server, Moves = c.Moves, AfterCrash = true };
            return true;
        }

        void Tell(in KeeperEvent e) { lock (_gate) _events.Enqueue(e); }

        // ------------------------------------------------------------------ the end

        /// <summary>
        /// Shut down in good order: let everything go, wait until it is stored, sign off. False when the database couldn't be
        /// reached in time; then it is as after a crash.
        /// </summary>
        public bool Finish(int milliseconds = 30000)
        {
            foreach (Held h in new List<Held>(_held.Values)) if (h.Settled) Leave(h, Leaving.Free, 0);
            long until = Ticks + milliseconds;
            while (!_lost)
            {
                EndTick();
                lock (_gate)
                {
                    if (_killed) return false;
                    if (_batch.IsEmpty && _outgoing == null) break;
                    if (Ticks > until) return false;
                    Monitor.Wait(_gate, 50);
                }
            }
            if (_lost) return false;
            Dispose();
            // Everything is stored. If signing off fails, the others notice our silence.
            try { _store.Close(Server); }
            catch (Exception e) { Trouble?.Invoke(e); }
            return true;
        }

        /// <summary>Stop as a crash would: whatever isn't stored is gone.</summary>
        public void Dispose()
        {
            lock (_gate) { _stop = _killed = true; Monitor.PulseAll(_gate); }
            _writer.Join();
            _reader.Join();
        }
    }
}
