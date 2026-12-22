using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using Aes = System.Runtime.Intrinsics.X86.Aes;

namespace Sapien.Online;

/// <summary>
/// AES-256-GCM with a 12-byte nonce, as the system's own, for a server that closes a hundred thousand small packets a second: calling the
/// system takes several times as long as the work. It uses the processor's instructions for it and nothing whose time depends on the key or the text.
/// Without them the system's own does it. The tests hold the two against each other.
/// </summary>
sealed class Gcm : IDisposable
{
    public static bool Quick => Aes.IsSupported && Pclmulqdq.IsSupported && Ssse3.IsSupported && Sse41.IsSupported;
    const int Rounds = 14, Wide = 8;
    /// <summary>The key for each round, then the hash key to the power of 1 to 8.</summary>
    [InlineArray(Rounds + 1 + Wide)] struct Keys { Vector128<byte> _; }
    Keys _keys;
    readonly int _tag;
    readonly AesGcm? _system;

    public Gcm(ReadOnlySpan<byte> key, int tag, bool quick = true)
    {
        if (key.Length != 32) throw new ArgumentException("32 bytes", nameof(key));
        _tag = tag;
        if (!quick || !Quick) { _system = new AesGcm(key, tag); return; }
        var a = Vector128.Create(key[..16]);
        var b = Vector128.Create(key[16..]);
        (_keys[0], _keys[1]) = (a, b);
        void Next(int i, Vector128<byte> made)
        {
            a = Mixed(a) ^ Sse2.Shuffle(made.AsInt32(), 0xFF).AsByte();
            _keys[i] = a;
            if (i == Rounds) return;
            b = Mixed(b) ^ Sse2.Shuffle(Aes.KeygenAssist(a, 0).AsInt32(), 0xAA).AsByte();
            _keys[i + 1] = b;
        }
        Next(2, Aes.KeygenAssist(b, 1)); Next(4, Aes.KeygenAssist(b, 2)); Next(6, Aes.KeygenAssist(b, 4)); Next(8, Aes.KeygenAssist(b, 8));
        Next(10, Aes.KeygenAssist(b, 16)); Next(12, Aes.KeygenAssist(b, 32)); Next(14, Aes.KeygenAssist(b, 64));

        // the hash key times x, so that a product needs no shift afterwards
        var h = Turned(One(Vector128<byte>.Zero)).AsUInt64();
        ulong low = h[0], high = h[1], over = (ulong)((long)high >> 63);
        h = Vector128.Create(low << 1 ^ over & 1, (high << 1 | low >> 63) ^ over & 0xC200000000000000);
        _keys[Rounds + 1] = h.AsByte();
        for (int i = 1; i < Wide; i++)
        {
            Vector128<ulong> lo = default, hi = default, mid = default;
            Times(_keys[Rounds + i].AsUInt64(), h, ref lo, ref hi, ref mid);
            _keys[Rounds + 1 + i] = Reduced(lo, hi, mid);
        }
    }

