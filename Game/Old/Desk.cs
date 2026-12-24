using System.Numerics;

namespace Rider.Game.Old;

/// <summary>What mouse and keyboard did since the last look. <see cref="At"/> runs from 0,0 top left to 1,1 bottom right.</summary>
public struct Hand
{
    public Vector2 At; public bool Down, Pressed, Released, Right, Erase, Enter; public float Wheel; public string? Typed;
    /// <summary>Two looks in one, for when nobody had time for the first.</summary>
    public readonly Hand With(in Hand later) => new() { At = later.At, Down = later.Down, Pressed = Pressed | later.Pressed, Released = Released | later.Released, Right = Right | later.Right, Erase = Erase | later.Erase, Enter = Enter | later.Enter, Wheel = Wheel + later.Wheel, Typed = Typed + later.Typed };
}

/// <summary>One line of a right-click menu: what is done, to what, in which colour.</summary>
public sealed record Option(string Verb, string What = "", Action? Does = null, int Colour = Tint.Item);

public static class Tint
{
    public const int Orange = 0xFF981F, Yellow = 0xFFFF00, White = 0xFFFFFF, Item = 0xFF9040, Object = 0x00FFFF, Person = 0xFFFF00, Green = 0x00FF00, Red = 0xFF0000, Dark = 0x3E3529, Stone = 0x494034, Black = 0, Grey = 0x9F9F9F, Done = 0x0DC10D, Name = 0x800000, Blue = 0x0000FF;
}

/// <summary>
/// The table everything of RuneScape's interface is painted on. Whoever paints a thing also says in the same breath what a click on it does, so nothing is
/// laid out twice: what is painted last lies on top, for the eye and for the mouse. Left click takes the first option of what lies under it, right click opens
/// the menu with all of them, and the first one is told at the top left, as ever.
/// For whoever sits on a bike without a mouse the same places can be gone through one after the other (<see cref="Walks"/>).
/// </summary>
public sealed class Desk
{
    public readonly Canvas C; public readonly Sprites Art; public readonly Face Small, Plain, Bold, Quill, Large;
    public Hand Hand; public double Time;
    // where the mouse is on the canvas; a halved window (Canvas.Half) is told it in its own measure
    int _x, _y; public int X { get => C.Half ? _x * 2 + 1 : _x; set => _x = C.Half ? value >> 1 : value; } public int Y { get => C.Half ? _y * 2 + 1 : _y; set => _y = C.Half ? value >> 1 : value; }
    /// <summary>A place as the canvas has it.</summary>
    (int X, int Y, int W, int H) Own(int x, int y, int w, int h) { if (C.Half) Canvas.Halve(ref x, ref y, ref w, ref h); return (x, y, w, h); }
    readonly List<Option> _now = []; List<Option>? _menu; int _menuX, _menuY, _menuW; string? _tip; Action? _does;
    (int Id, List<Option> What, int X, int Y)? _armed; int _over = -1; Action<int, int>? _drop; int _held = -1, _pull; string? _pulls;

    public Desk(string folder, int w, int h)
    {
        C = new(w, h); Art = new(folder, "items", "icons", "chess"); Face F(string n) => new(Path.Combine(folder, "fonts", n + ".txt"));
        (Small, Plain, Bold, Quill, Large) = (F("Plain-11"), F("Plain-12"), F("Bold-12"), F("Quill-8"), F("Quill"));
        _stone = Mottled(0x494034, 7, 1); _dark = Mottled(0x3E3529, 5, 2); _paper = Mottled(0xCBB994, 9, 3);
        (_stone1, _dark1, _paper1) = (Mottled(0x2C2822, 3, 1), Mottled(0x120F0C, 2, 2), Mottled(0xFBF2DC, 3, 3));
    }

