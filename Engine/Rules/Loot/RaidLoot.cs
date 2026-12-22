using System;
using Sapien.Abilities;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>What can be searched in an extraction dungeon.</summary>
    public enum RaidSource : byte { Crate, Chest, Reliquary, Creature, Guardian, Fallen, Dropped, Coffin, Desk, Rack, Barrel, Tools, Count }

    /// <summary>
    /// Something to search, shared by everyone inside: first come, first served. Its items are hidden
    /// until somebody has looked at them, one after another, and a rarer thing takes longer to make out.
    /// What has been searched stays searched. Server only: hidden items are never sent anywhere.
    /// </summary>
    public sealed class RaidStash
    {
        public const int MaxItems = 12;

        public RaidSource Source;
        public readonly Item[] Items = new Item[MaxItems];
        /// <summary>Items there were at first, taken ones included.</summary>
        public int Count { get; private set; }
        /// <summary>The first so many have been looked at.</summary>
        public int Seen { get; private set; }
        /// <summary>Ticks still to go on the next one.</summary>
        public int TicksLeft { get; private set; }
        public bool Searched => Seen >= Count;
        /// <summary>The cells it lies in. The height follows from what was in it at first.</summary>
        public RaidGrid Grid { get; private set; }

        // Wide enough for the longest weapon, high enough for the worst that fits in a stash.
        const int Tall = RaidPack.MaxHigh;
        static int WideOf(RaidSource s) => s is RaidSource.Fallen or RaidSource.Guardian or RaidSource.Reliquary or RaidSource.Rack ? 8 : 6;

        /// <summary>Lay things out side by side, the way they will be found.</summary>
        void LayOut()
        {
            int wide = WideOf(Source), high = 4;
            Span<ushort> rows = stackalloc ushort[RaidPack.MaxHigh];
            rows.Clear();
            var all = new RaidGrid(0, MaxItems, wide, Tall);
            for (int i = 0; i < Count; i++)
            {
                Items[i].X = Items[i].Y = 0;
                Items[i].Turned = false;
                if (!RaidPack.FindRoom(rows, in all, ref Items[i])) continue;
                RaidPack.Mark(rows, in Items[i]);
                RaidPack.Shape(in Items[i], Items[i].Turned, out _, out int h);
                high = Math.Max(high, Items[i].Y + h);
            }
            Grid = new RaidGrid(0, MaxItems, wide, high);
        }

        /// <param name="known">Nothing to search: it lies in the open (what somebody put down).</param>
        public void Fill(RaidSource source, ReadOnlySpan<Item> items, bool known = false)
        {
            Source = source;
            Count = Math.Min(items.Length, MaxItems);
            for (int i = 0; i < MaxItems; i++) Items[i] = i < Count ? items[i] : default;
            LayOut();
            Seen = known ? Count : 0;
            TicksLeft = Searched ? 0 : RaidLoot.SearchTicks(Items[0]);
        }

        /// <summary>Add something to a stash that has been searched through. False when it is full.</summary>
        public bool Put(in Item item)
        {
            if (!Searched) return false;
            int at = 0;
            while (at < Count && !Items[at].IsEmpty) at++;
            if (at >= MaxItems) return false;
            Items[at] = item;
            if (at == Count) Seen = ++Count;
            LayOut();
            return true;
        }

        /// <summary>One tick of somebody looking. True when something new came to light.</summary>
        public bool Search()
        {
            if (Searched || --TicksLeft > 0) return false;
            Seen++;
            TicksLeft = Searched ? 0 : RaidLoot.SearchTicks(Items[Seen]);
            return true;
        }

        public bool Emptied
        {
            get
            {
                if (!Searched) return false;
                for (int i = 0; i < Count; i++) if (!Items[i].IsEmpty) return false;
                return true;
            }
        }
    }

    /// <summary>What lies in an extraction dungeon. Deeper floors roll rarer; nothing depends on who is looking.</summary>
    public static class RaidLoot
    {
        // Seconds to make an item out, by rarity, at 60 ticks a second.
        static readonly int[] Ticks = { 24, 36, 60, 96, 150 };

        public static Rarity RarityOf(in Item item)
        {
            ref readonly var d = ref ItemCatalog.Get(item);
            return d.Type is ItemType.Relic or ItemType.Key or ItemType.Round ? d.Rarity : item.Rarity;
        }

        public static int SearchTicks(in Item item) => Ticks[Math.Min((int)RarityOf(in item), Ticks.Length - 1)];

        /// <summary>What a source holds: how many things, how often each kind of thing, how rare. The parts need not add up to 1.</summary>
        readonly struct Table
        {
            public readonly string Name;
            public readonly int Least, Most;
            public readonly float Relic, Weapon, Armour, Pack, Core, Medicine, Luck;
            /// <summary>Chance that a valuable is one of the place's own and not one found anywhere.</summary>
            public readonly float Own;

            public Table(string name, int least, int most, float luck, float relic = 0f, float weapon = 0f, float armour = 0f, float pack = 0f, float core = 0f, float medicine = 0f, float own = 0.75f)
            { Name = name; Least = least; Most = most; Luck = luck; Relic = relic; Weapon = weapon; Armour = armour; Pack = pack; Core = core; Medicine = medicine; Own = own; }

            public float All => Relic + Weapon + Armour + Pack + Core + Medicine;
        }

        static readonly Table[] Tables = Build();

        static Table[] Build()
        {
            var t = new Table[(int)RaidSource.Count];
            t[(int)RaidSource.Crate] = new Table("Crate", 1, 2, 0.8f, relic: 65, weapon: 12, armour: 10, pack: 5, core: 2, medicine: 8);
            t[(int)RaidSource.Barrel] = new Table("Barrel", 1, 2, 0.7f, relic: 80, pack: 3, core: 1, medicine: 16, own: 0.9f);
            t[(int)RaidSource.Tools] = new Table("Tool chest", 1, 3, 0.8f, relic: 68, weapon: 22, pack: 6, core: 4, own: 0.9f);
            t[(int)RaidSource.Coffin] = new Table("Coffin", 1, 3, 1.1f, relic: 74, weapon: 8, armour: 14, core: 4, own: 0.9f);
            t[(int)RaidSource.Desk] = new Table("Desk", 1, 3, 1.4f, relic: 84, core: 4, medicine: 12);
            t[(int)RaidSource.Rack] = new Table("Weapon rack", 1, 3, 1.2f, weapon: 58, armour: 34, pack: 8);
            t[(int)RaidSource.Chest] = new Table("Chest", 2, 4, 1.3f, relic: 58, weapon: 14, armour: 13, pack: 5, core: 6, medicine: 4);
            t[(int)RaidSource.Reliquary] = new Table("Reliquary", 3, 5, 2.2f, relic: 75, weapon: 5, armour: 6, pack: 2, core: 12);
            t[(int)RaidSource.Creature] = new Table("Remains", 0, 1, 0.9f, relic: 44, weapon: 18, armour: 18, pack: 7, core: 3, medicine: 10, own: 0.5f);
            t[(int)RaidSource.Guardian] = new Table("Guardian's hoard", 3, 5, 2.6f, relic: 30, weapon: 20, armour: 18, pack: 7, core: 25, own: 0.5f);
            return t;
        }

        /// <summary>Medicines that can be found, commonest first (each is half as common as the one before).</summary>
        public static ushort[] Medicines = { ItemCatalog.Bandage, ItemCatalog.Salve, ItemCatalog.SurgeonsRoll, ItemCatalog.NumbingDraught, ItemCatalog.PhysicsChest };

        /// <summary>Extra luck a floor down, and behind a locked door.</summary>
        const float LuckPerFloor = 0.35f, LockedLuck = 1.6f;

        static float LuckOf(in RaidSpot spot) => Tables[(int)spot.Source].Luck * (1f + LuckPerFloor * spot.Floor) * (spot.Locked ? LockedLuck : 1f);

        /// <summary>Name of the table a spot rolls on ("" for what is not rolled).</summary>
        public static string TableName(RaidSource source) => (uint)source < (uint)Tables.Length ? Tables[(int)source].Name ?? "" : "";

        /// <summary>
        /// Chance that at least one thing of each rarity is found at a spot, its own chance to be there
        /// included. <paramref name="chances"/> holds one number per <see cref="Rarity"/>.
        /// </summary>
        public static void Preview(in RaidSpot spot, Span<float> chances)
        {
            chances.Clear();
            Table t = Tables[(int)spot.Source];
            if (t.Name == null) return;
            // Medicine has a rarity of its own, by item; relics, packs and kit follow the odds.
            float all = t.All, core = t.Core / all, medicine = Medicines.Length > 0 ? t.Medicine / all : 0f, rest = 1f - core - medicine;
            Span<float> odds = stackalloc float[(int)Rarity.Legendary + 1];
            LootRoller.Odds(LuckOf(in spot), odds);
            for (int r = 0; r < odds.Length && r < chances.Length; r++)
            {
                float p = rest * odds[r] + (r == (int)Rarity.Rare ? core : 0f);
                float half = 1f, whole = 0f;
                for (int i = 0; i < Medicines.Length; i++) whole += half *= 0.5f;
                half = 1f;
                for (int i = 0; i < Medicines.Length; i++) { half *= 0.5f; if ((int)ItemCatalog.Get(Medicines[i]).Rarity == r) p += medicine * half / whole; }
                float none = 0f;
                for (int n = t.Least; n <= t.Most; n++) none += MathF.Pow(1f - p, n);
                none /= t.Most - t.Least + 1;
                if (r == (int)Rarity.Epic) none *= Treasure.NoneOdds(spot.Source, spot.Floor);
                chances[r] = (1f - none) * Math.Min(1f, spot.Chance);
            }
        }

        /// <summary>Fill <paramref name="loot"/> (at least <see cref="RaidStash.MaxItems"/> long). Returns how many. <paramref name="night"/>: luck of the night (<see cref="NightRules.LuckOf"/>).
        /// <paramref name="of"/>: whose remains they are; arms and armour are then the ones that were seen on it (<see cref="FoeKit"/>), as often as on anybody, and who had none leaves something else.</summary>
        public static int Roll(ref LootRng rng, in RaidSpot spot, Span<Item> loot, float night = 1f, MobKind of = MobKind.None)
        {
            Table t = Tables[(int)spot.Source];
            if (t.Name == null) return 0;
            FoeKit worn = FoeKit.Of(of);
            float luck = LuckOf(in spot) * night, all = t.All;
            int n = t.Least + rng.Below(t.Most - t.Least + 1);
            for (int i = 0; i < n; i++)
            {
                float r = rng.Unit() * all;
                if ((r -= t.Core) < 0f) loot[i] = Item.Stack(ItemCatalog.EmberCore, 1, Rarity.Rare);
                else if ((r -= t.Weapon) < 0f && (of == MobKind.None || spot.Source == RaidSource.Guardian || worn.Weapon != WeaponKind.Unarmed))
                    loot[i] = RollKit(ref rng, luck, ItemCatalog.WeaponId(worn.Weapon != WeaponKind.Unarmed ? worn.Weapon : (WeaponKind)(1 + rng.Below((int)WeaponCatalog.LastCommon))), false);
                else if (r < 0f) loot[i] = RollRelic(ref rng, luck, rng.Chance(t.Own) ? 1 << (int)spot.Place : ~0);
                else if ((r -= t.Armour) < 0f && worn.Armour) loot[i] = RollKit(ref rng, luck, worn.Piece(ref rng), true);
                else if (r < 0f && of != MobKind.None) loot[i] = RollRelic(ref rng, luck, rng.Chance(t.Own) ? 1 << (int)spot.Place : ~0);
                else if (r < 0f) loot[i] = RollKit(ref rng, luck, ItemCatalog.ArmourId((ArmourSet)rng.Below((int)ArmourSet.Count), rng.Chance(0.5f) ? GearSlot.Head : GearSlot.Chest), true);
                else if ((r -= t.Pack) < 0f) loot[i] = RaidRules.NewKit(ItemCatalog.FieldPack, LootRoller.RollRarity(ref rng, luck));
                else if ((r -= t.Medicine) < 0f && Medicines.Length > 0) loot[i] = RollMedicine(ref rng);
                else loot[i] = RollRelic(ref rng, luck, rng.Chance(t.Own) ? 1 << (int)spot.Place : ~0);
            }
            return Treasure.AddTo(ref rng, spot.Source, spot.Floor, loot, n);
        }

        static Item RollMedicine(ref LootRng rng)
        {
            int i = 0;
            while (i < Medicines.Length - 1 && rng.Chance(0.5f)) i++;
            // Often somebody has used it before.
            Item it = Wounds.New(Medicines[i]);
            it.Count = 1 + rng.Below(it.Count);
            return it;
        }

        /// <summary>A valuable: how rare it is comes first, then one of the place's own of that rarity, or any when it has none.</summary>
        static Item RollRelic(ref LootRng rng, float luck, int places)
        {
            Rarity want = LootRoller.RollRarity(ref rng, luck);
            for (; ; places = ~0)
            {
                int fits = 0;
                for (int i = 0; i < ItemCatalog.RelicCount; i++) if (Fits(i, want, places)) fits++;
                if (fits == 0 && places != ~0) continue;
                int pick = rng.Below(fits);
                for (int i = 0; i < ItemCatalog.RelicCount; i++) if (Fits(i, want, places) && pick-- == 0) return Item.Stack(ItemCatalog.RelicId(i), 1);
                return Item.Stack(ItemCatalog.RelicId(0), 1);
            }
        }

        static bool Fits(int relic, Rarity want, int places) => ItemCatalog.Get(ItemCatalog.RelicId(relic)).Rarity == want && (ItemCatalog.PlacesOf(relic) & places) != 0;

        static Item RollKit(ref LootRng rng, float luck, ushort def, bool armour)
        {
            Rarity r = LootRoller.RollRarity(ref rng, luck);
            return RaidRules.NewKit(def, r, r >= Rarity.Rare ? TraitCatalog.Roll(ref rng, armour) : Trait.None);
        }
    }
}
