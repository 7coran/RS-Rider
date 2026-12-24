using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>
/// Fast games, and games without hands. The clock runs on the time of the ride and only while the board is before the rider: a fight, a question or a pause stop it, a slow picture
/// costs a tenth of a second at most, and it waits until both have made a move and until the other one's move has been said aloud.
/// </summary>
public sealed partial class ChessTable
{
    ChessClock? _clock; double _ranAt = -1, _againAt, _movedAt; const double AgainAfter = 7;
    /// <summary>What the clock of the next game begins with, 0 for a game without one.</summary>
    public int Minutes;
    /// <summary>The same for the game on the board.</summary>
    public int Timed => _clock?.Minutes ?? 0;
    /// <summary>Seconds the rider gets back for every move: a spoken move takes longer than a hand does.</summary>
    public double Bonus; public const double VoiceTime = 3;
    /// <summary>Seconds left, the rider's or the other one's.</summary>
    public double Clock(bool rider) => _clock?.Left(rider) ?? 0;
    /// <summary>The clock runs just now, for whoever has to move.</summary>
    public bool Runs => _clock != null && Open && Going && Match.Moves.Count >= 2 && !(MyTurn && Telling);

    /// <summary>Nobody needs a hand: a spoken move is made at once, the other one's moves are said aloud, and the next game begins by itself.</summary>
    public bool HandsFree;
    /// <summary>Seconds until the next game begins by itself, 0 when it doesn't.</summary>
    public int NextIn => _againAt > 0 && HandsFree && !Going ? Math.Max(1, (int)Math.Ceiling(_againAt - Time)) : 0;

    /// <summary>Whether a move is being said aloud just now. Set by whoever has the voice; ears that listen for the rider's moves shouldn't listen then, or they hear the game talk.</summary>
    public Func<bool>? Speaks; public bool Talks => Speaks?.Invoke() == true; bool Telling => Speaks?.Invoke() == true && Time - _movedAt < 5;
    /// <summary>Has something said aloud, in the words of Content/sound/chess. Nothing happens while moves aren't said aloud.</summary>
    public Action<string[]>? Says1; public void Announce(params string[] words) => Says1?.Invoke(words);

    void Winds() { _clock = Minutes > 0 ? new(Minutes) : null; (_againAt, _movedAt) = (0, Time); }
    /// <summary>Somebody else in a hurry, and when they are done thinking.</summary>
    Manner Hurries(ref double at)
    {
        if (_clock == null) return Other!.Manner; at = Time + ChessClock.Takes(Other!.Level, _clock.Minutes, _clock.Other, Match.Moves.Count / 2, Match.Legal().Count, Next() % 1000 / 1000.0);
        return ChessClock.Hurried(Other.Manner, ChessClock.Fluster(Other.Level, _clock.Minutes, _clock.Other));
    }
    /// <summary>Once a picture with an open board. True when somebody's time ran out, and the game is over.</summary>
    bool ClockStep()
    {
        double gap = _ranAt < 0 ? 0 : Time - _ranAt; _ranAt = Time;
        // the board was away: whoever was thinking thinks on from there, and the pause before the next game begins again
        if (gap > 0.5) { if (_clock != null) _answerAt += gap; if (_againAt > 0) _againAt += gap; return false; }
        if (!Going) { if (_againAt > 0 && Time >= _againAt) { _againAt = 0; if (HandsFree) New(); } return false; }
        if (!Runs) return false; bool mine = Match.Now.WhiteMoves == White;
        // a computer that thinks longer than the person would is not their fault
        if (!mine && _think == null && _answer == null || !mine && Time >= _answerAt || !_clock!.Run(mine, gap)) return false;
        Match.Late(mine ? White : !White); Ended(Match.Outcome == Outcome.Draw ? "draw" : Won ? "late" : "out"); return true;
    }
    /// <summary>The rider has moved.</summary>
    void Presses() { _movedAt = Time; if (Match.Moves.Count > 2) _clock?.Give(Bonus); }
    /// <summary>A game is over. Whoever never made a move in it has gone riding, and no other one begins.</summary>
    void Rests() => _againAt = HandsFree && Match.Moves.Count >= (White ? 1 : 2) ? Time + AgainAfter : 0;
    IEnumerable<string> ClockLines() => _clock == null ? [] : ["clock " + _clock.Text()];
    void ReadClock(string line) { _clock = ChessClock.Read(line[6..]); Minutes = Timed; }
}
