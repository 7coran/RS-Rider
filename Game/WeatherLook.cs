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

    static float Up(float x, float from, float to) => Math.Clamp((x - from) / (to - from), 0, 1);

    public static Mood Of(Mood m, Sky s)
    {
        // closed but dry, wet, snowing, foggy, wild: one after the other, each only as much as there is of it. The light all around was worked out for a clear day and is warm:
        // so what is grey about a closed sky comes from the missing sun, and its cool, clean colours from the film's two tints
        float falls = Math.Clamp(s.Rain / 0.8f, 0, 1), dry = s.Cloud * (1 - falls) * (1 - s.Snow), night = Up(-m.SunWay.Y, 0, 0.15f), low = Up(0.42f - m.SunWay.Y, 0, 0.18f) * (1 - night), day = (1 - low) * (1 - night);
        // the air of each hour: pearl, rose or amber, deep blue
        var air = new Vector3(0.94f, 1.07f, 1.30f) * day + (m.SunWay.X > 0 ? new Vector3(0.97f, 1.06f, 1.18f) : new Vector3(0.98f, 0.94f, 1.24f)) * low + new Vector3(0.55f, 0.72f, 1.15f) * night;
        if (dry > 0) m = m with { SunPower = m.SunPower * (1 - 0.58f * dry), Exposure = m.Exposure * (1 + 0.05f * dry), Saturation = m.Saturation * (1 + 0.05f * dry), ShadowTint = m.ShadowTint * Mix(Vector3.One, new(0.98f, 1, 1.03f), dry) };
        // a closed sky is lit by the sky above it alone, so its blue is all there is to see: less of it, and gaps in the storm
        float shut = MathF.Max(s.Cloud, falls); m = m with { Stars = m.Stars * (1 - shut), Clouds = MathF.Max(m.Clouds, Mix(m.Clouds, Mix(0.90f, 0.80f, s.Storm), shut)), SkyTint = m.SkyTint * Mix(Vector3.One, new(1, 0.90f, 0.74f), shut * (1 - night)) };
        if (falls > 0) m = m with { SunPower = m.SunPower * (1 - 0.70f * falls), Saturation = m.Saturation * (1 + 0.10f * falls * (1 - low)), Exposure = m.Exposure * (1 - 0.04f * falls), Contrast = m.Contrast * (1 - 0.02f * falls),
            Tint = m.Tint * Mix(Vector3.One, new(0.98f, 1, 1.03f + 0.07f * low), falls), ShadowTint = m.ShadowTint * Mix(Vector3.One, new(0.95f, 1, 1.05f), falls), FogThick = m.FogThick + 0.0010f * falls, FogColour = Mix(m.FogColour, air * new Vector3(0.90f, 0.96f, 1.03f), falls) };
        if (s.Snow > 0) m = m with { SunPower = m.SunPower * (1 - 0.45f * s.Snow), Exposure = m.Exposure * (1 + 0.28f * s.Snow), Tint = m.Tint * Mix(Vector3.One, new(0.98f, 1, 1.03f), s.Snow), ShadowTint = m.ShadowTint * Mix(Vector3.One, new(0.94f, 1, 1.07f), s.Snow), FogThick = m.FogThick + 0.005f * s.Snow, FogColour = Mix(m.FogColour, air * new Vector3(1.05f, 1.08f, 1.14f), s.Snow) };
        // bright air that swallows what is far, while what is near keeps its colours
        if (s.Fog > 0) m = m with { FogThick = m.FogThick + 0.016f * s.Fog, FogHeight = Mix(m.FogHeight, 20, s.Fog), Tint = m.Tint * Mix(Vector3.One, new(0.99f, 1.01f, 1.07f), s.Fog * low), SunPower = m.SunPower * (1 - 0.35f * s.Fog), Saturation = m.Saturation * (1 + 0.14f * s.Fog), Contrast = m.Contrast * (1 + 0.10f * s.Fog), Exposure = m.Exposure * (1 + (0.20f + 0.10f * low) * s.Fog), FogColour = Mix(m.FogColour, air * new Vector3(1.65f, 1.75f, 1.90f), s.Fog) };
        // blue and violet above, a bright band where the sky meets the land
        if (s.Storm > 0) m = m with { SkyTint = m.SkyTint * Mix(Vector3.One, new(0.42f, 0.42f, 0.62f), s.Storm), Saturation = m.Saturation * (1 + 0.08f * s.Storm * (1 - low)), SunPower = m.SunPower * (1 - 0.60f * s.Storm), Exposure = m.Exposure * (1 - 0.20f * s.Storm), Contrast = m.Contrast * (1 + 0.08f * s.Storm), ShadowTint = m.ShadowTint * Mix(Vector3.One, new(0.99f, 0.99f, 1.02f), s.Storm),
            FogThick = m.FogThick + 0.0019f * s.Storm, FogHeight = Mix(m.FogHeight, 6, s.Storm), FogColour = m.FogColour * Mix(Vector3.One, new(1.10f, 1.13f, 1.17f), s.Storm) };
        // rain washes mist out of the air, wind blows it away, and under a closed sky no beam stands in it
        float stays = (1 - 0.6f * falls) * (1 - 0.7f * s.Snow) * (1 - 0.9f * Up(s.Wind, 0.35f, 0.8f));
        return m with { Mist = m.Mist * stays, Beams = m.Beams * (1 - shut) * (1 - 0.5f * s.Fog), Wet = s.Wet, White = s.White, Season = s.Turn, Wind = m.Wind * Mix(0.7f, 3f, s.Wind) };
    }

    /// <summary>A lightning in that mood, written into the other: only what every frame is told anew anyway. The eye opens a little and the air shines, so no sky has to be worked out, and nothing gets near to white.</summary>
    public static void Flash(Mood of, Mood into, float much)
    {
        float more = 1 + 0.55f * much; (into.Exposure, into.ExposeHigh, into.FogColour) = (of.Exposure * more, of.ExposeHigh * more, of.FogColour * (1 + 0.35f * much));
        (into.Tint, into.ShadowTint) = (of.Tint * Mix(Vector3.One, new(0.98f, 0.99f, 1.04f), much), of.ShadowTint * Mix(Vector3.One, new(0.98f, 0.98f, 1.04f), much));
    }
}
