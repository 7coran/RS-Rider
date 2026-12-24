namespace Rider.Game.Old;

/// <summary>
/// Everything painted passes through here on its way to the canvas, so that nobody who paints has to think of it: colours that a rider can't tell apart become others
/// that they can (<see cref="Sight"/>), and for high contrast letters get as far from their ground as they need. Browns, stone, items and the world stay as they are.
/// The colours were chosen by measuring them as such eyes see them: `Rider sight` does it again.
/// </summary>
public static class Eyes
{
    public static Sight Sight { get; private set; }
    public static bool Contrast { get; private set; }
    /// <summary>Goes up whenever something of it changes: what was painted before is out of date.</summary>
    public static int Changes { get; private set; }
    /// <summary>True while something is painted whose colours are its own, a picture rather than a sign.</summary>
    [ThreadStatic] public static bool Plainly;

    public static void Set(Sight sight, bool contrast) { if ((sight, contrast) == (Sight, Contrast)) return; (Sight, Contrast) = (sight, contrast); Array.Clear(s_known); Changes++; }

    /// <summary>How hard somebody rides and how steep it is: in all of it the lighter colour is the harder one.</summary>
    static readonly Dictionary<int, int> s_redGreen = new()
    {
        // the push bar: too little, right, too much, as a fill, as a ground and as letters
        [0x3E8BE0] = 0xE8C81E, [0x22A52A] = 0x2F86E8, [0xE04020] = 0xD8401A, [0x1F7A26] = 0x1F4F8A, [0x1C5A20] = 0x1F4F8A, [0x80C0FF] = 0xFFE060, [0x60FF60] = 0x68B8FF, [0xFF7050] = 0xFF5A8A,
        [0x3E7BD0] = 0x3E74C4, [0x35A045] = 0x5C94C8, [0x5A8A3A] = 0x5C94C8, [0xE0C020] = 0xC8A838, [0xC8B030] = 0xC8A838, [0xE07A20] = 0xE4C850, [0xD88A28] = 0xE4C850, [0xD02A20] = 0xF6E890, [0xD05020] = 0xF6E890, [0xA848C8] = 0xFFFFFF, [0xB01818] = 0xFFFFFF,
        // what is chosen stands on red, too close to the brown round it
        [0x8A1E10] = 0x1F5A9A, [0x8A2418] = 0x1F5A9A, [0xB04A30] = 0x4A8AD0, [0x2A0A06] = 0x0A182A,
        [Tint.Done] = 0x4898F0, [0xEF1020] = 0xFF8AB0, [0x00FFFF] = 0x50C0DC,   // things in the world: far enough from white
        // a bar of health: what is gone is dark, what is left is light
        [0x8A1414] = 0x5A1226, [0xC01010] = 0x5A1226, [0x178A17] = 0x2F78D0, [0x10C010] = 0x68B8FF,
    };
    static readonly Dictionary<int, int> s_blueYellow = new()
    {
        [0x3E8BE0] = 0xC8C8C8, [0x22A52A] = 0x0FA06A, [0xE04020] = 0xD83030, [0x80C0FF] = 0xFFFFFF, [0x60FF60] = 0x40E890, [0xFF7050] = 0xFF6050,
        [0x3E7BD0] = 0x9A5A90, [0x35A045] = 0xC46878, [0x5A8A3A] = 0xC46878, [0xE0C020] = 0xE89C7C, [0xC8B030] = 0xE89C7C, [0xE07A20] = 0xF4B8A0, [0xD88A28] = 0xF4B8A0, [0xD02A20] = 0xFFDCD4, [0xD05020] = 0xFFDCD4, [0xA848C8] = 0xFFFFFF, [0xB01818] = 0xFFFFFF,
        // yellow looks white to them, and light blue green
        [0xFFFF00] = 0xFFD860, [0x00FFFF] = 0x40B0B8, [0x9090FF] = 0xB080FF,
    };