    // ---- walking through the places without a mouse
    /// <summary>The bars and buttons go through the places of the panel instead of the mouse.</summary>
    public bool Walks; readonly List<(int X, int Y, int W, int H)> _cells = []; Vector2 _walker = new(-1); bool _take; readonly List<(int X, int Y)> _steps = [];
    /// <summary>One place on: -1 and 1 along the row, or up and down.</summary>
    public void Step(int across, int down) => _steps.Add((across, down));
    /// <summary>Steps that no picture has taken yet: on a slow computer several can come between two.</summary>
    public bool Behind => _steps.Count > 0 || _take;
    public void Take() => _take = true;
    public void Forget() { _walker = new(-1); _cells.Clear(); }
    /// <summary>What a press would do now, in words: for trials that look for something by its name.</summary>
    public string Under => _now.Count > 0 ? $"{_now[0].Verb} {_now[0].What}" : "";
    /// <summary>Whoever walks goes on from here.</summary>
    public void Stand(int x, int y) => _walker = C.Half ? new(x >> 1, y >> 1) : new(x, y);
    /// <summary>Whoever starts to walk starts here, at the place painted next.</summary>
    public void Prefer() => _first = _cells.Count; int _first;
    /// <summary>The same for a place that is there already.</summary>
    public void Prefer2(int x, int y, int w, int h) => _first = Math.Max(0, _cells.IndexOf(Own(x, y, w, h)));

    public void Begin(in Hand hand, double time)
    {
        TipSize = 1; (Hand, Time) = (hand, time); C.Whole(); _tip = null; _does = null; _over = -1; _drop = null;
        (X, Y) = ((int)(hand.At.X * C.W), (int)(hand.At.Y * C.H));
        if (Walks)
        {
            if (_cells.Count > 0)
            {
                Vector2 Mid((int X, int Y, int W, int H) c) => new(c.X + c.W / 2, c.Y + c.H / 2);
                int at = _cells.FindIndex(c => _walker.X >= c.X && _walker.X < c.X + c.W && _walker.Y >= c.Y && _walker.Y < c.Y + c.H);
                // nobody walks yet; or the page has moved a little, and the walker goes along with it
                if (at < 0) at = _walker.X < 0 ? Math.Min(_first, _cells.Count - 1) : Enumerable.Range(0, _cells.Count).MinBy(i => Vector2.DistanceSquared(Mid(_cells[i]), _walker));
                foreach (var s in _steps)
                {
                    if (s.X != 0) at = (at + s.X + _cells.Count) % _cells.Count;
                    // up and down go to what lies nearest above or below; how far aside counts only for what isn't above or below at all
                    else { var me = Mid(_cells[at]); int best = -1; float least = float.MaxValue; for (int i = 0; i < _cells.Count; i++) { var d = Mid(_cells[i]) - me; if (d.Y * s.Y <= 3) continue; var (c, on) = (_cells[i], _cells[at]); float gap = MathF.Max(0, MathF.Max(c.X - on.X - on.W, on.X - c.X - c.W)), far = MathF.Abs(d.Y) + gap * 2 + MathF.Abs(d.X) * 0.1f; if (far < least) (best, least) = (i, far); } if (best >= 0) at = best; }
                }
                _walker = Mid(_cells[at]);
            }
            (X, Y) = ((int)_walker.X, (int)_walker.Y); Hand.Pressed = Hand.Released = _take && _cells.Count > 0; Hand.Down = Hand.Right = false;
        }
        // a page that wasn't painted yet has no places: what was pressed waits for them
        if (!Walks || _cells.Count > 0) { _steps.Clear(); _take = false; }
        _first = 0; _cells.Clear(); _now.Clear();
        if (_menu != null)
        {
            // it goes when the mouse goes
            if (X < _menuX - 12 || X > _menuX + _menuW + 12 || Y < _menuY - 12 || Y > _menuY + 22 + _menu.Count * 15 + 12) _menu = null;
            else { (_mx, _my) = (X, Y); X = Y = -1000; Hand.Wheel = 0; }
        }
    }
    int _mx, _my;

    public bool Over(int x, int y, int w, int h) => X >= x && Y >= y && X < x + w && Y < y + h;
    /// <summary>Something solid: what lies under it can't be reached here.</summary>
    public bool Cover(int x, int y, int w, int h) { if (!Over(x, y, w, h)) return false; _now.Clear(); _over = -1; _solid = true; return true; }
    bool _solid;
    /// <summary>What is painted now is for the mouse alone: nobody walks through a map.</summary>
    public bool Aside;
    /// <summary>A window is open, and only its places are walked through.</summary>
    public void Only() => _cells.Clear();

