using System;

namespace Sapien.Loot
{
    /// <summary>What a player can do about a trade. Stable order: it travels in the input.</summary>
    public enum TradeOp : byte
    {
        None = 0,
        /// <summary>A = the other player's number. Asks them, or opens the trade when they asked first.</summary>
        Invite,
        /// <summary>Turn an invitation down, take one back, or leave an open trade.</summary>
        Cancel,
        /// <summary>A = place (0 to 127 bag, 128 and up Locker), B = <see cref="LootEdit.Mark"/> of the thing.</summary>
        Offer,
        /// <summary>A = place in the own offer.</summary>
        TakeBack,
        /// <summary>B = how many cores to offer in all.</summary>
        Cores,
        /// <summary>A = <see cref="TradeDeal.Version"/> as the player saw it.</summary>
        Accept,
        Count,
    }

    public static class TradeEdit
    {
        /// <summary>First input edit index of trade requests (gear uses 128 and up, raid 160 and up).</summary>
        public const int First = 192;
        public static bool IsTrade(byte index) => index > First && index < First + (int)TradeOp.Count;
        public static byte Index(TradeOp op) => (byte)(First + (int)op);
        public static TradeOp Op(byte index) => IsTrade(index) ? (TradeOp)(index - First) : TradeOp.None;
    }

    /// <summary>One player's half of a trade. The things stay where they are until both have agreed.</summary>
    public sealed class TradeSide
    {
        public const int Slots = 8;
        public readonly int[] Places = new int[Slots];
        public readonly Item[] Items = new Item[Slots];
        public int Cores;
        public bool Agreed;

        public int Count
        {
            get
            {
                int n = 0;
                foreach (Item it in Items) if (!it.IsEmpty) n++;
                return n;
            }
        }
    }

    /// <summary>What one side owns that a trade can touch.</summary>
    public struct TradeGoods<TBag, TLocker> where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
    {
        public TBag Bag;
        public TLocker Locker;
        public Wallet Wallet;
        /// <summary>Usable bag slots, and the raid rank behind the Locker's size.</summary>
        public int Space, Rank, HouseRows;

        public readonly Item At(int place) => place < TradeDeal.LockerAt ? Bag.Get(place) : Locker.Get(place - TradeDeal.LockerAt);

        internal void Take(int place)
        {
            if (place < TradeDeal.LockerAt) Bag.Set(place, default); else Locker.Set(place - TradeDeal.LockerAt, default);
        }
    }

    /// <summary>
    /// A trade between two players. Server only. Whatever changes on either side takes back both agreements and shuts
    /// the accept button for a moment, and an agreement names the version it was given for, so nobody can swap a thing
    /// out under somebody's click. The exchange itself is all or nothing, on copies.
    /// </summary>
    public sealed class TradeDeal
    {
        public const int LockerAt = Inventory.MaxSpace;
        /// <summary>Ticks after a change before anyone can agree (1.5 seconds).</summary>
        public const int Pause = 90;

        public readonly TradeSide A = new TradeSide(), B = new TradeSide();
        /// <summary>Goes up with every change, 0 to 1023.</summary>
        public int Version { get; private set; }
        /// <summary>First tick at which the offers can be agreed to.</summary>
        public int ReadyAt { get; private set; }

        public TradeDeal(int tick) { ReadyAt = tick; }

        void Changed(int tick)
        {
            Version = (Version + 1) & 1023;
            ReadyAt = tick + Pause;
            A.Agreed = B.Agreed = false;
        }

        /// <summary>Main gear that was never worn or upgraded, bags, and anything of the raid but loans.</summary>
        public static bool CanTrade(in Item item) => !item.IsEmpty && !item.Bound && !item.Keep && ItemCatalog.Get(item).Type != ItemType.None;

        public LootResult Offer<TBag, TLocker>(TradeSide side, in TradeGoods<TBag, TLocker> goods, int place, int mark, int tick)
            where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if ((uint)place >= LockerAt + RaidRules.MaxLocker) return LootResult.WrongSlot;
            Item it = goods.At(place);
            if (it.IsEmpty || !LootEdit.Marked(it, mark)) return LootResult.NothingThere;
            if (!CanTrade(in it)) return LootResult.NotForTrade;
            int free = -1;
            for (int i = TradeSide.Slots - 1; i >= 0; i--)
            {
                if (side.Items[i].IsEmpty) free = i;
                else if (side.Places[i] == place) return LootResult.Ok; // is in it already
            }
            if (free < 0) return LootResult.NoRoom;
            side.Items[free] = it;
            side.Places[free] = place;
            Changed(tick);
            return LootResult.Ok;
        }

