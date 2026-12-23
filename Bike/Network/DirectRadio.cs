using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Rider.Bike.Signals;

namespace Rider.Bike.Network;

/// <summary>
/// Trainers on the home network or a cable (newer KICKRs, the KICKR BIKE, several others): the same services as over Bluetooth, carried by a plain connection.
/// Steadier than Bluetooth where a trainer has it. They are found by asking the network who offers it.
/// </summary>
public sealed class DirectRadio : IRadio
{
    public string Prefix => "net:";
    const string Service = "_wahoo-fitness-tnp._tcp.local";
    static readonly IPEndPoint Everybody = new(IPAddress.Parse("224.0.0.251"), 5353);
    readonly ConcurrentQueue<Found> found = new();
    CancellationTokenSource? asking;

    public string? Trouble => null; // no network is no trouble: most trainers do without
    public bool TryFound(out Found f) => found.TryDequeue(out f!);

    public void Scan(bool on)
    {
        asking?.Cancel(); asking = null;
        if (!on) return;
        asking = new(); _ = Ask(asking.Token);
    }

    async Task Ask(CancellationToken stop)
    {
        try
        {
            using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
            var question = Names.Question(Service);
            _ = Task.Run(async () => { while (!stop.IsCancellationRequested) { try { await udp.SendAsync(question, Everybody, stop).ConfigureAwait(false); } catch (OperationCanceledException) { return; } catch (SocketException) { } await Task.Delay(3000, stop).ConfigureAwait(false); } }, stop);
            while (!stop.IsCancellationRequested)
            {
                var m = await udp.ReceiveAsync(stop).ConfigureAwait(false);
                if (Names.Answer(m.Buffer, Service, out var name, out var port)) found.Enqueue(new($"net:{m.RemoteEndPoint.Address}:{port}", name, [Ids.FitnessMachine], -30));
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
    }

    public async Task<ILink> Open(string address, CancellationToken stop)
    {
        if (!address.StartsWith("net:") || !IPEndPoint.TryParse(address[4..], out var end)) throw new IOException("not a network address");
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(end, stop).ConfigureAwait(false);
            var link = new DirectLink(tcp);
            await link.Learn().ConfigureAwait(false);
            return link;
        }
        catch { tcp.Dispose(); throw; }
    }
    public void Dispose() => asking?.Cancel();
}

/// <summary>Just enough of the network's own directory to ask one question and read the answer.</summary>
public static class Names
{
    public static byte[] Question(string name)
    {
        var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var p in name.Split('.')) { b.Add((byte)p.Length); b.AddRange(Encoding.ASCII.GetBytes(p)); }
        b.AddRange([0, 0, 12, 0x80, 1]); // who offers it; answer to me alone
        return [.. b];
    }
    public static bool Answer(byte[] d, string service, out string name, out int port)
    {
        name = ""; port = 0;
        if (d.Length < 12 || (d[2] & 0x80) == 0) return false;
        int questions = d[4] << 8 | d[5], records = (d[6] << 8 | d[7]) + (d[8] << 8 | d[9]) + (d[10] << 8 | d[11]), at = 12;
        for (var i = 0; i < questions; i++) { if (Name(d, ref at) == null) return false; at += 4; }
        for (var i = 0; i < records; i++)
        {
            var who = Name(d, ref at); if (who == null || at + 10 > d.Length) break;
            int type = d[at] << 8 | d[at + 1], size = d[at + 8] << 8 | d[at + 9]; at += 10;
            if (at + size > d.Length) break;
            if (type == 33 && size > 6 && who.EndsWith(service, StringComparison.OrdinalIgnoreCase)) { port = d[at + 4] << 8 | d[at + 5]; name = who.Length > service.Length ? who[..^(service.Length + 1)] : who; }
            at += size;
        }
        return port > 0;
    }
    static string? Name(byte[] d, ref int at)
    {
        var s = new StringBuilder(); int p = at, jumps = 0; var jumped = false;
        while (p < d.Length)
        {
            int n = d[p];
            if (n == 0) { if (!jumped) at = p + 1; return s.ToString(); }
            if ((n & 0xC0) == 0xC0)
            {
                if (p + 1 >= d.Length || ++jumps > 20) return null;
                if (!jumped) at = p + 2; jumped = true; p = (n & 63) << 8 | d[p + 1]; continue;
            }
            if (p + 1 + n > d.Length) return null;
            if (s.Length > 0) s.Append('.'); s.Append(Encoding.UTF8.GetString(d, p + 1, n)); p += n + 1;
        }
        return null;
    }
}

