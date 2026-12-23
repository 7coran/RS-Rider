using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Rider.Rules;

/// <summary>What one rider's file says about itself.</summary>
/// <param name="Mark">The same for two files with the same rider in them.</param>
/// <param name="Whole">The files of all rides are in it, not only what they came to.</param>
public sealed record Kept(string File, DateTime When, string Name, int Total, double Hours, int Rides, bool Whole, string Why, string Mark);

/// <summary>
/// A rider is never lost. Everything that belongs to one, the save, routes, settings and rides, goes into one file, NAME.rider: that is a backup, and also how somebody
/// takes their rider to another computer. Backups are made by themselves; a damaged or missing file is mended from the newest one that is whole. It has to be asked
/// before anything else reads or writes the save: <see cref="Open"/>.
/// </summary>
public sealed class Keepsafe
{
    public const string Ending = ".rider";
    const int Format = 1, Newest = 6, Days = 14, Weeks = 10, Befores = 3, Afar = 2; const long Most = 2L << 30, Largest = 128L << 20; const string About = "about.json";
    static readonly string[] s_own = ["person.json", "jog.json"], s_lists = ["records.json", "outings.jsonl", "outing.json"];
    /// <summary>Settings of this computer rather than of the person: how the picture is drawn. They stay when a rider comes from elsewhere.</summary>
    static readonly string[] s_here = ["Size", "Whole", "Frames", "EveryPixel", "Share", "FitFor"];
    sealed record Note(int Format, DateTime When, string Name, int Total, double Hours, int Rides, bool Whole, string Why, string Mark, Dictionary<string, string> Sums);

    readonly string _save, _home, _dir; readonly string? _far; readonly Action<string> _log; readonly object _one = new(); Task _writes = Task.CompletedTask;

