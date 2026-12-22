using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Sapien.Online;

/// <summary>What a player shows at the door: a ticket, and a seal that belongs to it. Only the ticket travels; the seal is proven and never said.</summary>
public readonly record struct Papers(byte[] Ticket, byte[]? Seal = null)
{
    public static implicit operator Papers(byte[] ticket) => new(ticket);
}

/// <summary>
/// How a player and a server come to share a key. The player knocks with a number; the server answers with a cookie that only fits their
/// address, and its half of a key, and remembers nothing. The player makes their half and sends it with their papers, encrypted. Both mix
/// everything that was said, and the seal, into the key: whoever sits in between, or is not the server that the seal is for, ends up with
/// another key and reads nothing.
/// </summary>
static class Greeting
{
    /// <summary>A knock is this long, so that nobody gets more back than they sent.</summary>
    public const int Length = 160;
    /// <summary>Where the encrypted part of a knock starts: behind the kind, version, number, cookie and the player's half.</summary>
    public const int Box = 1 + 2 + 4 + 8 + KeyHalf.Size;
    public const int ProofSize = 16;
    public const int Longest = Box + Cipher.Head + 1 + ProofSize + 2 + Protocol.MostTicket + Cipher.Tag;

    /// <summary>A server's name: whoever holds the other part of this half, and nobody else.</summary>
    public static ulong NameOf(ReadOnlySpan<byte> half) => BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(half));

    /// <summary>All that was said in the clear, as one number.</summary>
    public static byte[] Said(uint salt, ulong cookie, ReadOnlySpan<byte> fresh, ReadOnlySpan<byte> lasting, ReadOnlySpan<byte> player)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> head = stackalloc byte[20];
        BinaryPrimitives.WriteInt32LittleEndian(head, Protocol.Version);
        BinaryPrimitives.WriteUInt32LittleEndian(head[4..], salt);
        BinaryPrimitives.WriteUInt64LittleEndian(head[8..], cookie);
        BinaryPrimitives.WriteInt32LittleEndian(head[16..], lasting.Length);
        h.AppendData(head); h.AppendData(fresh); h.AppendData(lasting); h.AppendData(player);
        return h.GetHashAndReset();
    }

    public static byte[] Proof(ReadOnlySpan<byte> seal, byte[] said) => HMACSHA256.HashData(seal, said)[..ProofSize];

    /// <summary>For the papers alone: the packets that follow have another key.</summary>
    public static Cipher BoxLine(byte[] secret, byte[] said, bool server) => new(secret, SHA256.HashData([.. said, 1]), server);
    public static Cipher Line(byte[] secret, ReadOnlySpan<byte> seal, byte[] said, bool server) => new([.. secret, .. seal], said, server);

    /// <summary>The secret of the fresh halves, and that of the lasting one behind it.</summary>
    public static byte[]? Secret(byte[]? fresh, bool lasting, byte[]? old) => fresh == null || lasting && old == null ? null : lasting ? [.. fresh, .. old!] : fresh;
}

/// <summary>The player's side of the greeting.</summary>
sealed class Knocking : IDisposable
{
    readonly uint _salt;
    ulong _cookie;
    byte[] _halves = [];
    /// <summary>What to send until the server's news comes.</summary>
    public byte[] Knock { get; private set; }
    /// <summary>The line to the server, once it has answered.</summary>
    public Cipher? Line { get; private set; }
    public ulong Name { get; private set; }

    public Knocking(uint salt)
    {
        _salt = salt;
        Knock = new byte[Greeting.Length];
        Head(new BitWriter(Knock), []);
    }

    void Head(BitWriter w, ReadOnlySpan<byte> half)
    {
        w.U(Protocol.Hello, 8); w.U(Protocol.Version, 16); w.U(_salt, 32); w.L(_cookie);
        foreach (byte b in half) w.U(b, 8);
        w.Finish();
    }

