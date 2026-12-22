using System;
using Sapien.Abilities;
using Sapien.Progression;

namespace Sapien.Loot
{
    /// <summary>What was killed or opened.</summary>
    public enum LootSource : byte { Creature, Elite, Boss, Crate, Chest, Count }

    /// <summary>How generous a source is.</summary>
    public readonly struct LootTable
    {
        /// <summary>Pieces of gear expected (1.5 = one, and a second half the time).</summary>
        public readonly float Gear;
        /// <summary>Chance of an Ember Core.</summary>
        public readonly float Core;
        /// <summary>Chance of a bag.</summary>
        public readonly float Bag;
        /// <summary>Multiplies the odds of each rarity above Uncommon, once per step.</summary>
        public readonly float Luck;

        public LootTable(float gear, float core, float bag, float luck) { Gear = gear; Core = core; Bag = bag; Luck = luck; }
    }

    /// <summary>
    /// Personal loot: everyone who helped rolls their own, at their own level. Rolls lean towards what
    /// the character needs: weak slots come up more often and most weapons are a kind they already use.
    /// </summary>
    public static class LootRoller
    {
        /// <summary>Most items one source can leave.</summary>
        public const int MaxItems = 4;
        /// <summary>Gear dropped by ordinary creatures over one character level, however many kills that takes.</summary>
        public const float GearPerLevel = 5f;
        /// <summary>Ember Cores from ordinary creatures over one character level.</summary>
        public const float CoresPerLevel = 0.35f;
        /// <summary>Share of weapon drops that are a kind the character has equipped.</summary>
        public const float FamiliarWeapon = 0.65f;
        const float MinCreatureGear = 0.08f, MaxCreatureGear = 0.6f;

        // Common, Uncommon, Rare, Epic, Legendary (per thousand).
        static readonly float[] RarityOdds = { 520f, 290f, 140f, 44f, 6f };

        public static LootTable Table(LootSource source, int level)
        {
            switch (source)
            {
                case LootSource.Elite: return new LootTable(1f, 0.25f, 0.12f, 1.6f);
                case LootSource.Boss: return new LootTable(2f, 1f, 0.35f, 2.4f);
                case LootSource.Crate: return new LootTable(0.1f, 0.01f, 0.02f, 1f);
                case LootSource.Chest: return new LootTable(1.25f, 0.15f, 0.15f, 1.4f);
                default:
                {
                    float kills = KillsPerLevel(level);
                    float gear = Math.Max(MinCreatureGear, Math.Min(MaxCreatureGear, GearPerLevel / kills));
                    return new LootTable(gear, CoresPerLevel / kills, 0.3f / kills, 1f);
                }
            }
        }

        /// <summary>Kills of matched creatures that make up a level. Drops are paced by it, so changing the XP curve keeps loot per level.</summary>
        public static float KillsPerLevel(int level)
        {
            int l = Math.Max(1, Math.Min(level, XpCurve.MaxLevel - 1));
            return XpCurve.ToNext(l) / (float)XpCurve.KillXp(l);
        }

        /// <summary>The chance of each rarity at this luck (<see cref="RollRarity"/> rolls by it).</summary>
        public static void Odds(float luck, Span<float> chances)
        {
            float total = 0f, w = 1f;
            for (int i = 0; i < RarityOdds.Length; i++) { if (i >= (int)Rarity.Rare) w *= luck; total += chances[i] = RarityOdds[i] * w; }
            for (int i = 0; i < RarityOdds.Length; i++) chances[i] /= total;
        }

        public static Rarity RollRarity(ref LootRng rng, float luck)
        {
            float total = 0f, w = 1f;
            for (int i = 0; i < RarityOdds.Length; i++) { if (i >= (int)Rarity.Rare) w *= luck; total += RarityOdds[i] * w; }
            float r = rng.Unit() * total;
            w = 1f;
            for (int i = 0; i < RarityOdds.Length; i++)
            {
                if (i >= (int)Rarity.Rare) w *= luck;
                r -= RarityOdds[i] * w;
                if (r < 0f) return (Rarity)i;
            }
            return Rarity.Common;
        }

