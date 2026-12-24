namespace Rider.Game.Old;

/// <summary>
/// The sign that whoever comes without a bike gets under the name of the game. It slams down, breaks, and hangs there by what nails are left. Two boards and a last letter, each turned about the nail
/// that still holds it; everything follows from the time since it fell.
/// </summary>
sealed class Placard
{
    /// <summary>A painted piece; -1 is nothing. Its nail is what it turns about.</summary>
    readonly record struct Piece(int[] Dots, int W, int H, float NailX, float NailY);
    const string First = "PEDESTRIAN", Second = "EDITIO", Last = "N"; const int Big = 4, Gap = 5, High = 62;
    readonly Piece _first, _second, _last; readonly Face _face;
    double _began = -1, _left = -1; bool _landed;
    public int Wide => _first.W + _second.W + _last.W - 14;
    /// <summary>Pixels by which everything near it jumps just now.</summary>
    public int Shakes { get; private set; }
    /// <summary>Seconds from the first sight of it to the bang.</summary>
    const float Drop = 0.26f;

    public Placard(Face face)
    {
        _face = face; Eyes.Plainly = true; _first = Board(First, 1, false, true); _second = Board(Second, 2, true, true); _last = Board(Last, 3, true, false); Eyes.Plainly = false;
    }

    /// <summary>A plank with letters on it, broken off at one end or both.</summary>
    Piece Board(string text, int seed, bool left, bool right)
    {
        uint dice = (uint)seed * 2654435761u | 1; int Roll(int n) { dice ^= dice << 13; dice ^= dice >> 17; dice ^= dice << 5; return (int)(dice % (uint)n); }
        int w = _face.Wide(text) * Big + text.Length * Gap + 26; var c = new Canvas(w, High); int[] grain = [.. Enumerable.Range(0, High).Select(_ => Roll(26) - 13)];
        for (int y = 0; y < High; y++) for (int x = 0; x < w; x++)
        {
            // long fibres that wander a little, and darker towards the edges
            int g = grain[Math.Clamp(y + (int)(1.6f * MathF.Sin(x * 0.03f + seed)), 0, High - 1)] + Roll(9) - 4 - (y < 3 ? -26 : y > High - 5 ? 34 : 0);
            c.Dot(x, y, Math.Clamp(116 + g, 0, 255) << 16 | Math.Clamp(78 + g * 3 / 4, 0, 255) << 8 | Math.Clamp(42 + g / 2, 0, 255));
        }
        int tx = 15, ty = (High - _face.Up * Big) / 2 - 2;
        foreach (var (dx, dy) in new[] { (-3, 0), (3, 0), (0, -3), (0, 3), (3, 4) }) Write(dx, dy, 0x22100A);
        Write(0, 0, 0xD42A1C); Write(0, -1, 0xF0503A); Write(0, 1, 0xC8281A);
        // letter by letter with room between them, or their dark edges run together
        void Write(int dx, int dy, int ink) { int at = tx + dx; foreach (char l in text) { string one = l.ToString(); _face.Draw(c, one, at, ty + dy, ink, false, Big); at += _face.Wide(one) * Big + Gap; } }
        // cracks run along the fibres from where it broke
        for (int k = 0; k < 4; k++) { bool from = right && (k % 2 == 0 || !left); int x = from ? w - 8 : 8, y = 10 + Roll(High - 20), long_ = 40 + Roll(Math.Max(1, w / 3)); for (int i = 0; i < long_ && x > 0 && x < w; i++, x += from ? -1 : 1) { if (Roll(5) == 0) y = Math.Clamp(y + Roll(3) - 1, 3, High - 4); c.Dot(x, y, 0x1C0F07); if (i < long_ / 2) c.Dot(x, y + 1, 0x2A170B); } }
        var dots = new int[w * High]; for (int i = 0; i < dots.Length; i++) { uint p = c.Pixels[i]; dots[i] = (int)((p & 255) << 16 | p & 0xFF00 | p >> 16 & 255); }
        // the ends: splinters where it broke, a chewed edge where it was sawn
        int a = 0, b = 0; for (int y = 0; y < High; y++)
        {
            if (y % 4 == 0) (a, b) = (left ? Roll(13) : Roll(3), right ? Roll(13) : Roll(3));
            for (int x = 0; x < w; x++) if (x < a || x >= w - b) dots[y * w + x] = -1; else if (x < a + 2 || x >= w - b - 2) dots[y * w + x] = left && x < a + 2 || right && x >= w - b - 2 ? 0xC79A62 : 0x2A170B;
        }
        int bite = w / 3 + Roll(w / 4); if (seed < 3) for (int y = 0; y < 9; y++) for (int x = bite + y; x < bite + 26 - y * 2; x++) dots[(High - 1 - y) * w + x] = -1;
        int nx = left ? 12 : w - 40, ny = 11;
        void Nail(int x, int y) { for (int v = -3; v <= 3; v++) for (int u = -3; u <= 3; u++) if (u * u + v * v <= 10 && x + u is >= 0 && x + u < w) dots[(y + v) * w + x + u] = u + v < -1 ? 0xD8D4CC : u + v > 2 ? 0x3A3834 : 0x8C8880; }
        if (!left) Nail(14, ny); Nail(left ? 14 : nx, ny);
        return new(dots, w, High, left ? 14 : 14, ny);
    }

