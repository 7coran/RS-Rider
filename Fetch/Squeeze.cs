using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ZstdSharp;

namespace Rider.Fetch;

/// <summary>
/// Packs (Engine/Core/Pack.cs) made small for the way to the player and put together again bit for bit. Shapes, BC7 and BC5 blocks, clips and settled light are
/// told number by number from what is already known beside them, through an adaptive range coder; all else goes through Brotli. The sections are packed again with
/// the baker's own zstd level, which gives the identical file: the caller compares its SHA-256.
/// Every model is written once and runs both ways: it hands a number to the coder, which writes it or fills it in.
/// </summary>
public static partial class Squeeze
{
    const int Level = 9;

    // ---------------------------------------------------------------- the coder

    /// <summary>Binary range coder. A chance is two 16-bit guesses in one number, one quick to learn and one slow; their mean is used.</summary>
    sealed class Coder
    {
        readonly bool _write; byte[] _b; int _at; readonly int _end; uint _lo, _hi = uint.MaxValue, _x;
        public Coder() { _write = true; _b = new byte[1 << 16]; }
        public Coder(byte[] from, int at, int count) { _b = from; _at = at; _end = at + count; for (int i = 0; i < 4; i++) _x = _x << 8 | Next(); }
        public bool Writes => _write;
        uint Next() => _at < _end ? _b[_at++] : 0u;
        void Put(byte v) { if (_at == _b.Length) Array.Resize(ref _b, _at * 2); _b[_at++] = v; }
        bool _done;
        public ReadOnlySpan<byte> Done() { if (!_done) for (int i = 0; i < 4; i++) Put((byte)(_lo >> 24 - 8 * i)); _done = true; return _b.AsSpan(0, _at); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Bit(ref uint chance, int bit)
        {
            uint c = chance, quick = c & 0xffff, slow = c >> 16, p = (quick + slow >> 1) | 32;
            uint mid = _lo + (uint)((ulong)(_hi - _lo) * p >> 16);
            if (!_write) bit = _x <= mid ? 1 : 0;
            if (bit != 0) { _hi = mid; quick += (65535 - quick) >> 4; slow += (65535 - slow) >> 6; } else { _lo = mid + 1; quick -= quick >> 4; slow -= slow >> 6; }
            chance = slow << 16 | quick;
            while (((_lo ^ _hi) & 0xff000000) == 0)
            {
                if (_write) Put((byte)(_hi >> 24)); else _x = _x << 8 | Next();
                _lo <<= 8; _hi = _hi << 8 | 255;
            }
            return bit;
        }
    }

    static uint[] Chances(int n) { var a = new uint[n]; Array.Fill(a, 0x80008000u); return a; }

    /// <summary>A number of so many bits, the highest first, each bit with a chance of its own.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Tree(Coder c, ref uint chances, int bits, int v)
    {
        int node = 1;
        for (int i = bits - 1; i >= 0; i--) node = node << 1 | c.Bit(ref Unsafe.Add(ref chances, node), v >> i & 1);
        return node - (1 << bits);
    }

    /// <summary>Numbers of any size, small ones cheap: how many bits, the sign, then the bits, of which the first three are learnt.</summary>
    sealed class Numbers(int ways)
    {
        const int One = 640;
        readonly uint[] _c = Chances(ways * One);
        public int Code(Coder c, int way, int v)
        {
            ref uint t = ref _c[way * One];
            uint size = (uint)(v < 0 ? -(long)v : v);
            int bits = 32 - BitOperations.LeadingZeroCount(size), node = 1;
            // sizes stand in a row: is it 0, is it 1, ...
            int k = 0;
            while (k < 32 && c.Bit(ref Unsafe.Add(ref t, k), bits > k ? 1 : 0) != 0) k++;
            if (k == 0) return 0;
            int minus = c.Bit(ref Unsafe.Add(ref t, 40 + k), v < 0 ? 1 : 0);
            uint got = 1;
            for (int i = k - 2, n = 0; i >= 0; i--, n++)
            {
                int bit = (int)(size >> i & 1);
                bit = n < 3 ? c.Bit(ref Unsafe.Add(ref t, 80 + k * 8 + node), bit) : c.Bit(ref Unsafe.Add(ref t, 344 + k * 8 + Math.Min(n - 3, 7)), bit);
                if (n < 3) node = node << 1 | bit;
                got = got << 1 | (uint)bit;
            }
            return minus != 0 ? (int)(0u - got) : (int)got;
        }
    }

    static int Size(int v) => 32 - BitOperations.LeadingZeroCount((uint)Math.Abs(v));

    // ---------------------------------------------------------------- settled light: a box of numbers, every layer 32 spots high

    static int Middle(int a, int b, int corner) => corner >= Math.Max(a, b) ? Math.Min(a, b) : corner <= Math.Min(a, b) ? Math.Max(a, b) : a + b - corner;

    /// <summary>An hour of light: how much from all around (11, 11 and 10 bits a spot), then for red, green and blue the side it comes from (three signed bytes), which are much alike.</summary>
    static void Light(Coder c, Span<uint> all, int wide, int high)
    {
        var numbers = new Numbers(12 * 256); int spots = all.Length / 4, row = wide * high;
        var known = new int[12][]; for (int f = 0; f < 12; f++) known[f] = System.Buffers.ArrayPool<int>.Shared.Rent(spots);
        Span<int> off = stackalloc int[12];
        for (int i = 0; i < spots; i++)
        {
            int x = i % wide, y = i / wide % high, z = i / row;
            int left = x > 0 ? i - 1 : z > 0 ? i - row : y > 0 ? i - wide : -1, back = z > 0 ? i - row : left, under = y > 0 ? i - wide : left;
            int lb = x > 0 && z > 0 ? i - row - 1 : back, lu = x > 0 && y > 0 ? i - wide - 1 : under, bu = z > 0 && y > 0 ? i - row - wide : under;
            for (int part = 0, f = 0; part < 4; part++)
            {
                uint now = all[part * spots + i], made = 0;
                for (int k = 0; k < 3; k++, f++)
                {
                    var a = known[f]; int l = 0, b = 0, u = 0, m = 0, n = 0, o = 0;
                    if (left >= 0) (l, b, u, m, n, o) = (a[left], a[back], a[under], a[lb], a[lu], a[bu]);
                    int ends = Middle(l, b, m), busy = Math.Abs(l - m) + Math.Abs(b - m) + (Math.Abs(u - n) + Math.Abs(u - o) >> 1);
                    int guess = busy < 3 ? ends : (ends * 2 + Middle(l, u, n) + Middle(b, u, o) + 2) >> 2;
                    // what the fields told before were off by, this one is likely off by too
                    int same = f switch { 1 => off[0], 2 => off[1] >> 1, >= 9 => off[f - 3] + off[f - 6] >> 1, >= 6 => off[f - 3], _ => 0 }, near = f is > 3 and < 6 ? off[f - 1] : same;
                    int size = Size(busy), way = (f * 16 + Math.Min(size * 2 + (busy >> Math.Max(size - 2, 0) == 3 ? 1 : 0), 15)) * 16 + Math.Min(Size(near), 5) + (f >= 9 ? 6 * Math.Min(Size(off[f - 3] - off[f - 6]), 1) : f == 2 ? 6 * Math.Min(Size(off[0]), 1) : 0);
                    int shift = part == 0 ? k * 11 : k * 8, mask = part > 0 ? 255 : k < 2 ? 2047 : 1023, value = (int)(now >> shift) & mask; if (part > 0) value = (sbyte)value;
                    value = guess + same + numbers.Code(c, way, value - guess - same);
                    a[i] = value; off[f] = value - guess; made |= (uint)(value & mask) << shift;
                }
                all[part * spots + i] = made;
            }
        }
        foreach (var a in known) System.Buffers.ArrayPool<int>.Shared.Return(a);
    }

    // ---------------------------------------------------------------- blocks the card reads

