using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// What goes on around the player beside fighting: a race's clock, the keys to lay one out, an open event with its goal and time, places in
/// the world to go to, and lying down until somebody helps. Knows nothing of the game and takes plain values. Its look is Look/Doings.css.
/// </summary>
public sealed class DoingsScreen
{
    public enum Tone { Plain, Good, Bad, Great }
    static readonly string[] Tones = ["plain", "good", "bad", "great"];

    /// <summary>A place in the world, as it lies on the picture: a diamond, a name over it, what is to be known under it.</summary>
    sealed class Pointer { public required Element Box; public required Label Name, Under; public bool Used; }

    readonly Element _root, _race, _clock, _raceOver, _event, _keys, _down;
    readonly Label _minutes, _colon, _seconds, _tenths, _raceBig, _raceNote, _eventName, _eventWords, _eventTime, _eventPeople, _eventMedal, _gates, _downSeconds;
    readonly Bar _progress, _downBar;
    readonly Element[] _stages = new Element[8];
    readonly List<Pointer> _pointers = [];
    readonly Element[] _sides = new Element[2];
    int _next;
    const float Highest = 122f;

    static readonly string[] Two = [.. Enumerable.Range(0, 60).Select(i => i.ToString("00"))], Far = [.. Enumerable.Range(0, 1000).Select(i => i + " m")];
    /// <summary>A distance in words, that never costs memory.</summary>
    public static string Metres(float far) => far < 1000f ? Far[(int)MathF.Max(far, 0f)] : "over 1000 m";

    /// <param name="keys">How a race is laid out: a key and what it does.</param>
    public DoingsScreen(Element root, (string key, string what)[] keys)
    {
        _root = root;
        for (int i = 0; i < 2; i++)
        {
            _sides[i] = Ui.Box(root, i == 0 ? "to-side left" : "to-side right");
            if (i == 0) Ui.Box(_sides[i], "to-arrow back");
            Ui.Text(_sides[i], "to-words", "Next gate");
            if (i == 1) Ui.Box(_sides[i], "to-arrow");
        }

        _race = Ui.Box(root, "race");
        _clock = Ui.Box(_race, "race-clock");
        _minutes = Ui.Text(_clock, "race-digits"); _colon = Ui.Text(_clock, "race-digits", ":");
        _seconds = Ui.Text(_clock, "race-digits"); Ui.Text(_clock, "race-digits", "."); _tenths = Ui.Text(_clock, "race-digits");
        _raceOver = Ui.Box(_race, "race-over gone");
        _raceBig = Ui.Text(_raceOver, "race-big");
        _raceNote = Ui.Text(_race, "race-note");

        _event = Ui.Box(root, "happening");
        Ui.Plate(_event, "happening-ground");
        var head = Ui.Box(_event, "happening-line");
        _eventName = Ui.Text(head, "happening-name");
        _eventTime = Ui.Text(head, "happening-time");
        _eventWords = Ui.Text(_event, "happening-words");
        _event.Add(_progress = new Bar("bar-happening"));
        var stages = Ui.Box(_event, "happening-stages");
        for (int i = 0; i < _stages.Length; i++) _stages[i] = Ui.Box(stages, "happening-stage gone");
        for (int i = 0; i < _jobs.Length; i++)
        {
            _jobs[i] = Ui.Box(_event, "job gone");
            var line = Ui.Box(_jobs[i], "happening-line");
            _jobNames[i] = Ui.Text(line, "job-name");
            _jobHands[i] = Ui.Text(line, "job-hands");
            _jobs[i].Add(_jobBars[i] = new Bar("bar-happening bar-job"));
        }
        var foot = Ui.Box(_event, "happening-line happening-foot");
        _eventPeople = Ui.Text(foot, "happening-people");
        _eventMedal = Ui.Text(foot, "happening-medal");

        _keys = Ui.Window(root, "lay gone", "Lay out a race", out _);
        foreach (var (key, what) in keys)
        {
            var line = Ui.Box(_keys, "lay-line");
            Ui.Key(line, key, true);
            Ui.Text(line, "lay-words", what);
        }
        _gates = Ui.Text(_keys, "lay-gates");

        _down = Ui.Box(root, "downed");
        Ui.Text(_down, "downed-word", "You are down");
        Ui.Text(_down, "downed-sub", "A kill or a friend's hand gets you up again");
        var last = Ui.Box(_down, "downed-line");
        last.Add(_downBar = new Bar("bar-downed"));
        _downSeconds = Ui.Text(last, "downed-seconds");
    }

    /// <summary>Makes way for a window.</summary>
    public void SetAway(bool away) => Ui.On(_root, "doings-away", away);

    // ---------------------------------------------------------------- races

    /// <param name="tenths">Tenths of a second since the start; -1 = nobody is running.</param>
    /// <param name="note">Under it, such as how far behind; "" = nothing.</param>
    public void SetRace(int tenths, string note, Tone tone)
    {
        Ui.On(_race, "shown", tenths >= 0);
        if (tenths < 0) return;
        Ui.On(_clock, "gone", false); Ui.On(_raceOver, "gone", true);
        int minutes = tenths / 600;
        Ui.On(_minutes, "gone", minutes == 0); Ui.On(_colon, "gone", minutes == 0);
        Ui.Say(_minutes, Ui.Number(minutes));
        Ui.Say(_seconds, minutes == 0 ? Ui.Number(tenths / 10) : Two[tenths / 10 % 60]);
        Ui.Say(_tenths, Ui.Number(tenths % 10));
        Note(note, tone);
    }

