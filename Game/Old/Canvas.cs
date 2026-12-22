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
        int ink = colour;
        for (int i = 0; i < s.Length; i++)
        {
            if (Mark(s, i) is > 0 and var skip) { ink = skip == 3 ? colour : Convert.ToInt32(s.Slice(i + 1, 6).ToString(), 16); i += skip - 1; continue; }
            ref readonly var l = ref Of(s[i]);
            if (l.Dots != null)
                for (int pass = shadow ? 0 : 1; pass < 2; pass++)
                    for (int v = 0; v < l.H; v++) for (int u = 0; u < l.W; u++)
                        if (l.Dots[v * l.W + u]) { int px = x + (l.Left + u) * big, py = y + (l.Top + v) * big, d = pass == 0 ? 1 : 0; if (big == 1) on.Dot(px + d, py + d, pass == 0 ? 0 : ink); else on.Fill(px + d * big, py + d * big, big, big, pass == 0 ? 0 : ink); }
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
    public Sprite? this[string name] => _all.GetValueOrDefault(name);
}

/// <summary>
/// The flat picture over the game, painted pixel by pixel in RuneScape's own size and shown twice as large or more. Colours are 0xRRGGBB; what it holds is
/// already multiplied by how much it covers. Whoever paints last lies on top.
/// </summary>
public sealed class Canvas(int w, int h)
{
    public readonly int W = w, H = h; public readonly uint[] Pixels = new uint[w * h];
    int _x0, _y0, _x1 = w, _y1 = h;

    public void Clear() { Array.Clear(Pixels); Whole(); }
    public void Clip(int x, int y, int w, int h) => (_x0, _y0, _x1, _y1) = (Math.Max(0, x), Math.Max(0, y), Math.Min(W, x + w), Math.Min(H, y + h));
    public void Whole() => (_x0, _y0, _x1, _y1) = (0, 0, W, H);

    static uint Ink(int c) => 0xFF000000 | (uint)(c & 255) << 16 | (uint)(c & 0xFF00) | (uint)(c >> 16 & 255);
    public void Dot(int x, int y, int colour) { if (x >= _x0 && x < _x1 && y >= _y0 && y < _y1) Pixels[y * W + x] = Ink(colour); }
    static uint Over(uint under, uint ink, int cover)
    {
        uint left = (uint)(255 - cover), c = (uint)cover;
        return ((ink & 255) * c + (under & 255) * left) / 255 | ((ink >> 8 & 255) * c + (under >> 8 & 255) * left) / 255 << 8 | ((ink >> 16 & 255) * c + (under >> 16 & 255) * left) / 255 << 16 | (255 * c + (under >> 24) * left) / 255 << 24;
    }
    public void Blend(int x, int y, int colour, int cover) { if (x >= _x0 && x < _x1 && y >= _y0 && y < _y1) { ref uint p = ref Pixels[y * W + x]; p = Over(p, Ink(colour), cover); } }

    public void Fill(int x, int y, int w, int h, int colour, int cover = 255)
    {
        int a = Math.Max(x, _x0), b = Math.Min(x + w, _x1), c = Math.Max(y, _y0), d = Math.Min(y + h, _y1); uint ink = Ink(colour); if (a >= b) return;
        for (int v = c; v < d; v++)
        {
            var row = Pixels.AsSpan(v * W + a, b - a);
            if (cover >= 255) row.Fill(ink); else for (int i = 0; i < row.Length; i++) row[i] = Over(row[i], ink, cover);
        }
    }
    public void Edge(int x, int y, int w, int h, int colour, int cover = 255) { Fill(x, y, w, 1, colour, cover); Fill(x, y + h - 1, w, 1, colour, cover); Fill(x, y + 1, 1, h - 2, colour, cover); Fill(x + w - 1, y + 1, 1, h - 2, colour, cover); }
    /// <summary>Dark below, as behind the lines of a chat over the world.</summary>
    public void Fade(int x, int y, int w, int h, int colour, int from, int to) { for (int v = 0; v < h; v++) Fill(x, y + v, w, 1, colour, from + (to - from) * v / Math.Max(1, h - 1)); }

    /// <param name="shade">Of 255: darker than it is, for what is shut or missing.</param><param name="cover">Of 255: how much of it shows.</param>
    public void Show(Sprite? s, int x, int y, int cover = 255, int shade = 255)
    {
        if (s == null) return;
        for (int v = Math.Max(0, _y0 - y); v < s.H && y + v < _y1; v++)
            for (int u = Math.Max(0, _x0 - x); u < s.W && x + u < _x1; u++)
            {
                uint p = s[u, v]; if (p >> 24 == 0) continue;
                if (shade < 255) p = p & 0xFF000000 | (p & 255) * (uint)shade / 255 | (p >> 8 & 255) * (uint)shade / 255 << 8 | (p >> 16 & 255) * (uint)shade / 255 << 16;
                ref uint to = ref Pixels[(y + v) * W + x + u];
                to = cover >= 255 && p >> 24 == 255 ? p : Over(to, p, (int)(p >> 24) * cover / 255);
            }
    }
    /// <summary>In the middle of a box.</summary>
    public void Show(Sprite? s, int x, int y, int w, int h, int cover = 255, int shade = 255) { if (s != null) Show(s, x + (w - s.W) / 2, y + (h - s.H) / 2, cover, shade); }

    /// <summary>A picture turned about a point of its own, in a round window: the map and the compass.</summary>
    /// <param name="cu">The point of the picture that lies in the middle.</param><param name="sin">Of the turn, clockwise.</param><param name="step">Pixels of the picture for one here.</param>
    public void Turned(Sprite s, int mx, int my, int radius, float cu, float cv, float sin, float cos, float step, int outside = -1)
    {
        for (int y = -radius; y <= radius; y++)
        {
            int half = (int)MathF.Sqrt(radius * radius + radius * 0.6f - y * y);
            for (int x = -half; x <= half; x++)
            {
                int px = mx + x, py = my + y; if (px < _x0 || px >= _x1 || py < _y0 || py >= _y1) continue;
                int u = (int)MathF.Floor(cu + (x * cos + y * sin) * step), v = (int)MathF.Floor(cv + (y * cos - x * sin) * step);
                if (u >= 0 && v >= 0 && u < s.W && v < s.H && s[u, v] is var p && p >> 24 > 0) Pixels[py * W + px] = p; else if (outside >= 0) Pixels[py * W + px] = Ink(outside);
            }
        }
    }

    public void Disc(int mx, int my, float radius, int colour, int cover = 255, float from = 0, int top = int.MinValue)
    {
        int r = (int)MathF.Ceiling(radius);
        for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) { float d = x * x + y * y; if (d <= radius * radius && d >= from * from && my + y >= top) { if (cover >= 255) Dot(mx + x, my + y, colour); else Blend(mx + x, my + y, colour, cover); } }
    }
    public void Line(Vector2 a, Vector2 b, float wide, int colour, Func<int, int, bool>? within = null)
    {
        var d = b - a; float l = MathF.Max(0.001f, d.LengthSquared()), r = wide / 2;
        for (int y = (int)MathF.Floor(MathF.Min(a.Y, b.Y) - r); y <= MathF.Max(a.Y, b.Y) + r; y++) for (int x = (int)MathF.Floor(MathF.Min(a.X, b.X) - r); x <= MathF.Max(a.X, b.X) + r; x++)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f); float t = Math.Clamp(Vector2.Dot(p - a, d) / l, 0, 1);
            if (Vector2.DistanceSquared(p, a + d * t) <= r * r + 0.1f && within?.Invoke(x, y) != false) Dot(x, y, colour);
        }
    }
}