    static ReadOnlySpan<byte> Weights => [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>What a run of pictures of one kind teaches the coder.</summary>
    sealed class Painter
    {
        public readonly uint[] Known = Chances(512 * 24), Raw = Chances(256), Kind = Chances(4), Low = Chances(64), Index = Chances(3 * 2048);
        public readonly Numbers Ends = new(2 * 8 * 128);
        public int Last;
    }

    /// <summary>One size of a picture: BC7 in its mode 6 (the baker makes no other; one that is stands in full) or BC5, blocks of 16 bytes in rows.</summary>
    static void Blocks(Coder c, Painter p, Span<byte> data, int wide, bool seven)
    {
        var b = MemoryMarshal.Cast<byte, (ulong Lo, ulong Hi)>(data); int across = wide * 4;
        var dots = new byte[b.Length / wide * wide * 64 + 64 * wide]; int span = Math.Max(BitOperations.Log2((uint)b.Length + 1) + 1, 8); var beside = new int[1 << span]; var below = new int[1 << span]; var ends = new int[b.Length * 8];
        int Place((ulong Lo, ulong Hi) v) { ulong h = (v.Lo ^ BitOperations.RotateLeft(v.Hi, 29)) * 0x9E3779B97F4A7C15 + v.Hi; return (int)((h ^ h >> 32) * 0xC2B2AE3D27D4EB4F >> 64 - span); }
        Span<int> e = stackalloc int[8], palette = stackalloc int[64], d = stackalloc int[4], from = stackalloc int[4];
        for (int i = 0; i < b.Length; i++)
        {
            int x = i % wide, y = i / wide; var now = b[i]; (ulong Lo, ulong Hi) left = i > 0 ? b[i - 1] : default, up = y > 0 ? b[i - wide] : left, again = up, under = up;
            if (i > 0) { ref int at = ref beside[Place(left)]; if (at > 0) again = b[at]; at = i; }
            if (y > 0) { ref int at = ref below[Place(up)]; if (at > 0) under = b[at]; at = i; }
            // the same block as one before: the one to the left, the one above, or what stood beside the left one or under the upper one the last time
            int known = now == again ? 1 : now == under ? 2 : now == up ? 3 : now == left ? 4 : 0;
            known = Tree(c, ref p.Known[(p.Last & 511) * 24 + (again == under ? 8 : left == up ? 16 : 0)], 3, known); p.Last = p.Last << 3 | known;
            int o = (y * 4 * across + x * 4) * 4;
            if (known > 0)
                b[i] = now = known switch { 1 => again, 2 => under, 3 => up, _ => left };
            bool six = seven && ((uint)now.Lo & 127) == 64;
            if (known == 0 && seven) six = c.Bit(ref p.Kind[0], six ? 1 : 0) != 0;
            if (seven && !six)
            {
                if (known == 0) { for (int k = 0; k < 16; k++) data[i * 16 + k] = (byte)Tree(c, ref p.Raw[0], 8, data[i * 16 + k]); now = b[i]; }
                continue;
            }
            int fields = seven ? 4 : 2, el = x > 0 ? (i - 1) * 8 : y > 0 ? (i - wide) * 8 : -1, eu = y > 0 ? (i - wide) * 8 : el;
            if (seven) for (int k = 0; k < 8; k++) e[k] = k == 7 ? (int)(now.Lo >> 56) & 127 : (int)(now.Lo >> 7 + 7 * k) & 127;
            else for (int k = 0; k < 4; k++) { int q = k & 1, g = k >> 1; e[g * 2 + q] = (int)((g == 0 ? now.Lo : now.Hi) >> 8 * q) & 255; }
            int low = seven ? (int)(now.Lo >> 63) | (int)(now.Hi & 1) << 1 : 0;
            if (known == 0)
            {
                int off = 0, wideness = 0;
                for (int f = 0; f < fields; f++)
                    for (int q = 0; q < 2; q++)
                    {
                        int l = el < 0 ? 64 : ends[el + f * 2 + q], u = eu < 0 ? l : ends[eu + f * 2 + q], guess = l + u >> 1, way = (f * 2 + q) * 128 + Math.Min(Size(l - u), 7) * 8;
                        if (seven && f > 0) guess = Math.Clamp(guess + (q == 0 ? off : 0), 0, 127);
                        if (q == 1) { int ls = el < 0 ? 0 : ends[el + f * 2 + 1] - ends[el + f * 2]; guess = seven ? f == 0 ? e[0] : e[f * 2] + wideness : guess; way = (f * 2 + 1) * 128 + Math.Min(Size(ls), 7) * 8 + Math.Min(Size(wideness), 7); }
                        else way += Math.Min(Size(off), 7);
                        e[f * 2 + q] = guess + p.Ends.Code(c, way + (seven ? 0 : 1024), e[f * 2 + q] - guess);
                        if (q == 0) off = seven ? e[f * 2] - (l + u >> 1) : 0; else wideness = e[f * 2 + 1] - e[f * 2];
                    }
                if (seven) low = Tree(c, ref p.Low[0], 2, low);
            }
            for (int k = 0; k < fields * 2; k++) ends[i * 8 + k] = e[k];
            ulong made0 = 0, made1 = 0;
            if (seven)
            {
                int dd = 0;
                for (int f = 0; f < 4; f++) { from[f] = e[f * 2] << 1 | low & 1; d[f] = (e[f * 2 + 1] << 1 | low >> 1) - from[f]; dd += d[f] * d[f]; }
                for (int w = 0; w < 16; w++) for (int f = 0; f < 4; f++) palette[w * 4 + f] = from[f] + (d[f] * Weights[w] + 32 >> 6);
                int scale = dd > 0 ? (15 << 16) / dd : 0; ulong bits = now.Hi >> 1;
                for (int k = 0, at = 0; k < 16; k++)
                {
                    int s = o + ((k >> 2) * across + (k & 3)) * 4, n = k == 0 ? 3 : 4, v = (int)(bits >> at) & (1 << n) - 1;
                    if (known == 0)
                    {
                        int l = x > 0 || (k & 3) > 0 ? s - 4 : -1, u = y > 0 || k > 3 ? s - across * 4 : l; if (l < 0) l = u; int m = l >= 0 && u >= 0 && s - across * 4 - 4 >= 0 && l != u ? s - across * 4 - 4 : l, a = 0, z = 0;
                        if (l >= 0) for (int f = 0; f < 4; f++) { a += (dots[l + f] + dots[u + f] - 2 * from[f]) * d[f]; z += (dots[l + f] - dots[u + f]) * d[f]; }
                        int guess = l < 0 ? 0 : Math.Clamp((int)((long)a * scale + 65536 >> 17), 0, 15), apart = l < 0 ? 3 : Math.Min(Size((int)((long)z * scale >> 16)), 3);
                        v = Tree(c, ref p.Index[(k == 0 ? 0 : 1) * 2048 + (apart * 16 + guess) * 16], n, v);
                    }
                    made1 |= (ulong)v << at; at += n; palette.Slice(v * 4, 4).CopyTo(e);
                    dots[s] = (byte)e[0]; dots[s + 1] = (byte)e[1]; dots[s + 2] = (byte)e[2]; dots[s + 3] = (byte)e[3];
                }
                if (known == 0)
                {
                    made0 = 64; for (int k = 0; k < 8; k++) made0 |= (ulong)ends[i * 8 + k] << 7 + 7 * k;
                    b[i] = (made0 | (ulong)(low & 1) << 63, made1 << 1 | (ulong)(low >> 1));
                }
                continue;
            }
            for (int f = 0; f < 2; f++)
            {
                int e0 = e[f * 2], e1 = e[f * 2 + 1]; ulong bits = (f == 0 ? now.Lo : now.Hi) >> 16, made = 0; Span<int> of = palette[..8];
                of[0] = e0; of[1] = e1; if (e0 > e1) for (int k = 1; k < 7; k++) of[k + 1] = ((7 - k) * e0 + k * e1) / 7; else { for (int k = 1; k < 5; k++) of[k + 1] = ((5 - k) * e0 + k * e1) / 5; of[6] = 0; of[7] = 255; }
                for (int k = 0; k < 16; k++)
                {
                    int s = o + ((k >> 2) * across + (k & 3)) * 4 + f, v = (int)(bits >> k * 3) & 7;
                    if (known == 0)
                    {
                        int l = x > 0 || (k & 3) > 0 ? dots[s - 4] : -1, u = y > 0 || k > 3 ? dots[s - across * 4] : l; if (l < 0) l = u;
                        int want = l + u >> 1, best = 0, least = 999; if (l >= 0) for (int q = 0; q < 8; q++) { int far = Math.Abs(of[q] - want); if (far < least) (least, best) = (far, q); }
                        int step = Math.Max(Math.Abs(e0 - e1) / 7, 1), apart = l < 0 ? 7 : Math.Min(Math.Abs(l - u) / step, 6);
                        v = Tree(c, ref p.Index[2048 * 2 + (apart * 8 + best) * 16], 3, v);
                    }
                    made |= (ulong)v << k * 3; dots[s] = (byte)of[v];
                }
                if (known == 0) { made = made << 16 | (uint)e1 << 8 | (uint)e0; if (f == 0) made0 = made; else made1 = made; }
            }
            if (known == 0) b[i] = (made0, made1);
        }
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>What the shapes of one file have shown so far. Finer levels come first: most corners of a coarser one stood in them already.</summary>
    sealed class Shaper
    {
        public readonly Numbers Counts = new(16), Tri = new(3 * 64), Far = new(16), Grid = new(3 * 256), Rest = new(6 * 32), Half = new(6 * 32), Turn = new(2 * 128), Uv = new(2 * 256), Few = new(16), Other = new(64);
        public readonly uint[] Next = Chances(3 * 1024 * 16), Kind = Chances(512 * 4), Axis = Chances(3 * 1024 * 8), Facing = Chances(64 * 6 * 8), Pic = Chances(2 * 8192), Bytes = Chances(3 * 4 * 256 * 256), Same = Chances(256), Near = Chances(1024 * 32), Loose = Chances(6 * 3 * 4), Flag = Chances(80);
        public readonly List<Corner> All = [];
        public readonly Dictionary<(uint, uint, uint), int> Where = [];
        public readonly Dictionary<(uint, uint, uint), int> AfterPic = [], AfterTurn = [];
        public readonly Dictionary<Vector3, int> AfterStep = [];
        public readonly uint[] Alike = new uint[1 << 18], Turns = new uint[16];
        public readonly int[] WasStep = new int[8];
        public readonly uint[] Hit = Chances(16);
        public readonly Numbers Step = new(8);
        public bool Missed;
        public int Echo, Pointer, WasKind, WasFacing, WasPic, WasLoose, WasBack, WasFar, WasAxis, WasTurn, WasSame;
    }
    struct Corner { public uint X, Y, Z, N, U, V; }
    struct Cut { public uint X, Y, Z, R, AX, AY, AZ, Off, Corners, Triangles, Counts, Bones; }

    /// <summary>A float as steps of a grid most coordinates lie on, and how far beyond the last step it is, counted in floats.</summary>
    static (int step, int rest) Split(uint bits, float grid)
    {
        float v = BitConverter.UInt32BitsToSingle(bits & 0x7fffffff); int step = (int)(v * grid), rest = (int)((bits & 0x7fffffff) - BitConverter.SingleToUInt32Bits(step / grid));
        return ((bits >> 31) != 0 ? ~step : step, rest);
    }
    static uint Joined(int step, int rest, float grid) => step < 0 ? BitConverter.SingleToUInt32Bits(~step / grid) + (uint)rest | 0x80000000 : BitConverter.SingleToUInt32Bits(step / grid) + (uint)rest;
    static bool Plain(uint bits) => (bits & 0x7fffffff) < 0x48800000;       // under 262144, and a number

    static uint Loose(Coder c, Shaper s, int axis, uint v, uint near, float grid, Numbers steps, int kinds)
    {
        var (a, ra) = Split(v, grid); var (b, _) = Split(near, grid);
        ref int was = ref s.WasStep[axis]; int off = steps.Code(c, kinds * (axis % 3) + Math.Min(Size(was), 15), a - b); was = off; a = b + off;
        int loose = Tree(c, ref s.Loose[(axis * 3 + s.WasLoose) * 4], 2, ra == 0 ? 0 : (v & 8191) == 0 ? 1 : 2); s.WasLoose = loose;
        if (loose == 1) { int low = (int)(BitConverter.SingleToUInt32Bits((a < 0 ? ~a : a) / grid) >> 13); ra = (s.Half.Code(c, axis * 32 + Math.Min(Size(a), 31), (int)((v & 0x7fffffff) >> 13) - low) + low << 13) - (int)BitConverter.SingleToUInt32Bits((a < 0 ? ~a : a) / grid); }
        else ra = loose == 0 ? 0 : s.Rest.Code(c, axis * 32 + Math.Min(Size(a), 31), ra - 1) + 1;
        return Joined(a, ra, grid);
    }

    /// <summary>One level: its triangles, then places, facings and picture places corner by corner. The clusters' own lists follow from those.</summary>
    static int[] Shape(Coder c, Shaper s, Span<Corner> corners, Span<uint> tris)
    {
        // triangles: which corner comes next, counted from what stood just before
        Span<int> near = stackalloc int[8]; int top = -1, last = -1, was = 0; near.Clear();
        for (int i = 0; i < tris.Length; i++)
        {
            int k = i % 3, v = (int)tris[i], hit = 0;
            // the next one in a row, a new one, or one of the last two triangles'
            near[0] = last + 1; near[1] = top + 1; for (int q = 0; q < 6; q++) near[2 + q] = i - 1 - q - k >= 0 ? (int)tris[i - 1 - q - k] : -1;
            if (k == 2) near[7] = -1;
            for (; hit < 8 && near[hit] != v; hit++) ;
            hit = Tree(c, ref s.Next[(k * 1024 + (was & 511) * 2 + (last == top ? 1 : 0)) * 16], 4, hit);
            if (hit == 8) v = last + s.Tri.Code(c, k * 64 + Math.Min(was & 7, 7) * 8 + (i > 3 ? 1 : 0), v - last); else v = near[hit];
            was = was << 3 | Math.Min(hit, 7); tris[i] = (uint)v; last = v; top = Math.Max(top, v);
        }
        // the first triangle of each corner, for its facing
        var first = new int[corners.Length]; Array.Fill(first, -1); for (int i = tris.Length - 1; i >= 0; i--) if (tris[i] < corners.Length) first[tris[i]] = i / 3;
        int start = s.All.Count; s.Echo = 0; var like = new int[corners.Length];
        for (int i = 0; i < corners.Length; i++)
        {
            ref var v = ref corners[i]; int at = start + i, kind = 0, from = -1;
            if (c.Writes && s.Where.TryGetValue((v.X, v.Y, v.Z), out from)) 
            {
                // close by, or on from where the last one was found that wasn't
                kind = at - from < 32 ? 1 : 2;
                if (kind == 2) for (int q = 0; q < 64; q++) { int p = s.Pointer + (q >> 1 ^ -(q & 1)); if (p >= 0 && p < at && s.All[p].X == v.X && s.All[p].Y == v.Y && s.All[p].Z == v.Z) { from = p; break; } }
            }
            else if (c.Writes) from = -1;
            kind = Tree(c, ref s.Kind[(s.WasKind & 255) * 4], 2, kind); s.WasKind = s.WasKind << 2 | kind;
            if (kind == 1) { int d = Tree(c, ref s.Near[(s.WasBack & 1023) * 32], 5, at - from); s.WasBack = s.WasBack << 5 | d; from = at - d; } else if (kind == 2) { from = s.Pointer + s.Far.Code(c, Math.Min(Size(s.WasFar), 15), from - s.Pointer); s.WasFar = from - s.Pointer; s.Pointer = from + 1; }
            if (kind > 0) (v.X, v.Y, v.Z) = (s.All[from].X, s.All[from].Y, s.All[from].Z);
            else
            {
                Corner a = at > 0 ? s.All[at - 1] : default, b = at > 1 ? s.All[at - 2] : a, d = at > 2 ? s.All[at - 3] : a;
                // the same thing stands elsewhere too: the step from the corner before is then one that was taken before
                var way = Less(At(a), At(b)); ref int again = ref CollectionsMarshal.GetValueRefOrAddDefault(s.AfterStep, way, out bool there); Vector3 echo = At(a), more = there && again > 0 ? Less(At(s.All[again + 1]), At(s.All[again])) : default; again = at - 1; echo = new(echo.X + more.X, echo.Y + more.Y, echo.Z + more.Z);
                v.X = One(0, v.X, a.X, b.X, d.X, B(echo.X)); v.Y = One(1, v.Y, a.Y, b.Y, d.Y, B(echo.Y)); v.Z = One(2, v.Z, a.Z, b.Z, d.Z, B(echo.Z));
                static uint B(float v) => Plain(BitConverter.SingleToUInt32Bits(v)) ? BitConverter.SingleToUInt32Bits(v) : 0;
                uint One(int axis, uint v, uint a, uint b, uint d, uint echo)
                {
                    int same = v == a ? 1 : v == echo ? 4 : v == b ? 2 : v == d ? 3 : 0; ref int w = ref s.WasAxis; same = Tree(c, ref s.Axis[(axis * 1024 + (w & 511) * 2 + (there ? 1 : 0)) * 8], 3, same); w = w << 3 | same;
                    return same switch { 1 => a, 2 => b, 3 => d, 4 => echo, _ => Loose(c, s, axis, v, a, 512, s.Grid, 256) };
                }
            }
            s.Where[(v.X, v.Y, v.Z)] = at; like[i] = from; s.All.Add(v);
        }
        for (int i = 0; i < corners.Length; i++)
        {
            ref var v = ref corners[i]; int at = start + i, from = like[i];
            uint a = at > 0 ? s.All[at - 1].N : 0, same = from >= 0 ? s.All[from].N : a, b = at > 1 ? s.All[at - 2].N : a, face = 0; int kind = 0;
            ref int again = ref CollectionsMarshal.GetValueRefOrAddDefault(s.AfterTurn, (a, b, 0u), out bool there); if (s.Echo > 0 && s.Echo + 1 < at && s.All[s.Echo].N == a) s.Echo++; else s.Echo = there ? again : 0; again = at; uint echo = s.Echo > 0 ? s.All[s.Echo].N : b;
            // and what the last triangle that looked about the same way had
            if (first[i] >= 0) face = Face(corners, tris, first[i]); ref uint alike = ref s.Alike[(((face & 0xffff) + 64 >> 7 & 511) << 9 | (face >> 16) + 64 >> 7 & 511) & 0x3ffff]; uint seen = alike;
            if (c.Writes) { kind = v.N == a ? 1 : v.N == same ? 2 : v.N == b ? 3 : 0; if (kind == 0) { if (v.N == echo) kind = 4; if (kind == 0 && v.N == seen) kind = 7; for (int q = 0; q < 2 && kind == 0; q++) if (s.Turns[q] == v.N) kind = 5 + q; } }
            // the corner before it in the same triangle, or in another one
            int together = i > 0 && first[i] == first[i - 1] ? 1 : 0, way = (((s.WasFacing & 63) * 2 + together) * 3 + (from < 0 ? 0 : from >= start ? 1 : 2)) * 8;
            kind = Tree(c, ref s.Facing[way], 3, kind); s.WasFacing = s.WasFacing << 3 | kind;
            if (kind == 0)
            {
                int dx = (short)v.N - (short)face, dy = (short)(v.N >> 16) - (short)(face >> 16);
                dx = s.Turn.Code(c, Math.Min(Size(s.WasTurn), 15), dx); dy = s.Turn.Code(c, 128 + Math.Min(Size(dx), 16), dy); s.WasTurn = dx;
                v.N = (ushort)(dx + (short)face) | (uint)(ushort)(dy + (short)(face >> 16)) << 16;
            }
            else v.N = kind switch { 1 => a, 2 => same, 3 => b, 4 => echo, 7 => seen, _ => s.Turns[kind - 5] };
            if (kind != 1) { int q = Math.Max(Array.IndexOf(s.Turns, v.N, 0, 4), 0); if (kind is 0 or 4) q = 3; for (; q > 0; q--) s.Turns[q] = s.Turns[q - 1]; s.Turns[0] = v.N; }
            CollectionsMarshal.AsSpan(s.All)[at].N = v.N; alike = v.N;
        }
        for (int i = 0; i < corners.Length; i++)
        {
            ref var v = ref corners[i]; int at = start + i, from = like[i];
            Corner a = at > 0 ? s.All[at - 1] : default, b = at > 1 ? s.All[at - 2] : a, d = at > 2 ? s.All[at - 3] : a, same = from >= 0 ? s.All[from] : a;
            ref int again = ref CollectionsMarshal.GetValueRefOrAddDefault(s.AfterPic, (a.U, a.V, b.U), out bool there); if (s.Echo > 0 && s.Echo + 1 < at && s.All[s.Echo].U == a.U && s.All[s.Echo].V == a.V) s.Echo++; else s.Echo = there ? again : 0; again = at;
            Corner echo = s.Echo > 0 ? s.All[s.Echo] : b; var (gu, gv) = Slide(v, a, b, d);
            v.U = One(0, v.U, a.U, b.U, d.U, same.U, echo.U, gu); v.V = One(1, v.V, a.V, b.V, d.V, same.V, echo.V, gv);
            CollectionsMarshal.AsSpan(s.All)[at] = v; like[i] = from >= start ? from - start : -1;
            uint One(int axis, uint v, uint a, uint b, uint d, uint same, uint echo, uint guess)
            {
                int kind = v == same && from >= 0 ? 4 : v == echo ? 5 : v == a ? 1 : v == b ? 2 : v == d ? 3 : 0;
                kind = Tree(c, ref s.Pic[((s.WasPic & 255) * 3 + (from < 0 ? 0 : from >= start ? 1 : 2)) * 8 + axis * 8192], 3, kind); s.WasPic = s.WasPic << 3 | kind;
                return kind switch { 1 => a, 2 => b, 3 => d, 4 => same, 5 => echo, _ => Loose(c, s, 3 + axis, v, guess, 4096, s.Uv, 256) };
            }
        }
        return like;
    }

    /// <summary>Where on the picture a corner lies if the picture goes on as it lies on the three corners before.</summary>
    static (uint, uint) Slide(in Corner v, in Corner a, in Corner b, in Corner c)
    {
        Vector3 p = Less(At(v), At(a)), x = Less(At(b), At(a)), y = Less(At(c), At(a)); float xx = Dot(x, x), xy = Dot(x, y), yy = Dot(y, y), px = Dot(p, x), py = Dot(p, y), all = xx * yy - xy * xy;
        if (!(all > 1e-6f * xx * yy)) return (a.U, a.V);
        float s = (yy * px - xy * py) / all, t = (xx * py - xy * px) / all; if (!(MathF.Abs(s) < 64 && MathF.Abs(t) < 64)) return (a.U, a.V);
        static float F(uint v) => BitConverter.UInt32BitsToSingle(v);
        float u = F(a.U) + (F(b.U) - F(a.U)) * s + (F(c.U) - F(a.U)) * t, w = F(a.V) + (F(b.V) - F(a.V)) * s + (F(c.V) - F(a.V)) * t; if (!(MathF.Abs(u) < 60000 && MathF.Abs(w) < 60000)) return (a.U, a.V);
        return (BitConverter.SingleToUInt32Bits(u), BitConverter.SingleToUInt32Bits(w));
    }
    static Vector3 Less(Vector3 a, Vector3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    static Vector3 At(in Corner c) => new(BitConverter.UInt32BitsToSingle(c.X), BitConverter.UInt32BitsToSingle(c.Y), BitConverter.UInt32BitsToSingle(c.Z));

    /// <summary>Which way a triangle looks, folded as the baker folds it. Plain sums only, which are the same on every machine.</summary>
    static uint Face(Span<Corner> corners, Span<uint> tris, int t)
    {
        Vector3 a = At(corners[(int)tris[t * 3]]), b = At(corners[(int)tris[t * 3 + 1]]), c = At(corners[(int)tris[t * 3 + 2]]);
        float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z, x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, all = MathF.Abs(x) + MathF.Abs(y) + MathF.Abs(z);
        if (!(all > 1e-30f)) return 0; x /= all; y /= all;
        if (z < 0) (x, y) = ((1 - MathF.Abs(y)) * (x >= 0 ? 1 : -1), (1 - MathF.Abs(x)) * (y >= 0 ? 1 : -1));
        return (ushort)(short)MathF.Round(x * 32767) | (uint)(ushort)(short)MathF.Round(y * 32767) << 16;
    }

    /// <summary>A level as Engine/Core/Model.cs writes it: ten lists, each with its count in front.</summary>
    static ReadOnlySpan<int> Wide => [24, 4, 4, 4, 8, 4, 48, 4, 4, 4];

    /// <summary>One section of levels. False, with nothing to be used, when it isn't laid out as the baker does it.</summary>
    static bool Levels(Coder c, Shaper s, Span<byte> data)
    {
        Span<int> n = stackalloc int[10], at = stackalloc int[10];
        for (int start = 0; start < data.Length;)
        {
            int end = start;
            if (c.Writes)
                for (int k = 0; k < 10; k++) { if (end + 4 > data.Length) return false; n[k] = BitConverter.ToInt32(data[end..]); if (n[k] < 0 || (long)n[k] * Wide[k] > data.Length - end - 4) return false; end += 4 + n[k] * Wide[k]; }
            for (int k = 0; k < 10; k++)
            {
                // how many clusters and triangles there are; most other lists have as many as there are corners, or none
                int guess = k switch { 1 => n[0] * 2, >= 2 and <= 5 => n[0], 9 => n[8] * 3, _ => 0 };
                int kind = c.Bit(ref s.Flag[32 + k], n[k] == guess ? 1 : 0) != 0 ? 1 : c.Bit(ref s.Flag[48 + k], n[k] == 0 ? 1 : 0) != 0 ? 2 : 0;
                n[k] = kind == 1 ? guess : kind == 2 ? 0 : s.Counts.Code(c, k, n[k]);
            }
            end = start; for (int k = 0; k < 10; k++) { BitConverter.TryWriteBytes(data[end..], n[k]); at[k] = end + 4; end += 4 + n[k] * Wide[k]; }
            Span<T> List<T>(Span<byte> data, int from, int count, int wide) where T : unmanaged => MemoryMarshal.Cast<byte, T>(data.Slice(from, count * wide));
            var corners = List<Corner>(data, at[0], n[0], 24); var cuts = List<Cut>(data, at[6], n[6], 48); var tris = List<uint>(data, at[9], n[9], 4); var own = List<uint>(data, at[7], n[7], 4); var local = List<uint>(data, at[8], n[8], 4);
            if (c.Writes)
            {
                foreach (ref var v in corners) if (!(Plain(v.X) && Plain(v.Y) && Plain(v.Z) && Plain(v.U) && Plain(v.V))) return false;
                foreach (uint t in tris) if (t >= n[0]) return false;
                if (n[9] != n[8] * 3) return false;
                uint all = 0; foreach (ref var k in cuts) { if (k.Triangles != all) return false; all += k.Counts >> 8; } if (all != n[8]) return false;
            }
            for (int k = 0, before = 0, sum = 0; k < cuts.Length; k++)
            {
                int many = Math.Min(124, n[8] - sum), v = many - (int)(cuts[k].Counts >> 8); v = s.Few.Code(c, Math.Min(Size(before), 7), v); before = v; if (!c.Writes) (cuts[k].Triangles, cuts[k].Counts) = ((uint)sum, (uint)(many - v) << 8); sum += many - v;
            }
            // the triangles come in the order their corners are numbered in, and then the way the clusters took them
            var row = new uint[tris.Length]; var turn = new int[n[8]];
            if (c.Writes)
            {
                var key = new ulong[n[8]]; for (int t = 0; t < key.Length; t++) { turn[t] = t; uint a = tris[t * 3], b = tris[t * 3 + 1], d = tris[t * 3 + 2]; key[t] = (ulong)Math.Max(a, Math.Max(b, d)) << 32 | Math.Min(a, Math.Min(b, d)); }
                var order = turn.OrderBy(t => key[t]).ToArray(); for (int t = 0; t < order.Length; t++) { turn[order[t]] = t; tris.Slice(order[t] * 3, 3).CopyTo(row.AsSpan(t * 3)); }
            }
            var like = Shape(c, s, corners, row); var same = Places(corners);
            Order(c, s, corners, row, same, cuts, turn); if (!c.Writes) for (int t = 0; t < turn.Length; t++) row.AsSpan(turn[t] * 3, 3).CopyTo(tris[(t * 3)..]);
            for (int k = 1; k < 6; k++)
            {
                var list = List<uint>(data, at[k], n[k] * Wide[k] / 4, 4); int step = k is 1 or 4 ? 2 : 1;
                for (int i = 0; i < list.Length; i++)
                {
                    uint a = i >= step ? list[i - step] : 0, b = like.Length > i / step && like[i / step] >= 0 ? list[like[i / step] * step + i % step] : a; ref int was = ref s.WasSame;
                    int hit = list[i] == a ? 1 : list[i] == b ? 2 : 0; hit = Tree(c, ref s.Same[((was & 15) * 2 + i % step) * 4], 2, hit); was = was << 2 | hit;
                    if (hit > 0) { list[i] = hit == 1 ? a : b; continue; }
                    uint made = 0; for (int q = 0; q < 4; q++) made |= (uint)Tree(c, ref s.Bytes[(((k == 2 ? 0 : i % step + 1) * 4 + q) * 256 + (int)(a >> 8 * q & 255)) * 256], 8, (int)(list[i] >> 8 * q) & 255) << 8 * q;
                    list[i] = made;
                }
            }
            if (!Clusters(c, s, corners, tris, same, cuts, own, local, List<uint>(data, at[1], n[1], 4))) return false;
            start = end;
        }
        return true;
    }

    /// <summary>For each corner the first one at its place: the baker's clusters count those as one.</summary>
    static uint[] Places(Span<Corner> corners)
    {
        var place = new Dictionary<(float, float, float), uint>(corners.Length); var same = new uint[corners.Length];
        for (int i = 0; i < same.Length; i++) { var v = At(corners[i]); same[i] = place.TryGetValue((v.X, v.Y, v.Z), out uint p) ? p : place[(v.X, v.Y, v.Z)] = (uint)i; }
        return same;
    }

    /// <summary>
    /// In which order the clusters took the triangles. meshoptimizer goes from neighbour to neighbour by rules that are followed here closely enough to guess most of them;
    /// a wrong guess costs a few bits and nothing else.
    /// </summary>
    static void Order(Coder c, Shaper s, Span<Corner> corners, Span<uint> tris, uint[] same, Span<Cut> cuts, Span<int> order)
    {
        int count = order.Length; if (count == 0) return;
        var middle = new Vector3[count]; var facing = new Vector3[count]; var live = new int[corners.Length]; var from = new int[corners.Length + 1]; float area = 0;
        for (int t = 0; t < count; t++)
        {
            Vector3 a = At(corners[(int)tris[t * 3]]), b = At(corners[(int)tris[t * 3 + 1]]), d = At(corners[(int)tris[t * 3 + 2]]), n = Cross(Less(b, a), Less(d, a)); float l = MathF.Sqrt(Dot(n, n)); area += l;
            middle[t] = new((a.X + b.X + d.X) / 3, (a.Y + b.Y + d.Y) / 3, (a.Z + b.Z + d.Z) / 3); facing[t] = l == 0 ? default : new(n.X / l, n.Y / l, n.Z / l);
            for (int k = 0; k < 3; k++) live[same[tris[t * 3 + k]]]++;
        }
        for (int i = 0; i < live.Length; i++) from[i + 1] = from[i] + live[i];
        var beside = new int[count * 3]; var fill = from.AsSpan(0, live.Length).ToArray(); for (int t = 0; t < count; t++) for (int k = 0; k < 3; k++) beside[fill[same[tris[t * 3 + k]]]++] = t;
        float wide = MathF.Sqrt(area / count * 0.5f * 124) * 0.5f; var inside = new int[corners.Length]; Array.Fill(inside, -1); var done = new bool[count]; Span<int> own = stackalloc int[400]; int last = 0, lowest = 0, at = 0;
        for (int k = 0; k < cuts.Length; k++)
        {
            int many = (int)(cuts[k].Counts >> 8), have = 0; Vector3 mid = default, look = default;
            for (int i = 0; i < many; i++, at++)
            {
                int best = -1, rank = 5; float least = float.MaxValue;
                if (i > 0)
                {
                    float l = MathF.Sqrt(Dot(look, look)), one = 1f / i; Vector3 centre = new(mid.X * one, mid.Y * one, mid.Z * one), axis = l == 0 ? default : new(look.X / l, look.Y / l, look.Z / l);
                    for (int q = 0; q < have; q++)
                        for (int v = own[q], j = from[v], e = j + live[v]; j < e; j++)
                        {
                            int t = beside[j]; uint a = same[tris[t * 3]], b = same[tris[t * 3 + 1]], d = same[tris[t * 3 + 2]]; int extra = (inside[a] != k ? 1 : 0) + (inside[b] != k ? 1 : 0) + (inside[d] != k ? 1 : 0), la = live[a], lb = live[b], ld = live[d];
                            int now = extra == 0 ? 0 : la == 1 || lb == 1 || ld == 1 ? 1 : (la == 2 ? 1 : 0) + (lb == 2 ? 1 : 0) + (ld == 2 ? 1 : 0) >= 2 ? 1 + extra : 2 + extra; if (now > rank) continue;
                            var off = Less(middle[t], centre); float score = (1 + MathF.Sqrt(Dot(off, off)) / wide * (1 - 0.35f)) * MathF.Max(1 - Dot(facing[t], axis) * 0.35f, 1e-3f);
                            if (now < rank || score < least) (best, rank, least) = (t, now, score);
                        }
                }
                if (best < 0) { while (lowest < count && done[lowest]) lowest++; best = last + 1 < count && !done[last + 1] ? last + 1 : lowest; rank = i == 0 ? 6 : 5; }
                int hit = c.Bit(ref s.Hit[rank * 2 + (s.Missed ? 1 : 0)], order[at] == best ? 1 : 0), take = hit != 0 ? best : best + s.Step.Code(c, Math.Min(rank, 6), order[at] - best); s.Missed = hit == 0; order[at] = last = take; if ((uint)take >= (uint)count) throw new InvalidDataException("Damaged"); done[take] = true;
                for (int q = 0; q < 3; q++)
                {
                    int v = (int)same[tris[take * 3 + q]]; if (inside[v] != k) { inside[v] = k; own[have++] = v; }
                    for (int j = from[v], e = j + live[v] - 1; j <= e; j++) if (beside[j] == take) { beside[j] = beside[e]; beside[e] = take; live[v]--; break; }
                }
                mid = new(mid.X + middle[take].X, mid.Y + middle[take].Y, mid.Z + middle[take].Z); look = new(look.X + facing[take].X, look.Y + facing[take].Y, look.Z + facing[take].Z);
            }
        }
    }

    /// <summary>The clusters' own lists of corners, their triangles in those, and a sphere and a cone round each, worked out as the baker does. False when the baker had something else.</summary>
    static bool Clusters(Coder c, Shaper s, Span<Corner> corners, Span<uint> tris, uint[] same, Span<Cut> cuts, Span<uint> own, Span<uint> local, Span<uint> skin)
    {
        var mine = new int[corners.Length]; Array.Fill(mine, -1); int used = 0, t = 0;
        foreach (ref var k in cuts)
        {
            int first = used, many = (int)(k.Counts >> 8), from = t;
            for (int i = 0; i < many; i++, t++)
            {
                uint made = 0;
                for (int q = 0; q < 3; q++) { uint v = same[tris[t * 3 + q]]; if (mine[v] < first) { mine[v] = used; if (used >= own.Length || c.Writes && own[used] != v) return false; own[used++] = v; } made |= (uint)(mine[v] - first) << 8 * q; }
                if (c.Writes && local[t] != made) return false; local[t] = made;
            }
            var cut = Measure(corners, own[first..used], local.Slice(from, many)); (cut.Corners, cut.Triangles, cut.Counts, cut.Bones) = ((uint)first, (uint)from, (uint)(used - first | many << 8), Bones(own[first..used], skin));
            if (c.Writes && (k.Corners, k.Counts, k.Bones) != (cut.Corners, cut.Counts, cut.Bones)) return false;
            var a = MemoryMarshal.Cast<Cut, uint>(new Span<Cut>(ref k)); var b = MemoryMarshal.Cast<Cut, uint>(new Span<Cut>(ref cut));
            for (int q = 0; q < 8; q++) if (c.Bit(ref s.Flag[24 + q], a[q] == b[q] ? 1 : 0) == 0) b[q] += (uint)s.Other.Code(c, q, (int)(a[q] - b[q]));
            k = cut;
        }
        return used == own.Length;
    }

    static uint Bones(Span<uint> own, Span<uint> skin)
    {
        if (skin.Length == 0) return 0; var bones = new SortedSet<uint>();
        foreach (uint v in own) for (int b = 0; b < 32; b += 8) if ((skin[(int)v * 2 + 1] >> b & 255) != 0) bones.Add(skin[(int)v * 2] >> b & 255);
        uint pack = uint.MaxValue; if (bones.Count <= 4) { int b = 0; foreach (uint j in bones) { pack = pack & ~(255u << b) | j << b; b += 8; } }
        return pack;
    }

    static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    static Vector3 Cross(Vector3 a, Vector3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static Vector3 Unit(Vector3 v) { float l = MathF.Sqrt(Dot(v, v)); return new(v.X / l, v.Y / l, v.Z / l); }

    /// <summary>Shapes.Measure of the baker, number by number, so that every machine gets the same; what is off all the same is told.</summary>
    static Cut Measure(Span<Corner> corners, Span<uint> own, Span<uint> local)
    {
        if (own.Length == 0) return default;
        Vector3 lo = At(corners[(int)own[0]]), hi = lo, axis = default; foreach (uint v in own) { var p = At(corners[(int)v]); lo = new(MathF.Min(lo.X, p.X), MathF.Min(lo.Y, p.Y), MathF.Min(lo.Z, p.Z)); hi = new(MathF.Max(hi.X, p.X), MathF.Max(hi.Y, p.Y), MathF.Max(hi.Z, p.Z)); }
        Vector3 middle = new((lo.X + hi.X) / 2, (lo.Y + hi.Y) / 2, (lo.Z + hi.Z) / 2); float r = 0;
        foreach (uint v in own) { var p = At(corners[(int)v]); p = new(p.X - middle.X, p.Y - middle.Y, p.Z - middle.Z); r = MathF.Max(r, MathF.Sqrt(Dot(p, p))); }
        Span<Vector3> facing = stackalloc Vector3[local.Length <= 256 ? local.Length : 0]; if (local.Length > 256) return default;
        for (int t = 0; t < local.Length; t++)
        {
            uint p = local[t]; Vector3 a = At(corners[(int)own[(int)(p & 255)]]), b = At(corners[(int)own[(int)(p >> 8 & 255)]]), d = At(corners[(int)own[(int)(p >> 16 & 255)]]);
            var n = Cross(new(b.X - a.X, b.Y - a.Y, b.Z - a.Z), new(d.X - a.X, d.Y - a.Y, d.Z - a.Z)); facing[t] = Dot(n, n) > 0 ? Unit(n) : default;
            axis = new(axis.X + facing[t].X, axis.Y + facing[t].Y, axis.Z + facing[t].Z);
        }
        axis = Dot(axis, axis) > 1e-9f ? Unit(axis) : new(0, 1, 0); float narrow = 1; foreach (var n in facing) if (n.X != 0 || n.Y != 0 || n.Z != 0) narrow = MathF.Min(narrow, Dot(axis, n));
        static uint B(float v) => BitConverter.SingleToUInt32Bits(v);
        return new() { X = B(middle.X), Y = B(middle.Y), Z = B(middle.Z), R = B(r * 1.0001f + 1e-5f), AX = B(axis.X), AY = B(axis.Y), AZ = B(axis.Z), Off = B(narrow <= 0.1f ? 2 : MathF.Sqrt(1 - narrow * narrow) + 1e-3f) };
    }

    // ---------------------------------------------------------------- clips

    /// <summary>Seven floats a bone and picture: place and turn. Guessed from the pictures before; the last of a turn from the other three.</summary>
    static void Clips(Coder c, Span<uint> v, int bones)
    {
        var same = Chances(8 * 256); var off = new Numbers(8 * 33); var was = new byte[bones * 7]; int row = bones * 7; var bit = new int[row];
        static int Row(uint b) => (int)b < 0 ? (int)(0x80000000 - b) : (int)b;      // floats in their order as whole numbers
        static uint Bits(int r) => r < 0 ? 0x80000000 - (uint)r : (uint)r;
        for (int i = 0; i < v.Length; i++)
        {
            int k = i % row, f = k % 7; uint a = i >= row ? v[i - row] : 0; ref int h = ref bit[k]; float F(uint b) => BitConverter.UInt32BitsToSingle(b);
            uint guess = a; int way = f;
            if (f == 6) { float x = BitConverter.UInt32BitsToSingle(v[i - 3]), y = BitConverter.UInt32BitsToSingle(v[i - 2]), z = BitConverter.UInt32BitsToSingle(v[i - 1]), w = MathF.Sqrt(MathF.Max(1 - x * x - y * y - z * z, 0)); guess = BitConverter.SingleToUInt32Bits(w); }
            int still = c.Bit(ref same[f * 256 + (h & 15) * 8 + (f % 3 != 0 && f > 0 ? bit[k - 1] & 7 : 0)], v[i] == a ? 1 : 0); h = h << 1 | still;
            if (still != 0) { v[i] = a; continue; }
            if (f == 6) { int minus = c.Bit(ref same[7 * 256 + (int)(a >> 31)], (int)(v[i] >> 31)); guess |= (uint)minus << 31; }
            else if (i >= 2 * row && (h & 2) == 0) { float g = 2 * F(a) - F(v[i - 2 * row]); guess = BitConverter.SingleToUInt32Bits(g); }
            int d = off.Code(c, way * 33 + was[k], Row(v[i]) - Row(guess)); was[k] = (byte)Size(d); v[i] = Bits(Row(guess) + d);
        }
    }

    // ---------------------------------------------------------------- packs in, packs out

    enum Kind : byte { Rest, Shape, Colour, Numbers, Facing, Clips, Light }
    sealed class Part { public string Name = ""; public Kind Kind; public int Way; public byte[] Data = []; /* unpacked, and what it is in the pack once that is known */ public int Length; public byte[]? Packed; }

    /// <summary>
    /// One pack or a few small ones of a kind (alone they are too short to learn from) to one block, a pack of settled light to several. The blocks of a call belong together, and
    /// depend on nothing else. What can't be taken apart, or wouldn't come back to the last byte, goes as it is.
    /// </summary>
    public static byte[][] Encode(IReadOnlyList<byte[]> packs)
    {
        try
        {
            var made = Blocks(packs); var back = Decode([.. made.SelectMany(b => b)], 0, [.. made.Select(b => b.Length)], Environment.ProcessorCount);
            if (Enumerable.Range(0, packs.Count).All(i => back[i].AsSpan().SequenceEqual(packs[i]))) return made;
        }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException or ZstdException or System.Text.Json.JsonException or KeyNotFoundException) { }
        using var m = new MemoryStream(); using (var w = new BinaryWriter(m)) { w.Write((byte)0); w.Write(packs.Count); foreach (var p in packs) { w.Write(p.Length); w.Write(p); } }
        return [m.ToArray()];
    }

    static byte[][] Blocks(IReadOnlyList<byte[]> packs)
    {
        var parts = packs.Select(Open).ToArray();
        while (true)
        {
            var coder = new Coder(); var refused = Run(coder, parts);
            if (refused != null) { refused.Kind = Kind.Rest; continue; }
            using var head = new MemoryStream();
            using (var w = new BinaryWriter(head, Encoding.UTF8, true))
            {
                w.Write(parts.Length);
                foreach (var pack in parts) { w.Write(pack.Length); foreach (var p in pack) { w.Write(p.Name); w.Write((byte)p.Kind); w.Write(p.Way); w.Write(p.Data.Length); } }
                foreach (var pack in parts) foreach (var p in pack) if (p.Kind == Kind.Rest) w.Write(p.Data);
            }
            var small = new byte[BrotliEncoder.GetMaxCompressedLength((int)head.Length) + 64]; if (!BrotliEncoder.TryCompress(head.ToArray(), small, out int n, 11, 24)) throw new InvalidDataException();
            var first = new byte[9 + n + coder.Done().Length]; first[0] = 1; BinaryPrimitives.WriteInt32LittleEndian(first.AsSpan(1), (int)head.Length); BinaryPrimitives.WriteInt32LittleEndian(first.AsSpan(5), n);
            small.AsSpan(0, n).CopyTo(first.AsSpan(9)); coder.Done().CopyTo(first.AsSpan(9 + n));
            return [first, .. Slabs(parts).AsParallel().AsOrdered().Select(s => { var c = new Coder(); var v = Taken(s); Light(c, v, s.wide, s.high); return c.Done().ToArray(); })];
        }
    }

    /// <param name="b">The blocks one after the other, from <paramref name="at"/> on.</param><param name="width">On how many threads at once.</param>
    public static byte[][] Decode(byte[] b, int at, int[] blocks, int width)
    {
        using var r = new BinaryReader(new MemoryStream(b, at, blocks[0])); if (r.ReadByte() == 0) { var all = new byte[r.ReadInt32()][]; for (int i = 0; i < all.Length; i++) all[i] = r.ReadBytes(r.ReadInt32()); return all; }
        var head = new byte[r.ReadInt32()]; int n = r.ReadInt32(); if (!BrotliDecoder.TryDecompress(b.AsSpan(at + 9, n), head, out _)) throw new InvalidDataException("Damaged");
        using var h = new BinaryReader(new MemoryStream(head), Encoding.UTF8); var parts = new Part[h.ReadInt32()][];
        for (int i = 0; i < parts.Length; i++) { parts[i] = new Part[h.ReadInt32()]; for (int k = 0; k < parts[i].Length; k++) { var p = parts[i][k] = new() { Name = h.ReadString(), Kind = (Kind)h.ReadByte(), Way = h.ReadInt32(), Length = h.ReadInt32() }; if (p.Kind != Kind.Light) p.Data = new byte[p.Length]; } }
        foreach (var pack in parts) foreach (var p in pack) if (p.Kind == Kind.Rest) h.BaseStream.ReadExactly(p.Data);
        Run(new Coder(b, at + 9 + n, blocks[0] - 9 - n), parts);
        // settled light is 850 MB unpacked, so each hour of it is packed before the next one is begun
        var starts = new int[blocks.Length]; starts[0] = at; for (int i = 1; i < blocks.Length; i++) starts[i] = starts[i - 1] + blocks[i - 1]; int block = 1; var most = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(width, 1) };
        foreach (var hour in Slabs(parts).GroupBy(s => s.of[0]))
        {
            var slabs = hour.ToArray(); int first = block; block += slabs.Length; foreach (var p in slabs[0].of) p.Data = new byte[p.Length];
            Parallel.For(0, slabs.Length, most, i => { var s = slabs[i]; var v = new uint[s.spots * 4]; Light(new Coder(b, starts[first + i], blocks[first + i]), v, s.wide, s.high); for (int k = 0; k < 4; k++) MemoryMarshal.AsBytes(v.AsSpan(k * s.spots, s.spots)).CopyTo(s.of[k].Data.AsSpan(s.from * 4)); });
            Parallel.ForEach(slabs[0].of, most, Small);
        }
        return [.. parts.Select(p => Close(p, most))];
    }

    /// <summary>Everything that has a model, once through the coder. Backwards, so that the finest shapes come first. In writing: the first part whose model doesn't fit, or null.</summary>
    static Part? Run(Coder c, Part[][] packs)
    {
        var painters = new Dictionary<Kind, Painter>(); Shaper shaper;
        foreach (var pack in packs)
        {
            shaper = new();
            for (int i = pack.Length - 1; i >= 0; i--)
            {
                var p = pack[i];
                switch (p.Kind)
                {
                    case Kind.Shape: if (!Levels(c, shaper, p.Data)) return p; break;
                    case Kind.Colour or Kind.Numbers or Kind.Facing: if (!painters.TryGetValue(p.Kind, out var painter)) painters[p.Kind] = painter = new(); Blocks(c, painter, p.Data, p.Way, p.Kind != Kind.Facing); break;
                    case Kind.Clips: Clips(c, MemoryMarshal.Cast<byte, uint>(p.Data.AsSpan()), p.Way); break;
                }
            }
        }
        return null;
    }

    /// <summary>Light in pieces of about 16 MB: the four lists of an hour, some rows of each.</summary>
    static List<(Part[] of, int from, int spots, int wide, int high)> Slabs(Part[][] packs)
    {
        var all = new List<(Part[], int, int, int, int)>();
        foreach (var pack in packs)
            for (int i = 0; i + 3 < pack.Length; i++)
                if (pack[i].Kind == Kind.Light)
                {
                    int wide = pack[i].Way >> 12, high = pack[i].Way & 4095, row = wide * high, count = pack[i].Length / 4, step = Math.Max((1 << 20) / row, 1) * row;
                    for (int at = 0; at < count; at += step) all.Add((pack[i..(i + 4)], at, Math.Min(step, count - at), wide, high)); i += 3;
                }
        return all;
    }
    static uint[] Taken((Part[] of, int from, int spots, int wide, int high) s) { var v = new uint[s.spots * 4]; for (int k = 0; k < 4; k++) s.of[k].Data.AsSpan(s.from * 4, s.spots * 4).CopyTo(MemoryMarshal.AsBytes(v.AsSpan(k * s.spots))); return v; }

    /// <summary>A pack's sections, unpacked, each with the model that suits it.</summary>
    static Part[] Open(byte[] pack)
    {
        using var r = new BinaryReader(new MemoryStream(pack), Encoding.UTF8); if (r.ReadUInt32() != 0x4b415053 || r.ReadInt32() != 1) throw new InvalidDataException("Not a pack");
        int start = 16 + r.ReadInt32(); var parts = new Part[r.ReadInt32()]; using var unpack = new Decompressor();
        for (int i = 0; i < parts.Length; i++)
        {
            string name = r.ReadString(); int at = start + (int)r.ReadInt64(), stored = r.ReadInt32(), length = r.ReadInt32();
            parts[i] = new() { Name = name, Data = stored == length ? pack.AsSpan(at, stored).ToArray() : unpack.Unwrap(pack.AsSpan(at, stored), length).ToArray(), Length = length }; if (parts[i].Data.Length != length) throw new InvalidDataException("Damaged");
        }
        if (parts.Length == 0 || parts[0].Name != "about" || parts[0].Data.Length == 0) return parts;
        using var told = System.Text.Json.JsonDocument.Parse(parts[0].Data); var about = told.RootElement; System.Text.Json.JsonElement e;
        int Number(string name) => about.EnumerateObject().First(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value.GetInt32();
        bool Has(string name) { e = about.EnumerateObject().FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value; return e.ValueKind != System.Text.Json.JsonValueKind.Undefined; }
        if (Has("format") && e.GetString() is { } format && Has("tailFrom"))
        {
            int width = Number("width"), tail = Number("tailFrom");
            foreach (var p in parts) if ((p.Name == "tail" || p.Name[0] == 'm' && char.IsDigit(p.Name[1])) && p.Data.Length % 16 == 0) (p.Kind, p.Way) = (format == "bc5" ? Kind.Facing : format == "bc7" ? Kind.Numbers : Kind.Colour, Math.Max((width >> (p.Name == "tail" ? tail : int.Parse(p.Name[1..]))) + 3 >> 2, 1));
        }
        else if (Has("hours") && Has("cell"))
        {
            int x = Number("x"), y = Number("y"), many = x * y * Number("z") * 4;
            for (int i = 2; i + 3 < parts.Length; i += 4) if (y < 4096 && x < 1 << 19 && Enumerable.Range(0, 4).All(k => parts[i + k].Data.Length == many)) for (int k = 0; k < 4; k++) (parts[i + k].Kind, parts[i + k].Way) = (Kind.Light, x << 12 | y);
        }
        else
            foreach (var p in parts)
                if (p.Name.Length > 1 && p.Name[0] == 'g' && p.Name.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0 || p.Name.StartsWith("mid") || p.Name == "far") p.Kind = Kind.Shape;
                else if (p.Name == "clips" && parts.FirstOrDefault(b => b.Name == "bones") is { Data.Length: >= 96 } bones && p.Data.Length % 28 == 0) (p.Kind, p.Way) = (Kind.Clips, bones.Data.Length / 96);
        return parts;
    }

    /// <summary>A section as Pack.Write packs it. What it was made of is let go.</summary>
    static void Small(Part p)
    {
        if (p.Packed != null) return; using var c = new Compressor(Level); byte[] data = p.Data, room = new byte[Compressor.GetCompressBound(data.Length)]; int n = c.Wrap(data, room);
        p.Packed = n < data.Length * 0.97 ? room.AsSpan(0, n).ToArray() : data; p.Data = [];
    }
    /// <summary>Pack.Write.</summary>
    static byte[] Close(Part[] parts, ParallelOptions most)
    {
        Parallel.ForEach(parts, most, Small);
        using var table = new MemoryStream(); using (var w = new BinaryWriter(table, Encoding.UTF8, true)) { long at = 0; foreach (var p in parts) { w.Write(p.Name); w.Write(at); w.Write(p.Packed!.Length); w.Write(p.Length); at += p.Packed.Length; } }
        var file = new byte[16 + (int)table.Length + parts.Sum(p => p.Packed!.Length)];
        using (var w = new BinaryWriter(new MemoryStream(file))) { w.Write(0x4b415053u); w.Write(1); w.Write((int)table.Length); w.Write(parts.Length); w.Write(table.ToArray()); foreach (var p in parts) { w.Write(p.Packed!); p.Packed = null; } }
        return file;
    }
}
