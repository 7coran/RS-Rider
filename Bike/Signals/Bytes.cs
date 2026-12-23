using System.Buffers.Binary;

namespace Rider.Bike.Signals;

/// <summary>Reads a radio message front to back. A message that ends too early turns <see cref="Good"/> off instead of throwing: sensors do send cut messages.</summary>
public ref struct Reading(ReadOnlySpan<byte> data)
{
    readonly ReadOnlySpan<byte> all = data;
    int at;
    public bool Good { get; private set; } = true;
    public readonly int Left => all.Length - at;

    ReadOnlySpan<byte> Take(int n)
    {
        if (!Good || at + n > all.Length) { Good = false; return default; }
        var s = all.Slice(at, n); at += n; return s;
    }
    public void Skip(int n) => Take(n);
    public byte U8() { var s = Take(1); return Good ? s[0] : (byte)0; }
    public ushort U16() { var s = Take(2); return Good ? BinaryPrimitives.ReadUInt16LittleEndian(s) : (ushort)0; }
    public short S16() { var s = Take(2); return Good ? BinaryPrimitives.ReadInt16LittleEndian(s) : (short)0; }
    public uint U32() { var s = Take(4); return Good ? BinaryPrimitives.ReadUInt32LittleEndian(s) : 0; }
}

/// <summary>Names of Bluetooth services and what is in them.</summary>
public static class Ids
{
    public static Guid Short(ushort id) => new(id, 0, 0x1000, 0x80, 0, 0, 0x80, 0x5F, 0x9B, 0x34, 0xFB);
    static Guid Wahoo(ushort id) => new($"a026{id:x4}-0a7d-4ab3-97fa-f1500f9feb8b");
    static Guid Click(int id) => new($"0000000{id}-19ca-4651-86e5-fa29dcdd09d1");
    static Guid Open(int id) => new($"d273f68{id}-d548-419d-b9d1-fa0472345229");

    public static readonly Guid
        FitnessMachine = Short(0x1826), MachineFeature = Short(0x2ACC), BikeData = Short(0x2AD2), MachineControl = Short(0x2AD9), MachineStatus = Short(0x2ADA),
        SlopeRange = Short(0x2AD5), ResistanceRange = Short(0x2AD6), PowerRange = Short(0x2AD8),
        TreadmillData = Short(0x2ACD), CrossTrainerData = Short(0x2ACE), StepClimberData = Short(0x2ACF), StairClimberData = Short(0x2AD0), RowerData = Short(0x2AD1),
        CyclingPower = Short(0x1818), PowerData = Short(0x2A63), WahooControl = Wahoo(0xE005),
        SpeedCadence = Short(0x1816), SpeedCadenceData = Short(0x2A5B),
        HeartRate = Short(0x180D), HeartData = Short(0x2A37),
        Battery = Short(0x180F), BatteryLevel = Short(0x2A19),
        About = Short(0x180A), Firmware = Short(0x2A26), Model = Short(0x2A24), Serial = Short(0x2A25),
        // shifters and handlebar controllers: Zwift's own pair of services (long name, and the short one newer firmware uses), and the open standard
        Clicker = Click(1), ClickerShort = Short(0xFC82), ClickerHeard = Click(2), ClickerTold = Click(3), ClickerAnswer = Click(4),
        OpenButtons = Open(0), OpenButtonState = Open(1);

    static Guid[]? wanted; // made when first asked for: the languages use the names above, whichever of the two is met first
    /// <summary>What a scan looks for.</summary>
    public static readonly Guid[] Wanted = [.. new[] { FitnessMachine, CyclingPower, SpeedCadence, HeartRate, Clicker, ClickerShort, OpenButtons }.Concat(Tongues.AllTongues.List.Select(t => t.Service)).Concat(Tongues.AllTongues.Called).Distinct()];
    public static Guid[] Wanted => wanted ??= [.. new[] { FitnessMachine, CyclingPower, SpeedCadence, HeartRate, Clicker, ClickerShort, OpenButtons }.Concat(Tongues.AllTongues.List.Select(t => t.Service)).Distinct()];
}
