using System;
using System.Numerics;

namespace Sapien
{
    /// <summary>The few float helpers the rules share. Plain arithmetic in a fixed order, so client and server agree to the last bit.</summary>
    public static class Maths
    {
        public const float ToRadians = MathF.PI / 180f, ToDegrees = 180f / MathF.PI;

        public static float Clamp(float v, float low, float high) => v < low ? low : v > high ? high : v;
        public static int Clamp(int v, int low, int high) => v < low ? low : v > high ? high : v;
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Sign(float v) => v >= 0f ? 1f : -1f;

        /// <summary>From a to b, never beyond them.</summary>
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        /// <summary>From a to b, and on past them.</summary>
        public static float Mix(float a, float b, float t) => a + (b - a) * t;
        public static Vector3 Mix(Vector3 a, Vector3 b, float t) => a + (b - a) * t;

        public static float Repeat(float v, float length) => Clamp(v - MathF.Floor(v / length) * length, 0f, length);
        /// <summary>The short way round from one angle to another, in degrees.</summary>
        public static float AngleBetween(float from, float to) { float d = Repeat(to - from, 360f); return d > 180f ? d - 360f : d; }
        public static float LerpAngle(float a, float b, float t) => a + AngleBetween(a, b) * Clamp01(t);
        public static float MoveTowards(float v, float target, float step) => MathF.Abs(target - v) <= step ? target : v + Sign(target - v) * step;

        public static Vector3 Unit(Vector3 v, Vector3 otherwise = default)
        {
            float l = v.LengthSquared();
            return l > 1.175494351e-38f ? v * (1f / MathF.Sqrt(l)) : otherwise;
        }

        /// <summary>Turns a vector about the vertical, clockwise from above: yaw 0 looks along +z, 90 along +x.</summary>
        public static Vector3 Turn(float yaw, Vector3 v)
        {
            // through the half angle, the way the game has always done it
            float h = yaw * ToRadians * 0.5f, s = MathF.Sin(h), c = MathF.Cos(h);
            float tx = 2f * s * v.Z, tz = -2f * s * v.X;
            return new Vector3(v.X + c * tx + s * tz, v.Y, v.Z + c * tz - s * tx);
        }

        /// <summary>The way somebody looks. Pitch is positive downwards.</summary>
        public static Vector3 Look(float yaw, float pitch)
        {
            float y = yaw * ToRadians, p = pitch * ToRadians, flat = MathF.Cos(p);
            return new Vector3(MathF.Sin(y) * flat, -MathF.Sin(p), MathF.Cos(y) * flat);
        }
    }
}
