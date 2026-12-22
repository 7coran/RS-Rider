using System;

namespace Sapien.Loot
{
    /// <summary>Why an inventory request did nothing. Stable order: it is replicated to the owner.</summary>
    public enum LootResult : byte
    {
        Ok = 0,
        NothingThere,
        BagFull,
        WrongSlot,
        LevelTooLow,
        /// <summary>The bag holds more than the new one could.</summary>
        BagTooSmall,
        Kept,
        NotUpgradable,
        FullyTempered,
        NotFullyTempered,
        NotEnoughShards,
        NotEnoughCores,
        /// <summary>The piece fed in must be higher level, for the same slot and at most one rarity lower.</summary>
        NoUseAsInfusion,
        TooFar,
        NotNow,
        /// <summary>Raid kit is only handled at a Locker, or inside.</summary>
        NeedsLocker,
        LockerFull,
        NoRoom,
        /// <summary>Main gear waits outside while its owner is in an extraction dungeon.</summary>
        Stowed,
        /// <summary>Not enough raid money.</summary>
        NotEnoughMarks,
        /// <summary>The giver doesn't know the player well enough.</summary>
        NoStanding,
        NothingToTend,
        /// <summary>A pattern or look this character doesn't have.</summary>
        NotLearnt = 40,
        /// <summary>Bound or marked to keep: it stays with its owner.</summary>
        NotForTrade,
        /// <summary>The other side's bag or Locker has no room.</summary>
        TheyHaveNoRoom,
        /// <summary>The offers have just changed: look again.</summary>
        OffersChanged,
    }

    /// <summary>What a character has without carrying it: upgrade materials, and the patterns and looks they learnt.</summary>
    public struct Wallet
    {
        public ushort Common, Uncommon, Rare, Epic, Legendary;
        public ushort Cores;
        /// <summary>Learnt: a bit for every <see cref="Trait"/>, and one for every look (<see cref="LookCatalog"/>).</summary>
        public ulong Patterns, Looks;

        public readonly int Shards(Rarity r) => r switch
        {
            Rarity.Common => Common, Rarity.Uncommon => Uncommon, Rarity.Rare => Rare, Rarity.Epic => Epic, _ => Legendary,
        };

        public void AddShards(Rarity r, int n)
        {
            ushort v = Fit(Shards(r) + n);
            switch (r)
            {
                case Rarity.Common: Common = v; break;
                case Rarity.Uncommon: Uncommon = v; break;
                case Rarity.Rare: Rare = v; break;
                case Rarity.Epic: Epic = v; break;
                default: Legendary = v; break;
            }
        }

        public void AddCores(int n) => Cores = Fit(Cores + n);

        static ushort Fit(int v) => (ushort)(v < 0 ? 0 : v > ushort.MaxValue ? ushort.MaxValue : v);
    }

    /// <summary>
    /// Bag and worn gear. Every call either does all of its work or none of it, so nothing can be lost
    /// or copied halfway; the server runs each request exactly once (see <see cref="LootEdit"/>).
    /// </summary>
    public static class Inventory
    {
        /// <summary>The backpack everybody has. Four bags add to it.</summary>
        public const int BaseSpace = 16;
        /// <summary>Slots with the four best bags; storage is always this long.</summary>
        public const int MaxSpace = 128;

        /// <summary>Slots a bag adds: 12 for a Common one, up to 28 for a Legendary one.</summary>
        public static int BagSpace(in Item bagItem) => bagItem.IsEmpty ? 0 : 12 + 4 * (int)bagItem.Rarity;

        /// <summary>Usable slots. All bags count as one row, so nothing has to be sorted between them.</summary>
        public static int Space<TGear>(in TGear gear) where TGear : struct, IItemSlots
        {
            int n = BaseSpace + BagSpace(gear.Get((int)GearSlot.Bag));
            for (var s = GearSlot.BagB; s <= GearSlot.BagD; s++) n += BagSpace(gear.Get((int)s));
            return Math.Min(n, MaxSpace);
        }

        public static int FreeSlot<TBag>(in TBag bag, int space) where TBag : struct, IItemSlots
        {
            for (int i = 0; i < space; i++) if (bag.Get(i).IsEmpty) return i;
            return -1;
        }

        public static int Used<TBag>(in TBag bag) where TBag : struct, IItemSlots
        {
            int n = 0;
            for (int i = 0; i < bag.Length; i++) if (!bag.Get(i).IsEmpty) n++;
            return n;
        }

        /// <summary>Pick one item up: cores go to the wallet, patterns and looks are learnt, everything else to the first free slot.</summary>
        public static LootResult Add<TBag>(ref TBag bag, ref Wallet wallet, int space, in Item item) where TBag : struct, IItemSlots
        {
            if (item.IsEmpty) return LootResult.NothingThere;
            if (item.Kit || ItemCatalog.Get(item).Type is ItemType.Relic or ItemType.Key) return LootResult.WrongSlot; // raid things stay in the raid
            if (ItemCatalog.Get(item).Type == ItemType.Core) { wallet.AddCores(item.Count); return LootResult.Ok; }
            if (ItemCatalog.Get(item).Type is ItemType.Pattern or ItemType.Look) { Treasure.Learn(ref wallet, in item); return LootResult.Ok; }
            int free = FreeSlot(in bag, space);
            if (free < 0) return LootResult.BagFull;
            bag.Set(free, item);
            return LootResult.Ok;
        }

