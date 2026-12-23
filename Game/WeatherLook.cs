using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What the weather and the season do to the light and the air of an hour (<see cref="Hours"/> asks once for every small step of the weather, for each new sky costs a little).</summary>
static class WeatherLook
{
    /// <summary>Steps the weather is seen in; between two nothing is worked out anew.</summary>
    public readonly record struct Step(int Cloud, int Fog, int Rain, int Storm, int Snow, int Wet, int White, int Spring, int Autumn, int Winter)
    {
        const int Fine = 60; static int N(float v) => (int)MathF.Round(v * Fine);
        public static Step Of(Sky s) => new(N(s.Cloud), N(s.Fog), N(s.Rain), N(s.Storm), N(s.Snow), N(s.Wet), N(s.White), N(s.Turn.X), N(s.Turn.Y), N(s.Turn.Z));
    }

    static float Mix(float a, float b, float t) => a + (b - a) * t;
    static Vector3 Mix(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, t);

    public static Mood Of(Mood m, Sky s)
    {
        // closed but dry, wet, snowing, foggy, wild: one after the other, each only as much as there is of it
        float falls = Math.Clamp(s.Rain / 0.8f, 0, 1), dry = s.Cloud * (1 - falls);
        m = m with { Clouds = MathF.Max(m.Clouds, Mix(m.Clouds, 0.97f, MathF.Max(s.Cloud, falls))), SunPower = m.SunPower * (1 - 0.45f * dry) * (1 - 0.70f * falls), SkyTint = m.SkyTint * Mix(Vector3.One, new(0.97f, 0.90f, 0.78f), dry) * Mix(Vector3.One, new(0.95f, 0.82f, 0.64f), falls),
            Saturation = m.Saturation * (1 - 0.03f * falls), Exposure = m.Exposure * (1 - 0.16f * falls), Contrast = m.Contrast * (1 + 0.08f * falls), FogThick = m.FogThick + 0.0008f * falls, FogColour = Mix(m.FogColour, new(0.86f, 0.92f, 1), falls) };
        if (s.Snow > 0) m = m with { FogThick = m.FogThick + 0.006f * s.Snow, FogColour = Mix(m.FogColour, new(0.95f, 0.98f, 1.04f), s.Snow) };
        if (s.Fog > 0) m = m with { FogThick = m.FogThick + 0.018f * s.Fog, Haze = m.Haze + 1.5f * s.Fog, SunPower = m.SunPower * (1 - 0.3f * s.Fog), FogColour = Mix(m.FogColour, new(0.96f, 0.98f, 1), s.Fog) };
        if (s.Storm > 0) m = m with { SkyTint = m.SkyTint * Mix(Vector3.One, new(0.72f, 0.76f, 0.84f), s.Storm), SunPower = m.SunPower * (1 - 0.5f * s.Storm), Exposure = m.Exposure * (1 - 0.1f * s.Storm) };
        return m with { Wet = s.Wet, White = s.White, Season = s.Turn, Wind = m.Wind * Mix(0.7f, 3f, s.Wind) };
    }
}
