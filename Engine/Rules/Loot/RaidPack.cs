using System;

namespace Sapien.Loot
{
    /// <summary>
    /// A rectangle of cells whose things live in a stretch of item slots: the pack, the pouch, the pockets,
    /// the Locker, or what lies in a container.
    /// </summary>
    public readonly struct RaidGrid
    {
        public readonly int First, Count, Wide, High;
        /// <summary>Holds only things of a single cell (pockets).</summary>
        public readonly bool Small;

        public RaidGrid(int first, int count, int wide, int high, bool small = false)
        {
            First = first; Count = count; Wide = wide; High = high; Small = small;
        }

        public int Cells => Wide * High;
    }

    /// <summary>
    /// Things with a shape, side by side in a <see cref="RaidGrid"/>. Each item carries its own place
    /// (<see cref="Item.X"/>, <see cref="Item.Y"/>, <see cref="Item.Turned"/>), so a grid is an ordinary row
    /// of slots and a move is one write. What is taken is a bit row per line of cells.
    /// </summary>
    public static class RaidPack
    {
        public const int MaxWide = 16, MaxHigh = 72;

        public static void Shape(in Item item, bool turned, out int wide, out int high)
        {
            ref readonly var d = ref ItemCatalog.Get(item);
            int w = d.Wide, h = d.High;
            if (item.Def == ItemCatalog.UnknownThing) { w = item.Count >> 3; h = item.Count & 7; }
            wide = turned ? h : w;
            high = turned ? w : h;
        }

        /// <summary>Cells of a pack; without one there is room for a coat's worth.</summary>
        public static void Space(in Item pack, out int wide, out int high)
        {
            int size = pack.IsEmpty ? 0 : 1 + (int)pack.Rarity;
            wide = size <= 1 ? 5 : 6;
            high = size switch { 0 => 4, 1 => 5, 2 => 5, 3 => 6, 4 => 7, _ => 8 };
        }

        public static void Mark(Span<ushort> rows, in Item it)
        {
            Shape(in it, it.Turned, out int w, out int h);
            int line = ((1 << w) - 1) << it.X;
            for (int y = it.Y; y < it.Y + h && y < rows.Length; y++) rows[y] |= (ushort)line;
        }

        /// <summary>Fill <paramref name="rows"/> with the taken cells, a bit per column.</summary>
        public static void Taken<T>(in T slots, in RaidGrid g, Span<ushort> rows, int except = -1) where T : struct, IItemSlots
        {
            rows.Clear();
            for (int i = g.First; i < g.First + g.Count; i++)
            {
                if (i == except) continue;
                Item it = slots.Get(i);
                if (!it.IsEmpty) Mark(rows, in it);
            }
        }

        public static bool FitsAt(ReadOnlySpan<ushort> taken, in RaidGrid g, in Item item, int x, int y, bool turned)
        {
            Shape(in item, turned, out int w, out int h);
            if (x < 0 || y < 0 || x + w > g.Wide || y + h > g.High || g.Small && w * h > 1) return false;
            int line = ((1 << w) - 1) << x;
            for (int i = y; i < y + h; i++) if ((taken[i] & line) != 0) return false;
            return true;
        }

        /// <summary>First place an item fits, top left first, as it lies before turned.</summary>
        public static bool FindRoom(ReadOnlySpan<ushort> taken, in RaidGrid g, ref Item item)
        {
            bool first = item.Turned;
            Shape(in item, false, out int sw, out int sh);
            for (int t = 0; t < (sw == sh ? 1 : 2); t++)
            {
                bool turned = t == 0 ? first : !first;
                for (int y = 0; y < g.High; y++)
                    for (int x = 0; x < g.Wide; x++)
                    {
                        if (!FitsAt(taken, in g, in item, x, y, turned)) continue;
                        item.X = x;
                        item.Y = y;
                        item.Turned = turned;
                        return true;
                    }
            }
            return false;
        }

        static int FreeSlot<T>(in T slots, in RaidGrid g) where T : struct, IItemSlots
        {
            for (int i = g.First; i < g.First + g.Count; i++) if (slots.Get(i).IsEmpty) return i;
            return -1;
        }

        /// <summary>Put an item in wherever it fits.</summary>
        public static LootResult Add<T>(ref T slots, in RaidGrid g, Item item) where T : struct, IItemSlots
        {
            if (item.IsEmpty) return LootResult.NothingThere;
            int free = FreeSlot(in slots, in g);
            if (free < 0) return LootResult.NoRoom;
            Span<ushort> taken = stackalloc ushort[MaxHigh];
            Taken(in slots, in g, taken);
            item.Turned = false; // things lie the way they are drawn unless there is no other way
            if (!FindRoom(taken, in g, ref item)) return LootResult.NoRoom;
            slots.Set(free, item);
            return LootResult.Ok;
        }

        /// <summary>Put an item at a cell. <paramref name="at"/> is its slot when it already lies in this grid, or -1.</summary>
        public static LootResult Put<T>(ref T slots, in RaidGrid g, int at, Item item, int x, int y, bool turned) where T : struct, IItemSlots
        {
            if (item.IsEmpty) return LootResult.NothingThere;
            Span<ushort> taken = stackalloc ushort[MaxHigh];
            Taken(in slots, in g, taken, at);
            if (!FitsAt(taken, in g, in item, x, y, turned)) return LootResult.NoRoom;
            if (at < 0) at = FreeSlot(in slots, in g);
            if (at < 0) return LootResult.NoRoom;
            item.X = x;
            item.Y = y;
            item.Turned = turned;
            slots.Set(at, item);
            return LootResult.Ok;
        }

        /// <summary>
        /// Lay everything out again, big things first. Changes nothing and says false when it doesn't all
        /// fit that way.
        /// </summary>
        public static bool Repack<T>(ref T slots, in RaidGrid g) where T : struct, IItemSlots
        {
            Span<int> order = stackalloc int[g.Count];
            int count = 0;
            for (int i = 0; i < g.Count; i++)
            {
                Item it = slots.Get(g.First + i);
                if (it.IsEmpty) continue;
                int key = Bulk(in it), j = count++;
                while (j > 0 && Bulk(slots.Get(order[j - 1])) < key) { order[j] = order[j - 1]; j--; }
                order[j] = g.First + i;
            }
            T laid = slots;
            for (int i = 0; i < g.Count; i++) laid.Set(g.First + i, default);
            Span<ushort> taken = stackalloc ushort[MaxHigh];
            taken.Clear();
            for (int k = 0; k < count; k++)
            {
                Item it = slots.Get(order[k]);
                it.Turned = false;
                if (!FindRoom(taken, in g, ref it)) return false;
                Mark(taken, in it);
                laid.Set(g.First + k, it);
            }
            slots = laid;
            return true;
        }

        // By size, then alike beside alike.
        static int Bulk(in Item it)
        {
            Shape(in it, false, out int w, out int h);
            return ((Math.Max(w, h) * 100 + w * h) << 12) | it.Def;
        }
    }
}
