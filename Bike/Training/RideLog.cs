using System.Buffers.Binary;

namespace Rider.Bike.Training;

/// <summary>One second of a ride.</summary>
/// <param name="North">Metres from the level's middle, for the line on a map; NaN when there is none.</param>
public readonly record struct Sample(uint Time, ushort Watts, byte Cadence, byte Heart, float Speed, double Distance, float Height, float North, float East);

/// <summary>
/// Records a ride once a second and works out what it was. Every few seconds what is new goes to a journal file, so a crash or a power cut loses at most that,
/// see <see cref="Recover"/>. Standing still is not recorded, as in every cycling computer; legs that turn or run on the spot are.
/// </summary>
public sealed class RideLog : IDisposable
{
    public const int Row = 36; const int Head = 16;
    /// <summary>Seconds without a sample that are a pause.</summary>
    public const int Gap = 3;
    public readonly List<Sample> Samples = []; public readonly List<int> Laps = [0];
    readonly FileStream? journal; readonly string? path; int written; float carry; double watts, cadence, heart, speed; float ftp;
    public DateTime Start { get; }
    public float Ftp => ftp;

    public RideLog(DateTime startUtc, float ftp, string? journalPath = null)
    {
        Start = startUtc; this.ftp = ftp; path = journalPath;
        if (path == null) return;
        // a disk that refuses costs the journal, never the ride
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            journal = new(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            Span<byte> head = stackalloc byte[16]; "RIDE1\0\0\0"u8.CopyTo(head); BinaryPrimitives.WriteSingleLittleEndian(head[8..], ftp); BinaryPrimitives.WriteUInt32LittleEndian(head[12..], Seconds(startUtc)); journal.Write(head); journal.Flush(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <param name="elapsed">Seconds since the start by the clock on the wall.</param>
    public void Step(float dt, double elapsed, in BikeNow b, float metresPerSecond, double distance, float height, float north = float.NaN, float east = float.NaN)
    {
        if (!(dt > 0)) return;
        dt = Math.Min(dt, 1); ftp = b.Ftp;
        watts += b.Watts * dt; cadence += b.Cadence * dt; heart += b.Heart * dt; speed += metresPerSecond * dt; carry += dt;
        if (carry < 1) return;
        var s = new Sample(Seconds(Start) + (uint)elapsed, (ushort)Math.Clamp(watts / carry, 0, 4000), (byte)Math.Clamp(cadence / carry, 0, 250), (byte)Math.Clamp(heart / carry, 0, 250), (float)(speed / carry), distance, height, north, east);
        watts = cadence = heart = speed = 0; carry = Math.Min(carry - 1, 1);
        if (s.Watts == 0 && s.Cadence == 0 && s.Speed < .3f || Samples.Count > 0 && s.Time <= Samples[^1].Time) return;
        Samples.Add(s);
        if (journal != null && Samples.Count - written >= 10) try { Flush(); } catch (IOException) { } // full: tried again with the next second
    }
    public void Lap() { if (Samples.Count > Laps[^1]) Laps.Add(Samples.Count); }

    void Flush()
    {
        if (journal == null) return;
        Span<byte> b = stackalloc byte[Row];
        journal.Position = Head + (long)written * Row; // a row that a full disk cut off is written over
        for (var i = written; i < Samples.Count; i++) { Pack(Samples[i], b); journal.Write(b); }
        journal.Flush(true); written = Samples.Count;
    }
    static void Pack(in Sample s, Span<byte> b)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(b, s.Time); BinaryPrimitives.WriteUInt16LittleEndian(b[4..], s.Watts); b[6] = s.Cadence; b[7] = s.Heart; BinaryPrimitives.WriteSingleLittleEndian(b[8..], s.Speed);
        BinaryPrimitives.WriteDoubleLittleEndian(b[12..], s.Distance); BinaryPrimitives.WriteSingleLittleEndian(b[20..], s.Height); BinaryPrimitives.WriteSingleLittleEndian(b[24..], s.North); BinaryPrimitives.WriteSingleLittleEndian(b[28..], s.East);
        BinaryPrimitives.WriteUInt32LittleEndian(b[32..], Sum(b[..32]));
    }
    static uint Sum(ReadOnlySpan<byte> b) { var h = 2166136261u; foreach (var x in b) h = (h ^ x) * 16777619; return h; }

    /// <summary>A ride whose program ended before it was saved, or null. Stops at the first row that was cut off or damaged.</summary>
    public static RideLog? Recover(string path)
    {
        if (!File.Exists(path)) return null;
        var d = File.ReadAllBytes(path); if (d.Length < 16 + Row || !d.AsSpan(0, 5).SequenceEqual("RIDE1"u8)) return null;
        var list = new List<Sample>();
        for (var i = 16; i + Row <= d.Length; i += Row)
        {
            var b = d.AsSpan(i, Row); if (BinaryPrimitives.ReadUInt32LittleEndian(b[32..]) != Sum(b[..32])) break;
            list.Add(new(BinaryPrimitives.ReadUInt32LittleEndian(b), BinaryPrimitives.ReadUInt16LittleEndian(b[4..]), b[6], b[7], BinaryPrimitives.ReadSingleLittleEndian(b[8..]), BinaryPrimitives.ReadDoubleLittleEndian(b[12..]),
                BinaryPrimitives.ReadSingleLittleEndian(b[20..]), BinaryPrimitives.ReadSingleLittleEndian(b[24..]), BinaryPrimitives.ReadSingleLittleEndian(b[28..])));
        }
        if (list.Count == 0) return null;
        // the start as it was, so that the file gets the same name again; older journals don't have it
        uint began = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(12)); if (list[0].Time - began > 3600) began = list[0].Time;
        var r = new RideLog(Epoch.AddSeconds(began), BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(8))); r.Samples.AddRange(list); return r;
    }
    /// <summary>The ride is kept elsewhere now: the journal can go.</summary>
    public void Saved() { journal?.Dispose(); if (path != null) File.Delete(path); }
    public void Dispose() { if (journal is { CanWrite: true }) try { Flush(); } finally { journal.Dispose(); } }

