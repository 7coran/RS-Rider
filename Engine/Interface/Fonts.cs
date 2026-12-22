using System.Runtime.InteropServices;
using HarfBuzzSharp;
using static StbTrueTypeSharp.StbTrueType;

namespace Sapien.Interface;

/// <summary>A letter cut out at one size: where it lies in the sheet of letters, and where from the pen.</summary>
readonly record struct Cut(short X, short Y, short W, short H, short OffX, short OffY);

/// <summary>
/// The typefaces, and every letter in use as a small grey picture on one sheet. HarfBuzz puts words together (pairs, joined letters, any script),
/// stb_truetype draws the outlines. A letter is drawn at exactly the size it is shown at, at four places within a pixel, so small words stay sharp.
/// </summary>
sealed unsafe class Fonts
{
    public sealed class Face { public string Name = ""; public Font Shaper = null!; public stbtt_fontinfo Outlines = null!; public float Up, Down, Gap, Em; }

    /// <summary>Width and height of the sheet of letters.</summary>
    public const int Side = 2048;
    public readonly byte[] Sheet = GC.AllocateArray<byte>(Side * Side, true);
    /// <summary>What of the sheet is new since the card last had it: from this line to that.</summary>
    public int NewFrom = Side, NewTo;
    /// <summary>Goes up when the sheet was full and was begun again, so that everything has to be painted anew.</summary>
    public int Begun;

    readonly List<Face> _faces = [];
    readonly Dictionary<(int face, uint glyph, int size, int part, int blur), Cut> _cuts = [];
    readonly HarfBuzzSharp.Buffer _words = new();
    readonly string _folder;
    int _x = 1, _y = 1, _row;
    float[] _soft = new float[4096], _soft2 = new float[4096];

    public Fonts(string folder) => _folder = folder;

    public Face this[int i] => _faces[i];
    public int Letters => _cuts.Count;

    /// <param name="name">resource("Kit/Fonts/NAME"), as the sheets say it, or NAME.</param>
    public int Find(string name)
    {
        int cut = name.LastIndexOf('/');
        var plain = name.AsSpan(cut + 1).TrimEnd("\")");
        if (plain.Length == 0) plain = "SourceSans3-Regular";
        for (int i = 0; i < _faces.Count; i++) if (plain.SequenceEqual(_faces[i].Name)) return i;
        var f = new Face { Name = plain.ToString() };
        string file = Path.Combine(_folder, f.Name + ".ttf");
        using (var blob = Blob.FromFile(file))
        using (var face = new HarfBuzzSharp.Face(blob, 0))
        {
            f.Shaper = new Font(face);
            f.Shaper.SetScale(face.UnitsPerEm, face.UnitsPerEm);
            f.Shaper.SetFunctionsOpenType();
            f.Outlines = StbTrueTypeSharp.StbTrueType.CreateFont(File.ReadAllBytes(file), 0) ?? throw new InvalidDataException("Not a typeface: " + file);
            int up, down, gap;
            stbtt_GetFontVMetrics(f.Outlines, &up, &down, &gap);
            float em = face.UnitsPerEm;
            (f.Up, f.Down, f.Gap, f.Em) = (up / em, -down / em, gap / em, em);
        }
        _faces.Add(f);
        return _faces.Count - 1;
    }

    /// <summary>Puts letters together. The answer lies in the shaper's own memory until the next call.</summary>
    public void Shape(int face, ReadOnlySpan<char> words, out ReadOnlySpan<GlyphInfo> glyphs, out ReadOnlySpan<GlyphPosition> places)
    {
        _words.ClearContents();
        _words.AddUtf16(words);
        _words.GuessSegmentProperties();
        _faces[face].Shaper.Shape(_words);
        glyphs = _words.GetGlyphInfoSpan();
        places = _words.GetGlyphPositionSpan();
    }

