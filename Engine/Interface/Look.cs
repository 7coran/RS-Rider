using System.Globalization;
using System.Numerics;

namespace Sapien.Interface;

public readonly record struct Colour(uint Bits)
{
    // red lowest, as the card reads it
    public Colour(float r, float g, float b, float a = 1) : this(Byte(r) | Byte(g) << 8 | Byte(b) << 16 | Byte(a) << 24) { }
    public static Colour Of(int r, int g, int b, int a = 255) => new((uint)(r | g << 8 | b << 16) | (uint)a << 24);
    static uint Byte(float v) => (uint)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
    public static implicit operator Colour(uint rgb) => new((rgb >> 16 & 255) | (rgb & 0xFF00) | (rgb & 255) << 16 | 0xFF000000);
    /// <summary>From 0xRRGGBBAA, as the map keeps its colours.</summary>
    public static Colour Rgba(uint c) => new(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(c));
    public Colour With(float alpha) => new(Bits & 0xFFFFFF | Byte(alpha) << 24);
    internal static Vector4 Open(uint c) => new Vector4(c & 255, c >> 8 & 255, c >> 16 & 255, c >> 24) / 255f;
    internal static uint Close(Vector4 v) => new Colour(v.X, v.Y, v.Z, v.W).Bits;
    internal static uint Faded(uint c, float by) => by >= 1f ? c : c & 0xFFFFFF | (uint)((c >> 24) * by + 0.5f) << 24;
}

enum Unit : byte { Auto, Px, Part }
readonly record struct Len(float V, Unit U)
{
    public static readonly Len Auto = default, Zero = new(0, Unit.Px);
    public bool Is => U != Unit.Auto;
    /// <summary>NaN when it is not said, or a share of something not known yet.</summary>
    public float Of(float whole) => U switch { Unit.Px => V, Unit.Part => V / 100f * whole, _ => float.NaN };
}

record struct Sides { public Len L, T, R, B; }
enum Lie : byte { Start, Middle, End, Stretch, Between, Around, Auto }
struct Shade { public float X, Y, Blur, Spread; public uint Colour; public bool Inner, Is; }
sealed class Blend { public bool Round; public Vector2 Way; public (uint colour, Len at)[] Stops = []; }
struct Change { public byte What; public float Takes, Waits; public byte Ease; }

/// <summary>Everything the sheets say about a box, worked out. Shared by all boxes that come to the same, and never changed afterwards.</summary>
sealed class Look
{
    public static readonly Look Bare = new();

    // ---- handed down
    public uint Ink = 0xFFFFFFFF;
    public string Font = "";
    public float Size = 17, Spacing;
    public bool Wraps, Dots, Hidden;
    public Lie AlongText = Lie.Start, DownText = Lie.Start;
    public Shade TextShade;
    public Dictionary<string, string> Names = [];

    // ---- layout
    public bool Gone, Absolute, Row, Reverse, Folds, Clips;
    public float Grow, Shrink = 1;
    public Len Basis, Width, Height, MinW, MinH, MaxW, MaxH;
    public Sides Off, Margin = Zeros, Pad = Zeros;
    public Vector4 Edge;                    // border widths: left, top, right, bottom
    public Lie Across = Lie.Stretch, Self = Lie.Auto, Along = Lie.Start, Lines = Lie.Start;

    // ---- paint
    public float Fade = 1, Turn, Lean;         // Lean: for every pixel up, so far to the right
    public uint Back, Tint = 0xFFFFFFFF, EdgeInk = 0xFF000000, EdgeInkTop;
    public Vector4 Round;                   // corners: top left, top right, bottom right, bottom left
    public Len ShiftX = Len.Zero, ShiftY = Len.Zero;
    public Vector2 Scale = Vector2.One, About = new(0.5f, 0.5f);
    public Shade Shade;
    public string Picture = "";
    public Blend? Blend;
    public byte Fit;                        // 0 fill the box, 1 cover, 2 contain, 3 of a given size
    public Vector2 FitSize, FitAt;
    public bool Tiles;
    public Vector4 Slice; public float SliceScale = 1;
    public Change[] Changes = [];

    internal Picture? Found;                // the picture, once it has been looked up
    internal int Face = -1;

