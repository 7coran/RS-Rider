using System.Buffers.Binary;

namespace Rider.Bike.Training;

/// <summary>Writes a ride as an activity file (.fit), which Strava, Garmin, TrainingPeaks and all others read.</summary>
public static class FitFile
{
    const byte Enum8 = 0, U8 = 2, U16 = 0x84, S32 = 0x85, U32 = 0x86, U32z = 0x8C;
    static int Size(byte t) => t switch { Enum8 or U8 => 1, U16 => 2, _ => 4 };

    /// <summary>Where the game's land lies on the globe when a line on a map is wanted: open sea, so nobody's street is crossed.</summary>
    public const double Latitude = -11.64, Longitude = 166.95;

    public static byte[] Write(RideLog ride, bool withMap = false)
    {
        if (ride.Samples.Count == 0) throw new InvalidOperationException("Nothing was ridden.");
        var f = new Out(); uint start = ride.Samples[0].Time, end = ride.Samples[^1].Time;
        f.Kind(0, 0, (0, Enum8), (1, U16), (2, U16), (3, U32z), (4, U32));
        f.Row(0, 4, 255, 1, start | 1, start); // an activity, by a maker without a number
        f.Kind(1, 21, (253, U32), (0, Enum8), (1, Enum8)); f.Row(1, start, 0, 0);

        f.Kind(2, 20, (253, U32), (7, U16), (4, U8), (3, U8), (6, U16), (5, U32), (2, U16), (0, S32), (1, S32));
        var turn = Math.Cos(Latitude * Math.PI / 180);
        foreach (var s in ride.Samples)
        {
            var map = withMap && float.IsFinite(s.North) && float.IsFinite(s.East);
            f.Row(2, s.Time, s.Watts, s.Cadence, s.Heart > 0 ? s.Heart : 0xFF, (long)Math.Clamp(s.Speed * 1000, 0, 65534), (long)(s.Distance * 100), (long)Math.Clamp((s.Height + 500) * 5, 0, 65534),
                map ? Half(Latitude + s.North / 111320) : 0x7FFFFFFF, map ? Half(Longitude + s.East / (111320 * turn)) : 0x7FFFFFFF);
        }
        f.Row(1, end, 0, 4);

        f.Kind(3, 19, (254, U16), (253, U32), (2, U32), (7, U32), (8, U32), (9, U32), (19, U16), (20, U16), (17, U8), (15, U8), (16, U8), (21, U16), (0, Enum8), (1, Enum8));
        var laps = ride.Laps.Where(l => l < ride.Samples.Count).ToArray();
        for (var i = 0; i < laps.Length; i++)
        {
            int a = laps[i], b = i + 1 < laps.Length ? laps[i + 1] : ride.Samples.Count; var s = ride.Sum(a, b); uint from = ride.Samples[a].Time, to = ride.Samples[b - 1].Time;
            f.Row(3, i, to, from, (to - from + 1) * 1000L, s.Seconds * 1000L, (long)(s.Metres * 100), (long)s.Watts, s.TopWatts, Or(s.Cadence), Or(s.Heart), Or(s.TopHeart), (long)s.Climbed, 9, 1);
        }
        var all = ride.Sum();
        f.Kind(4, 18, (254, U16), (253, U32), (2, U32), (7, U32), (8, U32), (9, U32), (48, U32), (11, U16), (14, U16), (20, U16), (21, U16), (22, U16), (34, U16), (35, U16), (36, U16), (45, U16), (25, U16), (26, U16), (5, Enum8), (6, Enum8), (18, U8), (16, U8), (17, U8), (0, Enum8), (1, Enum8));
        f.Row(4, 0, end, start, (end - start + 1) * 1000L, all.Seconds * 1000L, (long)(all.Metres * 100), (long)(all.Kilojoules * 1000), (long)(all.Kilojoules * 1.0), (long)Math.Clamp(all.Metres / all.Seconds * 1000, 0, 65534), (long)all.Watts, all.TopWatts, (long)all.Climbed,
            (long)all.Weighted, (long)(all.Load * 10), (long)(ride.Ftp > 0 ? all.Weighted / ride.Ftp * 1000 : 0), (long)ride.Ftp, 0, laps.Length, 2, 58, Or(all.Cadence), Or(all.Heart), Or(all.TopHeart), 8, 1); // cycling, virtual
        f.Kind(5, 34, (253, U32), (0, U32), (1, U16), (2, Enum8), (3, Enum8), (4, Enum8)); f.Row(5, end, all.Seconds * 1000L, 1, 0, 26, 1);
        return f.Done();
    }
    static long Or(float v) => v > 0 ? (long)MathF.Round(v) : 0xFF;
    static long Half(double degrees) => (long)(degrees / 180 * 2147483648d);

    sealed class Out
    {
        readonly List<byte> b = []; readonly byte[][] kinds = new byte[16][];
        public void Kind(int local, ushort global, params (byte field, byte type)[] fields)
        {
            kinds[local] = [.. fields.Select(f => f.type)];
            b.AddRange([(byte)(0x40 | local), 0, 0, (byte)global, (byte)(global >> 8), (byte)fields.Length]);
            foreach (var (n, t) in fields) b.AddRange([n, (byte)Size(t), t]);
        }
        public void Row(int local, params long[] v)
        {
            var k = kinds[local]; if (k.Length != v.Length) throw new ArgumentException("a row does not fit its kind");
            b.Add((byte)local); for (var i = 0; i < v.Length; i++) for (var s = 0; s < Size(k[i]); s++) b.Add((byte)(v[i] >> 8 * s));
        }
        public byte[] Done()
        {
            var o = new byte[14 + b.Count + 2]; o[0] = 14; o[1] = 0x20; BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(2), 2132); BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(4), (uint)b.Count);
            ".FIT"u8.CopyTo(o.AsSpan(8)); BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(12), Crc(o.AsSpan(0, 12))); b.CopyTo(o, 14); BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(o.Length - 2), Crc(o.AsSpan(0, o.Length - 2))); return o;
        }
    }
    static readonly ushort[] Table = [0x0000, 0xCC01, 0xD801, 0x1400, 0xF001, 0x3C00, 0x2800, 0xE401, 0xA001, 0x6C00, 0x7800, 0xB401, 0x5000, 0x9C01, 0x8801, 0x4400];
    public static ushort Crc(ReadOnlySpan<byte> d)
    {
        ushort c = 0;
        foreach (var x in d) { c = (ushort)(c >> 4 & 0xFFF ^ Table[c & 15] ^ Table[x & 15]); c = (ushort)(c >> 4 & 0xFFF ^ Table[c & 15] ^ Table[x >> 4]); }
        return c;
    }
}
