using System;

namespace Sapien.Senses
{
    /// <summary>Slots for marks: the replicated component on the player, or a plain array in tests.</summary>
    public interface ISenseSlots
    {
        int Capacity { get; }
        SenseMark Get(int i);
        void Set(int i, in SenseMark mark);
    }

    /// <summary>
    /// Keeps a player's marks: news about the same thing replaces the old, and when all slots are taken the least
    /// useful goes. Changes a slot only when something in it really changed, so that quiet moments cost nothing to send.
    /// </summary>
    public static class SenseBoard
    {
        /// <summary>Put a mark up. False if everything there matters more.</summary>
        public static bool Put<T>(ref T slots, in SenseMark mark, int tick) where T : struct, ISenseSlots
        {
            int at = -1, worst = Weight(mark, tick);
            for (int i = 0; i < slots.Capacity; i++)
            {
                SenseMark m = slots.Get(i);
                if (!m.Alive(tick)) { if (worst > int.MinValue) { at = i; worst = int.MinValue; } continue; }
                if (m.About == mark.About && Same(m.What, mark.What))
                {
                    // What is seen now is not overwritten by what was only heard.
                    if (Rank(m.What) > Rank(mark.What)) return false;
                    if (!m.Equals(mark)) slots.Set(i, mark);
                    return true;
                }
                int w = Weight(m, tick);
                if (w < worst) { worst = w; at = i; }
            }
            if (at < 0) return false;
            slots.Set(at, mark);
            return true;
        }

        /// <summary>Take down every mark of a kind, or about somebody (0 = anybody).</summary>
        public static void Drop<T>(ref T slots, SenseKind kind, ushort about = 0) where T : struct, ISenseSlots
        {
            for (int i = 0; i < slots.Capacity; i++)
            {
                SenseMark m = slots.Get(i);
                if (m.What == kind && (about == 0 || m.About == about)) slots.Set(i, default);
            }
        }

        /// <summary>Forget everybody's place about one player (they went under a veil).</summary>
        public static void Forget<T>(ref T slots, ushort about) where T : struct, ISenseSlots
        {
            for (int i = 0; i < slots.Capacity; i++)
            {
                SenseMark m = slots.Get(i);
                if (m.About == about && Rank(m.What) > 0) slots.Set(i, default);
            }
        }

        /// <summary>Clear what has run out, so that it stops being sent. True if anything changed.</summary>
        public static bool Sweep<T>(ref T slots, int tick) where T : struct, ISenseSlots
        {
            bool any = false;
            for (int i = 0; i < slots.Capacity; i++)
            {
                SenseMark m = slots.Get(i);
                if (m.Kind == 0 || m.Alive(tick)) continue;
                slots.Set(i, default);
                any = true;
            }
            return any;
        }

        /// <summary>How sure a mark about somebody's place is; 0 for things and directions.</summary>
        static int Rank(SenseKind k) => k switch { SenseKind.Called => 3, SenseKind.LastSeen => 2, SenseKind.Shot => 1, SenseKind.Step => 1, _ => 0 };
        static bool Same(SenseKind a, SenseKind b) => a == b || Rank(a) > 0 && Rank(b) > 0;

        static int Weight(in SenseMark m, int tick)
        {
            int kind = m.What switch
            {
                SenseKind.Pin => 9, SenseKind.Called => 8, SenseKind.Key => 7, SenseKind.LastSeen => 6, SenseKind.Shot => 5,
                SenseKind.Snare => 5, SenseKind.Eye => 5, SenseKind.Step => 4, SenseKind.Loot => 3, SenseKind.Scent => 2, _ => 1,
            };
            return kind * 1000 + m.Level * 100 + Math.Clamp((m.End - tick) / 8, 0, 99);
        }
    }

    /// <summary>
    /// Map pins for the party, sent through the input's edit fields: a whole metre each way, and the floor.
    /// </summary>
    public static class PinEdit
    {
        public const byte Set = 208, Clear = 209;
        public static bool IsPin(byte index) => index is Set or Clear;

        /// <summary>13 bits of x and z (4 km either way), 5 of the floor, 1 that flips with each pin so that the same place can be marked again.</summary>
        public static uint Pack(float x, float z, int floor, bool flip) =>
            (uint)(Math.Clamp((int)MathF.Round(x), -4096, 4095) & 8191) | (uint)(Math.Clamp((int)MathF.Round(z), -4096, 4095) & 8191) << 13
            | (uint)Math.Clamp(floor, 0, 31) << 26 | (flip ? 1u << 31 : 0u);

        public static void Unpack(uint v, out int x, out int z, out int floor)
        {
            x = (int)(v & 8191) << 19 >> 19;
            z = (int)(v >> 13 & 8191) << 19 >> 19;
            floor = (int)(v >> 26 & 31);
        }
    }
}
