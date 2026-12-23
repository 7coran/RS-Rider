using Rider.Bike.Signals;

namespace Rider.Bike.Ant;

/// <summary>What ANT+ trainers say and are told, eight bytes at a time, to and from the standard Bluetooth messages. Tacx sends the very same pages over Bluetooth, see <see cref="Tongues.Tacx"/>.</summary>
public static class Pages
{
    public const byte General = 0x10, Trainer = 0x19, Can = 0x36, Level = 0x30, Power = 0x31, Road = 0x33, Ask = 0x46;
    /// <summary>What can you do? To be answered four times, because some get lost.</summary>
    public static readonly byte[] AskCan = [Ask, 255, 255, 255, 255, 4, Can, 1];

    /// <summary>An order to a standard machine as a page, or null when there is none for it.</summary>
    public static byte[]? From(ReadOnlySpan<byte> d)
    {
        if (d[0] == Machine.Road) { var g = (ushort)Math.Clamp((short)(d[3] | d[4] << 8) + 20000, 0, 40000); return [Road, 255, 255, 255, 255, (byte)g, (byte)(g >> 8), d[5] == 0 ? (byte)255 : (byte)Math.Min(254, d[5] * 2)]; }
        if (d[0] == Machine.Power) { var w = (ushort)(Math.Clamp((int)(short)(d[1] | d[2] << 8), 0, 4000) * 4); return [Power, 255, 255, 255, 255, 255, (byte)w, (byte)(w >> 8)]; }
        return d[0] == Machine.Level ? [Level, 255, 255, 255, 255, 255, 255, Math.Min((byte)200, d[1])] : null;
    }
    /// <summary>The answer to <see cref="AskCan"/> as the standard's list of features: brakes, holds a power, follows a slope.</summary>
    public static byte[] Features(ReadOnlySpan<byte> p) => [0, 0, 0, 0, (byte)((p[7] & 1) << 2 | (p[7] & 2) << 2), (byte)((p[7] & 4) << 3), 0, 0];

    /// <summary>Millimetres a second from a <see cref="General"/> page; 0xFFFF when it doesn't know.</summary>
    public static ushort Speed(ReadOnlySpan<byte> p) => (ushort)(p[4] | p[5] << 8);
    /// <summary>A <see cref="Trainer"/> page as the standard bike message.</summary>
    public static byte[] Ride(ReadOnlySpan<byte> p, ushort millimetres) { var w = p[5] | (p[6] & 15) << 8; return Ride(w == 0xFFF ? -1 : w, p[2], millimetres); }
    /// <summary>The standard bike message with only what is known in it.</summary>
    public static byte[] Ride(int watts, byte cadence, ushort millimetres)
    {
        var b = new List<byte> { 0, 0 };
        void Two(int v) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
        if (millimetres != 0xFFFF) Two(Math.Min(65535, (int)MathF.Round(millimetres * .36f))); else b[0] |= 1;
        if (cadence != 255) { b[0] |= 4; Two(cadence * 2); }
        if (watts >= 0) { b[0] |= 64; Two(watts); }
        return [.. b];
    }
}