    /// <summary>The server's answer, behind its kind. False: not for us, broken, or heard before.</summary>
    public bool Cookie(ref BitReader r, Func<ulong, Papers> papers)
    {
        if (r.U(32) != _salt) return false;
        ulong cookie = r.L();
        bool lasting = r.U(8) != 0;
        var halves = new byte[lasting ? 2 * KeyHalf.Size : KeyHalf.Size];
        for (int i = 0; i < halves.Length; i++) halves[i] = (byte)r.U(8);
        if (r.Bad || cookie == 0 || cookie == _cookie && halves.AsSpan().SequenceEqual(_halves)) return false;
        var fresh = halves.AsSpan(0, KeyHalf.Size);
        var old = halves.AsSpan(KeyHalf.Size);
        using var half = new KeyHalf();
        if (Greeting.Secret(half.With(fresh), lasting, lasting ? half.With(old) : null) is not { } secret) return false;

        (_cookie, _halves) = (cookie, halves);
        Name = Greeting.NameOf(lasting ? old : fresh);
        var (ticket, seal) = papers(Name);
        if (ticket.Length > Protocol.MostTicket) throw new ArgumentException("ticket too long");
        var said = Greeting.Said(_salt, cookie, fresh, old, half.Public);

        // kind and number, whether there is a seal, the proof, the ticket; then nothing up to the shortest length allowed
        int size = Math.Max(Cipher.Head + 1 + Greeting.ProofSize + 2 + ticket.Length, Greeting.Length - Greeting.Box - Cipher.Tag);
        var box = new byte[size + Cipher.Tag];
        box[0] = Protocol.Hello;
        box[Cipher.Head] = (byte)(seal != null ? 1 : 0);
        if (seal != null) Greeting.Proof(seal, said).CopyTo(box, Cipher.Head + 1);
        BinaryPrimitives.WriteUInt16LittleEndian(box.AsSpan(Cipher.Head + 1 + Greeting.ProofSize), (ushort)ticket.Length);
        ticket.CopyTo(box, Cipher.Head + 3 + Greeting.ProofSize);
        using (var once = Greeting.BoxLine(secret, said, false)) once.Close(box, size);

        Knock = new byte[Greeting.Box + box.Length];
        Head(new BitWriter(Knock), half.Public);
        box.CopyTo(Knock, Greeting.Box);
        Line?.Dispose();
        Line = Greeting.Line(secret, seal, said, false);
        CryptographicOperations.ZeroMemory(secret);
        return true;
    }

    public void Dispose() => Line?.Dispose();
}

/// <summary>The server's side: somebody whose papers it has read, until they are in or gone.</summary>
sealed class Visitor
{
    public byte[] Ticket = [];
    public double At;
    byte[] _secret = [], _said = [], _proof = [];
    /// <summary>They have a seal, so they will only listen to a server that knows it too.</summary>
    public bool Sealed { get; private set; }
    Cipher? _line;
    public bool Proven => _line != null;

    /// <param name="knock">The whole packet; its box is decrypted in place.</param>
    public static Visitor? Read(Span<byte> knock, uint salt, ulong cookie, KeyHalf fresh, KeyHalf? lasting)
    {
        if (knock.Length < Greeting.Length) return null;
        var half = knock[(Greeting.Box - KeyHalf.Size)..Greeting.Box];
        if (Greeting.Secret(fresh.With(half), lasting != null, lasting?.With(half)) is not { } secret) return null;
        var said = Greeting.Said(salt, cookie, fresh.Public, lasting?.Public, half);
        var box = knock[Greeting.Box..];
        using var once = Greeting.BoxLine(secret, said, true);
        int length = once.Open(box), start = Cipher.Head + 3 + Greeting.ProofSize;
        if (length < start) return null;
        int size = BinaryPrimitives.ReadUInt16LittleEndian(box[(start - 2)..]);
        if (size > Protocol.MostTicket || start + size > length) return null;
        return new Visitor
        {
            Ticket = box.Slice(start, size).ToArray(), Sealed = box[Cipher.Head] != 0,
            _proof = box.Slice(Cipher.Head + 1, Greeting.ProofSize).ToArray(), _secret = secret, _said = said,
        };
    }

    public bool Proves(ReadOnlySpan<byte> seal)
    {
        if (!Sealed || !CryptographicOperations.FixedTimeEquals(Greeting.Proof(seal, _said), _proof)) return false;
        _line ??= Greeting.Line(_secret, seal, _said, true);
        return true;
    }

    /// <summary>The line to them; to be asked for once, because a key must never start twice.</summary>
    public Cipher Line()
    {
        var line = _line ?? Greeting.Line(_secret, [], _said, true);
        CryptographicOperations.ZeroMemory(_secret);
        return line;
    }
}
