using System.Collections.Concurrent;
using System.Diagnostics;
using Rider.Bike.Signals;

namespace Rider.Bike.Ant;

/// <summary>One message to or from a stick: a start byte, the length, what it is, the data, and a check byte.</summary>
public static class Frame
{
    public const byte Start = 0xA4, Event = 0x40, Close = 0x4C, Unassign = 0x41, Assign = 0x42, Period = 0x43, Frequency = 0x45, Key = 0x46, Reset = 0x4A, Open = 0x4B, Request = 0x4D, Broadcast = 0x4E, Acknowledged = 0x4F, Channel = 0x51, SlowSearch = 0x63, FastSearch = 0x44;
    public static byte[] Make(byte what, params ReadOnlySpan<byte> data)
    {
        var b = new byte[data.Length + 4]; b[0] = Start; b[1] = (byte)data.Length; b[2] = what; data.CopyTo(b.AsSpan(3));
        foreach (var x in b.AsSpan(0, b.Length - 1)) b[^1] ^= x;
        return b;
    }
    /// <summary>Takes every whole message off the front of what has come in; rubbish between them is skipped.</summary>
    public static void Split(List<byte> came, Action<byte, byte[]> each)
    {
        var at = 0;
        while (came.Count - at >= 4)
        {
            if (came[at] != Start || came[at + 1] > 40) { at++; continue; }
            var n = came[at + 1] + 4; if (came.Count - at < n) break;
            byte check = 0; for (var i = 0; i < n; i++) check ^= came[at + i];
            if (check != 0) { at++; continue; }
            each(came[at + 2], [.. came.Skip(at + 3).Take(n - 4)]); at += n;
        }
        came.RemoveRange(0, at);
    }
}

/// <summary>
/// ANT+ devices over a USB stick. What they say is put into the same words Bluetooth's devices use, and orders back the other way, so everything behind it is shared.
/// Most trainers speak both; those found here are offered after the Bluetooth ones, because Bluetooth needs no stick.
/// </summary>
public sealed class AntRadio(Func<IStick?>? find = null) : IRadio
{
    // the key every ANT+ device shares, as printed in all open libraries
    static readonly byte[] SharedKey = [0, 0xB9, 0xA5, 0x21, 0xFB, 0xBD, 0x72, 0xC3, 0x45];
    /// <summary>The kinds of device, how often they speak (in 32768ths of a second) and what they are called.</summary>
    static readonly (byte kind, ushort period, string name, Guid[] services)[] Kinds =
    [
        (17, 8192, "ANT+ trainer", [Ids.FitnessMachine]), (11, 8182, "ANT+ power meter", [Ids.CyclingPower]), (120, 8070, "ANT+ heart strap", [Ids.HeartRate]),
        (121, 8086, "ANT+ speed and cadence", [Ids.SpeedCadence]), (122, 8102, "ANT+ cadence", [Ids.SpeedCadence]), (123, 8118, "ANT+ speed", [Ids.SpeedCadence]),
    ];
    const int Channels = 8;

    readonly Func<IStick?> find = find ?? UsbStick.Find;
    readonly Lock gate = new(); // the channels; never held while waiting for the stick
    readonly AntLink?[] channels = new AntLink?[Channels];
    readonly ConcurrentQueue<Found> news = new(); readonly ConcurrentQueue<byte[]> outbox = new();
    Thread? thread; volatile bool run = true, scanning; bool ready;

    /// <summary>Nobody has to own a stick, so there is never anything wrong.</summary>
    public string? Trouble => null;
    public string Prefix => "ant:";
    public void Scan(bool on) { scanning = on; if (on) Begin(); }
    public bool TryFound(out Found found) => news.TryDequeue(out found!);

    void Begin() { lock (gate) { if (thread != null || !run) return; thread = new(Work) { IsBackground = true, Name = "ant" }; thread.Start(); } }

