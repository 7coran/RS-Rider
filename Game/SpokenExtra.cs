using Rider.Voice;
using SDL;

namespace Rider.Game;

/// <summary>Commands by voice in the running game: the microphone, the keys and the tones. What is said does its work in <see cref="Spoken"/>.</summary>
sealed class SpokenExtra : Extra
{
    Spoken? _voice;
    // the Period key is what a presentation clicker sends for a black screen
    public override IEnumerable<Shortcut> Keys => [new(SDL_Scancode.SDL_SCANCODE_H, "H", "voice command", () => _voice?.Button()), new(SDL_Scancode.SDL_SCANCODE_PERIOD, "Period", "the same, clicker", () => _voice?.Button())];

    protected override void Opened()
    {
        Func<IMicrophone> microphone = () => new SdlMicrophone();
        _voice = new(S.Play, S.Wants, ears => ears.Listen(microphone), new Fetched(Path.Combine(Report.Home, "Voice"))) { Tone = t => S.Noise.Hears(t switch { "listens" => "Tick", "heard" => "Pick", _ => "Refused" }, t == "missed" ? 0.35f : 0.6f, t == "listens" ? 1.4f : 1) };
        S.Screen.Listen(_voice);
    }
    public override void Frame(float dt)
    {
        // a part that fails is asked nothing more, so nobody would close the microphone afterwards
        try { _voice!.Step(dt, S.Rides); S.Noise.Duck = _voice.Ears.Attends; } catch { S.Noise.Duck = false; _voice?.Off(); throw; }
    }
    public override void Rode() => _voice?.Leave();
    public override void Close() => _voice?.Dispose();
}

sealed partial class Noise
{
    /// <summary>Somebody is being listened to: the music steps back, as under a voice.</summary>
    public bool Duck;
    /// <summary>A small tone of the interface for being heard. Never into a warning.</summary>
    public void Hears(string name, float loud, float pitch) { if (_play.Game.Fight is not { Until: < Rules.Fight.Warned }) Own(name, loud, pitch); }
}
