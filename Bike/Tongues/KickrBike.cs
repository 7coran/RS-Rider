using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// What the KICKR BIKE and BIKE SHIFT tell beside the standard, in one service of Wahoo's: the gear they pretend to be in, and the buttons. Their brake follows the standard.
/// The KICKR BIKE PRO's buttons speak Zwift's handlebar language instead, which <see cref="Buttons.Clicker"/> knows.
/// </summary>
public sealed class KickrGear : Tongue
{
    internal static Guid Wahoo(int id) => new($"a026{id:x4}-0a7d-4ab3-97fa-f1500f9feb8b");
    public static readonly Guid Service = Wahoo(0xEE0D), Gears = Wahoo(0xE03A);
    int front, rear, rears;

    public override Guid Sign => Gears;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Gears).ConfigureAwait(false); return (0, new()); }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Gears) return false;
        // two bytes nobody knows, then chainring and cog counted from 0, then how many there are of each
        if (heard.Data is [_, _, var f, var r, var fs, var rs, ..] && f < fs && r < rs && fs <= 3 && rs <= 14) (front, rear, rears) = (f + 1, r + 1, rs);
        return true;
    }
    public override string? Words => rears > 0 ? $"Connected, in gear {front}-{rear}." : null;
}

/// <summary>
/// The buttons of the same bikes: each message has a bit for the button and whether it went down or came up. The shift levers are not passed on: the bike shifts by itself, and the game hears that from wheel and cranks.
/// </summary>
public sealed class KickrButtons : Tongue
{
    public static readonly Guid Heard = KickrGear.Wahoo(0xE03C);
    const int RightFront = 0x0001, RightRear = 0x8000, RightSide = 0x0008, LeftFront = 0x0200, LeftRear = 0x0400, LeftSide = 0x2000, RightBrake = 0x4000, LeftBrake = 0x0100, Shifts = 0x1806;
    const int Tops = RightFront | RightRear | LeftFront | LeftRear, Known = Tops | RightSide | LeftSide | RightBrake | LeftBrake | Shifts;
    int held; bool tilting;

    public override Guid Sign => Heard;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Heard).ConfigureAwait(false); return (Parts.Buttons | Parts.Steering, new()); }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Heard) return false;
        if (heard.Data is not [var high, var low, var turn]) return true;
        int which = high << 8 | low; if (which == 0 || (which & ~Known) != 0) return true;
        // the last byte's top bit is down or up, the rest only counts
        var down = (turn & 0x80) != 0; var was = held; held = down ? held | which : held & ~which;
        if ((held & ~was & LeftSide) != 0) press(Press.Left); if ((held & ~was & RightSide) != 0) press(Press.Right);
        // both top buttons together tilt the bike, so one counts when it comes up again and was alone
        if (int.PopCount(held & Tops) > 1) tilting = true;
        var up = was & ~held & Tops;
        if (up != 0 && !tilting) press((up & RightFront) != 0 ? Press.Ok : (up & RightRear) != 0 ? Press.Back : (up & LeftFront) != 0 ? Press.Action1 : Press.UTurn);
        if ((held & Tops) == 0) tilting = false;
        buttons.Steer = ((held & RightSide) != 0 ? 1 : 0) - ((held & LeftSide) != 0 ? 1 : 0);
        buttons.Brake = (held & (LeftBrake | RightBrake)) != 0 ? 1 : 0;
        return true;
    }
}
