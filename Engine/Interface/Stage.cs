using System.Numerics;

namespace Sapien.Interface;

/// <summary>One screen: a tree of boxes over the whole window. Those with a higher order lie on top.</summary>
public sealed class Screen : Element
{
    internal bool Old = true;
    internal Flat[] Flats = [];
    internal int FlatCount;
    internal Stage On;
    public readonly int Order;
    bool _shown = true;
    /// <summary>A screen that is not shown costs nothing at all.</summary>
    public bool Shown { get => _shown; set { if (_shown == value) return; _shown = value; On.Turned(); } }

    internal readonly uint Sheets;

    internal Screen(Stage on, int order, uint sheets) : base("screen") { (On, Order, Sheets, Root, Stage) = (on, order, sheets, this, on); }
}

/// <summary>
/// Everything the interface needs, for one window: the sheets, typefaces, pictures and screens. <see cref="Frame"/> works out what changed and
/// leaves the shapes to draw in <see cref="Flats"/>. Screens where nothing changed are not looked at, and a frame takes no memory once screens have been built.
/// </summary>
public sealed class Stage
{
    /// <summary>Screens are laid out for this height; wider windows get more room.</summary>
    public const float High = 1080, Least = 1920;

    internal readonly Sheets Sheets = new();
    internal readonly Fonts Fonts;
    internal readonly List<Motion> Moving = [];
    public readonly Album Pictures;
    readonly Flex _flex = new();
    readonly Painter _painter;
    readonly List<Screen> _screens = [];
    /// <summary>All of them, the lowest first.</summary>
    public IReadOnlyList<Screen> Screens => _screens;
    int _begun;
    bool _turned = true;

    internal float Now;
    /// <summary>The window, in pixels.</summary>
    public Vector2 Pixels { get; private set; }
    /// <summary>The window, in the units screens are laid out in.</summary>
    public Vector2 Size => Pixels / Scale;
    /// <summary>Pixels to a unit.</summary>
    public float Scale { get; private set; } = 1;

    public Flat[] Flats = new Flat[4096];
    public int Count { get; private set; }
    /// <summary>Goes up whenever <see cref="Flats"/> is not what it was.</summary>
    public int Version { get; private set; }

    // what the last frame did, for tests and the bench
    public int Styled { get; private set; }
    public int LaidOut { get; private set; }
    public int Painted { get; private set; }
    public int Letters => Fonts.Letters;
    public int Looks => Sheets.Looks;

    /// <summary>The skin worn over the ordinary one, or "".</summary>
    public string Skin { get; }

    /// <param name="look">The folder Look: sheets, typefaces and pictures. Another folder is another look altogether.</param>
    /// <param name="skin">A folder in it with sheets of its own: Fight.css there is read instead of the ordinary one, Map.more.css after it.</param>
    public Stage(string look, string skin = "")
    {
        if (!Directory.Exists(Path.Combine(look, skin))) throw new DirectoryNotFoundException("There is no skin " + skin);
        Skin = skin;
        Fonts = new(Path.Combine(look, "Fonts"));
        Pictures = new(look);
        _painter = new(this);
        // a later sheet wins over an earlier one: Skin, what all screens share, what is always on the picture, then the rest
        string[] first = ["Skin", "Kit", "Hud"];
        foreach (string name in Directory.GetFiles(look, "*.css").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(n => Array.IndexOf(first, n) is var i and >= 0 ? i : 9).ThenBy(n => n, StringComparer.Ordinal))
        {
            string file = Path.Combine(look, name + ".css"), own = Path.Combine(look, skin, name + ".css"), more = Path.Combine(look, skin, name + ".more.css");
            string text = File.ReadAllText(File.Exists(own) ? own : file);
            if (skin != "" && File.Exists(more)) text += "\n" + File.ReadAllText(more);
            try { Sheets.Read(name, text); }
            catch (Exception e) when (e is FormatException or ArgumentException) { throw new FormatException(name + ".css: " + e.Message, e); }
        }
    }

