using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// Making a new character: race, sex and class on the left, its shape on the right, its name below, and the body in the free middle, which
/// the game draws. The screen keeps nothing of the character: it says what was pressed and is shown what became of it. Its look is Look/People.css.
/// </summary>
public sealed class CharacterMake
{
    public const int LongestName = 20;

    readonly Element _page, _shape, _create, _armourBox;
    readonly Element[] _races, _classes, _sexes = new Element[2];
    readonly RaceChoice[] _raceOf;
    readonly ClassChoice[] _classOf;
    readonly Label _raceAbout, _classAbout, _word, _createWord;
    readonly NameField _name;
    readonly BodySpace _body;
    readonly Touch _touch = new(), _shapeTouch = new();
    readonly Dictionary<string, Element> _named = [];
    bool _armour = true, _busy, _open;
    string? _trouble = "";

    public Action<int> RaceChosen = _ => { }, ClassChosen = _ => { };
    public Action<bool> WomanChosen = _ => { };
    /// <summary>Which slider, and where it stands now (0 to 1). Comes with every movement of the mouse.</summary>
    public Action<int, float> Slid = (_, _) => { };
    public Action<int, int> Picked = (_, _) => { };
    public Action<string> NameTyped = _ => { };
    /// <summary>Show the body with its armour, or bare.</summary>
    public Action<bool> Armour = _ => { };
    /// <summary>Degrees the body was turned by, and notches of the wheel, up is nearer.</summary>
    public Action<float> Turned { set => _body.Turned = value; }
    public Action<float> Zoomed { set => _body.Zoomed = value; }
    public Action Random = () => { }, Create = () => { }, Back = () => { };

    /// <summary>Where the body stands, in points of the panel.</summary>
    public Area Figure => _body.At;
    /// <summary>The name as it stands in the field.</summary>
    public string Name => _name.Name;

    public CharacterMake(Element screen, RaceChoice[] races, ClassChoice[] classes)
    {
        (_raceOf, _classOf) = (races, classes);
        _page = Ui.Box(screen, "people");
        Ui.Box(_page, "people-shade-left"); Ui.Box(_page, "people-shade-right"); Ui.Box(_page, "people-shade-low");
        _body = new(_page, _touch);

        var left = Ui.Window(_page, "make-left", "New character", out _);
        Ui.Text(left, "eyebrow make-head", "RACE");
        var list = Ui.Box(left, "race-list");
        _races = new Element[races.Length];
        for (int i = 0; i < races.Length; i++)
        {
            int k = i;
            var row = _races[i] = _named["race" + i] = Ui.Box(list, races[i].Playable ? "race-row" : "race-row off");
            Ui.Text(row, "race-name", races[i].Name);
            _touch.Add(row, () => RaceChosen(k));
        }
        _raceAbout = Ui.Text(left, "make-about race-about");
        var sexes = Ui.Box(left, "sexes");
        for (int i = 0; i < 2; i++)
        {
            bool woman = i == 1;
            _sexes[i] = _named[woman ? "woman" : "man"] = Ui.Button(sexes, "sex", woman ? "Female" : "Male");
            _touch.Add(_sexes[i], () => WomanChosen(woman));
        }
        Ui.Text(left, "eyebrow make-head", "CLASS");
        var kinds = Ui.Box(left, "class-list");
        _classes = new Element[classes.Length];
        for (int i = 0; i < classes.Length; i++)
        {
            int k = i;
            var row = _classes[i] = _named["class" + i] = Ui.Box(kinds, "class-row");
            Ui.Box(row, "class-picture").Image = Art.Skill(classes[i].Skill);
            Ui.Box(row, "class-rim");
            Ui.Text(row, "class-name", classes[i].Name);
            _touch.Add(row, () => ClassChosen(k));
        }
        _classAbout = Ui.Text(left, "make-about");
        Ui.Text(left, "make-note", "Your class is only where you start. Later you can learn the skills of every class.");

        var right = Ui.Window(_page, "make-right", "Appearance", out var title);
        _touch.Add(_named["random"] = Ui.Button(title!.Parent, "make-random", "Random"), () => Random());
        _shape = Ui.Box(right, "shape");

        var low = Ui.Box(_page, "make-low");
        _armourBox = _named["armour"] = Ui.Box(low, "armour-switch");
        Ui.Text(_armourBox, "armour-word", "Show armour");
        Ui.Box(Ui.Box(_armourBox, "toggle on"), "toggle-knob");
        _touch.Add(_armourBox, () => { _armour = !_armour; Ui.On(_armourBox[1], "on", _armour); Armour(_armour); });
        low.Add(_name = new("", "Name your character", LongestName));
        _word = Ui.Text(low, "make-word");
        _create = _named["create"] = Ui.Button(low, "button-main make-create off", "Create character");
        _createWord = (Label)_create[1];
        _touch.Add(_create, Go);
        _touch.Add(_named["back"] = Ui.Button(_page, "people-back", "Back", "Esc"), () => Back());
    }

