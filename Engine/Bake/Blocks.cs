using System.Numerics;

namespace Sapien.Bake;

/// <summary>
/// Pictures to blocks of 4 x 4 pixels. BC7 with its mode 6 alone (one line through all four channels, sixteen steps on it) and BC5. The ready-made
/// encoder for .NET needed 70 seconds for one armour's three pictures; this takes less than one, and blocks/s matter with thousands of pictures to come.
/// </summary>
static class Blocks
{
    static readonly int[] Steps = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>Every size works: what lies beyond the edge repeats the last pixel.</summary>
    public static byte[] Pack(byte[] rgba, int w, int h, bool two)
    {
        int bw = (w + 3) / 4, bh = (h + 3) / 4;
        var made = new byte[bw * bh * 16];
        Parallel.For(0, bh, by =>
        {
            Span<Vector4> p = stackalloc Vector4[16];
            for (int bx = 0; bx < bw; bx++)
            {
                for (int i = 0; i < 16; i++)
                {
                    int o = (Math.Min(by * 4 + (i >> 2), h - 1) * w + Math.Min(bx * 4 + (i & 3), w - 1)) * 4;
                    p[i] = new(rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
                }
                var to = made.AsSpan((by * bw + bx) * 16, 16);
                if (two) { One(p, 0, to); One(p, 1, to[8..]); } else Seven(p, to);
            }
        });
        return made;
    }

    static void Seven(ReadOnlySpan<Vector4> p, Span<byte> to)
    {
        Vector4 mean = Vector4.Zero, lo = p[0], hi = p[0];
        foreach (var v in p) { mean += v; lo = Vector4.Min(lo, v); hi = Vector4.Max(hi, v); }
        mean /= 16;
        Span<int> best = stackalloc int[16], index = stackalloc int[16];
        (Int4 a, Int4 b) ends = default;
        float least = float.MaxValue;
        if (lo == hi) { ends = Ends(lo, lo); least = Fit(p, ends, best); }
        else
        {
            // the line the sixteen colours lie along
            Vector4 x = Vector4.Zero, y = Vector4.Zero, z = Vector4.Zero, q = Vector4.Zero, axis = hi - lo;
            foreach (var v in p) { var d = v - mean; x += d * d.X; y += d * d.Y; z += d * d.Z; q += d * d.W; }
            for (int i = 0; i < 6; i++)
            {
                axis = new(Vector4.Dot(x, axis), Vector4.Dot(y, axis), Vector4.Dot(z, axis), Vector4.Dot(q, axis));
                float l = axis.Length();
                if (l < 1e-6f) { axis = hi - lo; l = axis.Length(); }
                axis /= l;
            }
            float first = float.MaxValue, last = float.MinValue;
            foreach (var v in p) { float t = Vector4.Dot(v - mean, axis); first = MathF.Min(first, t); last = MathF.Max(last, t); }
            Vector4 a = mean + axis * first, b = mean + axis * last;
            for (int round = 0; round < 3; round++)
            {
                var now = Ends(a, b);
                float error = Fit(p, now, index);
                if (error >= least) break;
                (least, ends) = (error, now);
                index.CopyTo(best);
                if (error == 0) break;
                // with the steps each pixel took, the ends that fit best
                float aa = 0, ab = 0, bb = 0; Vector4 pa = Vector4.Zero, pb = Vector4.Zero;
                for (int i = 0; i < 16; i++) { float t = Steps[index[i]] / 64f, s = 1 - t; aa += s * s; ab += s * t; bb += t * t; pa += p[i] * s; pb += p[i] * t; }
                float det = aa * bb - ab * ab;
                if (MathF.Abs(det) < 1e-6f) break;
                a = (pa * bb - pb * ab) / det; b = (pb * aa - pa * ab) / det;
            }
        }
        // the first pixel's step has only three bits, so it must lie in the first half
        if (best[0] >= 8) { ends = (ends.b, ends.a); for (int i = 0; i < 16; i++) best[i] = 15 - best[i]; }
        UInt128 bits = 0; int at = 0;
        void Put(int value, int count) { bits |= (UInt128)(uint)value << at; at += count; }
        Put(64, 7);
        Put(ends.a.X >> 1, 7); Put(ends.b.X >> 1, 7); Put(ends.a.Y >> 1, 7); Put(ends.b.Y >> 1, 7); Put(ends.a.Z >> 1, 7); Put(ends.b.Z >> 1, 7); Put(ends.a.W >> 1, 7); Put(ends.b.W >> 1, 7);
        Put(ends.a.X & 1, 1); Put(ends.b.X & 1, 1);
        for (int i = 0; i < 16; i++) Put(best[i], i == 0 ? 3 : 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt128LittleEndian(to, bits);
    }

    readonly record struct Int4(int X, int Y, int Z, int W) { public Vector4 V => new(X, Y, Z, W); }

    /// <summary>Both ends on the grid the card has: seven bits each and one last bit that all four channels share.</summary>
    static (Int4, Int4) Ends(Vector4 a, Vector4 b)
    {
        static Int4 Round(Vector4 v)
        {
            v = Vector4.Clamp(v, Vector4.Zero, new(255));
            Int4 made = default; float least = float.MaxValue;
            for (int bit = 0; bit < 2; bit++)
            {
                int R(float c) => Math.Clamp((int)((c - bit) / 2 + 0.5f), 0, 127) * 2 + bit;
                var n = new Int4(R(v.X), R(v.Y), R(v.Z), R(v.W));
                // a picture that is solid everywhere has to stay solid
                float e = (n.V - v).LengthSquared() + (v.W >= 254.5f && n.W != 255 ? 4 : 0);
                if (e < least) (least, made) = (e, n);
            }
            return made;
        }
        return (Round(a), Round(b));
    }

    static float Fit(ReadOnlySpan<Vector4> p, (Int4 a, Int4 b) ends, Span<int> index)
    {
        Vector4 a = ends.a.V, d = ends.b.V - a;
        float length = d.LengthSquared(), sum = 0;
        for (int i = 0; i < 16; i++)
        {
            float t = length > 0 ? Math.Clamp(Vector4.Dot(p[i] - a, d) / length, 0, 1) : 0;
            int k = (int)(t * 15 + 0.5f);
            var from = a - p[i];
            float Off(int s) => (from + d * (Steps[s] / 64f)).LengthSquared();
            float e = Off(k);
            if (k > 0 && Off(k - 1) is var less && less < e) (k, e) = (k - 1, less);
            else if (k < 15 && Off(k + 1) is var more && more < e) (k, e) = (k + 1, more);
            index[i] = k; sum += e;
        }
        return sum;
    }

    /// <summary>One channel of BC5: two ends and eight steps.</summary>
    static void One(ReadOnlySpan<Vector4> p, int channel, Span<byte> to)
    {
        float lo = 255, hi = 0;
        foreach (var v in p) { lo = MathF.Min(lo, v[channel]); hi = MathF.Max(hi, v[channel]); }
        to[0] = (byte)hi; to[1] = (byte)lo;
        ulong bits = 0;
        if (hi > lo)
            for (int i = 0; i < 16; i++)
            {
                int k = (int)((hi - p[i][channel]) / (hi - lo) * 7 + 0.5f);        // 0 is the first end, 7 the second
                bits |= (ulong)(k == 0 ? 0 : k == 7 ? 1 : k + 1) << 3 * i;
            }
        for (int i = 0; i < 6; i++) to[2 + i] = (byte)(bits >> 8 * i);
    }
}
