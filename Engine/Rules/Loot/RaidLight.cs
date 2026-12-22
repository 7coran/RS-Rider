using System;

namespace Sapien.Loot
{
    /// <summary>What stands by the way in an extraction dungeon and makes a noise when somebody runs past.</summary>
    public enum RaidAlarm : byte { Bats, Chains, Bones, Count }

    /// <summary>
    /// How well somebody can be seen in an extraction dungeon: 0 in the dark, 1 under a lamp. The same rule for
    /// creatures, the player's own sign on screen and Blender/envpipe/raid/lightcheck.py, which measures the plan with it.
    /// </summary>
    public static class RaidLight
    {
        /// <summary>Below this the dark hides; from <see cref="Seen"/> on a player shows from afar.</summary>
        public const float Hidden = 0.2f, Seen = 0.55f;
        const float Strength = 1.5f;
        /// <summary>Height of what is looked at: the chest.</summary>
        public const float Chest = 1.2f;
        /// <summary>Everybody within this distance of a carried lantern is lit by it (metres).</summary>
        public const float LanternReach = 11f;

        /// <summary>What one lamp adds, by the square of its distance and how far it reaches.</summary>
        public static float Glow(float distanceSquared, float reach)
        {
            float k = 1f - distanceSquared / (reach * reach);
            return k <= 0f ? 0f : Strength * k * k;
        }

        /// <summary>How far each kind of alarm is heard (metres).</summary>
        public static float Carries(RaidAlarm what) => what switch { RaidAlarm.Bats => 55f, RaidAlarm.Chains => 45f, _ => 40f };

        /// <summary>Whether somebody passing at this speed (m/s) sets one off. Aiming slows a player enough to pass.</summary>
        public static bool SetsOff(float speed, float distance, float reach) => distance <= reach && speed > QuietSpeed;

        /// <summary>Slower than this nothing on foot is heard (aiming walks at 3.8 m/s, a run is 6.2).</summary>
        public const float QuietSpeed = 4.2f;

        /// <summary>Loudness of the water coming in, 0 to 1: from five minutes before the end, and first at the bottom.</summary>
        public static float Tide(float secondsLeft, float depth)
        {
            float t = 1f - Math.Clamp(secondsLeft / 300f, 0f, 1f), near = 0.3f + 0.7f * Math.Clamp(depth, 0f, 1f);
            return Math.Min(1f, t * (0.4f + 0.6f * t) * near * 1.2f);
        }
    }
}