    static Vector128<byte> Mixed(Vector128<byte> k)
    {
        k ^= Sse2.ShiftLeftLogical128BitLane(k, 4);
        return k ^ Sse2.ShiftLeftLogical128BitLane(k, 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector128<byte> Turned(Vector128<byte> v) => Ssse3.Shuffle(v, Vector128.Create((byte)15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0));

    Vector128<byte> One(Vector128<byte> v)
    {
        v ^= _keys[0];
        for (int i = 1; i < Rounds; i++) v = Aes.Encrypt(v, _keys[i]);
        return Aes.EncryptLast(v, _keys[Rounds]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Times(Vector128<ulong> a, Vector128<ulong> b, ref Vector128<ulong> lo, ref Vector128<ulong> hi, ref Vector128<ulong> mid)
    {
        lo ^= Pclmulqdq.CarrylessMultiply(a, b, 0x00);
        hi ^= Pclmulqdq.CarrylessMultiply(a, b, 0x11);
        mid ^= Pclmulqdq.CarrylessMultiply(a, b, 0x01) ^ Pclmulqdq.CarrylessMultiply(a, b, 0x10);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector128<byte> Reduced(Vector128<ulong> lo, Vector128<ulong> hi, Vector128<ulong> mid)
    {
        lo ^= Sse2.ShiftLeftLogical128BitLane(mid, 8);
        hi ^= Sse2.ShiftRightLogical128BitLane(mid, 8);
        var p = Vector128.CreateScalar(0xC200000000000000UL);
        for (int i = 0; i < 2; i++) lo = Sse2.Shuffle(lo.AsInt32(), 0x4E).AsUInt64() ^ Pclmulqdq.CarrylessMultiply(lo, p, 0x00);
        return (lo ^ hi).AsByte();
    }

    /// <summary>The whole tag of an encrypted text and one byte in front of it.</summary>
    Vector128<byte> Tag(Vector128<byte> first, byte kind, ReadOnlySpan<byte> text)
    {
        ref var h = ref Unsafe.As<Keys, Vector128<ulong>>(ref _keys);
        Vector128<ulong> lo = default, hi = default, mid = default;
        // blocks: the byte in front, the text, the lengths; hashed up to eight at a time
        int blocks = (text.Length + 15) / 16 + 2, left = blocks;
        var hash = Vector128<byte>.Zero;
        ref byte t = ref MemoryMarshal.GetReference(text);
        while (left > 0)
        {
            int n = left % Wide == 0 ? Wide : left % Wide;
            (lo, hi, mid) = (default, default, default);
            for (int i = 0; i < n; i++)
            {
                int k = blocks - left + i;
                Vector128<byte> v;
                if (i == 0 && n == Wide && k > 0 && k * 16 + 112 <= text.Length)
                {
                    // eight whole blocks of text
                    ref byte o = ref Unsafe.Add(ref t, (k - 1) * 16);
                    Times((Turned(Vector128.LoadUnsafe(ref o)) ^ hash).AsUInt64(), Unsafe.Add(ref h, Rounds + 8), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 16)).AsUInt64(), Unsafe.Add(ref h, Rounds + 7), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 32)).AsUInt64(), Unsafe.Add(ref h, Rounds + 6), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 48)).AsUInt64(), Unsafe.Add(ref h, Rounds + 5), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 64)).AsUInt64(), Unsafe.Add(ref h, Rounds + 4), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 80)).AsUInt64(), Unsafe.Add(ref h, Rounds + 3), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 96)).AsUInt64(), Unsafe.Add(ref h, Rounds + 2), ref lo, ref hi, ref mid);
                    Times(Turned(Vector128.LoadUnsafe(ref o, 112)).AsUInt64(), Unsafe.Add(ref h, Rounds + 1), ref lo, ref hi, ref mid);
                    break;
                }
                if (k == 0) v = Vector128.CreateScalar(kind);
                else if (k == blocks - 1) v = Turned(Vector128.Create(8UL * (ulong)text.Length, 8UL).AsByte());
                else
                {
                    int at = (k - 1) * 16;
                    v = at + 16 <= text.Length ? Vector128.LoadUnsafe(ref Unsafe.Add(ref t, at)) : Part(text[at..]);
                }
                v = Turned(v);
                if (i == 0) v ^= hash;
                Times(v.AsUInt64(), Unsafe.Add(ref h, Rounds + n - i), ref lo, ref hi, ref mid);
            }
            hash = Reduced(lo, hi, mid);
            left -= n;
        }
        return Turned(hash) ^ One(first);
    }

    static Vector128<byte> Part(ReadOnlySpan<byte> rest)
    {
        Span<byte> whole = stackalloc byte[16];
        whole.Clear();
        rest.CopyTo(whole);
        return Vector128.Create((ReadOnlySpan<byte>)whole);
    }

    static Vector128<byte> First(ReadOnlySpan<byte> nonce)
    {
        Span<byte> whole = stackalloc byte[16];
        nonce.CopyTo(whole);
        BinaryPrimitives.WriteUInt32BigEndian(whole[12..], 1);
        return Vector128.Create((ReadOnlySpan<byte>)whole);
    }

    /// <summary>Encrypts or decrypts in place.</summary>
    void Turn(Vector128<byte> first, Span<byte> text)
    {
        ref byte t = ref MemoryMarshal.GetReference(text);
        ref var key = ref Unsafe.As<Keys, Vector128<byte>>(ref _keys);
        var fixedPart = first.AsUInt32();
        uint count = 2;
        int at = 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> Block(Vector128<uint> f, uint c, Vector128<byte> k) => f.WithElement(3, BinaryPrimitives.ReverseEndianness(c)).AsByte() ^ k;
        for (; at + 128 <= text.Length; at += 128, count += 8)
        {
            var k = key;
            Vector128<byte> a = Block(fixedPart, count, k), b = Block(fixedPart, count + 1, k), c = Block(fixedPart, count + 2, k), d = Block(fixedPart, count + 3, k),
                e = Block(fixedPart, count + 4, k), f = Block(fixedPart, count + 5, k), g = Block(fixedPart, count + 6, k), h = Block(fixedPart, count + 7, k);
            for (int i = 1; i < Rounds; i++)
            {
                k = Unsafe.Add(ref key, i);
                a = Aes.Encrypt(a, k); b = Aes.Encrypt(b, k); c = Aes.Encrypt(c, k); d = Aes.Encrypt(d, k);
                e = Aes.Encrypt(e, k); f = Aes.Encrypt(f, k); g = Aes.Encrypt(g, k); h = Aes.Encrypt(h, k);
            }
            k = Unsafe.Add(ref key, Rounds);
            ref byte o = ref Unsafe.Add(ref t, at);
            (Vector128.LoadUnsafe(ref o) ^ Aes.EncryptLast(a, k)).StoreUnsafe(ref o);
            (Vector128.LoadUnsafe(ref o, 16) ^ Aes.EncryptLast(b, k)).StoreUnsafe(ref o, 16);
            (Vector128.LoadUnsafe(ref o, 32) ^ Aes.EncryptLast(c, k)).StoreUnsafe(ref o, 32);
            (Vector128.LoadUnsafe(ref o, 48) ^ Aes.EncryptLast(d, k)).StoreUnsafe(ref o, 48);
            (Vector128.LoadUnsafe(ref o, 64) ^ Aes.EncryptLast(e, k)).StoreUnsafe(ref o, 64);
            (Vector128.LoadUnsafe(ref o, 80) ^ Aes.EncryptLast(f, k)).StoreUnsafe(ref o, 80);
            (Vector128.LoadUnsafe(ref o, 96) ^ Aes.EncryptLast(g, k)).StoreUnsafe(ref o, 96);
            (Vector128.LoadUnsafe(ref o, 112) ^ Aes.EncryptLast(h, k)).StoreUnsafe(ref o, 112);
        }
        for (; at + 16 <= text.Length; at += 16, count++)
        {
            ref byte o = ref Unsafe.Add(ref t, at);
            (Vector128.LoadUnsafe(ref o) ^ One(Block(fixedPart, count, default))).StoreUnsafe(ref o);
        }
        if (at < text.Length)
        {
            Span<byte> last = stackalloc byte[16];
            (Part(text[at..]) ^ One(Block(fixedPart, count, default))).CopyTo(last);
            last[..(text.Length - at)].CopyTo(text[at..]);
        }
    }

    /// <summary>Encrypts <paramref name="text"/> in place; <paramref name="kind"/> stays in the clear but cannot be changed either.</summary>
    public void Close(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> kind, Span<byte> text, Span<byte> tag)
    {
        if (_system != null) { _system.Encrypt(nonce, text, text, tag, kind); return; }
        var first = First(nonce);
        Turn(first, text);
        Span<byte> whole = stackalloc byte[16];
        Tag(first, kind[0], text).CopyTo(whole);
        whole[.._tag].CopyTo(tag);
    }

    /// <summary>False, and nothing changed, when the tag does not fit.</summary>
    public bool Open(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> kind, Span<byte> text, ReadOnlySpan<byte> tag)
    {
        if (_system != null)
        {
            try { _system.Decrypt(nonce, text, tag, text, kind); return true; }
            catch (AuthenticationTagMismatchException) { return false; }
        }
        var first = First(nonce);
        Span<byte> whole = stackalloc byte[16];
        Tag(first, kind[0], text).CopyTo(whole);
        if (!CryptographicOperations.FixedTimeEquals(whole[.._tag], tag)) return false;
        Turn(first, text);
        return true;
    }

    public void Dispose() { _keys = default; _system?.Dispose(); }
}
