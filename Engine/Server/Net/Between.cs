using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Sapien.Online;

/// <summary>Carries whole letters from one server to its neighbour and back, in order, none lost while it holds.</summary>
public interface IBetween : IDisposable
{
    /// <summary>Goes up whenever the line was made anew: everything has to be told from the start. 0 = there is none now.</summary>
    int Times { get; }
    void Send(ReadOnlySpan<byte> letter);
    /// <summary>The next letter that has come, or null. <paramref name="at"/> is when it came, on the clock of <see cref="Stopwatch"/>.</summary>
    byte[]? Take(out long at);
    /// <summary>Until something comes, or this long.</summary>
    void Wait(double seconds);
}

/// <summary>For tests: a line between two servers in made-up time.</summary>
public sealed class PretendBetween : IBetween
{
    readonly Queue<(byte[] what, double at)> _in = new();
    PretendBetween _other = null!;
    readonly Func<double> _now;
    /// <summary>Seconds each way. May change at any time; order is kept.</summary>
    public double Delay;
    public int Times { get; private set; } = 1;
    public long Bytes;
    double _last;
    PretendBetween(Func<double> now) => _now = now;
    public static (PretendBetween, PretendBetween) Pair(Func<double> now) { var (a, b) = (new PretendBetween(now), new PretendBetween(now)); (a._other, b._other) = (b, a); return (a, b); }
    public void Send(ReadOnlySpan<byte> letter)
    {
        if (Times == 0) return;
        Bytes += letter.Length;
        _last = Math.Max(_last, _now() + Delay);
        lock (_other._in) { _other._in.Enqueue((letter.ToArray(), _last)); Monitor.PulseAll(_other._in); }
    }
    public byte[]? Take(out long at) { at = 0; lock (_in) return _in.TryPeek(out var one) && one.at <= _now() ? _in.Dequeue().what : null; }
    /// <summary>The other server does the same moment on another thread: truly waits for it, unless what it says is still on its way in made-up time.</summary>
    public void Wait(double seconds) { lock (_in) if (Delay == 0 && Times != 0 && _in.Count == 0) Monitor.Wait(_in, TimeSpan.FromSeconds(seconds)); }
    int _was = 1;
    public bool Broken => Times == 0;
    /// <summary>The line breaks, on both sides; what was on its way is lost.</summary>
    public void Cut() { foreach (var e in new[] { this, _other }) { if (e.Times != 0) e._was = e.Times; e.Times = 0; lock (e._in) e._in.Clear(); } }
    /// <summary>Seconds each way from now on, both ways.</summary>
    public void Late(double seconds) => Delay = _other.Delay = seconds;
    public void Mend() { foreach (var e in new[] { this, _other }) e.Times = e._was + 1; }
    public void Dispose() { }
}

/// <summary>
/// TCP between two machines, encrypted, for whoever knows the secret and nobody else. One side calls, the other listens; when the line breaks it is made again.
/// Letters are sent and read by threads of their own.
/// </summary>
public sealed class TcpBetween : IBetween
{
    const int MostLetter = 64 << 20;
    readonly byte[] _secret;
    readonly IPEndPoint _there;
    readonly TcpListener? _listener;
    readonly Thread _thread;
    readonly ConcurrentQueue<(byte[] what, long at)> _in = new();
    readonly SemaphoreSlim _came = new(0);
    BlockingCollection<(byte[] what, int length)>? _out;
    readonly ConcurrentBag<byte[]> _spare = [];
    volatile int _times;
    volatile bool _over;
    Socket? _socket;
    int _count;
    public int Times => _times;

    /// <param name="secret">32 bytes that both servers were given.</param>
    /// <param name="listens">This side waits at <paramref name="there"/>, an address of its own; the other calls it.</param>
    public TcpBetween(IPEndPoint there, byte[] secret, bool listens)
    {
        if (secret.Length < 16) throw new ArgumentException("the secret is too short");
        (_there, _secret) = (there, secret);
        if (listens) { _listener = new TcpListener(there); _listener.Start(1); }
        _thread = new Thread(Keep) { IsBackground = true, Name = "neighbour" };
        _thread.Start();
    }

