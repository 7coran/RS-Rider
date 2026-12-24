using System.Numerics;
using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>Who has the word: somebody of the story, or the coach.</summary>
public enum Talk : byte { Quest, Coach }

/// <summary>How far everything steps back under a voice, 1 for not at all.</summary>
readonly record struct Under(float Music, float Beds, float Ride)
{
    public static readonly Under Nobody = new(1, 1, 1); static readonly Under s_voice = new(0.35f, 0.5f, 0.8f);
    /// <summary>Down within 0.3 seconds, 0.1 for the coach, whose word is short; back within 0.8.</summary>
    public Under Toward(Talk? who, float dt)
    {
        float by = dt / (who == null ? 0.8f : who == Talk.Coach ? 0.1f : 0.3f); var to = who == null ? Nobody : s_voice;
        float Go(float now, float want, float all) => now < want ? MathF.Min(want, now + all * by) : MathF.Max(want, now - all * by);
        return new(Go(Music, to.Music, 1 - s_voice.Music), Go(Beds, to.Beds, 1 - s_voice.Beds), Go(Ride, to.Ride, 1 - s_voice.Ride));
    }
}

/// <summary>
/// What a ride sounds like. The rules' news comes in through <see cref="Hear"/>, all that goes on is read off the game every frame. Warnings have a tone each
/// (falling: ease off; rising: push; low twice: left; high twice: right), so that nobody has to look at the screen to dodge.
/// </summary>
sealed partial class Noise : IDisposable
{
    readonly Play _play; readonly SoundEngine _sound; readonly WorldNoise _world; readonly WeatherNoise _weather; readonly RideNoise _ride; readonly Task _loads; readonly Speech _speech; readonly DeedNoise _deeds; public readonly Jukebox Music; float _warned; bool _sheet; Offer _offer; Blow _blow;
    enum Offer : byte { None, Something }

    /// <param name="music">Where the music lies, if not where it always does.</param>
    public Noise(Play play, string content, string? music = null)
    {
        _play = play; _speech = new(play, this); _sound = new(content); _deeds = new(play, _sound); play.Heard = Hear; _ride = new(play, _sound);
        _world = new(_sound, play); _weather = new(play, _sound); Music = new(_sound, play, music);
        _loads = _sound.Load([.. RideNoise.Names, .. WeatherNoise.Names, "AirTown", "AirPeople", "Forge", "River", "LevelUp", "LevelBig", "QuestDone", "SealWon", "RareFound", "Coin", "Gain", "WarnEase", "WarnPush", "WarnLeft", "WarnRight", "BikeBell",
            "HitBlade", "HitFlesh", "HitBone", "HitStone", "Swing", "Struck", "Stab", "SpellShot", "SpellHit", "SpellCast", "Heal", "ArrowHit", "BowTake", "LandMud", "BreakStone", "BreakWood", "Anvil", "Mallet", "Sawing", "Cheer", "Blades", "Open", "Close", "Pick", "Place", "Refused", "Wear", "Upgrade", "Found", "Rare", "Tick"]);
    }
    /// <summary>The feet that are seen, so that they are heard when they land.</summary>
    public Func<Strides?>? Feet;
    /// <summary>False when there is no sound device: the game goes on in silence.</summary>
    public bool Open() => _sound.Open();
    /// <summary>For tests: everything runs, nothing is heard.</summary>
    public void OpenSilent() => _sound.OpenSilent();
    /// <summary>For files: nobody listens, and whoever calls <see cref="Render"/> gets what the sound card would, left and right by turns. Waits until everything is read.</summary>
    public RideNoise OpenForFile() { _sound.OpenWithoutCard(); _loads.Wait(); return _ride; }
    public void Render(Span<float> into) => _sound.Mixer.Render(into);
    /// <summary>What was asked for and has no file: `Rider sounds` wants none.</summary>
    public IEnumerable<string> Missing => _deeds.Missing; public HashSet<string> Looping => _deeds.Looping;
    public Action<string>? Started { set => _sound.Started = value; }
    /// <summary>How loud everything is, and each kind of sound within it.</summary>
    public void Volume(Old.Wants wants) { _wants = wants; _sound.Volume(wants.Volume); }
    Old.Wants _wants = new();
    float Kind(string name) => name.StartsWith("Warn") ? _wants.WarnLoud : name.StartsWith("Air") ? _wants.CityLoud : _wants.DeedsLoud;
    void Own(string name, float loud = 1, float pitch = 1, float after = 0) { float kind = Kind(name); if (kind > 0) _sound.Own(name, loud * kind, pitch, after); }
    /// <summary>For files: this hour, whatever the clock says.</summary>
    public Hour? At { set => _world.At = value; }
    /// <summary>A heavy board hits stone and breaks.</summary>
    /// <summary>A chessman is put down.</summary>
    public void Knock(bool takes) { Own("DropsWood", takes ? 0.5f : 0.3f, takes ? 1.25f : 1.5f); }
    /// <summary>A chess puzzle is solved.</summary>
    public void Solved() => Own("Gain", 0.6f);
    public void Slam() { Own("LandMud", 1, 0.55f); Own("HitStone", 0.8f, 0.6f); Own("BreakWood", 1, 0.8f); Own("BreakWood", 0.35f, 1.3f, 0.45f); }

    // ---- speech

    sealed class Said { public required string Name; public required Task<Clip> Read; public Sapien.Sound.Voice Voice; public Talk Who; public bool Begun; }
    Said? _said; (string Name, Task<Clip> Read)? _next; Under _under = Under.Nobody;