    /// <summary>A place that can be clicked. True while the mouse is on it.</summary>
    public bool Place(int x, int y, int w, int h, params ReadOnlySpan<Option> options)
    {
        if (options.Length > 0 && !Aside) _cells.Add(Own(x, y, w, h));
        if (Aside && Walks || !Over(x, y, w, h)) return false;
        _now.Clear(); foreach (var o in options) _now.Add(o); return true;
    }
    public bool Place(int x, int y, int w, int h, string verb, string what, Action does, int colour = Tint.Item) => Place(x, y, w, h, new Option(verb, what, does, colour));
    /// <summary>The same for something that can be carried to another place: it acts when the button is let go.</summary>
    public bool Carry(int id, int x, int y, int w, int h, Action<int, int> drop, params ReadOnlySpan<Option> options)
    {
        _drop = drop; if (Walks && options.Length > 0) _cells.Add(Own(x, y, w, h)); if (!Over(x, y, w, h)) return false;
        _over = id; _now.Clear(); foreach (var o in options) _now.Add(o);
        if (Hand.Pressed && options.Length > 0) { _armed = (id, [.. _now], X, Y); }
        return true;
    }
    /// <summary>How far what is carried is from where it was, or nothing when it isn't.</summary>
    public (int X, int Y)? Carried(int id) => _armed is { } a && a.Id == id && Hand.Down && Math.Abs(X - a.X) + Math.Abs(Y - a.Y) > 5 ? (X - a.X, Y - a.Y) : null;
    public void Also(Option o) => _now.Add(o);
    /// <summary>What a click does is told so far from the corner: something else lies there.</summary>
    public int Inset;
    public void Tip(string text) => _tip = text;
    /// <summary>In which size the yellow notes are written: windows with doubled words want 2.</summary>
    public int TipSize = 1;