    /// <param name="race">Which race, class and sex the character has now; -1 = none yet.</param>
    public void Show(int race, bool woman, int kind)
    {
        for (int i = 0; i < _races.Length; i++) Ui.On(_races[i], "chosen", i == race);
        for (int i = 0; i < _classes.Length; i++) Ui.On(_classes[i], "chosen", i == kind);
        Ui.On(_sexes[0], "chosen", !woman);
        Ui.On(_sexes[1], "chosen", woman);
        Ui.Say(_raceAbout, race < 0 ? "" : _raceOf[race].About);
        Ui.Say(_classAbout, kind < 0 ? "" : _classOf[kind].About);
    }

    /// <summary>How the name stands: null = it is free, "" = nothing to say yet, otherwise what is wrong with it. While busy nothing can be created.</summary>
    public void Show(string? trouble, bool busy)
    {
        (_trouble, _busy) = (trouble, busy);
        Tell();
    }

    void Tell()
    {
        bool can = !_busy && _trouble == null && _name.Name.Length > 0;
        Ui.On(_create, "off", !can);
        Ui.Say(_createWord, _busy ? "One moment" : "Create character");
        Ui.Say(_word, _trouble ?? (_name.Name.Length > 0 ? "This name is free." : ""));
        Ui.On(_word, "bad", _trouble is { Length: > 0 });
        Ui.On(_word, "good", _trouble == null);
    }

    void Go() { if (!_create.Has("off")) Create(); }

    // ---------------------------------------------------------------- shape

    sealed class Line { public required string Group, Name; public string[]? Names; public Colour[]? Colours; public Label? Value; public Element? Full, Grip; public Element[] Dots = []; public float At = -1f; public int Chosen = -1; }
    readonly List<Line> _sliders = [], _picks = [];

    /// <summary>What can be shaped and how it stands. The lines are built anew only when they are others than before, such as for another race.</summary>
    public void Show(ReadOnlySpan<SliderChoice> sliders, ReadOnlySpan<PickChoice> picks)
    {
        bool same = sliders.Length == _sliders.Count && picks.Length == _picks.Count;
        for (int i = 0; same && i < sliders.Length; i++) same = _sliders[i].Name == sliders[i].Name && _sliders[i].Group == sliders[i].Group;
        for (int i = 0; same && i < picks.Length; i++) same = _picks[i].Name == picks[i].Name && _picks[i].Group == picks[i].Group && Alike(_picks[i].Names, picks[i].Names) && Alike(_picks[i].Colours, picks[i].Colours);
        if (!same) Build(sliders, picks);
        for (int i = 0; i < sliders.Length; i++)
        {
            var l = _sliders[i];
            if (l.At == sliders[i].Value) continue;
            l.At = sliders[i].Value;
            l.Full!.LeftPart = MathF.Min(l.At, 0.5f);
            l.Full.WidthPart = MathF.Abs(l.At - 0.5f);
            l.Grip!.LeftPart = l.At;
        }
        for (int i = 0; i < picks.Length; i++)
        {
            var l = _picks[i];
            if (l.Chosen == picks[i].Chosen) continue;
            l.Chosen = picks[i].Chosen;
            if (l.Value != null) Ui.Say(l.Value, (uint)l.Chosen < (uint)l.Names!.Length ? l.Names[l.Chosen] : "");
            for (int k = 0; k < l.Dots.Length; k++) Ui.On(l.Dots[k], "chosen", k == l.Chosen);
        }
    }

    static bool Alike<T>(T[]? a, T[]? b) => ReferenceEquals(a, b) || a != null && b != null && a.AsSpan().SequenceEqual(b);

