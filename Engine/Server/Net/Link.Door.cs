using System.Net;

namespace Sapien.Online;

/// <summary>
/// The way over a border between two servers. Near one, the server gives us the address of the other and a key to it. From then on it hears us too, so
/// that it knows where we are and what we press; and as soon as it speaks to us, it is the one we play on. Everybody keeps their number, the ticks go
/// on counting, and nothing on the screen begins anew.
/// </summary>
public sealed partial class Link
{
    sealed class Door(SocketAddress address, Cipher line) { public readonly SocketAddress Address = address; public readonly Cipher Line = line; }
    Door? _door;
    /// <summary>After the first border: the line we have now.</summary>
    Cipher? _line;
    int _doorVersion;
    Cipher? Line => _line ?? _knocking.Line;
    readonly byte[] _outDoor = new byte[1200];
    /// <summary>How many borders I have crossed.</summary>
    public int Crossed { get; private set; }

    void ReadDoor(ref BitReader r)
    {
        int version = (int)r.U(8);
        bool open = r.B();
        var address = new byte[open ? Math.Min((int)r.U(5), 16) : 0];
        for (int i = 0; i < address.Length; i++) address[i] = (byte)r.U(8);
        int port = open ? (int)r.U(16) : 0;
        var key = new byte[open ? 32 : 0];
        for (int i = 0; i < key.Length; i++) key[i] = (byte)r.U(8);
        if (r.Bad || version == _doorVersion || (sbyte)(version - _doorVersion) < 0) return;
        if (open && address.Length is not (4 or 16)) return;
        _doorVersion = version;
        _door?.Line.Dispose();
        _door = open ? new Door(new IPEndPoint(new IPAddress(address), port).Serialize(), new Cipher(key, [], false)) : null;
    }

    /// <summary>What was just written for our own server, for the next one as well, so that it lacks nothing on the first tick it moves us.</summary>
    void SayAtDoor(int end)
    {
        _out.AsSpan(0, end).CopyTo(_outDoor);
        _outDoor[0] = Protocol.Moved;
        int n = _door!.Line.Close(_outDoor, end);
        BitConverter.TryWriteBytes(_outDoor.AsSpan(n), Me);
        _wire.Send(_outDoor.AsSpan(0, n + 4), _door.Address);
    }

    /// <summary>Something from an address that is not our server's.</summary>
    void AtDoor(int length, double now)
    {
        if (_door is not { } door || State != LinkState.Playing || _in[0] != Protocol.News || !_from.Equals(door.Address)) return;
        if ((length = door.Line.Open(_in.AsSpan(0, length))) == 0) return;
        // we are theirs now. What the last one still has on the way was handed over to them, too
        _line?.Dispose();
        (_line, _server, _door, _doorVersion) = (door.Line, door.Address, null, 0);
        Crossed++;
        _kit.Restart(); _private.Restart(); _goods.Restart(); _raid?.Restart(); _run?.Restart(); _doings?.Restart(); _trade?.Restart(); _bank?.Restart(); _market?.Restart(); _senses?.Restart();
        _alarmsHeard = 0;
        _thingAt.Clear();
        _heardAt = now;
        var r = new BitReader(_in, Cipher.Head, length);
        Read(ref r, now);
    }
}
