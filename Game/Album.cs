using System.Collections.Concurrent;
using Rider.Game.Old;
using StbImageSharp;
using StbImageWriteSharp;

namespace Rider.Game;

/// <summary>A picture in the album: its file, what it is of, and when.</summary>
sealed record Photo(string File, string Words, DateTime When);
/// <summary>A replay on the disk, without its inside.</summary>
sealed record Reel(string File, string Kind, string Title, string World, DateTime When, double Seconds);

/// <summary>
/// The photos in the player's own pictures folder and the replays beside their save. All reading and writing is done by one thread of its own, one thing after the other; what it finds is handed over whole.
/// Nothing that goes wrong with a file ever reaches the ride: it is told once in <see cref="Trouble"/> and the file is left out.
/// </summary>
sealed class Album : IDisposable
{
    /// <summary>So many replays are kept, the newest, and no more than this altogether.</summary>
    public const int Reels = 20; public const long Room = 160L << 20; public const int ThumbW = 184, ThumbH = 104; const string Kind = ".rsreplay";
    public readonly string Pictures, Replays; readonly string _small; readonly BlockingCollection<Action> _work = []; readonly Thread _thread; readonly ConcurrentDictionary<string, Sprite?> _thumbs = []; volatile Photo[] _photos = []; volatile Reel[] _reels = []; volatile int _changes; string? _asked; volatile Tuple<string, Sprite?>? _large;
    /// <param name="home">The game's own folder: replays, and the photos made small for the album.</param>
    public Album(string pictures, string home)
    {
        (Pictures, Replays, _small) = (pictures, Path.Combine(home, "Replays"), Path.Combine(home, "Replays", "small"));
        _thread = new(() => { foreach (var does in _work.GetConsumingEnumerable()) try { does(); } catch (Exception e) { Trouble = e is IOException or UnauthorizedAccessException ? "The album couldn't be read or written: " + e.Message : null; Sapien.Core.Log.Warn("Album: " + e.Message); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "album" }; _thread.Start(); Do(Look);
    }
    void Do(Action does) { if (!_work.IsAddingCompleted) _work.Add(does); }
    /// <summary>Where the player's pictures lie; in the game's own folder where there is no such place.</summary>
    public static string Folder(string home) { string own = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); return own.Length > 0 && Directory.Exists(own) ? Path.Combine(own, "RS Rider") : Path.Combine(home, "Pictures"); }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Photo> Photos => _photos; public IReadOnlyList<Reel> Kept => _reels;
    /// <summary>Grows whenever there is something new to be painted.</summary>
    public int Changes => _changes; public string? Trouble { get; private set; }
    /// <summary>Waits until everything asked for was done: at the end, and in trials.</summary>
    public bool Wait(int milliseconds) { using var done = new ManualResetEventSlim(); Do(done.Set); return done.Wait(milliseconds); }
    public void Dispose() { _work.CompleteAdding(); _thread.Join(900); }

    void Look()
    {
        List<Photo> all = []; if (Directory.Exists(Pictures)) foreach (var f in new DirectoryInfo(Pictures).EnumerateFiles("*.jpg")) all.Add(Of(f)); _photos = [.. all.OrderByDescending(p => p.When)];
        List<Reel> reels = []; if (Directory.Exists(Replays)) foreach (var f in new DirectoryInfo(Replays).EnumerateFiles("*" + Kind)) if (Known(f) is { } r) reels.Add(r); _reels = [.. reels.OrderByDescending(r => r.When)]; _changes++;
    }
    static Photo Of(FileInfo f)
    {
        // 2026-12-24 18.30.05 Boss beaten.jpg
        string n = Path.GetFileNameWithoutExtension(f.Name); return n.Length >= 19 && DateTime.TryParseExact(n[..19], "yyyy-MM-dd HH.mm.ss", null, System.Globalization.DateTimeStyles.None, out var when) ? new(f.FullName, n.Length > 20 ? n[20..] : "", when) : new(f.FullName, n, f.LastWriteTime);
    }
    /// <summary>A file that didn't change since is not read again: twenty of them are fifty megabytes, and that would be felt while riding.</summary>
    Reel? Known(FileInfo f) { if (_known.TryGetValue(f.FullName, out var had) && had.Bytes == f.Length && had.When == f.LastWriteTimeUtc) return had.Reel; var r = Head(f.FullName); _known[f.FullName] = (f.Length, f.LastWriteTimeUtc, r); return r; }
    readonly Dictionary<string, (long Bytes, DateTime When, Reel? Reel)> _known = [];
    static Reel? Head(string file) { try { if (new FileInfo(file).Length > Take.Most) return null; var (t, s) = Take.Open(File.ReadAllBytes(file), false); return new(file, t.Kind, t.Title, t.World, t.When, s); } catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn($"{Path.GetFileName(file)} is damaged and left out: {e.Message}"); return null; } }
    static string Free(string folder, DateTime when, string words, string kind)
    {
        Directory.CreateDirectory(folder); string plain = string.Concat(words.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or ',' or '\'')).Trim(), name = $"{when:yyyy-MM-dd HH.mm.ss} {plain[..Math.Min(plain.Length, 60)]}".TrimEnd(), file = Path.Combine(folder, name + kind); for (int i = 2; File.Exists(file); i++) file = Path.Combine(folder, $"{name} {i}{kind}"); return file;
    }
    /// <summary>First under another name, so that no half of one is ever found.</summary>
    static void Put(string file, Action<Stream> write) { string half = file + ".half"; using (var to = File.Create(half)) write(to); File.Move(half, file, true); }

    // ---- photos
    /// <summary>Writes a picture and says so; for the thread that brought its pixels, which are gone afterwards.</summary>
    public Photo Save(byte[] pixels, int w, int h, string words, DateTime when)
    {
        string file = Free(Pictures, when, words, ".jpg"); Put(file, to => { using var many = new BufferedStream(to, 1 << 16); new ImageWriter().WriteJpg(pixels, w, h, ColorComponents4, many, 93); });
        var photo = Of(new(file)) with { Words = words }; var small = Smaller(pixels, w, h, ThumbW, ThumbH); Write(photo, small); _thumbs[file] = Shown(small, ThumbW, ThumbH); Do(() => { _photos = [.. _photos.Where(p => p.File != file).Append(photo).OrderByDescending(p => p.When)]; _changes++; }); return photo;
    }
    const StbImageWriteSharp.ColorComponents ColorComponents4 = StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha;
    string Small(string file) => Path.Combine(_small, Path.GetFileName(file));
    void Write(Photo photo, byte[] small) { try { Directory.CreateDirectory(_small); Put(Small(photo.File), to => new ImageWriter().WriteJpg(small, ThumbW, ThumbH, ColorComponents4, to, 88)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    /// <summary>As large as asked, from the middle, each pixel the mean of those it stands for.</summary>
    static byte[] Smaller(byte[] from, int w, int h, int tw, int th)
    {
        double each = Math.Min(w / (double)tw, h / (double)th), left = (w - tw * each) / 2, top = (h - th * each) / 2; var to = new byte[tw * th * 4];
        for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++)
        {
            int x0 = (int)(left + x * each), x1 = Math.Min(w, Math.Max(x0 + 1, (int)(left + (x + 1) * each))), y0 = (int)(top + y * each), y1 = Math.Min(h, Math.Max(y0 + 1, (int)(top + (y + 1) * each))), r = 0, g = 0, b = 0, n = (x1 - x0) * (y1 - y0);
            for (int v = y0; v < y1; v++) for (int u = x0; u < x1; u++) { int i = (v * w + u) * 4; r += from[i]; g += from[i + 1]; b += from[i + 2]; }
            int o = (y * tw + x) * 4; (to[o], to[o + 1], to[o + 2], to[o + 3]) = ((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
        }
        return to;
    }
    static Sprite Shown(byte[] rgba, int w, int h) { var all = new uint[w * h]; for (int i = 0; i < all.Length; i++) all[i] = BitConverter.ToUInt32(rgba, i * 4) | 0xFF000000; return new(all, w, 0, 0, w, h); }
    static (byte[], int, int) Open(string file) { var p = ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha); return (p.Data, p.Width, p.Height); }
    /// <summary>A photo as large as the album shows it, <see cref="ThumbW"/> by <see cref="ThumbH"/>; null until it has been read, or when it can't be.</summary>
    public Sprite? Thumb(Photo p)
    {
        if (_thumbs.TryGetValue(p.File, out var had)) return had; _thumbs[p.File] = null;
        Do(() =>
        {
            byte[]? small = null; try { if (File.Exists(Small(p.File)) && Open(Small(p.File)) is (var data, ThumbW, ThumbH)) small = data; } catch (Exception) { }
            if (small == null) { var (all, w, h) = Open(p.File); Write(p, small = Smaller(all, w, h, ThumbW, ThumbH)); } _thumbs[p.File] = Shown(small, ThumbW, ThumbH); _changes++;
        });
        return null;
    }
    /// <summary>One photo large, in this size; only the last one asked for is kept.</summary>
    public Sprite? Large(Photo p, int w, int h)
    {
        string key = $"{p.File} {w}"; if (_large is { } l && l.Item1 == key) return l.Item2; if (_asked == key) return null; _asked = key;
        Do(() => { if (_asked != key) return; Sprite? got = null; try { var (all, pw, ph) = Open(p.File); got = Shown(Smaller(all, pw, ph, w, h), w, h); } catch (Exception e) { Sapien.Core.Log.Warn($"{p.File}: {e.Message}"); } _large = new(key, got); _changes++; }); return null;
    }
    public void Delete(Photo p) { _photos = [.. _photos.Where(o => o.File != p.File)]; _changes++; Do(() => { File.Delete(p.File); File.Delete(Small(p.File)); _thumbs.TryRemove(p.File, out _); Look(); }); }

    // ---- replays
    /// <summary>Keeps a take; the oldest go when there are more than <see cref="Reels"/> or more than <see cref="Room"/>.</summary>
    public void Keep(Take t) => Do(() =>
    {
        var all = t.Write(); if (all.Length > Take.Most) throw new InvalidDataException("a replay is too large to be kept"); string file = Free(Replays, t.When, t.Title, Kind); Put(file, to => to.Write(all));
        // a damaged one doesn't count for the list, but its bytes do for the folder: the oldest files go, whatever they are
        long sum = 0; int n = 0; foreach (var f in new DirectoryInfo(Replays).GetFiles("*" + Kind).OrderByDescending(f => f.Name, StringComparer.Ordinal)) if (++n > Reels || (sum += f.Length) > Room) f.Delete(); Look();
    });
    public void Delete(Reel r) { _reels = [.. _reels.Where(o => o.File != r.File)]; _changes++; Do(() => { File.Delete(r.File); Look(); }); }
    /// <summary>Reads one; <paramref name="then"/> hears of it on the album's thread, with null when it is damaged.</summary>
    public void Open(Reel r, Action<Take?> then) => Do(() => { Take? t = null; try { t = Take.Open(File.ReadAllBytes(r.File), true).Take; } catch (Exception e) { Sapien.Core.Log.Warn($"{Path.GetFileName(r.File)}: {e.Message}"); _reels = [.. _reels.Where(o => o.File != r.File)]; _changes++; } then(t); });
}
