using System.Numerics;

namespace Rider.Game.Old;

/// <summary>A small picture out of a sheet: a corner in it and a size. Null-like when it has no width.</summary>
public sealed class Sprite(uint[] pixels, int wide, int left, int top, int w, int h)
{
    public readonly uint[] Pixels = pixels; public readonly int Wide = wide, Left = left, Top = top, W = w, H = h;
    public uint this[int x, int y] => Pixels[(Top + y) * Wide + Left + x];
}

/// <summary>A typeface of RuneScape's, letter by letter as pixels (Content/look/osrs/fonts: made from github.com/RuneStar/fonts, CC0).</summary>
public sealed class Face
{
    readonly record struct Letter(int Moves, int Left, int Top, int W, int H, bool[] Dots);
    readonly Letter[] _letters = new Letter[256];
    /// <summary>From the top of a line down to where letters stand.</summary>
    public readonly int Up;

    public Face(string file)
    {
        string[] lines = File.ReadAllLines(file); Up = int.Parse(lines[0].Split(' ')[0]);
        foreach (string line in lines.Skip(1))
        {
            string[] p = line.Split(' '); int[] n = [.. p.Take(6).Select(int.Parse)]; if (n[0] > 255) continue;
            // a one stands before the dots, so that leading zeros stay
            string bits = string.Concat(p[6].Select(c => Convert.ToString(Convert.ToInt32(c.ToString(), 16), 2).PadLeft(4, '0'))); int from = bits.IndexOf('1') + 1;
            _letters[n[0]] = new(n[1], n[2], n[3], n[4], n[5], [.. bits[from..].Select(b => b == '1')]);
        }
    }
    static char Plain(char c) => c switch { '’' or '‘' => '\'', '“' or '”' => '"', '–' or '—' => '-', '…' => '.', > (char)255 => '?', _ => c };
    ref readonly Letter Of(char c) => ref _letters[Plain(c)];

    public int Wide(ReadOnlySpan<char> s) { int w = 0; for (int i = 0; i < s.Length; i++) { if (Mark(s, i) is > 0 and var skip) { i += skip - 1; continue; } w += Of(s[i]).Moves; } return w; }
    /// <summary>The length of a colour mark that begins here, &lt;rrggbb&gt; or &lt;/&gt;, or 0.</summary>
    static int Mark(ReadOnlySpan<char> s, int i) => s[i] != '<' ? 0 : i + 2 < s.Length && s[i + 1] == '/' && s[i + 2] == '>' ? 3 : i + 7 < s.Length && s[i + 7] == '>' ? 8 : 0;

    public void Draw(Canvas on, ReadOnlySpan<char> s, int x, int y, int colour, bool shadow, int big = 1)
    {
        if (on.Half) { on.Half = false; Draw(on, s, x >> 1, y >> 1, colour, shadow, Math.Max(1, big / 2)); on.Half = true; return; }
        if (Canvas.Heard is { } heard) heard(s.ToString(), x, y);
        colour = Eyes.Letter(colour, shadow); if (shadow && Eyes.Contrast) { Rim(on, s, x, y, big); Letters(on, s, x, y, colour, false, true, big); } else Letters(on, s, x, y, colour, shadow, shadow, big);
    }
    /// <summary>Black all round the letters, before any of them is painted.</summary>
    void Rim(Canvas on, ReadOnlySpan<char> s, int x, int y, int big)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (Mark(s, i) is > 0 and var skip) { i += skip - 1; continue; } ref readonly var l = ref Of(s[i]);
            if (l.Dots != null) for (int v = 0; v < l.H; v++) for (int u = 0; u < l.W; u++) if (l.Dots[v * l.W + u]) on.Fill(x + (l.Left + u) * big - 1, y + (l.Top + v) * big - 1, big + 2, big + 2, 0);
            x += l.Moves * big;
        }
    }
    /// <param name="lit">The letters stand on something dark.</param>
    void Letters(Canvas on, ReadOnlySpan<char> s, int x, int y, int colour, bool shadow, bool lit, int big)
    {
        int ink = colour;
        for (int i = 0; i < s.Length; i++)
        {
            if (Mark(s, i) is > 0 and var skip) { ink = skip == 3 ? colour : Eyes.Letter(Convert.ToInt32(s.Slice(i + 1, 6).ToString(), 16), lit); i += skip - 1; continue; }
            ref readonly var l = ref Of(s[i]);
            if (l.Dots != null)
                for (int pass = shadow ? 0 : 1; pass < 2; pass++)
                    for (int v = 0; v < l.H; v++) for (int u = 0; u < l.W; u++)
                        if (l.Dots[v * l.W + u]) { int px = x + (l.Left + u) * big, py = y + (l.Top + v) * big, d = pass == 0 ? 1 : 0; on.Square(px + d * big, py + d * big, big, pass == 0 ? 0 : ink); }
            x += l.Moves * big;
        }
    }

    /// <summary>Broken into lines no wider than this.</summary>
    public List<string> Break(string text, int wide)
    {
        List<string> lines = [];
        foreach (string part in text.Split('\n'))
        {
            string line = "", open = "";
            foreach (string word in part.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Wide(longer) > wide) { lines.Add(line); line = open + word; } else line = longer;
                int at = word.LastIndexOf('<'); if (at >= 0 && Mark(word, at) is var m and > 0) open = m == 3 ? "" : word.Substring(at, 8);
            }
            lines.Add(line);
        }
        return lines;
    }
}

