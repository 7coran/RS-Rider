namespace Sapien.Loot
{
    /// <summary>How special an item is. Each step up starts 12 item levels higher; Rare and above carry a trait.</summary>
    public enum Rarity : byte { Common, Uncommon, Rare, Epic, Legendary, Count }

    /// <summary>
    /// One item, packed into 64 bits so an inventory slot is a single replicated field and a move is a
    /// single write. Everything else about it (name, slot, weapon type) is looked up by
    /// <see cref="Def"/> in <see cref="ItemCatalog"/>. The default value is "no item".
    /// </summary>
    public struct Item : System.IEquatable<Item>
    {
        public ulong Bits;

        public Item(ulong bits) { Bits = bits; }

        // Layout (bit offset, width). 9 bits are still free at the top.
        const int DefAt = 0, DefW = 12;
        const int LevelAt = 12, LevelW = 7;
        const int RarityAt = 19, RarityW = 3;
        const int StepAt = 22, StepW = 3;
        const int TraitAt = 25, TraitW = 6;
        const int CountAt = 31, CountW = 8;
        const int KeepAt = 39;
        const int BoundAt = 40;
        const int KitAt = 41;
        const int XAt = 42, XW = 4;
        const int YAt = 46, YW = 7;
        const int TurnedAt = 53;
        const int InsuredAt = 54;

        public const int MaxCount = (1 << CountW) - 1;

        public readonly bool IsEmpty => Def == 0;

        /// <summary>Catalogue id; 0 = empty.</summary>
        public ushort Def { readonly get => (ushort)Read(DefAt, DefW); set => Write(DefAt, DefW, value); }
        /// <summary>The character level the item was made for (5 item levels each).</summary>
        public int BaseLevel { readonly get => Read(LevelAt, LevelW); set => Write(LevelAt, LevelW, value); }
        public Rarity Rarity { readonly get => (Rarity)Read(RarityAt, RarityW); set => Write(RarityAt, RarityW, (int)value); }
        /// <summary>Times tempered, 0 to <see cref="GearRules.MaxStep"/>.</summary>
        public int Step { readonly get => Read(StepAt, StepW); set => Write(StepAt, StepW, value); }
        public Trait Trait { readonly get => (Trait)Read(TraitAt, TraitW); set => Write(TraitAt, TraitW, (int)value); }
        /// <summary>Stack size (1 for gear).</summary>
        public int Count { readonly get => Read(CountAt, CountW); set => Write(CountAt, CountW, value); }
        /// <summary>Marked by the player: never salvaged or fed to another item.</summary>
        public bool Keep { readonly get => Read(KeepAt, 1) != 0; set => Write(KeepAt, 1, value ? 1 : 0); }
        /// <summary>Belongs to this player for good (set when equipped or upgraded): never traded or sold, but their other characters may have it from the bank.</summary>
        public bool Bound { readonly get => Read(BoundAt, 1) != 0; set => Write(BoundAt, 1, value ? 1 : 0); }


        /// <summary>Raid kit: works only inside extraction dungeons and never mixes with main gear.</summary>
        public bool Kit { readonly get => Read(KitAt, 1) != 0; set => Write(KitAt, 1, value ? 1 : 0); }
        /// <summary>Free kit lent for one run: gone when the run ends, and nobody else can loot it.</summary>
        public readonly bool Loan => Kit && Bound;
        /// <summary>Left column and top row in a grid (raid pack, pouch, pockets, Locker, container).</summary>
        public int X { readonly get => Read(XAt, XW); set => Write(XAt, XW, value); }
        public int Y { readonly get => Read(YAt, YW); set => Write(YAt, YW, value); }
        /// <summary>Lies a quarter turn round in its grid.</summary>
        public bool Turned { readonly get => Read(TurnedAt, 1) != 0; set => Write(TurnedAt, 1, value ? 1 : 0); }

        /// <summary>Comes back to its owner's Locker if they fall with it and nobody takes it (<see cref="RaidShop"/>).</summary>
        public bool Insured { readonly get => Read(InsuredAt, 1) != 0; set => Write(InsuredAt, 1, value ? 1 : 0); }

        public static Item Gear(ushort def, int level, Rarity rarity = Rarity.Common, Trait trait = Trait.None) =>
            new Item { Def = def, BaseLevel = level, Rarity = rarity, Trait = trait, Count = 1 };

        public static Item Stack(ushort def, int count, Rarity rarity = Rarity.Common) =>
            new Item { Def = def, Count = count, Rarity = rarity };

        readonly int Read(int at, int width) => (int)((Bits >> at) & ((1UL << width) - 1));

        void Write(int at, int width, int value)
        {
            ulong mask = ((1UL << width) - 1) << at;
            Bits = (Bits & ~mask) | (((ulong)(uint)value << at) & mask);
        }

        public readonly bool Equals(Item other) => Bits == other.Bits;
        public override readonly bool Equals(object obj) => obj is Item i && i.Bits == Bits;
        public override readonly int GetHashCode() => Bits.GetHashCode();
        public static bool operator ==(Item a, Item b) => a.Bits == b.Bits;
        public static bool operator !=(Item a, Item b) => a.Bits != b.Bits;
        public override readonly string ToString() => IsEmpty ? "(empty)" : $"{ItemCatalog.Name(this)} [{GearRules.ItemLevel(this)}]";
    }

    /// <summary>
    /// A row of item slots. Implemented by plain structs (spelled-out fields) because replicated
    /// components cannot hold arrays; every inventory rule is written once against this.
    /// Slots are stable: taking an item leaves a hole, so a second click never lands on a neighbour.
    /// </summary>
    public interface IItemSlots
    {
        int Length { get; }
        Item Get(int index);
        void Set(int index, Item item);
    }
}
