using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Sapien.Combat;
using Sapien.Guild;
using Sapien.Market;

namespace Sapien.Accounts
{
    /// <summary>Guild houses in the store: which this server holds, copies of the others, and the letters between houses and their members. See <see cref="IGuildBooks"/>.</summary>
    public sealed class GuildBooks : IGuildBooks
    {
        /// <summary>Ticks between two looks at a house held elsewhere: while somebody reads it, and only to see whether it is still held.</summary>
        const int Fresh = 4 * 60, Stale = 60 * 60;
        /// <summary>Before a guild's name in the list of names. No character's folded name has a space.</summary>
        const string Sign = "guild ";

        sealed class Known
        {
            public bool Held, Damaged, Asked;
            public byte[] Copy;
            public int ReadAt = int.MinValue / 2;
            public Task<Claimed> Reading;
        }

        sealed class Founding { public Body By; public long House; public Task<bool> Name; public Action<long> Answer; public bool Ready; }

        readonly Roster _roster;
        readonly IRecordStore _store;
        readonly Dictionary<long, Known> _known = new Dictionary<long, Known>();
        readonly List<Founding> _founding = new List<Founding>();
        int _tick;

        internal GuildBooks(Roster roster, IRecordStore store) => (_roster, _store) = (roster, store);

        Keeper Keeper => _roster.Keeper;
        public long Now => _roster.Now();
        public Func<long, byte[], bool> Opened { private get; set; }
        public Func<long, byte[]> Write { private get; set; }
        public Func<long, byte[], bool> AtHouse { private get; set; }
        public Func<Body, byte[], bool> AtAccount { private get; set; }

        public (long Account, long Person) Who(Body player) => _roster.Of(player) is { } r ? (r.Who.Id, r.Who.Person) : default;
        public Membership Of(Body player) => _roster.Of(player)?.Book.Guild;
        public Body Player(long account) => _roster.In(account)?.Body;

        // ---------------------------------------------------------------- founding

        public void Found(Body founder, string name, Action<long> answer)
        {
            if (_roster.Of(founder) is not { } r || Opened == null || _founding.Exists(f => f.By == founder)) { answer(0); return; }
            long house = Keeper.NewId();
            var (server, account, own) = (Keeper.Server, r.Who.Id, new OwnName(Sign + Names.Fold(name), -house));
            _founding.Add(new Founding { By = founder, House = house, Answer = answer, Name = Task.Run(() => _store.TakeName(server, account, own)) });
        }

        void Founded(Founding f)
        {
            if (!f.Ready)
            {
                if (!f.Name.IsCompleted) return;
                bool ours = f.Name.IsCompletedSuccessfully && f.Name.Result;
                if (f.Name.IsFaulted) _roster.Log?.Invoke($"no guild could be founded: {f.Name.Exception.InnerException.Message}");
                if (ours && _roster.Of(f.By) != null) { f.Ready = true; Want(f.House); return; }
                Answer(f, 0);
                return;
            }
            if (!_known.TryGetValue(f.House, out var k) || !k.Held) return;
            var by = _roster.Of(f.By);
            // whoever has just come over a border waits until both their records are settled
            if (by == null || !_roster.Settled(by)) { if (by == null) Answer(f, 0); return; }
            // The house and the account that founded it are stored together.
            Answer(f, f.House);
            Keeper.Exchanged(RecordKey.House(f.House));
            Keeper.Exchanged(by.AccountKey);
        }

        void Answer(Founding f, long house) { _founding.Remove(f); f.Answer(house); }

        // ---------------------------------------------------------------- holding

        public void Want(long house)
        {
            if (house == 0) return;
            if (!_known.TryGetValue(house, out var k)) _known[house] = k = new Known();
            if (k.Held || k.Damaged || k.Asked) return;
            if (k.ReadAt < 0) { k.Asked = true; k.ReadAt = _tick; Keeper.Ask(RecordKey.House(house)); }
            else Read(house, k, Stale);
        }

        void Read(long house, Known k, int every)
        {
            if (k.Reading != null || _tick - k.ReadAt < every && k.Copy != null) return;
            (k.ReadAt, k.Reading) = (_tick, Task.Run(() => _store.Look(RecordKey.House(house))));
        }

        public bool Holds(long house) => _known.TryGetValue(house, out var k) && k.Held;

        public void LetGo(long house)
        {
            if (!_known.Remove(house, out var k) || !k.Held) return;
            if (!Keeper.LetGo(RecordKey.House(house))) _known[house] = k;
        }

        public byte[] Copy(long house)
        {
            if (!_known.TryGetValue(house, out var k)) { Want(house); return null; }
            if (!k.Held && !k.Asked && !k.Damaged) Read(house, k, Fresh);
            return k.Copy;
        }

        public void Changed(long house) { if (Holds(house)) Keeper.Changed(RecordKey.House(house)); }

        // ---------------------------------------------------------------- letters

        public void ToHouse(long house, byte[] words) => Keeper.Send(RecordKey.House(house), (byte)LetterKind.House, words);
        public void ToAccount(long account, byte[] words) => Keeper.Send(RecordKey.Account(account), (byte)LetterKind.Guild, words);

        /// <summary>A letter from a house for somebody who plays here. False: not now.</summary>
        internal bool Deliver(Resident r, Letter l) => r.At == Resident.Stage.In && AtAccount?.Invoke(r.Body, l.Body) == true;

        internal void Hear(in KeeperEvent e)
        {
            long house = e.Key.Id;
            _known.TryGetValue(house, out var k);
            if (k != null) k.Asked = false;
            switch (e.Kind)
            {
                case KeeperEventKind.Loaded when k == null || Opened == null:
                    Keeper.LetGo(e.Key);        // nobody wants it any more
                    break;
                case KeeperEventKind.Loaded when !Opened(house, e.Body):
                    _roster.Log?.Invoke($"{e.Key} can't be read and is left alone");
                    k.Damaged = true;
                    Keeper.LetGo(e.Key);
                    break;
                case KeeperEventKind.Loaded:
                    (k.Held, k.Copy) = (true, null);
                    Keeper.Hold(e.Key, to => { byte[] body = Write(house); body.CopyTo(to, 0); return body.Length; });
                    break;
                case KeeperEventKind.Letter:
                    if (k is not { Held: true } || AtHouse?.Invoke(house, e.Letter.Body) != true) { Keeper.NotNow(e.Letter.Id); break; }
                    Keeper.Took(e.Letter.Id);
                    Keeper.Exchanged(e.Key);
                    break;
            }
        }

        internal void Step(int tick)
        {
            _tick = tick;
            for (int i = _founding.Count - 1; i >= 0; i--) Founded(_founding[i]);
            foreach (var (house, k) in _known)
            {
                if (k.Reading is not { IsCompleted: true } done) continue;
                k.Reading = null;
                if (k.Held || !done.IsCompletedSuccessfully) continue;
                if (done.Result.Body is { } body && (k.Copy == null || !k.Copy.AsSpan().SequenceEqual(body))) k.Copy = body;
                // whoever held it is gone: it is ours to hold now
                if (done.Result.Owner == 0 && !k.Damaged && !k.Asked) { k.Asked = true; Keeper.Ask(RecordKey.House(house)); }
            }
        }
    }
}
