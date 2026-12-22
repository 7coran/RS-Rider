using System;
using System.Collections.Generic;

namespace Sapien.Accounts
{
    public enum HandsVerdict : byte
    {
        /// <summary>Two people, or too little seen to say otherwise.</summary>
        Apart,
        /// <summary>Hardly ever active in the same second: one person going from window to window.</summary>
        TakingTurns,
        /// <summary>The same keys at the same moments: one keyboard for several games.</summary>
        Copied,
    }

    /// <summary>
    /// Finds one person playing several accounts at the same time, from when they press things and nothing else. No addresses, no
    /// hardware numbers. Compared are only accounts that build the same guild house, an hour at a time. The answer never
    /// punishes anybody: such accounts count as one person when a guild house counts people.
    /// It can't see accounts that are played on different evenings, or that a program plays.
    /// </summary>
    public sealed class SameHands
    {
        public const int Seconds = 3600;
        /// <summary>Tenths of a second in which something was pressed, per second.</summary>
        const int Tenths = 10;
        /// <summary>Seconds together that chance alone must predict before a verdict: about 20 minutes each of real play.</summary>
        public const int EnoughOverlap = 300, EnoughPresses = 600;
        public const double Turns = 0.2, Same = 0.6;

        sealed class Hour
        {
            public readonly ulong[] Active = new ulong[(Seconds + 63) / 64];
            public readonly ushort[] Presses = new ushort[Seconds];
        }

        readonly Dictionary<long, Hour> _hours = new Dictionary<long, Hour>();
        public int Second { get; private set; }

        /// <summary>
        /// One second of an account's play. <paramref name="active"/>: they moved the aim or pressed something, by hand.
        /// Bit n of <paramref name="presses"/>: a key went down in tenth n of the second.
        /// </summary>
        public void Add(long account, bool active, ushort presses)
        {
            if (!_hours.TryGetValue(account, out Hour h)) _hours[account] = h = new Hour();
            if (active || presses != 0) h.Active[Second / 64] |= 1UL << (Second % 64);
            h.Presses[Second] = presses;
        }

        /// <summary>Once a second after everybody's <see cref="Add"/>. True when the hour is full: compare, then <see cref="Clear"/>.</summary>
        public bool Turn() => ++Second >= Seconds;

        public void Clear() { _hours.Clear(); Second = 0; }

        public HandsVerdict Compare(long a, long b)
        {
            if (!_hours.TryGetValue(a, out Hour x) || !_hours.TryGetValue(b, out Hour y)) return HandsVerdict.Apart;
            int nx = 0, ny = 0, both = 0;
            for (int i = 0; i < x.Active.Length; i++) { nx += Bits(x.Active[i]); ny += Bits(y.Active[i]); both += Bits(x.Active[i] & y.Active[i]); }

            // Copied keys arrive within a tenth or so of each other, whichever window comes first.
            int px = 0, met = 0, py = 0;
            for (int s = 0; s < Second; s++)
            {
                uint near = Spread(y, s);
                px += Bits(x.Presses[s]);
                py += Bits(y.Presses[s]);
                met += Bits(x.Presses[s] & near);
            }
            // What two strangers pressing this often would meet by chance is taken off.
            if (px >= EnoughPresses && py >= EnoughPresses && Second > 0)
            {
                double chance = Math.Min(1, 3.0 * py / (Second * Tenths)), share = (double)met / px;
                if (chance < 0.9 && (share - chance) / (1 - chance) > Same) return HandsVerdict.Copied;
            }
            double expected = (double)nx * ny / Math.Max(1, Second);
            return expected >= EnoughOverlap && both < expected * Turns ? HandsVerdict.TakingTurns : HandsVerdict.Apart;
        }

        static uint Spread(Hour h, int s)
        {
            uint p = h.Presses[s], near = p | p << 1 | p >> 1;
            if (s > 0) near |= (uint)h.Presses[s - 1] >> (Tenths - 1) & 1;
            if (s + 1 < Seconds) near |= (h.Presses[s + 1] & 1u) << (Tenths - 1);
            return near & ((1 << Tenths) - 1);
        }

        static int Bits(ulong v)
        {
            v -= v >> 1 & 0x5555555555555555;
            v = (v & 0x3333333333333333) + (v >> 2 & 0x3333333333333333);
            return (int)(((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0F) * 0x0101010101010101 >> 56);
        }
    }
}
