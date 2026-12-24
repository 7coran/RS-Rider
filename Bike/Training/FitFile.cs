using System.Buffers.Binary;

namespace Rider.Bike.Training;

/// <summary>Writes a ride as an activity file (.fit), which Strava, Garmin, TrainingPeaks and all others read, and reads its own files back.</summary>
public static class FitFile
{
    const byte Enum8 = 0, U8 = 2, U16 = 0x84, S32 = 0x85, U32 = 0x86, U32z = 0x8C, Text = 7;
    static int Size(byte t) => t switch { Enum8 or U8 => 1, U16 => 2, Text => (int)Name.Length, _ => 4 };

    /// <param name="onFoot">A run or a walk, by its pace. Nobody counts watts on foot, so there are none in it.</param>
    /// <remarks>
    /// The city is on no map, so the file names no place on earth: sites then show a virtual ride by its numbers. Coordinates of an empty sea wouldn't be honest either, and the usual ones are another game's island.
    /// Before the first field number of a message stands its own number: 0 the file, 23 the maker, 21 an event, 20 a second, 19 a lap, 18 the session, 34 the activity.
    /// </remarks>
    public static byte[] Write(RideLog ride, bool onFoot = false)
    {
        if (ride.Samples.Count == 0) throw new InvalidOperationException("Nothing was ridden.");
        var f = new Out(); var all = ride.Sum(); uint start = ride.Samples[0].Time, end = ride.Samples[^1].Time + 1; // each sample is the second that begins with it
        var (sport, sub) = !onFoot ? (2, 58) : ride.Samples.Where(s => s.Speed > .3f).Select(s => s.Speed).DefaultIfEmpty().Average() < Walking ? (11, 27) : (1, 58); // cycling and running, both virtual, or walking indoors
        long Watts(float v) => onFoot ? None16 : (long)v;
        f.Kind(0, 0, (0, Enum8), (1, U16), (2, U16), (3, U32z), (4, U32), (8, Text));
        f.Row(0, 4, Maker, 1, start | 1, start, 0); // an activity
        f.Kind(6, 23, (253, U32), (0, U8), (2, U16), (4, U16), (27, Text)); f.Row(6, start, 0, Maker, 1, 0);
        f.Kind(1, 21, (253, U32), (0, Enum8), (1, Enum8)); f.Row(1, start, 0, 0);

        if (onFoot) f.Kind(2, 20, (253, U32), (4, U8), (3, U8), (6, U16), (5, U32), (2, U16)); else f.Kind(2, 20, (253, U32), (4, U8), (3, U8), (6, U16), (5, U32), (2, U16), (7, U16));
        for (var i = 0; i < ride.Samples.Count; i++)
        {
            var s = ride.Samples[i]; if (i > 0 && ride.Samples[i - 1].Time is var was && s.Time - was > RideLog.Gap) { f.Row(1, was + 1, 0, 4); f.Row(1, s.Time, 0, 0); } // the clock stops while nobody moves
            long[] row = [s.Time, s.Cadence, s.Heart > 0 ? s.Heart : 0xFF, (long)Math.Clamp(s.Speed * 1000, 0, 65534), (long)(s.Distance * 100), (long)Math.Clamp((s.Height + 500) * 5, 0, 65534)]; f.Row(2, onFoot ? row : [.. row, s.Watts]);
        }
        f.Row(1, end, 0, 4);

        f.Kind(3, 19, (254, U16), (253, U32), (2, U32), (7, U32), (8, U32), (9, U32), (19, U16), (20, U16), (17, U8), (18, U8), (15, U8), (16, U8), (21, U16), (25, Enum8), (39, Enum8), (0, Enum8), (1, Enum8));
        var laps = ride.Laps.Where(l => l < ride.Samples.Count).ToArray();
        for (var i = 0; i < laps.Length; i++)
        {
            // a pause between two laps belongs to the one before it, so that all laps together last as long as the ride
            int a = laps[i], b = i + 1 < laps.Length ? laps[i + 1] : ride.Samples.Count; var s = ride.Sum(a, b); uint from = ride.Samples[a].Time, to = b < ride.Samples.Count ? ride.Samples[b].Time : end;
            f.Row(3, i, to, from, (to - from) * 1000L, s.Seconds * 1000L, (long)(s.Metres * 100), Watts(s.Watts), Watts(s.TopWatts), Or(s.Cadence), Or(Turns(a, b)), Or(s.Heart), Or(s.TopHeart), (long)s.Climbed, sport, sub, 9, 1);
        }
        f.Kind(4, 18, (254, U16), (253, U32), (2, U32), (7, U32), (8, U32), (9, U32), (48, U32), (11, U16), (14, U16), (20, U16), (21, U16), (22, U16), (34, U16), (35, U16), (36, U16), (45, U16), (25, U16), (26, U16), (5, Enum8), (6, Enum8), (18, U8), (19, U8), (16, U8), (17, U8), (0, Enum8), (1, Enum8));
        long Ftp(float v) => ride.Ftp > 0 ? Watts(v) : None16;
        f.Row(4, 0, end, start, (end - start) * 1000L, all.Seconds * 1000L, (long)(all.Metres * 100), onFoot ? None32 : (long)(all.Kilojoules * 1000), Watts((float)all.Kilojoules), (long)Math.Clamp(all.Metres / all.Seconds * 1000, 0, 65534), Watts(all.Watts), Watts(all.TopWatts), (long)all.Climbed,
            Watts(all.Weighted), Ftp(all.Load * 10), Ftp(all.Weighted / ride.Ftp * 1000), Ftp(ride.Ftp), 0, laps.Length, sport, sub, Or(all.Cadence), Or(Turns(0, ride.Samples.Count)), Or(all.Heart), Or(all.TopHeart), 8, 1);
        var here = (long)TimeZoneInfo.Local.GetUtcOffset(RideLog.Epoch.AddSeconds(end)).TotalSeconds;
        f.Kind(5, 34, (253, U32), (0, U32), (1, U16), (2, Enum8), (3, Enum8), (4, Enum8), (5, U32)); f.Row(5, end, all.Seconds * 1000L, 1, 0, 26, 1, end + here); // without a place the hour of the day has to be said
        return f.Done();
        int Turns(int a, int b) { var most = 0; for (var i = a; i < b; i++) most = Math.Max(most, ride.Samples[i].Cadence); return most; }
    }
    /// <summary>Slower than this while it went forward, in metres a second, is a walk.</summary>
    public const double Walking = 1.95;
    const int Maker = 255; const long None16 = 0xFFFF, None32 = 0xFFFFFFFF; // 255 is for makers without a number of their own
    static readonly byte[] Name = "RS Rider\0"u8.ToArray();
    static long Or(float v) => v > 0 ? (long)MathF.Round(v) : 0xFF;

