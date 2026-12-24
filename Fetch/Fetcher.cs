using System.IO.Compression;
using System.Security.Cryptography;

namespace Rider.Fetch;

/// <summary>
/// Brings a folder to a version. Everything new is fetched and checked into "new" beside the game first, which may take several starts and goes on where it was;
/// only then, and only while the game isn't running, <see cref="Swap"/> moves it into place, which takes a moment and can be broken off at any point.
/// Only files that a list named are ever touched: whatever else lies there stays.
/// </summary>
public sealed class Fetcher(string home, Source source)
{
    /// <summary>What the list calls the starter. It is the setup program itself.</summary>
    public const string Starter = "RS Rider.exe";
    readonly string _new = Path.Combine(home, "new"); string Whole => Path.Combine(_new, "whole.list");
    public string Home => home;

    // ---- how far it is, read from another thread
    long _got, _done; public long ToGet { get; private set; } public long ToDo { get; private set; } public long Got => Interlocked.Read(ref _got); public long Done => Interlocked.Read(ref _done);
    /// <summary>The line is broken, and it is tried again.</summary>
    public string? Waits { get; private set; }

    public static Listing? Installed(string home) => Open(Path.Combine(home, Listing.Name));
    static Listing? Open(string file) { try { return File.Exists(file) ? Listing.Read(File.ReadAllBytes(file)) : null; } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; } }
    string At(string path) => Path.Combine(home, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The files that a version needs and this folder hasn't got. What was installed is believed when its length is right, or read again with <paramref name="doubt"/>.</summary>
    public Entry[] Missing(Listing to, bool doubt = false)
    {
        var had = Installed(home)?.Files.ToDictionary(f => f.Path, f => f.Sum) ?? [];
        bool Has(Entry f) { var there = new FileInfo(At(f.Path)); return there.Exists && there.Length == f.Size && (!doubt && had.TryGetValue(f.Path, out var sum) ? sum == f.Sum : SumOf(there.FullName) == f.Sum); }
        return [.. to.Files.AsParallel().AsOrdered().Where(f => !Has(f))];
    }
    static string SumOf(string file) { using var from = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(from)); }

    /// <summary>How much of it would be downloaded, and how much room it takes until it is in place.</summary>
    public static (long Download, long Room) Cost(Listing to, IEnumerable<Entry> missing) { var all = missing.ToArray(); return (all.Select(f => f.Unit).Distinct().Sum(u => to.Units[u].Length), all.DistinctBy(f => f.Sum).Sum(f => f.Size)); }

    /// <summary>Fetches and unpacks all that is missing. Afterwards <see cref="Swap"/> finds a whole version.</summary>
    /// <param name="hands">How many units are unpacked at once; one when a game runs beside it.</param>
    public async Task Fetch(Listing to, Entry[] missing, int hands, CancellationToken stop)
    {
        Directory.CreateDirectory(_new); try { File.Delete(Whole); } catch (IOException) { }
        // what an earlier try has brought counts, once it was read again
        var wanted = missing.GroupBy(f => f.Sum).ToDictionary(g => g.Key, g => g.First());
        foreach (string file in Directory.GetFiles(_new)) if (!(wanted.TryGetValue(Path.GetFileName(file), out var f) && new FileInfo(file).Length == f.Size && SumOf(file) == f.Sum)) File.Delete(file);
        var left = wanted.Values.Where(f => !File.Exists(Path.Combine(_new, f.Sum))).ToArray(); var units = left.GroupBy(f => f.Unit).Select(g => (Unit: to.Units[g.Key], Files: g.ToArray())).ToArray();
        ToGet = units.Sum(u => u.Unit.Length); ToDo = left.Sum(f => f.Size); (_got, _done) = (0, 0);
        // settled light is one unit as large as the memory of a small computer: last and alone
        const long Big = 100L << 20; bool Alone((Unit Unit, Entry[] Files) u) => u.Unit.Length > Big;
        // units that lie side by side come with one question
        var asks = new List<List<(Unit Unit, Entry[] Files)>>();
        foreach (var u in units.Where(u => !Alone(u)).OrderBy(u => u.Unit.Parcel).ThenBy(u => u.Unit.At)) if (asks.Count > 0 && asks[^1][^1].Unit is var last && last.Parcel == u.Unit.Parcel && last.At + last.Length == u.Unit.At && asks[^1].Sum(a => a.Unit.Length) + u.Unit.Length <= 12 << 20) asks[^1].Add(u); else asks.Add([u]);
        using var room = new SemaphoreSlim(hands); using var lines = new SemaphoreSlim(hands == 1 ? 2 : 6); using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        async Task Ask(List<(Unit Unit, Entry[] Files)> all, int width)
        {
            // no more is downloaded ahead than hands can soon unpack
            await lines.WaitAsync(end.Token);
            try
            {
                var bytes = new byte[all.Sum(u => u.Unit.Length)]; await Bring(to.Parcels[all[0].Unit.Parcel], all[0].Unit.At, bytes, end.Token); long at = 0;
                foreach (var (unit, files) in all) { await room.WaitAsync(end.Token); try { long from = at; await Task.Run(() => Unpack(unit, bytes, (int)from, files, width), end.Token); } finally { room.Release(); } at += unit.Length; }
            }
            catch { end.Cancel(); throw; }
            finally { lines.Release(); }
        }
        var work = asks.Select(a => Ask(a, 1)).ToArray();
        try { await Task.WhenAll(work); }
        catch when (!stop.IsCancellationRequested) { throw work.SelectMany(t => t.Exception?.InnerExceptions ?? Enumerable.Empty<Exception>()).FirstOrDefault(e => e is not OperationCanceledException) ?? new IOException("It was broken off"); }
        foreach (var u in units.Where(Alone)) await Ask([u], hands);
        Put(Whole, to.Write());
    }

    /// <summary>Bytes of a parcel. A line that breaks is taken up again where it was, for as long as somebody has the patience.</summary>
    async Task Bring(Parcel parcel, long at, byte[] to, CancellationToken stop)
    {
        const int Piece = 16 << 20;
        for (int n = 0; n < to.Length;)
            for (int wait = 1; ; wait = Math.Min(wait * 2, 30))
            {
                int had = 0; try { await source.Take(parcel, at + n, to.AsMemory(n, Math.Min(Piece, to.Length - n)), k => { had += k; Interlocked.Add(ref _got, k); }, stop); n += had; Waits = null; break; }
                catch (Exception e) when (!stop.IsCancellationRequested && e is HttpRequestException { StatusCode: null or >= System.Net.HttpStatusCode.InternalServerError or System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.Forbidden } or IOException and not FileNotFoundException and not DirectoryNotFoundException or OperationCanceledException)
                { n += had; if (had > 0) wait = 1; Waits = e.Message; await Task.Delay(wait * 1000, stop); if (n >= to.Length) break; }
            }
    }

    void Unpack(Unit unit, byte[] bytes, int at, Entry[] files, int width)
    {
        ReadOnlySpan<byte> raw = bytes.AsSpan(at, (int)unit.Length); if (Convert.ToHexString(SHA256.HashData(raw)) != unit.Sum) throw new InvalidDataException("Something arrived damaged. Please try again.");
        void Keep(Entry f, ReadOnlySpan<byte> data)
        {
            if (data.Length != f.Size || Convert.ToHexString(SHA256.HashData(data)) != f.Sum) throw new InvalidDataException($"{f.Path} didn't come out right"); Put(Path.Combine(_new, f.Sum), data); Interlocked.Add(ref _done, f.Size);
        }
        if (unit.Way == Way.Squeezed)
        {
            var all = Squeeze.Decode(bytes, at, unit.Blocks, width); foreach (var f in files) Keep(f, all[f.Index]); return;
        }
        if (unit.Way == Way.Brotli) { var big = new byte[unit.Sizes.Sum()]; if (!BrotliDecoder.TryDecompress(raw, big, out int n) || n != big.Length) throw new InvalidDataException("Something arrived damaged. Please try again."); raw = big; }
        foreach (var f in files) Keep(f, raw.Slice((int)unit.Sizes.Take(f.Index).Sum(), (int)f.Size));
    }
    /// <summary>Under its name only once all of it is written.</summary>
    static void Put(string file, ReadOnlySpan<byte> data) { using (var to = File.Create(file + ".half")) to.Write(data); File.Move(file + ".half", file, true); }

    // ---- into place

    /// <summary>A fetched version that waits to be put in place.</summary>
    public Listing? Waiting => Open(Whole);

    /// <summary>The game runs: Windows lends nobody a program that does.</summary>
    public bool Busy
    {
        get
        {
            foreach (string name in new[] { "game/Rider.exe", "game/Rider.dll" })
                if (File.Exists(At(name))) try { using var try_ = new FileStream(At(name), FileMode.Open, FileAccess.ReadWrite, FileShare.None); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
            return false;
        }
    }

    /// <summary>Puts the waiting version in place. Broken off anywhere, the next call goes on: what was moved is no longer in "new", and the list of what is installed comes last.</summary>
    /// <returns>False when there is nothing waiting, or a part of it is gone.</returns>
    public bool Swap()
    {
        if (Waiting is not { } to) return false; var was = Installed(home); var had = was?.Files.ToDictionary(f => f.Path, f => f.Sum) ?? [];
        // the same content may be wanted in several places: all but the last are copies
        var moves = to.Files.Where(f => File.Exists(Path.Combine(_new, f.Sum))).GroupBy(f => f.Sum).ToArray(); var fresh = moves.SelectMany(g => g).Select(f => f.Path).ToHashSet();
        if (to.Files.Any(f => !fresh.Contains(f.Path) && !(new FileInfo(At(f.Path)) is { Exists: true } there && there.Length == f.Size && (had.GetValueOrDefault(f.Path) == f.Sum || SumOf(there.FullName) == f.Sum)))) { Directory.Delete(_new, true); return false; }
        foreach (var g in moves)
        {
            string from = Path.Combine(_new, g.Key); var all = g.ToArray();
            for (int i = 0; i < all.Length; i++) { string at = At(all[i].Path); Directory.CreateDirectory(Path.GetDirectoryName(at)!); Aside(at); if (i < all.Length - 1) File.Copy(from, at, true); else File.Move(from, at, true); }
        }
        var stays = to.Files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase); if (was != null) Drop(was.Files.Select(f => f.Path).Where(p => !stays.Contains(p)));
        Put(At(Listing.Name), to.Write()); Directory.Delete(_new, true); return true;
    }
    /// <summary>A program that runs can't be written over, but it can be called something else. The starter is such a one.</summary>
    void Aside(string file) { if (OperatingSystem.IsWindows() && file.EndsWith(Starter, StringComparison.OrdinalIgnoreCase) && File.Exists(file)) File.Move(file, file + ".old", true); }
    /// <summary>What was left of the last starter, once it has ended.</summary>
    public void Tidy() { try { File.Delete(At(Starter) + ".old"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    void Drop(IEnumerable<string> paths)
    {
        var folders = new HashSet<string>(); foreach (string p in paths) { string at = At(p); try { File.Delete(at); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; } for (string? d = Path.GetDirectoryName(at); d != null && d.Length > home.Length; d = Path.GetDirectoryName(d)) folders.Add(d); }
        foreach (string d in folders.OrderByDescending(d => d.Length)) if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
    }
    /// <summary>Takes away what was installed here, and nothing else.</summary>
    public void Remove()
    {
        if (Directory.Exists(_new)) Directory.Delete(_new, true); if (Installed(home) is { } was) Drop(was.Files.Select(f => f.Path)); Tidy(); File.Delete(At(Listing.Name)); File.Delete(At(News)); if (Directory.Exists(home) && !Directory.EnumerateFileSystemEntries(home).Any()) Directory.Delete(home);
    }

    /// <summary>One line for the game that runs meanwhile: what the starter is doing about a newer version.</summary>
    public const string News = "update.txt";
    public void Tell(string line) { try { File.WriteAllText(At(News), line); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
