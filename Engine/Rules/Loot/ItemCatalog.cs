using System;
using Sapien.Abilities;

namespace Sapien.Loot
{
    public enum ItemType : byte { None, Armour, Weapon, Trinket, Bag, Core, Pack, Relic, Key, Medicine, Round, Tag, Pattern = 20, Look = 21 }

    /// <summary>Worn slots (stable order: it is the index into the replicated gear).</summary>
    public enum GearSlot : byte
    {
        Head, Shoulders, Chest, Arms, Legs, Boots,
        TrinketA, TrinketB,
        Bag,
        /// <summary>Weapon set 1, right and left hand.</summary>
        MainA, OffA,
        /// <summary>Weapon set 2, right and left hand.</summary>
        MainB, OffB,
        /// <summary>Three more bags beside <see cref="Bag"/>.</summary>
        BagB, BagC, BagD,
        Count,
    }

    /// <summary>The armour sets being made (looks only: a set never changes the numbers).</summary>
    public enum ArmourSet : byte { Bone, Geode, Paladin, Dragonscale, Alchemist, Count }

    /// <summary>What every copy of an item shares.</summary>
    public readonly struct ItemDef
    {
        public readonly ushort Id;
        public readonly string Name;
        public readonly ItemType Type;
        /// <summary>Armour only: where it is worn.</summary>
        public readonly GearSlot Slot;
        /// <summary>Weapons only.</summary>
        public readonly WeaponKind Weapon;
        /// <summary>Armour only: which look it has.</summary>
        public readonly ArmourSet Set;
        /// <summary>Cells it covers in a raid pack.</summary>
        public readonly byte Wide, High;
        /// <summary>Relics only: raid rank points for carrying it out.</summary>
        public readonly ushort Worth;
        /// <summary>Relics, keys and medicine: how rare it is.</summary>
        public readonly Rarity Rarity;

        public ItemDef(ushort id, string name, ItemType type, GearSlot slot = GearSlot.Count, WeaponKind weapon = WeaponKind.Unarmed, ArmourSet set = ArmourSet.Count,
            int wide = 1, int high = 1, int worth = 0, Rarity rarity = Rarity.Common)
        {
            Id = id; Name = name; Type = type; Slot = slot; Weapon = weapon; Set = set;
            Wide = (byte)wide; High = (byte)high; Worth = (ushort)worth; Rarity = rarity;
        }

        /// <summary>Has an item level and can be worn, upgraded and salvaged.</summary>
        public bool IsGear => Type is ItemType.Armour or ItemType.Weapon or ItemType.Trinket;
        public bool IsWorn => IsGear || Type == ItemType.Bag;
    }

    /// <summary>Every item in the game. Ids are stable: they are stored inside items.</summary>
    public static class ItemCatalog
    {
        const int WeaponBase = 10, TrinketBase = 40, ArmourBase = 100;
        public const ushort Satchel = 50;
        public const ushort EmberCore = 60;
        public const ushort FieldPack = 70;
        /// <summary>Stands for a thing in a container that nobody has made out yet: only its size is known (<see cref="Unknown"/>).</summary>
        public const ushort UnknownThing = 71;
        const int KeyBase = 72, RelicBase = 80, MoreRelics = 160, LookBase = 200;
        /// <summary>Teaches the trait it carries (<see cref="Treasure"/>). Looks follow it, by number.</summary>
        public const ushort Pattern = LookBase;
        public const int ArmourSlots = 6;
        /// <summary>Raid medicine: what each does is in <see cref="Wounds"/>.</summary>
        public const ushort Bandage = 90, Salve = 91, SurgeonsRoll = 92, PhysicsChest = 93, NumbingDraught = 94;
        /// <summary>Special rounds (<see cref="RaidRound"/>), a trial.</summary>
        public const ushort GraveSalt = 95, ArmourersNails = 96, BarbedRounds = 97;

        /// <summary>The prize of a run (<see cref="Sapien.Loot.SaintsHand"/>), and what is left of somebody's name (<see cref="LeadTags"/>).</summary>
        public const ushort SaintsHand = 98, LeadTag = 99;

        static readonly string[] TrinketNames = { "Lodestone Charm", "Hollow Compass", "Ink Phial", "Lantern Shard" };
        // Keys of the extraction dungeons: found inside, carried out if not used, broken by the lock they open.
        static readonly string[] KeyNames = { "Treasury Key", "Master's Key", "Smugglers' Key", "Scriptorium Key", "Physician's Key", "Mint Key" };
        static readonly string[] SetNames = { "Bone", "Geode", "Paladin", "Dragonscale", "Alchemist" };
        static readonly string[] PieceNames = { "Helm", "Pauldrons", "Cuirass", "Gauntlets", "Greaves", "Boots" };