/// <summary>The sheets of small pictures: NAME.png with NAME.txt beside it, a line for every one with its name, left, top, width and height.</summary>
public sealed class Sprites
{
    readonly Dictionary<string, Sprite> _all = [];
    public Sprites(string folder, params string[] sheets) { foreach (string s in sheets) Read(Path.Combine(folder, s)); }
    void Read(string sheet)
    {
        var (pixels, w, _) = Picture(sheet + ".png");
        foreach (string line in File.ReadLines(sheet + ".txt")) { string[] p = line.Split(' '); if (p.Length == 5) _all[p[0]] = new(pixels, w, int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]), int.Parse(p[4])); }
    }
    public static (uint[] Pixels, int W, int H) Picture(string file)
    {
        var got = StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha); var to = new uint[got.Width * got.Height];
        for (int i = 0; i < to.Length; i++) { uint a = got.Data[i * 4 + 3]; to[i] = a == 0 ? 0 : got.Data[i * 4] * a / 255 | got.Data[i * 4 + 1] * a / 255 << 8 | got.Data[i * 4 + 2] * a / 255 << 16 | a << 24; }
        return (to, got.Width, got.Height);
    }
    public static Sprite Whole(string file) { var (p, w, h) = Picture(file); return new(p, w, 0, 0, w, h); }
    public Sprite? this[string name] { get { var s = _all.GetValueOrDefault(name); return s != null && Eyes.Sight != Sight.Usual && name.StartsWith("dot_") ? Seen(name, s) : s; } }
    // the dots of the map say with their colour alone who somebody is
    readonly Dictionary<string, Sprite> _seen = []; int _changes = -1;
    Sprite Seen(string name, Sprite s)
    {
        if (_changes != Eyes.Changes) { _seen.Clear(); _changes = Eyes.Changes; } if (_seen.TryGetValue(name, out var to)) return to; var all = new uint[s.W * s.H];
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++) { uint p = s[x, y]; all[y * s.W + x] = p >> 24 < 255 ? p : Canvas.Ink(Eyes.See((int)((p & 255) << 16 | p & 0xFF00 | p >> 16 & 255))); }
        return _seen[name] = new(all, s.W, 0, 0, s.W, s.H);
    }
}