        /// <summary>Swap two bag slots (or move into an empty one).</summary>
        public static LootResult Move<TBag>(ref TBag bag, int space, int from, int to) where TBag : struct, IItemSlots
        {
            if ((uint)from >= (uint)bag.Length || (uint)to >= (uint)space) return LootResult.WrongSlot;
            Item a = bag.Get(from), b = bag.Get(to);
            if (a.IsEmpty) return LootResult.NothingThere;
            bag.Set(from, b);
            bag.Set(to, a);
            return LootResult.Ok;
        }

        /// <summary>
        /// Wear a bag item. What it replaces takes its place in the bag. A two-hander also frees the left
        /// hand, and a left-hand weapon takes a two-hander off, which can need one more free slot.
        /// </summary>
        public static LootResult Equip<TBag, TGear>(ref TBag bag, ref TGear gear, int from, GearSlot slot, int level)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots
        {
            if ((uint)from >= (uint)bag.Length || slot >= GearSlot.Count) return LootResult.WrongSlot;
            Item item = bag.Get(from);
            if (item.IsEmpty) return LootResult.NothingThere;
            if (item.Kit || !GearRules.Fits(item, slot)) return LootResult.WrongSlot;
            if (item.BaseLevel > level + GearRules.LevelsAhead) return LootResult.LevelTooLow;
            if (GearRules.IsBagSlot(slot)) return EquipBag(ref bag, ref gear, from, slot, item);

            Item old = gear.Get((int)slot);
            if (GearRules.IsWeaponSlot(slot))
            {
                GearSlot other = GearRules.OtherHand(slot);
                Item held = gear.Get((int)other);
                bool clash = !held.IsEmpty && (GearRules.IsMainHand(slot) ? GearRules.IsTwoHanded(item) : GearRules.IsTwoHanded(held));
                if (clash)
                {
                    // One of the two leaves through the slot the new weapon came from, the other needs a free one.
                    if (old.IsEmpty) old = held;
                    else
                    {
                        int free = FreeSlot(in bag, Space(in gear));
                        if (free < 0) return LootResult.BagFull;
                        bag.Set(free, held);
                    }
                    gear.Set((int)other, default);
                }
            }
            bag.Set(from, old);
            item.Bound = true;
            gear.Set((int)slot, item);
            return LootResult.Ok;
        }

        static LootResult EquipBag<TBag, TGear>(ref TBag bag, ref TGear gear, int from, GearSlot slot, Item item)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots
        {
            // The old bag takes the new one's slot, so the count stays the same.
            Item old = gear.Get((int)slot);
            int space = Space(in gear) - BagSpace(old) + BagSpace(item);
            if (Used(in bag) - (old.IsEmpty ? 1 : 0) > space) return LootResult.BagTooSmall;
            bag.Set(from, old);
            item.Bound = true;
            gear.Set((int)slot, item);
            Compact(ref bag, space);
            return LootResult.Ok;
        }

        /// <summary>Take something off into a bag slot (-1 = the first free one).</summary>
        public static LootResult Unequip<TBag, TGear>(ref TBag bag, ref TGear gear, GearSlot slot, int to)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots
        {
            if (slot >= GearSlot.Count) return LootResult.WrongSlot;
            Item item = gear.Get((int)slot);
            if (item.IsEmpty) return LootResult.NothingThere;
            int space = Space(in gear);
            if (GearRules.IsBagSlot(slot))
            {
                space -= BagSpace(item);
                if (Used(in bag) + 1 > space) return LootResult.BagTooSmall;
                gear.Set((int)slot, default);
                Compact(ref bag, space);
                bag.Set(FreeSlot(in bag, space), item);
                return LootResult.Ok;
            }
            if (to < 0 || to >= space || !bag.Get(to).IsEmpty) to = FreeSlot(in bag, space);
            if (to < 0) return LootResult.BagFull;
            gear.Set((int)slot, default);
            bag.Set(to, item);
            return LootResult.Ok;
        }

        /// <summary>Bring items beyond the usable space into free slots. Callers check that they fit.</summary>
        static void Compact<TBag>(ref TBag bag, int space) where TBag : struct, IItemSlots
        {
            for (int i = space; i < bag.Length; i++)
            {
                Item it = bag.Get(i);
                if (it.IsEmpty) continue;
                int free = FreeSlot(in bag, space);
                if (free < 0) return;
                bag.Set(free, it);
                bag.Set(i, default);
            }
        }

        /// <summary>Order the bag: by kind of item, best first.</summary>
        public static void Sort<TBag>(ref TBag bag) where TBag : struct, IItemSlots
        {
            int n = bag.Length;
            for (int i = 1; i < n; i++)
            {
                Item it = bag.Get(i);
                long key = SortKey(it);
                int j = i - 1;
                while (j >= 0 && SortKey(bag.Get(j)) > key) { bag.Set(j + 1, bag.Get(j)); j--; }
                bag.Set(j + 1, it);
            }
        }

        static long SortKey(in Item it)
        {
            if (it.IsEmpty) return long.MaxValue;
            ref readonly var d = ref ItemCatalog.Get(it);
            int group = d.Type switch { ItemType.Weapon => 0, ItemType.Armour => 1 + (int)d.Slot, ItemType.Trinket => 10, _ => 11 };
            return ((long)group << 40) | ((long)(2047 - GearRules.ItemLevel(it)) << 16) | d.Id;
        }

        public static LootResult ToggleKeep<TBag>(ref TBag bag, int at) where TBag : struct, IItemSlots
        {
            if ((uint)at >= (uint)bag.Length) return LootResult.WrongSlot;
            Item it = bag.Get(at);
            if (it.IsEmpty) return LootResult.NothingThere;
            it.Keep = !it.Keep;
            bag.Set(at, it);
            return LootResult.Ok;
        }
    }
}
