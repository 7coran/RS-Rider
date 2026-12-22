using System.Collections.Concurrent;
using System.Diagnostics;
using Rider.Bike;
using Rider.Bike.Ant;

/// <summary>A stick with a trainer, a strap, a power meter and a speed and cadence sensor in the air, as they sound over ANT+.</summary>
sealed class SimStick : IStick
{
    public readonly List<byte[]> Orders = []; public volatile bool TrainerAway, Pulled, CrankStill; public volatile int LoseOrders;
    readonly ConcurrentQueue<byte[]> say = new(); readonly List<byte> came = [];
    sealed class Ch { public byte Kind; public ushort Number; public bool Open, Linked; public byte Ask; }
    readonly Ch?[] ch = new Ch?[8]; readonly Stopwatch clock = Stopwatch.StartNew(); long tick;
    static readonly Dictionary<byte, ushort> Air = new() { [17] = 4711, [11] = 300, [120] = 52, [121] = 77 };

    void Event(int c, byte code) => say.Enqueue(Frame.Make(Frame.Event, (byte)c, 1, code));
    public void Write(byte[] data) { if (Pulled) throw new IOException(); came.AddRange(data); Frame.Split(came, Told); }
    void Told(byte what, byte[] d)
    {
        var c = d[0];
        switch (what)
        {
            case Frame.Reset: Array.Clear(ch); say.Clear(); break;
            case Frame.Assign: ch[c] = new(); break;
            case Frame.Channel: ch[c]!.Number = (ushort)(d[1] | d[2] << 8); ch[c]!.Kind = d[3]; break;
            case Frame.Open: ch[c]!.Open = true; break;
            case Frame.Close: ch[c]!.Open = false; Event(c, 7); break;
            case Frame.Unassign: ch[c] = null; break;
            case Frame.Request: { var n = Air[ch[c]!.Kind]; say.Enqueue(Frame.Make(Frame.Channel, c, (byte)n, (byte)(n >> 8), ch[c]!.Kind, 5)); break; }
            case Frame.Acknowledged:
                if (LoseOrders > 0) { LoseOrders--; Event(c, 6); break; }
                if (d[1] == 0x46) ch[c]!.Ask = d[7]; else lock (Orders) Orders.Add(d[1..]);
                Event(c, 5); break;
        }
    }
    public int Read(byte[] into, int ms)
    {
        if (Pulled) throw new IOException();
        if (clock.ElapsedMilliseconds / 60 is var t && t != tick)
        {
            tick = t; var n = (byte)tick;
            for (var i = 0; i < 8; i++)
            {
                if (ch[i] is not { Open: true } c || !Air.TryGetValue(c.Kind, out var number) || c.Number != 0 && c.Number != number) continue;
                if (c.Kind == 17 && TrainerAway) { if (c.Linked) { c.Linked = false; Event(i, 8); } continue; }
                c.Linked = true; var turns = (ushort)(tick * 1024 * 60 / 1000);
                byte[] p = c.Kind switch
                {
                    17 when c.Ask == 0x36 => [0x36, 255, 255, 255, 255, 100, 0, 7],
                    17 when n % 2 == 0 => [0x10, 25, 0, 0, 0x40, 0x1F, 255, 0x30], // 8 m/s
                    17 => [0x19, n, 90, 0, 0, 200, 0x10, 0x30],
                    11 => [0x10, CrankStill ? (byte)1 : n, 255, 85, 0, 0, 150, 0],
                    120 => [4, 0, 0, 0, 0, 0, (byte)(n / 14), 141],
                    // one crank turn and two wheel turns a second, the wheel's count about to start over
                    _ => [(byte)turns, (byte)(turns >> 8), (byte)(turns >> 10), 0, (byte)turns, (byte)(turns >> 8), (byte)(65530 + (turns >> 10) * 2), (byte)(65530 + (turns >> 10) * 2 >> 8)],
                };
                c.Ask = 0; say.Enqueue(Frame.Make(Frame.Broadcast, [(byte)i, .. p]));
            }
        }
        if (!say.TryDequeue(out var m)) { Thread.Sleep(Math.Min(ms, 5)); return 0; }
        m.CopyTo(into, 0); return m.Length;
    }
    public void Dispose() { }
}

