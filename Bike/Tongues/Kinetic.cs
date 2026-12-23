using System.Buffers.Binary;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// Kinetic's trainers with their Smart Control brake (Road Machine, Rock and Roll, Cyclone), as the maker published it. Numbers have the high byte first.
/// Every message is scrambled: the last byte is any number at all, and each byte is mixed with a check byte worked out from what stood before it.
/// </summary>
public sealed class Kinetic : Tongue
{
    static Guid Id(int n) => new($"e941020{n}-b434-446b-b5cc-36592fc4c724");
    public static readonly Guid Service = Id(0), Power = Id(1), Control = Id(3);

    byte any;
    public override Guid Sign => Control;
    public override bool Trainer => true;

    public override async Task<(Parts, Reach)> Greet(ILink link)
    {
        await link.Listen(Power).ConfigureAwait(false);
        return (Parts.Power | Parts.Cadence | Parts.Speed, new Reach { Slope = true, Power = true });
    }

    static byte Mix(int hash, int with) { var x = hash ^ with; for (var i = 0; i < 8; i++) x = (x & 1) != 0 ? x >> 1 ^ 0xE0 : x >> 1; return (byte)x; }
    /// <summary>Scrambles a message in place, or puts it right again.</summary>
    static byte[] Scramble(byte[] b, bool back)
    {
        var hash = Mix(0x42, b[^1]);
        for (var i = 0; i < b.Length - 1; i++) { var plain = back ? (byte)(b[i] ^ hash) : b[i]; b[i] ^= hash; hash = Mix(hash, plain); }
        return b;
    }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Power) return false;
        if (heard.Data.Length is < 14 or > 20) return true;
        var b = Scramble([.. heard.Data], true);
        if (b[0] > 3) return true; // no such way of braking: rubbish, and there is no other way to tell
        said.Watts = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(3)); said.Cadence = b[12];
        if (b.Length >= 18) said.WheelSpeed = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(13)) / 3600f; // metres an hour
        else { var t = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(5)); said.WheelSpeed = t is 0 or 0xFFFF ? 0 : 6107.256f / t / 3.6f; } // ticks for one turn of the roller
        return true;
    }

    public static byte[] Watts(float watts, byte any)
    {
        byte[] b = [0, 0, 0, 0, any]; BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(2), (ushort)MathF.Round(Math.Clamp(watts, 0, 4000)));
        return Scramble(b, false);
    }
    /// <summary>For the same 84 kilograms and upright rider as the other trainers.</summary>
    public static byte[] Road(float slope, byte any)
    {
        var b = new byte[13]; b[1] = 3; b[12] = any; // 10 and 11: no wind
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(2), 8400); BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), (ushort)MathF.Round(Machine.Rolling * 10000)); BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(6), (ushort)MathF.Round(Machine.Wind * 10000));
        BinaryPrimitives.WriteInt16BigEndian(b.AsSpan(8), (short)MathF.Round(Math.Clamp(slope, -.4f, .4f) * 10000));
        return Scramble(b, false);
    }
    public override Letter? Say(in Order o, in Reach r) { any += 37; return new(Control, o.Fixed ? Watts(o.Watts, any) : Road(o.Slope, any)); }
    public override Letter? Leave(in Reach r) => new(Control, Road(0, any));
}
