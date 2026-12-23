using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// The lift under Elite's Rizer; its steering is <see cref="Sterzo"/>. It follows the slope the pedals feel, as Wahoo's CLIMB does by itself: flat whenever the rider stops, says stop, or the game hangs.
/// An Elite trainer tells it the slope as well, and that is the same one.
/// </summary>
public sealed class Rizer : Tongue
{
    public static readonly Guid Control = Elite.Id(0x20), Done = Elite.Id(0x21), Stands = Elite.Id(0x22);
    int told; bool any; double saidAt;
    public override Guid Sign => Control;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link)
    {
        // nothing here needs its answers, but they belong in the diary
        foreach (var what in new[] { Done, Stands }) try { await link.Listen(what).ConfigureAwait(false); } catch { }
        return (Parts.Tilt, new());
    }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press) => heard.From == Done || heard.From == Stands;

    /// <summary>In tenths of a percent, from 10% down to 20% up, which is all it can.</summary>
    public static byte[] Tilt(int tenths) { var b = new byte[3]; b[0] = 0x0A; BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(1), (short)Math.Clamp(tenths, -100, 200)); return b; }

    public override Letter? Follow(in Around around, double now)
    {
        var want = (int)MathF.Round(RideModel.Clean(around.Slope, -.10f, .20f) * 1000); var waited = now - saidAt;
        // its motor needs seconds for a hill: small steps wait for each other, and what holds is said again now and then
        if (any && waited < 15 && (want == told || waited < 1 || Math.Abs(want - told) < 5 && waited < 3)) return null;
        (told, any, saidAt) = (want, true, now); return new(Control, Tilt(want));
    }
    public override Letter? Leave(in Reach reach) => new(Control, Tilt(0));
}
