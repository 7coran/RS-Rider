namespace Sapien.Loot
{
    /// <summary>
    /// The upgrade path. Salvage turns unwanted gear into shards of its rarity; temper spends them for
    /// +3 item levels, five times; ascend spends Ember Cores to lift a fully tempered piece one rarity at
    /// the same item level, opening four more tempers; infuse feeds it a higher-level piece to raise its
    /// base level. Imprint puts a trait whose pattern is known on a Rare or better piece. Most of what was spent comes back on salvage, so upgrading early is never a mistake.
    /// </summary>
    public static class Upgrades
    {
        public const int TemperCost = 2;
        public const int SalvageShards = 2;
        /// <summary>Shards returned by salvaging a piece, per ten spent on it.</summary>
        const int RefundPerTen = 8;

        /// <summary>Cores to lift a piece out of its rarity.</summary>
        public static int AscendCost(Rarity from) => from switch { Rarity.Common => 1, Rarity.Uncommon => 1, Rarity.Rare => 2, _ => 4 };

        public static int SalvageValue(in Item item) => SalvageShards + item.Step * TemperCost * RefundPerTen / 10;

        public static LootResult CanTemper(in Item item, in Wallet w)
        {
            if (!ItemCatalog.Get(item).IsGear) return item.IsEmpty ? LootResult.NothingThere : LootResult.NotUpgradable;
            if (item.Step >= GearRules.MaxStep) return LootResult.FullyTempered;
            return w.Shards(item.Rarity) < TemperCost ? LootResult.NotEnoughShards : LootResult.Ok;
        }

        public static LootResult Temper(ref Item item, ref Wallet w)
        {
            LootResult r = CanTemper(item, w);
            if (r != LootResult.Ok) return r;
            w.AddShards(item.Rarity, -TemperCost);
            item.Step++;
            item.Bound = true;
            return r;
        }

        public static LootResult CanAscend(in Item item, in Wallet w)
        {
            if (!ItemCatalog.Get(item).IsGear) return item.IsEmpty ? LootResult.NothingThere : LootResult.NotUpgradable;
            if (item.Rarity >= Rarity.Legendary) return LootResult.NotUpgradable;
            if (item.Step < GearRules.MaxStep) return LootResult.NotFullyTempered;
            return w.Cores < AscendCost(item.Rarity) ? LootResult.NotEnoughCores : LootResult.Ok;
        }

        public static LootResult Ascend(ref Item item, ref Wallet w, ref LootRng rng)
        {
            LootResult r = CanAscend(item, w);
            if (r != LootResult.Ok) return r;
            w.AddCores(-AscendCost(item.Rarity));
            item.Rarity++;
            // Four more steps of 3 are what is left of the 12 a rarity is worth: the item level stays.
            item.Step = GearRules.MaxStep - GearRules.PerRarity / GearRules.PerStep;
            if (item.Rarity >= Rarity.Rare && item.Trait == Trait.None)
                item.Trait = TraitCatalog.Roll(ref rng, ItemCatalog.Get(item).Type == ItemType.Armour);
            item.Bound = true;
            return r;
        }

        /// <summary>Cores to put a chosen trait on a piece: a Legendary carries the stronger form, so it costs more.</summary>
        public static int ImprintCost(Rarity r) => r switch { Rarity.Rare => 1, Rarity.Epic => 2, _ => 4 };

        /// <summary><paramref name="patterns"/> has a bit for every trait the character may use.</summary>
        public static LootResult CanImprint(in Item item, Trait trait, ulong patterns, in Wallet w)
        {
            ref readonly var d = ref ItemCatalog.Get(item);
            if (item.IsEmpty) return LootResult.NothingThere;
            if (!d.IsGear || item.Rarity < Rarity.Rare || item.Trait == trait) return LootResult.NotUpgradable;
            ref readonly var t = ref TraitCatalog.Get(trait);
            if (t.Id == Trait.None || t.OnArmour != (d.Type == ItemType.Armour)) return LootResult.WrongSlot;
            if ((patterns & Treasure.Bit(trait)) == 0) return LootResult.NotLearnt;
            return w.Cores < ImprintCost(item.Rarity) ? LootResult.NotEnoughCores : LootResult.Ok;
        }

        public static LootResult Imprint(ref Item item, Trait trait, ulong patterns, ref Wallet w)
        {
            LootResult r = CanImprint(item, trait, patterns, w);
            if (r != LootResult.Ok) return r;
            w.AddCores(-ImprintCost(item.Rarity));
            item.Trait = trait;
            item.Bound = true;
            return r;
        }

        /// <summary>Whether <paramref name="food"/> can raise <paramref name="item"/>'s base level.</summary>
        public static LootResult CanInfuse(in Item item, in Item food)
        {
            if (item.IsEmpty || food.IsEmpty) return LootResult.NothingThere;
            ref readonly var a = ref ItemCatalog.Get(item);
            ref readonly var b = ref ItemCatalog.Get(food);
            if (!a.IsGear) return LootResult.NotUpgradable;
            if (food.Keep) return LootResult.Kept;
            bool same = a.Type == b.Type && (a.Type != ItemType.Armour || a.Slot == b.Slot);
            return same && food.BaseLevel > item.BaseLevel && food.Rarity + 1 >= item.Rarity ? LootResult.Ok : LootResult.NoUseAsInfusion;
        }

        /// <summary>Feed a bag item to another piece. The food is gone; its own tempers come back as shards.</summary>
        public static LootResult Infuse<TBag>(ref Item item, ref TBag bag, int food, ref Wallet w, int level) where TBag : struct, IItemSlots
        {
            if ((uint)food >= (uint)bag.Length) return LootResult.WrongSlot;
            Item f = bag.Get(food);
            LootResult r = CanInfuse(item, f);
            if (r != LootResult.Ok) return r;
            if (f.BaseLevel > level + GearRules.LevelsAhead) return LootResult.LevelTooLow;
            w.AddShards(f.Rarity, SalvageValue(f) - SalvageShards);
            bag.Set(food, default);
            item.BaseLevel = f.BaseLevel;
            item.Bound = true;
            return r;
        }

        public static LootResult Salvage<TBag>(ref TBag bag, int at, ref Wallet w) where TBag : struct, IItemSlots
        {
            if ((uint)at >= (uint)bag.Length) return LootResult.WrongSlot;
            Item it = bag.Get(at);
            if (it.IsEmpty) return LootResult.NothingThere;
            if (it.Kit || !ItemCatalog.Get(it).IsWorn) return LootResult.NotUpgradable;
            if (it.Keep) return LootResult.Kept;
            w.AddShards(it.Rarity, SalvageValue(it));
            bag.Set(at, default);
            return LootResult.Ok;
        }

        /// <summary>
        /// Salvage every piece up to a rarity that is not better than what is worn in its slot. Pieces
        /// marked to keep, and any that would still raise the base level of worn gear, stay.
        /// </summary>
        public static int SalvageOutgrown<TBag, TGear>(ref TBag bag, in TGear gear, Rarity upTo, ref Wallet w)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots
        {
            int n = 0;
            for (int i = 0; i < bag.Length; i++)
            {
                Item it = bag.Get(i);
                if (it.IsEmpty || it.Keep || it.Rarity > upTo || !ItemCatalog.Get(it).IsGear) continue;
                if (Useful(it, in gear)) continue;
                if (Salvage(ref bag, i, ref w) == LootResult.Ok) n++;
            }
            return n;
        }

        static bool Useful<TGear>(in Item it, in TGear gear) where TGear : struct, IItemSlots
        {
            for (var s = GearSlot.Head; s < GearSlot.Count; s++)
            {
                if (!GearRules.Fits(it, s)) continue;
                Item worn = gear.Get((int)s);
                // An empty second weapon set, or a left hand kept busy by a two-hander, is not a need.
                if (worn.IsEmpty) { if (GearRules.IsWeaponSlot(s)) continue; return true; }
                if (GearRules.ItemLevel(it) > GearRules.ItemLevel(worn)) return true;
                if (CanInfuse(worn, it) == LootResult.Ok && worn.Rarity >= Rarity.Rare) return true;
            }
            return false;
        }
    }
}
