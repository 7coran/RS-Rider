using System;
using Sapien.Abilities;

namespace Sapien.Loot
{
    /// <summary>
    /// Raid kit and raid rank. Kit works only inside extraction dungeons, where character level and main
    /// gear count for nothing: everyone starts equal and the best kit adds a quarter, so a full Locker
    /// is comfort and not a wall. Kit never carries a level, so nothing stored goes out of date.
    /// </summary>
    public static class RaidRules
    {
        /// <summary>Most the best kit adds to damage, and to health.</summary>
        public const float Edge = 0.25f;
        const float PerRarity = Edge / (int)Rarity.Legendary;
        /// <summary>Share of the health bonus from the body armour; the helm gives the rest.</summary>
        const float BodyShare = 0.6f;
        public const int BaseHealth = 100;
        /// <summary>Chance that a piece of kit is ruined when its owner dies, so gear keeps leaving the game.</summary>
        public const float RuinedOnDeath = 1f / 3f;
        /// <summary>Share of what was done that still counts towards rank after dying.</summary>
        public const float KeptOnDeath = 0.5f;
        public const int SearchPoints = 4, KillPoints = 5, GuardianPoints = 40;
        /// <summary>For getting out alive from a run that was one (<see cref="TaskRules.RealRun"/>).</summary>
        public const int SurvivePoints = 30;

        /// <summary>Kit is a helm, body armour, a pack and the two weapon sets: few pieces, each one felt.</summary>
        public static bool Fits(in Item item, GearSlot slot)
        {
            if (!item.Kit) return false;
            if (ItemCatalog.Get(item).Type == ItemType.Pack) return slot == GearSlot.Bag;
            return IsKitSlot(slot) && slot != GearSlot.Bag && GearRules.Fits(in item, slot);
        }

        public static bool IsKitSlot(GearSlot s) => s is GearSlot.Head or GearSlot.Chest or GearSlot.Bag || GearRules.IsWeaponSlot(s);

        static float Bonus(in Item it) => it.IsEmpty ? 0f : PerRarity * (int)it.Rarity;

        /// <summary>Multiplier on damage and healing with a weapon set in hand.</summary>
        public static float Damage<T>(in T kit, int set) where T : struct, IItemSlots
        {
            Item m = kit.Get((int)GearRules.MainOf(set)), o = kit.Get((int)GearRules.OffOf(set));
            if (GearRules.IsTwoHanded(in m)) return 1f + Bonus(in m);
            // Two one-handers share the bonus; one alone brings most of it.
            if (m.IsEmpty || o.IsEmpty) return 1f + 0.75f * (Bonus(in m) + Bonus(in o));
            return 1f + 0.5f * (Bonus(in m) + Bonus(in o));
        }

        public static float Health<T>(in T kit) where T : struct, IItemSlots =>
            1f + BodyShare * Bonus(kit.Get((int)GearSlot.Chest)) + (1f - BodyShare) * Bonus(kit.Get((int)GearSlot.Head));

        public static int MaxHealth<T>(in T kit) where T : struct, IItemSlots => (int)Math.Round(BaseHealth * Health(in kit));

        // ------------------------------------------------------------------ raid rank

        public const int MaxRank = 20;

        /// <summary>Points from one rank to the next.</summary>
        public static int ToNext(int rank) => 150 + 75 * rank;

        public static int Rank(int points)
        {
            int r = 0;
            while (r < MaxRank && points >= ToNext(r)) points -= ToNext(r++);
            return r;
        }

        /// <summary>How far into the current rank, 0 to 1.</summary>
        public static float RankProgress(int points)
        {
            int r = 0;
            while (r < MaxRank && points >= ToNext(r)) points -= ToNext(r++);
            return r >= MaxRank ? 1f : points / (float)ToNext(r);
        }

        /// <summary>The pouch keeps what is in it through a death: 2 by 2 cells at first, 4 by 3 at rank 16. It only ever grows, so nothing in it has to move.</summary>
        public static void PouchSpace(int rank, out int wide, out int high)
        {
            wide = rank >= 16 ? 4 : rank >= 5 ? 3 : 2;
            high = rank >= 10 ? 3 : 2;
        }

        public const int PouchSlots = 12, PocketSlots = 4;
        /// <summary>Things a Locker can hold, however many cells it has.</summary>
        public const int MaxLocker = 128;
        public const int LockerWide = 10;
        /// <summary>Rows of the Locker: 28, one more for every rank and a few at some (<see cref="RankRewards"/>), and those of the player's home or guild house (<c>HousePerks.LockerRows</c>).</summary>
        public static int LockerRows(int rank, int house = 0) => 28 + rank + RankRewards.ExtraRows(rank) + house;

        public static Rarity LoanRarity(int rank) => rank >= 8 ? Rarity.Uncommon : Rarity.Common;

