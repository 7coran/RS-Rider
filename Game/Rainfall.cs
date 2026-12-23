using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>Rain in the air round the camera: streaks that fall slanting with the wind and stay where they are when the camera moves, and drops that burst on whatever is highest. None under a roof.</summary>
static class Rainfall
{
    const int Streaks = 1500, Bursts = 350; const float Wide = 26, High = 9, Fast = 11;
    static readonly Vector3 s_slant = Vector3.Normalize(new(0.10f, -1, 0.05f));

    static float Chance(int seed, int which) { uint h = (uint)(seed * 73856093) ^ (uint)(which * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (h & 0xffffff) / 16777216f; }
    static float Round(float at, float middle) => at + MathF.Round((middle - at) / Wide) * Wide;

    /// <param name="much">0 to 1.</param>
    /// <param name="light">How bright the sky is that the drops shine with.</param>
    /// <param name="top">The highest thing over a place.</param>
    public static void Fall(Renderer to, Vector3 eye, Vector3 ahead, float time, float much, Vector3 light, Func<float, float, float> top)
    {
        // most of them where the camera looks
        var middle = eye + Vector3.Normalize(ahead with { Y = 0 }) * (Wide * 0.38f);
        for (int i = 0; i < Streaks * much; i++)
        {
            float fall = (time * Fast * (0.85f + 0.3f * Chance(i, 5)) + Chance(i, 0) * High * 7) / High; int seed = i * 31 + (int)(fall % 4096); fall -= MathF.Floor(fall);
            var at = new Vector3(Round(Chance(seed, 1) * Wide, middle.X), 0, Round(Chance(seed, 2) * Wide, middle.Z)); at += s_slant * (fall * High); at.Y = eye.Y + High * 0.6f - fall * High;
            if (at.Y < top(at.X, at.Z)) continue; float far = Vector3.Distance(at, eye); if (far < 0.7f) continue;
            // the further off, the more a streak stands for
            float size = 0.0022f + far * 0.00022f, seen = 0.30f * Math.Clamp((far - 0.7f) / 1.5f, 0, 1);
            Put(to, at, size, -s_slant * 0.55f, 1, light * seen, 0.10f);
        }
        for (int i = 0; i < Bursts * much; i++)
        {
            float t = time * 3.3f + Chance(i, 3); int seed = i * 17 + 7 + (int)(t % 4096) * 3; t -= MathF.Floor(t); if (t > 0.45f) continue; t /= 0.45f;
            var at = new Vector3(Round(Chance(seed, 1) * Wide, middle.X), 0, Round(Chance(seed, 2) * Wide, middle.Z)); at.Y = top(at.X, at.Z); if (at.Y < -50 || at.Y > eye.Y + 2) continue;
            for (int k = 0; k < 3; k++)
            {
                float a = (k + Chance(seed, 4)) * 2.094f; var way = new Vector3(MathF.Cos(a) * 0.07f, 0.10f * (1 - t * 1.6f), MathF.Sin(a) * 0.07f);
                Put(to, at + new Vector3(way.X * t, 0.01f + 0.16f * t * (1 - t), way.Z * t), 0.004f, way * 0.25f, 1, light * (0.35f * (1 - t)), 0.10f);
            }
        }
    }
    static void Put(Renderer to, Vector3 at, float size, Vector3 tail, float soft, Vector3 c, float covers) => to.Sparks.Add(new() { X = at.X, Y = at.Y, Z = at.Z, Size = size, DX = tail.X, DY = tail.Y, DZ = tail.Z, Soft = soft, R = c.X, G = c.Y, B = c.Z, A = covers });
}
