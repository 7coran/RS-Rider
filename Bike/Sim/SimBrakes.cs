using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>A trainer from before the standard, with a rider on it who does what the script says, or what the brake holds.</summary>
public abstract class SimBrake(string address, string name, IPedals legs, float ftp = 200) : SimThing(address, name)
{
    /// <summary>What the brake does now. NaN watts: it brakes by its own curve.</summary>
    public Order Now { get; protected set; }
    public float Watts { get; private set; }
    public float Cadence { get; private set; }
    /// <summary>It got new firmware and speaks the standard as well.</summary>
    public bool Modern;
    /// <summary>Metres a second.</summary>
    protected float Speed => Cadence / 60 * 2.6f * 2.105f;
    double saidAt, turns; float turnAt;

    protected abstract Guid Own { get; }
    protected abstract Guid[] Parts { get; }
    protected override Guid[] Services => Modern ? [Own, Ids.CyclingPower, Ids.FitnessMachine] : [Own, Ids.CyclingPower];
    protected override Guid[] Has => Modern ? [.. Parts, Ids.BikeData, Ids.MachineControl, Ids.MachineFeature] : Parts;
    protected override byte[] Read(Guid what) => what == Ids.MachineFeature ? [2, 0x40, 0, 0, 8, 0x20, 0, 0] : base.Read(what);
    protected override void Take(Guid to, byte[] d)
    {
        if (to != Ids.MachineControl) { Order(to, d); return; }
        if (d[0] == 0x11) Now = new(false, 0, BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(3)) / 10000f);
        if (d[0] == 5) Now = new(true, BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(1)), 0);
        Say(Ids.MachineControl, 0x80, d[0], 1);
    }
    protected abstract void Order(Guid to, byte[] data);
    /// <summary>Four times a second: what it measures, its own way.</summary>
    protected abstract void Tell(int n);
    int count;

    protected override void Live(float dt)
    {
        legs.Step(dt, ftp, out var w, out var c, out _); if (Now.Fixed && c > 0 && Now.Watts > 0) w = Now.Watts;
        Watts = w; Cadence = c; var before = Math.Floor(turns); turns += c / 60 * dt; if (Math.Floor(turns) > before) turnAt = (float)(Clock % 64);
        if (Clock - saidAt < .25) return;
        saidAt = Clock; Tell(count++);
        if (Modern) { var b = new byte[6]; b[0] = 0x45; Two(b, 2, (int)(c * 2)); Two(b, 4, (int)MathF.Round(w)); Say(Ids.BikeData, b); }
    }
    /// <summary>As every power meter says it, once a second.</summary>
    protected void Meter(int n)
    {
        if (n % 4 != 0) return;
        var b = new byte[8]; b[0] = 0x20; Two(b, 2, (int)MathF.Round(Watts)); Two(b, 4, (int)turns); Two(b, 6, (int)(turnAt * 1024)); Say(Ids.PowerData, b);
    }
    protected static void Two(byte[] b, int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
}

/// <summary>An old Tacx: ANT messages over Bluetooth.</summary>
public sealed class SimTacx(string address, IPedals legs) : SimBrake(address, "Tacx Flux 1", legs)
{
    /// <summary>What it says it can: 1 steps of braking, 2 hold a power, 4 follow a slope.</summary>
    public byte Can = 7;
    /// <summary>Steps of braking, in percent.</summary>
    public float Level { get; private set; }
    static readonly Guid From = new("6e40fec2-b5a3-f393-e0a9-e50e24dcca9e"), To = new("6e40fec3-b5a3-f393-e0a9-e50e24dcca9e");
    protected override Guid Own => new("6e40fec1-b5a3-f393-e0a9-e50e24dcca9e");
    protected override Guid[] Parts => [From, To];
    byte events;
    void Send(params byte[] page)
    {
        byte[] b = [0xA4, 9, 0x4E, 5, .. page, 0]; for (var i = 0; i < 12; i++) b[12] ^= b[i];
        Say(From, b);
    }
    protected override void Tell(int n)
    {
        if (n % 2 == 0) { var v = (int)(Speed * 1000); Send(0x10, 25, (byte)n, 0, (byte)v, (byte)(v >> 8), 255, 0x34); return; }
        var w = (int)MathF.Round(Watts); Send(0x19, ++events, (byte)Cadence, 0, 0, (byte)w, (byte)(w >> 8 & 15), 0x30);
    }
    protected override void Order(Guid to, byte[] d)
    {
        byte sum = 0; foreach (var x in d) sum ^= x;
        if (to != To || d.Length != 13 || d[0] != 0xA4 || d[1] != 9 || d[2] != 0x4F || sum != 0) return; // a real one doesn't answer either
        switch (d[4])
        {
            case 0x46 when d[10] == 0x36: for (var i = 0; i < d[9]; i++) Send(0x36, 255, 255, 255, 255, 0xD0, 7, Can); break;
            case 0x30: Level = d[11] / 2f; break;
            case 0x31: Now = new(true, (d[10] | d[11] << 8) / 4f, 0); break;
            case 0x33: Now = new(false, 0, ((d[9] | d[10] << 8) - 20000) / 10000f); break;
        }
    }
}