    /// <summary>One frame of it.</summary>
    /// <param name="wanted">Whoever plays has no bike.</param>
    /// <param name="stays">There is room for it to hang on; otherwise it falls off again after a moment.</param>
    /// <param name="bang">Called once, when it hits.</param>
    public void Paint(Canvas on, int middle, int y, double now, bool wanted, bool stays, Action? bang)
    {
        if (wanted && (_began < 0 || _left >= 0 && now - _left > 0.25 && stays)) (_began, _left, _landed) = (now, -1, false);
        Shakes = 0; if (_began < 0) return;
        float t = (float)(now - _began), since = t - Drop; if (since >= 0 && !_landed) { _landed = true; bang?.Invoke(); }
        if ((!wanted || !stays && since > 1.5f) && _left < 0) _left = now;
        float gone = _left < 0 ? 0 : (float)(now - _left); if (gone > 1.2f) { if (!wanted) _began = -1; return; }
        float x = middle - Wide / 2f, down = since < 0 ? (y + 140) * (t / Drop * t / Drop) - 140 : y, away = 1500 * gone * gone, hit = MathF.Max(0, since), whole = since < 0 ? 0 : 1;
        float Swing(float rest, float far, float dies, float quick) => whole * (rest + far * MathF.Exp(-dies * hit) * MathF.Sin(quick * hit));
        // the last letter first, for it hangs behind; it is the one that never comes to rest
        float right = x + _first.W - 4, last = right + _second.W - 6, tilt = Swing(4.2f, 9, 3.4f, 17) + gone * 60;
        var (dx, dy) = (MathF.Cos(tilt * MathF.PI / 180) * _second.W, MathF.Sin(tilt * MathF.PI / 180) * _second.W);
        Turned(on, _last, whole > 0 ? right + dx - 2 : last, down + (whole > 0 ? dy + 2 : 0) + away * 1.3f, Swing(38, 40, 0.9f, 6.5f) + whole * 3 * MathF.Sin(1.7f * hit) + gone * 200);
        Turned(on, _second, right, down + whole * 3 + away * 1.15f, tilt);
        Turned(on, _first, x, down + away, Swing(-1.6f, 4, 5, 24) - gone * 25);
        if (since < 0) return;
        for (int i = 0; i < 70 && hit < 1.4f; i++)
        {
            float a = Hash(i * 3), b = Hash(i * 3 + 1), c = Hash(i * 3 + 2), px = x + a * Wide + (b - 0.5f) * 420 * hit, py = y + High - 60 * c - (120 + 330 * c) * hit + 900 * hit * hit; int long_ = 2 + (int)(b * 9);
            on.Fill((int)px, (int)py, i % 2 == 0 ? long_ : 3, i % 2 == 0 ? 2 : long_ / 2 + 1, i % 3 == 0 ? 0xC79A62 : i % 3 == 1 ? 0x7A512B : 0x9C978C);
        }
        Shakes = (int)(9 * MathF.Exp(-8 * hit) * MathF.Cos(42 * hit));
    }
    static float Hash(int i) { uint x = (uint)i * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return (x & 0xFFFF) / 65536f; }

    /// <summary>A piece whose upper left corner would lie at (x, y), turned about its nail.</summary>
    static void Turned(Canvas on, in Piece p, float x, float y, float degrees)
    {
        var (s, c) = MathF.SinCos(degrees * MathF.PI / 180); float nx = x + p.NailX, ny = y + p.NailY; float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
        for (int k = 0; k < 4; k++) { float u = (k & 1) * p.W - p.NailX, v = (k >> 1) * p.H - p.NailY, a = nx + u * c - v * s, b = ny + u * s + v * c; (x0, y0, x1, y1) = (MathF.Min(x0, a), MathF.Min(y0, b), MathF.Max(x1, a), MathF.Max(y1, b)); }
        for (int pass = 0; pass < 2; pass++)       // its shadow, then itself
            for (int v = Math.Max(0, (int)y0); v <= Math.Min(on.H - 1, (int)y1 + 1); v++) for (int u = Math.Max(0, (int)x0); u <= Math.Min(on.W - 1, (int)x1 + 1); u++)
            {
                float dx = u - nx, dy = v - ny; int a = (int)MathF.Floor(dx * c + dy * s + p.NailX), b = (int)MathF.Floor(dy * c - dx * s + p.NailY); if (a < 0 || a >= p.W || b < 0 || b >= p.H || p.Dots[b * p.W + a] is var dot && dot < 0) continue;
                if (pass == 0) on.Blend(u + 4, v + 6, 0, 110); else on.Dot(u, v, dot);
            }
    }
}
