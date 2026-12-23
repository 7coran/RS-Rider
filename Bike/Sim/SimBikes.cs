using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>What a gym bike does with an order.</summary>
public enum SimAnswer : byte { Done, WriteFails, NotKnown, Fails, NotAllowed }

/// <summary>A bike of the kind that stands in gyms: speaks the standard, but not all of it, and in its own way.</summary>
public class SimGymBike(string address, string name = "IC Bike") : SimThing(address, name)
{
    /// <summary>What it measures with: bike data, or the message of another machine.</summary>
    public Guid Kind = Ids.BikeData;
    /// <summary>What it says it can be told: 4 levels, 8 watts, 0x2000 slopes.</summary>
    public int Target = 4;
    public SimAnswer Answers;
    public int Levels = 100;
    /// <summary>Follows nothing until it was started.</summary>
    public bool NeedsStart;
    /// <summary>The watts, or speed and cadence once more, come in a message of their own.</summary>
    public bool WattsApart, SpeedApart;
    public bool Rests; public float Watts = 150;
    public float Slope { get; private set; }
    public float Held { get; private set; }
    public int Level { get; private set; }
    public int MostLevel { get; private set; }
    public int Connections { get; private set; }
    bool started, controlled, locked; float wait, turns;

    protected override Guid[] Services => [Ids.FitnessMachine];
    protected override Guid[] Has => [Kind, Ids.MachineControl, Ids.MachineFeature, Ids.MachineStatus, Ids.ResistanceRange, .. WattsApart ? [Ids.PowerData] : Array.Empty<Guid>(), .. SpeedApart ? [Ids.SpeedCadenceData] : Array.Empty<Guid>()];
    protected override void Opened() { Connections++; started = controlled = locked = false; Slope = Held = 0; }
    protected override byte[] Read(Guid what) => what == Ids.MachineFeature ? [2, 0x40, 0, 0, (byte)Target, (byte)(Target >> 8), 0, 0] : what == Ids.ResistanceRange ? [1, 0, (byte)Levels, 0, 1, 0] : throw new IOException("not readable");

    void Tells(params byte[] status) => Say(Ids.MachineStatus, status);
    void Halt() { started = false; Slope = Held = 0; }
    public void TakeControl() { controlled = false; Halt(); Tells(0xFF); }
    public void PressStop() { Halt(); Tells(2, 1); }
    public void PullKey() { Halt(); locked = true; Tells(3); }
    public void PressStart() { locked = false; started = true; Tells(4); }

    protected override void Take(Guid to, byte[] d)
    {
        if (to != Ids.MachineControl) return;
        var order = d[0] is 3 or 4 or 5 or 0x11; byte result = 1;
        if (order && Answers == SimAnswer.WriteFails) throw new IOException("refused");
        if (d[0] == 0) controlled = true; else if (!controlled) result = 5; else if (d[0] == 7) { if (locked) result = 4; else started = true; }
        if (order && Answers != SimAnswer.Done) result = Answers switch { SimAnswer.NotKnown => 2, SimAnswer.NotAllowed => 5, _ => 4 };
        if (order && result == 1 && NeedsStart && !started) result = 4;
        if (order && result == 1)
        {
            if (d[0] == 4 && (Target & 4) != 0) { if (d[1] > Levels) result = 3; else Level = d[1]; MostLevel = Math.Max(MostLevel, d[1]); }
            else if (d[0] == 5 && (Target & 8) != 0) Held = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(1));
            else if (d[0] == 0x11 && (Target & 0x2000) != 0) Slope = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(3)) / 10000f;
            else result = 2;
        }
        Say(Ids.MachineControl, 0x80, d[0], result);
    }

    protected override void Live(float dt)
    {
        turns += Rests ? 0 : 80 / 60f * dt; if ((wait += dt) < 1) return; wait -= 1;
        int w = Rests ? 0 : (int)Watts, c = Rests ? 0 : 160, v = Rests ? 0 : 2800 + (int)(turns * 7 % 5); // hundredths of a km/h, never quite the same
        if (Kind == Ids.BikeData) { if (WattsApart) Say(Kind, 4, 0, (byte)v, (byte)(v >> 8), (byte)c, 0); else Say(Kind, 0x44, 0, (byte)v, (byte)(v >> 8), (byte)c, 0, (byte)w, (byte)(w >> 8)); }
        else Say(Kind, 0, 0, (byte)v, (byte)(v >> 8));
        if (WattsApart) Say(Ids.PowerData, 0, 0, (byte)w, (byte)(w >> 8));
        if (SpeedApart) { var t = (uint)(turns * 1.5f); var at = (ushort)(t / 2f * 1024); Say(Ids.SpeedCadenceData, 1, (byte)t, (byte)(t >> 8), 0, 0, (byte)at, (byte)(at >> 8)); }
    }
}

