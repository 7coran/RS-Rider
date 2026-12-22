namespace Sapien.Progression
{
    /// <summary>
    /// Experience and levels (engine-free, unit tested). Docs/Zones/LANTERN_DEEP.md: level 2 at 100 XP,
    /// level 10 at 4500 XP total, so reaching level L takes 100 * (L - 1) * L / 2 XP in all
    /// (each level n -> n + 1 costs 100 * n). Mob kills give 10 XP per mob level.
    /// </summary>
    public static class XpCurve
    {
        /// <summary>Highest level a character can reach (Lantern Deep's band tops out at 10).</summary>
        public const int MaxLevel = 60;

        /// <summary>Total XP needed to stand at <paramref name="level"/> (level 1 = 0).</summary>
        public static int TotalForLevel(int level)
        {
            if (level <= 1) return 0;
            if (level > MaxLevel) level = MaxLevel;
            return 50 * (level - 1) * level;
        }

        /// <summary>XP from <paramref name="level"/> to the next one.</summary>
        public static int ToNext(int level) => level >= MaxLevel ? 0 : TotalForLevel(level + 1) - TotalForLevel(level);

        /// <summary>The level a character with <paramref name="totalXp"/> stands at.</summary>
        public static int LevelForXp(int totalXp)
        {
            int level = 1;
            while (level < MaxLevel && totalXp >= TotalForLevel(level + 1)) level++;
            return level;
        }

        /// <summary>XP into the current level and the size of that level, for the XP bar.</summary>
        public static void Progress(int totalXp, out int into, out int span)
        {
            int level = LevelForXp(totalXp);
            into = totalXp - TotalForLevel(level);
            span = ToNext(level);
        }

        /// <summary>XP for killing a mob of <paramref name="mobLevel"/>.</summary>
        public static int KillXp(int mobLevel) => 10 * (mobLevel < 1 ? 1 : mobLevel);

        /// <summary>Player hit points at a level: 100 at level 1, +20 per level.</summary>
        public static int PlayerMaxHealth(int level, int baseHealth = 100, int perLevel = 20) =>
            baseHealth + perLevel * ((level < 1 ? 1 : level) - 1);
    }
}
