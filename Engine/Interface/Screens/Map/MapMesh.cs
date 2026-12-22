namespace Sapien.Interface;

/// <summary>How one kind of shape or stroke is drawn.</summary>
public readonly struct Ink
{
    public readonly uint Rgba;
    /// <summary>Width in metres, held between so many pixels, so that lines neither vanish nor swell.</summary>
    public readonly float Metres, Least, Most;
    /// <summary>Appears from this many pixels a metre on (0 = always).</summary>
    public readonly float From;
    public Ink(uint rgba, float metres = 0f, float least = 0f, float most = 0f, float from = 0f) { Rgba = rgba; Metres = metres; Least = least; Most = most; From = from; }
}

/// <summary>One look of the map: paper and inks by style name.</summary>
public sealed class MapTheme
{
    public uint Paper, PaperEdge;
    /// <summary>Ink for words, and the colour behind them.</summary>
    public uint Words, Halo;
    readonly Dictionary<string, Ink> _inks = new();
    public Ink this[string style] { get => _inks.TryGetValue(style, out var i) ? i : default; set => _inks[style] = value; }

    /// <summary>Lantern light on slate: dark ground, warm pale rooms, so that coloured markers carry.</summary>
    public static MapTheme Slate() => new()
    {
        Paper = 0x171A20FF, PaperEdge = 0x090A0DFF, Words = 0xF0E6CEFF, Halo = 0x0B0D10C0,
        ["hall"] = new(0x4A4E55FF), ["small"] = new(0x42464EFF), ["way"] = new(0x33373EFF), ["vault"] = new(0x5C513CFF), ["locked"] = new(0x573A36FF), ["in"] = new(0x33454FFF),
        ["water"] = new(0x2C6474A0), ["bones"] = new(0x8C846A50), ["stair"] = new(0x595D63FF), ["drop"] = new(0x0B0D10FF),
        ["pier"] = new(0x1B1E23FF, from: 2.2f), ["block"] = new(0x25292FFF, from: 2.2f),
        ["shade"] = new(0x0000003C, 1.3f, 4f, 40f), ["cast"] = new(0x00000060, from: 1.2f),
        ["high"] = new(0xE8C27A30), ["rail"] = new(0xE8C27AB0, 0.12f, 1f, 2.2f, 1.6f),
        ["wall"] = new(0xD9CDB2FF, 0.34f, 1.5f, 5f), ["thin"] = new(0xB7AC9290, 0.1f, 0.9f, 2f, 3.4f), ["tread"] = new(0x15181CFF, 0.16f, 0.8f, 2.4f, 2.6f),
        ["hatch"] = new(0x8E8672A8, 0.1f, 0.8f, 2f, 3f), ["ripple"] = new(0x8FC6D080, 0.09f, 0.8f, 2f, 5f),
        ["land"] = new(0x1D2126FF), ["ground"] = new(0x2C3037FF), ["river"] = new(0x1F4654FF), ["wardA"] = new(0x2F3239FF), ["wardB"] = new(0x35332FFF), ["wardC"] = new(0x2C3533FF), ["wardD"] = new(0x363037FF), ["oldwall"] = new(0xD9CDB270), ["cliff"] = new(0x1C1E23FF), ["green"] = new(0x34472FFF), ["lawn"] = new(0x415539FF), ["tree"] = new(0x24351FFF, from: 0.5f), ["road"] = new(0x6B665AFF), ["lane"] = new(0x4E4D4AFF),
        ["square"] = new(0x7B7463FF), ["bridge"] = new(0x857B66FF), ["house"] = new(0x434851FF, from: 0.5f), ["open"] = new(0x566070FF, from: 0.5f), ["bighouse"] = new(0x665C4CFF),
        ["landmark"] = new(0xB08B4AFF), ["roof"] = new(0x15181CFF, 0.3f, 0.7f, 1.6f, 1.4f), ["shore"] = new(0x8FC6D0B0, 0.8f, 1f, 2.5f), ["curtain"] = new(0xD9CDB2FF, 5f, 2f, 40f),
    };

    /// <summary>Over the level's photograph: only where a room ends and what runs above head height, and that thin. The rest is in the picture.</summary>
    public static MapTheme Photo() => new()
    {
        Paper = 0x0D0F13FF, PaperEdge = 0x060709FF, Words = 0xF0E6CEFF, Halo = 0x0B0D10C0,
        ["wall"] = new(0xE4D8BCB0, 0.14f, 1f, 2.4f), ["high"] = new(0xE8C27A30), ["rail"] = new(0xE8C27AC0, 0.12f, 1f, 2.2f, 1.6f),
    };