    // a colour and what it became, together in one number, so that two who paint at once never read half of it
    static readonly long[] s_known = new long[1024];
    /// <summary>The colour that is painted for one that is meant.</summary>
    public static int See(int colour)
    {
        if (Sight == Sight.Usual || Plainly) return colour; colour &= 0xFFFFFF;
        ref long slot = ref s_known[(colour * 0x9E3779B1L >> 12) & 1023]; long was = Volatile.Read(ref slot); if (was != 0 && (int)(was >> 25) == colour) return (int)was & 0xFFFFFF;
        int to = See(colour, Sight); Volatile.Write(ref slot, (long)colour << 25 | 1 << 24 | (uint)to); return to;
    }
    public static int See(int colour, Sight sight)
    {
        if (sight == Sight.Usual) return colour; if ((sight == Sight.RedGreen ? s_redGreen : s_blueYellow).TryGetValue(colour, out int exact)) return exact; if (sight == Sight.BlueYellow) return colour;
        float r = (colour >> 16) / 255f, g = (colour >> 8 & 255) / 255f, b = (colour & 255) / 255f, v = MathF.Max(r, MathF.Max(g, b)), least = MathF.Min(r, MathF.Min(g, b)); if (v < 0.45f || v - least < 0.45f * v) return colour;
        float d = v - least, hue = 60 * (v == r ? (g - b) / d : v == g ? 2 + (b - r) / d : 4 + (r - g) / d); if (hue < 0) hue += 360;
        return hue is > 80 and < 175 ? Like(0x68B8FF) : hue is > 348 or < 14 ? Like(0xFF5A8A) : colour;
        // as light and as strong as the one that was meant
        int Like(int to) { float s = d / v; int C1(int c) => (int)MathF.Round(255 * v * (1 - (1 - c / 255f) * s)); return C1(to >> 16) << 16 | C1(to >> 8 & 255) << 8 | C1(to & 255); }
    }

    // ---- high contrast

    /// <summary>What letters with a shadow and letters on paper stand on then, at its worst.</summary>
    public const int Ground = 0x1C1915, Paper = 0xF4EAD0;
    static float Line(int c) { float v = c / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); }
    public static float Light(int c) => 0.2126f * Line(c >> 16 & 255) + 0.7152f * Line(c >> 8 & 255) + 0.0722f * Line(c & 255);
    public static float Between(int a, int b) { float x = Light(a), y = Light(b); return (MathF.Max(x, y) + 0.05f) / (MathF.Min(x, y) + 0.05f); }
    /// <summary>The colour of letters: with high contrast lighter, or on paper darker, until they stand out seven times.</summary>
    public static int Letter(int colour, bool shadow)
    {
        colour = See(colour); if (!Contrast || Plainly) return colour;
        // the head of the right-click menu is brown on black
        if (colour == 0x5D5447) return 0xE8D8B0; bool dark = !shadow && Light(colour) < 0.3f; int ground = dark ? Paper : Ground;
        for (int i = 0; i < 20 && Between(colour, ground) < 7; i++) { int C1(int c) => dark ? c * 9 / 10 : c + (255 - c) / 8 + (c < 248 ? 1 : 0); colour = C1(colour >> 16 & 255) << 16 | C1(colour >> 8 & 255) << 8 | C1(colour & 255); }
        return colour;
    }
    /// <summary>Grounds that the world shines through are shut and nearly black.</summary>
    public static bool Shut(ref int colour, ref int cover)
    {
        if (!Contrast || cover >= 255 || colour is not (0x463D32 or 0x2A241D or 0x1C1812 or 0x2A241B)) return false; (colour, cover) = (0x0C0A08, 255); return true;
    }
}

/// <summary>The same switches for whoever makes pictures: -ui 0/1/2, -sight 0/1/2, -contrast, -large.</summary>
static class Asked
{
    public static Wants Wants(string[] args) => new() { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Sight = (Sight)int.Parse(Start.Option(args, "-sight") ?? "0"), Contrast = args.Contains("-contrast"), LargePush = args.Contains("-large"), Letters = (Letters)int.Parse(Start.Option(args, "-letters") ?? "0") };
}
