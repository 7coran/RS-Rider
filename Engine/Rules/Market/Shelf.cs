using System;
using System.Collections.Generic;
using System.IO;
using Sapien.Abilities;
using Sapien.Loot;

namespace Sapien.Market
{
    /// <summary>A thing for sale.</summary>
    public struct Listing
    {
        public long Id;
        /// <summary>Accounts. Never sent to anybody.</summary>
        public long Seller, Bidder;
        public Item Thing;
        /// <summary>The lowest first offer, the price to have it at once (0 = none), and the highest offer so far (0 = none).</summary>
        public int Start, Buyout, Bid;
        /// <summary>Unix seconds.</summary>
        public long Ends;

        /// <summary>The least somebody has to offer now: a twentieth more than the last one.</summary>
        public readonly int Next => Bid == 0 ? Start : Bid + Math.Max(1, Bid / 20);
        /// <summary>The least that is taken: when the offers have come near the price to have it at once, that is enough.</summary>
        public readonly int Least => Buyout > 0 ? Math.Min(Buyout, Next) : Next;
    }

    /// <summary>
    /// A part of a shelf of the auction hall: things of one kind that are for sale, with the cores offered for them. It is a record like a
    /// character, held by one server; things and cores come and go by letter only, so each is always in exactly one place. No engine,
    /// no clock and no database in here.
    /// </summary>
    public sealed class Shelf
    {
        /// <summary>Things in one part. A sale writes the whole part anew, so it is small; a shelf has several (<see cref="Parts"/>).</summary>
        public const int Most = 500;
        /// <summary>Which part a thing lies in follows from the thing alone, so whoever has seen it knows where to write to.</summary>
        public const int Parts = 8;
        public static int PartOf(in Item it) => (int)(it.Bits * 0x9E3779B97F4A7C15UL >> 61);
        /// <summary>The number of the record: 1 to 2047.</summary>
        public static int Record(int shelf, int part) => shelf * Parts + part;
        public const int MostPrice = 16000;
        /// <summary>An offer in the last minutes gives the others time to answer.</summary>
        public const long LastWord = 5 * 60;
        const byte Form = 1;

        public readonly List<Listing> Things = new List<Listing>();
        /// <summary>Whom something goes to because of the last call. The caller sends it and clears the list.</summary>
        public readonly List<(long account, Mail mail)> Out = new List<(long, Mail)>();

        /// <summary>What the hall keeps of a sale: a twentieth, so that cores leave the world too.</summary>
        public static int Fee(int price) => price / 20;

        // ---------------------------------------------------------------- which shelf

        const int Weapons = 32;
        /// <summary>Armour by where it is worn, then trinkets, bags and all else, then a shelf for each kind of weapon.</summary>
        public static int Of(in Item it)
        {
            ref readonly var d = ref ItemCatalog.Get(it);
            return d.Type switch { ItemType.Armour => (int)d.Slot, ItemType.Trinket => 16, ItemType.Bag => 17, ItemType.Weapon => Weapons + (int)d.Weapon, _ => 18 };
        }

        /// <summary>Every shelf there is, each once.</summary>
        public static readonly int[] All = Find();
        static int[] Find()
        {
            var all = new SortedSet<int>();
            for (int slot = 0; slot < ItemCatalog.ArmourSlots; slot++) all.Add(slot);
            for (int k = 16; k <= 18; k++) all.Add(k);
            foreach (WeaponKind k in Enum.GetValues(typeof(WeaponKind))) if (k != 0 && (int)k < 24) all.Add(Weapons + (int)k);
            var list = new int[all.Count];
            all.CopyTo(list);
            return list;
        }

        // ---------------------------------------------------------------- what letters do

        int At(long id) => Things.FindIndex(l => l.Id == id);
        void Send(long account, MailKind kind, in Listing l, long now, bool thing, int cores) =>
            Out.Add((account, new Mail { Kind = kind, Deal = l.Id, At = now, Cores = cores, Thing = thing ? l.Thing : default, About = thing ? default : l.Thing }));