/// <summary>The messages: six bytes of head, then a name of 16 bytes and what belongs to it.</summary>
public sealed class DirectLink : ILink
{
    public const byte Services = 1, Contents = 2, ReadIt = 3, WriteIt = 4, Notify = 5, Heard = 6;
    readonly TcpClient tcp; readonly NetworkStream stream; readonly HashSet<Guid> has = [];
    readonly ConcurrentDictionary<byte, TaskCompletionSource<byte[]>> waiting = new();
    readonly SemaphoreSlim one = new(1); byte number; volatile bool up = true;
    public ConcurrentQueue<Signals.Heard> Inbox { get; } = new();
    public bool Up => up;
    public bool Has(Guid what) => has.Contains(what);

    public DirectLink(TcpClient tcp) { this.tcp = tcp; stream = tcp.GetStream(); _ = Listen(); }

    public static byte[] Pack(byte kind, byte number, byte result, ReadOnlySpan<byte> body)
    {
        var b = new byte[6 + body.Length]; b[0] = 1; b[1] = kind; b[2] = number; b[3] = result; BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), (ushort)body.Length); body.CopyTo(b.AsSpan(6)); return b;
    }
    /// <summary>Names travel with their first byte first.</summary>
    public static byte[] Bytes(Guid g) => g.ToByteArray(bigEndian: true);
    public static Guid ToGuid(ReadOnlySpan<byte> b) => new(b[..16], bigEndian: true);

    public async Task Learn()
    {
        var s = await Ask(Services, []).ConfigureAwait(false);
        for (var i = 0; i + 16 <= s.Length; i += 16)
        {
            var c = await Ask(Contents, s.AsMemory(i, 16).ToArray()).ConfigureAwait(false);
            for (var k = 16; k + 17 <= c.Length; k += 17) has.Add(ToGuid(c.AsSpan(k)));
        }
    }
    public async Task<byte[]> Read(Guid what) { var b = await Ask(ReadIt, Bytes(what)).ConfigureAwait(false); return b.Length >= 16 ? b[16..] : []; }
    public Task Listen(Guid what) => Ask(Notify, [.. Bytes(what), 1]);
    public Task Tell(Guid what, byte[] data) => Ask(WriteIt, [.. Bytes(what), .. data]);

    async Task<byte[]> Ask(byte kind, byte[] body)
    {
        if (!up) throw new IOException("the connection is down");
        var wait = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously); byte n;
        await one.WaitAsync().ConfigureAwait(false);
        try { n = number++; waiting[n] = wait; await stream.WriteAsync(Pack(kind, n, 0, body)).ConfigureAwait(false); }
        catch { up = false; throw; }
        finally { one.Release(); }
        try { return await wait.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); } finally { waiting.TryRemove(n, out _); }
    }

    async Task Listen()
    {
        var head = new byte[6];
        try
        {
            while (true)
            {
                await stream.ReadExactlyAsync(head).ConfigureAwait(false);
                if (head[0] != 1) throw new IOException("not the language we speak");
                var body = new byte[BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4))];
                await stream.ReadExactlyAsync(body).ConfigureAwait(false);
                if (head[1] == Heard) { if (body.Length >= 16) Inbox.Enqueue(new(ToGuid(body), body[16..], Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency)); }
                else if (waiting.TryGetValue(head[2], out var w)) { if (head[3] == 0) w.TrySetResult(body); else w.TrySetException(new IOException("refused: " + head[3])); }
            }
        }
        catch (Exception e) { up = false; foreach (var w in waiting.Values) w.TrySetException(new IOException("the connection broke", e)); }
    }
    public void Dispose() { up = false; tcp.Dispose(); }
}
