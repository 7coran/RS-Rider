using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Shimano's electric shifters, over the four channels that the rider gives to buttons in the E-TUBE app ("D-Fly"). Nothing is paired and nothing is told to the bike: real shifting goes on as it was.
/// Each channel is one byte: in the high half what happened, in the low half a count, so that two equal pushes still look different. A push is told when the button is let go, a long one while it is still held.
/// </summary>
public sealed class Di2 : Tongue
{
    static Guid Id(uint n) => new($"{n:x8}-5348-494d-414e-4f5f424c4500");
    public static readonly Guid Service = Id(0x18EF), Channels = Id(0x2AC2);
    public override Guid Sign => Channels;
    /// <summary>Channels 1 and 2 are usually the left hand, 3 and 4 the right, and a hand that has two gets both ways to shift.</summary>
    static readonly Press[] Means = [Press.ShiftDown, Press.ShiftUp, Press.ShiftUp, Press.ShiftDown];
    const int Short = 1, Long = 2, Twice = 4, Unused = 15;
    readonly byte[] last = new byte[4]; readonly bool[] held = new bool[4]; bool any;

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Channels).ConfigureAwait(false); return (Parts.Buttons, new()); }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Channels) return false;
        var d = heard.Data; if (d.Length < 5 || d[0] >> 4 != 2) return true;
        for (var i = 1; i < 5; i++) if (d[i] >> 4 is not (0 or Short or Long or Twice or Unused)) return true;
        // the first message tells how things stand, also what was pushed before we came; only number 0 follows a fresh start and is news
        if (!any) { any = true; if (d[0] != 0x20) { d.AsSpan(1, 4).CopyTo(last); for (var i = 0; i < 4; i++) held[i] = last[i] >> 4 == Long; return true; } last.AsSpan().Fill(0xF0); }
        for (var i = 0; i < 4; i++)
        {
            var now = d[i + 1]; if (now == last[i]) continue; last[i] = now;
            switch (now >> 4)
            {
                case Short or Twice when !held[i]: press(Means[i]); break;
                case Long when !held[i]: held[i] = true; press(Means[i]); break;
                case 0 or Unused: held[i] = false; break;
            }
        }
        return true;
    }
    public override string? Words => "Connected. If its buttons do nothing here, give them D-Fly channels 1 to 4 in Shimano's E-TUBE app.";
}
