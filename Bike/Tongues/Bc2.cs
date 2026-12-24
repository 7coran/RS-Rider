using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// The CYCPLUS BC2, two buttons for one thumb. It speaks through a radio chip's ready-made serial line that a thousand other gadgets use too, so only messages with its own beginning count.
/// </summary>
public sealed class Bc2 : Tongue
{
    static Guid Id(int n) => new($"6e40000{n}-b5a3-f393-e0a9-e50e24dcca9e");
    public static readonly Guid Service = Id(1), Line = Id(3);
    public override Guid Sign => Line;
    bool sums; int upCount = -1, downCount = -1; bool up, down;

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Line).ConfigureAwait(false); return (Parts.Buttons, new()); }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        var d = heard.Data; if (heard.From != Line || d is not [0xFE, 0xEF, 0xFF, 0xEE, 2, 6, ..] || d.Length < 14) return false;
        var sum = 0; for (var i = 5; i < 12; i++) sum += d[i];
        // the sum at the end was worked out from one device's messages: it only counts once it was right on this one
        if (sum == (d[12] << 8 | d[13])) sums = true; else if (sums) return true;
        up = Down(d[6], d[8], ref upCount, up); down = Down(d[7], d[9], ref downCount, down);
        buttons.Hold((up ? 1ul : 0) | (down ? 2ul : 0), [(1, Press.ShiftUp), (2, Press.ShiftDown)], press);
        return true;
    }
    // 1 pressed, 4 held for long, all others let go; the count beside it moves with every change, and without that it is old news about the other button's push
    static bool Down(byte state, byte count, ref int last, bool was) { var now = state is 1 or 4 && (was || count != last); last = count; return now; }
}
