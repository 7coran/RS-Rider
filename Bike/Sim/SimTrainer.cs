using System.Buffers.Binary;
using System.Collections.Concurrent;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>What can go wrong with a real one. Everything may be changed during a ride.</summary>
public sealed class Mishaps
{
    /// <summary>Not to be found: switched off, too far, or taken by another program.</summary>
    public bool Gone;
    /// <summary>Connected but says nothing more, and does not say that it is gone.</summary>
    public bool Mute;
    /// <summary>Orders are never answered.</summary>
    public bool Deaf;
    /// <summary>Refuses every order, as when another program has control.</summary>
    public bool Taken;
    /// <summary>Every n-th message is cut short, empty, or full of rubbish.</summary>
    public int RubbishEvery;
    /// <summary>Every n-th message claims far too many watts.</summary>
    public int SpikeEvery;
    /// <summary>Repeats its last power although nobody pedals.</summary>
    public bool Stuck;
    /// <summary>Takes every order and never gets heavier or lighter by it.</summary>
    public bool Limp;
    /// <summary>Does what it is told so many seconds later.</summary>
    public float Late;
    /// <summary>Never tells how fast the legs turn.</summary>
    public bool NoCadence;
    /// <summary>Counts two turns for one when the legs turn slower than this.</summary>
    public float DoublesBelow;
}

public enum SimKind { Kickr, KickrOldFirmware, PowerMeter, SpeedSensor, CadenceSensor, HeartStrap, LevelOnly }

/// <summary>
/// A trainer or sensor that exists only here, with a rider on it. It speaks the same bytes as a real one, so everything behind the radio is tried for real.
/// Runs on the clock of whoever steps it.
/// </summary>
public sealed class SimTrainer(SimKind kind, string address, IPedals legs, float ftp = 200) : IRadio
{
    public readonly Mishaps Mishaps = new();
    public string Address => address;
    public SimKind Kind => kind;
    public readonly List<byte[]> Orders = [];
    public Order Now { get; private set; } Order real; readonly Queue<(double At, Order What)> later = new();
    public string Firmware = "";
    /// <summary>What the rider puts out and how fast the legs turn.</summary>
    public float Watts { get; private set; }
    public float Cadence { get; private set; }
    public float Level { get; private set; }
    public int Opened { get; private set; }
    /// <summary>The gear on the bike: turns of the wheel for one of the cranks.</summary>
    public float Ratio = 2.6f;
    /// <summary>The most the rider can push in these legs, in newton metres; a fixed power above what that gives at their cadence slows them down.</summary>
    public float Torque = 90;
    /// <summary>Above 0: the script only says how the legs turn, and what they put out follows from gear and slope as on a real one that reckons with this many kilograms.</summary>
    public float Rolls; float pull;
    double clock, lastSent; int sent; float wheelTurns, crankTurns, wheelAt, crankAt, slowed = 1; Link? link; bool scan;
    readonly ConcurrentQueue<Found> founds = new(); double scanAt;
    byte[] lastPower = [];
    float spin; bool spinning;

    static readonly Guid[] KickrHas = [Ids.BikeData, Ids.MachineControl, Ids.MachineFeature, Ids.PowerRange, Ids.MachineStatus, Ids.PowerData, Ids.WahooControl];
    Guid[] Chars => kind switch
    {
        SimKind.Kickr => KickrHas, SimKind.KickrOldFirmware => [Ids.PowerData, Ids.WahooControl], SimKind.PowerMeter => [Ids.PowerData, Ids.BatteryLevel],
        SimKind.SpeedSensor or SimKind.CadenceSensor => [Ids.SpeedCadenceData, Ids.BatteryLevel], SimKind.HeartStrap => [Ids.HeartData, Ids.BatteryLevel],
        _ => [Ids.BikeData, Ids.MachineControl, Ids.MachineFeature, Ids.ResistanceRange],
    };
    Guid[] Services => kind switch
    {
        SimKind.Kickr => [Ids.FitnessMachine, Ids.CyclingPower], SimKind.KickrOldFirmware or SimKind.PowerMeter => [Ids.CyclingPower],
        SimKind.SpeedSensor or SimKind.CadenceSensor => [Ids.SpeedCadence], SimKind.HeartStrap => [Ids.HeartRate], _ => [Ids.FitnessMachine],
    };
    string Name => kind switch { SimKind.Kickr or SimKind.KickrOldFirmware => "KICKR SIM", SimKind.HeartStrap => "HEART SIM", _ => kind + " SIM" };

    /// <summary>Cuts the connection, as a dropout does.</summary>
    public void Drop() { link?.Break(); link = null; }

