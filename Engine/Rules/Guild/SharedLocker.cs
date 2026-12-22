using System;
using System.Collections.Generic;
using Sapien.Loot;

namespace Sapien.Guild
{
    /// <summary>One line in the shared Locker's book.</summary>
    public struct LockerNote
    {
        public ulong Account;
        public long At;
        public Item Item;
        /// <summary>Taken out, not put in.</summary>
        public bool Out;
    }

    /// <summary>
    /// Raid kit a guild keeps in common, from tier 4. Things pass between it and a member's own Locker, at the house and
    /// nowhere else: kit still never leaves the raid side. Everything is written down, and members take a few things a day,
    /// so one bad evening can't empty it. A thing on its way between the two is in a letter (<see cref="IGuildBooks"/>): it has left its owner before
    /// <see cref="Store"/> is asked, and goes back to them when the answer is no.
    /// </summary>
    public sealed class SharedLocker
    {
        public const int Slots = 128, TakesADay = 5, NotesKept = 64;

        /// <summary>Slots that copy when written, as <see cref="RaidPack"/> expects of the replicated structs.</summary>
        struct Row : IItemSlots
        {
            public Item[] Items;
            public readonly int Length => Slots;
            public readonly Item Get(int i) => Items[i];
            public void Set(int i, Item item) { Items = (Item[])Items.Clone(); Items[i] = item; }
        }

        Row _row = new Row { Items = new Item[Slots] };
        /// <summary>Newest last.</summary>
        public readonly List<LockerNote> Notes = new List<LockerNote>();

        public Item this[int i] => _row.Get(i);
        internal void Load(int i, Item item) => _row.Items[i] = item;

        public bool IsEmpty
        {
            get
            {
                foreach (Item it in _row.Items) if (!it.IsEmpty) return false;
                return true;
            }
        }

        public static RaidGrid Grid(int tier) => new RaidGrid(0, Slots, RaidRules.LockerWide, HouseRules.SharedRows(tier));

        /// <summary>Something a member has put in.</summary>
        public static HouseResult Store(House house, ulong account, in Item thing, long now)
        {
            if (house.Member(account) == null) return HouseResult.NotAMember;
            int tier = house.Working(now);
            if (HouseRules.SharedRows(tier) == 0) return HouseResult.TierTooLow;
            if (thing.IsEmpty) return HouseResult.NothingThere;
            if (thing.Loan) return HouseResult.NotAllowed;
            RaidGrid grid = Grid(tier);
            if (RaidPack.Add(ref house.Locker._row, in grid, thing) != LootResult.Ok) return HouseResult.NoRoom;
            house.Locker.Note(account, thing, false, now);
            return HouseResult.Ok;
        }

        /// <summary>
        /// Something a member takes out; <paramref name="seen"/> is what they clicked. If the house has fallen back below tier 4 what is in it can
        /// still be fetched. Two people who want the same thing: the second finds nothing there.
        /// </summary>
        public static HouseResult Take(House house, ulong account, int at, in Item seen, long now)
        {
            Builder b = house.Member(account);
            if (b == null) return HouseResult.NotAMember;
            SharedLocker shared = house.Locker;
            if ((uint)at >= Slots || seen.IsEmpty || shared._row.Get(at) != seen) return HouseResult.NothingThere;
            bool officer = b.Role >= HouseRole.Officer;
            if (!officer && b.Shares < HouseRules.OwnShares(HouseRules.FirstRaised)) return HouseResult.GiveMoreShares;
            int day = (int)(now / 86400);
            if (day > b.TakeDay) { b.TakeDay = day; b.Taken = 0; }
            if (!officer && b.Taken >= TakesADay) return HouseResult.EnoughForToday;
            shared._row.Set(at, default);
            b.Taken++;
            shared.Note(account, seen, true, now);
            return HouseResult.Ok;
        }

        /// <summary>Officers lay it out again.</summary>
        public static HouseResult Tidy(House house, ulong account, long now)
        {
            if (!(house.Member(account)?.Role >= HouseRole.Officer)) return HouseResult.NotAllowed;
            int tier = house.Working(now);
            if (HouseRules.SharedRows(tier) == 0) return HouseResult.TierTooLow;
            RaidGrid grid = Grid(tier);
            return RaidPack.Repack(ref house.Locker._row, in grid) ? HouseResult.Ok : HouseResult.NoRoom;
        }

        void Note(ulong account, Item item, bool taken, long now)
        {
            if (Notes.Count == NotesKept) Notes.RemoveAt(0);
            Notes.Add(new LockerNote { Account = account, At = now, Item = item, Out = taken });
        }
    }
}