    /// <summary>Paints what lies over everything and does what was clicked. True when the mouse was on something of ours.</summary>
    public void End()
    {
        bool solid = _solid; _solid = false; string? tip = _tip;
        if (_menu is { } m)
        {
            solid = true; int row = _my >= _menuY + 19 ? (_my - _menuY - 19) / 15 : -1; if (_mx < _menuX || _mx >= _menuX + _menuW) row = -1;
            C.Fill(_menuX, _menuY, _menuW, 22 + m.Count * 15, 0x5D5447); C.Fill(_menuX + 1, _menuY + 1, _menuW - 2, 16, 0); C.Edge(_menuX + 1, _menuY + 18, _menuW - 2, 3 + m.Count * 15, 0);
            Text(Bold, "Choose Option", _menuX + 3, _menuY + 3, 0x5D5447, false);
            for (int i = 0; i < m.Count; i++) Told(m[i], _menuX + 3, _menuY + 20 + i * 15, i == row ? Tint.Yellow : Tint.White);
            if (Hand.Pressed || Hand.Right) { if (row >= 0 && row < m.Count) _does = m[row].Does; _menu = null; }
        }
        else
        {
            if (_now.Count > 0)
            {
                if (!Walks) { Told(_now[0], 4 + Inset, 4, Tint.White); if (_now.Count > 1) { int w = Wide(_now[0]); Text(Bold, $" / {_now.Count - 1} more option{(_now.Count > 2 ? "s" : "")}", 4 + Inset + w, 4, Tint.White); } }
                if (Hand.Pressed && _armed == null) _does = _now[0].Does;
            }
            if (Hand.Right && _now.Count > 0)
            {
                _menu = [.. _now, new("Cancel")]; _menuW = Math.Max(Bold.Wide("Choose Option"), _menu.Max(Wide)) + 8; _menuX = Math.Clamp(X - _menuW / 2, 0, C.W - _menuW); _menuY = Math.Clamp(Y, 0, C.H - 22 - _menu.Count * 15);
            }
            else if (tip != null) Paper(tip);
            if (Walks && _cells.Find(c => Over(c.X, c.Y, c.W, c.H)) is { W: > 0 } cell) { int glow = (int)(Time * 3) % 2 == 0 ? 0xFFFF00 : 0xFFC020; C.Edge(cell.X - 1, cell.Y - 1, cell.W + 2, cell.H + 2, glow); C.Edge(cell.X, cell.Y, cell.W, cell.H, 0, 150); }
        }
        if (_armed is { } a && !Hand.Down) { if (Math.Abs(X - a.X) + Math.Abs(Y - a.Y) <= 5) _does ??= a.What[0].Does; else if (_over >= 0 && _over != a.Id) _drop?.Invoke(a.Id, _over); _armed = null; }
        if (!Hand.Down) (_held, _pulls) = (-1, null);
        Clicked = _does != null; Solid = solid; _does?.Invoke();
    }
    public bool Clicked { get; private set; } public bool Solid { get; private set; } public bool MenuOpen => _menu != null;
    public void Dismiss() => _menu = null;
    int Wide(Option o) => Bold.Wide(o.Verb) + (o.What.Length > 0 ? Bold.Wide(" " + o.What) : 0);
    void Told(Option o, int x, int y, int ink) { Text(Bold, o.Verb, x, y, ink); if (o.What.Length > 0) Text(Bold, " " + o.What, x + Bold.Wide(o.Verb), y, o.Colour); }
    void Paper(string text)
    {
        var lines = text.Split('\n'); int s = TipSize, w = lines.Max(l => Plain.Wide(l)) * s + 7, h = lines.Length * 13 * s + 6, x = Math.Clamp(X - 5, 2, C.W - w - 2), y = Y + 20; if (y + h > C.H - 2) y = Y - h - 6; if (Walks) y = Math.Max(2, Y - h - 20);
        C.Fill(x, y, w, h, 0xFFFFA0); C.Edge(x, y, w, h, 0); for (int i = 0; i < lines.Length; i++) Text(Plain, lines[i], x + 4, y + 2 + i * 13 * s, 0, false, s);
    }

    // ---- words

    /// <summary>In a halved window the letters are the usual ones; the tall heading that stood there in its plain size gives way to the bold ones.</summary>
    Face Fit(Face f, ref int big) { if (!C.Half) return f; if (f == Large && big == 1) f = Bold; big = Math.Max(1, big / 2) * 2; return f; }
    public void Text(Face f, string s, int x, int y, int colour, bool shadow = true, int big = 1) => Fit(f, ref big).Draw(C, s, x, y, colour, shadow, big);
    public void Middle(Face f, string s, int x, int y, int w, int colour, bool shadow = true, int big = 1) { f = Fit(f, ref big); f.Draw(C, s, x + (w - f.Wide(s) * big) / 2, y, colour, shadow, big); }
    public void Right(Face f, string s, int x, int y, int colour, bool shadow = true, int big = 1) { f = Fit(f, ref big); f.Draw(C, s, x - f.Wide(s) * big, y, colour, shadow, big); }
    /// <summary>Words broken into lines; how high they are.</summary>
    public int Wrapped(Face f, string s, int x, int y, int w, int colour, bool shadow = true, bool middle = false, int line = 13) { var all = f.Break(s, w); for (int i = 0; i < all.Count; i++) if (middle) Middle(f, all[i], x, y + i * line, w, colour, shadow); else Text(f, all[i], x, y + i * line, colour, shadow); return all.Count * line; }

    // ---- stone, paper and what is made of them