    public void Step(double time)
    {
        var dt = (float)Math.Clamp(time - clock, 0, .5); clock = time;
        if (Mishaps.Gone && link != null) Drop();
        if (scan && !Mishaps.Gone && time >= scanAt) { scanAt = time + 1; founds.Enqueue(new(address, Name, Services, -50)); }
        if (later.Count == 0 || later.Last().What != Now) later.Enqueue((time, Now)); while (later.Count > 0 && time - later.Peek().At >= Mishaps.Late) real = later.Dequeue().What; if (Mishaps.Limp) real = Order.Flat;
        legs.Step(dt, ftp, out var w, out var c, out var heart);
        if (real.Fixed && c > 0)
        {
            // the trainer holds the power, so the legs answer with cadence: below what they can push they keep it, above it they are ground down
            var most = Torque * c * slowed / 60 * 2 * MathF.PI;
            slowed = Math.Clamp(slowed + (real.Watts > most ? -.25f : .25f) * dt, .05f, 1);
            c *= slowed; w = Math.Min(real.Watts, Torque * c / 60 * 2 * MathF.PI);
        }
        else slowed = 1;
        if (Rolls > 0 && !real.Fixed && c > 0)
        {
            var v = c / 60 * Ratio * 2.105f; var force = MathF.Max(0, Rolls * 9.80665f * (real.Slope + .004f) + .255f * v * v);
            pull += (force - pull) * Math.Min(1, dt / .8f); w = pull * v + 6;
        }
        Watts = w; Cadence = c;
        crankTurns += c / 60 * dt; if (MathF.Floor(crankTurns) > MathF.Floor(crankTurns - c / 60 * dt)) crankAt = (float)(time % 64);
        var wheel = c / 60 * Ratio; if (spinning) wheel = spin;
        wheelTurns += wheel * dt; if (MathF.Floor(wheelTurns) > MathF.Floor(wheelTurns - wheel * dt)) wheelAt = (float)(time % 64);
        if (time - lastSent >= (kind is SimKind.Kickr or SimKind.LevelOnly ? .5 : 1) && link is { } l && !Mishaps.Mute) { lastSent = time; sent++; Send(l, heart); }
    }

