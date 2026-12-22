using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Sapien.Accounts;
using Sapien.Loot;

namespace Sapien.Market
{
    /// <summary>
    /// The auction hall as one server sees it. Each part of a shelf is a record that one of the running servers holds: whichever asked first, and the
    /// next one when it goes down. Nobody else touches it. A thing for sale, cores for it and what comes of both travel as letters, so it
    /// makes no difference on which servers the seller, the shelf and the buyer are, or whether the seller plays at all.
    ///
    ///     bag -> letter -> shelf -> letter -> mailbox -> bag        and the same for cores
    ///
    /// What is for sale on shelves held elsewhere is read from the store, a few seconds old. An offer for something that is gone comes back.
    /// </summary>
    public sealed class AuctionHall
    {
        /// <summary>Ticks between two tries for shelves nobody may hold any more, between two looks at what has run out, and that a copy is good for.</summary>
        const int AskEvery = 10 * 60, CloseEvery = 60, Fresh = 4 * 60;

        sealed class Copy
        {
            public Shelf Shelf;
            /// <summary>Held here, or a copy of what another server stored.</summary>
            public bool Ours, Damaged;
            /// <summary>The server that had it when this one asked; 0 = never asked.</summary>
            public int Owner;
            public int ReadAt = int.MinValue / 2;
            public Task<Claimed> Reading;
        }

        readonly Roster _roster;
        readonly IRecordStore _store;
        readonly Dictionary<int, Copy> _shelves = new Dictionary<int, Copy>();
        readonly HashSet<int> _owners = new HashSet<int>();
        bool _askAll;
        int _tick, _askedAt = int.MinValue / 2;

        public long Now => _roster.Now();
        /// <summary>Parts of shelves this server holds, and how many there are.</summary>
        public int Held { get; private set; }
        public int All => _shelves.Count;

        internal AuctionHall(Roster roster, IRecordStore store)
        {
            (_roster, _store) = (roster, store);
            foreach (int n in Shelf.All) for (int p = 0; p < Shelf.Parts; p++) _shelves[Shelf.Record(n, p)] = new Copy();
        }

        internal void Step(int tick)
        {
            _tick = tick;
            if (tick - _askedAt >= AskEvery)
            {
                _askedAt = tick;
                // One of each other server's parts is enough to find out that it is gone: then all the others are asked for.
                _owners.Clear();
                foreach (var (n, c) in _shelves)
                    if (!c.Ours && !c.Damaged && _roster.MoveTo == null && (_askAll || c.Owner == 0 || _owners.Add(c.Owner))) _roster.Keeper.Ask(RecordKey.Shelf(n));
                _askAll = false;
            }
            foreach (var (n, c) in _shelves)
            {
                if (c.Reading is { IsCompleted: true } done)
                {
                    if (!c.Ours && done.IsCompletedSuccessfully && Shelf.Read(done.Result.Body, out var copy)) c.Shelf = copy;
                    c.Reading = null;
                }
                if (!c.Ours || (tick + n) % CloseEvery != 0 || !_roster.Keeper.CanExchange(RecordKey.Shelf(n)) || !c.Shelf.Close(Now)) continue;
                Post(c.Shelf);
                _roster.Keeper.Exchanged(RecordKey.Shelf(n));
            }
        }

        /// <summary>News about a shelf.</summary>
        internal void Hear(in KeeperEvent e)
        {
            if (!_shelves.TryGetValue((int)e.Key.Id, out var c)) { if (e.Kind == KeeperEventKind.Loaded) _roster.Keeper.LetGo(e.Key); return; }
            switch (e.Kind)
            {
                case KeeperEventKind.Loaded:
                    if (!Shelf.Read(e.Body, out var shelf))
                    {
                        _roster.Log?.Invoke($"{e.Key} can't be read and is left alone");
                        c.Damaged = true;
                        _roster.Keeper.LetGo(e.Key);
                        break;
                    }
                    if (c.Owner != 0) (_askAll, _askedAt) = (true, int.MinValue / 2);
                    (c.Shelf, c.Ours, c.Owner) = (shelf, true, 0);
                    Held++;
                    _roster.Keeper.Hold(e.Key, shelf.Write);
                    break;
                case KeeperEventKind.Elsewhere:
                    c.Owner = e.Owner;
                    break;
                case KeeperEventKind.Letter:
                    // This tick takes the letter, changes the shelf and sends the answers: all of it is stored or none.
                    Read(c.Shelf, e.Letter);
                    Post(c.Shelf);
                    _roster.Keeper.Took(e.Letter.Id);
                    _roster.Keeper.Exchanged(e.Key);
                    break;
            }
        }