    public async Task<ILink> Open(string address, CancellationToken stop)
    {
        var p = address.Split(':'); // ant:kind:number
        if (p.Length != 3 || !byte.TryParse(p[1], out var kind) || !ushort.TryParse(p[2], out var number)) throw new IOException("not an ANT+ address");
        Begin();
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop); late.CancelAfter(15000);
        AntLink? mine = null;
        try
        {
            while (true)
            {
                late.Token.ThrowIfCancellationRequested();
                lock (gate)
                {
                    if (mine is { Up: false }) mine = null;
                    if (ready && mine == null) mine = Array.Find(channels, c => c != null && c.Kind == kind && c.Number == number) ?? Start(kind, number);
                    if (mine is { Known: true }) { mine.Kept = true; return mine; }
                }
                await Task.Delay(50, late.Token).ConfigureAwait(false);
            }
        }
        catch { if (mine is { Kept: false }) mine.Dispose(); throw; }
    }

    /// <summary>Listens on a free channel for one device, or with number 0 for the nearest of its kind. Null when all are taken.</summary>
    AntLink? Start(byte kind, ushort number)
    {
        var i = Array.IndexOf(channels, null);
        if (i < 0) { i = Array.FindIndex(channels, c => c is { Kept: false, Number: 0 }); if (number == 0 || i < 0) return null; Free(channels[i]!); return null; } // free again once the stick says so
        var period = Array.Find(Kinds, k => k.kind == kind).period; var c = (byte)i;
        var link = new AntLink(this, c, kind, number); channels[i] = link;
        outbox.Enqueue(Frame.Make(Frame.Assign, c, 0, 0));
        outbox.Enqueue(Frame.Make(Frame.Channel, c, (byte)number, (byte)(number >> 8), kind, 0));
        outbox.Enqueue(Frame.Make(Frame.Period, c, (byte)period, (byte)(period >> 8)));
        outbox.Enqueue(Frame.Make(Frame.Frequency, c, 57));
        outbox.Enqueue(Frame.Make(Frame.FastSearch, c, 0)); // the slow search shares the air with the other channels
        outbox.Enqueue(Frame.Make(Frame.SlowSearch, c, 12)); // half a minute
        outbox.Enqueue(Frame.Make(Frame.Open, c));
        return link;
    }

    internal void Free(AntLink link) { link.Down(); outbox.Enqueue(Frame.Make(Frame.Close, link.Channel)); }
    internal void Send(byte[] data) => outbox.Enqueue(data);

    void Work()
    {
        var into = new byte[64]; var came = new List<byte>(); var sweep = Stopwatch.StartNew();
        while (run)
        {
            IStick? stick = null;
            try { stick = find(); } catch { }
            if (stick == null) { for (var i = 0; i < 20 && run; i++) Thread.Sleep(100); continue; }
            try
            {
                came.Clear(); outbox.Clear();
                stick.Write(Frame.Make(Frame.Reset, 0)); Thread.Sleep(500); while (stick.Read(into, 20) > 0) { } // what an earlier program left
                stick.Write(Frame.Make(Frame.Key, SharedKey)); lock (gate) ready = true;
                sweep.Restart(); var first = true;
                while (run)
                {
                    if (first || sweep.ElapsedMilliseconds > 500) { first = false; sweep.Restart(); Sweep(); }
                    while (outbox.TryDequeue(out var o)) stick.Write(o);
                    var n = stick.Read(into, 20); if (n == 0) continue;
                    came.AddRange(into.AsSpan(0, n)); Frame.Split(came, Heard);
                }
                stick.Write(Frame.Make(Frame.Reset, 0));
            }
            catch { } // pulled out: look for it again
            finally { lock (gate) { ready = false; for (var i = 0; i < Channels; i++) { channels[i]?.Down(); channels[i] = null; } } stick.Dispose(); }
        }
    }

    /// <summary>While somebody looks for devices, one channel of each kind listens for whatever is near.</summary>
    void Sweep()
    {
        lock (gate)
        {
            foreach (var c in channels) if (c is { Kept: false, Up: true } && !scanning && c.Number == 0) Free(c);
            if (!scanning) return;
            foreach (var k in Kinds) if (!channels.Any(c => c != null && c.Kind == k.kind && !c.Kept)) Start(k.kind, 0);
            foreach (var c in channels) if (c is { Kept: false, Known: true }) Tell(c);
        }
    }
    void Tell(AntLink c) { var k = Array.Find(Kinds, k => k.kind == c.Kind); news.Enqueue(new($"ant:{c.Kind}:{c.Number}", $"{k.name} {c.Number}", k.services, -200)); }

    void Heard(byte what, byte[] d)
    {
        if (d.Length < 1) return;
        lock (gate)
        {
            var i = d[0] & 31; if (i >= Channels || channels[i] is not { } c) return;
            if (what is Frame.Broadcast or Frame.Acknowledged && d.Length >= 9)
            {
                if (!c.Known && !c.Asked) { c.Asked = true; Send(Frame.Make(Frame.Request, c.Channel, Frame.Channel)); }
                c.Page(d.AsSpan(1, 8), Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
            }
            else if (what == Frame.Channel && d.Length >= 5) { c.Asked = false; var n = (ushort)(d[1] | d[2] << 8); if (n != 0) { c.Number = n; c.Known = true; } }
            else if (what == Frame.Event && d.Length >= 3 && d[1] == Frame.Close && d[2] != 0) { c.Down(); channels[i] = null; } // it was not open
            else if (what == Frame.Event && d.Length >= 3 && d[1] == 1)
                switch (d[2])
                {
                    case 1: break; // nobody there; the channel closes next
                    case 5: c.Arrived(true); break;
                    case 6: c.Arrived(false); break;
                    case 8: Free(c); break; // too many messages missed: gone, or too far away
                    case 7: c.Down(); channels[i] = null; outbox.Enqueue(Frame.Make(Frame.Unassign, (byte)i)); break;
                }
        }
    }

    public void Dispose() { run = false; thread?.Join(1500); }
}

