namespace Sapien.Interface;

/// <summary>What goes on right now, for deciding what a new player could be told. Plain values, filled in every frame.</summary>
public struct Moment
{
    /// <summary>Degrees the view turned and metres a second over the ground.</summary>
    public float Turned, Speed;
    public bool Moves, Sprints, Aims;
    /// <summary>In this frame.</summary>
    public bool Jumped, AirJumped, Dashed, WallRan, Struck, UsedSkill, Swapped, Reloaded;
    /// <summary>Metres to the nearest creature that can be fought; infinite without one.</summary>
    public float Foe;
    /// <summary>The same to the nearest other player.</summary>
    public float Player;
    public bool Locked, Gun, Empty, TwoSets, Shooter;
    /// <summary>Something in the bags is better than what is worn; a skill has been learnt that lies on no key.</summary>
    public bool Better, NewSkill;
    public bool Inside, Bleeding, Dark, Lantern;
    /// <summary>What is open.</summary>
    public bool Bags, Book, Map, Talks;
    /// <summary>A window covers the picture, or its owner lies on the ground: nothing is told now.</summary>
    public bool Away;
}

/// <summary>
/// Teaches the keys while playing: one line above the skill bar, a key and a few words, only when it would help right now and only when the
/// player has not found it out alone. Doing it is the answer: the key lights up and the line goes. Nothing stops, nothing has to be closed, and
/// whoever passes a line over three times is not told again. What has been learnt is one bit a lesson, kept with the settings.
/// </summary>
public sealed class LessonLine
{
    public delegate float Doing(in Moment m, float dt);
    public delegate bool Fits(in Moment m);

    /// <param name="Keys">Keys to show, or a place on the bar as "#1"; "" for moving the mouse.</param>
    /// <param name="Need">How much of <paramref name="Does"/> it takes.</param>
    /// <param name="Wait">Seconds in which the player may find it out alone.</param>
    public sealed record Lesson(string Name, string[] Keys, string Words, float Need, float Wait, Doing Does, Fits When, bool Fight = false);

    static float Once(bool did) => did ? 1f : 0f;
    static bool Calm(in Moment m) => m.Foe > 35f;

    /// <summary>In the order they are told in when several fit. New ones go to the end of the numbers: the place is the bit that is kept.</summary>
    public static readonly Lesson[] All =
    [
        new("look", [""], "Look round", 120f, 1.5f, (in Moment m, float dt) => m.Turned, (in Moment m) => true),
        new("run", ["W", "A", "S", "D"], "Run", 1.5f, 2f, (in Moment m, float dt) => m.Moves ? dt : 0f, (in Moment m) => true),
        new("sprint", ["Shift"], "Hold to sprint", 1.5f, 4f, (in Moment m, float dt) => m.Sprints && m.Moves ? dt : 0f, (in Moment m) => m.Moves),
        new("jump", ["Space"], "Jump", 1f, 5f, (in Moment m, float dt) => Once(m.Jumped), (in Moment m) => m.Moves),
        new("jumps", ["Space"], "Press again in the air to jump higher", 2f, 8f, (in Moment m, float dt) => Once(m.AirJumped), (in Moment m) => m.Speed > 3f && Calm(in m)),
        new("dash", ["Ctrl"], "Dash", 1f, 10f, (in Moment m, float dt) => Once(m.Dashed), (in Moment m) => m.Moves),
        new("hop", ["Space"], "Hold while you run to hop and gather speed", 6f, 30f, (in Moment m, float dt) => m.Speed > 7f ? Once(m.Jumped) : 0f, (in Moment m) => m.Sprints && Calm(in m)),
        new("wall", ["W", "Space"], "Jump along a wall to run on it", 1f, 90f, (in Moment m, float dt) => Once(m.WallRan), (in Moment m) => m.Sprints && Calm(in m)),
        new("strike", ["LMB"], "Attack", 3f, 1.5f, (in Moment m, float dt) => Once(m.Struck), (in Moment m) => m.Foe < 25f, true),
        new("skill", ["#1"], "Use a skill", 2f, 4f, (in Moment m, float dt) => Once(m.UsedSkill), (in Moment m) => m.Foe < 25f, true),
        new("lock", ["Tab"], "Hold on to the nearest enemy", 1f, 6f, (in Moment m, float dt) => Once(m.Locked), (in Moment m) => m.Foe < 25f && !m.Locked, true),
        new("aim", ["RMB"], "Aim. Heads take more", 1.5f, 8f, (in Moment m, float dt) => m.Aims ? dt : 0f, (in Moment m) => m.Foe < 40f && m.Gun, true),
        new("reload", ["R"], "Reload", 1f, 1.5f, (in Moment m, float dt) => Once(m.Reloaded), (in Moment m) => m.Gun && m.Empty, true),
        new("swap", ["X"], "Change to your other weapons", 1f, 12f, (in Moment m, float dt) => Once(m.Swapped), (in Moment m) => m.TwoSets && m.Foe < 25f, true),
        new("bags", ["I"], "Something in your bags is better than what you wear", 1f, 2f, (in Moment m, float dt) => Once(m.Bags), (in Moment m) => m.Better && Calm(in m) && !m.Inside),
        new("book", ["K"], "You can learn a new skill", 1f, 3f, (in Moment m, float dt) => Once(m.Book), (in Moment m) => m.NewSkill && Calm(in m) && !m.Inside),
        new("map", ["M"], "Look at the map", 1f, 45f, (in Moment m, float dt) => Once(m.Map), (in Moment m) => m.Moves && Calm(in m)),
        new("talk", ["Enter"], "Say hello", 1f, 5f, (in Moment m, float dt) => Once(m.Talks), (in Moment m) => m.Player < 12f && Calm(in m)),
        new("eyes", ["Y"], "Look through your own eyes, and back", 1f, 240f, (in Moment m, float dt) => Once(m.Shooter), (in Moment m) => Calm(in m)),
        new("wound", ["B"], "You are bleeding. Bind the wound", 1f, 0.5f, (in Moment m, float dt) => 0f, (in Moment m) => m.Inside && m.Bleeding, true),
        new("lantern", ["L"], "Light your lantern. Others will see it too", 1f, 4f, (in Moment m, float dt) => Once(m.Lantern), (in Moment m) => m.Inside && m.Dark && !m.Lantern),
    ];

