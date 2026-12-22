using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Sapien.Online;

/// <summary>
/// UDP for a server on 64-bit Linux: hands the kernel many packets in one call, both ways (recvmmsg, sendmmsg). One call for each packet costs
/// thousands of trips into the kernel a tick. Packets wait until there are enough of them or until <see cref="Flush"/>. May send on any threads.
/// </summary>
public sealed unsafe class ManyWire : IWire
{
    [StructLayout(LayoutKind.Sequential)] struct Piece { public byte* At; public nuint Length; }
    [StructLayout(LayoutKind.Sequential)]
    struct Letter { public byte* Who; public uint WhoLength; public Piece* Pieces; public nuint Count; public void* Extra; public nuint ExtraLength; public int Flags; readonly int _gap; public uint Length; readonly int _gap2; }

    [DllImport("libc", SetLastError = true)] static extern int sendmmsg(int socket, Letter* letters, uint count, int flags);
    [DllImport("libc", SetLastError = true)] static extern int recvmmsg(int socket, Letter* letters, uint count, int flags, void* patience);

    /// <summary>A stack of letters in memory that never moves.</summary>
    sealed class Stack
    {
        public const int Most = 32, Room = 1280, Who = 128;
        public readonly Letter* Letters = (Letter*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Letter));
        readonly Piece* _pieces = (Piece*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Piece));
        readonly byte* _bytes = (byte*)NativeMemory.AllocZeroed(Most, Room + Who);
        public int Count;
        public Stack() { for (int i = 0; i < Most; i++) { _pieces[i].At = _bytes + i * (Room + Who); Letters[i].Who = _pieces[i].At + Room; Letters[i].Pieces = _pieces + i; Letters[i].Count = 1; } }
        public Span<byte> Bytes(int i) => new(_pieces[i].At, Room);
        public void Fill(int i, int length, int who) => (_pieces[i].Length, Letters[i].WhoLength) = ((nuint)length, (uint)who);
        public void Free() { NativeMemory.Free(Letters); NativeMemory.Free(_pieces); NativeMemory.Free(_bytes); }
    }

    public static bool Works => OperatingSystem.IsLinux() && sizeof(nint) == 8;

    /// <summary>The best wire for a server on this machine.</summary>
    public static IWire Open(int port, bool onlyHere = false) => Works ? new ManyWire(port, onlyHere) : new UdpWire(port, onlyHere);

    readonly UdpWire _plain;
    readonly int _socket;
    readonly Stack _in = new();
    readonly ThreadLocal<Stack> _out = new(() => new(), true);
    int _next;

    public ManyWire(int port, bool onlyHere = false) { _plain = new(port, onlyHere); _socket = (int)_plain.Handle; }
    public int Port => _plain.Port;

    public int Receive(byte[] into, SocketAddress from)
    {
        while (true)
        {
            for (; _next < _in.Count; _next++)
            {
                ref var l = ref _in.Letters[_next];
                const int cut = 0x20; // longer than anything we send
                if ((l.Flags & cut) != 0 || l.Length == 0 || l.Length > into.Length || l.WhoLength > from.Buffer.Length) continue;
                _in.Bytes(_next)[..(int)l.Length].CopyTo(into);
                new ReadOnlySpan<byte>(l.Who, (int)l.WhoLength).CopyTo(from.Buffer.Span);
                from.Size = (int)l.WhoLength;
                _next++;
                return (int)l.Length;
            }
            const int doNotWait = 0x40;
            for (int i = 0; i < Stack.Most; i++) _in.Fill(i, Stack.Room, Stack.Who);
            (_in.Count, _next) = (Math.Max(0, recvmmsg(_socket, _in.Letters, Stack.Most, doNotWait, null)), 0);
            if (_in.Count == 0) return 0;
        }
    }

    public void Send(ReadOnlySpan<byte> packet, SocketAddress to)
    {
        if (packet.Length > Stack.Room) return; // no line would carry it in one piece
        var s = _out.Value!;
        packet.CopyTo(s.Bytes(s.Count));
        to.Buffer.Span[..to.Size].CopyTo(new Span<byte>(s.Letters[s.Count].Who, Stack.Who));
        s.Fill(s.Count, packet.Length, to.Size);
        if (++s.Count == Stack.Most) Empty(s);
    }

    void Empty(Stack s)
    {
        // what the kernel refuses is lost, as on any line
        for (int at = 0; at < s.Count;) at += Math.Max(1, sendmmsg(_socket, s.Letters + at, (uint)(s.Count - at), 0));
        s.Count = 0;
    }

    /// <summary>Sends what still waits. Not while another thread sends.</summary>
    public void Flush() { foreach (var s in _out.Values) if (s.Count > 0) Empty(s); }

    public void Wait(double seconds) { if (_next >= _in.Count) _plain.Wait(seconds); }

    public void Dispose()
    {
        foreach (var s in _out.Values) s.Free();
        _in.Free();
        _out.Dispose();
        _plain.Dispose();
    }
}