    /// <param name="size">In quarters of a pixel.</param><param name="part">Quarters of a pixel to the right.</param><param name="blur">In half pixels; 0 is sharp.</param>
    public Cut Letter(int face, uint glyph, int size, int part, int blur)
    {
        var key = (face, glyph, size, part, blur);
        if (_cuts.TryGetValue(key, out var known)) return known;
        var f = _faces[face];
        float scale = size / 4f / f.Em;
        int x0, y0, x1, y1;
        stbtt_GetGlyphBitmapBoxSubpixel(f.Outlines, (int)glyph, scale, scale, part / 4f, 0, &x0, &y0, &x1, &y1);
        int w = x1 - x0, h = y1 - y0;
        if (w <= 0 || h <= 0) return _cuts[key] = default;
        int edge = blur == 0 ? 0 : (int)MathF.Ceiling(blur / 2f * 1.5f) + 1;
        int bw = w + 2 * edge, bh = h + 2 * edge;
        if (bw + 2 > Side || bh + 2 > Side) return _cuts[key] = default;
        if (_x + bw + 1 > Side) { _x = 1; _y += _row + 1; _row = 0; }
        if (_y + bh + 1 > Side)
        {
            _cuts.Clear(); Array.Clear(Sheet);
            (_x, _y, _row, NewFrom, NewTo) = (1, 1, 0, 0, Side);
            Begun++;
        }
        fixed (byte* to = &Sheet[(_y + edge) * Side + _x + edge])
            stbtt_MakeGlyphBitmapSubpixel(f.Outlines, to, w, h, Side, scale, scale, part / 4f, 0, (int)glyph);
        if (blur > 0) Soften(_x, _y, bw, bh, blur / 4f);
        var cut = new Cut((short)_x, (short)_y, (short)bw, (short)bh, (short)(x0 - edge), (short)(y0 - edge));
        (NewFrom, NewTo) = (Math.Min(NewFrom, _y), Math.Max(NewTo, _y + bh));
        _x += bw + 1; _row = Math.Max(_row, bh);
        return _cuts[key] = cut;
    }

    /// <summary>Softens part of the sheet as a browser does. A narrow glow is worked out exactly; a wide one by three running means, which look the same and cost as much for any width.</summary>
    void Soften(int x, int y, int w, int h, float wide)
    {
        int n = w * h;
        if (_soft.Length < n) { _soft = new float[n * 2]; _soft2 = new float[n * 2]; }
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) _soft[j * w + i] = Sheet[(y + j) * Side + x + i];
        if (wide < 2f)
        {
            int r = (int)MathF.Ceiling(wide * 2.5f);
            Span<float> k = stackalloc float[r + 1];
            float sum = 0;
            for (int i = 0; i <= r; i++) { k[i] = MathF.Exp(-i * i / (2 * wide * wide)); sum += i == 0 ? k[i] : 2 * k[i]; }
            for (int i = 0; i <= r; i++) k[i] /= sum;
            Exact(_soft, _soft2, w, h, 1, w, k);
            Exact(_soft2, _soft, h, w, w, 1, k);
        }
        else
            for (int i = 0; i < 3; i++)
            {
                // three means of these widths together spread as far as one bell of this one
                int r = Reach(wide, i);
                Mean(_soft, _soft2, w, h, 1, w, r);
                Mean(_soft2, _soft, h, w, w, 1, r);
            }
        for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) Sheet[(y + j) * Side + x + i] = (byte)Math.Min(_soft[j * w + i] + 0.5f, 255);
    }

    static int Reach(float wide, int pass)
    {
        int low = (int)MathF.Sqrt(4 * wide * wide + 1);
        if (low % 2 == 0) low--;
        int small = (int)MathF.Round((12 * wide * wide - 3 * low * low - 12 * low - 9) / (-4 * low - 4));
        return ((pass < small ? low : low + 2) - 1) / 2;
    }

    /// <param name="n">Pixels in a line, and how many lines; <paramref name="step"/> from pixel to pixel, <paramref name="next"/> from line to line.</param>
    static void Exact(float[] from, float[] to, int n, int lines, int step, int next, ReadOnlySpan<float> k)
    {
        for (int j = 0; j < lines; j++)
            for (int i = 0; i < n; i++)
            {
                float v = 0;
                for (int d = Math.Max(1 - k.Length, -i); d < k.Length && i + d < n; d++) v += from[j * next + (i + d) * step] * k[Math.Abs(d)];
                to[j * next + i * step] = v;
            }
    }

    static void Mean(float[] from, float[] to, int n, int lines, int step, int next, int r)
    {
        float part = 1f / (2 * r + 1);
        for (int j = 0; j < lines; j++)
        {
            int at = j * next;
            float sum = 0;
            for (int i = 0; i < Math.Min(r, n); i++) sum += from[at + i * step];
            for (int i = 0; i < n; i++)
            {
                if (i + r < n) sum += from[at + (i + r) * step];
                if (i - r - 1 >= 0) sum -= from[at + (i - r - 1) * step];
                to[at + i * step] = MathF.Max(sum, 0) * part;
            }
        }
    }
}