        /// <summary>
        /// Free kit for one run: the weapons the character normally carries, a helm and body armour. It
        /// fills only the empty places, so own kit and loan kit mix.
        /// </summary>
        public static void Lend<TKit, TGear>(ref TKit kit, in TGear gear, int rank) where TKit : struct, IItemSlots where TGear : struct, IItemSlots
        {
            Rarity r = LoanRarity(rank);
            LendOne(ref kit, GearSlot.Head, ItemCatalog.ArmourId(ArmourSet.Bone, GearSlot.Head), r);
            LendOne(ref kit, GearSlot.Chest, ItemCatalog.ArmourId(ArmourSet.Bone, GearSlot.Chest), r);
            for (int set = 0; set < 2; set++)
            {
                GearSlot main = GearRules.MainOf(set), off = GearRules.OffOf(set);
                if (!kit.Get((int)main).IsEmpty || !kit.Get((int)off).IsEmpty) continue;
                WeaponKind m = GearRules.Weapon(gear.Get((int)main)), o = GearRules.Weapon(gear.Get((int)off));
                if (set == 0 && m == WeaponKind.Unarmed && o == WeaponKind.Unarmed) m = WeaponKind.Sword;
                if (m != WeaponKind.Unarmed) LendOne(ref kit, main, ItemCatalog.WeaponId(m), r);
                if (o != WeaponKind.Unarmed) LendOne(ref kit, off, ItemCatalog.WeaponId(o), r);
            }
        }

        /// <summary>A bandage and a salve for the pockets of whoever brings no medicine at all.</summary>
        public static void LendMedicine<TPack, TPouch>(in TPack pack, ref TPouch pouch) where TPack : struct, IItemSlots where TPouch : struct, IItemSlots
        {
            for (int i = 0; i < pack.Length; i++) if (ItemCatalog.Get(pack.Get(i)).Type == ItemType.Medicine) return;
            for (int i = 0; i < pouch.Length; i++) if (ItemCatalog.Get(pouch.Get(i)).Type == ItemType.Medicine) return;
            RaidGrid pockets = RaidDesk.PocketGrid;
            Item bandage = Wounds.New(ItemCatalog.Bandage, 1), salve = Wounds.New(ItemCatalog.Salve, 1);
            bandage.Bound = salve.Bound = true;
            RaidPack.Add(ref pouch, in pockets, bandage);
            RaidPack.Add(ref pouch, in pockets, salve);
        }

        static void LendOne<TKit>(ref TKit kit, GearSlot slot, ushort def, Rarity r) where TKit : struct, IItemSlots
        {
            if (!kit.Get((int)slot).IsEmpty) return;
            Item it = NewKit(def, r);
            it.Bound = true;
            kit.Set((int)slot, it);
        }

        public static Item NewKit(ushort def, Rarity rarity, Trait trait = Trait.None) =>
            new Item { Def = def, Rarity = rarity, Trait = trait, Count = 1, Kit = true };

        // ------------------------------------------------------------------ how a run ends

        /// <summary>
        /// The player died inside. Everything worn and packed drops, except that loan kit vanishes and a
        /// third of the kit is ruined. The pouch is untouched, the pockets are not. Returns how many items lie
        /// on the ground.
        /// </summary>
        public static int Die<TKit, TPack, TPouch>(ref LootRng rng, ref TKit kit, ref TPack pack, ref TPouch pouch, Span<Item> dropped)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots
        {
            int n = 0;
            for (int i = 0; i < kit.Length; i++) { Drop(ref rng, kit.Get(i), dropped, ref n); kit.Set(i, default); }
            for (int i = 0; i < pack.Length; i++) { Drop(ref rng, pack.Get(i), dropped, ref n); pack.Set(i, default); }
            for (int i = PouchSlots; i < pouch.Length; i++) { Drop(ref rng, pouch.Get(i), dropped, ref n); pouch.Set(i, default); }
            return n;
        }

        static void Drop(ref LootRng rng, Item it, Span<Item> dropped, ref int n)
        {
            if (it.IsEmpty || it.Loan) return;
            if (it.Kit && rng.Chance(RuinedOnDeath)) return;
            if (n < dropped.Length) dropped[n++] = it;
        }

        /// <summary>
        /// Treasure changes hands on the way out: relics become rank points, cores go to the wallet, patterns and
        /// looks are learnt (one that was known is worth points instead).
        /// Kit stays where it is, waiting for a Locker. Returns the points.
        /// </summary>
        public static int HandIn<T>(ref T slots, ref Wallet wallet, int rank = 0) where T : struct, IItemSlots
        {
            int points = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                Item it = slots.Get(i);
                ref readonly var d = ref ItemCatalog.Get(it);
                if (d.Type == ItemType.Relic) points += d.Worth;
                else if (d.Type == ItemType.Core) wallet.AddCores(it.Count);
                else if (d.Type == ItemType.Pattern) { if ((RankRewards.Patterns(rank) & Treasure.Bit(it.Trait)) != 0 || !Treasure.Learn(ref wallet, in it)) points += Treasure.KnownPattern; }
                else if (d.Type == ItemType.Look) { if ((RankRewards.Looks(rank) & LookCatalog.Bit(ItemCatalog.LookOf(d.Id))) != 0 || !Treasure.Learn(ref wallet, in it)) points += Treasure.KnownLook; }
                else continue;
                slots.Set(i, default);
            }
            return points;
        }

        /// <summary>Treasure among these things, for what a run is worth to the player's house.</summary>
        public static int CountTreasure<T>(in T slots) where T : struct, IItemSlots
        {
            int n = 0;
            for (int i = 0; i < slots.Length; i++) if (ItemCatalog.Get(slots.Get(i)).Type is ItemType.Relic or ItemType.Core or ItemType.Pattern or ItemType.Look) n++;
            return n;
        }

        /// <summary>Loan kit goes back when a run ends.</summary>
        public static void ReturnLoans<T>(ref T slots) where T : struct, IItemSlots
        {
            for (int i = 0; i < slots.Length; i++) if (slots.Get(i).Loan) slots.Set(i, default);
        }
    }
}
