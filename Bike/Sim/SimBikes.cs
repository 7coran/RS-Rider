using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>What a gym bike does with an order.</summary>
public enum SimAnswer : byte { Done, WriteFails, NotKnown, Fails, NotAllowed }

/// <summary>A bike of the kind that stands in gyms: speaks the standard, but not all of it, and in its own way.</summary>
public sealed class SimGymBike(string address) : SimThing(address, "IC Bike")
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