        public void Add(in Listing l, long now)
        {
            if (Things.Count >= Most || l.Start <= 0 || l.Ends <= now) Send(l.Seller, MailKind.NoShelf, in l, now, true, 0);
            else Things.Add(l);
        }

        /// <summary>Cores for a thing. Enough for its price: it is theirs. Enough for an offer: they stand first. Else they come back.</summary>
        public void Offer(long id, in Item thing, long buyer, int cores, long now)
        {
            int at = At(id);
            var l = at < 0 ? new Listing { Id = id, Thing = thing } : Things[at];
            if (at < 0 || l.Ends <= now || buyer == l.Seller || cores < l.Least) { Send(buyer, MailKind.TooLate, in l, now, false, cores); return; }
            if (l.Bid > 0) Send(l.Bidder, MailKind.Outbid, in l, now, false, l.Bid);
            if (l.Buyout > 0 && cores >= l.Buyout)
            {
                Sell(in l, buyer, l.Buyout, cores - l.Buyout, now);
                Things.RemoveAt(at);
                return;
            }
            (l.Bid, l.Bidder, l.Ends) = (cores, buyer, Math.Max(l.Ends, now + LastWord));
            Things[at] = l;
        }

        void Sell(in Listing l, long buyer, int price, int back, long now)
        {
            Send(buyer, MailKind.Bought, in l, now, true, back);
            Send(l.Seller, MailKind.Sold, in l, now, false, price - Fee(price));
        }

        /// <summary>The seller wants it back. Once somebody has offered something it stays.</summary>
        public void Withdraw(long id, long seller, long now)
        {
            int at = At(id);
            if (at < 0 || Things[at].Seller != seller || Things[at].Bid > 0) return;
            Listing l = Things[at];
            Things.RemoveAt(at);
            Send(seller, MailKind.Withdrawn, in l, now, true, 0);
        }

        /// <summary>Whatever has run out goes to whoever offered most, or back. Call it now and then.</summary>
        /// <returns>Whether anything did.</returns>
        public bool Close(long now)
        {
            bool any = false;
            for (int i = Things.Count - 1; i >= 0; i--)
            {
                Listing l = Things[i];
                if (l.Ends > now) continue;
                any = true;
                Things.RemoveAt(i);
                if (l.Bid > 0) Sell(in l, l.Bidder, l.Bid, 0, now);
                else Send(l.Seller, MailKind.Unsold, in l, now, true, 0);
            }
            return any;
        }

        // ---------------------------------------------------------------- stored

        public int Write(byte[] to)
        {
            using var m = new MemoryStream(to);
            using var w = new BinaryWriter(m);
            w.Write(Form);
            w.Write((ushort)Things.Count);
            foreach (Listing l in Things) { w.Write(l.Id); w.Write(l.Seller); w.Write(l.Bidder); w.Write(l.Thing.Bits); w.Write(l.Start); w.Write(l.Buyout); w.Write(l.Bid); w.Write(l.Ends); }
            return (int)m.Position;
        }

        public static bool Read(byte[] from, out Shelf shelf)
        {
            shelf = new Shelf();
            if (from == null) return true;
            try
            {
                using var r = new BinaryReader(new MemoryStream(from));
                if (r.ReadByte() != Form) return false;
                for (int n = r.ReadUInt16(); n > 0; n--)
                    shelf.Things.Add(new Listing { Id = r.ReadInt64(), Seller = r.ReadInt64(), Bidder = r.ReadInt64(), Thing = new(r.ReadUInt64()), Start = r.ReadInt32(), Buyout = r.ReadInt32(), Bid = r.ReadInt32(), Ends = r.ReadInt64() });
                return true;
            }
            catch (IOException) { return false; }
        }
    }
}
