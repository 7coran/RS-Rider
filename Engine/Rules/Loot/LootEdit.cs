using System;

namespace Sapien.Loot
{
    /// <summary>What the player asked the server to do with their items.</summary>
    public enum LootOp : byte
    {
        None = 0,
        /// <summary>A = slot of the open pile.</summary>
        Take,
        TakeAll,
        CloseLoot,
        /// <summary>A = bag slot, B = bag slot.</summary>
        Move,
        /// <summary>A = bag slot, B = <see cref="GearSlot"/>.</summary>
        Equip,
        /// <summary>A = <see cref="GearSlot"/>, B = bag slot (or <see cref="LootEdit.Anywhere"/>).</summary>
        Unequip,
        /// <summary>A = bag slot, B = <see cref="LootEdit.Mark"/> of the piece.</summary>
        Salvage,
        /// <summary>A = highest <see cref="Rarity"/> to break down.</summary>
        SalvageOutgrown,
        /// <summary>A = bag slot.</summary>
        ToggleKeep,
        Sort,
        /// <summary>A = place (see <see cref="LootEdit.InGear"/>).</summary>
        Temper,
        /// <summary>A = place.</summary>
        Ascend,
        /// <summary>A = place, B = the piece fed in (see <see cref="LootEdit.Food"/>).</summary>
        Infuse,
        /// <summary>A = place, B = <see cref="Trait"/> whose pattern is known.</summary>
        Imprint,
        /// <summary>A = <see cref="LookSlot"/>, B = look (0 = its own).</summary>
        Wear,
        Count,
    }

    /// <summary>
    /// Inventory requests travel in the input stream's spare edit fields (like loadout edits), one at a
    /// time and repeated until the server's answer comes back, so they need no separate messages and
    /// survive packet loss. Each carries a small sequence number; the server runs a number once and
    /// ignores repeats, which is what keeps a repeated request from copying an item.
    /// </summary>
    public static class LootEdit
    {
        /// <summary>First edit index used for loot (loadout edits use the low ones).</summary>
        public const int First = 128;
        public const int Anywhere = 255;
        /// <summary>Places below this are bag slots; worn slots follow.</summary>
        public const int GearPlace = Inventory.MaxSpace;
        const int SequenceMask = 15;

        public static bool IsLoot(byte index) => index > First && index < First + (int)LootOp.Count;
        public static byte Index(LootOp op) => (byte)(First + (int)op);
        public static LootOp Op(byte index) => IsLoot(index) ? (LootOp)(index - First) : LootOp.None;

        // A has 10 bits, B 14 and the sequence number 4.
        public static uint Value(int a, int b, int sequence) => (uint)(a & 1023) | ((uint)(b & 16383) << 10) | ((uint)(sequence & SequenceMask) << 24);
        public static int A(uint value) => (int)(value & 1023);
        public static int B(uint value) => (int)((value >> 10) & 16383);
        public static byte Sequence(uint value) => (byte)((value >> 24) & SequenceMask);
        /// <summary>1 to 15 and round again. Never 0, which is what a server that has just met this player has answered last: it would take the request for one it knows.</summary>
        public static byte Next(byte sequence) => (byte)(sequence % SequenceMask + 1);

        /// <summary>
        /// Requests that destroy something say which thing they mean, not only where it lay: if the slot holds
        /// something else by the time the request arrives, nothing happens. 1 to 16383; 0 means "whatever is there".
        /// </summary>
        public static int Mark(in Item item)
        {
            int mark = (int)(item.Bits * 0x9E3779B97F4A7C15UL >> 50);
            return mark == 0 ? 1 : mark;
        }

        public static bool Marked(in Item item, int mark) => mark == 0 || mark == Mark(item);

        /// <summary>B of an infusion: the bag slot (7 bits) and half of the piece's mark.</summary>
        public static int Food(int slot, in Item item) => slot | (ShortMark(item) << 7);
        static int ShortMark(in Item item) => (Mark(item) & 127) == 0 ? 1 : Mark(item) & 127;
        public static int FoodSlot(int b) => b & 127;
        public static bool FoodMarked(in Item item, int b) => b >> 7 == 0 || b >> 7 == ShortMark(item);

        public static int InGear(GearSlot slot) => GearPlace + (int)slot;
        public static bool IsGear(int place, out GearSlot slot)
        {
            slot = (GearSlot)(place - GearPlace);
            return place >= GearPlace && slot < GearSlot.Count;
        }
    }