/// <summary>
/// The flat picture over the game, painted pixel by pixel in RuneScape's own size and shown twice as large or more. Colours are 0xRRGGBB; what it holds is
/// already multiplied by how much it covers. Whoever paints last lies on top.
/// </summary>
public sealed class Canvas(int w, int h)
{
    /// <summary>Told every text that is painted and where, for whoever plays by script (<see cref="Driven"/>).</summary>
    public static Action<string, int, int>? Heard;
    public readonly int W = w, H = h; public uint[] Pixels { get; private set; } = new uint[w * h]; uint[] _next = new uint[w * h];
    int _x0, _y0, _x1 = w, _y1 = h;
    /// <summary>
    /// Windows that can be read from the saddle are laid out for letters of twice the size. With this they are painted for a desk: every place counts half, letters are as large as
    /// everywhere else, lines stay one pixel wide and pictures keep their size as long as their box holds them. So one layout serves both.
    /// </summary>
    public bool Half;
    /// <summary>A box of a halved window as it lies on the canvas: what touched still touches, and nothing vanishes.</summary>
    public static void Halve(ref int x, ref int y, ref int w, ref int h) { int r = x + w >> 1, b = y + h >> 1; x >>= 1; y >>= 1; w = w <= 0 ? 0 : Math.Max(1, r - x); h = h <= 0 ? 0 : Math.Max(1, b - y); }

    /// <summary>What was painted is given away, and an empty one takes its place at once. Whoever got it hands it back empty with <see cref="Back"/> before the next is given away.</summary>
    public uint[] Give() { var all = Pixels; (Pixels, _next) = (_next, all); return all; }
    /// <summary>The one given away, for painting on again.</summary>
    public static void Back(uint[] all) => Array.Clear(all);
    /// <summary>Part of a row, for whoever has a colour for every pixel of it. It must lie on the canvas.</summary>
    public Span<uint> Row(int x, int y, int w) => Pixels.AsSpan(y * W + x, w);
    public void Clip(int x, int y, int w, int h) { if (Half) Halve(ref x, ref y, ref w, ref h); (_x0, _y0, _x1, _y1) = (Math.Max(0, x), Math.Max(0, y), Math.Min(W, x + w), Math.Min(H, y + h)); }
    public void Whole() => (_x0, _y0, _x1, _y1) = (0, 0, W, H);

    public static uint Ink(int c) => 0xFF000000 | (uint)(c & 255) << 16 | (uint)(c & 0xFF00) | (uint)(c >> 16 & 255);
    public void Dot(int x, int y, int colour) { if (Half) { x >>= 1; y >>= 1; } if (x >= _x0 && x < _x1 && y >= _y0 && y < _y1) Pixels[y * W + x] = Ink(Eyes.See(colour)); }
    /// <summary>A part of a letter, in exactly this colour.</summary>
    public void Square(int x, int y, int side, int colour) { if (Half) { int to = (x + side) >> 1; x >>= 1; y >>= 1; side = to - x; } uint ink = Ink(colour); for (int v = Math.Max(y, _y0); v < Math.Min(y + side, _y1); v++) for (int u = Math.Max(x, _x0); u < Math.Min(x + side, _x1); u++) Pixels[v * W + u] = ink; }
    static uint Over(uint under, uint ink, int cover)
    {
        uint left = (uint)(255 - cover), c = (uint)cover;
        return ((ink & 255) * c + (under & 255) * left) / 255 | ((ink >> 8 & 255) * c + (under >> 8 & 255) * left) / 255 << 8 | ((ink >> 16 & 255) * c + (under >> 16 & 255) * left) / 255 << 16 | (255 * c + (under >> 24) * left) / 255 << 24;
    }
    public void Blend(int x, int y, int colour, int cover) { if (Half) { if (((x | y) & 1) != 0) return; x >>= 1; y >>= 1; } if (x >= _x0 && x < _x1 && y >= _y0 && y < _y1) { ref uint p = ref Pixels[y * W + x]; p = Over(p, Ink(Eyes.See(colour)), cover); } }