public static class AntTests
{
    static async Task Until(Func<bool> f, double seconds, string what) { var c = Stopwatch.StartNew(); while (!f()) { if (c.Elapsed.TotalSeconds > seconds) throw new Wrong(what); await Task.Delay(10); } }

    /// <summary>With the real clock and threads: found, paired, ridden, orders lost, trainer away and back, stick pulled out and put back.</summary>
    public static async Task RidingOverAStick()
    {
        var stick = new SimStick(); var radio = new AntRadio(() => stick.Pulled ? null : stick); var link = new BikeLink(new() { Ftp = 200 }, new(), radio); link.Start(); link.Look(true);
        await Until(() => link.Suggestion != null && link.Around.Length >= 4, 6, "finds everything: " + string.Join(", ", link.Around.Select(f => f.Name)));
        Check.That(link.Suggestion!.Address == "ant:17:4711", "offers the trainer");
        foreach (var f in link.Around.Where(f => f.Address is "ant:17:4711" or "ant:120:52")) link.Pair(f); link.Look(false);
        var asking = true; var ask = Task.Run(async () => { while (asking) { link.Ask(BikeAsk.Road(.08f)); await Task.Delay(20); } });
        await Until(() => link.Now is { Connected: true, Watts: 200, Cadence: 90, Heart: 141 }, 8, $"reads {link.Now}");
        Check.That(link.Now.Live.HasFlag(Parts.Slope | Parts.FixedPower), "can do hills and fixed power");
        float Grade() { lock (stick.Orders) return stick.Orders.LastOrDefault(o => o[0] == 0x33) is { } o ? (o[5] | o[6] << 8) / 100f - 200 : -99; }
        await Until(() => Math.Abs(Grade() - 4) < .06f, 8, "the hill arrives"); // half of 8%
        stick.TrainerAway = true; await Until(() => link.Devices[0].Stage == DeviceStage.Lost, 3, "notices it is away"); stick.TrainerAway = false; await Until(() => link.Now.Connected, 12, "comes back");
        stick.LoseOrders = 2; await Until(() => Math.Abs(Grade() - 4) < .06f, 8, "the hill again, though two orders got lost");
        stick.Pulled = true; await Until(() => !link.Now.Connected, 3, "notices the stick is out"); stick.Pulled = false; await Until(() => link.Now.Connected, 15, "and in again");
        asking = false; await ask; await link.DisposeAsync(); Check.That(Math.Abs(Grade()) < .01, "flat at the end: " + Grade());
    }

    public static async Task MeterAndSensorOverAStick()
    {
        var stick = new SimStick(); var link = new BikeLink(new() { Ftp = 200 }, new() { Devices = [new("ant:11:300", "meter"), new("ant:121:77", "sensor")] }, new AntRadio(() => stick)); link.Start();
        await Until(() => link.Now is { Watts: 150, Live: var l } && l.HasFlag(Parts.Speed), 8, "reads both"); await Until(() => Math.Abs(link.Now.Cadence - 60) < 1.5f, 8, "the sensor counts turns: " + link.Now.Cadence);
        stick.CrankStill = true; await Until(() => link.Now.Watts == 0, 5, "a meter that repeats itself is not riding"); await link.DisposeAsync();
    }

    public static void RubbishFromTheStick()
    {
        var random = new Random(5); var all = new List<byte>(); var got = 0; var good = Frame.Make(Frame.Broadcast, 1, 0x19, 2, 90, 0, 0, 200, 0, 0);
        for (var i = 0; i < 2000; i++) { for (var k = random.Next(6); k > 0; k--) all.Add((byte)random.Next(0xA4)); all.AddRange(good); if (i % 3 == 0) Frame.Split(all, (w, d) => { if (w == Frame.Broadcast && d.Length == 9) got++; }); }
        Frame.Split(all, (_, _) => got++); Check.That(got == 2000, "every good message found: " + got);
    }

    public static void TheStickMessageIsAsTheMakerPrintsIt() => Check.That(Convert.ToHexString(Frame.Make(Frame.Reset, 0)) == "A4014A00EF", "reset"); // the one example everybody knows
}
