using System;
using System.Numerics;

namespace Sapien.Loot
{
    /// <summary>What a player is told of the rock they stand at.</summary>
    public struct OreNews
    {
        /// <summary>The number of its body; 0 = none near.</summary>
        public int Body;
        /// <summary>For <see cref="Ore.Flaw"/>.</summary>
        public short Seed;
        public byte Grade, Strikes, Good;
        /// <summary>One has broken it, and it gives one nothing for a while.</summary>
        public bool Done;
        /// <summary>The last strike met the flaw, and its tick.</summary>
        public bool Met;
        public int LastTick;
    }

    /// <summary>
    /// Rock that is worked by aim. A flaw runs over it, and only a strike that meets the flaw brings good pieces out. Six strikes break it,
    /// good or bad, so hammering wastes it. Any weapon will do and its damage counts for nothing. Everybody works the rock for themselves:
    /// nobody takes it from anybody.
    /// </summary>
    public static class Ore
    {
        public const int Strikes = 6, Grades = 3;
        /// <summary>Between two strikes of one person; what hits sooner is dust.</summary>
        public const int BetweenTicks = 24;
        /// <summary>A rock is whole again for somebody after this long: a round through the city, not a place to stand all day.</summary>
        public const int RestTicks = 3 * 60 * 60 * 60;
        /// <summary>Strikes are forgotten when somebody walks off for so long.</summary>
        public const int LeaveTicks = 90 * 60;
        public const float FlawRadius = 0.24f, Wide = 0.95f;

        /// <summary>Where the flaw is, from the rock's foot. The same for everybody, on the server and in the picture.</summary>
        public static Vector3 Flaw(int seed, int grade, double tick)
        {
            float t = (float)(tick % (60 * 60 * 24) / 60.0) * (0.75f + 0.25f * grade), s = seed % 97;
            float turn = s + 0.35f * t + 1.2f * MathF.Sin(0.8f * t + s), high = 0.85f + 0.4f * MathF.Sin(1.15f * t + s * 1.7f);
            return new Vector3(MathF.Sin(turn) * Wide, high, MathF.Cos(turn) * Wide);
        }

        /// <summary>Does this line meet the flaw, and not the back of the rock?</summary>
        public static bool Meets(Vector3 rock, Vector3 flaw, Vector3 from, Vector3 way)
        {
            var to = rock + flaw - from;
            float along = Vector3.Dot(to, way);
            return along > 0f && (to - way * along).LengthSquared() <= FlawRadius * FlawRadius && Vector3.Dot(flaw with { Y = 0f }, way) < 0f;
        }

        /// <summary>What so many good strikes bring out, on top of one common piece for the work.</summary>
        public static (Rarity rarity, int count)[] Pays(int good, int grade) => good switch
        {
            >= Strikes => grade >= Grades ? new[] { (Rarity.Uncommon, 2), (Rarity.Rare, 2) } : new[] { (Rarity.Uncommon, 2), (Rarity.Rare, 1) },
            5 => new[] { (Rarity.Uncommon, 1), (Rarity.Rare, 1) },
            4 => new[] { (Rarity.Uncommon, 2) },
            3 => new[] { (Rarity.Uncommon, 1) },
            _ => Array.Empty<(Rarity, int)>(),
        };
    }
}