    public void Fill(int x, int y, int w, int h, int colour, int cover = 255)
    {
        // of two see-through columns that fall together only one is painted, or a picture made of columns would come out darker
        if (Half) { if (w == 1 && cover < 255 && (x & 1) != 0) return; Halve(ref x, ref y, ref w, ref h); }
        int a = Math.Max(x, _x0), b = Math.Min(x + w, _x1), c = Math.Max(y, _y0), d = Math.Min(y + h, _y1); if (a >= b) return; Eyes.Shut(ref colour, ref cover); uint ink = Ink(Eyes.See(colour));
        for (int v = c; v < d; v++)
        {
            var row = Pixels.AsSpan(v * W + a, b - a);
            if (cover >= 255) { row.Fill(ink); continue; }
            // what lies under it is mostly the same for many pixels in a row
            uint was = row[0], mixed = Over(was, ink, cover);
            for (int i = 0; i < row.Length; i++) { if (row[i] != was) mixed = Over(was = row[i], ink, cover); row[i] = mixed; }
        }
    }
    public const int Tile = 128;
    /// <summary>Filled with a square of <see cref="Tile"/> pixels a side that repeats and lies still, wherever the filled part is.</summary>
    public void Tiled(uint[] tile, int x, int y, int w, int h)
    {
        int a = Math.Max(x, _x0), b = Math.Min(x + w, _x1), c = Math.Max(y, _y0), d = Math.Min(y + h, _y1);
        for (int v = c; v < d; v++) for (int u = a; u < b;)
        {
            int from = u & Tile - 1, many = Math.Min(b - u, Tile - from); tile.AsSpan((v & Tile - 1) * Tile + from, many).CopyTo(Pixels.AsSpan(v * W + u, many)); u += many;
        }
    }
    public void Edge(int x, int y, int w, int h, int colour, int cover = 255) { bool half = Half; if (half) { Halve(ref x, ref y, ref w, ref h); Half = false; } Fill(x, y, w, 1, colour, cover); Fill(x, y + h - 1, w, 1, colour, cover); Fill(x, y + 1, 1, h - 2, colour, cover); Fill(x + w - 1, y + 1, 1, h - 2, colour, cover); Half = half; }
    /// <summary>Dark below, as behind the lines of a chat over the world.</summary>
    public void Fade(int x, int y, int w, int h, int colour, int from, int to) { bool half = Half; if (half) { Halve(ref x, ref y, ref w, ref h); Half = false; } for (int v = 0; v < h; v++) Fill(x, y + v, w, 1, colour, from + (to - from) * v / Math.Max(1, h - 1)); Half = half; }

    /// <param name="shade">Of 255: darker than it is, for what is shut or missing.</param><param name="cover">Of 255: how much of it shows.</param>
    public void Show(Sprite? s, int x, int y, int cover = 255, int shade = 255)
    {
        if (s == null) return; if (Half) { x >>= 1; y >>= 1; } int a = Math.Max(0, _x0 - x), n = Math.Min(s.W, _x1 - x) - a; if (n <= 0) return;
        for (int v = Math.Max(0, _y0 - y); v < s.H && y + v < _y1; v++)
        {
            var from = s.Pixels.AsSpan((s.Top + v) * s.Wide + s.Left + a, n); var onto = Pixels.AsSpan((y + v) * W + x + a, n);
            for (int u = 0; u < from.Length; u++)
            {
                uint p = from[u]; if (p >> 24 == 0) continue;
                if (shade < 255) p = p & 0xFF000000 | (p & 255) * (uint)shade / 255 | (p >> 8 & 255) * (uint)shade / 255 << 8 | (p >> 16 & 255) * (uint)shade / 255 << 16;
                onto[u] = cover >= 255 && p >> 24 == 255 ? p : Over(onto[u], p, (int)(p >> 24) * cover / 255);
            }
        }
    }
    /// <summary>In the middle of a box.</summary>
    public void Mid(Sprite? s, int x, int y, int w, int h, int cover = 255, int shade = 255)
    {
        if (s == null) return; bool half = Half; if (half) { Halve(ref x, ref y, ref w, ref h); Half = false; if (s.W > w + 4 || s.H > h + 4) s = Smaller(s); }
        Show(s, x + (w - s.W) / 2, y + (h - s.H) / 2, cover, shade); Half = half;
    }
    static readonly Dictionary<Sprite, Sprite> s_smaller = [];
    /// <summary>The same picture half as wide and high, for a box that is too small for it.</summary>
    static Sprite Smaller(Sprite s)
    {
        if (s_smaller.TryGetValue(s, out var had)) return had; int w = (s.W + 1) / 2, h = (s.H + 1) / 2; var all = new uint[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            uint a = 0, b = 0, c = 0, d = 0; for (int k = 0; k < 4; k++) { int u = x * 2 + (k & 1), v = y * 2 + (k >> 1); if (u >= s.W || v >= s.H) continue; uint p = s[u, v]; a += p & 255; b += p >> 8 & 255; c += p >> 16 & 255; d += p >> 24; }
            all[y * w + x] = a / 4 | b / 4 << 8 | c / 4 << 16 | d / 4 << 24;
        }
        return s_smaller[s] = new(all, w, 0, 0, w, h);
    }