        public LootResult TakeBack(TradeSide side, int slot, int tick)
        {
            if ((uint)slot >= TradeSide.Slots || side.Items[slot].IsEmpty) return LootResult.NothingThere;
            side.Items[slot] = default;
            Changed(tick);
            return LootResult.Ok;
        }

        public LootResult SetCores(TradeSide side, in Wallet wallet, int cores, int tick)
        {
            if (cores < 0 || cores > wallet.Cores) return LootResult.NotEnoughCores;
            if (cores == side.Cores) return LootResult.Ok;
            side.Cores = cores;
            Changed(tick);
            return LootResult.Ok;
        }

        /// <summary>Things that were moved, worn or used since they were offered leave the offer.</summary>
        public void Check<TBag, TLocker>(TradeSide side, in TradeGoods<TBag, TLocker> goods, int tick)
            where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            bool gone = side.Cores > goods.Wallet.Cores;
            if (gone) side.Cores = goods.Wallet.Cores;
            for (int i = 0; i < TradeSide.Slots; i++)
            {
                if (side.Items[i].IsEmpty || goods.At(side.Places[i]) == side.Items[i]) continue;
                side.Items[i] = default;
                gone = true;
            }
            if (gone) Changed(tick);
        }

        /// <summary>Agree to the offers as they were at <paramref name="version"/>. Done is true when both have, and it can be settled.</summary>
        public LootResult Agree(TradeSide side, int version, int tick, out bool done)
        {
            done = false;
            if (version != Version || tick < ReadyAt) return LootResult.OffersChanged;
            if (A.Count + B.Count + A.Cores + B.Cores == 0) return LootResult.NothingThere;
            side.Agreed = true;
            done = A.Agreed && B.Agreed;
            return LootResult.Ok;
        }

        /// <summary>
        /// Exchange everything, or nothing. The answer is for side A: <see cref="LootResult.BagFull"/> or
        /// <see cref="LootResult.LockerFull"/> when A has no room, <see cref="LootResult.TheyHaveNoRoom"/> when B has none.
        /// </summary>
        public LootResult Settle<TBag, TLocker>(ref TradeGoods<TBag, TLocker> a, ref TradeGoods<TBag, TLocker> b, int tick)
            where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            int before = Version;
            Check(A, in a, tick);
            Check(B, in b, tick);
            if (Version != before || !A.Agreed || !B.Agreed) return LootResult.OffersChanged;
            var newA = a;
            var newB = b;
            Give(A, ref newA);
            Give(B, ref newB);
            LootResult r = Receive(B, ref newA);
            if (r == LootResult.Ok && Receive(A, ref newB) != LootResult.Ok) r = LootResult.TheyHaveNoRoom;
            if (r != LootResult.Ok)
            {
                Changed(tick);
                return r;
            }
            a = newA;
            b = newB;
            return LootResult.Ok;
        }

        static void Give<TBag, TLocker>(TradeSide side, ref TradeGoods<TBag, TLocker> from)
            where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            for (int i = 0; i < TradeSide.Slots; i++) if (!side.Items[i].IsEmpty) from.Take(side.Places[i]);
            from.Wallet.AddCores(-side.Cores);
        }

        static LootResult Receive<TBag, TLocker>(TradeSide side, ref TradeGoods<TBag, TLocker> to)
            where TBag : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if (to.Wallet.Cores + side.Cores > ushort.MaxValue) return LootResult.BagFull;
            to.Wallet.AddCores(side.Cores);
            RaidGrid locker = RaidDesk.LockerGrid(to.Rank, to.HouseRows);
            for (int i = 0; i < TradeSide.Slots; i++)
            {
                Item it = side.Items[i];
                if (it.IsEmpty) continue;
                if (side.Places[i] >= LockerAt)
                {
                    if (RaidPack.Add(ref to.Locker, in locker, it) != LootResult.Ok) return LootResult.LockerFull;
                    continue;
                }
                int free = Inventory.FreeSlot(in to.Bag, to.Space);
                if (free < 0) return LootResult.BagFull;
                to.Bag.Set(free, it);
            }
            return LootResult.Ok;
        }
    }
}