    /// <param name="save">The rider's save; everything else lies beside it.</param>
    /// <param name="far">A second folder for backups, out of reach of whoever tidies up the first. Null for none.</param>
    public Keepsafe(string save, string? far = null, Action<string>? log = null) => (_save, _home, _dir, _far, _log) = (Path.GetFullPath(save), Path.GetDirectoryName(Path.GetFullPath(save))!, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(save))!, "Backups"), far, log ?? (_ => { }));

    string Coming => Path.Combine(_dir, "coming.next"); string Rides => Path.Combine(_home, "Rides");
    /// <summary>Where a name inside a rider's file lies here, or null for a name that has no business there: these files are passed from hand to hand.</summary>
    string? Place(string name)
    {
        if (name == "rider.save") return _save;
        if (Regex.IsMatch(name, @"^rider\.save\.[a-z]{3,12}\z") && !name.EndsWith(".damaged") && !name.EndsWith(".new")) return _save + name["rider.save".Length..];
        if (s_own.Contains(name)) return Path.Combine(_home, name);
        return name.StartsWith("Rides/") && name["Rides/".Length..] is var ride && (s_lists.Contains(ride) || Regex.IsMatch(ride, @"^\d[A-Za-z0-9 ._-]{0,80}\.(fit|tcx|gpx)\z") || Regex.IsMatch(ride, @"^ride(\.\d{1,20})?\.journal\z")) ? Path.Combine(Rides, ride) : null;
    }
    /// <summary>Everything of the rider that is here now. Without <paramref name="whole"/>, the rides themselves are left out: they never change, and there are many.</summary>
    IEnumerable<(string Name, string Path)> Here(bool whole)
    {
        if (File.Exists(_save)) yield return ("rider.save", _save);
        if (Directory.Exists(_home)) foreach (string f in Directory.GetFiles(_home, Path.GetFileName(_save) + ".*").Order(StringComparer.Ordinal)) if ("rider.save" + f[_save.Length..] is var name && Place(name) != null) yield return (name, f);
        foreach (string own in s_own) if (Path.Combine(_home, own) is var f && File.Exists(f)) yield return (own, f);
        if (Directory.Exists(Rides)) foreach (string f in Directory.GetFiles(Rides).Order(StringComparer.Ordinal)) if ("Rides/" + Path.GetFileName(f) is var name && Place(name) != null && (whole || s_lists.Contains(Path.GetFileName(f)))) yield return (name, f);
    }

    // ---------- making one ----------

    /// <summary>Keeps the rider as they are now, among the backups. What is small is read at once; the rest happens beside the game. Nothing is written when nothing changed.</summary>
    public void Keep(string why = "") { if (Read(false) is { } all) Later(() => Add(_dir, all, false, why)); }
    /// <summary>The same, and once more with all rides in the second folder.</summary>
    public void KeepBoth(string why = "") { if (Read(false) is { } all) Later(() => { Add(_dir, all, false, why); if (_far != null) Add(_far, With(all), true, why); }); }
    /// <summary>Waits until everything is written: before the game ends.</summary>
    public bool Wait(int milliseconds = 20000) { lock (_one) try { return _writes.Wait(milliseconds); } catch (AggregateException) { return true; } }
    void Later(Action does) { lock (_one) _writes = _writes.ContinueWith(_ => { try { does(); } catch (Exception e) when (Disk(e)) { _log("No backup this time: " + e.Message); } }, TaskScheduler.Default); }
    static bool Disk(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException or NewerSave;

    /// <summary>One file with the whole rider, for another computer or a drawer. Throws when it can't be written; what lies in the folder afterwards was read back and is whole.</summary>
    public string Export(string folder)
    {
        var all = Read(true) ?? throw new InvalidDataException("There is no rider to take along yet"); return Pack(all, true, "", name => Free(folder, $"RS Rider {name} {DateTime.Now:yyyy-MM-dd}"));
    }
    static string Free(string folder, string name) { for (int i = 1; ; i++) if (Path.Combine(folder, name + (i > 1 ? $" ({i})" : "") + Ending) is var f && !File.Exists(f)) return f; }

    /// <summary>The files as they are, or null when the save among them is missing or damaged: a backup is always of a whole rider.</summary>
    List<(string Name, byte[] All)>? Read(bool whole)
    {
        var all = new List<(string, byte[])>();
        foreach (var (name, path) in Here(whole))
            try { all.Add((name, Bytes(path))); }
            catch (Exception e) when (Disk(e)) { if (name == "rider.save") { _log("No backup this time: " + e.Message); return null; } _log($"{name} is left out: {e.Message}"); }
        if (all.Count == 0 || all[0].Item1 != "rider.save") return null;
        try { Hero(all[0].Item2); return all; } catch (Exception e) when (Disk(e)) { _log("No backup of a damaged save: " + e.Message); return null; }
    }
    List<(string, byte[])> With(List<(string Name, byte[] All)> small)
    {
        var all = new List<(string, byte[])>(small); foreach (var (name, path) in Here(true)) if (name.StartsWith("Rides/") && !small.Exists(s => s.Name == name)) try { all.Add((name, Bytes(path))); } catch (Exception e) when (Disk(e)) { _log($"{name} is left out: {e.Message}"); }
        return all;
    }
    /// <summary>Also of a file that is being written.</summary>
    static byte[] Bytes(string path) { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var all = new MemoryStream(); f.CopyTo(all); return all.ToArray(); }
    static Hero Hero(byte[] save) => Save.Read(System.Text.Encoding.UTF8.GetString(save));
    static string Sum(byte[] all) => Convert.ToHexString(SHA256.HashData(all));

    static string Pack(List<(string Name, byte[] All)> all, bool whole, string why, Func<string, string> to)
    {
        var hero = Hero(all[0].All); var sums = all.ToDictionary(a => a.Name, a => Sum(a.All)); string name = Plain(hero.Name), path = to(name), fresh = path + ".new";
        var note = new Note(Format, DateTime.UtcNow, name, hero.Total, hero.Seconds / 3600, all.Count(a => a.Name.EndsWith(".fit")), whole, why, Marked(sums), sums);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var f = File.Create(fresh))
            {
                using (var zip = new ZipArchive(f, ZipArchiveMode.Create, true)) foreach (var (n, b) in all.Prepend((About, JsonSerializer.SerializeToUtf8Bytes(note)))) { using var e = zip.CreateEntry(n, CompressionLevel.Optimal).Open(); e.Write(b); }
                f.Flush(true);
            }
            Unpack(fresh); File.Move(fresh, path, true); return path;
        }
        catch { try { File.Delete(fresh); } catch (Exception e) when (Disk(e)) { } throw; }
    }
    static string Plain(string name) => Regex.Replace(name, "[^A-Za-z0-9 _-]", "").Trim() is { Length: > 0 } n ? n : "Rider";
    static string Marked(Dictionary<string, string> sums) => Sum(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", sums.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + s.Value))))[..16];

    void Add(string dir, List<(string Name, byte[] All)> all, bool whole, string why)
    {
        string mark = Marked(all.ToDictionary(a => a.Name, a => Sum(a.All))); if (List(dir).FirstOrDefault() is { } last && last.Mark == mark) return;
        Pack(all, whole, why, name => Free(dir, $"{DateTime.UtcNow:yyyy-MM-dd HHmmss} {name}")); Tidy(dir, dir != _dir);
    }
    /// <summary>The last few, one for each of the last days, one for each of the last weeks, the last ones from before another rider came in, and always the furthest.</summary>
    void Tidy(string dir, bool far)
    {
        var all = List(dir); var stay = new HashSet<Kept>(all.Where(k => k.Why != "before").Take(far ? Afar : Newest)); if (all.MaxBy(k => (k.Total, k.Hours)) is { } best) stay.Add(best);
        if (!far)
        {
            stay.UnionWith(all.Where(k => k.Why == "before").Take(Befores)); var each = all.Where(k => k.Why != "before");
            stay.UnionWith(each.GroupBy(k => k.When.Date).Take(Days).Select(d => d.First())); stay.UnionWith(each.GroupBy(k => (int)(k.When.Date - DateTime.UnixEpoch).TotalDays / 7).Take(Weeks).Select(w => w.First()));
        }
        foreach (var k in all) if (!stay.Contains(k)) try { File.Delete(k.File); } catch (Exception e) when (Disk(e)) { _log($"{Path.GetFileName(k.File)} stays: {e.Message}"); }
    }

    // ---------- looking at them ----------

    /// <summary>The backups on this computer, the newest first.</summary>
    public Kept[] List() => [.. List(_dir).Concat(_far != null ? List(_far) : []).OrderByDescending(k => k.When)];
    /// <summary>Riders' files in folders where a download or a stick would put them.</summary>
    public static Kept[] Around(params string[] folders) => [.. folders.Where(f => f != "").Distinct().SelectMany(List)];
    static Kept[] List(string dir)
    {
        try { return Directory.Exists(dir) ? [.. Directory.GetFiles(dir, "*" + Ending).Where(f => f.EndsWith(Ending)).Select(Quick).OfType<Kept>().OrderByDescending(k => k.When)] : []; } catch (Exception e) when (Disk(e)) { return []; }
    }
    /// <summary>What the file says, without looking whether all of it is whole.</summary>
    static Kept? Quick(string file) { try { using var zip = Zip(file); return Said(file, Told(zip)); } catch (Exception e) when (Disk(e)) { return null; } }
    static Kept Said(string file, Note n) => new(file, n.When, Plain(n.Name), n.Total, n.Hours, n.Rides, n.Whole, n.Why ?? "", n.Mark ?? "");
    static ZipArchive Zip(string file) => new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), ZipArchiveMode.Read);
    static Note Told(ZipArchive zip)
    {
        var n = JsonSerializer.Deserialize<Note>(Bytes(zip.GetEntry(About) ?? throw new InvalidDataException("This is no rider's file"), 16 << 20)); if (n is not { Name: not null, Sums: not null }) throw new InvalidDataException("This is no rider's file");
        return n.Format > Format ? throw new NewerSave() : n;
    }
    static byte[] Bytes(ZipArchiveEntry e, long most)
    {
        // what the file says about its size is not believed
        using var from = e.Open(); var all = new MemoryStream(); var some = new byte[81920]; for (int n; (n = from.Read(some)) > 0;) { if (all.Length + n > most) throw new InvalidDataException("The file is too large"); all.Write(some, 0, n); } return all.ToArray();
    }
    static Dictionary<string, byte[]> Unpack(string file)
    {
        using var zip = Zip(file); var note = Told(zip); var all = new Dictionary<string, byte[]>(); long sum = 0;
        foreach (var (name, want) in note.Sums) { var b = Bytes(zip.GetEntry(name) ?? throw new InvalidDataException($"The file is damaged: {name} is missing"), Largest); if (Sum(b) != want) throw new InvalidDataException($"The file is damaged: {name}"); if ((sum += b.Length) > Most) throw new InvalidDataException("The file is too large"); all[name] = b; }
        if (!all.TryGetValue("rider.save", out var save)) throw new InvalidDataException("There is no rider in this file"); Hero(save); return all;
    }
    /// <summary>Reads all of a rider's file. Throws when it is damaged, no such file, or from a newer game.</summary>
    public static Kept Look(string file) { Unpack(file); return Quick(file) ?? throw new InvalidDataException("This is no rider's file"); }

    // ---------- bringing one in ----------

    /// <summary>This rider takes the place of the one who plays here, at the next start of the game: until then nothing changes. Throws as <see cref="Look"/> does.</summary>
    public Kept Stage(string file) { var k = Look(file); Save.Put(Coming, File.ReadAllBytes(file)); Look(Coming); return k; }
    public void Unstage() => File.Delete(Coming);

    /// <summary>
    /// Before anything reads the save: brings in the rider that was chosen last time, and mends what is damaged or missing. What there is to tell the player, or null.
    /// Throws <see cref="NewerSave"/> when the save is from a newer game.
    /// </summary>
    public string? Open()
    {
        string? told = null; Directory.CreateDirectory(_home); bool other = File.Exists(Coming);
        if (other) told = Bring();
        return Mend(!other) ?? told;
    }
    string? Bring()
    {
        Dictionary<string, byte[]> all; Kept who;
        try { all = Unpack(Coming); who = Quick(Coming)!; } catch (Exception e) when (Disk(e)) { _log("The chosen rider can't be read: " + e.Message); Aside(Coming); return "The other rider couldn't be brought in: their file is damaged. Yours is as it was."; }
        try
        {
            // whoever played here so far is kept with everything, and if they can't be read any more, their files are laid aside
            if (Read(true) is { } mine) { if (Marked(mine.ToDictionary(a => a.Name, a => Sum(a.All))) != who.Mark) { Pack(mine, true, "before", name => Free(_dir, $"{DateTime.UtcNow:yyyy-MM-dd HHmmss} {name}")); Tidy(_dir, false); } }
            else foreach (var (_, path) in Here(true)) Aside(path);
        }
        catch (Exception e) when (Disk(e)) { _log("No room to keep the rider of before: " + e.Message); File.Delete(Coming); return "The other rider couldn't be brought in, because yours couldn't be kept first. Is the disk full?"; }
        // from here on a power cut only means that the next start does it once more: the chosen file goes last
        bool rides = who.Whole; foreach (var (name, path) in Here(rides).ToArray()) if (name is not ("rider.save" or "person.json") && !all.ContainsKey(name)) File.Delete(path);
        for (int i = 1; i <= 3; i++) File.Delete($"{_save}.{i}");
        foreach (var (name, b) in all.OrderBy(a => a.Key == "rider.save")) if (Place(name) is { } to) Save.Put(to, name == "person.json" && File.Exists(to) ? Person(b, to) : b);
        File.Delete(Coming); return $"{who.Name} is here, as they were on {who.When.ToLocalTime():d MMMM, HH:mm}.";
    }
    /// <summary>Somebody's settings, with the picture as it was set on this computer.</summary>
    byte[] Person(byte[] theirs, string mine)
    {
        try
        {
            if (JsonNode.Parse(theirs) is not JsonObject a || JsonNode.Parse(Bytes(mine)) is not JsonObject b || a["Wants"] is not JsonObject to || b["Wants"] is not JsonObject from) return theirs;
            foreach (string s in s_here) { to.Remove(s); if (from[s] is { } v) to[s] = v.DeepClone(); } return JsonSerializer.SerializeToUtf8Bytes(a);
        }
        catch (Exception e) when (Disk(e) || e is InvalidOperationException) { return theirs; }
    }
    /// <summary>Damaged things are never thrown away: somebody may still read something out of them.</summary>
    void Aside(string path)
    {
        if (!File.Exists(path)) return; string dir = Path.Combine(_dir, "Damaged"); Directory.CreateDirectory(dir); File.Move(path, Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff} {Path.GetFileName(path)}"), true);
    }

    /// <param name="same">The rider of last time: what is missing now was there then. Whoever was just brought in never had it.</param>
    string? Mend(bool same)
    {
        string? told = null; var backups = new Lazy<Kept[]>(List); bool there = File.Exists(_save);
        if (!Sound(_save))
        {
            // the last three saves first: they are minutes old
            byte[]? found = null; string when = "";
            for (int i = 1; i <= 3 && found == null; i++) if (Sound($"{_save}.{i}")) (found, when) = (Bytes($"{_save}.{i}"), $"{File.GetLastWriteTime($"{_save}.{i}"):d MMMM, HH:mm}");
            Dictionary<string, byte[]>? all = null;
            for (int i = 0; i < backups.Value.Length && found == null; i++) if (Whole(backups.Value[i]) is { } b) (all, found, when) = (b, b["rider.save"], $"{backups.Value[i].When.ToLocalTime():d MMMM, HH:mm}");
            if (there) Aside(_save);
            if (found == null)
            {
                bool old = there; for (int i = 1; i <= 3; i++) if (File.Exists($"{_save}.{i}")) { old = true; Aside($"{_save}.{i}"); }
                return old ? "Your rider's file is damaged and there is no backup of it. The damaged file was kept: save a report and ask whoever gave you the game." : null;
            }
            // everything is gone: whatever the backup has comes back with the rider
            if (all != null) foreach (var (name, b) in all) if (name != "rider.save" && Place(name) is { } to && !File.Exists(to)) Save.Put(to, b);
            Save.Put(_save, found); told = $"Your rider's file was {(there ? "damaged" : "missing")}. A backup from {when} took its place."; _log(told);
        }
        // the rest: less than a rider, but nobody wants to tell their trainer and their weight again, or lose their best times
        foreach (string name in (string[])["person.json", "jog.json", "rider.save.routes", "rider.save.trip", "Rides/records.json", "Rides/outings.jsonl"])
        {
            string path = Place(name)!; bool here = File.Exists(path); if (here ? Reads(name, Bytes(path)) : !same || name is "jog.json" or "rider.save.trip" || backups.Value.Length == 0) continue;
            byte[]? good = null; foreach (var k in backups.Value) if (Whole(k) is { } b) { if (b.TryGetValue(name, out var was) && Reads(name, was)) { good = was; break; } if (!here) break; }
            if (good == null && !here) continue; if (here) Aside(path); if (good != null) Save.Put(path, good); _log($"{name} was {(here ? "damaged" : "missing")}{(good != null ? " and came back from a backup" : "")}");
        }
        return told;
    }
    Dictionary<string, byte[]>? Whole(Kept k) { try { return Unpack(k.File); } catch (Exception e) when (Disk(e)) { _log($"{Path.GetFileName(k.File)}: {e.Message}"); return null; } }
    /// <summary>A save that can be read. One from a newer game is no damage, and stops everything.</summary>
    bool Sound(string path)
    {
        for (int i = 0; ; i++)
            try { if (!File.Exists(path)) return false; Hero(Bytes(path)); return true; }
            catch (NewerSave) { throw; }
            catch (Exception e) when (e is IOException && e is not InvalidDataException && i < 8) { Thread.Sleep(250); }        // a virus scanner holds it for a moment
            catch (Exception e) when (Disk(e)) { _log($"{Path.GetFileName(path)}: {e.Message}"); return false; }
    }
    /// <summary>Of a list with a ride on each line, one line that can be read is enough: the game leaves out the others.</summary>
    static bool Reads(string name, byte[] all)
    {
        foreach (string line in name.EndsWith("l") ? System.Text.Encoding.UTF8.GetString(all).Split('\n') : [System.Text.Encoding.UTF8.GetString(all)]) try { using var d = JsonDocument.Parse(line); if (d.RootElement.ValueKind == JsonValueKind.Object) return true; } catch (JsonException) { }
        return false;
    }
}
