using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// CycleOps and Saris before the standard (Magnus, Phantom, PowerBeam). Most Hammers and later ones also have Wahoo's control, which <c>Device</c> prefers: they take these messages and do nothing.
/// Only the held power is used. There is a message for slopes too, but nobody agrees on its numbers and riders found it too hard or without effect, so on the road the trainer is left to brake as it does by itself.
/// It wants about three seconds between two orders. More waits for that; less and letting go don't, but are said once more after the pause in case it was too soon.
/// Letting go is a held power of nothing first, and after the pause word that nobody leads it any more.
/// </summary>
public sealed class CycleOps : Tongue
{
    public static readonly Guid Service = new("c0f4013a-a837-4165-bab9-654ef70747c6"), Control = new("ca31a533-a858-4dc7-a650-fdeb6dad4c14");
    const double Pause = 3.5; // the clock here is up to half a second old
    enum Stands : byte { Unknown, Holding, LettingGo, Free }

    readonly Sensors sensors = new();
    double clock, toldAt = -1e9; Stands stands; bool unsaid; Order last; float held;
    public override Guid Sign => Control;
    public override bool Trainer => true;
    public override bool Unsaid => unsaid;
    public override string? Words => "Connected. It can hold a power, but you will not feel hills.";

    public override async Task<(Parts, Reach)> Greet(ILink link)
    {
        await link.Listen(Control).ConfigureAwait(false);
        return (link.Has(Ids.PowerData) ? Parts.Power : 0, new Reach { Power = true });
    }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        clock = Math.Max(clock, at);
        if (heard.From == Control) return true; // only says that it heard
        if (heard.From != Ids.PowerData || !sensors.PowerData(heard.Data, at, out var s)) return false;
        said = s; return true;
    }
    // nothing to say here; it only brings the time
    public override Letter? Follow(in Around around, double now) { clock = Math.Max(clock, now); return null; }

    public static byte[] Watts(float watts) { byte[] b = [0, 0x10, 1, 0, 0, 0, 0, 0, 0, 0]; BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(3), (short)MathF.Round(Math.Clamp(watts, 0, 3000))); return b; }
    /// <summary>Nobody leads it: it brakes by its own curve.</summary>
    public static byte[] ByItself() => [0, 0x10, 0, 0, 0, 0, 0, 0, 0, 0];

    public override Letter? Say(in Order o, in Reach r)
    {
        var lost = !unsaid && o == last; last = o; // asked the same again: the letter did not arrive
        if (clock == 0) return Wait(); // nobody has said what time it is; that comes in the same round
        var early = clock - toldAt < Pause; unsaid = false;
        if (o.Fixed)
        {
            if (early && !lost && stands == Stands.Holding && o.Watts >= held || early && stands != Stands.Holding) return Wait();
            held = o.Watts; var b = Tell(Stands.Holding, Watts(held)); unsaid = early; return b;
        }
        if (stands is Stands.Unknown or Stands.Holding) { var b = Tell(Stands.LettingGo, Watts(0)); unsaid = true; return b; }
        if (stands == Stands.LettingGo) return early ? Wait() : Tell(Stands.Free, ByItself());
        return lost ? Tell(Stands.Free, ByItself()) : null;
    }
    Letter? Wait() { unsaid = true; return null; }
    Letter Tell(Stands to, byte[] data) { stands = to; toldAt = clock; return new(Control, data); }
    public override Letter? Leave(in Reach r) => new(Control, stands == Stands.Free ? ByItself() : Watts(0));
}
