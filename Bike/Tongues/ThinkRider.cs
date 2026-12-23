using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>ThinkRider's VS200, a pair of shift buttons. One message for each push and none when it is let go, so there is nothing to hold.</summary>
public sealed class ThinkRider : Tongue
{
    public static readonly Guid Service = Ids.Short(0xFEA0), Pushed = Ids.Short(0xFEA1);
    public override Guid Sign => Pushed;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Pushed).ConfigureAwait(false); return (Parts.Buttons, new()); }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Pushed) return false;
        // the last byte is the sum of the others
        if (heard.Data is [0xF3, 5, 3, 1, 0xFC]) press(Press.ShiftUp); else if (heard.Data is [0xF3, 5, 3, 0, 0xFB]) press(Press.ShiftDown);
        return true;
    }
}
