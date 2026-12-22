using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Sapien.Accounts;
using Sapien.Loot;

namespace Sapien.Market
{
    /// <summary>What a letter between records means (<see cref="Letter.Kind"/>). Stable order: it is stored.</summary>
    public enum LetterKind : byte
    {
        None,
        /// <summary>For an account: a <see cref="Mail"/> for its mailbox.</summary>
        Mail,
        /// <summary>For a shelf of the auction hall: a thing to sell, cores for one, or the wish to have it back.</summary>
        Listing, Offer, Withdraw,
        /// <summary>For a guild's house, and from a house for one of its members (<see cref="Guild.IGuildBooks"/>).</summary>
        House, Guild,
    }

    /// <summary>Why something is in the mailbox. Stable order: it is stored and sent.</summary>
    public enum MailKind : byte
    {
        None,
        /// <summary>The thing they bought or bid the most for, and what they paid too much.</summary>
        Bought,
        /// <summary>Their cores back: somebody offered more.</summary>
        Outbid,
        /// <summary>Their cores back: it was gone, or the offer was not enough.</summary>
        TooLate,
        /// <summary>The cores for a thing they sold.</summary>
        Sold,
        /// <summary>Their thing back: nobody wanted it.</summary>
        Unsold,
        /// <summary>Their thing back, as they wished.</summary>
        Withdrawn,
        /// <summary>Their thing back: the shelf is full.</summary>
        NoShelf,
        /// <summary>From their guild, and from those who run the game.</summary>
        Guild, Game,
    }

    /// <summary>Something that came while its owner was away or somewhere else.</summary>
    public struct Mail
    {
        public Item Thing;
        /// <summary>What it is about, when that is not in here: the thing that was sold, or bid for.</summary>
        public Item About;
        /// <summary>The auction it comes from; 0 = none.</summary>
        public long Deal;
        /// <summary>Unix seconds.</summary>
        public long At;
        public int Cores;
        public MailKind Kind;

        internal byte[] Pack()
        {
            using var m = new MemoryStream();
            using (var w = new BinaryWriter(m)) Write(w);
            return m.ToArray();
        }

        internal void Write(BinaryWriter w) { w.Write((byte)Kind); w.Write(Thing.Bits); w.Write(About.Bits); w.Write(Deal); w.Write(At); w.Write(Cores); }
        internal static Mail Read(BinaryReader r) => new() { Kind = (MailKind)r.ReadByte(), Thing = new(r.ReadUInt64()), About = new(r.ReadUInt64()), Deal = r.ReadInt64(), At = r.ReadInt64(), Cores = r.ReadInt32() };
    }

    [InlineArray(Mailbox.Most)] public struct MailSlots { Mail _first; }

    /// <summary>What an account does at the auction hall right now: a thing it sells, or an offer it made.</summary>
    public struct Deal
    {
        /// <summary>The auction's number: that of the letter that brought the thing to the hall.</summary>
        public long Id;
        public byte Shelf;
        public bool Selling;
        public Item Thing;
        /// <summary>Selling: the lowest offer and the price to have it at once (0 = none). Buying: the cores that were offered, and 0.</summary>
        public int Start, Buyout;
    }

    /// <summary>
    /// An account's mailbox, for all of its characters, and its deals at the auction hall. What does not fit waits in the store and
    /// comes when there is room, so nothing is ever lost or sent back.
    /// </summary>
    public sealed class Mailbox
    {
        public const int Most = 24, MostDeals = 20;

        public readonly List<Mail> Here = new List<Mail>();
        public readonly List<Deal> Deals = new List<Deal>();
        /// <summary>Goes up with every change.</summary>
        public int Version { get; private set; } = 1;
        public void Changed() => Version++;

        /// <summary>False when it is full.</summary>
        public bool Put(in Mail mail)
        {
            if (Here.Count >= Most) return false;
            long deal = mail.Deal;
            bool selling = mail.Kind is MailKind.Sold or MailKind.Unsold or MailKind.Withdrawn or MailKind.NoShelf;
            // An older offer coming back does not end the newer, higher one they made for the same thing.
            int cores = mail.Kind is MailKind.Outbid or MailKind.TooLate ? mail.Cores : 0;
            if (deal != 0) Deals.RemoveAll(d => d.Id == deal && d.Selling == selling && (cores == 0 || d.Start == cores));
            Here.Add(mail);
            Version++;
            return true;
        }

        /// <summary>Takes one out into the bag and the purse: all of it or nothing.</summary>
        /// <param name="mark">The low bits of its time and deal, so that a click never means another one.</param>
        public LootResult Collect<TBag>(int slot, int mark, ref TBag bag, ref Wallet wallet, int space) where TBag : struct, IItemSlots
        {
            if ((uint)slot >= (uint)Here.Count || mark != 0 && mark != Mark(Here[slot])) return LootResult.NothingThere;
            Mail m = Here[slot];
            if (wallet.Cores + m.Cores > ushort.MaxValue) return LootResult.NoRoom;
            if (!m.Thing.IsEmpty)
            {
                int free = Inventory.FreeSlot(in bag, space);
                if (free < 0) return LootResult.BagFull;
                bag.Set(free, m.Thing);
            }
            wallet.AddCores(m.Cores);
            Here.RemoveAt(slot);
            Version++;
            return LootResult.Ok;
        }

        /// <summary>1 to 16383.</summary>
        public static int Mark(in Mail m)
        {
            int mark = (int)((ulong)(m.At * 31 + m.Deal * 7 + m.Cores + (long)m.Thing.Bits) * 0x9E3779B97F4A7C15UL >> 50);
            return mark == 0 ? 1 : mark;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write((byte)Here.Count);
            foreach (Mail m in Here) m.Write(w);
            w.Write((byte)Deals.Count);
            foreach (Deal d in Deals) { w.Write(d.Id); w.Write(d.Shelf); w.Write(d.Selling); w.Write(d.Thing.Bits); w.Write(d.Start); w.Write(d.Buyout); }
        }

        internal void Read(BinaryReader r)
        {
            for (int n = r.ReadByte(); n > 0; n--) Here.Add(Mail.Read(r));
            for (int n = r.ReadByte(); n > 0; n--) Deals.Add(new Deal { Id = r.ReadInt64(), Shelf = r.ReadByte(), Selling = r.ReadBoolean(), Thing = new(r.ReadUInt64()), Start = r.ReadInt32(), Buyout = r.ReadInt32() });
        }
    }
}
