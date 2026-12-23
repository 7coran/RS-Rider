namespace Rider.Bike.Tongues;

/// <summary>Wahoo's KICKR HEADWIND: one characteristic for orders and answers. It does not tell its service when it is looked for, only its name, see <see cref="AllTongues.Names"/>, and drops letters that follow each other within a tenth of a second.</summary>
public sealed class Headwind : Fan
{
    public static readonly Guid Service = new("a026ee0c-0a7d-4ab3-97fa-f1500f9feb8b"), Control = new("a026e038-0a7d-4ab3-97fa-f1500f9feb8b");
    const byte Speed = 2, Mode = 4, PowerOff = 1, ByHand = 4, Standby = 5; // the other modes follow sensors of its own
    public override Guid Sign => Control;
    protected override Guid Tells => Control;
    protected override byte[] TakeOver => [Mode, ByHand];
    protected override byte[] Blow(byte percent) => [Speed, percent];
    protected override byte[] Off => [Mode, PowerOff];
    protected override bool Report(ReadOnlySpan<byte> d, out Stand stand, out int percent)
    {
        (stand, percent) = (default, -1);
        // FD is how it stands, once a second and whenever something changed; FE only answers a letter
        if (d.Length != 4 || d[0] != 0xFD || d[1] != 1 || d[2] > 100 || d[3] > 9) return false;
        (stand, percent) = (d[3] == ByHand ? Stand.Told : d[3] == Standby ? Stand.Asleep : Stand.Other, d[2]);
        return true;
    }
}