    /// <summary>
    /// A ride from a file that <see cref="Write"/> made, or null when it is not one whole, sound activity file with at least one second in it. What it is made of comes from the file itself, so fields and
    /// messages nobody here needs are passed over. Not in the file, so not given back: when the program was started (<see cref="RideLog.Start"/> is the first second that was ridden), a lap pressed after the last
    /// second, the part of the ftp behind the point, and north and east (NaN). Rounded down: distance to 1 cm, speed to 1 mm/s, height to 20 cm.
    /// </summary>
    public static RideLog? Read(byte[] file)
    {
        if (file is not { Length: >= 14 } || file[0] < 12 || file.Length < file[0] + 2 || !file.AsSpan(8, 4).SequenceEqual(".FIT"u8)) return null;
        int at = file[0], end = file.Length - 2; if (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)) != end - at || Crc(file) != 0) return null;
        var kinds = new Kind?[16]; var samples = new List<Sample>(); var laps = new List<uint>(); uint clock = 0; long ftp = 0;
        while (at < end)
        {
            var head = file[at++]; var packed = (head & 0x80) != 0; // a packed head carries the last five bits of the time
            if (!packed && (head & 0x40) != 0) { if ((kinds[head & 15] = Kind.Read(file, ref at, end, (head & 0x20) != 0)) == null) return null; continue; }
            if (kinds[packed ? head >> 5 & 3 : head & 15] is not { } k || k.Size > end - at) return null;
            if (packed && clock > 0) clock += (uint)((head & 31) - clock & 31);
            long watts = 0, cadence = 0, heart = 0, speed = 0, from = 0; long? distance = null, height = null; var i = at; at += k.Size;
            foreach (var (n, size, type) in k.Fields)
            {
                var v = Value(file.AsSpan(i, size), type, k.Big); i += size; if (v is not { } x) continue;
                switch (k.Global, n)
                {
                    case (_, 253): clock = (uint)x; break;
                    case (20, 7): watts = x; break; case (20, 4): cadence = x; break; case (20, 3): heart = x; break; case (20, 6): speed = x; break;
                    case (20, 5): distance = x; break; case (20, 2): height = x; break;
                    case (19, 2): from = x; break; case (18, 45): ftp = x; break;
                }
            }
            if (k.Global == 19 && from > 0) laps.Add((uint)from);
            if (k.Global != 20 || clock <= (samples.Count > 0 ? samples[^1].Time : 0)) continue; // time only ever goes on
            var was = samples.Count > 0 ? samples[^1] : default;
            samples.Add(new(clock, (ushort)Math.Clamp(watts, 0, 65534), (byte)Math.Clamp(cadence, 0, 254), (byte)Math.Clamp(heart, 0, 254), speed / 1000f, distance / 100.0 ?? was.Distance, height / 5f - 500 ?? was.Height, float.NaN, float.NaN));
        }
        if (samples.Count == 0) return null;
        var r = new RideLog(RideLog.Epoch.AddSeconds(samples[0].Time), ftp); r.Samples.AddRange(samples); laps.Sort(); var s = 0;
        foreach (var l in laps) { while (s < samples.Count && samples[s].Time < l) s++; if (s < samples.Count && s > r.Laps[^1]) r.Laps.Add(s); }
        return r;
    }

    /// <summary>One whole number, or null when it is marked as missing or is something else: a text, a list, a fraction.</summary>
    static long? Value(ReadOnlySpan<byte> b, byte type, bool big)
    {
        var (size, signed, zero) = (type & 31) switch { 0 or 2 or 13 => (1, false, false), 1 => (1, true, false), 3 => (2, true, false), 4 => (2, false, false), 5 => (4, true, false), 6 => (4, false, false), 10 => (1, false, true), 11 => (2, false, true), 12 => (4, false, true), _ => (0, false, false) };
        if (size == 0 || b.Length != size) return null;
        long v = 0; for (var i = 0; i < size; i++) v |= (long)b[big ? size - 1 - i : i] << 8 * i;
        var all = (1L << 8 * size) - 1; if (v == (zero ? 0 : signed ? all >> 1 : all)) return null;
        return signed && v > all >> 1 ? v - all - 1 : v;
    }

    /// <summary>What the rows of one kind are made of, as the file itself says.</summary>
    sealed record Kind(int Global, bool Big, (byte Field, byte Size, byte Type)[] Fields, int Size)
    {
        /// <param name="more">Fields of other makers follow, which only have to be passed over.</param>
        public static Kind? Read(byte[] d, ref int at, int end, bool more)
        {
            if (end - at < 5 || d[at + 1] > 1) return null;
            var big = d[at + 1] == 1; var global = big ? d[at + 2] << 8 | d[at + 3] : d[at + 3] << 8 | d[at + 2]; int n = d[at + 4], size = 0; at += 5; if (end - at < n * 3) return null;
            var fields = new (byte, byte, byte)[n]; for (var i = 0; i < n; i++, at += 3) { fields[i] = (d[at], d[at + 1], d[at + 2]); size += d[at + 1]; }
            if (!more) return new(global, big, fields, size);
            if (at >= end) return null;
            n = d[at++]; if (end - at < n * 3) return null;
            for (var i = 0; i < n; i++, at += 3) size += d[at + 1];
            return new(global, big, fields, size);
        }
    }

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
            b.Add((byte)local); for (var i = 0; i < v.Length; i++) if (k[i] == Text) b.AddRange(Name); else for (var s = 0; s < Size(k[i]); s++) b.Add((byte)(v[i] >> 8 * s)); // the only text there is
        }
        public byte[] Done()
        {
            var o = new byte[14 + b.Count + 2]; o[0] = 14; o[1] = 0x10; BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(2), 2132); BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(4), (uint)b.Count);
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
