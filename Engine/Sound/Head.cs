using System;
using System.Numerics;

namespace Sapien.Sound
{
    public enum Speakers : byte
    {
        /// <summary>Two loudspeakers: only loudness tells left from right.</summary>
        Loudspeakers,
        /// <summary>Each ear on its own: the far one hears later and duller, as behind a real head.</summary>
        Headphones,
    }

    /// <summary>The listener for one block: where the ears are and what is to their right.</summary>
    public struct Listener
    {
        public Vector3 At, Forward, Right;

        public static Listener Origin => new Listener { Forward = Vector3.UnitZ, Right = Vector3.UnitX };
    }

    /// <summary>What one ear gets of a sound from one direction.</summary>
    public struct EarView
    {
        public float Gain;
        /// <summary>Seconds later than at the nearest point of the head: never early, or the start of a blow would be cut.</summary>
        public float Late;
        /// <summary>What is left of the highs, against the lows: above 1 on the side of the sound, down to a tenth behind the head.</summary>
        public float Highs;
    }

    /// <summary>A sphere for a head (Brown and Duda, 1998): the delay and the shadow for any direction, from the angle to the ear alone.</summary>
    public static class Head
    {
        const float Radius = 0.0875f, Speed = 343f;
        /// <summary>The shadow sets in around here (Hz).</summary>
        public const float Corner = Speed / Radius / MathF.PI;
        const float Least = 0.1f, Darkest = 150f / 180f * MathF.PI;

        /// <param name="direction">Unit vector from the listener to the sound.</param>
        /// <param name="spread">0 a point, 1 from all around: something wide, or closer than the head can tell.</param>
        public static void Look(in Listener ear, Vector3 direction, float spread, Speakers mode, out EarView left, out EarView right)
        {
            float side = Math.Clamp(Vector3.Dot(direction, ear.Right), -1f, 1f) * (1f - spread);
            float ahead = Vector3.Dot(direction, ear.Forward) * (1f - spread);
            // Behind, the ear itself is in the way: the one thing that tells front from back.
            float back = 1f - 0.4f * Math.Max(0f, -ahead);
            if (mode == Speakers.Loudspeakers)
            {
                float turn = (side * 0.85f + 1f) * MathF.PI * 0.25f;
                left = new EarView { Gain = MathF.Cos(turn) * 1.2f, Highs = back };
                right = new EarView { Gain = MathF.Sin(turn) * 1.2f, Highs = back };
                return;
            }
            left = Ear(MathF.Acos(-side), back);
            right = Ear(MathF.Acos(side), back);
        }

        static EarView Ear(float angle, float back)
        {
            float late = 1f + (angle < MathF.PI / 2f ? -MathF.Cos(angle) : angle - MathF.PI / 2f);
            float highs = 1f + Least / 2f + (1f - Least / 2f) * MathF.Cos(angle / Darkest * MathF.PI);
            // The sphere leaves the lows alike in both ears. Close to a real head the far ear loses a little there too.
            float gain = 0.85f + 0.15f * MathF.Cos(angle);
            return new EarView { Gain = gain, Late = late * Radius / Speed, Highs = Math.Max(Least, highs) * back };
        }
    }
}