/// <summary>One channel to one device.</summary>
sealed class AntLink(AntRadio radio, byte channel, byte kind, ushort number) : ILink
{
    public byte Channel => channel;
    public byte Kind => kind;
    public ushort Number = number;
    public volatile bool Known, Asked, Kept;
    volatile bool up = true;
    public bool Up => up;
    public ConcurrentQueue<Heard> Inbox { get; } = new();

    ushort speed = 0xFFFF; byte[]? can; TaskCompletionSource<bool>? waiting;
    int powerEvent = -1; double powerAt, beatAt; int beat = -1; bool listened;
    uint wheel; int wheelWas = -1;

    public bool Has(Guid what) => kind switch
    {
        17 => what == Ids.BikeData || what == Ids.MachineControl || what == Ids.MachineFeature || what == Ids.ResistanceRange,
        11 => what == Ids.BikeData, 120 => what == Ids.HeartData, _ => what == Ids.SpeedCadenceData,
    };
    public Task Listen(Guid what) { listened = true; return Task.CompletedTask; }

    public async Task<byte[]> Read(Guid what)
    {
        if (what == Ids.ResistanceRange) return [0, 0, 200, 0, 1, 0]; // 0 to 100 percent, in the half percents that go over the air
        if (what != Ids.MachineFeature) throw new IOException("not told over ANT+");
        for (var i = 0; i < 3 && can == null && up; i++)
        {
            await Deliver([0x46, 255, 255, 255, 255, 4, 0x36, 1]).ConfigureAwait(false);
            for (var k = 0; k < 30 && can == null && up; k++) await Task.Delay(50).ConfigureAwait(false);
        }
        if (can is not { } c) throw new IOException("no answer");
        var f = new byte[8]; // brakes, holds a power, follows a slope
        f[4] = (byte)((c[7] & 1) << 2 | (c[7] & 2) << 2); f[5] = (byte)((c[7] & 4) << 3);
        return f;
    }