        /// <summary>
        /// Roll a source's loot for one character into <paramref name="loot"/> (cleared first; at least
        /// <see cref="MaxItems"/> long). Returns how many items there are.
        /// </summary>
        public static int Roll<TGear>(ref LootRng rng, LootSource source, int level, float enemyLevel, in TGear gear, Span<Item> loot) where TGear : struct, IItemSlots
        {
            loot.Clear();
            int n = 0;
            LootTable t = Table(source, level);
            int itemLevelBase = WorldScaling.LootLevel(level, enemyLevel);
            float left = t.Gear;
            while (left > 0f && n < MaxItems - 2)
            {
                if (left >= 1f || rng.Chance(left)) loot[n++] = RollGear(ref rng, itemLevelBase, RollRarity(ref rng, t.Luck), in gear);
                left -= 1f;
            }
            if (rng.Chance(t.Core)) loot[n++] = Item.Stack(ItemCatalog.EmberCore, 1, Rarity.Rare);
            if (rng.Chance(t.Bag)) loot[n++] = Item.Gear(ItemCatalog.Satchel, 0, RollRarity(ref rng, t.Luck));
            return n;
        }

        /// <summary>One piece of gear for this character.</summary>
        public static Item RollGear<TGear>(ref LootRng rng, int baseLevel, Rarity rarity, in TGear gear) where TGear : struct, IItemSlots
        {
            GearSlot slot = RollSlot(ref rng, in gear);
            ushort def;
            if (slot <= GearSlot.Boots) def = ItemCatalog.ArmourId((ArmourSet)rng.Below((int)ArmourSet.Count), slot);
            else if (slot <= GearSlot.TrinketB) def = ItemCatalog.TrinketId(rng.Below(ItemCatalog.TrinketCount));
            else def = ItemCatalog.WeaponId(RollWeapon(ref rng, in gear, slot));
            Trait trait = rarity >= Rarity.Rare ? TraitCatalog.Roll(ref rng, slot <= GearSlot.Boots) : Trait.None;
            return Item.Gear(def, baseLevel, rarity, trait);
        }

        /// <summary>
        /// Pick a slot. Every slot can come up; one that has fallen behind the average is up to three
        /// times as likely, so bad luck in one slot corrects itself.
        /// </summary>
        static GearSlot RollSlot<TGear>(ref LootRng rng, in TGear gear) where TGear : struct, IItemSlots
        {
            const int choices = 10; // six armour, two trinkets, right and left hand of the first set
            Span<float> w = stackalloc float[choices];
            float avg = 0f;
            for (int i = 0; i < choices; i++) avg += GearRules.ItemLevel(gear.Get((int)Choice(i)));
            avg /= choices;
            float total = 0f;
            for (int i = 0; i < choices; i++)
            {
                GearSlot s = Choice(i);
                Item worn = gear.Get((int)s);
                // The left hand of a two-hander is busy, not empty.
                bool busy = s == GearSlot.OffA && GearRules.IsTwoHanded(gear.Get((int)GearSlot.MainA));
                float behind = busy ? 0f : (avg - GearRules.ItemLevel(worn)) / 10f;
                w[i] = 1f + Math.Max(0f, Math.Min(2f, behind));
                if (s is GearSlot.MainA or GearSlot.OffA) w[i] *= 1.25f;
                total += w[i];
            }
            float r = rng.Unit() * total;
            for (int i = 0; i < choices; i++) { r -= w[i]; if (r < 0f) return Choice(i); }
            return GearSlot.Chest;
        }

        static GearSlot Choice(int i) => i <= (int)GearSlot.TrinketB ? (GearSlot)i : i == 8 ? GearSlot.MainA : GearSlot.OffA;

        static WeaponKind RollWeapon<TGear>(ref LootRng rng, in TGear gear, GearSlot slot) where TGear : struct, IItemSlots
        {
            if (rng.Chance(FamiliarWeapon))
            {
                // Start with the hand that was picked, then whatever else is carried.
                int first = (int)slot - (int)GearSlot.MainA;
                int start = rng.Chance(0.7f) ? first : rng.Below(4);
                for (int i = 0; i < 4; i++)
                {
                    WeaponKind k = GearRules.Weapon(gear.Get((int)GearSlot.MainA + (start + i) % 4));
                    if (k != WeaponKind.Unarmed) return WeaponCatalog.Common(k);
                }
            }
            return (WeaponKind)(1 + rng.Below((int)WeaponCatalog.LastCommon));
        }
    }
}
