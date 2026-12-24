using System.Buffers.Binary;
using System.Numerics;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// The angle of the handlebar from Elite's Sterzo Smart plate, and from the Rizer, which steers in the same words. The plate stays silent until its question is answered; the Rizer may not ask one.
/// </summary>
public sealed class Sterzo : Tongue
{
    public static readonly Guid Angle = Elite.Id(0x30), Control = Elite.Id(0x31), Question = Elite.Id(0x32);
    /// <summary>Degrees that still count as straight on: a plate at rest wanders by one.</summary>
    public const float Dead = 2;
    /// <summary>Degrees at which it steers with all it has. The plate itself turns to 36, which is a long way for somebody who pedals.</summary>
    public const float Lock = 30;

    byte[]? answer; bool asks, pace; double askedAt = double.NaN, saidAt = double.NaN; Buttons? bar;
    public override Guid Sign => Angle;

    /// <summary>What it wants to hear for the two bytes of its question.</summary>
    public static ushort Answer(ushort question)
    {
        var turned = question % 11 is var n && n == 0 ? question : (ushort)(question << n | question >> 16 - n);
        return (ushort)((turned ^ (ushort)(question + 38550)) % 65336); // 65336 it is, not 65536: all known answers agree
    }

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link)
    {
        await link.Listen(Angle).ConfigureAwait(false);
        asks = link.Has(Question) && link.Has(Control); pace = !asks && link.Has(Control);
        if (asks) { await link.Listen(Question).ConfigureAwait(false); await link.Tell(Control, [3, 0x10]).ConfigureAwait(false); }
        return (Parts.Steering, new());
    }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        var d = heard.Data;
        if (heard.From == Question)
        {
            if (d is [3, 0x10, _, _]) { var a = Answer(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2))); answer = [3, 0x11, (byte)a, (byte)(a >> 8)]; }
            else if (d is [3, 0x11, ..]) pace = true;
            return true;
        }
        if (heard.From != Angle) return false;
        if (d.Length != 4) return true;
        var degrees = BinaryPrimitives.ReadSingleLittleEndian(d); var far = MathF.Abs(degrees);
        if (!(far <= 90) || far is > 0 and < 1e-6f) return true; // rubbish read as a number is nearly always far too large or far too small
        bar = buttons; saidAt = at;
        buttons.Steer = far <= Dead ? 0 : MathF.CopySign(Math.Min((far - Dead) / (Lock - Dead), 1), degrees); // right is positive for it as for us
        return true;
    }

    public override Letter? Follow(in Around around, double now)
    {
        if (double.IsNaN(askedAt)) askedAt = now;
        if (answer is { } a) { answer = null; askedAt = now; return new(Control, a); }
        if (pace) { pace = false; return new(Control, [2, 2]); } // 32 angles a second
        if (now - saidAt < 3) return null;
        if (bar != null) { bar.Steer = 0; bar = null; } // it fell silent: nobody rides in circles because of that
        if (!asks || now - askedAt < 5) return null;
        askedAt = now; return new(Control, [3, 0x10]);
    }
    public override string? Words => bar != null ? "Connected. It steers." : "Connected, but it does not say yet where the handlebar points. A Rizer only does while it is paired with a trainer.";
}