    /// <summary>Boxes that differ only in paint need no new layout.</summary>
    public bool Lies(Look o) => (Gone, Absolute, Row, Reverse, Folds, Grow, Shrink) == (o.Gone, o.Absolute, o.Row, o.Reverse, o.Folds, o.Grow, o.Shrink)
        && (Basis, Width, Height, MinW, MinH, MaxW, MaxH) == (o.Basis, o.Width, o.Height, o.MinW, o.MinH, o.MaxW, o.MaxH)
        && Off == o.Off && Margin == o.Margin && Pad == o.Pad && Edge == o.Edge && (Across, Self, Along, Lines) == (o.Across, o.Self, o.Along, o.Lines)
        && (Font, Size, Spacing, Wraps) == (o.Font, o.Size, o.Spacing, o.Wraps);

    static readonly Sides Zeros = new() { L = Len.Zero, T = Len.Zero, R = Len.Zero, B = Len.Zero };

    /// <summary>Its size does not depend on what is in it.</summary>
    public bool FixedSize => (Width.U == Unit.Px || Absolute && Off.L.Is && Off.R.Is) && (Height.U == Unit.Px || Absolute && Off.T.Is && Off.B.Is);

    /// <summary>What a box inside this one starts from.</summary>
    public Look Inner(bool words) => new()
    {
        Ink = Ink, Font = Font, Size = Size, Spacing = Spacing, Wraps = Wraps, Dots = Dots, Hidden = Hidden, AlongText = AlongText, DownText = DownText, TextShade = TextShade, Names = Names,
        Shrink = words ? 0 : 1,
    };

    // ---------------------------------------------------------------- reading a line of a sheet

