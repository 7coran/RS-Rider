using System;

namespace Sapien.Loot
{
    /// <summary>
    /// Raid money: marks. They come from relics carried out and from tasks, and buy raid kit, medicine, keys
    /// and insurance from the four givers. A closed circle: nothing here is ever main gear or turns into it,
    /// and nothing can be sold for what it cost.
    /// </summary>
    public static class RaidShop
    {
        public readonly struct Offer
        {
            public readonly Giver Giver;
            public readonly ushort Def;
            public readonly Rarity Rarity;
            /// <summary>Tasks done for the giver before they sell it.</summary>
            public readonly int Standing;
            public readonly int Price;
            public Offer(Giver giver, ushort def, Rarity rarity, int standing, int price) { Giver = giver; Def = def; Rarity = rarity; Standing = standing; Price = price; }
            public Item Make() => ItemCatalog.Get(Def).Type switch
            {
                ItemType.Medicine => Wounds.New(Def),
                ItemType.Key => Item.Stack(Def, 1),
                _ => RaidRules.NewKit(Def, Rarity),
            };
        }

        // Stable order: the place in this list travels in the request.
        static readonly Offer[] Goods = Build();
        public static ReadOnlySpan<Offer> All => Goods;

        static Offer[] Build()
        {
            var g = new System.Collections.Generic.List<Offer>
            {
                new Offer(Giver.Sexton, ItemCatalog.Bandage, Rarity.Common, 0, 40),
                new Offer(Giver.Sexton, ItemCatalog.Salve, Rarity.Uncommon, 0, 70),
                new Offer(Giver.Sexton, ItemCatalog.SurgeonsRoll, Rarity.Rare, 1, 140),
                new Offer(Giver.Sexton, ItemCatalog.NumbingDraught, Rarity.Rare, 2, 110),
                new Offer(Giver.Sexton, ItemCatalog.PhysicsChest, Rarity.Epic, 4, 480),
                new Offer(Giver.Boatman, ItemCatalog.FieldPack, Rarity.Common, 0, 90),
                new Offer(Giver.Boatman, ItemCatalog.FieldPack, Rarity.Uncommon, 2, 220),
                new Offer(Giver.Boatman, ItemCatalog.FieldPack, Rarity.Rare, 4, 560),
            };
            // One key at a time and dear: finding it inside stays the better way.
            for (int i = 0; i < ItemCatalog.KeyCount; i++) g.Add(new Offer(Giver.Canon, ItemCatalog.KeyId(i), Rarity.Rare, 2, 650));
            for (int r = 0; r < 3; r++)
            {
                int standing = r * 2, price = r == 0 ? 80 : r == 1 ? 200 : 520;
                for (var k = Sapien.Abilities.WeaponKind.Longbow; k <= Sapien.Abilities.WeaponCatalog.LastCommon; k++)
                    g.Add(new Offer(Giver.Founder, ItemCatalog.WeaponId(k), (Rarity)r, standing, price));
                g.Add(new Offer(Giver.Founder, ItemCatalog.ArmourId(ArmourSet.Bone, GearSlot.Head), (Rarity)r, standing, price));
                g.Add(new Offer(Giver.Founder, ItemCatalog.ArmourId(ArmourSet.Bone, GearSlot.Chest), (Rarity)r, standing, price * 5 / 4));
            }
            return g.ToArray();
        }

        /// <summary>What a giver pays for a thing, 0 when nobody wants it.</summary>
        public static int SellPrice(in Item it)
        {
            if (it.IsEmpty || it.Loan) return 0;
            ref readonly var d = ref ItemCatalog.Get(in it);
            switch (d.Type)
            {
                case ItemType.Relic: return d.Worth;
                case ItemType.Key: return 120;
                case ItemType.Medicine:
                    return Wounds.Find(it.Def, out var m) ? Math.Max(1, Full(it.Def) * it.Count / (m.Uses * 3)) : 0;
                default:
                    if (!it.Kit) return 0;
                    return it.Rarity switch { Rarity.Common => 20, Rarity.Uncommon => 60, Rarity.Rare => 170, Rarity.Epic => 420, _ => 900 };
            }
        }

