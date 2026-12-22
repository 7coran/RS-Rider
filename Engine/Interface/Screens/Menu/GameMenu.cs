namespace Sapien.Interface;

/// <summary>The menu behind Esc: go on, settings, quit. The game runs on behind it. Its look is Look/Menu.css.</summary>
public sealed class GameMenu
{
    const float SureFor = 4f;

    readonly Choices _choices;
    readonly Action _leave;
    readonly Func<bool> _inRun;
    readonly Element _page, _main, _settings;
    readonly Label _quitWord, _warning;
    readonly Touch _touch = new();
    readonly List<Action> _show = [];
    float _sure;

    public bool IsOpen { get; private set; }

    /// <param name="leave">Ends the game.</param>
    /// <param name="inRun">The player is inside a dungeon, where leaving costs what they carry.</param>
    public GameMenu(Element screen, Choices choices, Action leave, Func<bool> inRun)
    {
        (_choices, _leave, _inRun) = (choices, leave, inRun);
        _page = Ui.Box(screen, "menu");
        Ui.Box(_page, "menu-veil");
        _main = Ui.Window(_page, "menu-main", null, out _);
        Ui.Text(_main, "menu-name", "Sapien");
        Ui.Box(_main, "rule-middle menu-line");
        Button("Continue", () => SetOpen(false), "button-main ");
        Button("Settings", () => Turn(true));
        _quitWord = (Label)Button("Quit game", Quit)[1];
        _warning = Ui.Text(_main, "menu-warning");

        _settings = Ui.Window(_page, "menu-settings gone", "Settings", out var title);
        _touch.Add(Ui.Button(title!.Parent, "menu-back", "Back", "Esc"), () => Turn(false));
        Element both = Ui.Box(_settings, "settings-columns"), left = Ui.Box(both, "settings-column"), right = Ui.Box(both, "settings-column");
        var c = choices;
        Head(left, "GRAPHICS");
        Choice(left, "Display", Choices.WindowNames, () => c.Windowed ? 1 : 0, i => c.Windowed = i == 1);
        Choice(left, "Frame rate", Choices.FrameNames, () => c.Frames, i => c.Frames = i);
        Toggle(left, "Frame counter", () => c.ShowFrames, on => c.ShowFrames = on);
        Head(left, "CONTROLS");
        Slider(left, "Mouse speed", () => c.Mouse, v => c.Mouse = v);
        Toggle(left, "Invert Y axis", () => c.InvertLook, on => c.InvertLook = on);
        Toggle(left, "Jump again while Space is held", () => c.AutoHop, on => c.AutoHop = on);
        Toggle(left, "Teach me the keys while I play", () => c.Hints, on => { if (on && !c.Hints) c.Learnt = 0; c.Hints = on; });
        Ui.Text(left, "setting-note", "The keys of your skills are changed in the skill book.");
        Head(right, "SOUND");
        Slider(right, "Volume of everything", () => c.Volume, v => c.Volume = v);
        for (int i = 0; i < Choices.SoundNames.Length; i++)
        {
            int group = i;
            Slider(right, Choices.SoundNames[i], () => c.Sounds[group], v => c.Sounds[group] = v);
        }
        Ui.Text(right, "setting-note", "Footsteps give people away. Turn them up rather than down.");
    }

    public void SetOpen(bool open)
    {
        if (open != IsOpen) Touch.Sound(open ? HudSound.Open : HudSound.Close);
        IsOpen = open;
        Ui.On(_page, "open", open);
        _touch.Release();
        Sure(false);
        if (open) Turn(false);
    }

    /// <summary>To the settings, or back to the menu.</summary>
    public void Turn(bool settings)
    {
        Ui.On(_main, "gone", settings);
        Ui.On(_settings, "gone", !settings);
        foreach (var show in _show) show();
    }

    /// <summary>Once a frame, open or not.</summary>
    public void Frame(in Hands hands, float dt)
    {
        if (!IsOpen) return;
        if (hands.Escape)
        {
            if (_settings.Has("gone")) SetOpen(false); else Turn(false);
            return;
        }
        _touch.Update(in hands);
        if (_sure > 0f && (_sure -= dt) <= 0f) Sure(false);
    }

    /// <summary>Middle of a button or setting by its name, for a script.</summary>
    public bool TryFind(string name, out System.Numerics.Vector2 at)
    {
        at = default;
        var e = _named.GetValueOrDefault(name);
        if (e == null || !e.There) return false;
        at = e.World.Middle;
        return true;
    }
    readonly Dictionary<string, Element> _named = [];

    // ---------------------------------------------------------------- building

    Element Button(string name, Action press, string look = "")
    {
        var b = _named[name] = Ui.Button(_main, look + "menu-button", name);
        _touch.Add(b, press);
        return b;
    }

    static void Head(Element parent, string name)
    {
        Ui.Text(parent, "eyebrow setting-head", name);
        Ui.Box(parent, "rule-thin");
    }

    static Element Line(Element parent, string name)
    {
        var line = Ui.Box(parent, "setting");
        Ui.Text(line, "setting-name", name);
        return line;
    }

    void Choice(Element parent, string name, string[] names, Func<int> now, Action<int> set)
    {
        Element line = Line(parent, name), less = Ui.Box(line, "setting-step");
        Ui.Box(less, "setting-arrow setting-less");
        var value = Ui.Text(line, "setting-value");
        var more = _named[name] = Ui.Box(line, "setting-step");
        Ui.Box(more, "setting-arrow setting-more");
        void Show() => Ui.Say(value, names[now()]);
        void Step(int by) { int to = (now() + by + names.Length) % names.Length; _choices.Set(() => set(to)); Show(); }
        _touch.Add(less, () => Step(-1));
        _touch.Add(more, () => Step(1));
        _show.Add(Show);
    }

    void Toggle(Element parent, string name, Func<bool> now, Action<bool> set)
    {
        var line = _named[name] = Line(parent, name);
        var word = Ui.Text(line, "toggle-word");
        var box = Ui.Box(line, "toggle");
        Ui.Box(box, "toggle-knob");
        void Show() { Ui.On(box, "on", now()); Ui.Say(word, Choices.OffOn[now() ? 1 : 0]); }
        _touch.Add(line, () => { bool to = !now(); _choices.Set(() => set(to)); Show(); });
        _show.Add(Show);
    }

    void Slider(Element parent, string name, Func<float> now, Action<float> set)
    {
        Element line = Line(parent, name), rail = _named[name] = Ui.Box(line, "slider");
        Element full = Ui.Box(Ui.Box(rail, "slider-rail"), "slider-full"), grip = Ui.Box(rail, "slider-grip");
        var value = Ui.Text(line, "slider-value");
        void Show()
        {
            float v = now();
            full.WidthPart = v;
            grip.LeftPart = v;
            Ui.Say(value, Ui.Number((int)MathF.Round(v * 100f)));
        }
        _touch.Add(rail, null).Slide = v =>
        {
            v = MathF.Round(v * 100f) / 100f;
            if (v == now()) return;
            _choices.Set(() => set(v));
            Show();
        };
        _show.Add(Show);
    }

    // ---------------------------------------------------------------- leaving

    void Sure(bool on)
    {
        _sure = on ? SureFor : 0f;
        bool run = on && _inRun();
        Ui.Say(_quitWord, on ? "Yes, quit" : "Quit game");
        Ui.Say(_warning, !on ? "" : run ? "You are inside a dungeon. Leaving now counts as dying: what you carry is lost." : "Click once more to leave.");
        Ui.On(_warning, "bad", run);
    }

    void Quit() { if (_sure <= 0f) Sure(true); else _leave(); }
}
