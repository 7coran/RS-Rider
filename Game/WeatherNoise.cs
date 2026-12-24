using System.Numerics;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>What the sky sounds like (<see cref="Sky"/> says what it does): rain, the wind of a storm, thunder, and how much of the living world still makes itself heard in it. Files: tools/weather_sound.py. What the wheels and feet make of wet and snow is in <see cref="RideNoise"/>.</summary>
sealed class WeatherNoise(Play play, SoundEngine sound)
{
    public static readonly string[] Names = ["RainOpen", "StormWind", "Thunder", "ThunderFar"];
    float _storm; int _thunder = play.Sky.Thunder; readonly Random _dice = new(17);

    /// <param name="loud">How loud the world may be now.</param>
    /// <param name="hushed">The first page is open: weather goes on behind it, but nothing cracks.</param>
    public void Frame(Vector3 ear, float loud, float dt, bool hushed)
    {
        var sky = play.Sky; float hush = hushed ? 0.5f : 1;
        // the wind of ordinary days is in the air of the places; what is more than that sweeps over everything
        float want = Smooth((sky.Wind - 0.45f) / 0.5f); _storm += (want - _storm) * MathF.Min(1, dt / 2);
        if (sky.Rain > 0.01f) sound.Bed("RainOpen", 0.55f * sky.Rain * loud * hush);
        if (_storm > 0.01f) sound.Bed("StormWind", 0.5f * _storm * loud * hush);
        if (_thunder == sky.Thunder) return;
        _thunder = sky.Thunder; if (hushed || loud <= 0) return;
        // half a kilometre off it cracks and rolls, two away it only grumbles. It comes from some side, near enough to the ear that only this says how loud it is
        float far = sky.ThunderFar, round = _dice.NextSingle() * MathF.Tau; var from = ear + new Vector3(MathF.Sin(round) * 25, 12, MathF.Cos(round) * 25);
        sound.At(far < 1300 ? "Thunder" : "ThunderFar", from, loud * Math.Clamp(MathF.Pow(700 / far, 0.55f), 0.4f, 1), 0.94f + 0.12f * _dice.NextSingle());
    }

    /// <summary>How much of a sound of the world is left in this weather and at this time of the year: birds sing in spring, hardly in winter and not in the rain, crickets and frogs sleep through the cold, people talk less when they get wet.</summary>
    public static float Left(string name, bool folk, Sky sky)
    {
        var turn = sky.Turn; float falls = MathF.Max(sky.Rain, 0.7f * sky.Snow);
        return name switch
        {
            "BirdSong" or "Sparrow" or "AirDawn" => MathF.Max(0, 1 + 0.25f * turn.X - 0.4f * turn.Y - 0.85f * turn.Z) * (1 - 0.9f * falls),
            "Crickets" => MathF.Max(0, 1 - 0.6f * turn.X - 0.4f * turn.Y - turn.Z) * (1 - falls), "Frogs" => MathF.Max(0, 1 - 0.6f * turn.Y - turn.Z),
            "AirWood" => (1 - 0.6f * turn.Z) * (1 - 0.6f * falls), "AirGarden" => (1 - 0.7f * turn.Z) * (1 - 0.6f * falls),
            "Crow" => 1 + 0.4f * turn.Z, "Pigeons" or "Coo" or "Owl" => 1 - 0.7f * falls,
            _ => folk ? 1 - 0.4f * falls : 1,
        };
    }
    static float Smooth(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
}
