using System.Net;
using System.Net.Sockets;

namespace Sapien.Online;

/// <summary>Carries packets. They may come late, twice, in another order or never.</summary>
public interface IWire : IDisposable
{
    /// <summary>The next packet that has come: its length, 0 when there is none. Never waits.</summary>
    int Receive(byte[] into, SocketAddress from);
    void Send(ReadOnlySpan<byte> packet, SocketAddress to);
    /// <summary>Everything sent so far must leave now. Only while nobody sends.</summary>
    void Flush() { }
    /// <summary>Waits until something comes, or this long.</summary>
    void Wait(double seconds);
}

/// <summary>UDP.</summary>
public sealed class UdpWire : IWire
{
    readonly Socket _socket;

    /// <param name="port">0 = any free one, for a player.</param>
    public UdpWire(int port = 0, bool onlyHere = false)
    {
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 22, SendBufferSize = 1 << 22, Blocking = false };
        // Windows reports somebody's closed port as an error of the next receive: not our business
        if (OperatingSystem.IsWindows()) _socket.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);
        _socket.Bind(new IPEndPoint(onlyHere ? IPAddress.Loopback : IPAddress.Any, port));
    }

    internal nint Handle => _socket.Handle;
    public int Port => ((IPEndPoint)_socket.LocalEndPoint!).Port;

    public int Receive(byte[] into, SocketAddress from)
    {
        while (_socket.Available > 0)
        {
            try { return _socket.ReceiveFrom(into, SocketFlags.None, from); }
            catch (SocketException) { } // longer than we ever send, or the line said something: on to the next
        }
        return 0;
    }

    public void Send(ReadOnlySpan<byte> packet, SocketAddress to)
    {
        try { _socket.SendTo(packet, SocketFlags.None, to); }
        catch (SocketException) { } // a full or missing line loses packets, as any line may
    }

    public void Wait(double seconds) => _socket.Poll((int)Math.Clamp(seconds * 1e6, 0, 1e6), SelectMode.SelectRead);
    public void Dispose() => _socket.Dispose();
}

/// <summary>A bad line in made-up time, for tests: every packet takes this long, some longer, some never come.</summary>
public sealed class PretendLine(int seed, double delay, double jitter, double loss)
{
    sealed class Parcel { public byte[] What = []; public double At; public long Order; public SocketAddress From = null!; }
    readonly Dictionary<SocketAddress, List<Parcel>> _boxes = [];
    readonly Random _random = new(seed);
    long _order;
    int _port = 1000;

    /// <summary>Seconds. Whoever runs the test moves it on.</summary>
    public double Now;
    public double Delay = delay, Jitter = jitter, Loss = loss;
    /// <summary>This share of packets has a few bits turned on the way.</summary>
    public double Turn;
    /// <summary>Somebody in between, who reads every packet and may change it.</summary>
    public Action<byte[]>? Bend;

    public End Open()
    {
        var at = new IPEndPoint(IPAddress.Loopback, _port++).Serialize();
        _boxes[at] = [];
        return new End(this, at);
    }

    public sealed class End(PretendLine line, SocketAddress at) : IWire
    {
        public SocketAddress At => at;
        /// <summary>Bytes received, with what the internet adds to each packet.</summary>
        public long Bytes;
        public int Longest;

        public int Receive(byte[] into, SocketAddress from)
        {
            // several servers may use the line at once, each on a thread of its own
            lock (line._boxes) return Next(into, from);
        }

        int Next(byte[] into, SocketAddress from)
        {
            var box = line._boxes[at];
            Parcel? first = null;
            foreach (var p in box) if (p.At <= line.Now && (first == null || (p.At, p.Order).CompareTo((first.At, first.Order)) < 0)) first = p;
            if (first == null) return 0;
            box.Remove(first);
            first.What.CopyTo(into, 0);
            first.From.Buffer.Span.CopyTo(from.Buffer.Span);
            from.Size = first.From.Size;
            Bytes += first.What.Length + 28;
            Longest = Math.Max(Longest, first.What.Length);
            return first.What.Length;
        }

        public void Send(ReadOnlySpan<byte> packet, SocketAddress to) { lock (line._boxes) Put(packet, to); }

        void Put(ReadOnlySpan<byte> packet, SocketAddress to)
        {
            if (line._random.NextDouble() < line.Loss || !line._boxes.TryGetValue(to, out var box)) return;
            var what = packet.ToArray();
            if (line._random.NextDouble() < line.Turn) for (int i = 0; i < 3; i++) what[line._random.Next(what.Length)] ^= (byte)(1 << line._random.Next(8));
            line.Bend?.Invoke(what);
            box.Add(new Parcel { What = what, At = line.Now + line.Delay + line._random.NextDouble() * line.Jitter, Order = line._order++, From = at });
        }

        public void Wait(double seconds) { }
        public void Dispose() => line._boxes.Remove(at);
    }
}