    /// <summary>How it ended, in the clock's place.</summary>
    public void SetRaceOver(string big, string note, bool great)
    {
        Ui.On(_race, "shown", true);
        Ui.On(_clock, "gone", true); Ui.On(_raceOver, "gone", false);
        Ui.Say(_raceBig, big);
        Ui.On(_raceBig, "great", great);
        Note(note, Tone.Plain);
    }

    void Note(string note, Tone tone)
    {
        Ui.Say(_raceNote, note);
        for (int i = 0; i < Tones.Length; i++) Ui.On(_raceNote, Tones[i], i == (int)tone);
    }

    /// <summary>The next gate is out of the picture: -1 left, 1 right, 0 = it is in it.</summary>
    public void SetSide(int side) { Ui.On(_sides[0], "shown", side < 0); Ui.On(_sides[1], "shown", side > 0); }

    /// <param name="gates">What there is of it so far, or "".</param>
    public void SetKeys(bool shown, string gates) { Ui.On(_keys, "gone", !shown); Ui.Say(_gates, gates); }

    // ---------------------------------------------------------------- an open event

    /// <param name="seconds">Left; the event is hidden when below 0.</param><param name="progress">0 to 1.</param><param name="stage">From 1.</param>
    /// <param name="medal">What the player would get now: 0 nothing, 1 bronze, 2 silver, 3 gold.</param>
    public void SetEvent(string name, string words, int seconds, float progress, int stage, int stages, string people, int medal)
    {
        Ui.On(_event, "shown", seconds >= 0);
        if (seconds < 0) return;
        Ui.Say(_eventName, name);
        Ui.Say(_eventWords, words);
        Ui.Say(_eventTime, Clock(seconds));
        Ui.On(_eventTime, "bad", seconds < 30);
        _progress.Set(progress);
        for (int i = 0; i < _stages.Length; i++)
        {
            Ui.On(_stages[i], "gone", i >= stages || stages < 2);
            Ui.On(_stages[i], "done", i < stage - 1);
            Ui.On(_stages[i], "now", i == stage - 1);
        }
        Ui.Say(_eventPeople, people);
        Ui.Say(_eventMedal, Medals[medal]);
        for (int i = 1; i < 4; i++) Ui.On(_eventMedal, MedalLooks[i], i == medal);
    }
    readonly Element[] _jobs = new Element[3];
    readonly Label[] _jobNames = new Label[3], _jobHands = new Label[3];
    readonly Bar[] _jobBars = new Bar[3];

    /// <summary>One of several things that go on at once in an event.</summary>
    /// <param name="name">Null: there is none.</param><param name="done">Of a hundred.</param><param name="hands">How many are at it.</param>
    public void SetJob(int place, string? name, int done, int hands, bool mine)
    {
        Ui.On(_jobs[place], "gone", name == null);
        if (name == null) return;
        bool over = done >= 100;
        Ui.Say(_jobNames[place], name);
        Ui.Say(_jobHands[place], over ? "Done" : hands == 0 ? "Nobody" : Ui.Number(hands));
        _jobBars[place].Set(done / 100f);
        Ui.On(_jobs[place], "over", over);
        Ui.On(_jobs[place], "mine", mine);
        Ui.On(_jobs[place], "empty", !over && hands == 0);
    }

    static readonly string[] Medals = ["No medal yet", "Bronze", "Silver", "Gold"], MedalLooks = ["", "bronze", "silver", "gold"];
    int _clockAt = -1; string _clockSaid = "";
    string Clock(int seconds) { if (seconds != _clockAt) (_clockAt, _clockSaid) = (seconds, $"{seconds / 60}:{seconds % 60:00}"); return _clockSaid; }

    // ---------------------------------------------------------------- lying down

    /// <param name="left">Seconds left, 0 = on one's feet.</param><param name="of">Out of so many.</param>
    public void SetDown(float left, float of)
    {
        Ui.On(_down, "shown", left > 0f);
        if (left <= 0f) return;
        _downBar.Set(left / MathF.Max(of, 0.1f));
        Ui.Say(_downSeconds, Ui.Number((int)MathF.Ceiling(left)));
    }

    // ---------------------------------------------------------------- places in the world

    /// <summary>Before the first <see cref="Point"/> of a frame; <see cref="End"/> after the last.</summary>
    public void Begin() => _next = 0;

    /// <param name="at">In panel units.</param><param name="name">Over it, or "".</param><param name="under">Under it, or "".</param>
    public void Point(Vector2 at, string name, string under, bool diamond = true)
    {
        if (_next == _pointers.Count)
        {
            var box = Ui.Box(_root, "pointer");
            var words = Ui.Box(box, "pointer-words");
            _pointers.Add(new() { Box = box, Name = Ui.Text(words, "pointer-name"), Under = Ui.Text(words, "pointer-under") });
            Ui.Box(box, "pointer-sign");
        }
        var p = _pointers[_next++];
        Ui.On(p.Box, "shown", true);
        Ui.On(p.Box, "plain", !diamond);
        Ui.Say(p.Name, name); Ui.Say(p.Under, under);
        // never on the compass or half out at the top
        p.Box.Shift = new(MathF.Round(at.X), MathF.Round(MathF.Max(at.Y, Highest)));
    }

    public void End() { for (int i = _next; i < _pointers.Count; i++) Ui.On(_pointers[i].Box, "shown", false); }
}