    void Send(Link l, float heart)
    {
        switch (kind)
        {
            case SimKind.Kickr: Say(l, Ids.BikeData, Bike()); Say(l, Ids.PowerData, Power(true)); break;
            case SimKind.LevelOnly: Say(l, Ids.BikeData, Bike()); break;
            case SimKind.KickrOldFirmware or SimKind.PowerMeter: Say(l, Ids.PowerData, Power(kind == SimKind.KickrOldFirmware)); break;
            case SimKind.SpeedSensor: { var b = new byte[7]; b[0] = 1; BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(1), (uint)wheelTurns); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(5), (ushort)(int)(wheelAt * 1024)); Say(l, Ids.SpeedCadenceData, b); break; }
            case SimKind.CadenceSensor: { var b = new byte[5]; b[0] = 2; BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)crankTurns); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(3), (ushort)(int)(crankAt * 1024)); Say(l, Ids.SpeedCadenceData, b); break; }
            case SimKind.HeartStrap: Say(l, Ids.HeartData, [0, (byte)heart]); break;
        }
    }
    float Counted => Cadence < Mishaps.DoublesBelow ? Cadence * 2 : Cadence;
    byte[] Bike()
    {
        var b = new byte[8]; b[0] = (byte)(Mishaps.NoCadence ? 0x40 : 0x44);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)(Cadence / 60 * Ratio * 2.105f * 360));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), (ushort)(Counted * 2));
        if (Mishaps.NoCadence) { BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(4), (short)MathF.Round(Watts)); return b[..6]; }
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(6), (short)MathF.Round(Watts));
        return b;
    }
    byte[] Power(bool wheel)
    {
        var b = new byte[wheel ? 14 : 8]; b[0] = (byte)(wheel ? 0x30 : 0x20);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(2), (short)MathF.Round(Watts));
        var p = 4;
        if (wheel) { BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)wheelTurns); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(8), (ushort)(int)(wheelAt * 2048)); p = 10; }
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(p), (ushort)crankTurns); BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(p + 2), (ushort)(int)(crankAt * 1024));
        return Mishaps.NoCadence && wheel ? [(byte)0x10, .. b[1..10]] : b;
    }
    void Say(Link l, Guid from, byte[] d)
    {
        if (Mishaps.Stuck) { if (lastPower.Length > 0 && from == Ids.BikeData) d = lastPower; } else if (from == Ids.BikeData) lastPower = d;
        if (Mishaps.SpikeEvery > 0 && sent % Mishaps.SpikeEvery == 0 && from == Ids.BikeData) { d = [.. d]; BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(6), sent % 2 == 0 ? (short)2300 : (short)-900); }
        if (Mishaps.RubbishEvery > 0 && sent % Mishaps.RubbishEvery == 0) d = (sent / Mishaps.RubbishEvery % 3) switch { 0 => [], 1 => d[..(d.Length / 2)], _ => [.. d.Select((x, i) => (byte)(x * 73 + i * 151 + sent))] };
        if (l.Listening.ContainsKey(from)) l.Inbox.Enqueue(new(from, d, clock));
    }

    /// <summary>Plays out a calibration: the wheel reached its speed, then ran out.</summary>
    public void FinishSpinDown(bool good) { spinning = false; if (link is { } l) { l.Inbox.Enqueue(new(Ids.MachineStatus, [0x14, 4], clock)); l.Inbox.Enqueue(new(Ids.MachineStatus, [0x14, (byte)(good ? 2 : 3)], clock)); } }

    Task Told(Link l, Guid what, byte[] d)
    {
        if (!l.Up) return Task.FromException(new IOException("down"));
        if (Mishaps.Deaf) return new TaskCompletionSource().Task;
        Orders.Add(d);
        if (what == Ids.WahooControl)
        {
            if (d[0] == 0x46) Now = new(false, 0, BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(1)) / 32767.5f - 1);
            if (d[0] == 0x42) Now = new(true, BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(1)), 0);
            return Task.CompletedTask;
        }
        if (what != Ids.MachineControl) return Task.CompletedTask;
        byte result = Machine.Done; byte[] more = [];
        if (Mishaps.Taken) result = Machine.NotAllowed;
        else if (d[0] == Machine.Road) { if (kind == SimKind.LevelOnly) result = Machine.NotKnown; else Now = new(false, 0, BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(3)) / 10000f); }
        else if (d[0] == Machine.Power) { if (kind == SimKind.LevelOnly) result = Machine.NotKnown; else Now = new(true, BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(1)), 0); }
        else if (d[0] == Machine.Level) Level = d[1] / 10f;
        else if (d[0] == Machine.SpinDown) { more = [0x10, 0x0E, 0x30, 0x2A]; spinning = true; spin = 5; } // 36 to 108 km/h in hundredths
        l.Inbox.Enqueue(new(Ids.MachineControl, [Machine.Answer, d[0], result, .. more], clock));
        return Task.CompletedTask;
    }

    // ---------- as a radio ----------
    public string? Trouble => null;
    public void Scan(bool on) { scan = on; scanAt = 0; }
    public bool TryFound(out Found found) => founds.TryDequeue(out found!);
    public Task<ILink> Open(string a, CancellationToken stop)
    {
        if (a != address || Mishaps.Gone) return Task.FromException<ILink>(new IOException("not there"));
        Opened++; link?.Break(); link = new(this); Now = Order.Flat; // a real one forgets what it was told, too
        return Task.FromResult<ILink>(link);
    }
    public void Dispose() { }

    sealed class Link(SimTrainer t) : ILink
    {
        public readonly ConcurrentDictionary<Guid, bool> Listening = new();
        public ConcurrentQueue<Heard> Inbox { get; } = new();
        public bool Up { get; private set; } = true;
        public void Break() => Up = false;
        public bool Has(Guid what) => t.Chars.Contains(what) || what == Ids.Firmware && t.Firmware != "";
        public Task Listen(Guid what) { Listening[what] = true; return Task.CompletedTask; }
        public Task Tell(Guid what, byte[] data) => t.Told(this, what, data);
        public Task<byte[]> Read(Guid what)
        {
            byte[] d = what == Ids.MachineFeature ? [2, 0x40, 0, 0, (byte)(t.Kind == SimKind.LevelOnly ? 4 : 8), (byte)(t.Kind == SimKind.LevelOnly ? 0 : 0xA0), 0, 0]
                : what == Ids.PowerRange ? [0, 0, 0x98, 0x08, 1, 0] : what == Ids.ResistanceRange ? [0, 0, 200, 0, 1, 0] : what == Ids.BatteryLevel ? [80] : what == Ids.Firmware ? System.Text.Encoding.UTF8.GetBytes(t.Firmware) : [];
            return Task.FromResult(d);
        }
        public void Dispose() { Up = false; if (t.link == this) t.link = null; }
    }
}

/// <summary>Several make-believe devices on one radio.</summary>
public sealed class SimRadio(params SimTrainer[] all) : IRadio
{
    public string? Trouble { get; set; }
    bool away;
    /// <summary>Everything is out of reach, or back.</summary>
    public void Things(bool there) => away = !there;
    public void Scan(bool on) { foreach (var t in all) t.Scan(on); }
    public bool TryFound(out Found found) { foreach (var t in all) if (t.TryFound(out found) && !away) return true; found = null!; return false; }
    public Task<ILink> Open(string address, CancellationToken stop) => all.FirstOrDefault(t => t.Address == address)?.Open(address, stop) ?? Task.FromException<ILink>(new IOException("not there"));
    public void Step(double time) { foreach (var t in all) t.Step(time); }
    public void Dispose() { }
}