    void Build(ReadOnlySpan<SliderChoice> sliders, ReadOnlySpan<PickChoice> picks)
    {
        _shape.Clear();
        _shapeTouch.Clear();
        _sliders.Clear();
        _picks.Clear();
        // a heading for every group, in the order they first come; what slides stands before what is picked
        var groups = new List<string>();
        foreach (var s in sliders) if (!groups.Contains(s.Group)) groups.Add(s.Group);
        foreach (var p in picks) if (!groups.Contains(p.Group)) groups.Add(p.Group);
        foreach (var s in sliders) _sliders.Add(new() { Group = s.Group, Name = s.Name });
        foreach (var p in picks) _picks.Add(new() { Group = p.Group, Name = p.Name, Names = p.Names, Colours = p.Colours });
        foreach (string g in groups)
        {
            Ui.Text(_shape, "eyebrow make-head", g.ToUpperInvariant());
            for (int i = 0; i < _sliders.Count; i++) if (_sliders[i].Group == g) Slider(i);
            for (int i = 0; i < _picks.Count; i++) if (_picks[i].Group == g) Pick(i);
        }
    }

    Element Row(string name)
    {
        var line = Ui.Box(_shape, "shape-line");
        Ui.Text(line, "shape-name", name);
        return line;
    }

    void Slider(int i)
    {
        var l = _sliders[i];
        Element rail = _named["slider" + i] = Ui.Box(Row(l.Name), "slider shape-slider"), bar = Ui.Box(rail, "slider-rail");
        l.Full = Ui.Box(bar, "slider-full");
        Ui.Box(rail, "shape-middle");
        l.Grip = Ui.Box(rail, "slider-grip");
        // the right button puts it back to how the race was made; near the middle it catches there
        _shapeTouch.Add(rail, null, () => Slid(i, 0.5f)).Slide = v =>
        {
            v = MathF.Abs(v - 0.5f) < 0.025f ? 0.5f : MathF.Round(v * 100f) / 100f;
            if (v != l.At) Slid(i, v);
        };
    }

    void Pick(int i)
    {
        var l = _picks[i];
        var line = Row(l.Name);
        if (l.Colours is { } colours)
        {
            var dots = Ui.Box(line, "dyes");
            l.Dots = new Element[colours.Length];
            for (int k = 0; k < colours.Length; k++)
            {
                int c = k;
                var dot = l.Dots[k] = _named[$"pick{i}.{k}"] = Ui.Box(dots, "dye");
                Ui.Box(dot, "dye-ground").Back = colours[k];
                _shapeTouch.Add(dot, () => Picked(i, c));
            }
            return;
        }
        int count = l.Names?.Length ?? 0;
        void Step(int by) { if (count > 0) Picked(i, (l.Chosen + by + count) % count); }
        var less = Ui.Box(line, "setting-step");
        Ui.Box(less, "setting-arrow setting-less");
        l.Value = Ui.Text(line, "setting-value shape-value");
        var more = _named["pick" + i] = Ui.Box(line, "setting-step");
        Ui.Box(more, "setting-arrow setting-more");
        _shapeTouch.Add(less, () => Step(-1));
        _shapeTouch.Add(more, () => Step(1));
    }

    // ---------------------------------------------------------------- running

    public bool IsOpen => _open;

    /// <summary>Opens it with an empty name, or closes it.</summary>
    public void SetOpen(bool open)
    {
        if (open == _open) return;
        _open = open;
        Ui.On(_page, "open", open);
        _touch.Release();
        _shapeTouch.Release();
        if (!open) return;
        _name.Put("");
        Ui.On(_armourBox[1], "on", _armour = true);
        Show("", false);
    }

    /// <summary>Once a frame. Letters typed go into the name, so the window has to pass them on while this is open.</summary>
    public void Frame(in Hands hands, float dt)
    {
        if (!_open) return;
        if (hands.Escape) { Back(); return; }
        _touch.Update(in hands);
        _shapeTouch.Update(in hands);
        _body.Frame();
        if (!_open || _busy) return;
        if (_name.Keys(in hands, dt)) { Show("", false); NameTyped(_name.Name); }
        if (hands.Enter) Go();
    }

    /// <summary>Middle of something by its name, for a script: race0, man, woman, class0, slider0, pick0, pick0.2, random, armour, create, back.</summary>
    public bool TryFind(string name, out Vector2 at)
    {
        at = default;
        if (!_named.TryGetValue(name, out var e) || !e.There) return false;
        at = e.World.Middle;
        return true;
    }
}
