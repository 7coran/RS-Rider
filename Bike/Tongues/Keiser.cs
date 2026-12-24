using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Keiser's M3i (and what else calls itself M3): it takes no connection and calls its numbers out for the whole room, three times a second, with older firmware every two seconds. <see cref="Callers"/> makes messages of that.
/// The layout is the maker's own, printed for everybody.
/// </summary>
public sealed class Keiser : Tongue
{
    /// <summary>Not Bluetooth's: names of ours, so that a bike without services can be found like the others.</summary>
    public static readonly Guid Service = new("4b454953-4552-4d33-8000-000000000001"), Called = new("4b454953-4552-4d33-8000-000000000002");
    const int Maker = 0x0102;

    /// <summary>Whether a call is one of these bikes, and the name to show: a gym has thirty, and each has its number on the display.</summary>
    /// <param name="call">All of the maker's data, its own number in the first two bytes included.</param>
    public static bool Is(ReadOnlySpan<byte> call, string name, out string shown)
    {
        shown = ""; if (!Good(call) || name.Length > 0 && !name.StartsWith("M3", StringComparison.Ordinal)) return false;
        shown = $"Keiser M3 number {call[5]}"; return true;
    }
    static bool Good(ReadOnlySpan<byte> d) => d.Length is >= 18 and <= 24 && (d[0] | d[1] << 8) == Maker && d[2] == 6;

    public override Guid Sign => Called;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link) { await link.Listen(Called).ConfigureAwait(false); return (Parts.Power | Parts.Cadence | Parts.Heart, new()); }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Called) return false;
        // the fifth byte: 0 and 128 to 227 are now; the others show again what was ridden, and nobody pedals that
        var d = heard.Data; if (!Good(d) || d[4] is not (0 or >= 128 and <= 227)) return true;
        var r = new Reading(d); r.Skip(6); said.Cadence = r.U16() / 10f; var heart = r.U16() / 10f; if (heart > 0) said.Heart = heart; said.Watts = r.U16();
        return true;
    }
    public override string? Words => "Connected. It tells your power, but its resistance cannot be changed from here.";
}
