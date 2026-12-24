using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Elite's trainers from before the standard (Direto, Qubo, Rampa, Drivo and others). What they measure comes as an ordinary power meter's; only the brake has a language of its own.
/// Its messages carry the same numbers in the same steps as an ANT+ trainer's pages for road and wind. Elite's steering plates, climb units and fans have the same service, but not this characteristic, and no power.
/// </summary>
public sealed class EliteBrake : Tongue
{
    static Guid Id(string n) => new($"347b{n}-7635-408b-8918-8ff3949ce592");
    public static readonly Guid Service = Id("0001"), Brake = Id("0010");

    readonly Sensors sensors = new();
    public override Guid Sign => Brake;
    public override bool Trainer => true;

    public override Task<(Parts, Reach)> Greet(ILink link) => link.Has(Ids.PowerData)
        ? Task.FromResult((Parts.Power, new Reach { Slope = true, Power = true })) : throw new IOException("not a trainer");

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Ids.PowerData || !sensors.PowerData(heard.Data, at, out var s)) return false;
        said = s; return true;
    }

    public static byte[] Watts(float watts) { var b = new byte[3]; BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)MathF.Round(Math.Clamp(watts, 0, 4000))); return b; }
    /// <summary>Slope in hundredths of a percent above minus two hundred percent, rolling in steps of 0.00005, wind drag in hundredths, no wind (127), nobody in front (100).</summary>
    public static byte[] Road(float slope)
    {
        var g = (ushort)MathF.Round(20000 + Math.Clamp(slope, -.4f, .4f) * 10000);
        return [2, (byte)g, (byte)(g >> 8), (byte)MathF.Round(Machine.Rolling * 20000), (byte)MathF.Round(Machine.Wind * 100), 127, 100];
    }
    public override Letter? Say(in Order o, in Reach r) => new(Brake, o.Fixed ? Watts(o.Watts) : Road(o.Slope));
    public override Letter? Leave(in Reach r) => new(Brake, Road(0));
}