    /// <summary>What the server knows about the player at the moment of a request.</summary>
    public struct LootContext
    {
        public int Level;
        /// <summary>The open pile is still in reach.</summary>
        public bool AtPile;
        /// <summary>Standing at an upgrade bench (or the rules don't ask for one).</summary>
        public bool AtBench;
        /// <summary>Worn gear may change now (not while dead or fighting).</summary>
        public bool CanChangeGear;
        public ulong Seed;
        /// <summary>Traits whose pattern is known (a bit each).</summary>
        public ulong Patterns;
    }

    /// <summary>Runs one request against a player's items. All-or-nothing, server only.</summary>
    public static class LootDesk
    {
        public static LootResult Run<TBag, TGear, TPile>(LootOp op, int a, int b, in LootContext c,
            ref TBag bag, ref TGear gear, ref Wallet wallet, ref TPile pile)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots where TPile : struct, IItemSlots
        {
            switch (op)
            {
                case LootOp.Take:
                    return c.AtPile ? Take(a, ref bag, in gear, ref wallet, ref pile) : LootResult.TooFar;
                case LootOp.TakeAll:
                {
                    if (!c.AtPile) return LootResult.TooFar;
                    var worst = LootResult.Ok;
                    for (int i = 0; i < pile.Length; i++)
                    {
                        if (pile.Get(i).IsEmpty) continue;
                        LootResult r = Take(i, ref bag, in gear, ref wallet, ref pile);
                        if (r != LootResult.Ok) worst = r;
                    }
                    return worst;
                }
                case LootOp.Move: return Inventory.Move(ref bag, Inventory.Space(in gear), a, b);
                case LootOp.Equip:
                    return c.CanChangeGear ? Inventory.Equip(ref bag, ref gear, a, (GearSlot)b, c.Level) : LootResult.NotNow;
                case LootOp.Unequip:
                    return c.CanChangeGear ? Inventory.Unequip(ref bag, ref gear, (GearSlot)a, b == LootEdit.Anywhere ? -1 : b) : LootResult.NotNow;
                case LootOp.Salvage:
                    return (uint)a < (uint)bag.Length && !LootEdit.Marked(bag.Get(a), b) ? LootResult.NothingThere : Upgrades.Salvage(ref bag, a, ref wallet);
                case LootOp.SalvageOutgrown:
                    return Upgrades.SalvageOutgrown(ref bag, in gear, (Rarity)a, ref wallet) > 0 ? LootResult.Ok : LootResult.NothingThere;
                case LootOp.ToggleKeep: return Inventory.ToggleKeep(ref bag, a);
                case LootOp.Sort: Inventory.Sort(ref bag); return LootResult.Ok;
                case LootOp.Temper:
                case LootOp.Ascend:
                case LootOp.Infuse:
                case LootOp.Imprint:
                    return c.AtBench ? Upgrade(op, a, b, in c, ref bag, ref gear, ref wallet) : LootResult.TooFar;
                default: return LootResult.Ok;
            }
        }

        static LootResult Take<TBag, TGear, TPile>(int at, ref TBag bag, in TGear gear, ref Wallet wallet, ref TPile pile)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots where TPile : struct, IItemSlots
        {
            if ((uint)at >= (uint)pile.Length) return LootResult.WrongSlot;
            LootResult r = Inventory.Add(ref bag, ref wallet, Inventory.Space(in gear), pile.Get(at));
            if (r == LootResult.Ok) pile.Set(at, default);
            return r;
        }

        static LootResult Upgrade<TBag, TGear>(LootOp op, int place, int b, in LootContext c, ref TBag bag, ref TGear gear, ref Wallet wallet)
            where TBag : struct, IItemSlots where TGear : struct, IItemSlots
        {
            bool worn = LootEdit.IsGear(place, out GearSlot slot);
            if (!worn && place >= bag.Length) return LootResult.WrongSlot;
            Item item = worn ? gear.Get((int)slot) : bag.Get(place);
            LootResult r;
            int food = LootEdit.FoodSlot(b);
            var rng = new LootRng(c.Seed);
            if (op == LootOp.Temper) r = Upgrades.Temper(ref item, ref wallet);
            else if (op == LootOp.Ascend) r = Upgrades.Ascend(ref item, ref wallet, ref rng);
            else if (op == LootOp.Imprint) r = Upgrades.Imprint(ref item, (Trait)Math.Min(b, 255), c.Patterns, ref wallet);
            else if (!worn && food == place) r = LootResult.WrongSlot;
            else if (food < bag.Length && !LootEdit.FoodMarked(bag.Get(food), b)) r = LootResult.NothingThere;
            else r = Upgrades.Infuse(ref item, ref bag, food, ref wallet, c.Level);
            if (r != LootResult.Ok) return r;
            if (worn) gear.Set((int)slot, item); else bag.Set(place, item);
            return r;
        }
    }
}
