using System.Numerics;

namespace Sapien.Sound;

/// <summary>
/// A street its people have left: wind between the houses, a shutter that has come loose, a hinge, and a bell at the end
/// that goes on striking. It holds its breath while there is shooting.
/// </summary>
public sealed class StreetSounds
{
    const float BellEvery = 74f, Strokes = 5, Between = 3.4f, Hush = 7f;

    readonly SoundEngine _sound;
    readonly Vector3? _bell;
    readonly Random _dice = new(5);
    Vector3 _shutter, _hinge;
    float _now, _shot = -100f, _bang = 4f, _creak = 9f, _toll = 6f;
    int _knocks;
    float _calm = 1f;

    public readonly Task Loading;

    /// <param name="bell">Where the bell hangs; null: there is none.</param>
    public StreetSounds(SoundEngine sound, Vector3? bell)
    {
        (_sound, _bell) = (sound, bell);
        Loading = sound.Load(SoundSheet.Street);
    }

    /// <summary>Somebody fired: for a while nobody listens to shutters.</summary>
    public void Fought() => _shot = _now;

    public void Frame(float dt)
    {
        _now += dt;
        bool quiet = _now - _shot > Hush;
        _calm += ((quiet ? 1f : 0.45f) - _calm) * MathF.Min(1f, dt * (quiet ? 0.25f : 2f));
        _sound.Bed("AirStreet", _calm);
        if (_bell is { } bell && (_toll -= dt) <= 0f)
        {
            _toll = BellEvery;
            for (int i = 0; i < Strokes; i++) _sound.At("BellParish", bell, quiet ? 1f : 0.6f, 0.94f, i * Between);
        }
        if (!quiet) return;
        if ((_bang -= dt) <= 0f)
        {
            // it knocks twice or three times while a gust lasts, always from the same window
            if (_knocks <= 0) { _knocks = 1 + _dice.Next(3); if (Far(_shutter)) _shutter = Front(4.2f, _shutter); }
            if (_shutter != default) _sound.At("ShutterLoose", _shutter, 0.5f + 0.5f * _dice.NextSingle());
            _bang = --_knocks > 0 ? 0.5f + 0.9f * _dice.NextSingle() : 9f + 14f * _dice.NextSingle();
        }
        if ((_creak -= dt) <= 0f)
        {
            _creak = 13f + 17f * _dice.NextSingle();
            if (Far(_hinge)) _hinge = Front(2.4f, _hinge);
            if (_hinge != default) _sound.At("Hinge", _hinge, 0.8f);
        }
    }

    bool Far(Vector3 at) => at == default || Vector3.DistanceSquared(at, _sound.Ear) > 40f * 40f;

    /// <summary>A place on a house front some way off, or the old one if there is no wall about.</summary>
    Vector3 Front(float high, Vector3 old)
    {
        for (int i = 0; i < 8; i++)
        {
            float turn = _dice.NextSingle() * MathF.Tau;
            if (_sound.WallAt(new Vector3(MathF.Cos(turn), 0.02f, MathF.Sin(turn)), 45f) is { } wall && Vector3.Distance(wall, _sound.Ear) > 6f) return wall with { Y = wall.Y + high - 1.7f };
        }
        return old;
    }
}
