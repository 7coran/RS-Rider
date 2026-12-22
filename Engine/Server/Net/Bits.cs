using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Sapien.Online;

/// <summary>Bit packer over one packet's buffer. Small numbers cost few bits.</summary>
public struct BitWriter
{
    readonly byte[] _b; readonly int _start; ulong _acc; int _n, _p;
    public BitWriter(byte[] b, int start = 0) { _b = b; _start = _p = start; _acc = 0; _n = 0; }
    public readonly int Bits => (_p - _start) * 8 + _n;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void U(uint v, int bits)
    {
        _acc |= (v & (1UL << bits) - 1) << _n;
        if ((_n += bits) >= 32) Whole();
    }
    void Whole() { BinaryPrimitives.WriteUInt32LittleEndian(_b.AsSpan(_p), (uint)_acc); _p += 4; _acc >>= 32; _n -= 32; }
    public void B(bool v) => U(v ? 1u : 0u, 1);
    /// <summary>Signed difference: 0 costs 2 bits, up to ±32 8 bits, ±512 12, ±8192 17, anything 35.</summary>
    public void Diff(int v)
    {
        uint z = (uint)((v << 1) ^ (v >> 31));
        if (z == 0) U(0, 2);
        else if (z <= 64) U(1 | (z - 1) << 2, 8);
        else if (z <= 1024) U(2 | (z - 1) << 2, 12);
        else if (z < 16384) U(3 | z << 3, 17);
        else { U(7, 3); U(z, 32); }
    }
    public void L(ulong v) { U((uint)v, 32); U((uint)(v >> 32), 32); }
    /// <summary>Whole bytes somebody else packed; starts on a byte.</summary>
    public void Bytes(byte[] from, int n) { Finish(); Buffer.BlockCopy(from, 0, _b, _p, n); _p += n; }
    /// <summary>Bits somebody else packed, up to 64.</summary>
    public void Raw(ulong v, int bits)
    {
        if (_p + 12 > _b.Length) { Slowly(v, bits); return; }
        // two halves at once: what is waiting (under 32 bits) and as much of this as fits beside it, then the rest
        if (bits < 64) v &= (1UL << bits) - 1;
        BinaryPrimitives.WriteUInt64LittleEndian(_b.AsSpan(_p), _acc | v << _n);
        int n = _n + bits;
        if (n >= 64) { _p += 8; _acc = _n == 0 ? 0 : v >> 64 - _n; n -= 64; }
        else if (n >= 32) { _acc = (_acc | v << _n) >> 32; _p += 4; n -= 32; }
        else _acc |= v << _n;
        _n = n;
    }
    void Slowly(ulong v, int bits) { if (bits > 32) { U((uint)v, 32); U((uint)(v >> 32), bits - 32); } else if (bits > 0) U((uint)v, bits); }
    public int Finish() { while (_n > 0) { _b[_p++] = (byte)_acc; _acc >>= 8; _n -= 8; } _acc = 0; _n = 0; return _p; }
}

public struct BitReader
{
    readonly byte[] _b; readonly int _end; ulong _acc; int _n, _p; public bool Bad;
    public BitReader(byte[] b, int start, int end) { _b = b; _p = start; _end = end; _acc = 0; _n = 0; Bad = false; }
    public uint U(int bits)
    {
        if (_n < bits)
        {
            if (_p + 4 <= _end) { _acc |= (ulong)BinaryPrimitives.ReadUInt32LittleEndian(_b.AsSpan(_p)) << _n; _p += 4; _n += 32; }
            else while (_n < bits) { if (_p >= _end) { Bad = true; return 0; } _acc |= (ulong)_b[_p++] << _n; _n += 8; }
        }
        uint v = (uint)(bits == 32 ? _acc & 0xFFFFFFFF : _acc & ((1u << bits) - 1)); _acc >>= bits; _n -= bits; return v;
    }
    /// <summary>Skip to the next whole byte.</summary>
    public void Align() { _p -= _n / 8; _acc = 0; _n = 0; }
    /// <summary>Where the next whole byte begins.</summary>
    public readonly int Place => _p - _n / 8;
    public readonly bool AtEnd => _p >= _end && _n < 8;
    public bool B() => U(1) != 0;
    public int Diff()
    {
        uint z;
        switch (U(2))
        {
            case 0: return 0;
            case 1: z = U(6) + 1; break;
            case 2: z = U(10) + 1; break;
            default: z = B() ? U(32) : U(14); break;
        }
        return (int)(z >> 1) ^ -(int)(z & 1);
    }
    public ulong L() { ulong lo = U(32); return lo | (ulong)U(32) << 32; }
}