    /// <summary>Seconds a line stays when nobody follows it, and between two of them.</summary>
    public const float Stays = 14f, Between = 2.5f, Praise = 0.9f;
    /// <summary>Times a line comes before it is left alone.</summary>
    const int Times = 3;

    readonly Element _line, _keys;
    readonly Label _words;
    readonly Element[] _caps = new Element[4];
    readonly Bar _bar;
    readonly float[] _did = new float[All.Length], _fits = new float[All.Length], _again = new float[All.Length];
    readonly int[] _told = new int[All.Length];
    readonly Func<int, string> _place;
    int _now = -1;
    float _since, _rest = 1f, _clock;
    bool _praised;

    /// <summary>One bit for each that needs no telling any more. Whoever keeps them looks after every frame.</summary>
    public ulong Learnt { get; private set; }
    /// <summary>Name of the one that is told now, or null.</summary>
    public string? Now => _now < 0 ? null : All[_now].Name;

    /// <param name="place">The key of a place on the skill bar.</param>
    public LessonLine(Element root, Func<int, string> place)
    {
        _place = place;
        _line = Ui.Box(root, "lesson");
        var line = Ui.Box(_line, "lesson-line");
        _keys = Ui.Box(line, "lesson-keys");
        var side = Ui.Box(line, "lesson-side");
        _words = Ui.Text(side, "lesson-words");
        side.Add(_bar = new Bar("bar-lesson"));
    }

    public void Take(ulong learnt) { Learnt = learnt; if (_now >= 0 && Knows(_now)) End(); }

    bool Knows(int i) => (Learnt >> i & 1) != 0;

    public void Frame(in Moment m, float dt)
    {
        _clock += dt;
        for (int i = 0; i < All.Length; i++)
        {
            if (Knows(i)) continue;
            Lesson l = All[i];
            // the wound is bound when there is none any more
            _did[i] = l.Name == "wound" ? _fits[i] > 0f && !m.Bleeding ? 1f : 0f : _did[i] + l.Does(in m, dt);
            if (_did[i] >= l.Need) { Learnt |= 1ul << i; continue; }
            if (m.Away) continue;
            // a fight comes and goes; what was nearly told is told sooner next time
            _fits[i] = l.When(in m) ? _fits[i] + dt : MathF.Max(0f, _fits[i] - dt * 0.25f);
        }

        if (_now >= 0)
        {
            _since += dt;
            Lesson l = All[_now];
            if (Knows(_now))
            {
                if (!_praised) { (_praised, _since) = (true, 0f); Touch.Sound(HudSound.Tick); Ui.On(_line, "done", true); _bar.Set(1f); }
                else if (_since > Praise) End();
            }
            else if (m.Away || _since > Stays || _since > 2f && !l.When(in m) && l.Fight) Leave();
            else _bar.Set(_did[_now] / l.Need);
            return;
        }
        _rest -= dt;
        if (_rest > 0f || m.Away) return;
        for (int i = 0; i < All.Length; i++)
        {
            Lesson l = All[i];
            if (Knows(i) || _fits[i] < l.Wait || _clock < _again[i] || !l.When(in m)) continue;
            // nobody reads about maps while something bites
            if (!l.Fight && m.Foe < 12f) continue;
            Tell(i);
            break;
        }
    }

    void Tell(int i)
    {
        Lesson l = All[i];
        (_now, _since, _praised) = (i, 0f, false);
        for (int k = 0; k < _caps.Length; k++)
        {
            if (_caps[k] != null) { KeyNames.Forget(_caps[k]); _caps[k].Remove(); }
            _caps[k] = null!;
            if (k >= l.Keys.Length) continue;
            string key = l.Keys[k];
            bool place = key.StartsWith('#');
            if (place) key = _place(key[1] - '0');
            _caps[k] = place ? Ui.Text(_keys, "key", key) : Ui.Key(_keys, key == "" ? "Mouse" : key, true);
        }
        Ui.Say(_words, l.Words);
        Ui.On(_line, "done", false);
        Ui.On(_line, "shown", true);
        _bar.Set(_did[i] / l.Need);
    }

    /// <summary>Not followed: later once more, and after that never.</summary>
    void Leave()
    {
        _again[_now] = _clock + 60f * (1 << _told[_now]);
        if (++_told[_now] >= Times) Learnt |= 1ul << _now;
        End();
    }

    void End()
    {
        (_now, _rest) = (-1, Between);
        Ui.On(_line, "shown", false);
    }
}
