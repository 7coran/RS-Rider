namespace Rider.Bike.Tongues;

/// <summary>Elite's Aria fan. The same service as all of Elite's things, with characteristics of its own.</summary>
public sealed class Aria : Fan
{
    public static readonly Guid Control = Elite.Id(0x40), Status = Elite.Id(0x42);
    const byte Output = 3, Standby = 4, Mode = 5;
    public override Guid Sign => Control;
    protected override Guid Tells => Status;
    protected override byte[] TakeOver => [Mode, 0];
    protected override byte[] Wake => [Standby, 0];
    protected override byte[] Blow(byte percent) => [Output, 1, percent];
    protected override byte[] Off => Blow(0);
    protected override bool Report(ReadOnlySpan<byte> d, out Stand stand, out int percent)
    {
        (stand, percent) = (default, -1);
        if (d.Length != 4 || d[0] > 4 || d[1] > 100) return false; // mode, percent, whether a sensor is there, and in the last byte's first bit whether it sleeps
        (stand, percent) = ((d[3] & 1) != 0 ? Stand.Asleep : d[0] == 0 ? Stand.Told : Stand.Other, d[1]);
        return true;
    }
}

/// <summary>What Elite's devices share.</summary>
static class Elite
{
    public static readonly Guid Service = Id(1);
    public static Guid Id(byte what) => new($"347b00{what:x2}-7635-408b-8918-8ff3949ce592");
}
