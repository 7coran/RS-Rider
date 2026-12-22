using System;

namespace Sapien.Loot
{
    /// <summary>Which end of an extraction dungeon a party came in at. An exit can be kept for one of them, so that the way out lies across the map.</summary>
    public enum RaidSide : byte { Any, Sea, Church }

    /// <summary>What the roll of a run needs to know of an exit.</summary>
    public readonly struct ExitOdds
    {
        public readonly RaidSide Side;
        /// <summary>Asks for nothing (no fare, hour, machine or empty back): can be promised to somebody.</summary>
        public readonly bool Free;
        /// <summary>How often it is open when nobody has been promised it, 0 to 1.</summary>
        public readonly float Chance;
        public ExitOdds(RaidSide side, bool free, float chance) { Side = side; Free = free; Chance = chance; }
    }

    /// <summary>The ways out of one run, one bit for each exit.</summary>
    public struct RaidWays
    {
        public int Open;
        /// <summary>What those who came in at each end are told on the way in: one exit that is open.</summary>
        public int Sea, Church;
        public readonly int Told(RaidSide side) => side switch { RaidSide.Sea => Sea, RaidSide.Church => Church, _ => Sea | Church };
    }

    /// <summary>How well a room fared before the players came.</summary>
    public enum RoomLuck : sbyte { Stripped = -1, Usual = 0, Untouched = 1 }

    /// <summary>
    /// What changes from run to run: which exits open, how each room is arranged, which rooms somebody has already
    /// been through. Exits are the server's secret; the rest follows from the run's seed on every machine.
    /// </summary>
    public static class RaidRoll
    {
        public const int MostExits = 31;
        public const float StrippedShare = 0.12f, UntouchedShare = 0.08f, StrippedChance = 0.35f;

        /// <summary>
        /// Roll the exits: each end is promised one that asks for nothing, another one than last time where there is
        /// a choice, and at least one that everybody may use is open as well.
        /// </summary>
        public static RaidWays Exits(ref LootRng rng, ReadOnlySpan<ExitOdds> exits, in RaidWays last = default)
        {
            int n = Math.Min(exits.Length, MostExits), shared = 0;
            var ways = new RaidWays();
            for (int i = 0; i < n; i++)
            {
                if (exits[i].Side == RaidSide.Any) shared |= 1 << i;
                if (rng.Chance(exits[i].Chance)) ways.Open |= 1 << i;
            }
            ways.Sea = Promise(ref rng, exits, n, RaidSide.Sea, last.Sea);
            ways.Church = Promise(ref rng, exits, n, RaidSide.Church, last.Church);
            ways.Open |= ways.Sea | ways.Church;
            if (shared != 0 && (ways.Open & shared) == 0) ways.Open |= Pick(ref rng, shared);
            return ways;
        }

        /// <summary>
        /// Exits a player who comes in needs for a task or a bet. They open, but never one that somebody has already
        /// <paramref name="seen"/> shut. Returns which of them are open.
        /// </summary>
        public static int Promise(ref RaidWays ways, int wanted, int seen)
        {
            ways.Open |= wanted & ~seen;
            return wanted & ways.Open;
        }

        static int Promise(ref LootRng rng, ReadOnlySpan<ExitOdds> exits, int n, RaidSide side, int last)
        {
            int own = 0, any = 0;
            for (int i = 0; i < n; i++)
            {
                if (!exits[i].Free || exits[i].Chance <= 0f) continue;
                if (exits[i].Side == side) own |= 1 << i;
                else if (exits[i].Side == RaidSide.Any) any |= 1 << i;
            }
            int from = own != 0 ? own : any;
            // Twice in a row is possible, but half as likely as it would be.
            if ((from & ~last) != 0 && rng.Chance(0.5f)) from &= ~last;
            return Pick(ref rng, from);
        }

        static int Pick(ref LootRng rng, int from)
        {
            if (from == 0) return 0;
            int left = 0;
            for (int rest = from; rest != 0; rest &= rest - 1) left++;
            left = rng.Below(left);
            for (int i = 0; i < 32; i++)
                if ((from & 1 << i) != 0 && left-- == 0) return 1 << i;
            return 0;
        }

        /// <summary>Which arrangement a room has in the run with this seed: 1 (as drawn) to <paramref name="count"/>.</summary>
        public static int Arrangement(int seed, int room, int count) => count <= 1 ? 1 : 1 + Of(seed, room, 0x5A17u).Below(count);

        public static RoomLuck Luck(int seed, int room)
        {
            if (room < 0) return RoomLuck.Usual;
            float u = Of(seed, room, 0x10C4u).Unit();
            return u < StrippedShare ? RoomLuck.Stripped : u < StrippedShare + UntouchedShare ? RoomLuck.Untouched : RoomLuck.Usual;
        }

        static LootRng Of(int seed, int room, uint what) => new LootRng(((ulong)(uint)seed << 32) ^ (ulong)(uint)(room + 1) * 0x9E3779B1UL ^ (ulong)what << 48);
    }
}