    void Keep()
    {
        while (!_over)
        {
            try
            {
                Socket s;
                if (_listener != null) s = _listener.AcceptSocket();
                else { s = new Socket(_there.AddressFamily, SocketType.Stream, ProtocolType.Tcp); s.Connect(_there); }
                using (s) Talk(s);
            }
            catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException or InvalidDataException) { }
            _times = 0;
            if (!_over) Thread.Sleep(200);
        }
    }

    void Talk(Socket s)
    {
        _socket = s;
        s.NoDelay = true;
        s.SendBufferSize = s.ReceiveBufferSize = 4 << 20;
        s.ReceiveTimeout = 5000;
        // a number of each side's own, so that no key is ever used twice; whoever lacks the secret cannot write a letter that opens
        var mine = RandomNumberGenerator.GetBytes(32);
        s.Send(mine);
        var theirs = new byte[32];
        Fill(s, theirs, 32);
        if (mine.AsSpan().SequenceEqual(theirs)) throw new InvalidDataException();
        bool first = _listener != null;
        byte[] both = [.. first ? mine : theirs, .. first ? theirs : mine];
        using Cipher send = new(_secret, both, first), read = new(_secret, both, first);
        using var outbox = new BlockingCollection<(byte[] what, int length)>(256);
        var writer = new Thread(() =>
        {
            try { foreach (var (what, length) in outbox.GetConsumingEnumerable()) { int n = send.Close(what, length, 4); BinaryPrimitives.WriteInt32LittleEndian(what, n - 4); for (int at = 0; at < n;) at += s.Send(what.AsSpan(at, n - at)); _spare.Add(what); } }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { try { s.Close(); } catch (SocketException) { } }
        }) { IsBackground = true, Name = "neighbour, sending" };
        writer.Start();
        try
        {
            // the first letter proves that they know the secret
            outbox.Add((new byte[4 + Cipher.Head + Cipher.Tag], 4 + Cipher.Head));
            var size = new byte[4];
            bool known = false;
            while (!_over)
            {
                Fill(s, size, 4);
                int n = BinaryPrimitives.ReadInt32LittleEndian(size);
                if (n < Cipher.Head + Cipher.Tag || n > (known ? MostLetter : 256)) throw new InvalidDataException();
                var letter = new byte[n];
                Fill(s, letter, n);
                long at = Stopwatch.GetTimestamp();
                int length = read.Open(letter);
                if (length == 0) throw new InvalidDataException();
                if (!known) { known = true; while (_in.TryDequeue(out _)) { } _out = outbox; _times = ++_count; continue; }
                _in.Enqueue((letter[Cipher.Head..length], at));
                _came.Release();
            }
        }
        finally { _out = null; _times = 0; outbox.CompleteAdding(); s.Close(); writer.Join(); }
    }

    static void Fill(Socket s, byte[] into, int n)
    {
        for (int at = 0; at < n;) { int got = s.Receive(into.AsSpan(at, n - at)); if (got == 0) throw new IOException(); at += got; }
    }

    public void Send(ReadOnlySpan<byte> letter)
    {
        if (_out is not { } box) return;
        int need = 4 + Cipher.Head + letter.Length + Cipher.Tag;
        if (!_spare.TryTake(out var b) || b.Length < need) b = new byte[need * 5 / 4];
        letter.CopyTo(b.AsSpan(4 + Cipher.Head));
        // so far behind that the box is full: the line is as good as broken
        try { if (!box.TryAdd((b, 4 + Cipher.Head + letter.Length))) _socket?.Close(); }
        catch (InvalidOperationException) { }
    }

    public byte[]? Take(out long at)
    {
        if (!_in.TryDequeue(out var one)) { at = 0; return null; }
        _came.Wait(0);
        at = one.at;
        return one.what;
    }

    public void Wait(double seconds) { if (_in.IsEmpty && _came.Wait(TimeSpan.FromSeconds(seconds))) _came.Release(); }

    public void Dispose()
    {
        _over = true;
        _listener?.Stop();
        try { _socket?.Close(); } catch (SocketException) { }
        _thread.Join(2000);
    }
}

/// <summary>A letter being written or read: plain values one after the other.</summary>
sealed class Bale
{
    byte[] _b = new byte[1 << 16];
    int _p, _end;
    public int Length => _p;
    public ReadOnlySpan<byte> All => _b.AsSpan(0, _p);
    public Bale() { }
    public Bale(byte[] read) => (_b, _end) = (read, read.Length);
    public void Clear() => _p = 0;
    public bool More => _p < _end;

    void Room(int n) { if (_b.Length < _p + n) Array.Resize(ref _b, Math.Max(_b.Length * 2, _p + n)); }
    public void Put<T>(in T v) where T : unmanaged { int n = Marshal<T>(); Room(n); MemoryMarshal.Write(_b.AsSpan(_p), in v); _p += n; }
    public T Get<T>() where T : unmanaged
    {
        int n = Marshal<T>();
        if (_p + n > _end) throw new InvalidDataException("a neighbour's letter ends too soon");
        var v = MemoryMarshal.Read<T>(_b.AsSpan(_p));
        _p += n;
        return v;
    }
    static int Marshal<T>() where T : unmanaged => System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
    public void Put(ReadOnlySpan<byte> bytes) { Room(bytes.Length + 4); Put(bytes.Length); bytes.CopyTo(_b.AsSpan(_p)); _p += bytes.Length; }
    public byte[] GetBytes()
    {
        int n = Get<int>();
        if (n < 0 || _p + n > _end) throw new InvalidDataException("a neighbour's letter ends too soon");
        _p += n;
        return _b[(_p - n).._p];
    }
    public void Append(Bale other) { Room(other._p); other.All.CopyTo(_b.AsSpan(_p)); _p += other._p; }

    /// <summary>What differs from what the reader has.</summary>
    public void Differ<T>(in T now, in T before) where T : unmanaged
    {
        Room(Plain<T>.Words * 34 / 8 + 16);
        var w = new BitWriter(_b, _p);
        Plain<T>.Write(ref w, in now, in before);
        _p = w.Finish();
    }
    public T Differ<T>(in T before) where T : unmanaged
    {
        var r = new BitReader(_b, _p, _end);
        var now = Plain<T>.Read(ref r, in before);
        if (r.Bad) throw new InvalidDataException("a neighbour's letter ends too soon");
        _p = r.Place;
        return now;
    }
}
