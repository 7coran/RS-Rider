namespace Sapien.Interface;

/// <summary>The pieces every screen is made of. Code sets words, pictures and state classes ("hover", "off", "q3"); colours and sizes are the sheets' alone.</summary>
public static class Ui
{
    /// <summary>A box with style classes, separated by spaces.</summary>
    public static Element Box(Element? parent, string classes)
    {
        var e = new Element(classes);
        parent?.Add(e);
        return e;
    }

    public static Label Text(Element? parent, string classes, string text = "")
    {
        var e = new Label(classes, text);
        parent?.Add(e);
        return e;
    }

    /// <summary>A panel: ground, light edge, and its name above a fading rule.</summary>
    public static Element Window(Element? parent, string classes, string? name, out Label? title)
    {
        var p = Box(parent, "panel " + classes);
        Box(p, "panel-grain"); Box(p, "panel-light"); Box(p, "panel-frame");
        title = null;
        if (name == null) return p;
        title = Text(Box(p, "panel-head"), "panel-title", name);
        Box(p, "rule");
        return p;
    }

    /// <summary>What a panel is made of, laid behind something that is not a window.</summary>
    public static Element Plate(Element? parent, string classes)
    {
        var p = Box(parent, "plate-ground " + classes);
        Box(p, "panel-grain"); Box(p, "panel-light"); Box(p, "panel-frame plate-frame");
        return p;
    }

    /// <summary>A sum of marks with the coin before it. The number is the label returned.</summary>
    public static Label Coins(Element? parent, string classes, string text = "")
    {
        var c = Box(parent, "coins " + classes);
        Box(c, "coins-sign");
        return Text(c, "coins-count", text);
    }

    /// <summary>A key as it is printed on the keyboard, or a mouse button ("LMB", "RMB"). With a controller in hand it shows the button that does the same.</summary>
    /// <param name="world">It is pressed while playing, not in a window.</param>
    public static Element Key(Element? parent, string key, bool world = false) => KeyNames.Make(parent, key, world);

    public static Element Button(Element? parent, string classes, string text, string? key = null)
    {
        var b = Box(parent, "button " + classes);
        Box(b, "button-light");
        Text(b, "button-text", text);
        if (key != null) Key(b, key);
        return b;
    }

    /// <summary>Put a state class on or off. Costs nothing when it already is.</summary>
    public static void On(Element e, string state, bool on) => e.Set(state, on);
    public static void Say(Label l, string text) => l.Text = text;

    static readonly string[] Quality = ["q0", "q1", "q2", "q3", "q4"];
    /// <summary>Dress something in the colours of a quality (0 common to 4 legendary, -1 none).</summary>
    public static void SetQuality(Element e, int quality) { for (int i = 0; i < Quality.Length; i++) e.Set(Quality[i], i == quality); }

    static readonly string[] Numbers = new string[2048];
    /// <summary>A number in words, that never costs memory twice.</summary>
    public static string Number(int n) => (uint)n < 2048u ? Numbers[n] ??= n.ToString() : n.ToString();
}

/// <summary>Something that shows how much of a whole there is, 0 to 1.</summary>
public interface IFills { void Set(float part); }

/// <summary>A stretch of a ring, as large as its box and in its text colour, that fills clockwise. A paler one behind it (class "ring-ground") shows the whole.</summary>
public sealed class Ring : Element, IFills
{
    readonly float _from, _to, _thick;
    readonly bool _back;
    float _part = 1;

    /// <param name="from">Where it begins and ends, 0 to 1 clockwise from the top.</param><param name="back">It fills from its end to its beginning.</param>
    public Ring(string classes, float from, float to, float thick, bool back = false) : base(classes) => (_from, _to, _thick, _back) = (from, to, thick, back);

    public void Set(float part)
    {
        part = Math.Clamp(part, 0f, 1f);
        if (MathF.Abs(part - _part) < 0.002f) return;
        _part = part;
        Changed();
    }

    internal override bool Paints => true;
    internal override void Paint(Painter to, in Pose at, float fade)
    {
        float far = (_to - _from) * _part;
        if (_back) to.Arc(this, in at, fade, _to - far, _to, _thick); else to.Arc(this, in at, fade, _from, _from + far, _thick);
    }
}

/// <summary>A bar that fills from the left. The filling slides behind a clip, so it moves pixels but never the layout. A pale trail stays for a moment and shows what was lost.</summary>
public sealed class Bar : Element, IFills
{
    readonly Element _fill, _trail;
    readonly Element? _won;
    float _shown = -1, _wonShown = 0;

    /// <param name="winnable">It can also show a paler stretch past its end (<see cref="SetWon"/>).</param>
    public Bar(string classes, bool winnable = false) : base("bar " + classes)
    {
        var clip = Ui.Box(this, "bar-clip");
        _trail = Ui.Box(clip, "bar-trail");
        if (winnable) _won = Ui.Box(clip, "bar-won gone");
        _fill = Ui.Box(clip, "bar-fill");
        Ui.Box(_fill, "bar-shine"); Ui.Box(_fill, "bar-edge");
        Ui.Box(this, "bar-rim");
    }

    /// <param name="part">0 empty to 1 full.</param>
    public void Set(float part)
    {
        part = Math.Clamp(part, 0f, 1f);
        if (MathF.Abs(part - _shown) < 0.0005f) return;
        // going up, the trail has nothing to tell: it jumps along (class "rising" drops its delay)
        Set("rising", part > _shown);
        _shown = part;
        _fill.ShiftPart = _trail.ShiftPart = new(part - 1, 0);
    }

    /// <summary>What can still be won back: the bar would then end at <paramref name="part"/>. 0 = nothing.</summary>
    public void SetWon(float part)
    {
        part = Math.Clamp(part, 0f, 1f);
        if (_won == null || MathF.Abs(part - _wonShown) < 0.0005f) return;
        _won.Set("gone", part <= 0f);
        _wonShown = part;
        _won.ShiftPart = new(part - 1, 0);
    }
}