    public async Task Tell(Guid what, byte[] d)
    {
        if (what != Ids.MachineControl) throw new IOException("not told over ANT+");
        byte[]? page = null;
        if (d[0] == Machine.Road) { var g = (ushort)Math.Clamp((short)(d[3] | d[4] << 8) + 20000, 0, 40000); page = [0x33, 255, 255, 255, 255, (byte)g, (byte)(g >> 8), d[5] == 0 ? (byte)255 : (byte)Math.Min(254, d[5] * 2)]; }
        else if (d[0] == Machine.Power) { var w = (ushort)(Math.Clamp((int)(short)(d[1] | d[2] << 8), 0, 4000) * 4); page = [0x31, 255, 255, 255, 255, 255, (byte)w, (byte)(w >> 8)]; }
        else if (d[0] == Machine.Level) page = [0x30, 255, 255, 255, 255, 255, 255, Math.Min((byte)200, d[1])];
        else if (d[0] is not (Machine.AskControl or Machine.Start or Machine.Reset)) { Inbox.Enqueue(new(what, [Machine.Answer, d[0], Machine.NotKnown], Now)); return; }
        if (page != null) await Deliver(page).ConfigureAwait(false);
        Inbox.Enqueue(new(what, [Machine.Answer, d[0], Machine.Done], Now));
    }
    static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>Sent with a receipt, and again when none comes.</summary>
    async Task Deliver(byte[] page)
    {
        for (var i = 0; i < 4 && up; i++)
        {
            var w = waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
            radio.Send(Frame.Make(Frame.Acknowledged, [channel, .. page]));
            if (await Task.WhenAny(w.Task, Task.Delay(1500)).ConfigureAwait(false) == w.Task && w.Task.Result) return;
        }
        throw new IOException("the trainer did not take it");
    }
    internal void Arrived(bool ok) => waiting?.TrySetResult(ok);

    internal void Page(ReadOnlySpan<byte> p, double at)
    {
        if (kind == 17 && p[0] == 0x36) can = p.ToArray();
        if (kind == 17 && p[0] == 0x10) speed = (ushort)(p[4] | p[5] << 8);
        if (!listened) return;
        switch (kind)
        {
            case 17 when p[0] == 0x19:
                var w = p[5] | (p[6] & 15) << 8;
                Ride(w == 0xFFF ? -1 : w, p[2], speed, at); break;
            case 11 when p[0] == 0x10:
                // a meter goes on repeating its last message when the crank stands still
                if (p[1] != powerEvent) { powerEvent = p[1]; powerAt = at; }
                var still = at - powerAt > 2.5;
                Ride(still ? 0 : p[6] | p[7] << 8, still ? (byte)0 : p[3], 0xFFFF, at); break;
            case 120:
                if (p[6] != beat) { beat = p[6]; beatAt = at; }
                if (p[7] > 0 && at - beatAt < 6) Say(Ids.HeartData, [0, p[7]], at); break; // no new beat: the strap is off
            case 121: Turns(p[4] | p[5] << 8, p[6] | p[7] << 8, p[0] | p[1] << 8, p[2] | p[3] << 8, at); break;
            case 122: Turns(-1, 0, p[4] | p[5] << 8, p[6] | p[7] << 8, at); break;
            case 123: Turns(p[4] | p[5] << 8, p[6] | p[7] << 8, -1, 0, at); break;
        }
    }

    void Say(Guid what, byte[] data, double at) { if (Inbox.Count < 200) Inbox.Enqueue(new(what, data, at)); }

    /// <summary>As the standard bike message: only what is known is in it.</summary>
    void Ride(int watts, byte cadence, ushort millimetres, double at)
    {
        var b = new List<byte> { 0, 0 };
        void Two(int v) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
        if (millimetres != 0xFFFF) Two(Math.Min(65535, (int)MathF.Round(millimetres * .36f))); else b[0] |= 1;
        if (cadence != 255) { b[0] |= 4; Two(cadence * 2); }
        if (watts >= 0) { b[0] |= 64; Two(watts); }
        Say(Ids.BikeData, [.. b], at);
    }

    void Turns(int wheelTime, int wheelCount, int crankTime, int crankCount, double at)
    {
        var b = new List<byte> { 0 };
        if (wheelTime >= 0)
        {
            if (wheelWas >= 0) wheel += (ushort)(wheelCount - wheelWas); wheelWas = wheelCount; // counts to 65535 here and far beyond in the standard message
            b[0] |= 1; b.AddRange(BitConverter.GetBytes(wheel)); b.AddRange(BitConverter.GetBytes((ushort)wheelTime));
        }
        if (crankTime >= 0) { b[0] |= 2; b.AddRange(BitConverter.GetBytes((ushort)crankCount)); b.AddRange(BitConverter.GetBytes((ushort)crankTime)); }
        Say(Ids.SpeedCadenceData, [.. b], at);
    }

    internal void Down() { up = false; waiting?.TrySetResult(false); }
    public void Dispose() { if (up) radio.Free(this); }
}