    /// <summary>A screen of its own, over those with a lower order.</summary><param name="sheets">The sheets it uses besides Skin and Kit.</param>
    public Screen Screen(int order, params ReadOnlySpan<string> sheets)
    {
        var s = new Screen(this, order, Sheets.Bits(sheets));
        int at = _screens.FindIndex(o => o.Order > order);
        _screens.Insert(at < 0 ? _screens.Count : at, s);
        _turned = true;
        return s;
    }

    public void Remove(Screen s) { _screens.Remove(s); _turned = true; }
    internal void Turned() => _turned = true;

    /// <summary>The sheet of letters: its side in pixels, its bytes, and the lines that are new since <see cref="LettersTaken"/>.</summary>
    public (int side, byte[] pixels, int from, int to) LetterSheet => (Fonts.Side, Fonts.Sheet, Fonts.NewFrom, Fonts.NewTo);
    public void LettersTaken() => (Fonts.NewFrom, Fonts.NewTo) = (Fonts.Side, 0);

    public void Frame(float dt, int width, int height)
    {
        Now += dt;
        Styled = LaidOut = Painted = 0;
        var pixels = new Vector2(width, height);
        if (pixels != Pixels)
        {
            Pixels = pixels;
            Scale = MathF.Min(height / High, width / Least);
            foreach (var s in _screens) s.LayoutChanged();
        }
        for (int i = Moving.Count - 1; i >= 0; i--)
            if (!Moving[i].Step(Now)) { Moving[i].Listed = false; Moving[i] = Moving[^1]; Moving.RemoveAt(Moving.Count - 1); }

        bool any = _turned;
        _turned = false;
        foreach (var s in _screens) if (s.Shown) any |= Ready(s);
        if (_begun != Fonts.Begun)
        {
            // the sheet of letters was begun again: what was painted points at letters that are gone
            _begun = Fonts.Begun;
            foreach (var s in _screens) { s.Old = true; if (s.Shown) Ready(s); }
            _begun = Fonts.Begun;
            any = true;
        }
        if (!any) return;
        Version++;
        Count = 0;
        foreach (var s in _screens)
        {
            if (!s.Shown) continue;
            if (Count + s.FlatCount > Flats.Length) Array.Resize(ref Flats, Math.Max(Flats.Length * 2, Count + s.FlatCount));
            Array.Copy(s.Flats, 0, Flats, Count, s.FlatCount);
            Count += s.FlatCount;
        }
    }

    bool Ready(Screen s)
    {
        if (!s.Old) return false;
        if (s.InnerOld) Dress(s, Sheets.Ground, false);
        if (s.LayoutOld) { _flex.Run(s, Size.X, Size.Y); LaidOut++; }
        s.Old = false;
        _painter.Paint(s);
        Painted++;
        return true;
    }

    void Dress(Element e, Look above, bool deep)
    {
        deep |= e.DeepOld;
        if (deep || e.LookOld)
        {
            Styled++;
            var look = Sheets.Of(e, above);
            if (!ReferenceEquals(look, e.Look))
            {
                deep = true;        // what is handed down may have changed
                bool lies = e.Styled && look.Lies(e.Look);
                if (e.Styled && look.Changes.Length > 0 && !e.Look.Gone)
                {
                    Span<Vector4> was = stackalloc Vector4[Motion.Kinds];
                    for (byte k = 0; k < Motion.Kinds; k++) was[k] = Motion.Now(e, k);
                    e.Look = look;
                    for (byte k = 0; k < Motion.Kinds; k++) Motion.Aim(e, k, was[k]);
                }
                else { e.Look = look; e.Motion?.Drop(); }
                if (!lies) e.LayoutChanged();
            }
            e.Styled = true;
        }
        if (deep || e.InnerOld) foreach (var c in e.In) Dress(c, e.Look, deep);
        e.LookOld = e.DeepOld = e.InnerOld = false;
    }
}
