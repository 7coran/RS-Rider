using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Rider.Fetch;

/// <summary>Makes a version ready for the way: the game's folder becomes a list and parcels. What an older list has already is not packed again, so nobody downloads it twice.</summary>
public static class Packer
{
    /// <summary>Beyond this share of its bytes, what nobody needs any more is a nuisance to new players, and an old unit is made anew.</summary>
    const double Stale = 0.5; const long Together = 1 << 20, Loose = 2 << 20, MostParcel = 200L << 20;

    /// <param name="to">Gets the list and, in a folder called after the version, the new parcels.</param>
    public static Listing Pack(string from, string to, string version, long build, string news, Listing? before, int hands, Action<string> say)
    {
        from = Path.GetFullPath(from); string[] paths = [.. Directory.GetFiles(from, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(from, f).Replace('\\', '/')).Where(p => p != Listing.Name).Order(StringComparer.Ordinal)];
        var files = paths.AsParallel().AsOrdered().WithDegreeOfParallelism(hands).Select(p => { string f = Path.Combine(from, p); using var s = File.OpenRead(f); return (Path: p, Size: s.Length, Sum: Convert.ToHexString(SHA256.HashData(s))); }).ToArray();
        // where the older version has it
        var has = new Dictionary<string, (int Unit, int Index)>();
        if (before != null) { var wanted = files.Select(f => f.Sum).ToHashSet(); foreach (var g in before.Files.Where(f => wanted.Contains(f.Sum)).DistinctBy(f => f.Sum).GroupBy(f => f.Unit)) if (g.Sum(f => f.Size) >= before.Units[g.Key].Sizes.Sum() * Stale) foreach (var f in g) has[f.Sum] = (g.Key, f.Index); }
        var units = new List<Unit>(); var parcels = new List<Parcel>(); var place = new Dictionary<string, (int Unit, int Index)>(); var kept = new Dictionary<int, int>(); var keptParcels = new Dictionary<int, int>();
        foreach (var f in files) if (has.TryGetValue(f.Sum, out var at) && !place.ContainsKey(f.Sum))
        {
            if (!kept.TryGetValue(at.Unit, out int unit)) { var old = before!.Units[at.Unit]; if (!keptParcels.TryGetValue(old.Parcel, out int parcel)) { keptParcels[old.Parcel] = parcel = parcels.Count; parcels.Add(before.Parcels[old.Parcel]); } kept[at.Unit] = unit = units.Count; units.Add(old with { Parcel = parcel }); }
            place[f.Sum] = (unit, at.Index);
        }
        var groups = new List<(Way Way, string[] Paths, string[] Sums)>(); var open = new Dictionary<string, (List<string> Paths, List<string> Sums, long Size)>();
        void Shut(string kind, Way way) { if (open.Remove(kind, out var g)) groups.Add((way, [.. g.Paths], [.. g.Sums])); }
        foreach (var f in files.DistinctBy(f => f.Sum).Where(f => !place.ContainsKey(f.Sum)))
        {
            var (way, kind) = Kind(from, f.Path, f.Size); if (f.Size >= (way == Way.Squeezed ? Loose : Together)) { groups.Add((way, [f.Path], [f.Sum])); continue; }
            // small ones travel together with their like: alone they are too short to learn anything from
            if (open.TryGetValue(kind, out var g) && g.Size + f.Size > (way == Way.Squeezed ? Loose : Together)) { Shut(kind, way); g = default; }
            (g.Paths ??= []).Add(f.Path); (g.Sums ??= []).Add(f.Sum); g.Size += f.Size; open[kind] = g;
        }
        foreach (string kind in open.Keys.ToArray()) Shut(kind, (Way)(kind[0] - '0'));
        // what is most work first, settled light alone: it alone takes 3 GB of memory
        long Raw((Way, string[] Paths, string[]) g) => g.Paths.Sum(p => new FileInfo(Path.Combine(from, p)).Length); var made = new ConcurrentDictionary<int, (byte[][] Blocks, long[] Sizes, Way Way)>(); int done = 0; long all = groups.Sum(Raw), sofar = 0; var order = Enumerable.Range(0, groups.Count).OrderByDescending(i => Raw(groups[i])).ToArray();
        void Make(int i)
        {
            var g = groups[i]; var data = g.Paths.Select(p => File.ReadAllBytes(Path.Combine(from, p))).ToArray(); var way = g.Way; byte[][] blocks;
            if (way == Way.Squeezed) blocks = Squeeze.Encode(data);
            else { byte[] whole = [.. data.SelectMany(d => d)]; blocks = [way == Way.Brotli ? Brotli(whole) : whole]; if (blocks[0].Length >= whole.Length) (way, blocks) = (Way.Plain, [whole]); }
            made[i] = (blocks, [.. data.Select(d => (long)d.Length)], way); long n = Interlocked.Add(ref sofar, data.Sum(d => (long)d.Length)); if (Interlocked.Increment(ref done) % 100 == 0) say($"{done} of {groups.Count} units, {n >> 20} of {all >> 20} MB");
        }
        foreach (int i in order.Where(i => Raw(groups[i]) > 100 << 20)) Make(i);
        Parallel.ForEach(Partitioner.Create(order.Where(i => Raw(groups[i]) <= 100 << 20).ToArray(), true), new() { MaxDegreeOfParallelism = hands }, Make);
        string dir = Path.Combine(to, version); if (groups.Count > 0) Directory.CreateDirectory(dir); FileStream? box = null;
        // the same version once more, before it is out: its new parcels stand beside the ones it has
        string ours = $"{version}/parts-{version}-"; int number = before?.Parcels.Where(p => p.Where.StartsWith(ours, StringComparison.Ordinal)).Select(p => int.Parse(p.Where[ours.Length..^4]) + 1).DefaultIfEmpty().Max() ?? 0;
        for (int i = 0; i < groups.Count; i++)
        {
            var (blocks, sizes, way) = made[i]; long length = blocks.Sum(b => (long)b.Length);
            if (box == null || box.Length > 0 && box.Length + length > MostParcel) { Close(); string name = $"parts-{version}-{number++:00}.bin"; box = File.Create(Path.Combine(dir, name)); parcels.Add(new(version + "/" + name, 0)); }
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long at = box!.Position; foreach (var b in blocks) { box.Write(b); sum.AppendData(b); }
            for (int k = 0; k < sizes.Length; k++) place[groups[i].Sums[k]] = (units.Count, k); units.Add(new(way, Convert.ToHexString(sum.GetHashAndReset()), parcels.Count - 1, at, [.. blocks.Select(b => b.Length)], sizes));
        }
        Close(); void Close() { if (box == null) return; parcels[^1] = parcels[^1] with { Size = box.Length }; box.Dispose(); box = null; }
        var list = new Listing(version, build, news, [.. parcels], [.. units], [.. files.Select(f => new Entry(f.Path, f.Size, f.Sum, place[f.Sum].Unit, place[f.Sum].Index))]); byte[] text = list.Write(); Listing.Read(text); Directory.CreateDirectory(to); File.WriteAllBytes(Path.Combine(to, Listing.Name), text); return list;
    }

