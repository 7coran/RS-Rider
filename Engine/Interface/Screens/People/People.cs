namespace Sapien.Interface;

/// <summary>A race to choose from: its name and a sentence or two about it. One that is not playable yet is shown and cannot be chosen.</summary>
public sealed record RaceChoice(string Name, string About, bool Playable = true);

/// <summary>A class to start with: one line about it, and the skill whose picture stands for it.</summary>
public sealed record ClassChoice(string Name, string About, int Skill);

/// <summary>Something that slides from 0 to 1; 0.5 is how the race was made. Lines with the same group stand under one heading.</summary>
public record struct SliderChoice(string Group, string Name, float Value);

/// <summary>One of several: by name, or by colour when <see cref="Colours"/> is given. Lines with the same group stand under one heading.</summary>
public record struct PickChoice(string Group, string Name, string[]? Names, Colour[]? Colours, int Chosen)
{
    public readonly int Count => Colours?.Length ?? Names?.Length ?? 0;
}

/// <summary>Somebody on the list of the player's characters, all in words.</summary>
public sealed record PersonLine(string Name, string Race, string Class, int Level, string Where, string LastPlayed);

/// <summary>Somebody deleted who can still be brought back.</summary>
public sealed record GonePerson(string Name, string Race, string Class, int Level, int DaysLeft);

/// <summary>What the screens for making and choosing a character share: the free middle, where the body stands and is turned, and the row that asks for a name.</summary>
sealed class BodySpace
{
    /// <summary>Degrees a body turns for every point the mouse is dragged.</summary>
    const float PerPoint = 0.4f;
    readonly Element _box;
    readonly Touch _touch;
    readonly Touch.Spot _spot;
    float _last = float.NaN;
    bool _held;

    public Action<float> Turned = _ => { }, Zoomed = _ => { };
    public Area At => _box.World;

    public BodySpace(Element page, Touch touch)
    {
        _box = Ui.Box(page, "body-space");
        _touch = touch;
        _spot = touch.Add(_box, null);
        _spot.Slide = part =>
        {
            _held = true;
            float x = part * _box.World.W;
            if (!float.IsNaN(_last) && x != _last) Turned((x - _last) * PerPoint);
            _last = x;
        };
    }

    /// <summary>After the mouse was looked at.</summary>
    public void Frame()
    {
        if (!_held) _last = float.NaN;
        _held = false;
        if (_touch.Wheel != 0f && _touch.Over == _spot) Zoomed(_touch.Wheel);
    }
}

/// <summary>A line to type a name in. It always listens while its screen shows it.</summary>
sealed class NameField : Element
{
    readonly Label _text, _hint;
    readonly Element _caret;
    readonly int _most;
    float _blink;

    public string Name { get; private set; } = "";
    public string Hint { set => Ui.Say(_hint, value); }

    public NameField(string classes, string hint, int most) : base("name-field " + classes)
    {
        _most = most;
        _hint = Ui.Text(this, "name-hint", hint);
        _text = Ui.Text(this, "name-text");
        _caret = Ui.Box(this, "name-caret");
    }

    public void Put(string name)
    {
        Name = name;
        Ui.Say(_text, name);
        Ui.On(_hint, "gone", name.Length > 0);
        _blink = 0f;
    }

    /// <summary>True when the name changed.</summary>
    public bool Keys(in Hands hands, float dt)
    {
        _blink = (_blink + dt) % 1f;
        Ui.On(_caret, "off", _blink > 0.55f);
        string name = Name;
        if (hands.Back && name.Length > 0) name = name[..^1];
        if (hands.Typed != null) foreach (char c in hands.Typed) if (!char.IsControl(c) && name.Length < _most) name += c;
        if (name == Name) return false;
        Put(name);
        return true;
    }
}