    const int Tile = Canvas.Tile; readonly uint[] _stone, _dark, _paper, _stone1, _dark1, _paper1;
    /// <summary>A colour with the uneven grain of old stone, repeating without a seam.</summary>
    static uint[] Mottled(int colour, int much, uint seed)
    {
        var tile = new uint[Tile * Tile]; float Rough(int x, int y) { uint h = (uint)((x & 127) * 374761393 + (y & 127) * 668265263) ^ seed * 2654435761; h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 1023) / 511.5f - 1; }
        float Soft(int x, int y, int step) { int n = Tile / step, i = x / step, j = y / step; float u = x % step / (float)step, v = y % step / (float)step; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); float R(int a, int b) => Rough(a % n * step + step, b % n * step + 7 * step); return (R(i, j) * (1 - u) + R(i + 1, j) * u) * (1 - v) + (R(i, j + 1) * (1 - u) + R(i + 1, j + 1) * u) * v; }
        for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++)
        {
            int d = (int)MathF.Round((Rough(x, y) * 0.45f + Soft(x, y, 4) * 0.7f + Soft(x, y, 16) * 0.8f) * much / 2) * 2 ; int C1(int c) => Math.Clamp(c + d, 0, 255);
            tile[y * Tile + x] = Canvas.Ink(C1(colour >> 16) << 16 | C1(colour >> 8 & 255) << 8 | C1(colour & 255));
        }
        return tile;
    }
    public void Stone(int x, int y, int w, int h) { (x, y, w, h) = Own(x, y, w, h); C.Tiled(Eyes.Contrast ? _stone1 : _stone, x, y, w, h); }
    public void Dark(int x, int y, int w, int h) { (x, y, w, h) = Own(x, y, w, h); C.Tiled(Eyes.Contrast ? _dark1 : _dark, x, y, w, h); }
    public void PaperGround(int x, int y, int w, int h)
    {
        C.Tiled(Eyes.Contrast ? _paper1 : _paper, x, y, w, h);
        for (int i = 0; i < 6; i++) C.Edge(x + i, y + i, w - 2 * i, h - 2 * i, 0x5E4A2C, 90 - i * 15);
    }
    /// <summary>Raised stone: light above and to the left, dark below.</summary>
    public void Raised(int x, int y, int w, int h, bool lit = false)
    {
        bool half = C.Half; if (half) { Canvas.Halve(ref x, ref y, ref w, ref h); C.Half = false; } Stone(x, y, w, h); if (lit) C.Fill(x + 1, y + 1, w - 2, h - 2, 0x7A6A54, 90);
        C.Edge(x, y, w, h, 0x0E0E0C); C.Fill(x + 1, y + 1, w - 2, 1, 0x7D705C); C.Fill(x + 1, y + 1, 1, h - 2, 0x6E6250); C.Fill(x + 1, y + h - 2, w - 2, 1, 0x2E281F); C.Fill(x + w - 2, y + 1, 1, h - 2, 0x2E281F); C.Half = half;
    }
    public void Sunk(int x, int y, int w, int h) { bool half = C.Half; if (half) { Canvas.Halve(ref x, ref y, ref w, ref h); C.Half = false; } Dark(x, y, w, h); C.Edge(x, y, w, h, 0x0E0E0C); C.Fill(x + 1, y + 1, w - 2, 1, 0x2A241B); C.Fill(x + 1, y + 1, 1, h - 2, 0x2A241B); C.Fill(x + 1, y + h - 2, w - 2, 1, 0x5A4F40); C.Fill(x + w - 2, y + 1, 1, h - 2, 0x5A4F40); C.Half = half; }
    /// <summary>A frame of dressed stone as round every panel, <paramref name="thick"/> wide, with something dark inside.</summary>
    public void Framed(int x, int y, int w, int h, int thick = 7, bool inside = true)
    {
        if (C.Half) { Canvas.Halve(ref x, ref y, ref w, ref h); C.Half = false; Framed(x, y, w, h, thick, inside); C.Half = true; return; }
        Stone(x, y, w, thick); Stone(x, y + h - thick, w, thick); Stone(x, y + thick, thick, h - 2 * thick); Stone(x + w - thick, y + thick, thick, h - 2 * thick);
        if (inside) Dark(x + thick, y + thick, w - 2 * thick, h - 2 * thick);
        C.Edge(x, y, w, h, 0x0E0E0C); C.Fill(x + 1, y + 1, w - 2, 1, 0x7D705C); C.Fill(x + 1, y + 1, 1, h - 2, 0x6E6250); C.Fill(x + 1, y + h - 2, w - 2, 1, 0x2E281F); C.Fill(x + w - 2, y + 1, 1, h - 2, 0x2E281F);
        C.Edge(x + thick - 2, y + thick - 2, w - 2 * thick + 4, h - 2 * thick + 4, 0x2E281F); C.Fill(x + thick - 1, y + h - thick + 1, w - 2 * thick + 3, 1, 0x6E6250); C.Fill(x + w - thick + 1, y + thick - 1, 1, h - 2 * thick + 3, 0x6E6250); C.Edge(x + thick - 1, y + thick - 1, w - 2 * thick + 2, h - 2 * thick + 2, 0x0E0E0C);
        if (thick < 6) return;
        // a rivet of lighter stone on each corner
        foreach (var (cx, cy) in stackalloc (int, int)[] { (x, y), (x + w - thick - 3, y), (x, y + h - thick - 3), (x + w - thick - 3, y + h - thick - 3) })
        { int s = thick + 3; Stone(cx, cy, s, s); C.Fill(cx, cy, s, s, 0x6E6250, 70); C.Edge(cx, cy, s, s, 0x0E0E0C); C.Fill(cx + 1, cy + 1, s - 2, 1, 0x8F826C); C.Fill(cx + 1, cy + 1, 1, s - 2, 0x8F826C); C.Fill(cx + 1, cy + s - 2, s - 2, 1, 0x2E281F); C.Fill(cx + s - 2, cy + 1, 1, s - 2, 0x2E281F); C.Fill(cx + s / 2 - 1, cy + s / 2 - 1, 2, 2, 0x2E281F); C.Dot(cx + s / 2 - 1, cy + s / 2 - 1, 0xA39781); }
    }
    /// <summary>A window with its name on top and a cross to shut it, or without one.</summary>
    public void Window(int x, int y, int w, int h, string name, Action? shut)
    {
        Only(); Cover(x, y, w, h); Framed(x, y, w, h); Rule(x + 6, y + 27, w - 12); Middle(Bold, name, x, y + 11, w, Tint.Orange);
        if (shut != null) { bool on = Place(x + w - 29, y + 7, 21, 21, new Option("Close", "", shut)); C.Mid(Art[on ? "close_lit" : "close"], x + w - 29, y + 7, 21, 21); }
    }
    /// <summary>A line of stone across a panel.</summary>
    public void Rule(int x, int y, int w) { if (C.Half) { C.Half = false; Rule(x >> 1, y >> 1, w >> 1); C.Half = true; return; } Stone(x, y, w, 5); C.Fill(x, y, w, 1, 0x0E0E0C); C.Fill(x, y + 1, w, 1, 0x7D705C); C.Fill(x, y + 3, w, 1, 0x2E281F); C.Fill(x, y + 4, w, 1, 0x0E0E0C); }
    public bool Button(int x, int y, int w, int h, string text, bool chosen, string verb, string what, Action does, Face? face = null, bool may = true)
    {
        bool on = may ? Place(x, y, w, h, verb, what, does) : Over(x, y, w, h); Raised(x, y, w, h, on && may); if (chosen) C.Fill(x + 2, y + 2, w - 4, h - 4, 0x8A1E10, 150);
        Middle(face ?? Plain, text, x, y + (h - 12) / 2 - 1, w, !may ? Tint.Grey : on ? Tint.White : Tint.Orange); return on;
    }
    /// <summary>The thin brown line with a light one under it that parts things inside a panel.</summary>
    public void Thin(int x, int y, int w) { if (C.Half) { C.Half = false; Thin(x >> 1, y >> 1, w >> 1); C.Half = true; return; } C.Fill(x, y, w, 1, 0x2E2B23); C.Fill(x, y + 1, w, 1, 0x5A5245); }
    public void Bar(int x, int y, int w, int h, float part, int full, int empty) { bool half = C.Half; if (half) { Canvas.Halve(ref x, ref y, ref w, ref h); C.Half = false; } C.Fill(x, y, w, h, 0); C.Fill(x + 1, y + 1, w - 2, h - 2, empty); int n = (int)MathF.Round((w - 2) * Math.Clamp(part, 0, 1)); C.Fill(x + 1, y + 1, n, h - 2, full); C.Fill(x + 1, y + 1, n, 1, Tint.White, 60); C.Half = half; }

    /// <summary>A list that is longer than its window: the bar at its right, and how far it is scrolled. Clip to the window yourself.</summary>
    public int Scroll(string name, ref int at, int x, int y, int w, int h, int high)
    {
        int most = Math.Max(0, high - h), bx = x + w - 16; if (Over(x, y, w, h) && Hand.Wheel != 0) at -= (int)(Hand.Wheel * 40);
        int track = h - 32, thumb = high <= h ? track : Math.Max(10, track * h / high);
        if (_pulls == null && Hand.Pressed && Over(bx, y, 16, h)) { _pulls = name; _pull = Y >= Pos(at) && Y < Pos(at) + thumb ? Y - Pos(at) : thumb / 2; }
        int Pos(int v) => y + 16 + (most == 0 ? 0 : (track - thumb) * v / most);
        if (Over(bx, y, 16, 16) && Hand.Down) { at -= 4; _pulls = "-"; } else if (Over(bx, y + h - 16, 16, 16) && Hand.Down) { at += 4; _pulls = "-"; }
        else if (_pulls == name && Hand.Down && track > thumb) at = (Y - _pull - y - 16) * most / (track - thumb);
        // whoever walks through the list without a mouse pulls it along
        if (Walks && Over(x, y - 14, w, 28)) at -= 14; if (Walks && Over(x, y + h - 14, w, 28)) at += 14;
        at = Math.Clamp(at, 0, most); int ty = Pos(at);
        C.Fill(bx, y + 16, 16, track, 0x23201B); C.Mid(Art["scroll_up"], bx, y, 16, 16); C.Mid(Art["scroll_down"], bx, y + h - 16, 16, 16);
        C.Fill(bx, ty, 16, thumb, 0x4D4233); C.Fill(bx, ty, 1, thumb, 0x766654); C.Fill(bx + 1, ty, 1, thumb - 1, 0x766654); C.Fill(bx, ty, 16, 1, 0x766654); C.Fill(bx, ty + 1, 15, 1, 0x766654); C.Fill(bx + 15, ty, 1, thumb, 0x332D25); C.Fill(bx + 14, ty + 1, 1, thumb - 1, 0x332D25); C.Fill(bx, ty + thumb - 1, 16, 1, 0x332D25); C.Fill(bx + 1, ty + thumb - 2, 15, 1, 0x332D25);
        return at;
    }
    /// <summary>A place in a list that may be scrolled out of sight.</summary>
    public bool Row(int x, int y, int w, int h, int top, int bottom, params ReadOnlySpan<Option> options)
    {
        int a = Math.Max(y, top), b = Math.Min(y + h, bottom); return b > a && Place(x, a, w, b - a, options);
    }

    // ---- things

    /// <summary>A pile as RuneScape writes it: 1 to 99,999 plain yellow, thousands white, millions green.</summary>
    public static (string Text, int Colour) Pile(int n) => n < 100_000 ? (n.ToString(), Tint.Yellow) : n < 10_000_000 ? (n / 1000 + "K", Tint.White) : (n / 1_000_000 + "M", 0x00FF80);
    public Sprite? Coins(int n) => Art["coins_" + (n >= 10000 ? 10000 : n >= 1000 ? 1000 : n >= 250 ? 250 : n >= 100 ? 100 : n >= 25 ? 25 : Math.Clamp(n, 1, 5))];
    /// <summary>A thing with its number, 36 by 32.</summary>
    public void Thing(string id, int n, int x, int y, bool pile = false, int cover = 255, int shade = 255)
    {
        C.Show(id == "coins" ? Coins(n) : Art[id], x, y, cover, shade); if (n == 1 && !pile) return; var (t, c) = Pile(n); Text(Small, t, x, y, c);
    }
}
