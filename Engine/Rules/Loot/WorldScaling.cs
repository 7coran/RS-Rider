using System;
using Sapien.Progression;

namespace Sapien.Loot
{
    /// <summary>
    /// The world scales around each player. Enemies follow a character's level, never their gear, so a
    /// better item is always real power. An enemy has one pool of health; how much of it a hit takes
    /// depends on who hits, so a level 5 and a level 40 can fight the same rat fairly.
    ///
    /// "x" below is the level with its XP bar as a fraction (7.5 = halfway through level 7). Enemies
    /// climb with x while a character's own strength steps up on the level itself, so a level-up is
    /// always a gain and the world then closes the gap slowly.
    /// </summary>
    public static class WorldScaling
    {
        /// <summary>Strength gained by a level itself, before gear.</summary>
        public const double PerLevel = 1.03;
        /// <summary>How far a dangerous place comes down to meet a low character.</summary>
        public const float MaxAbove = 3f;
        /// <summary>How far an old place trails behind a high character.</summary>
        public const float MaxBehind = 2f;
        const float BehindRate = 0.2f;
        /// <summary>Health of a level 1 character in level 1 commons.</summary>
        public const float BaseHealth = 100f;
        /// <summary>Most that gear and level can add to damage, and to health, against another player.</summary>
        public const float DuelEdge = 1.25f;

        public static float ExactLevel(int totalXp)
        {
            XpCurve.Progress(totalXp, out int into, out int span);
            return XpCurve.LevelForXp(totalXp) + (span > 0 ? into / (float)span : 0f);
        }

        /// <summary>The level an enemy of <paramref name="home"/> level fights a character of level x at.</summary>
        public static float EnemyLevel(float x, float home)
        {
            if (x < home) return Math.Max(x, home - MaxAbove);
            return x - Math.Min(MaxBehind, BehindRate * (x - home));
        }

        /// <summary>Strength of a character: gear and level together, 1 for level 1 in level 1 commons.</summary>
        public static double Strength(int level, double itemLevel) =>
            GearRules.Power(itemLevel - GearRules.PerLevel) * Math.Pow(PerLevel, level - 1);

        /// <summary>Strength an enemy of a level is matched against: a character in commons of that level.</summary>
        public static double Toughness(double enemyLevel) =>
            GearRules.Power(GearRules.PerLevel * (enemyLevel - 1.0)) * Math.Pow(PerLevel, enemyLevel - 1.0);

        /// <summary>
        /// Multiplier on a player's hit against an enemy. Also turns that enemy's health into the
        /// numbers the player sees: shown = real * <see cref="Toughness"/>.
        /// </summary>
        public static float DamageToEnemy(int level, float attackLevel, float enemyLevel) =>
            (float)(Strength(level, attackLevel) / Toughness(enemyLevel));

        /// <summary>
        /// Damage of an enemy's strike to a player. Strikes are tuned at the enemy's home level against
        /// <see cref="XpCurve.PlayerMaxHealth"/>; they take the same share of a matched character at any level.
        /// </summary>
        public static float DamageToPlayer(float tuned, int home, float enemyLevel) =>
            (float)(tuned / XpCurve.PlayerMaxHealth(home) * BaseHealth * Toughness(enemyLevel));

        public static int MaxHealth(int level, float armourLevel) => Math.Max(1, (int)Math.Round(BaseHealth * Strength(level, armourLevel)));

        /// <summary>
        /// Multiplier on healing. A heal takes the same share of a matched character's health bar at any
        /// level; the healer's gear counts against their own level, so friends of different levels can group.
        /// </summary>
        public static float Healing(int healerLevel, float attackLevel, int targetLevel) =>
            (float)(Strength(targetLevel, GearRules.PerLevel * targetLevel) * GearRules.Power(attackLevel - GearRules.PerLevel * healerLevel));

        /// <summary>
        /// Damage between players, for a hit tuned against <see cref="BaseHealth"/>. The stronger side gets
        /// at most <see cref="DuelEdge"/> each way whatever the levels and item levels.
        /// </summary>
        public static float DamageInDuel(float amount, double attackerAttack, double victimAttack, double attackerHealth, double victimHealth, int victimMaxHealth, float traits)
        {
            double hit = Clamp(attackerAttack / victimAttack * traits);
            double bulk = Clamp(victimHealth / attackerHealth);
            return (float)(amount / BaseHealth * victimMaxHealth * hit / bulk);
        }

        static double Clamp(double ratio) => ratio > DuelEdge ? DuelEdge : ratio < 1.0 / DuelEdge ? 1.0 / DuelEdge : ratio;

        /// <summary>Base level of what an enemy or chest leaves for this character.</summary>
        public static int LootLevel(int level, float enemyLevel) =>
            Math.Max(1, Math.Min(XpCurve.MaxLevel, Math.Min((int)Math.Floor(enemyLevel), level + GearRules.LevelsAhead)));
    }
}
