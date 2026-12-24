using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>Magene's Onelap Key, a cross of four buttons round a fifth. It tells gestures, not states: a click once it is over, a long press when it begins and again when it ends.</summary>
public sealed class OnelapKey : Tongue
{
    static Guid Id(int n) => new($"8ce5cc0{n}-0a4d-11e9-ab14-d663bd873d93");
    public static readonly Guid Service = Id(1), Gesture = Id(2);
    public override Guid Sign => Gesture;
    static readonly (ulong bit, Press press)[] Means = [(1, Press.Ok), (2, Press.Left), (4, Press.ShiftUp), (8, Press.Right), (0x10, Press.ShiftDown)];

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Gesture).ConfigureAwait(false); return (Parts.Buttons, new()); }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Gesture) return false;
        var d = heard.Data; if (d.Length < 11 || d[1] != 0xF5 || d[2] != 0x10 || (d[5] & 0x1F) > 2 || (d[8] | d[10]) > 0x1F) return true;
        foreach (var (bit, p) in Means) if ((d[8] & bit) != 0) press(p); // two clicks in a row are the same message twice
        buttons.Hold(d[10], Means, press);
        return true;
    }
}
