using System;
using System.Runtime.CompilerServices;

namespace Sapien.Loot
{
    // Rows of items as plain blocks of memory: copied, compared and sent as they are.

    /// <summary>What a character wears, by <see cref="GearSlot"/>. Everybody may see it.</summary>
    [InlineArray(Size)] public struct GearSlots : IItemSlots { public const int Size = 16; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>The bag. Usable are the first <see cref="Inventory.Space{TGear}"/> places.</summary>
    [InlineArray(Size)] public struct BagSlots : IItemSlots { public const int Size = Inventory.MaxSpace; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>A pile on the ground.</summary>
    [InlineArray(Size)] public struct PileSlots : IItemSlots { public const int Size = 12; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>Raid pack, pouch and pockets, Locker.</summary>
    [InlineArray(Size)] public struct PackSlots : IItemSlots { public const int Size = 48; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }
    [InlineArray(Size)] public struct PouchSlots : IItemSlots { public const int Size = 16; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }
    [InlineArray(Size)] public struct LockerSlots : IItemSlots { public const int Size = 128; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    public static class Slots
    {
        public static bool Same<T>(in T a, in T b) where T : struct, IItemSlots
        {
            for (int i = 0; i < a.Length; i++) if (a.Get(i).Bits != b.Get(i).Bits) return false;
            return true;
        }
    }
}