        // Bigger relics are worth more per cell, so a full pack is a choice and not a sum.
        const int Crypts = 1 << (int)RaidPlace.Crypts, Works = 1 << (int)RaidPlace.Works, Water = 1 << (int)RaidPlace.Water, Town = 1 << (int)RaidPlace.Town, Any = 1 << (int)RaidPlace.Count;
        static readonly (string name, int wide, int high, int worth, Rarity rarity, int places)[] Relics =
        {
            ("Ink-Stained Coin", 1, 1, 8, Rarity.Common, Any),
            ("Silver Censer", 1, 2, 20, Rarity.Common, Crypts),
            ("Painted Icon", 1, 2, 32, Rarity.Uncommon, Crypts),
            ("Lacquered Casket", 2, 2, 76, Rarity.Uncommon, Any),
            ("Moth in Amber", 1, 1, 34, Rarity.Rare, Any),
            ("Star Chart", 3, 1, 96, Rarity.Rare, Any),
            ("Gilt Reliquary", 2, 3, 260, Rarity.Epic, Crypts),
            ("Sleeper's Mask", 2, 2, 210, Rarity.Epic, Any),
            ("Sunken Crown", 3, 2, 480, Rarity.Legendary, Water | Town),
            ("Pilgrim's Badge", 1, 1, 7, Rarity.Common, Crypts),
            ("Altar Candlestick", 1, 2, 33, Rarity.Uncommon, Crypts),
            ("Bishop's Ring", 1, 1, 36, Rarity.Rare, Crypts),
            ("Chained Psalter", 2, 2, 142, Rarity.Rare, Crypts),
            ("Processional Cross", 1, 3, 150, Rarity.Epic, Crypts),
            ("Crown of the First Bishop", 2, 2, 320, Rarity.Legendary, Crypts),
            ("Coffin Nails", 1, 1, 6, Rarity.Common, Works),
            ("Bell-Metal Ingot", 2, 1, 19, Rarity.Common, Works),
            ("Sealed Contract", 1, 1, 15, Rarity.Uncommon, Works),
            ("Mason's Compass", 1, 2, 31, Rarity.Uncommon, Works),
            ("Phial of Quicksilver", 1, 1, 33, Rarity.Rare, Works),
            ("Plague Mask", 2, 2, 140, Rarity.Rare, Works),
            ("Founder's Hammer", 1, 3, 148, Rarity.Epic, Works),
            ("Heart of the Great Bell", 2, 2, 315, Rarity.Legendary, Works),
            ("Tarred Rope", 2, 1, 16, Rarity.Common, Water),
            ("Salt Block", 2, 2, 40, Rarity.Common, Water),
            ("Ship's Lantern", 1, 2, 31, Rarity.Uncommon, Water),
            ("Smuggled Silk", 2, 1, 34, Rarity.Uncommon, Water),
            ("String of Pearls", 1, 1, 35, Rarity.Rare, Water),
            ("Sealed Brandy", 2, 2, 138, Rarity.Rare, Water),
            ("Drowned Captain's Log", 1, 2, 94, Rarity.Epic, Water),
            ("Clay Token", 1, 1, 8, Rarity.Common, Town),
            ("Bronze Lamp", 2, 1, 19, Rarity.Common, Town),
            ("Painted Tile", 1, 1, 16, Rarity.Uncommon, Town),
            ("Glass Fish", 1, 1, 35, Rarity.Rare, Town),
            ("Bronze Mirror", 1, 2, 70, Rarity.Rare, Town),
            ("Die of the First Mint", 1, 1, 46, Rarity.Epic, Town),
            ("Idol Without a Face", 2, 2, 215, Rarity.Epic, Town),
            ("Gold Laurel", 2, 1, 155, Rarity.Legendary, Town),
        };

        // Cells of a weapon, by kind.
        static readonly (int wide, int high)[] WeaponSize =
            { (1, 1), (5, 2), (2, 1), (5, 2), (4, 1), (2, 1), (5, 1), (3, 2), (5, 1), (2, 1), (5, 2) };
        static readonly (int wide, int high)[] ArmourSize = { (2, 2), (3, 2), (3, 3), (2, 2), (2, 3), (2, 2) };

        static readonly ItemDef[] ById = Build();

        public static int TrinketCount => TrinketNames.Length;
        public static int RelicCount => Relics.Length;
        public static int KeyCount => KeyNames.Length;