    /// <summary>A picture turned about a point of its own, in a round window: the map and the compass.</summary>
    /// <param name="cu">The point of the picture that lies in the middle.</param><param name="sin">Of the turn, clockwise.</param><param name="step">Pixels of the picture for one here.</param>
    public void Turned(Sprite s, int mx, int my, int radius, float cu, float cv, float sin, float cos, float step, int outside = -1)
    {
        if (Half) { mx >>= 1; my >>= 1; radius /= 2; step *= 2; }
        for (int y = -radius; y <= radius; y++)
        {
            int half = (int)MathF.Sqrt(radius * radius + radius * 0.6f - y * y);
            int py = my + y, a = Math.Max(-half, _x0 - mx), b = Math.Min(half, _x1 - 1 - mx); if (py < _y0 || py >= _y1 || b < a) continue;
            // sixteen bits behind the point: exact enough for the few hundred steps of a row
            var row = Pixels.AsSpan(py * W + mx + a, b - a + 1); long u = (long)((cu + (a * cos + y * sin) * (double)step) * 65536), v = (long)((cv + (y * cos - a * sin) * (double)step) * 65536), du = (long)(cos * (double)step * 65536), dv = (long)(-sin * (double)step * 65536);
            for (int i = 0; i < row.Length; i++, u += du, v += dv)
            {
                long s0 = u >> 16, s1 = v >> 16; uint p = (ulong)s0 < (ulong)s.W && (ulong)s1 < (ulong)s.H ? s[(int)s0, (int)s1] : 0;
                if (p >> 24 > 0) row[i] = p; else if (outside >= 0) row[i] = Ink(outside);
            }
        }
    }

    public void Disc(int mx, int my, float radius, int colour, int cover = 255, float from = 0, int top = int.MinValue)
    {
        bool half = Half; if (half) { mx >>= 1; my >>= 1; radius /= 2; from /= 2; if (top != int.MinValue) top >>= 1; Half = false; } int r = (int)MathF.Ceiling(radius);
        for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) { float d = x * x + y * y; if (d <= radius * radius && d >= from * from && my + y >= top) { if (cover >= 255) Dot(mx + x, my + y, colour); else Blend(mx + x, my + y, colour, cover); } }
        Half = half;
    }
    public void Line(Vector2 a, Vector2 b, float wide, int colour, Func<int, int, bool>? within = null)
    {
        bool half = Half; if (half) { a /= 2; b /= 2; wide = MathF.Max(1.5f, wide / 2); Half = false; } var d = b - a; float l = MathF.Max(0.001f, d.LengthSquared()), r = wide / 2;
        for (int y = (int)MathF.Floor(MathF.Min(a.Y, b.Y) - r); y <= MathF.Max(a.Y, b.Y) + r; y++) for (int x = (int)MathF.Floor(MathF.Min(a.X, b.X) - r); x <= MathF.Max(a.X, b.X) + r; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f); float t = Math.Clamp(Vector2.Dot(p - a, d) / l, 0, 1);
            if (Vector2.DistanceSquared(p, a + d * t) <= r * r + 0.1f && within?.Invoke(x, y) != false) Dot(x, y, colour);
        }
        Half = half;
    }
}
