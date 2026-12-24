using Rider.Bike.Ant;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Tacx trainers from before the standard (Neo, Flux, Vortex, Bushido, Genius, Satori): whole ANT messages, start byte to check byte, sent over Bluetooth. The trainer sends with <c>fec2</c> and is told with <c>fec3</c>.
/// The maker's own description says that the check byte is a sum; its example, and every message caught from a real one, has the ANT one, which <see cref="Frame"/> makes.
/// </summary>
public sealed class Tacx : Tongue
{
    static Guid Id(int n) => new($"6e40fec{n}-b5a3-f393-e0a9-e50e24dcca9e");
    public static readonly Guid Service = Id(1), From = Id(2), To = Id(3);
    /// <summary>The channel the maker says to use; what comes back may name another.</summary>
    const byte Channel = 5;

    ushort speed = 0xFFFF;
    public override Guid Sign => To;
    public override bool Trainer => true;

    static Letter Page(byte[] page) => new(To, Frame.Make(Frame.Acknowledged, [Channel, .. page]));

    public override async Task<(Parts, Reach)> Greet(ILink link)
    {
        await link.Listen(From).ConfigureAwait(false);
        await link.Tell(To, Page(Pages.AskCan).Data).ConfigureAwait(false);
        // all of them can do both. The answer only matters for one that can't, so a second is enough to wait
        var reach = new Reach { Slope = true, Power = true };
        for (var i = 0; i < 20; i++)
        {
            if (Answer(link) is { } can) { reach = Machine.Features(Pages.Features(can)); break; }
            await Task.Delay(50).ConfigureAwait(false);
        }
        if (!reach.Slope && reach.Level) reach.MostLevel = 20; // two hundred half percents, in the standard's tenths
        return (Parts.Power | Parts.Cadence | Parts.Speed, reach);
    }
    // only looked at: the messages stay in the box for whoever reads it next
    static byte[]? Answer(ILink link) { foreach (var h in link.Inbox) if (h.From == From && Open(h.Data, out var p) && p[0] == Pages.Can) return p.ToArray(); return null; }

    /// <summary>Takes the page out of a message, if it came whole.</summary>
    static bool Open(ReadOnlySpan<byte> d, out ReadOnlySpan<byte> page)
    {
        page = default;
        if (d.Length < 13 || d[0] != Frame.Start || d[1] != 9 || d[2] is not (Frame.Broadcast or Frame.Acknowledged)) return false;
        byte check = 0; foreach (var b in d[..13]) check ^= b;
        page = d.Slice(4, 8); return check == 0;
    }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != From) return false;
        if (!Open(heard.Data, out var p)) return true;
        if (p[0] == Pages.General) speed = Pages.Speed(p);
        else if (p[0] == Pages.Trainer && Sensors.BikeData(Pages.Ride(p, speed), out var s)) said = s;
        return true;
    }

    public override Letter? Say(in Order o, in Reach r) => Page(Pages.From(o.Fixed ? Machine.Watts(o.Watts) : r.Slope || !r.Level ? Machine.Slope(o.Slope)
        // only brakes in steps: the same feel as for a standard one that does
        : Machine.Strength(r.LeastLevel + (r.MostLevel - r.LeastLevel) * Math.Clamp(.2f + o.Slope * 8, 0, 1)))!);
    public override Letter? Leave(in Reach r) => Page(Pages.From(r.Slope || !r.Level ? Machine.Slope(0) : Machine.Strength(r.LeastLevel))!);
}