    /// <summary>Somebody is speaking, or is about to: their line is being read.</summary>
    public bool Speaking => _said != null;
    public bool SpeakingAs(Talk who) => _said?.Who == who;
    /// <summary>Whether this line was recorded.</summary>
    public bool Speaks(string line) => _sound.Speaks(line);
    /// <summary>Reads a line ahead of time, so that it begins at once. One at a time.</summary>
    public void Ready(string line) { if (_next?.Name != line && _sound.Line(line) is { } read) _next = (line, read); }
    /// <summary>Says a line of the folder speech; whatever was being said stops. The music and the town step back meanwhile, warnings never do.</summary>
    /// <param name="urgent">The coach never talks into a quest, except for a blow in a fight.</param>
    /// <returns>False when it isn't said: no such line, or somebody else has the word.</returns>
    public bool Say(string line, Talk who = Talk.Quest, bool urgent = false)
    {
        if (who == Talk.Coach && !urgent && SpeakingAs(Talk.Quest)) return false;
        var read = _next is { } n && n.Name == line ? n.Read : _sound.Line(line); if (read == null) return false;
        _next = null; Quiet(); _said = new() { Name = line, Read = read, Who = who }; Speak(); return true;
    }
    /// <summary>Says something that was put together a moment ago. It never cuts anybody off.</summary>
    public bool Say(Clip made, Talk who) { if (Speaking) return false; _said = new() { Name = made.Name, Read = Task.FromResult(made), Who = who }; Speak(); return true; }
    public void Quiet(Talk who) { if (SpeakingAs(who)) Quiet(); }
    public void Quiet() { if (_said is { Begun: true } s) _sound.Stop(s.Voice); _said = null; }
    void Speak()
    {
        if (_said is not { } s) return;
        if (s.Begun) { if (!_sound.Playing(s.Voice)) _said = null; return; }
        if (!s.Read.IsCompleted) return;
        if (!s.Read.IsCompletedSuccessfully) { Console.Error.WriteLine($"speech {s.Name}: {s.Read.Exception?.InnerException?.Message}"); _said = null; return; }
        s.Begun = true; s.Voice = _sound.Speak(s.Read.Result, s.Who == Talk.Coach ? _wants.CoachLoud : _wants.VoiceLoud); if (!_sound.Playing(s.Voice)) _said = null;
    }

    void Hear(Event e)
    {
        switch (e.What)
        {
            case What.Level: if (Music.Jingle(e.Skill.ToString(), _wants.DeedsLoud) || Music.Jingle("level", _wants.DeedsLoud)) break; Own(e.Count % 10 == 0 ? "LevelBig" : "LevelUp", 0.9f); if (e.Count % 10 == 0) Own("Cheer", 0.35f, 1, 0.8f); break;
            case What.QuestDone: if (!Music.Jingle("quest", _wants.DeedsLoud)) Own("QuestDone", 0.9f); break;
            case What.Seal: if (!Music.Jingle("seal", _wants.DeedsLoud)) Own("SealWon"); Own("Cheer", 0.5f, 1, 1.2f); break;
            case What.Hunted: Own("WarnPush"); break;
            default: _deeds.Hear(e, _wants.DeedsLoud * _under.Ride, Speaking); break;
        }
    }

    public void Frame(Vector3 ear, Vector3 ahead, float dt, bool hushed)
    {
        var p = _play; var g = p.Game; ahead = Vector3.Normalize(ahead with { Y = 0 }); var right = new Vector3(ahead.Z, 0, -ahead.X); var at = p.Riding.At;
        _sound.Frame(ear, ahead, right, dt); Speak(); _under = _under.Toward(_said is { Begun: true } s ? s.Who : Duck ? Talk.Quest : null, dt);
        bool wild = p.Roads.Wild(at); _world.Frame(ear, _wants.CityLoud * _under.Beds, dt, hushed); _weather.Frame(ear, _wants.CityLoud * _under.Beds, dt, hushed);
        Music.Frame(at, _wants.MusicLoud, _under.Music, dt, hushed);
        if (hushed) return;
        (_speech.Her, _speech.Off) = (_wants.Who.Woman, _wants.VoiceLoud <= 0 || _wants.Volume <= 0); _speech.Frame();
        _ride.Frame(Feet?.Invoke(), _wants.BikeLoud * _under.Ride, dt);

        bool warned = false;
        if (g.Fight is { } f)
        {
            if (warned = f.Until < Fight.Warned && (_warned >= Fight.Warned || _blow != f.Next)) Own(f.Next switch { Blow.Ease => "WarnEase", Blow.Break or Blow.Grind or Blow.Gust or Blow.Spin => "WarnPush", Blow.Brace => "WarnEase", Blow.SweepLeft => "WarnRight", _ => "WarnLeft" }, 0.8f);
            (_warned, _blow) = (f.Until, f.Next);
        }
        else _warned = 99;
        _deeds.Frame(at, ahead, right, _wants.DeedsLoud * _under.Ride, _under.Beds, Speaking, warned, dt);
        if (p.Sheet != _sheet) Own((_sheet = p.Sheet) ? "Open" : "Close", 0.5f);
        var offer = p.Offer != null ? Offer.Something : Offer.None; if (offer != _offer && offer != Offer.None) Own("Tick", 0.35f); _offer = offer;
    }
    public void Dispose() => _sound.Dispose();
}
