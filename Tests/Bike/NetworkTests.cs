using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Rider.Bike;
using Rider.Bike.Network;
using Rider.Bike.Signals;
using Rider.Bike.Sim;

/// <summary>A trainer on a real connection, on this computer: the way newer KICKRs talk over the network.</summary>
sealed class NetworkTrainer : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0); readonly CancellationTokenSource stop = new(); TcpClient? now;
    public readonly List<byte[]> Orders = []; public volatile bool Refuse; public int Watts = 180;
    public string Address => "net:127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
    public NetworkTrainer() { listener.Start(); _ = Task.Run(async () => { while (!stop.IsCancellationRequested) { var c = await listener.AcceptTcpClientAsync(stop.Token); if (Refuse) { c.Dispose(); continue; } now = c; _ = Serve(c); } }); }
    public void Cut() => now?.Dispose();
    async Task Serve(TcpClient c)
    {
        try
        {
            var s = c.GetStream(); var head = new byte[6]; var one = new SemaphoreSlim(1); var telling = false;
            async Task Send(byte kind, byte n, byte result, byte[] body) { await one.WaitAsync(); try { var m = DirectLink.Pack(kind, n, result, body); await s.WriteAsync(m.AsMemory(0, 4)); await s.FlushAsync(); await s.WriteAsync(m.AsMemory(4)); } finally { one.Release(); } } // in two pieces, as networks do
            while (true)
            {
                await s.ReadExactlyAsync(head); var body = new byte[BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4))]; await s.ReadExactlyAsync(body);
                switch (head[1])
                {
                    case DirectLink.Services: await Send(1, head[2], 0, DirectLink.Bytes(Ids.FitnessMachine)); break;
                    case DirectLink.Contents: await Send(2, head[2], 0, [.. body, .. DirectLink.Bytes(Ids.BikeData), 4, .. DirectLink.Bytes(Ids.MachineControl), 10]); break;
                    case DirectLink.ReadIt: await Send(3, head[2], 4, []); break;
                    case DirectLink.WriteIt: lock (Orders) Orders.Add(body[16..]); await Send(4, head[2], 0, body[..16]); await Send(6, 0, 0, [.. DirectLink.Bytes(Ids.MachineControl), 0x80, body[16], 1]); break;
                    case DirectLink.Notify:
                        await Send(5, head[2], 0, body[..16]);
                        if (!telling) { telling = true; _ = Task.Run(async () => { try { for (var i = 0; ; i++) { await Send(6, 0, 0, [.. DirectLink.Bytes(Ids.BikeData), 0x44, 0, (byte)i, 11, 180, 0, (byte)Watts, 0]); await Task.Delay(50); } } catch { } }); }
                        break;
                }
            }
        }
        catch { }
    }
    public void Dispose() { stop.Cancel(); Cut(); listener.Stop(); }
}

public static class NetworkTests
{
    static async Task Until(Func<bool> f, double seconds, string what) { var c = Stopwatch.StartNew(); while (!f()) { if (c.Elapsed.TotalSeconds > seconds) throw new Wrong(what); await Task.Delay(10); } }

    /// <summary>With the real clock and the real thread: connect, ride, follow a hill, lose the line, find it again, let go at the end.</summary>
    public static async Task TrainerOnTheNetwork()
    {
        using var t = new NetworkTrainer(); var link = new BikeLink(new() { Ftp = 200 }, new() { Devices = [new(t.Address, "KICKR NET")] }, new DirectRadio()); link.Start();
        var asking = true; var ask = Task.Run(async () => { while (asking) { link.Ask(BikeAsk.Road(.08f)); await Task.Delay(20); } });
        byte[][] Slopes() { lock (t.Orders) return [.. t.Orders.Where(o => o[0] == Machine.Road)]; } int Last() => Slopes() is { Length: > 0 } s ? BinaryPrimitives.ReadInt16LittleEndian(s[^1].AsSpan(3)) : 0;
        await Until(() => link.Now.Connected, 5, "connects"); await Until(() => Math.Abs(link.Now.Watts - 180) < 1 && link.Now.Cadence == 90, 3, "reads"); await Until(() => Last() > 100, 5, "the hill arrives");
        t.Cut(); await Until(() => link.Devices[0].Stage == DeviceStage.Lost, 3, "notices the cut"); await Until(() => link.Now.Connected, 5, "comes back"); await Until(() => Last() > 100, 5, "with the hill");
        asking = false; await ask; await link.DisposeAsync(); Check.That(Last() == 0, "flat at the end: " + Last());
    }
    public static void NetworkNamesAreRead()
    {
        Check.That(Names.Question("_a._tcp.local").Length == 12 + 3 + 5 + 6 + 1 + 4, "question");
        byte[] L(string s) => [(byte)s.Length, .. System.Text.Encoding.ASCII.GetBytes(s)];
        byte[] m = [0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 1, .. L("_wahoo-fitness-tnp"), .. L("_tcp"), .. L("local"), 0, 0, 12, 0, 1, 0, 0, 0, 9, 0, 8, .. L("KICKR"), 0xC0, 12, 0xC0, 53, 0, 33, 0x80, 1, 0, 0, 0, 9, 0, 8, 0, 0, 0, 0, 0x90, 0x04, 0xC0, 12];
        Check.That(Names.Answer(m, "_wahoo-fitness-tnp._tcp.local", out var n, out var port) && n == "KICKR" && port == 0x9004, $"answer: {n} {port}");
        var random = new Random(3); for (var i = 0; i < 200000; i++) { var d = m.ToArray(); for (var k = 0; k < 4; k++) d[random.Next(d.Length)] = (byte)random.Next(256); Names.Answer(d.AsSpan(0, random.Next(d.Length)).ToArray(), "_wahoo-fitness-tnp._tcp.local", out _, out _); }
    }
}