    /// <summary>Brown ink on vellum.</summary>
    public static MapTheme Vellum() => new()
    {
        Paper = 0xC4A97CFF, PaperEdge = 0x7D6242FF, Words = 0x2B1C12FF, Halo = 0xF7EED6B0,
        ["hall"] = new(0xEBDDBAFF), ["small"] = new(0xE4D4AEFF), ["way"] = new(0xD8C59AFF), ["vault"] = new(0xE9C98AFF), ["locked"] = new(0xDDA78DFF), ["in"] = new(0xBFD0CCFF),
        ["water"] = new(0x6FA3A890), ["bones"] = new(0xFFFFFF50), ["stair"] = new(0xCDBB90FF), ["drop"] = new(0x3A2A1CFF),
        ["pier"] = new(0x5A432DFF, from: 2.2f), ["block"] = new(0x927654FF, from: 2.2f),
        ["shade"] = new(0x4A2E1430, 1.3f, 4f, 40f), ["cast"] = new(0x4A2E1450, from: 1.2f),
        ["high"] = new(0x8A5A2030), ["rail"] = new(0x8A5A20C0, 0.12f, 1f, 2.2f, 1.6f),
        ["wall"] = new(0x33231AFF, 0.42f, 1.8f, 6f), ["thin"] = new(0x33231AC0, 0.1f, 0.9f, 2f, 3.4f), ["tread"] = new(0x5A432DFF, 0.14f, 0.8f, 2.4f, 2.6f),
        ["hatch"] = new(0x4A3524D0, 0.11f, 0.8f, 2.2f, 3f), ["ripple"] = new(0x2F6470A0, 0.09f, 0.8f, 2f, 5f),
        ["land"] = new(0xC6AD80FF), ["ground"] = new(0xD8C49AFF), ["river"] = new(0x86AFAEFF), ["wardA"] = new(0xDCC79AFF), ["wardB"] = new(0xD6BC90FF), ["wardC"] = new(0xCFC49CFF), ["wardD"] = new(0xDABFA0FF), ["oldwall"] = new(0x33231A80), ["cliff"] = new(0xB59A6EFF), ["green"] = new(0xA9B07AFF), ["lawn"] = new(0xC3C68FFF), ["tree"] = new(0x7F8F55FF, from: 0.5f), ["road"] = new(0xF3E7C8FF), ["lane"] = new(0xE8D9B4FF),
        ["square"] = new(0xF7EED6FF), ["bridge"] = new(0xF1E2BCFF), ["house"] = new(0xBC9A6CFF, from: 0.5f), ["open"] = new(0xC88C5EFF, from: 0.5f), ["bighouse"] = new(0xA9784BFF),
        ["landmark"] = new(0xBC654CFF), ["roof"] = new(0x4A3524FF, 0.3f, 0.7f, 1.6f, 1.4f), ["shore"] = new(0x2F6470FF, 0.8f, 1f, 2.5f), ["curtain"] = new(0x33231AFF, 5f, 2f, 40f),
    };
}

/// <summary>
/// A floor of the chart as triangles, painted in order. Lines are bands whose sides the shader pushes apart
/// at drawing time (Draw/shaders/map_shape.vert), so their width follows the zoom without building anything again.
/// </summary>
public sealed class MapMesh
{
    public struct Corner
    {
        public float X, Z;
        /// <summary>Direction and length (1 = half the width) this corner is pushed in.</summary>
        public float Ex, Ez;
        public float Metres, Least, Most, From;
        public uint Rgba;
    }

    public readonly List<Corner> Corners = new();
    public readonly List<int> Triangles = new();

    public static MapMesh Build(MapChart.Floor floor, MapTheme theme)
    {
        var m = new MapMesh();
        foreach (var f in floor.fills)
        {
            Ink ink = theme[f.style];
            if (ink.Rgba == 0) continue;
            int first = m.Corners.Count;
            for (int i = 0; i + 1 < f.v.Length; i += 2) m.Corners.Add(new Corner { X = f.v[i], Z = f.v[i + 1], From = ink.From, Rgba = ink.Rgba });
            foreach (int t in f.t) m.Triangles.Add(first + t);
        }
        foreach (var l in floor.lines)
        {
            Ink ink = theme[l.style];
            if (ink.Rgba == 0) continue;
            int at = 0;
            foreach (int n in l.n) { m.Stroke(l.p, at, n, in ink); at += n * 2; }
        }
        return m;
    }

    void Stroke(float[] p, int at, int n, in Ink ink)
    {
        bool closed = n > 2 && p[at] == p[at + 2 * n - 2] && p[at + 1] == p[at + 2 * n - 1];
        int first = Corners.Count;
        for (int i = 0; i < n; i++)
        {
            int before = i > 0 ? i - 1 : closed ? n - 2 : 0, after = i < n - 1 ? i + 1 : closed ? 1 : n - 1;
            Way(p, at, before, i, out float ax, out float az);
            Way(p, at, i, after, out float bx, out float bz);
            if (ax == 0f && az == 0f) { ax = bx; az = bz; }
            if (bx == 0f && bz == 0f) { bx = ax; bz = az; }
            float nx = -(az + bz), nz = ax + bx, len = (float)Math.Sqrt(nx * nx + nz * nz);
            if (len < 1e-4f) { nx = -bz; nz = bx; len = 1f; }
            nx /= len; nz /= len;
            float mitre = Math.Min(2f, 1f / Math.Max(0.3f, nx * -bz + nz * bx));
            var c = new Corner { X = p[at + 2 * i], Z = p[at + 2 * i + 1], Metres = ink.Metres, Least = ink.Least, Most = ink.Most, From = ink.From, Rgba = ink.Rgba };
            c.Ex = nx * mitre; c.Ez = nz * mitre; Corners.Add(c);
            c.Ex = -c.Ex; c.Ez = -c.Ez; Corners.Add(c);
            if (i == 0) continue;
            int k = first + 2 * i;
            Triangles.Add(k - 2); Triangles.Add(k - 1); Triangles.Add(k);
            Triangles.Add(k); Triangles.Add(k - 1); Triangles.Add(k + 1);
        }
    }

    static void Way(float[] p, int at, int a, int b, out float x, out float z)
    {
        x = p[at + 2 * b] - p[at + 2 * a]; z = p[at + 2 * b + 1] - p[at + 2 * a + 1];
        float l = (float)Math.Sqrt(x * x + z * z);
        if (l < 1e-6f) { x = z = 0f; return; }
        x /= l; z /= l;
    }
}
