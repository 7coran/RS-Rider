using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Sapien.Online;

/// <summary>
/// Keeps the packets of one connection secret and whole (AES-256-GCM, a key for each direction). A packet is its kind in the clear, its number, what it says, and
/// <see cref="Tag"/> bytes that only fit when nothing was changed. A number is good once, so nothing can be played back.
/// Each direction may be used on one thread at a time.
/// </summary>
sealed class Cipher : IDisposable
{
    /// <summary>Bytes in front of what a packet says, and behind it.</summary>
    public const int Head = 5, Tag = 12;
    readonly Gcm _out, _in;
    readonly byte[] _outStart, _inStart;
    uint _sent, _top;
    /// <summary>Which of the last 64 numbers came, the newest in the lowest bit.</summary>
    ulong _came;

    /// <param name="shared">What only the two sides know.</param>
    /// <param name="greeting">A hash of all they said before, so that both must have heard the same.</param>
    public Cipher(ReadOnlySpan<byte> shared, ReadOnlySpan<byte> greeting, bool server)
    {
        Span<byte> made = stackalloc byte[2 * (32 + 12)];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, made, greeting, "sapien packets"u8);
        Span<byte> down = made[..44], up = made[44..];
        if (!server) { var other = down; down = up; up = other; }
        (_out, _in) = (new Gcm(down[..32], Tag), new Gcm(up[..32], Tag));
        (_outStart, _inStart) = (down[32..].ToArray(), up[32..].ToArray());
        CryptographicOperations.ZeroMemory(made);
    }

    static void Nonce(Span<byte> into, byte[] start, uint number)
    {
        start.CopyTo(into);
        BinaryPrimitives.WriteUInt32LittleEndian(into, BinaryPrimitives.ReadUInt32LittleEndian(into) ^ number);
    }

    /// <summary>Encrypts in place and gives the new length; there must be <see cref="Tag"/> bytes of room behind.</summary>
    public int Close(byte[] packet, int length) => Close(packet, length, 0);

    /// <param name="start">Where in the array the packet begins; <paramref name="length"/> counts from the array's beginning.</param>
    public int Close(byte[] packet, int length, int start)
    {
        if (_sent == uint.MaxValue) throw new InvalidOperationException("This connection has used up its numbers");
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(start + 1), ++_sent);
        Span<byte> nonce = stackalloc byte[12];
        Nonce(nonce, _outStart, _sent);
        var said = packet.AsSpan(start + Head, length - start - Head);
        _out.Close(nonce, packet.AsSpan(start, 1), said, packet.AsSpan(length, Tag));
        return length + Tag;
    }

    /// <summary>Decrypts in place. Gives the length without the end, or 0 for a packet that is not theirs, damaged, or here before.</summary>
    public int Open(Span<byte> packet)
    {
        int length = packet.Length - Tag;
        if (length < Head) return 0;
        uint number = BinaryPrimitives.ReadUInt32LittleEndian(packet[1..]);
        if (number <= _top && (_top - number >= 64 || (_came >> (int)(_top - number) & 1) != 0)) return 0;
        Span<byte> nonce = stackalloc byte[12];
        Nonce(nonce, _inStart, number);
        var said = packet[Head..length];
        if (!_in.Open(nonce, packet[..1], said, packet[length..])) return 0;
        // only now: a forged number must not push the true ones out
        if (number > _top) { _came = number - _top >= 64 ? 1 : _came << (int)(number - _top) | 1; _top = number; }
        else _came |= 1UL << (int)(_top - number);
        return length;
    }

    /// <summary>A packet with a higher number has come before.</summary>
    public bool Older(ReadOnlySpan<byte> packet) => packet.Length < Head || BinaryPrimitives.ReadUInt32LittleEndian(packet[1..]) <= _top;

    public void Dispose() { _out.Dispose(); _in.Dispose(); }
}

/// <summary>Half of a key made together: each side sends its <see cref="Public"/> half, and both get the same secret that nobody listening can work out.</summary>
sealed class KeyHalf : IDisposable
{
    public const int Size = 64;
    readonly ECDiffieHellman _own;
    public readonly byte[] Public = new byte[Size];

    /// <param name="kept">A half made earlier (<see cref="Keep"/>), for a host that wants to be known again; otherwise a new one.</param>
    public KeyHalf(byte[]? kept = null)
    {
        _own = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        if (kept != null) _own.ImportPkcs8PrivateKey(kept, out _);
        var q = _own.ExportParameters(false).Q;
        q.X.CopyTo(Public, 0);
        q.Y.CopyTo(Public, Size / 2);
    }

    /// <summary>To store where nobody else can read it.</summary>
    public byte[] Keep() => _own.ExportPkcs8PrivateKey();

    /// <summary>The secret both share, or null when the other half is no such thing.</summary>
    public byte[]? With(ReadOnlySpan<byte> theirs)
    {
        if (theirs.Length != Size) return null;
        try
        {
            using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = theirs[..(Size / 2)].ToArray(), Y = theirs[(Size / 2)..].ToArray() } });
            return _own.DeriveRawSecretAgreement(other.PublicKey);
        }
        catch (CryptographicException) { return null; }
    }

    public void Dispose() => _own.Dispose();
}
