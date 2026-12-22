using System;

namespace Sapien.Loot
{
    /// <summary>What part of a dungeon a place belongs to: decides what kind of valuables lie there.</summary>
    public enum RaidPlace : byte { Crypts, Works, Water, Town, Count }

    /// <summary>One place where something to search may stand.</summary>
    public readonly struct RaidSpot
    {
        public readonly RaidSource Source;
        public readonly RaidPlace Place;
        /// <summary>0 = the entrance floor; each floor down rolls rarer.</summary>
        public readonly int Floor;
        /// <summary>Behind a locked door: richer, and no key is ever hidden there.</summary>
        public readonly bool Locked;
        /// <summary>How often it is there at all, 0 to 1.</summary>
        public readonly float Chance;
        /// <summary>The room it stands in (-1 = none): a run finds some rooms stripped and some untouched.</summary>
        public readonly int Room;

        public RaidSpot(RaidSource source, RaidPlace place = RaidPlace.Crypts, int floor = 0, bool locked = false, float chance = 1f, int room = -1)
        { Source = source; Place = place; Floor = floor; Locked = locked; Chance = chance; Room = room; }

        /// <summary>Whether spot <paramref name="index"/> is there in the run with this seed. The same on every machine.</summary>
        public static bool IsThere(int seed, int index, float chance, int room = -1)
        {
            if (chance <= 0f) return false;
            var luck = RaidRoll.Luck(seed, room);
            if (luck == RoomLuck.Untouched) return true;
            if (luck == RoomLuck.Stripped) chance *= RaidRoll.StrippedChance;
            return chance >= 1f || new LootRng(((ulong)(uint)seed << 32) ^ (ulong)(uint)(index + 1) * 0x9E3779B1UL).Unit() < chance;
        }
    }

    /// <summary>One bit for every container a dungeon can hold.</summary>
    public struct RaidMask : IEquatable<RaidMask>
    {
        public const int Size = 320;
        public ulong A, B, C, D, E;

        public bool this[int i]
        {
            readonly get
            {
                if ((uint)i >= Size) return false;
                ulong w = (i >> 6) switch { 0 => A, 1 => B, 2 => C, 3 => D, _ => E };
                return (w & (1UL << (i & 63))) != 0;
            }
            set
            {
                if ((uint)i >= Size) return;
                ulong bit = 1UL << (i & 63);
                switch (i >> 6)
                {
                    case 0: A = value ? A | bit : A & ~bit; break;
                    case 1: B = value ? B | bit : B & ~bit; break;
                    case 2: C = value ? C | bit : C & ~bit; break;
                    case 3: D = value ? D | bit : D & ~bit; break;
                    default: E = value ? E | bit : E & ~bit; break;
                }
            }
        }

        public readonly bool Any => (A | B | C | D | E) != 0;
        public readonly bool Equals(RaidMask o) => A == o.A && B == o.B && C == o.C && D == o.D && E == o.E;
        public override readonly bool Equals(object o) => o is RaidMask m && Equals(m);
        public override readonly int GetHashCode() => HashCode.Combine(A, B, C, D, E);
    }
}
