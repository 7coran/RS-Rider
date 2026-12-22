using System;

namespace Sapien.Guild
{
    /// <summary>Things that count towards a share. Stable order.</summary>
    public enum Deed : byte
    {
        Kill, StrongKill, Boss, Chest, Quest, GroupDungeon, RaidTreasure, RaidGuardian,
        // these a contract may ask for too, in the order of WeekDeed
        RunOut, OrderDone, TruceKept, GiantFelled, EventWon, OreWorked, RaceUnderPar,
    }

    /// <summary>
    /// Turns play into a week's share for one account. Only doing things counts, standing about gives nothing, and effort can't
    /// run faster than one and a half times the clock, so no trick turns a week into an hour.
    /// </summary>
    public struct ShareMeter
    {
        /// <summary>Most of a share that can come out of extraction dungeons.</summary>
        public const int MostFromRaids = HouseRules.Share / 3;
        /// <summary>Effort that can arrive at once (a big quest handed in after a long fight).</summary>
        public const int Burst = 900;

        public int Week, Earned, FromRaids;
        /// <summary>Room for effort at <see cref="At"/>, in half seconds.</summary>
        public int Room;
        public long At;

        /// <summary>Seconds a deed stands for: about what it takes at a normal pace.</summary>
        public static int Worth(Deed d) => d switch
        {
            Deed.Kill => 12, Deed.StrongKill => 60, Deed.Boss => 240, Deed.Chest => 20, Deed.Quest => 300, Deed.GroupDungeon => 600,
            Deed.RaidTreasure => 60, Deed.RunOut => 480, Deed.OrderDone => 180, Deed.OreWorked => 60, Deed.TruceKept or Deed.RaceUnderPar => 60, _ => 240,
        };

        static bool Raid(Deed d) => d is Deed.RaidTreasure or Deed.RaidGuardian or Deed.RunOut or Deed.OrderDone or Deed.TruceKept;

        /// <summary>Count a deed. Returns the effort to hand to the house, 0 when the week's share is full.</summary>
        public int Add(Deed deed, long now)
        {
            int week = HouseRules.Week(now);
            if (week > Week) { Week = week; Earned = FromRaids = 0; }
            if (At == 0) Room = 2 * Burst;
            if (now > At) // a clock that jumps back earns nothing until it has caught up
            {
                Room = (int)Math.Min(2 * Burst, Room + (now - At) * 3);
                At = now;
            }
            int n = Math.Min(Worth(deed), Math.Min(HouseRules.Share - Earned, Room / 2));
            if (Raid(deed)) n = Math.Min(n, MostFromRaids - FromRaids);
            if (n <= 0) return 0;
            Room -= 2 * n;
            Earned += n;
            if (Raid(deed)) FromRaids += n;
            return n;
        }
    }
}