/// <summary>An old Elite: a power meter with a brake.</summary>
public sealed class SimElite(string address, IPedals legs) : SimBrake(address, "DIRETO", legs)
{
    static readonly Guid Brake = new("347b0010-7635-408b-8918-8ff3949ce592");
    protected override Guid Own => new("347b0001-7635-408b-8918-8ff3949ce592");
    protected override Guid[] Parts => [Brake, new("347b0011-7635-408b-8918-8ff3949ce592"), Ids.PowerData];
    protected override void Tell(int n) => Meter(n);
    protected override void Order(Guid to, byte[] d)
    {
        if (to != Brake) return;
        if (d is [0, _, _]) Now = new(true, d[1] | d[2] << 8, 0);
        if (d is [2, _, _, _, _, _, _]) Now = new(false, 0, ((d[1] | d[2] << 8) - 20000) / 10000f);
    }
}

/// <summary>Elite's steering plate: the same service, and nothing in it for a trainer.</summary>
public sealed class SimPlate(string address) : SimThing(address, "STERZO")
{
    static readonly Guid[] All = [new("347b0030-7635-408b-8918-8ff3949ce592"), new("347b0031-7635-408b-8918-8ff3949ce592"), new("347b0032-7635-408b-8918-8ff3949ce592")];
    protected override Guid[] Services => [new("347b0001-7635-408b-8918-8ff3949ce592")];
    protected override Guid[] Has => All;
}

/// <summary>An old CycleOps: a power meter with a brake that doesn't hear an order that comes too soon after the last.</summary>
public sealed class SimCycleOps(string address, IPedals legs) : SimBrake(address, "MAGNUS 1234", legs)
{
    static readonly Guid Control = new("ca31a533-a858-4dc7-a650-fdeb6dad4c14");
    protected override Guid Own => new("c0f4013a-a837-4165-bab9-654ef70747c6");
    protected override Guid[] Parts => [Control, Ids.PowerData];
    /// <summary>When it heard each order that it followed.</summary>
    public readonly List<double> Obeyed = [];
    /// <summary>Whoever told it last has left it to itself.</summary>
    public bool Free { get; private set; }
    protected override void Tell(int n) => Meter(n);
    protected override void Order(Guid to, byte[] d)
    {
        if (to != Control || d.Length != 10 || d[0] != 0 || d[1] != 0x10) return;
        Say(Control, 1, 0, 0, 0x10, d[2], d[3], d[4], d[5], d[6], 0);
        if (Obeyed.Count > 0 && Clock - Obeyed[^1] < 3) return;
        Obeyed.Add(Clock); Free = d[2] == 0; Now = d[2] == 1 ? new(true, d[3] | d[4] << 8, 0) : Rider.Bike.Signals.Order.Flat;
    }
}

/// <summary>A Kinetic with the Smart Control brake.</summary>
public sealed class SimKinetic(string address, IPedals legs) : SimBrake(address, "Smart Control", legs)
{
    static readonly Guid Power = new("e9410201-b434-446b-b5cc-36592fc4c724"), Control = new("e9410203-b434-446b-b5cc-36592fc4c724");
    protected override Guid Own => new("e9410200-b434-446b-b5cc-36592fc4c724");
    protected override Guid[] Parts => [Power, Control];
    /// <summary>The older firmware tells the roller's time for a turn in place of the speed.</summary>
    public bool Short;

    // the usual check of eight bits, done from the top bit down on mirrored bytes: another way to the same numbers than the one the program takes
    static int Mirror(int b) { var r = 0; for (var i = 0; i < 8; i++) r |= (b >> i & 1) << 7 - i; return r; }
    static int Check(int hash, int with) { var x = Mirror(hash ^ with); for (var i = 0; i < 8; i++) x = (x << 1 ^ (x > 127 ? 7 : 0)) & 255; return Mirror(x); }
    static byte[] Plain(byte[] d) { var b = (byte[])d.Clone(); var h = Check(0x42, b[^1]); for (var i = 0; i < b.Length - 1; i++) { b[i] ^= (byte)h; h = Check(h, b[i]); } return b; }
    static byte[] Hidden(byte[] d) { var b = (byte[])d.Clone(); var h = Check(0x42, b[^1]); for (var i = 0; i < b.Length - 1; i++) { b[i] ^= (byte)h; h = Check(h, d[i]); } return b; }

    protected override void Tell(int n)
    {
        var w = (int)MathF.Round(Watts); var b = new byte[Short ? 14 : 18]; b[^1] = (byte)(n * 29); b[0] = (byte)(Now.Fixed ? 0 : 3); b[3] = (byte)(w >> 8); b[4] = (byte)w; b[12] = (byte)Cadence;
        var roller = Speed > .1f ? (int)(6107.256f / (Speed * 3.6f)) : 0; b[5] = (byte)(roller >> 8); b[6] = (byte)roller;
        if (!Short) BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(13), (uint)(Speed * 3600));
        Say(Power, Hidden(b));
    }
    protected override void Order(Guid to, byte[] d)
    {
        if (to != Control || d.Length < 4) return;
        var b = Plain(d); if (b[0] != 0) return;
        if (b[1] == 0 && b.Length == 5) Now = new(true, b[2] << 8 | b[3], 0);
        if (b[1] == 3 && b.Length == 13) Now = new(false, 0, (short)(b[8] << 8 | b[9]) / 10000f);
    }
}