        void Read(Shelf shelf, Letter l)
        {
            using var r = new BinaryReader(new MemoryStream(l.Body));
            long who = r.ReadInt64();
            switch ((LetterKind)l.Kind)
            {
                case LetterKind.Listing:
                    shelf.Add(new Listing { Id = l.Id, Seller = who, Thing = new(r.ReadUInt64()), Start = r.ReadInt32(), Buyout = r.ReadInt32(), Ends = r.ReadInt64() }, Now);
                    break;
                case LetterKind.Offer:
                    shelf.Offer(r.ReadInt64(), new(r.ReadUInt64()), who, r.ReadInt32(), Now);
                    break;
                case LetterKind.Withdraw:
                    shelf.Withdraw(r.ReadInt64(), who, Now);
                    break;
            }
        }

        void Post(Shelf shelf)
        {
            foreach (var (account, mail) in shelf.Out) Send(account, in mail);
            shelf.Out.Clear();
        }

        /// <summary>Puts something into somebody's mailbox, wherever they are. Whoever it came from is stored in the same tick: <see cref="Keeper.Exchanged"/>.</summary>
        public void Send(long account, in Mail mail) => _roster.Keeper.Send(RecordKey.Account(account), (byte)LetterKind.Mail, mail.Pack());

        /// <summary>False when there is no room: it is offered again.</summary>
        internal bool Deliver(Mailbox box, Letter l)
        {
            if (l.Kind != (byte)LetterKind.Mail) return false;
            using var r = new BinaryReader(new MemoryStream(l.Body));
            return box.Put(Mail.Read(r));
        }

        // ---------------------------------------------------------------- what players do

        long Send(int shelf, in Item thing, LetterKind kind, Action<BinaryWriter> words)
        {
            using var m = new MemoryStream();
            using (var w = new BinaryWriter(m)) words(w);
            return _roster.Keeper.Send(RecordKey.Shelf(Shelf.Record(shelf, Shelf.PartOf(in thing))), (byte)kind, m.ToArray());
        }

        internal long List(int shelf, long seller, Item thing, int start, int buyout, long ends) =>
            Send(shelf, in thing, LetterKind.Listing, w => { w.Write(seller); w.Write(thing.Bits); w.Write(start); w.Write(buyout); w.Write(ends); });
        internal void Offer(int shelf, long buyer, long id, Item thing, int cores) => Send(shelf, in thing, LetterKind.Offer, w => { w.Write(buyer); w.Write(id); w.Write(thing.Bits); w.Write(cores); });
        internal void Withdraw(int shelf, long seller, long id, Item thing) => Send(shelf, in thing, LetterKind.Withdraw, w => { w.Write(seller); w.Write(id); });

        /// <summary>Everything for sale on a shelf. False until the first look at all of it has come back. Asking keeps the copies fresh.</summary>
        internal bool Look(int shelf, List<Listing> to)
        {
            to.Clear();
            bool all = true;
            for (int p = 0; p < Shelf.Parts; p++) if (Part(Shelf.Record(shelf, p)) is { } part) to.AddRange(part.Things); else all = false;
            return all;
        }

        /// <summary>One auction as it stands. False when it is not there, or not known yet: <paramref name="known"/>.</summary>
        internal bool Find(int shelf, in Item thing, long id, out Listing l, out bool known)
        {
            l = default;
            var part = Part(Shelf.Record(shelf, Shelf.PartOf(in thing)));
            known = part != null;
            int at = known ? part.Things.FindIndex(x => x.Id == id) : -1;
            if (at >= 0) l = part.Things[at];
            return at >= 0;
        }

        Shelf Part(int record)
        {
            if (!_shelves.TryGetValue(record, out var c)) return null;
            if (!c.Ours && c.Reading == null && _tick - c.ReadAt >= Fresh) (c.ReadAt, c.Reading) = (_tick, Task.Run(() => _store.Look(RecordKey.Shelf(record))));
            return c.Shelf;
        }
    }
}
