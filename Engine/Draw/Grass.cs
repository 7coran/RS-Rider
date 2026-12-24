using System.Numerics;
using System.Runtime.InteropServices;

namespace Sapien.Engine;

/// <summary>
/// Short grass and small stones on the ground near the camera (grass.glsl). No models and no pictures: every blade is worked out from its number and from a map of what grows where,
/// so nothing of it lies on the card but that map. The processor only says each frame which patches of the ground may be seen and how much of each.
/// </summary>
sealed class Grass
{
    /// <summary>Metres between two spots of the map, and across a patch; how many blades a patch has at most, how near that is, and where the last one ends.</summary>
    public const float Cell = 0.5f, Patch = 2; const float Many = 760, Near = 6, End = 34;
    /// <summary>Pieces of a frame at most. One is GRASS_NEAR bent blades, GRASS_FAR straight ones or GRASS_STONES stones.</summary>
    public const int Most = 6144; const int NearBlades = 12, FarBlades = 21, Stones = 8; const float Bent = 9, StonesEnd = 24;

    [StructLayout(LayoutKind.Sequential)] struct Head { public Vector2 Lo; public float Cell, Low, Step; public int X, Z; public float Many, Near, End, StonesEnd, Pad; }

    readonly Vector2 _lo; readonly int _px, _pz; readonly byte[] _most; readonly Vector2[] _high; readonly uint[] _data;
    /// <summary>Where the grass stands among the scene's objects.</summary>
    public uint Object; public ReadOnlySpan<uint> Data => _data;
    /// <summary>For what is said about a frame: how many triangles went to the card.</summary>
    public int Triangles { get; private set; }

    /// <param name="x">Spots of the map from west to east; <paramref name="z"/> from south to north.</param>
    /// <param name="grows">For each quarter of a cell, 2 (x - 1) in a row, how much grass (low four bits) and how many stones (high four; 15 are 32 to a patch).</param>
    /// <param name="tint">The colour of what grows at each spot: 5, 6 and 5 bits, as a picture has them, up to <see cref="Brightest"/>.</param>
    public Grass(Vector2 lo, int x, int z, float[] height, byte[] grows, ushort[] tint)
    {
        _lo = lo; float low = height.Min(), step = (height.Max() - low) / 65535; _px = (int)((x - 1) * Cell / Patch); _pz = (int)((z - 1) * Cell / Patch); (_most, _high) = (new byte[_px * _pz], new Vector2[_px * _pz]);
        int head = Marshal.SizeOf<Head>() / 4, wide = 2 * (x - 1); _data = new uint[head + 2 * x * z]; MemoryMarshal.Cast<uint, Head>(_data.AsSpan(0, head))[0] = new() { Lo = lo, Cell = Cell, Low = low, Step = step, X = x, Z = z, Many = Many, Near = Near, End = End, StonesEnd = StonesEnd };
        for (int k = 0; k < z; k++) for (int i = 0; i < x; i++)
        {
            uint here = 0; if (i < x - 1 && k < z - 1) for (int q = 0; q < 4; q++) here |= (uint)grows[(2 * k + q / 2) * wide + 2 * i + q % 2] << 8 * q;
            _data[head + 2 * (k * x + i)] = (uint)((height[k * x + i] - low) / MathF.Max(step, 1e-9f)) | (uint)tint[k * x + i] << 16; _data[head + 2 * (k * x + i) + 1] = here;
        }
        int per = (int)(Patch / Cell);
        for (int k = 0; k < _pz; k++) for (int i = 0; i < _px; i++)
        {
            int grass = 0, stones = 0; var high = new Vector2(float.MaxValue, float.MinValue);
            for (int b = 0; b < 2 * per; b++) for (int a = 0; a < 2 * per; a++) { byte g = grows[(2 * per * k + b) * wide + 2 * per * i + a]; (grass, stones) = (Math.Max(grass, g & 15), Math.Max(stones, g >> 4)); }
            for (int b = 0; b <= per; b++) for (int a = 0; a <= per; a++) { float h = height[(per * k + b) * x + per * i + a]; high = new(MathF.Min(high.X, h), MathF.Max(high.Y, h)); }
            (_most[k * _px + i], _high[k * _px + i]) = ((byte)(grass | stones << 4), high);
        }
    }
    public const float Brightest = 0.7f;

    /// <summary>GrassMany in grass.glsl.</summary>
    static float Blades(float far) => Many * MathF.Min(1, MathF.Pow(Near / MathF.Max(far, Near), 1.2f)) * Math.Clamp((End - far) / (0.4f * End), 0, 1);

    /// <summary>Which pieces this look may show, nearest patches first in no strict order; pairs as clusters.comp leaves them.</summary>
    public int Pick(in Eye eye, Span<uint> into)
    {
        int n = 0; Triangles = 0; int reach = (int)(End / Patch) + 1, cx = (int)MathF.Floor((eye.At.X - _lo.X) / Patch), cz = (int)MathF.Floor((eye.At.Z - _lo.Y) / Patch); float wx = MathF.Sqrt(eye.Fx * eye.Fx + 1), wy = MathF.Sqrt(eye.Fy * eye.Fy + 1);
        for (int k = cz - reach; k <= cz + reach; k++) for (int i = cx - reach; i <= cx + reach; i++)
        {
            // beyond its edges the level stands again, turned over (Town.Again)
            int x = i < 0 ? -1 - i : i >= _px ? 2 * _px - 1 - i : i, z = k < 0 ? -1 - k : k >= _pz ? 2 * _pz - 1 - k : k; if (x < 0 || z < 0 || x >= _px || z >= _pz) continue;
            byte most = _most[z * _px + x]; if (most == 0) continue;
            var lo = _lo + new Vector2(i, k) * Patch; var off = Vector2.Max(Vector2.Max(lo - new Vector2(eye.At.X, eye.At.Z), new Vector2(eye.At.X, eye.At.Z) - lo - new Vector2(Patch)), default); float far = off.Length(); if (far >= End) continue;
            var high = _high[z * _px + x]; var d = new Vector3(lo.X + Patch / 2, (high.X + high.Y) / 2 + 0.1f, lo.Y + Patch / 2) - eye.At; float r = 1.6f + (high.Y - high.X) / 2;
            float a = Vector3.Dot(d, eye.Ahead), side = Vector3.Dot(d, eye.Right), up = Vector3.Dot(d, eye.Up); if (a < -r || MathF.Abs(side) * eye.Fx - a > r * wx || MathF.Abs(up) * eye.Fy - a > r * wy) continue;
            uint where = (uint)(i + 512) | (uint)(k + 512) << 10; bool bent = far < Bent; int each = bent ? NearBlades : FarBlades, pieces = (most & 15) == 0 ? 0 : Math.Min(((int)Blades(far) + each - 1) / each, 255);
            for (int g = 0; g < pieces && n < Most; g++) { into[2 * n] = Object; into[2 * n++ + 1] = where | (uint)g << 20 | (bent ? 0u : 1u) << 28; Triangles += bent ? NearBlades * 3 : FarBlades; }
            if (most >> 4 != 0 && far < StonesEnd) for (int g = 0; g < ((most >> 4) * 32 / 15 + Stones - 1) / Stones && n < Most; g++) { into[2 * n] = Object; into[2 * n++ + 1] = where | (uint)g << 20 | 2u << 28; Triangles += Stones * 10; }
        }
        return n;
    }
}
