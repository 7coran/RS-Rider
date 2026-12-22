using System.Globalization;

namespace Sapien.Interface;

/// <summary>The words of one label: read once, put together once for a typeface, broken into lines once for a width.</summary>
sealed class Words
{
    public struct Glyph { public uint Id; public float Moves, OffX, OffY; public uint Ink; public byte Face; public bool Space, Ends, Breaks; }
    public struct Line { public int From, To; public float Wide; }
    struct Run { public int From, To; public uint Ink; public bool Bold; }

    char[] _plain = [];
    int _length;
    readonly List<Run> _runs = [];
    public Glyph[] Glyphs = [];
    public int Count;
    public readonly List<Line> Lines = [];
    public float LineHigh, Up;
    bool _said = true;
    string? _font;
    float _size, _spacing, _room = -1, _wide;

    public void Say(string text)
    {
        (_length, _said) = (0, true);
        _runs.Clear();
        if (_plain.Length < text.Length) _plain = new char[Math.Max(16, text.Length * 3 / 2)];
        uint ink = 0; int bold = 0, from = 0;
        void Cut() { if (_length > from) _runs.Add(new() { From = from, To = _length, Ink = ink, Bold = bold > 0 }); from = _length; }
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '<' && text.IndexOf('>', i) is var end and > 0)
            {
                var mark = text.AsSpan(i + 1, end - i - 1);
                bool known = true;
                if (mark.SequenceEqual("b")) { Cut(); bold++; }
                else if (mark.SequenceEqual("/b")) { Cut(); bold--; }
                else if (mark.SequenceEqual("/color")) { Cut(); ink = 0; }
                else if (mark.StartsWith("color=#") && uint.TryParse(mark[7..], NumberStyles.HexNumber, null, out uint v)) { Cut(); ink = mark.Length > 13 ? ((Colour)(v >> 8)).Bits & 0xFFFFFF | (v & 255) << 24 : ((Colour)v).Bits; }
                else known = false;
                if (known) { i = end; continue; }
            }
            if (text[i] != '\r') _plain[_length++] = text[i];
        }
        Cut();
    }

    public void Shape(Fonts fonts, Look look)
    {
        if (!_said && _font == look.Font && _size == look.Size && _spacing == look.Spacing) return;
        (_said, _font, _size, _spacing, _room, Count) = (false, look.Font, look.Size, look.Spacing, -1, 0);
        int plain = fonts.Find(look.Font);
        var face = fonts[plain];
        // whole pixels up and down, as browsers do, so that lines lie evenly
        Up = MathF.Round(face.Up * _size);
        LineHigh = Up + MathF.Round(face.Down * _size) + face.Gap * _size;
        foreach (var run in _runs)
        {
            int f = run.Bold && face.Name.EndsWith("-Regular") && !face.Name.StartsWith("Marcellus") ? fonts.Find(face.Name.Replace("-Regular", "-SemiBold")) : plain;
            float per = _size / fonts[f].Em;
            for (int from = run.From; from < run.To;)
            {
                int to = from;
                while (to < run.To && _plain[to] != '\n') to++;
                if (to > from)
                {
                    fonts.Shape(f, _plain.AsSpan(from, to - from), out var glyphs, out var places);
                    if (Glyphs.Length < Count + glyphs.Length + 1) Array.Resize(ref Glyphs, (Count + glyphs.Length + 1) * 3 / 2 + 8);
                    for (int i = 0; i < glyphs.Length; i++)
                    {
                        char c = _plain[from + (int)glyphs[i].Cluster];
                        Glyphs[Count++] = new() { Id = glyphs[i].Codepoint, Face = (byte)f, Ink = run.Ink, Moves = places[i].XAdvance * per + _spacing, OffX = places[i].XOffset * per, OffY = places[i].YOffset * per, Space = c == ' ', Breaks = c is ' ' or '-' or '/' };
                    }
                }
                if (to < run.To)
                {
                    if (Glyphs.Length < Count + 1) Array.Resize(ref Glyphs, Count * 3 / 2 + 8);
                    Glyphs[Count++] = new() { Ends = true, Space = true, Face = (byte)f };
                    to++;
                }
                from = to;
            }
        }
    }

    public void Break(float room, out float wide, out float high)
    {
        if (_room != room && !(_room >= 0 && Lines.Count <= 1 && _wide <= room && _wide <= _room))
        {
            Lines.Clear();
            _wide = 0;
            int from = 0, could = -1;
            float x = 0, solid = 0, atCould = 0;      // solid: without the spaces at the end
            for (int i = 0; i < Count; i++)
            {
                ref var g = ref Glyphs[i];
                if (g.Ends) { End(i + 1, solid); from = i + 1; could = -1; x = solid = 0; continue; }
                x += g.Moves;
                if (!g.Space) solid = x;
                if (solid > room + 0.02f && could > from)
                {
                    End(could, atCould);
                    from = i = could; could = -1; x = solid = 0; i--;
                    continue;
                }
                if (g.Breaks) { could = i + 1; atCould = solid; }
            }
            if (from < Count || Count > 0 && Glyphs[Count - 1].Ends) End(Count, solid);
            void End(int to, float w) { Lines.Add(new() { From = from, To = to, Wide = w }); _wide = MathF.Max(_wide, w); }
        }
        _room = room;
        wide = _wide;
        high = MathF.Ceiling(Lines.Count * LineHigh - 0.01f);
    }
}
