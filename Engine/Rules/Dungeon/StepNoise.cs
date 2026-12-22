using System;

namespace Sapien.Dungeon
{
    /// <summary>
    /// How far feet are heard, the same for players and creatures. Speed is paid for in noise: a run carries as far as
    /// the floor says, a sprint or a chain of dashes further, and whoever hops is heard at every landing.
    /// </summary>
    public static class StepNoise
    {
        public const float Run = 6.5f, Most = 1.5f;

        /// <summary>Factor on a step's reach at this speed over the ground (m/s).</summary>
        public static float Speed(float speed) => Math.Clamp(1f + (speed - Run) / 13f, 1f, Most);

        /// <summary>Falling slower than this lands without a sound (m/s): stepping down, not jumping.</summary>
        public const float SoftFall = 4f;

        /// <summary>Factor on a step's reach for a landing: how hard, and how fast one goes on.</summary>
        public static float Landing(float fall, float speed) => fall < SoftFall ? 0f : Math.Clamp(fall / 9f, 0.6f, 1.6f) * Speed(speed);
    }
}
