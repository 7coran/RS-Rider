using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Who has the word, said aloud. A line with a recording stays until it has been said, one without stays as long as it takes to read. Whoever skips a line cuts it off.
/// The recordings are made by tools/voices.
/// </summary>
sealed class Speech(Play play, Noise noise)
{
    Line? _said, _called;
    /// <summary>Whether the rider is a woman, whose own lines then have her voice.</summary>
    public bool Her;
    /// <summary>With the voices turned down to nothing, lines last as long as they take to read.</summary>
    public bool Off;

    string File(Line l) => l.Clip.Who is not { } who ? "" : Rules.Speech.Name(who == "You" ? Her ? Rules.Speech.HerYou : Rules.Speech.HisYou : who, l.Clip.Says);

    /// <summary>Once a frame, after the game's own step; <see cref="Noise.Frame"/> does it.</summary>
    public void Frame()
    {
        if (!ReferenceEquals(play.Said, _said))
        {
            noise.Quiet(Talk.Quest); _said = play.Said;
            play.Voice = _said != null && !Off && noise.Say(File(_said)) ? Aloud.Speaking : Aloud.Unheard;
        }
        else if (_said != null && play.Voice == Aloud.Unheard && noise.SpeakingAs(Talk.Quest)) noise.Quiet(Talk.Quest);
        else if (play.Voice == Aloud.Speaking && !noise.SpeakingAs(Talk.Quest)) play.Voice = Aloud.Finished;
        if (_said != null) { if (play.Coming is { } next) noise.Ready(File(next)); return; }
        // somebody by the road, unless anybody else is talking
        if (!ReferenceEquals(play.Called, _called) && (_called = play.Called) != null && !Off && !noise.Speaking) noise.Say(File(_called));
    }
}