    static byte[] Brotli(byte[] data) { var to = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length) + 64]; return BrotliEncoder.TryCompress(data, to, out int n, 11, 24) ? to[..n] : data; }

    /// <summary>How a file travels, and which others it goes well with.</summary>
    static (Way, string) Kind(string from, string path, long size)
    {
        string end = Path.GetExtension(path).ToLowerInvariant(), dir = Path.GetDirectoryName(path)!.Replace('\\', '/');
        if (end is ".ogg" or ".png" or ".jpg" or ".mp3" or ".flac" or ".zip") return (Way.Plain, $"{(int)Way.Plain}{dir}");
        using var f = File.OpenRead(Path.Combine(from, path)); Span<byte> head = stackalloc byte[4096]; head = head[..f.ReadAtLeast(head, head.Length, false)];
        if (!head.StartsWith("SPAK"u8)) return (Way.Brotli, $"{(int)Way.Brotli}{dir}{end}");
        // pictures of one format and size, or models of one kind, learn from each other
        string about = Encoding.Latin1.GetString(head); int at = about.IndexOf("format\"", StringComparison.OrdinalIgnoreCase); string format = at < 0 ? path[dir.Length..].TrimStart('/')[..1] : about.Substring(at, Math.Min(18, about.Length - at)); return (Way.Squeezed, $"{(int)Way.Squeezed}{dir}{format}");
    }
}