        static int Full(ushort def)
        {
            foreach (var o in Goods) if (o.Def == def) return o.Price;
            return 0;
        }

        /// <summary>Marks for something that finds no room where it should go: what it sells for.</summary>
        public static int InsteadOf(in Item it) { Item bare = it; bare.Insured = false; return SellPrice(in bare); }

        /// <summary>Marks for relics carried out, on top of their rank points.</summary>
        public static int Pay<T>(in T slots) where T : struct, IItemSlots
        {
            int sum = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                Item it = slots.Get(i);
                if (ItemCatalog.Get(in it).Type == ItemType.Relic) sum += SellPrice(in it);
            }
            return sum;
        }

        /// <summary>Buy into the Locker, all or nothing.</summary>
        public static LootResult Buy<T>(int index, Giver from, int standing, int rank, int house, ref int marks, ref T locker) where T : struct, IItemSlots
        {
            if ((uint)index >= Goods.Length || Goods[index].Giver != from) return LootResult.NothingThere;
            Offer o = Goods[index];
            if (standing < o.Standing) return LootResult.NoStanding;
            if (marks < o.Price) return LootResult.NotEnoughMarks;
            if (RaidPack.Add(ref locker, RaidDesk.LockerGrid(rank, house), o.Make()) != LootResult.Ok) return LootResult.LockerFull;
            marks -= o.Price;
            return LootResult.Ok;
        }

        /// <summary>Sell one thing out of the pack, the pouch or the Locker. <paramref name="mark"/> says which one was meant.</summary>
        public static LootResult Sell<TKit, TPack, TPouch, TLocker>(int place, int mark, ref RaidDesk.Hands<TKit, TPack, TPouch, TLocker> h, ref int marks)
            where TKit : struct, IItemSlots where TPack : struct, IItemSlots where TPouch : struct, IItemSlots where TLocker : struct, IItemSlots
        {
            if (RaidDesk.OnBody(place) || place >= RaidDesk.StashAt) return LootResult.WrongSlot;
            Item it = RaidDesk.Peek(in h, place);
            if (it.IsEmpty || !LootEdit.Marked(in it, mark)) return LootResult.NothingThere;
            int price = SellPrice(in it);
            if (price <= 0) return LootResult.WrongSlot;
            RaidDesk.Clear(ref h, place);
            marks += price;
            return LootResult.Ok;
        }

        // ------------------------------------------------------------------ insurance

        /// <summary>
        /// Insured kit that its owner falls with, and that nobody carries off, is back in their Locker once the
        /// dungeon is empty. Holds for one run. Whoever takes it off the ground has it for good.
        /// </summary>
        public static bool CanInsure(in Item it) => !it.IsEmpty && it.Kit && !it.Loan && !it.Insured && ItemCatalog.Get(in it).Type != ItemType.Medicine;

        public static int InsurePrice(in Item it) => CanInsure(in it) ? Math.Max(5, SellPrice(in it) * 3 / 10) : 0;

        public static int InsurePrice<T>(in T kit) where T : struct, IItemSlots
        {
            int sum = 0;
            for (int i = 0; i < kit.Length; i++) sum += InsurePrice(kit.Get(i));
            return sum;
        }

        public static void Insure<T>(ref T kit) where T : struct, IItemSlots
        {
            for (int i = 0; i < kit.Length; i++)
            {
                Item it = kit.Get(i);
                if (!CanInsure(in it)) continue;
                it.Insured = true;
                kit.Set(i, it);
            }
        }

        public static void EndInsurance<T>(ref T kit) where T : struct, IItemSlots
        {
            for (int i = 0; i < kit.Length; i++)
            {
                Item it = kit.Get(i);
                if (!it.Insured) continue;
                it.Insured = false;
                kit.Set(i, it);
            }
        }
    }
}
