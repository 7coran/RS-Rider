using System.Numerics;

namespace Sapien.Interface;

/// <summary>A rectangle, in panel units from the top left.</summary>
public readonly record struct Area(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public Vector2 Middle => new(X + W / 2, Y + H / 2);
    public bool Holds(Vector2 p) => p.X >= X && p.Y >= Y && p.X < X + W && p.Y < Y + H;
    public bool Meets(in Area o) => o.X < Right && X < o.Right && o.Y < Bottom && Y < o.Bottom;
}

/// <summary>
/// One box of a screen. What it looks like comes from the style sheets by its classes; code sets classes, words, pictures and,
/// where a place or size is worked out by the game, the few values below. Setting what is already set costs nothing.
/// </summary>
public class Element
{
    internal readonly List<Element> In = [];
    readonly List<string> _classes = [];
    public Element? Parent { get; private set; }
    /// <summary>Whatever the screen wants to remember here.</summary>
    public object? Tag;

    // ---- what the stage works out
    internal Look Look = Look.Bare;
    internal bool LookOld = true, DeepOld = true, InnerOld = true, LayoutOld = true, Styled;
    internal Spot Place;                    // where and how large, inside the parent
    internal readonly Measured[] Known = new Measured[4];
    internal byte KnownNext;
    internal Stage? Stage;
    internal Motion? Motion;
    internal Screen? Root;

    // ---- what code sets; NaN is "as the sheet says"
    internal float SetWidth = float.NaN, SetWidthPart = float.NaN, SetHeight = float.NaN, SetLeft = float.NaN, SetLeftPart = float.NaN, SetTop = float.NaN, SetFade = float.NaN, SetTurn = float.NaN;
    internal Vector2? SetShift, SetShiftPart, SetScale;
    internal uint? SetInk, SetBack, SetTint;
    internal Picture SetImage;

    public Element(string classes = "") => Dress(classes);

    // ---------------------------------------------------------------- the tree

    public int Count => In.Count;
    public Element this[int i] => In[i];

    public void Add(Element e)
    {
        e.Remove();
        e.Parent = this;
        In.Add(e);
        e.Join(Root);
        e.LookOld = true;
        Outdated(true);
    }

    public void Remove()
    {
        if (Parent == null) return;
        Parent.In.Remove(this);
        Parent.Outdated(false);
        Parent.LayoutChanged();
        Parent = null;
        Join(null);
    }

    public void Clear()
    {
        if (In.Count == 0) return;
        foreach (var e in In) { e.Parent = null; e.Join(null); }
        In.Clear();
        LayoutChanged();
    }

    void Join(Screen? root)
    {
        if (Root == root) return;
        Motion?.Drop();
        (Root, Stage, Styled, LookOld, DeepOld, InnerOld, LayoutOld) = (root, root?.On, false, true, true, true, true);
        foreach (var e in In) e.Join(root);
    }

    // ---------------------------------------------------------------- classes

    public bool Has(string c)
    {
        foreach (string mine in _classes) if (ReferenceEquals(mine, c) || mine == c) return true;
        return false;
    }

    /// <summary>Puts a class on or off.</summary>
    public void Set(string c, bool on)
    {
        if (Has(c) == on) return;
        if (on) _classes.Add(string.Intern(c)); else _classes.Remove(c);
        LookOld = true;
        // only a few classes say something about what is inside the box that wears them
        if (Stage == null || Stage.Sheets.Reaches(c)) DeepOld = true;
        Outdated(false);
    }

