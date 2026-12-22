using System;
using Sapien.Abilities;

namespace Sapien.Loot
{
    /// <summary>
    /// Item levels: the single number gear is compared by. A character level is worth 5, a rarity 12 and
    /// a temper 3, so a fully tempered piece (+15) overlaps the start of the next rarity. 50 item levels
    /// double what an item gives. Weapons and trinkets become damage and healing, armour becomes health.
    /// </summary>
    public static class GearRules
    {
        public const int PerLevel = 5, PerRarity = 12, PerStep = 3;
        public const int MaxStep = 5;
        /// <summary>Item levels that double the power of an item.</summary>
        public const double Doubling = 50.0;
        /// <summary>Items this far above a character can already be worn (what a dangerous zone drops).</summary>
        public const int LevelsAhead = 3;
        /// <summary>An empty off hand counts as a weapon this much below the main one, so filling it helps.</summary>
        public const int EmptyOffHand = 15;
        /// <summary>Share of damage and healing from the weapons in hand; the trinkets split the rest.</summary>
        public const float WeaponShare = 0.6f;

        public static int ItemLevel(in Item item) =>
            ItemCatalog.Get(item).IsGear ? ItemLevel(item.BaseLevel, item.Rarity, item.Step) : 0;

        public static int ItemLevel(int baseLevel, Rarity rarity, int step) => PerLevel * baseLevel + PerRarity * (int)rarity + PerStep * step;

        /// <summary>What an item level is worth, 1 at item level 0.</summary>
        public static double Power(double itemLevel) => Math.Pow(2.0, itemLevel / Doubling);

        // ------------------------------------------------------------------ where things go

        /// <summary>True when the item may sit in that slot (ignores level and what the other hand holds).</summary>
        public static bool Fits(in Item item, GearSlot slot)
        {
            ref readonly var d = ref ItemCatalog.Get(item);
            switch (d.Type)
            {
                case ItemType.Armour: return slot == d.Slot;
                case ItemType.Trinket: return slot is GearSlot.TrinketA or GearSlot.TrinketB;
                case ItemType.Bag: return IsBagSlot(slot);
                case ItemType.Weapon:
                    if (slot is GearSlot.MainA or GearSlot.MainB) return true;
                    return slot is GearSlot.OffA or GearSlot.OffB && WeaponCatalog.Get(d.Weapon).OffHand;
                default: return false;
            }
        }

        public static bool IsMainHand(GearSlot s) => s is GearSlot.MainA or GearSlot.MainB;
        public static bool IsOffHand(GearSlot s) => s is GearSlot.OffA or GearSlot.OffB;
        public static bool IsWeaponSlot(GearSlot s) => s >= GearSlot.MainA && s <= GearSlot.OffB;
        public static bool IsBagSlot(GearSlot s) => s == GearSlot.Bag || s >= GearSlot.BagB && s <= GearSlot.BagD;
        public static bool IsArmourSlot(GearSlot s) => s <= GearSlot.Boots;
        /// <summary>The other hand of the same weapon set.</summary>
        public static GearSlot OtherHand(GearSlot s) => IsMainHand(s) ? s + 1 : s - 1;
        public static GearSlot MainOf(int set) => set == 0 ? GearSlot.MainA : GearSlot.MainB;
        public static GearSlot OffOf(int set) => set == 0 ? GearSlot.OffA : GearSlot.OffB;

        public static WeaponKind Weapon(in Item item) => ItemCatalog.Get(item).Weapon;
        public static bool IsTwoHanded(in Item item) => WeaponCatalog.IsTwoHanded(Weapon(item));