/// <summary>A KICKR BIKE SHIFT: the standard with slopes, and Wahoo's service with the gear and the buttons.</summary>
public sealed class SimKickrBike : SimGymBike
{
    static readonly Guid Gears = new("a026e03a-0a7d-4ab3-97fa-f1500f9feb8b"), Pressed = new("a026e03c-0a7d-4ab3-97fa-f1500f9feb8b");
    int count; float gearWait;
    public byte Front = 1, Rear = 6;
    public SimKickrBike(string address) : base(address, "KICKR BIKE SHIFT 1234") => Target = 0x2008;
    protected override Guid[] Has => [.. base.Has, Gears, Pressed];
    /// <summary>The two bytes that name the button, as those who listened in wrote them down.</summary>
    public void Button(int which, bool down) => Say(Pressed, (byte)(which >> 8), (byte)which, (byte)((down ? 0x80 : 0) | ++count & 0x7F));
    protected override void Live(float dt) { base.Live(dt); if ((gearWait += dt) >= 1) { gearWait = 0; Say(Gears, 0, 0, Front, Rear, 2, 12); } }
}

/// <summary>An Echelon bike: silent until it is told to begin.</summary>
public sealed class SimEchelon(string address) : SimThing(address, "ECH-SPORT")
{
    static Guid Id(int n) => new($"0bf669f{n}-45f2-11e7-9598-0800200c9a66");
    public int Cadence = 85;
    /// <summary>Has the firmware that asks the maker's server first.</summary>
    public bool Locked;
    bool talks; float wait; int seconds;
    protected override Guid[] Services => [Id(0)];
    protected override Guid[] Has => [Id(2), Id(3), Id(4)];
    protected override void Opened() => talks = false;
    protected override void Take(Guid to, byte[] data) { if (to == Id(2) && !Locked && Convert.ToHexString(data) == "F0B00101A2") talks = true; }
    void Send(params byte[] d) => Say(Id(4), [.. d, (byte)d.Sum(b => b)]);
    protected override void Live(float dt)
    {
        if (!talks || (wait += dt) < 1) return; wait -= 1; seconds++;
        Send(0xF0, 0xD1, 9, 0, (byte)seconds, 0, 0, 0, (byte)seconds, (byte)(Cadence >> 8), (byte)Cadence, 0); Send(0xF0, 0xD2, 1, 14);
    }
}

/// <summary>A Keiser M3i behind the same <see cref="Callers"/> that the real radio uses: nothing can be told to it, and an open one is only one that is listened for.</summary>
public sealed class SimKeiser(ulong address, float every = .32f) : IRadio
{
    double clock, calledAt; bool scan; Callers? callers; readonly Queue<Found> founds = new();
    Callers All => callers ??= new(() => clock);
    public string Address => "ble:~" + address.ToString("X12");
    public bool Asleep, Review; public int Cadence = 82, Watts = 115, Heart, LoseEvery, RubbishEvery; int count;
    public byte[] Call() => [2, 1, 6, (byte)(every < 1 ? 0x30 : 0x22), (byte)(Review ? 3 : 0), 56, (byte)(Cadence * 10), (byte)(Cadence * 10 >> 8), (byte)(Heart * 10), (byte)(Heart * 10 >> 8), (byte)Watts, (byte)(Watts >> 8), 0x0D, 0, 4, 0x27, 1, 0, 10];
    public void Step(double time)
    {
        clock = time; if (Asleep || time - calledAt < every) return;
        calledAt = time; count++; if (LoseEvery > 0 && count % LoseEvery == 0) return;
        var d = Call(); if (RubbishEvery > 0 && count % RubbishEvery == 0) d = (count / RubbishEvery % 3) switch { 0 => [], 1 => d[..9], _ => [.. d.Select((x, i) => (byte)(x * 73 + i * 151 + count))] };
        if (All.Hear(address, d, "M3", -60) is { } f && scan) founds.Enqueue(f);
    }
    public string? Trouble => null;
    public string Prefix => "ble:";
    public void Scan(bool on) => scan = on;
    public bool TryFound(out Found found) => founds.TryDequeue(out found!);
    public Task<ILink> Open(string a, CancellationToken stop) => a == Address ? All.Open(a, stop) : Task.FromException<ILink>(new IOException("not there"));
    public void Dispose() { }
}