    static float F(ReadOnlySpan<char> s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    public static Len Length(string s)
    {
        s = s.Trim();
        if (s is "auto" or "none" or "initial") return Len.Auto;
        if (s.EndsWith("px")) return new(F(s.AsSpan(0, s.Length - 2)), Unit.Px);
        if (s.EndsWith('%')) return new(F(s.AsSpan(0, s.Length - 1)), Unit.Part);
        return new(F(s), Unit.Px);
    }
    static float Px(string s) => Length(s).V;
    static float Seconds(string s) { s = s.Trim(); return s.EndsWith("ms") ? F(s.AsSpan(0, s.Length - 2)) / 1000f : F(s.AsSpan(0, s.Length - 1)); }

    public static uint Colours(string s)
    {
        s = s.Trim();
        if (s[0] == '#')
        {
            uint v = uint.Parse(s.AsSpan(1), NumberStyles.HexNumber);
            return s.Length == 9 ? ((Colour)(v >> 8)).Bits & 0xFFFFFF | (v & 255) << 24 : ((Colour)v).Bits;
        }
        if (s.StartsWith("rgb"))
        {
            var p = s[(s.IndexOf('(') + 1)..^1].Split(',');
            return new Colour(F(p[0]) / 255f, F(p[1]) / 255f, F(p[2]) / 255f, p.Length > 3 ? F(p[3]) : 1f).Bits;
        }
        return s switch { "white" => 0xFFFFFFFF, "black" => 0xFF000000, "transparent" => 0, _ => throw new FormatException("Not a colour: " + s) };
    }

    /// <summary>Splits at a character, but not inside brackets.</summary>
    public static List<string> Split(string s, char at)
    {
        var parts = new List<string>();
        int deep = 0, from = 0;
        for (int i = 0; i <= s.Length; i++)
        {
            if (i < s.Length && s[i] == '(') deep++;
            if (i < s.Length && s[i] == ')') deep--;
            if (i < s.Length && (s[i] != at || deep > 0)) continue;
            if (i > from) { string p = s[from..i].Trim(); if (p.Length > 0) parts.Add(p); }
            from = i + 1;
        }
        return parts;
    }

    static Sides Four(string v, Func<string, Len> read)
    {
        var p = Split(v, ' ');
        Len a = read(p[0]), b = p.Count > 1 ? read(p[1]) : a, c = p.Count > 2 ? read(p[2]) : a, d = p.Count > 3 ? read(p[3]) : b;
        return new() { T = a, R = b, B = c, L = d };
    }

    static Shade Shades(string v)
    {
        var s = new Shade();
        if (v.Trim() == "none") return s;
        s.Is = true;
        int n = 0;
        foreach (string p in Split(v, ' '))
            if (p == "inset") s.Inner = true;
            else if (p[0] is '#' or 'r') s.Colour = Colours(p);
            else { float f = Px(p); if (n == 0) s.X = f; else if (n == 1) s.Y = f; else if (n == 2) s.Blur = f; else s.Spread = f; n++; }
        return s;
    }

    static Lie Side(string v) => v.Trim() switch
    {
        "flex-start" or "left" or "upper" => Lie.Start, "center" or "middle" => Lie.Middle, "flex-end" or "right" or "lower" => Lie.End, "stretch" => Lie.Stretch,
        "space-between" => Lie.Between, "space-around" => Lie.Around, "auto" => Lie.Auto, _ => throw new FormatException("Not a place: " + v),
    };

    static float Share(string v) => v switch { "left" or "top" => 0f, "right" or "bottom" => 1f, "center" => 0.5f, _ => Length(v).V / 100f };
    static Vector2 Point(string v)
    {
        var p = Split(v, ' ');
        if (p.Count == 1) return p[0] is "top" or "bottom" ? new(0.5f, Share(p[0])) : new(Share(p[0]), 0.5f);
        return p[0] is "top" or "bottom" ? new(Share(p[1]), Share(p[0])) : new(Share(p[0]), Share(p[1]));
    }

    static byte Kind(string v) => v switch
    {
        "opacity" => Motion.Fade, "translate" => Motion.Shift, "scale" => Motion.Scale, "background-color" => Motion.Back, "border-color" => Motion.Edge, "color" => Motion.Ink,
        "-unity-background-image-tint-color" => Motion.Tint, _ => throw new FormatException("Cannot be moved slowly: " + v),
    };

    // the parts of a slow change come on lines of their own
    List<string>? _what, _takes, _waits, _eases;

    public void Read(string name, string v)
    {
        switch (name)
        {
            case "color": Ink = Colours(v); break;
            case "-unity-font-definition": Font = v; break;
            case "font-size": Size = Px(v); break;
            case "letter-spacing": Spacing = Px(v); break;
            case "white-space": Wraps = v == "normal"; break;
            case "text-overflow": Dots = v == "ellipsis"; break;
            case "visibility": Hidden = v == "hidden"; break;
            case "-unity-text-align": var a = v.Split('-'); (DownText, AlongText) = (Side(a[0]), Side(a[1])); break;
            case "text-shadow": TextShade = Shades(v); break;

            case "display": Gone = v == "none"; break;
            case "position": Absolute = v == "absolute"; break;
            case "flex-direction": Row = v.StartsWith("row"); Reverse = v.EndsWith("reverse"); break;
            case "flex-wrap": Folds = v == "wrap"; break;
            case "overflow": Clips = v == "hidden"; break;
            case "flex-grow": Grow = F(v); break;
            case "flex-shrink": Shrink = F(v); break;
            case "flex-basis": Basis = Length(v); break;
            case "width": Width = Length(v); break;
            case "height": Height = Length(v); break;
            case "min-width": MinW = Length(v); break;
            case "min-height": MinH = Length(v); break;
            case "max-width": MaxW = Length(v); break;
            case "max-height": MaxH = Length(v); break;
            case "left": Off.L = Length(v); break;
            case "top": Off.T = Length(v); break;
            case "right": Off.R = Length(v); break;
            case "bottom": Off.B = Length(v); break;
            case "margin": Margin = Four(v, Length); break;
            case "margin-left": Margin.L = Length(v); break;
            case "margin-top": Margin.T = Length(v); break;
            case "margin-right": Margin.R = Length(v); break;
            case "margin-bottom": Margin.B = Length(v); break;
            case "padding": Pad = Four(v, Length); break;
            case "padding-left": Pad.L = Length(v); break;
            case "padding-top": Pad.T = Length(v); break;
            case "padding-right": Pad.R = Length(v); break;
            case "padding-bottom": Pad.B = Length(v); break;
            case "border-width": var w = Four(v, Length); Edge = new(w.L.V, w.T.V, w.R.V, w.B.V); break;
            case "border-left-width": Edge.X = Px(v); break;
            case "border-top-width": Edge.Y = Px(v); break;
            case "border-right-width": Edge.Z = Px(v); break;
            case "border-bottom-width": Edge.W = Px(v); break;
            case "align-items": Across = Side(v); break;
            case "align-self": Self = Side(v); break;
            case "align-content": Lines = Side(v); break;
            case "justify-content": Along = Side(v); break;

            case "opacity": Fade = F(v); break;
            case "background-color": Back = Colours(v); break;
            case "border-color": EdgeInk = Colours(v); EdgeInkTop = 0; break;
            case "border-top-color": EdgeInkTop = Colours(v); break;
            case "border-radius": var r = Four(v, Length); Round = new(r.T.V, r.R.V, r.B.V, r.L.V); break;
            case "border-top-left-radius": Round.X = Px(v); break;
            case "border-top-right-radius": Round.Y = Px(v); break;
            case "border-bottom-right-radius": Round.Z = Px(v); break;
            case "border-bottom-left-radius": Round.W = Px(v); break;
            case "box-shadow": Shade = Shades(v); break;
            case "backdrop-filter": break;      // blurring what lies behind: not yet
            case "-unity-background-image-tint-color": Tint = Colours(v); break;
            case "background-image": Behind(v); break;
            case "background-repeat": Tiles = v == "repeat"; break;
            case "background-position": FitAt = Point(v); break;
            case "background-size":
                Fit = v switch { "cover" => 1, "contain" => 2, "100% 100%" => 0, _ => 3 };
                if (Fit == 3) { var s = Split(v, ' '); FitSize = new(Px(s[0]), Px(s[^1])); }
                break;
            case "-unity-slice-left": Slice.X = F(v); break;
            case "-unity-slice-top": Slice.Y = F(v); break;
            case "-unity-slice-right": Slice.Z = F(v); break;
            case "-unity-slice-bottom": Slice.W = F(v); break;
            case "-unity-slice-scale": SliceScale = Px(v); break;
            case "translate": var t = Split(v, ' '); ShiftX = Length(t[0]); ShiftY = t.Count > 1 ? Length(t[1]) : Len.Zero; break;
            case "scale": var c = Split(v, ' '); Scale = new(F(c[0]), F(c[^1])); break;
            case "lean": Lean = MathF.Tan(F(v.AsSpan(0, v.Length - 3)) * MathF.PI / 180); break;       // ours, no browser knows it
            case "rotate": Turn = F(v.AsSpan(0, v.Length - 3)); break;
            case "transform-origin": About = Point(v); break;
            case "transition-property": _what = Split(v, ','); break;
            case "transition-duration": _takes = Split(v, ','); break;
            case "transition-delay": _waits = Split(v, ','); break;
            case "transition-timing-function": _eases = Split(v, ','); break;
            default: throw new FormatException("Not understood in a sheet: " + name);
        }
    }

    void Behind(string v)
    {
        (Picture, Blend) = ("", null);
        if (v == "none") return;
        if (v.StartsWith("resource")) { Picture = v[(v.IndexOf('"') + 1)..v.LastIndexOf('"')]; return; }
        var parts = Split(v[(v.IndexOf('(') + 1)..^1], ',');
        var b = new Blend { Round = v.StartsWith("radial") };
        if (!b.Round)
        {
            b.Way = parts[0] switch { "to right" => new(1, 0), "to left" => new(-1, 0), "to bottom" => new(0, 1), "to top" => new(0, -1), _ => throw new FormatException("Only straight blends: " + v) };
            parts.RemoveAt(0);
        }
        b.Stops = parts.Select((p, i) =>
        {
            var s = Split(p, ' ');
            return (Colours(s[0]), s.Count > 1 ? Length(s[1]) : i == 0 ? new Len(0, Unit.Part) : i == parts.Count - 1 ? new Len(100, Unit.Part) : throw new FormatException("A stop in the middle needs its place: " + v));
        }).ToArray();
        Blend = b;
    }

    /// <summary>After the last line has been read.</summary>
    public void Done()
    {
        if (_what == null || _takes == null) return;
        string At(List<string>? l, int i, string none) => l == null ? none : l[i % l.Count];
        Changes = _what.Select((w, i) => new Change { What = Kind(w), Takes = Seconds(At(_takes, i, "0s")), Waits = Seconds(At(_waits, i, "0s")), Ease = (byte)(At(_eases, i, "ease") switch { "linear" => 1, "ease-in-out" => 2, "ease-out" => 3, "ease-in" => 4, _ => 0 }) }).ToArray();
    }
}