    public void Dress(string classes)
    {
        foreach (string c in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Set(c, true);
    }

    internal List<string> Classes => _classes;
    /// <summary>The classes it wears, for tests.</summary>
    public IReadOnlyList<string> Worn => _classes;
    /// <summary>Drawn larger, smaller or turned by its sheet or by code, so not quite where <see cref="World"/> says.</summary>
    public bool Moved => Look.Scale != System.Numerics.Vector2.One || Look.Turn != 0 || !float.IsNaN(SetTurn);

    /// <summary>Something in here needs its look worked out again.</summary>
    void Outdated(bool layout)
    {
        for (var e = this; e != null; e = e.Parent) e.InnerOld = true;
        if (layout) LayoutChanged(); else Changed();
    }

    /// <summary>Sizes have to be worked out again, here and in everything round it.</summary>
    internal void LayoutChanged()
    {
        for (var e = this; e != null; e = e.Parent) { e.LayoutOld = true; e.KnownNext = 0; Array.Clear(e.Known); }
        Changed();
    }

    /// <summary>Has to be painted again.</summary>
    internal void Changed() { if (Root != null) Root.Old = true; }

    // ---------------------------------------------------------------- values from code

    void Lay(ref float mine, float v) { if (mine.Equals(v)) return; mine = v; LayoutChanged(); }
    public float Width { get => Place.W; set => Lay(ref SetWidth, value); }
    public float Height { get => Place.H; set => Lay(ref SetHeight, value); }
    /// <summary>A share of the parent's width.</summary>
    public float WidthPart { set => Lay(ref SetWidthPart, value); }
    /// <summary>Of something placed freely: a share of the parent's width.</summary>
    public float LeftPart { set => Lay(ref SetLeftPart, value); }
    public float Left { set => Lay(ref SetLeft, value); }
    public float Top { set => Lay(ref SetTop, value); }

    void Put<T>(ref T? mine, T? v, byte kind) where T : struct
    {
        if (EqualityComparer<T?>.Default.Equals(mine, v)) return;
        if (Styled && Look.Changes.Length > 0) { var was = Motion.Now(this, kind); mine = v; Motion.Aim(this, kind, was); } else mine = v;
        Changed();
    }
    /// <summary>Moved by this much after layout, in panel units. Costs no layout: use it for what moves every frame.</summary>
    public Vector2? Shift { get => SetShift; set => Put(ref SetShift, value, Motion.Shift); }
    /// <summary>Moved by a share of its own size.</summary>
    public Vector2? ShiftPart { get => SetShiftPart; set => Put(ref SetShiftPart, value, Motion.Shift); }
    public Vector2? Scale { get => SetScale; set => Put(ref SetScale, value, Motion.Scale); }
    public Colour? Ink { set => Put(ref SetInk, value?.Bits, Motion.Ink); }
    public Colour? Back { set => Put(ref SetBack, value?.Bits, Motion.Back); }
    public Colour? Tint { set => Put(ref SetTint, value?.Bits, Motion.Tint); }
    /// <summary>Degrees, clockwise.</summary>
    public float Turn { set { if (SetTurn.Equals(value)) return; SetTurn = value; Changed(); } }
    /// <summary>0 not there to 1 as the sheet says it; NaN gives it back to the sheet.</summary>
    public float Fade { set { if (SetFade.Equals(value)) return; var was = Motion.Now(this, Motion.Fade); SetFade = value; if (Styled && Look.Changes.Length > 0) Motion.Aim(this, Motion.Fade, was); Changed(); } }
    public Picture Image { get => SetImage; set { if (SetImage == value) return; SetImage = value; Changed(); } }

    // ---------------------------------------------------------------- where it is

    /// <summary>Where it lies on the screen, moved and all. Of a screen that has been laid out since the last change.</summary>
    public Area World
    {
        get
        {
            float x = 0, y = 0;
            for (var e = this; e != null; e = e.Parent) { var s = e.ShiftNow; x += e.Place.X + s.X; y += e.Place.Y + s.Y; }
            return new(x, y, Place.W, Place.H);
        }
    }

    internal Vector2 ShiftNow
    {
        get
        {
            if (Motion != null && Motion.Runs(Motion.Shift, out var v)) return new(v.X, v.Y);
            return Aimed;
        }
    }
    internal Vector2 Aimed =>
        SetShift == null && SetShiftPart == null ? new(Look.ShiftX.Of(Place.W), Look.ShiftY.Of(Place.H)) : (SetShift ?? default) + (SetShiftPart ?? default) * new Vector2(Place.W, Place.H);

    /// <summary>Not taken out of the layout, neither itself nor anything round it.</summary>
    public bool There { get { for (var e = this; e != null; e = e.Parent) if (e.Look.Gone) return false; return Root != null; } }

    /// <summary>Size of the words in it, if it holds any; asked by the layout.</summary>
    internal virtual bool Measure(float widest, out float w, out float h) { w = h = 0; return false; }
    internal virtual void Paint(Painter to, in Pose at, float fade) { }
    /// <summary>It paints something of its own.</summary>
    internal virtual bool Paints => false;
}

/// <summary>Words. A few marks are understood: &lt;b&gt;, &lt;color=#RRGGBB&gt;, and a new line.</summary>
public sealed class Label : Element
{
    string _text = "";
    internal readonly Words Words = new();

    public Label(string classes = "", string text = "") : base(classes) => Text = text;

    public string Text
    {
        get => _text;
        set
        {
            if (ReferenceEquals(_text, value) || _text == value) return;
            _text = value ?? "";
            Words.Say(_text);
            // words that fill a box of a given size move nothing else
            if (Look.FixedSize && float.IsNaN(SetWidth) && float.IsNaN(SetHeight)) Changed(); else LayoutChanged();
        }
    }

    internal override bool Measure(float widest, out float w, out float h)
    {
        if (Stage == null) { w = h = 0; return true; }
        Words.Shape(Stage.Fonts, Look);
        Words.Break(Look.Wraps ? widest : float.PositiveInfinity, out w, out h);
        return true;
    }

    internal override bool Paints => true;
    internal override void Paint(Painter to, in Pose at, float fade) => to.Say(this, in at, fade);
}

/// <summary>Where the layout put a box, inside its parent.</summary>
struct Spot { public float X, Y, W, H; }

/// <summary>What a box came to when it was measured with these limits.</summary>
struct Measured { public float Wide, High, MostW, MostH, W, H; public bool Is; }
