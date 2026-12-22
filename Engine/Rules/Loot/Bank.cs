using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sapien.Loot
{
    /// <summary>What a player asks for at the bank. Stable order: it is sent.</summary>
    public enum BankOp : byte
    {
        None,
        /// <summary>A = bag slot, B = <see cref="LootEdit.Mark"/> of the thing.</summary>
        Put,
        /// <summary>A = place in the bank, B = mark.</summary>
        Take,
        /// <summary>A = place in the bank, B = place in the bank.</summary>
        Move,
        Sort,
        /// <summary>A = 1 to put cores in, 0 to take them out, B = how many.</summary>
        Cores,
        /// <summary>A = the drawer to buy, counted from 1: the next one, or nothing happens.</summary>
        Buy,
        Count,
    }

    /// <summary>Requests to the bank, in the input's edit fields like those for items.</summary>
    public static class BankEdit
    {
        public const int First = 200;
        public static bool IsBank(byte index) => index > First && index < First + (int)BankOp.Count;
        public static byte Index(BankOp op) => (byte)(First + (int)op);
        public static BankOp Op(byte index) => IsBank(index) ? (BankOp)(index - First) : BankOp.None;
    }

    [InlineArray(Size)] public struct BankSlots : IItemSlots { public const int Size = Bank.Drawer * Bank.MostDrawers; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>The bank as its owner is sent it.</summary>
    public struct BankNews
    {
        public byte Ack, Drawers;
        public LootResult Result;
        public int Cores;
        public BankSlots Things;
    }

    /// <summary>
    /// What an account keeps at the bank, for all of its characters: main gear and cores, never raid things. "Bound" means it stays with the
    /// player, so a bound thing may go to another of their characters. Every request does all of its work or none of it.
    /// </summary>
    public sealed class Bank
    {
        /// <summary>Places in a drawer. The first one is everybody's, the others are bought with cores.</summary>
        public const int Drawer = 32, MostDrawers = 4;
        public const int MostCores = 1_000_000;
        static readonly int[] s_price = { 0, 25, 75, 150 };

        public BankSlots Things;
        public int Drawers { get; private set; } = 1;
        public int Cores;
        public int Space => Drawers * Drawer;

        /// <summary>Cores for a drawer, counted from 0.</summary>
        public static int Price(int drawer) => s_price[drawer];

        /// <param name="passed">Whether something went between the bank and the character: then both are to be stored together.</param>
        public LootResult Run<TBag>(BankOp op, int a, int b, ref TBag bag, ref Wallet wallet, int bagSpace, out bool passed) where TBag : struct, IItemSlots
        {
            passed = false;
            var r = Do(op, a, b, ref bag, ref wallet, bagSpace);
            passed = r == LootResult.Ok && op is BankOp.Put or BankOp.Take or BankOp.Cores or BankOp.Buy;
            return r;
        }

        LootResult Do<TBag>(BankOp op, int a, int b, ref TBag bag, ref Wallet wallet, int bagSpace) where TBag : struct, IItemSlots
        {
            switch (op)
            {
                case BankOp.Put:
                {
                    if ((uint)a >= (uint)bag.Length) return LootResult.WrongSlot;
                    Item it = bag.Get(a);
                    if (it.IsEmpty || !LootEdit.Marked(in it, b)) return LootResult.NothingThere;
                    if (it.Kit) return LootResult.WrongSlot;
                    int free = Inventory.FreeSlot(in Things, Space);
                    if (free < 0) return LootResult.NoRoom;
                    Things[free] = it;
                    bag.Set(a, default);
                    return LootResult.Ok;
                }
                case BankOp.Take:
                {
                    if ((uint)a >= BankSlots.Size) return LootResult.WrongSlot;
                    Item it = Things[a];
                    if (it.IsEmpty || !LootEdit.Marked(in it, b)) return LootResult.NothingThere;
                    int free = Inventory.FreeSlot(in bag, bagSpace);
                    if (free < 0) return LootResult.BagFull;
                    bag.Set(free, it);
                    Things[a] = default;
                    return LootResult.Ok;
                }
                case BankOp.Move: return Inventory.Move(ref Things, Space, a, b);
                case BankOp.Sort: Inventory.Sort(ref Things); return LootResult.Ok;
                case BankOp.Cores when b <= 0: return LootResult.NothingThere;
                case BankOp.Cores when a == 1:
                    if (b > wallet.Cores) return LootResult.NotEnoughCores;
                    if (Cores + b > MostCores) return LootResult.NoRoom;
                    wallet.AddCores(-b);
                    Cores += b;
                    return LootResult.Ok;
                case BankOp.Cores:
                    if (b > Cores) return LootResult.NotEnoughCores;
                    if (wallet.Cores + b > ushort.MaxValue) return LootResult.NoRoom;
                    wallet.AddCores(b);
                    Cores -= b;
                    return LootResult.Ok;
                case BankOp.Buy:
                    // names the drawer, so that a second press before the answer does not buy another one
                    if (a != Drawers || Drawers >= MostDrawers) return LootResult.NotNow;
                    if (wallet.Cores < Price(Drawers)) return LootResult.NotEnoughCores;
                    wallet.AddCores(-Price(Drawers));
                    Drawers++;
                    return LootResult.Ok;
                default: return LootResult.NotNow;
            }
        }

        internal void Write(BinaryWriter w)
        {
            w.Write((byte)Drawers);
            w.Write(Cores);
            w.Write((byte)Inventory.Used(in Things));
            for (int i = 0; i < BankSlots.Size; i++) if (!Things[i].IsEmpty) { w.Write((byte)i); w.Write(Things[i].Bits); }
        }

        internal void Read(BinaryReader r)
        {
            Drawers = Math.Clamp((int)r.ReadByte(), 1, MostDrawers);
            Cores = r.ReadInt32();
            for (int n = r.ReadByte(); n > 0; n--) { int i = r.ReadByte(); Things[i] = new Item { Bits = r.ReadUInt64() }; }
        }
    }

    /// <summary>A character at their account's bank. Server only.</summary>
    public sealed class Banker
    {
        readonly Belongings _goods;
        readonly Bank _bank;
        public BankNews Mine;
        /// <summary>Goes up whenever <see cref="Mine"/> changes; 0 until they have been near a bank, so nobody is sent it for nothing.</summary>
        public int Version { get; private set; }
        /// <summary>Goes up when something went between the bank and the character.</summary>
        public int Passed { get; private set; }
        const float Reach = 3f, From = 30f;

        public Banker(Belongings goods, Bank bank) { (_goods, _bank) = (goods, bank); Show(); }

        void Show() => (Mine.Drawers, Mine.Cores, Mine.Things) = ((byte)_bank.Drawers, _bank.Cores, _bank.Things);

        internal void Step(int tick, ILootPlaces places, Vector3 at)
        {
            if (Version == 0) { if (tick % 30 == 0 && places?.Bank(at, From) == true) Version = 1; else if (!BankEdit.IsBank(_goods.Body.Seat.Input.EditIndex)) return; }
            ref var input = ref _goods.Body.Seat.Input;
            if (!BankEdit.IsBank(input.EditIndex)) return;
            byte sequence = LootEdit.Sequence(input.EditValue);
            if (sequence == Mine.Ack) return;       // a repeat of the last request does nothing
            Mine.Ack = sequence;
            Version++;
            if (_goods.InRaid || _goods.Body.Dead) { Mine.Result = LootResult.NotNow; return; }
            if (places?.Bank(at, Reach) != true) { Mine.Result = LootResult.TooFar; return; }
            ref var g = ref _goods.Goods;
            Mine.Result = _bank.Run(BankEdit.Op(input.EditIndex), LootEdit.A(input.EditValue), LootEdit.B(input.EditValue), ref g.Bag, ref g.Wallet, Inventory.Space(in g.Gear), out bool passed);
            Show();
            if (!passed) return;
            Passed++;
            _goods.Traded();
        }
    }

    public sealed partial class Belongings
    {
        /// <summary>The account's bank. Null where nothing is kept.</summary>
        public Banker Bank;
        /// <summary>The auction hall and the mailbox. Null where nothing is kept.</summary>
        public Market.Trafficker Market;
    }
}