    // ---------- what it was ----------
    /// <summary>Sports watches count seconds from the last day of 1989.</summary>
    public static readonly DateTime Epoch = new(1989, 12, 31, 0, 0, 0, DateTimeKind.Utc);
    public static uint Seconds(DateTime utc) => (uint)Math.Max(0, (utc - Epoch).TotalSeconds);

    public RideSum Sum(int from = 0, int to = int.MaxValue)
    {
        to = Math.Min(to, Samples.Count); if (to <= from) return default;
        double w = 0, c = 0, h = 0, up = 0; int cn = 0, hn = 0, top = 0, topHeart = 0; var strain = new Strain(); var low = Samples[from].Height;
        for (var i = from; i < to; i++)
        {
            var s = Samples[i]; w += s.Watts; top = Math.Max(top, s.Watts); topHeart = Math.Max(topHeart, s.Heart);
            if (s.Cadence > 0) { c += s.Cadence; cn++; }
            if (s.Heart > 0) { h += s.Heart; hn++; }
            strain.Second(ftp > 0 ? s.Watts / ftp : 0);
            // half a metre has to be climbed before it counts, or a bumpy road makes a mountain
            if (s.Height > low + .5f) { up += s.Height - low; low = s.Height; } else if (s.Height < low) low = s.Height;
        }
        var n = to - from;
        return new(n, Samples[to - 1].Distance - (from > 0 ? Samples[from - 1].Distance : Math.Max(0, Samples[from].Distance - Samples[from].Speed)), (float)(w / n), top, strain.Weighted * ftp, cn > 0 ? (float)(c / cn) : 0, hn > 0 ? (float)(h / hn) : 0, topHeart, (float)up, w / 1000, strain.Load);
    }

    /// <summary>The best mean power over each of <see cref="Records.Spans"/>, 0 where the ride was shorter. A pause breaks a stretch.</summary>
    public float[] Bests()
    {
        var best = new float[Records.Spans.Length];
        for (var k = 0; k < best.Length; k++)
        {
            var n = Records.Spans[k]; double sum = 0; var run = 0;
            for (var i = 0; i < Samples.Count; i++)
            {
                if (i > 0 && Samples[i].Time - Samples[i - 1].Time > Gap) { run = 0; sum = 0; }
                sum += Samples[i].Watts; run++; if (run > n) sum -= Samples[i - n].Watts;
                if (run >= n) best[k] = Math.Max(best[k], (float)(sum / n));
            }
        }
        return best;
    }
}

/// <param name="Weighted">Mean watts with hard minutes counting more.</param>
public readonly record struct RideSum(int Seconds, double Metres, float Watts, int TopWatts, float Weighted, float Cadence, float Heart, int TopHeart, float Climbed, double Kilojoules, float Load);