        static ItemDef[] Build()
        {
            var t = new ItemDef[LookBase + LookCatalog.Max + 1];
            void Add(ItemDef d)
            {
                if (t[d.Id].Id != 0) throw new InvalidOperationException($"item id {d.Id} used twice");
                t[d.Id] = d;
            }
            for (var k = WeaponKind.Longbow; k < WeaponKind.Count; k++)
            {
                string n = WeaponCatalog.Get(k).Name;
                Add(new ItemDef(WeaponId(k), char.ToUpperInvariant(n[0]) + n.Substring(1), ItemType.Weapon, weapon: k,
                    wide: WeaponSize[(int)k].wide, high: WeaponSize[(int)k].high));
            }
            for (int i = 0; i < TrinketNames.Length; i++) Add(new ItemDef(TrinketId(i), TrinketNames[i], ItemType.Trinket));
            for (var s = ArmourSet.Bone; s < ArmourSet.Count; s++)
                for (int p = 0; p < ArmourSlots; p++)
                    Add(new ItemDef(ArmourId(s, (GearSlot)p), $"{SetNames[(int)s]} {PieceNames[p]}", ItemType.Armour, (GearSlot)p, set: s,
                        wide: ArmourSize[p].wide, high: ArmourSize[p].high));
            Add(new ItemDef(Satchel, "Satchel", ItemType.Bag, GearSlot.Bag));
            Add(new ItemDef(EmberCore, "Ember Core", ItemType.Core));
            Add(new ItemDef(FieldPack, "Field Pack", ItemType.Pack, GearSlot.Bag, wide: 3, high: 4));
            for (int i = 0; i < KeyNames.Length; i++) Add(new ItemDef(KeyId(i), KeyNames[i], ItemType.Key, rarity: Rarity.Rare));
            Add(new ItemDef(UnknownThing, "Unknown", ItemType.None));
            Add(new ItemDef(Bandage, "Linen Bandage", ItemType.Medicine));
            Add(new ItemDef(Salve, "Comfrey Salve", ItemType.Medicine, rarity: Rarity.Uncommon));
            Add(new ItemDef(SurgeonsRoll, "Surgeon's Roll", ItemType.Medicine, wide: 2, rarity: Rarity.Rare));
            Add(new ItemDef(PhysicsChest, "Physician's Chest", ItemType.Medicine, wide: 2, high: 2, rarity: Rarity.Epic));
            Add(new ItemDef(NumbingDraught, "Numbing Draught", ItemType.Medicine, rarity: Rarity.Rare));
            Add(new ItemDef(Pattern, "Pattern", ItemType.Pattern));
            foreach (ref readonly var l in LookCatalog.All) Add(new ItemDef(LookId(l.Id), l.Kind == LookKind.Weapon ? l.Name + " Lacquer" : l.Name + " in a Jar", ItemType.Look));
            Add(new ItemDef(GraveSalt, "Grave Salt", ItemType.Round, rarity: Rarity.Uncommon));
            Add(new ItemDef(ArmourersNails, "Armourer's Nails", ItemType.Round, rarity: Rarity.Rare));
            Add(new ItemDef(BarbedRounds, "Barbs", ItemType.Round, rarity: Rarity.Rare));
            // Never rolled: neither belongs to any place.
            Add(new ItemDef(SaintsHand, "The Saint's Hand", ItemType.Relic, wide: 2, high: 2, worth: Sapien.Loot.SaintsHand.Worth, rarity: Rarity.Legendary));
            Add(new ItemDef(LeadTag, "Lead Tag", ItemType.Tag));
            for (int i = 0; i < Relics.Length; i++)
                Add(new ItemDef(RelicId(i), Relics[i].name, ItemType.Relic, wide: Relics[i].wide, high: Relics[i].high, worth: Relics[i].worth, rarity: Relics[i].rarity));
            return t;
        }

        public static ushort WeaponId(WeaponKind kind) => (ushort)(WeaponBase + (int)kind);
        public static ushort TrinketId(int i) => (ushort)(TrinketBase + i);
        public static ushort KeyId(int i) => (ushort)(KeyBase + i);
        /// <summary>The first nine valuables were numbered before the rest.</summary>
        public static ushort RelicId(int i) => (ushort)(i < 9 ? RelicBase + i : MoreRelics + i - 9);
        /// <summary>Which of the valuables this is.</summary>
        public static int RelicIndex(ushort id) => id >= MoreRelics ? id - MoreRelics + 9 : id - RelicBase;
        /// <summary>The kinds of place a valuable belongs to, one bit per <see cref="RaidPlace"/>; one that is found anywhere belongs to none.</summary>
        public static int PlacesOf(int relic) => Relics[relic].places;
        public static ushort LookId(int look) => (ushort)(LookBase + look);
        /// <summary>The look a thing of type <see cref="ItemType.Look"/> teaches.</summary>
        public static int LookOf(ushort id) => id - LookBase;
        public static ushort ArmourId(ArmourSet set, GearSlot slot) => (ushort)(ArmourBase + (int)set * 10 + (int)slot);

        /// <summary>The definition, or a default one (<see cref="ItemType.None"/>) for an unknown id.</summary>
        public static ref readonly ItemDef Get(ushort id) => ref ById[id < ById.Length ? id : 0];
        public static ref readonly ItemDef Get(in Item item) => ref Get(item.Def);

        /// <summary>What a client may know of a thing before it has been searched: where it lies and how big it is.</summary>
        public static Item Unknown(in Item real)
        {
            ref readonly var d = ref Get(real);
            return new Item { Def = UnknownThing, X = real.X, Y = real.Y, Turned = real.Turned, Count = d.Wide * 8 + d.High };
        }

        /// <summary>"Skyborn Paladin Helm". Allocates: for text that is being shown, not per frame.</summary>
        public static string Name(in Item item)
        {
            string n = Get(item).Name ?? "";
            return item.Trait == Trait.None ? n : $"{TraitCatalog.Get(item.Trait).Name} {n}";
        }
    }
}
