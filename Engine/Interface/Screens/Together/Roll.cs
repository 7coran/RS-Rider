namespace Sapien.Interface;

/// <summary>A list that scrolls with the wheel. Its rows are made once and used again; whoever owns it fills them.</summary>
public sealed class Roll<T> : Element where T : class
{
    readonly Element _inner, _track, _knob;
    readonly Touch _touch;
    readonly Func<Element, int, T> _make;
    readonly List<(Element box, T row)> _rows = [];
    readonly Label _empty;
    float _at, _shown = float.NaN, _most = -1f;
    int _count;

    /// <param name="make">Builds a row into its box and gives back what is needed to fill it. The number is its place.</param>
    /// <param name="empty">Said when there is nothing.</param>
    public Roll(string classes, Touch touch, Func<Element, int, T> make, string empty) : base("roll " + classes)
    {
        (_touch, _make) = (touch, make);
        var clip = Ui.Box(this, "roll-clip");
        _inner = Ui.Box(clip, "roll-inner");
        _track = Ui.Box(this, "roll-track gone");
        _knob = Ui.Box(_track, "roll-knob");
        _empty = Ui.Text(this, "roll-empty", empty);
    }

    public int Rows => _count;
    public string Empty { set => Ui.Say(_empty, value); }

    /// <summary>So many rows; then fill each through <see cref="this[int]"/>.</summary>
    public void Set(int count)
    {
        while (_rows.Count < count)
        {
            int place = _rows.Count;
            var box = Ui.Box(_inner, "roll-row");
            _rows.Add((box, _make(box, place)));
        }
        for (int i = 0; i < _rows.Count; i++) Ui.On(_rows[i].box, "gone", i >= count);
        _count = count;
        Ui.On(_empty, "gone", count > 0);
    }

    public new T this[int place] => _rows[place].row;
    public Element Box(int place) => _rows[place].box;

    /// <summary>What a mouse may press inside a row: it only counts where the list shows it.</summary>
    public Touch.Spot Reach(Element e, Action? press, Action? clear = null) { var s = _touch.Add(e, press, clear); s.Clip = In0; return s; }
    Element In0 => _inner.Parent!;

    public void Top() => _at = 0f;

    /// <summary>Once a frame, after the mouse was looked at.</summary>
    public void Frame()
    {
        float high = In0.World.H, full = _inner.World.H, most = MathF.Max(0f, full - high);
        if (_touch.Wheel != 0f && In0.World.Holds(_touch.At)) _at -= _touch.Wheel * 96f;
        _at = Math.Clamp(_at, 0f, most);
        Ui.On(_track, "gone", most <= 0.5f);
        if (_at == _shown && most == _most) return;
        (_shown, _most) = (_at, most);
        _inner.Shift = new(0f, -_at);
        if (most > 0.5f) { _knob.Height = MathF.Max(24f, high * high / full); _knob.Shift = new(0f, _at / full * high); }
    }
}
