using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Echelon's bikes (EX and Connect) with the firmware they were sold with. They tell cadence and the position of the knob, never watts, so power is guessed from the legs as with a cadence sensor.
/// Firmware from the middle of 2025 on says nothing until the maker's own server has allowed it, and then this one stays silent.
/// Every message is F0, its kind, its length, what it says, and the sum of all that.
/// </summary>
public sealed class Echelon : Tongue
{
    static Guid Id(int n) => new($"0bf669f{n}-45f2-11e7-9598-0800200c9a66");
    /// <summary>The bike is found by the first and talks on the second.</summary>
    public static readonly Guid Called = Id(0), Service = Id(1), Told = Id(2), Says = Id(4);
    static readonly byte[] Begin = [0xF0, 0xB0, 0x01, 0x01, 0xA2];

    public override Guid Sign => Says;
    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link)
    {
        await link.Listen(Says).ConfigureAwait(false); await link.Tell(Told, Begin).ConfigureAwait(false);
        return (Parts.Cadence, new());
    }
    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Says) return false;
        var d = heard.Data; if (d.Length != 13 || d[0] != 0xF0 || d[1] != 0xD1) return true;
        var sum = 0; foreach (var b in d.AsSpan(..^1)) sum += b;
        if ((byte)sum == d[^1]) said.Cadence = d[9] << 8 | d[10];
        return true;
    }
    public override string? Words => "Connected. It counts your legs; your power is a guess from that, whatever the knob says.";
}