        /// <summary>
        /// Where a click on a bag item puts it: the empty or weakest slot it fits. Weapons go to the set
        /// in use; a one-hander that suits the left hand goes there only when the right hand is taken by
        /// something it isn't better than. <see cref="GearSlot.Count"/> when it can't be worn.
        /// </summary>
        public static GearSlot BestSlot<TGear>(in Item item, in TGear gear, int activeSet) where TGear : struct, IItemSlots
        {
            ref readonly var d = ref ItemCatalog.Get(item);
            switch (d.Type)
            {
                case ItemType.Armour: return d.Slot;
                case ItemType.Bag:
                {
                    // An empty place first, else the smallest bag, if this one is bigger.
                    GearSlot best = GearSlot.Count;
                    int least = Inventory.BagSpace(item);
                    for (var s = GearSlot.Bag; s < GearSlot.Count; s++)
                    {
                        if (!IsBagSlot(s)) continue;
                        int size = Inventory.BagSpace(gear.Get((int)s));
                        if (size >= least) continue;
                        least = size;
                        best = s;
                    }
                    return best;
                }
                case ItemType.Trinket:
                    return ItemLevel(gear.Get((int)GearSlot.TrinketB)) < ItemLevel(gear.Get((int)GearSlot.TrinketA)) ? GearSlot.TrinketB : GearSlot.TrinketA;
                case ItemType.Weapon:
                {
                    GearSlot main = MainOf(activeSet), off = OffOf(activeSet);
                    Item m = gear.Get((int)main);
                    if (m.IsEmpty || !WeaponCatalog.Get(d.Weapon).OffHand || IsTwoHanded(m)) return main;
                    // Same kind as the main hand: replace the weaker of the two. Otherwise it is the left-hand weapon.
                    if (Weapon(m) != d.Weapon) return off;
                    return ItemLevel(gear.Get((int)off)) <= ItemLevel(m) ? off : main;
                }
                default: return GearSlot.Count;
            }
        }

        // ------------------------------------------------------------------ what a character is worth

        /// <summary>Average item level of a weapon set as it hits: both hands, or the two-hander alone.</summary>
        public static float WeaponLevel<TGear>(in TGear gear, int set) where TGear : struct, IItemSlots
        {
            Item m = gear.Get((int)MainOf(set)), o = gear.Get((int)OffOf(set));
            float a = ItemLevel(m), b = ItemLevel(o);
            if (m.IsEmpty && o.IsEmpty) return 0f;
            if (!m.IsEmpty && IsTwoHanded(m)) return a;
            if (m.IsEmpty) a = Math.Max(0f, b - EmptyOffHand);
            if (o.IsEmpty) b = Math.Max(0f, a - EmptyOffHand);
            return (a + b) * 0.5f;
        }

        /// <summary>Item level that damage and healing come from.</summary>
        public static float AttackLevel<TGear>(in TGear gear, int set) where TGear : struct, IItemSlots
        {
            float t = (ItemLevel(gear.Get((int)GearSlot.TrinketA)) + ItemLevel(gear.Get((int)GearSlot.TrinketB))) * 0.5f;
            return WeaponShare * WeaponLevel(in gear, set) + (1f - WeaponShare) * t;
        }

        /// <summary>Item level that health comes from.</summary>
        public static float ArmourLevel<TGear>(in TGear gear) where TGear : struct, IItemSlots
        {
            int sum = 0;
            for (int i = 0; i < ItemCatalog.ArmourSlots; i++) sum += ItemLevel(gear.Get(i));
            return sum / (float)ItemCatalog.ArmourSlots;
        }

        /// <summary>The single number on the character sheet.</summary>
        public static int GearLevel<TGear>(in TGear gear, int set) where TGear : struct, IItemSlots =>
            (int)Math.Round((AttackLevel(in gear, set) + ArmourLevel(in gear)) * 0.5f);

        /// <summary>Traits in force: armour, trinkets and the weapons in hand (not the holstered set).</summary>
        public static TraitSet Traits<TGear>(in TGear gear, int set) where TGear : struct, IItemSlots
        {
            var t = new TraitSet();
            for (int i = 0; i <= (int)GearSlot.TrinketB; i++) t.Add(gear.Get(i));
            t.Add(gear.Get((int)MainOf(set)));
            t.Add(gear.Get((int)OffOf(set)));
            return t;
        }

        /// <summary>
        /// Change in damage and healing, and in health, from wearing <paramref name="item"/> in
        /// <paramref name="slot"/> (0.08 = 8% more). What the comparison on a tooltip shows.
        /// </summary>
        public static void Compare<TGear>(in TGear gear, in Item item, GearSlot slot, out float damage, out float health) where TGear : struct, IItemSlots
        {
            damage = health = 0f;
            if (slot >= GearSlot.Count || !Fits(item, slot)) return;
            int set = slot >= GearSlot.MainB ? 1 : 0;
            TGear after = gear;
            after.Set((int)slot, item);
            if (IsMainHand(slot) && IsTwoHanded(item)) after.Set((int)slot + 1, default);
            if (IsOffHand(slot) && IsTwoHanded(gear.Get((int)slot - 1))) after.Set((int)slot - 1, default);
            damage = (float)(Power(AttackLevel(in after, set) - AttackLevel(in gear, set)) - 1.0);
            health = (float)(Power(ArmourLevel(in after) - ArmourLevel(in gear)) - 1.0);
        }
    }
}
