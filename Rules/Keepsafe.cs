using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Rider.Rules;

/// <summary>What one rider's file says about itself.</summary>
/// <param name="Mark">The same for two files with the same rider in them.</param>
/// <param name="Whole">The files of all rides are in it, not only what they came to.</param>
public sealed record Kept(string File, DateTime When, string Name, int Total, double Hours, int Rides, bool Whole, string Why, string Mark, string Id);

/// <summary>
/// A rider is never lost. Everything that belongs to one, the save, routes, settings and rides, goes into one file, NAME.rider: that is a backup, and also how somebody
/// takes their rider to another computer. Backups are made by themselves; a damaged or missing file is mended from the newest one that is whole. It has to be asked
/// before anything else reads or writes the save: <see cref="Open"/>.
/// </summary>
public sealed class Keepsafe
{
    public const string Ending = ".rider";
    const int Format = 1, Newest = 6, Days = 14, Weeks = 10, Befores = 3, Afar = 2; const long Most = 600L << 20, Largest = 32L << 20; const string About = "about.json";
    static readonly string[] s_own = ["person.json", "jog.json"], s_lists = ["records.json", "outings.jsonl", "outing.json"];
    /// <summary>Settings of this computer rather than of the person: how the picture is drawn. They stay when a rider comes from elsewhere.</summary>
    static readonly string[] s_here = ["Size", "Whole", "Frames", "EveryPixel", "Share", "FitFor"];
    sealed record Note(int Format, DateTime When, string Name, int Total, double Hours, int Rides, bool Whole, string Why, string Mark, Dictionary<string, string> Sums, string? Id = null);

    readonly string _save, _home, _dir; readonly string? _far; readonly Action<string> _log; readonly object _one = new(); Task _writes = Task.CompletedTask;

    /// <param name="save">The rider's save; everything else lies beside it.</param>
    /// <param name="far">A second folder for backups, out of reach of whoever tidies up the first. Null for none.</param>
    public Keepsafe(string save, string? far = null, Action<string>? log = null) => (_save, _home, _dir, _far, _log) = (Path.GetFullPath(save), Path.GetDirectoryName(Path.GetFullPath(save))!, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(save))!, "Backups"), far, log ?? (_ => { }));

    string Coming => Path.Combine(_dir, "coming.next"); string Begun => Path.Combine(_dir, "coming.begun"); string Rides => Path.Combine(_home, "Rides");
    /// <summary>Where a name inside a rider's file lies here, or null for a name that has no business there: these files are passed from hand to hand.</summary>
    string? Place(string name)
    {
        if (name == "rider.save") return _save;
        if (Regex.IsMatch(name, @"^rider\.save\.[a-z]{3,12}\z") && !name.EndsWith(".damaged") && !name.EndsWith(".new")) return _save + name["rider.save".Length..];
        if (s_own.Contains(name)) return Path.Combine(_home, name);
        return name.StartsWith("Rides/") && name["Rides/".Length..] is var ride && (s_lists.Contains(ride) || Regex.IsMatch(ride, @"^\d[A-Za-z0-9 ._-]{0,80}\.(fit|tcx|gpx)\z") || Regex.IsMatch(ride, @"^(ride|foot)(\.\d{1,20})?\.journal\z")) ? Path.Combine(Rides, ride) : null;
    }
    /// <summary>Everything of the rider that is here now. Without <paramref name="whole"/>, the rides themselves are left out: they never change, and there are many.</summary>
    IEnumerable<(string Name, string Path)> Here(bool whole)
    {
        if (File.Exists(_save)) yield return ("rider.save", _save);
        foreach (string f in In(_home, Path.GetFileName(_save) + ".*")) if (f.Length > _save.Length && "rider.save" + f[_save.Length..] is var name && Place(name) != null) yield return (name, f);        // the pattern finds the save itself too
        foreach (string own in s_own) if (Path.Combine(_home, own) is var f && File.Exists(f)) yield return (own, f);
        foreach (string f in In(Rides, "*")) if ("Rides/" + Path.GetFileName(f) is var name && Place(name) != null && (whole || s_lists.Contains(Path.GetFileName(f)))) yield return (name, f);
    }

    /// <summary>A folder that can't be read must not keep the save itself from being kept.</summary>
    string[] In(string dir, string which) { try { return Directory.Exists(dir) ? [.. Directory.GetFiles(dir, which).Order(StringComparer.Ordinal)] : []; } catch (Exception e) when (Disk(e)) { _log($"{dir} is left out: {e.Message}"); return []; } }

    // ---------- making one ----------

    /// <summary>Keeps the rider as they are now, among the backups. What is small is read at once; the rest happens beside the game. Nothing is written when nothing changed.</summary>
    public void Keep(string why = "") { if (Read(false) is { } all) Later(() => Add(_dir, all, false, why)); }
    /// <summary>The same, and once more with all rides in the second folder.</summary>
    public void KeepBoth(string why = "") { if (Read(false) is { } all) { Later(() => Add(_dir, all, false, why)); if (_far != null) Later(() => Add(_far, With(all), true, why)); } }
    /// <summary>Waits until everything is written: before the game ends.</summary>
    public bool Wait(int milliseconds = 20000) { lock (_one) try { return _writes.Wait(milliseconds); } catch (AggregateException) { return true; } }
    void Later(Action does) { lock (_one) _writes = _writes.ContinueWith(_ => { try { does(); } catch (Exception e) { _log($"No backup this time: {(Disk(e) ? e.Message : e)}"); } }, TaskScheduler.Default); }
    static bool Disk(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException or NewerSave;

    /// <summary>One file with the whole rider, for another computer or a drawer. Throws when it can't be written; what lies in the folder afterwards was read back and is whole.</summary>
    public string Export(string folder)
    {
        var all = Read(true) ?? throw new InvalidDataException("There is no rider to take along yet"); return Pack(all, true, "", name => Free(folder, $"RS Rider {name} {DateTime.Now:yyyy-MM-dd}"));
    }
    static string Free(string folder, string name) { for (int i = 1; ; i++) if (Path.Combine(folder, name + (i > 1 ? $" ({i})" : "") + Ending) is var f && !File.Exists(f)) return f; }

    /// <summary>The files as they are, or null when the save among them is missing or damaged: a backup is always of a whole rider.</summary>
    /// <param name="whole">With all rides, and then nothing may be left out because somebody holds it just now: this may be the only copy. What is too large to be of the game doesn't count.</param>
    List<(string Name, byte[] All)>? Read(bool whole)
    {
        var all = new List<(string, byte[])>();
        foreach (var (name, path) in Here(whole))
            try { all.Add((name, whole ? Patient(path) : Bytes(path))); }
            catch (Exception e) when (Disk(e) && (!whole || e is InvalidDataException)) { if (name == "rider.save") { _log("No backup this time: " + e.Message); return null; } _log($"{name} is left out: {e.Message}"); }
        if (all.Count == 0 || all[0].Item1 != "rider.save") return null;
        try { Hero(all[0].Item2); return all; } catch (Exception e) when (Disk(e)) { _log("No backup of a damaged save: " + e.Message); return null; }
    }
    List<(string, byte[])> With(List<(string Name, byte[] All)> small)
    {
        var all = new List<(string, byte[])>(small); foreach (var (name, path) in Here(true)) if (name.StartsWith("Rides/") && !small.Exists(s => s.Name == name)) try { all.Add((name, Bytes(path))); } catch (Exception e) when (Disk(e)) { _log($"{name} is left out: {e.Message}"); }
        return all;
    }
    /// <summary>Also of a file that is being written. One that no backup could be read back with is refused.</summary>
    static byte[] Bytes(string path) { using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (f.Length > Largest) throw new InvalidDataException("The file is too large"); var all = new MemoryStream(); f.CopyTo(all); return all.ToArray(); }
    /// <summary>The same, for longer than a virus scanner holds a file.</summary>
    static byte[] Patient(string path) { for (int i = 0; ; i++) try { return Bytes(path); } catch (Exception e) when (i < 12 && Held(e)) { Thread.Sleep(250); } }
    /// <summary>Somebody else has the file open: nothing is wrong with it.</summary>
    static bool Held(Exception e) => e is IOException && (OperatingSystem.IsWindows() ? (e.HResult & 0xFFFF) is 32 or 33 : e.HResult == 11);
    static Hero Hero(byte[] save) => Save.Read(System.Text.Encoding.UTF8.GetString(save));
    static string Sum(byte[] all) => Convert.ToHexString(SHA256.HashData(all));

    static string Pack(List<(string Name, byte[] All)> all, bool whole, string why, Func<string, string> to)
    {
        var hero = Hero(all[0].All); var sums = all.ToDictionary(a => a.Name, a => Sum(a.All)); string name = Plain(hero.Name), path = to(name), fresh = path + ".new";
        var note = new Note(Format, DateTime.UtcNow, name, hero.Total, hero.Seconds / 3600, all.Count(a => a.Name.EndsWith(".fit")), whole, why, Marked(sums), sums, hero.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            using (var f = File.Create(fresh))
            {
                using (var zip = new ZipArchive(f, ZipArchiveMode.Create, true)) foreach (var (n, b) in all.Prepend((About, JsonSerializer.SerializeToUtf8Bytes(note)))) { using var e = zip.CreateEntry(n, n.EndsWith(".fit") ? CompressionLevel.Fastest : CompressionLevel.Optimal).Open(); e.Write(b); }
                f.Flush(true);
            }
            Unpack(fresh); File.Move(fresh, path, true); return path;
        }
        catch { try { File.Delete(fresh); } catch (Exception e) when (Disk(e)) { } throw; }
    }
    static string Plain(string name) => Regex.Replace(name, "[^A-Za-z0-9 _-]", "").Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 40)].Trim() : "Rider";
    static string Marked(IEnumerable<(string Name, byte[] All)> all) => Marked(all.ToDictionary(a => a.Name, a => Sum(a.All)));
    static string Marked(Dictionary<string, string> sums) => Sum(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", sums.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + s.Value))))[..16];

    void Add(string dir, List<(string Name, byte[] All)> all, bool whole, string why)
    {
        string mark = Marked(all); if (List(dir).FirstOrDefault() is { } last && last.Mark == mark) return;
        Pack(all, whole, why, name => Free(dir, $"{DateTime.UtcNow:yyyy-MM-dd HHmmss} {name}")); Tidy(dir, dir != _dir, Hero(all[0].All).Id);
    }
    /// <summary>The last few, one for each of the last days, one for each of the last weeks, the last ones from before another rider came in, and always the furthest. Other riders' files are nobody's business here: they were tidied while those played.</summary>
    void Tidy(string dir, bool far, string id)
    {
        var all = List(dir).Where(k => k.Id == id).ToArray(); var stay = new HashSet<Kept>(all.Where(k => k.Why != "before").Take(far ? Afar : Newest)); if (all.OrderByDescending(k => (k.Total, k.Hours)).FirstOrDefault(k => Whole(k) != null) is { } best) stay.Add(best);
        if (!far)
        {
            stay.UnionWith(all.Where(k => k.Why == "before").Take(Befores)); var each = all.Where(k => k.Why != "before");
            stay.UnionWith(each.GroupBy(k => k.When.Date).Take(Days).Select(d => d.First())); stay.UnionWith(each.GroupBy(k => (int)(k.When.Date - DateTime.UnixEpoch).TotalDays / 7).Take(Weeks).Select(w => w.First()));
        }
        // what a crash left half written
        foreach (string f in Directory.GetFiles(dir, "*.new")) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1)) try { File.Delete(f); } catch (Exception e) when (Disk(e)) { }
        foreach (var k in all) if (!stay.Contains(k)) try { File.Delete(k.File); } catch (Exception e) when (Disk(e)) { _log($"{Path.GetFileName(k.File)} stays: {e.Message}"); }
    }

    // ---------- looking at them ----------

    /// <summary>The backups on this computer, the newest first.</summary>
    public Kept[] List() => Sorted(List(_dir).Concat(_far != null ? List(_far) : []));
    /// <summary>The newest first. One from the future was made while the clock was wrong, and is nobody's newest.</summary>
    static Kept[] Sorted(IEnumerable<Kept> all) { var most = DateTime.UtcNow.AddDays(1); return [.. all.OrderBy(k => k.When > most).ThenByDescending(k => k.When)]; }
    /// <summary>Riders' files in folders where a download or a stick would put them.</summary>
    public static Kept[] Around(params string[] folders) => [.. folders.Where(f => f != "").Distinct().SelectMany(List)];
    static Kept[] List(string dir)
    {
        try { return Directory.Exists(dir) ? Sorted(Directory.GetFiles(dir, "*" + Ending).Where(f => f.EndsWith(Ending)).Select(Quick).OfType<Kept>()) : []; } catch (Exception e) when (Disk(e)) { return []; }
    }
    /// <summary>What the file says, without looking whether all of it is whole.</summary>
    static Kept? Quick(string file) { try { using var zip = Zip(file); return Said(file, Told(zip)); } catch (Exception e) when (Disk(e)) { return null; } }
    static Kept Said(string file, Note n) => new(file, n.When, Plain(n.Name), n.Total, n.Hours, n.Rides, n.Whole, n.Why ?? "", n.Mark ?? "", n.Id ?? "");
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
        if (!all.TryGetValue("rider.save", out var save)) throw new InvalidDataException("There is no rider in this file"); Hero(save); foreach (string own in s_own) if (all.TryGetValue(own, out var b) && !Reads(own, b)) all.Remove(own); return all;        // settings that say nothing cost nobody their rider
    }
    /// <summary>Reads all of a rider's file. Throws when it is damaged, no such file, or from a newer game.</summary>
    public static Kept Look(string file) { Unpack(file); return Quick(file) ?? throw new InvalidDataException("This is no rider's file"); }

    // ---------- bringing one in ----------

    /// <summary>This rider takes the place of the one who plays here, at the next start of the game: until then nothing changes. Throws as <see cref="Look"/> does.</summary>
    public Kept Stage(string file) { var k = Look(file); Save.Put(Coming, File.ReadAllBytes(file)); Look(Coming); return k; }
    /// <summary>A file that was double-clicked. It is staged when it holds somebody else, or this rider further on than here; opened once more, it takes nobody back. What there is to say when it isn't, or null.</summary>
    public string? Offer(string file)
    {
        try { var k = Look(file); Hero? here = null; try { here = Hero(Patient(_save)); } catch (Exception e) when (Disk(e)) { } if (here != null && Same(k, here) && k.Hours * 3600 <= here.Seconds + 1) return $"{k.Name} is here already, and further than in that file. Nothing was changed."; Stage(file); return null; }
        catch (NewerSave) { return "The rider in that file was played with a newer version of the game. Please update this one, then open the file again."; }
        catch (Exception e) when (Disk(e)) { _log("The rider's file wasn't taken: " + e.Message); return "That file can't be read or is damaged. Nothing was changed."; }
    }
    /// <summary>Saves from before riders had an id are told apart by their names.</summary>
    static bool Same(Kept a, Hero b) => a.Id != "" && b.Id != "" ? a.Id == b.Id : a.Name == Plain(b.Name);
    public void Unstage() { if (File.Exists(Coming)) File.Delete(Coming); }

    /// <summary>
    /// Before anything reads the save: brings in the rider that was chosen last time, and mends what is damaged or missing. What there is to tell the player, or null.
    /// Throws <see cref="NewerSave"/> when the save is from a newer game.
    /// </summary>
    public string? Open()
    {
        string? told = null; bool came = false; Directory.CreateDirectory(_home);
        try
        {
            if (File.Exists(Begun)) (told, came) = Bring(Begun);
            // whoever played here so far is mended first, or they couldn't be kept
            if (File.Exists(Coming)) { Mend(!came); (told, came) = Bring(Coming); }
            return Mend(!came) ?? told;
        }
        catch (Exception e) when (Disk(e) && e is not NewerSave) { _log("The rider's folder can't be mended: " + e); return "Something is wrong with your rider's folder: " + e.Message; }
    }
    /// <param name="from">The chosen file, or the same once the rider of before has been kept: after a power cut the rest is done once more, and what lies here then is a mixture that nobody wants to keep.</param>
    (string Told, bool Came) Bring(string from)
    {
        Dictionary<string, byte[]> all; Kept who; List<(string Name, byte[] All)>? mine = null; Hero? here = null;
        try { all = Unpack(from); who = Quick(from)!; } catch (Exception e) when (Disk(e)) { _log("The chosen rider can't be read: " + e.Message); Aside(from); return ("The other rider couldn't be brought in: their file is damaged. Yours is as it was.", false); }
        if (from == Coming)
            try
            {
                // whoever played here so far is kept with everything, and what can't be read any more is laid aside
                mine = Read(true); if (mine != null) here = Hero(mine[0].All); if (mine != null && Marked(mine) != Marked(all.Select(a => (a.Key, a.Value)))) { Pack(mine, true, "before", name => Free(_dir, $"{DateTime.UtcNow:yyyy-MM-dd HHmmss} {name}")); Tidy(_dir, false, here!.Id); }
                foreach (var (name, path) in Here(true).ToArray()) if (mine?.Exists(m => m.Name == name) != true) Aside(path);
                File.Move(Coming, Begun, true);
            }
            catch (Exception e) when (Disk(e)) { _log("No room to keep the rider of before: " + e.Message); File.Delete(Coming); return ("The other rider couldn't be brought in, because yours couldn't be kept first. Is the disk full?", false); }
        // one rider's rides were all ridden, whichever day comes back. Somebody else brings their own, from their last whole file when this one has none
        here ??= Sound(_save) ? Hero(Bytes(_save)) : null; bool same = here != null && Same(who, here);
        if (!same && !who.Whole && List().FirstOrDefault(k => k.Whole && k.Id != "" && k.Id == who.Id) is { } full && Whole(full) is { } more) foreach (var (name, b) in more) if (name.StartsWith("Rides/")) all.TryAdd(name, b);
        try { Lay(all, !same); }
        catch (Exception e) when (Disk(e))
        {
            // back to the rider of before; without one at hand the next start tries again, and keeps what is played until then
            _log("The other rider can't be laid down: " + e.Message); if (mine != null) Lay(mine.ToDictionary(m => m.Name, m => m.All), true); if (mine != null || File.Exists(Coming)) File.Delete(Begun); else File.Move(Begun, Coming);
            return ("The other rider couldn't be brought in: " + e.Message, false);
        }
        for (int i = 1; i <= 3; i++) File.Delete($"{_save}.{i}");
        File.Delete(Begun); return ($"{who.Name} is here, as they were on {who.When.ToLocalTime():d MMMM, HH:mm}.", true);
    }
    /// <summary>These files instead of those that are here, the save last. New ones come before old ones go, so that a full disk is noticed in time.</summary>
    void Lay(Dictionary<string, byte[]> all, bool rides)
    {
        foreach (var (name, b) in all) if (name != "rider.save" && Place(name) is { } to) Save.Put(to, name == "person.json" && File.Exists(to) ? Person(b, to) : b);
        foreach (var (name, path) in Here(rides).ToArray()) if (name is not ("rider.save" or "person.json") && !all.ContainsKey(name)) File.Delete(path);
        Save.Put(_save, all["rider.save"]);
    }
    /// <summary>Somebody's settings, with the picture as it was set on this computer.</summary>
    byte[] Person(byte[] theirs, string mine)
    {
        try
        {
            if (JsonNode.Parse(theirs) is not JsonObject a || JsonNode.Parse(Bytes(mine)) is not JsonObject b || a["Wants"] is not JsonObject to || b["Wants"] is not JsonObject from) return theirs;
            foreach (string s in s_here) if (from[s] is { } v) to[s] = v.DeepClone(); else to.Remove(s); return JsonSerializer.SerializeToUtf8Bytes(a);
        }
        catch (Exception e) when (Disk(e) || e is InvalidOperationException or ArgumentException) { return theirs; }
    }
    /// <summary>Damaged things are never thrown away: somebody may still read something out of them.</summary>
    void Aside(string path)
    {
        if (!File.Exists(path)) return; string dir = Path.Combine(_dir, "Damaged"), now = $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}";
        try { Directory.CreateDirectory(dir); File.Move(path, Path.Combine(dir, $"{now} {Path.GetFileName(path)}"), true); } catch (Exception e) when (Disk(e)) { File.Move(path, $"{path}.{now}.damaged", true); }
    }

    /// <param name="same">The rider of last time: what is missing now was there then. Whoever was just brought in never had it.</param>
    string? Mend(bool same)
    {
        string? told = null; var backups = new Lazy<Kept[]>(List); bool there = File.Exists(_save);
        if (!Sound(_save))
        {
            // the last three saves are minutes old, but the backup of the last evening may be newer still
            byte[]? found = null; DateTime at = default; Dictionary<string, byte[]>? all = null;
            for (int i = 1; i <= 3 && found == null; i++) if (Sound($"{_save}.{i}")) (found, at) = (Bytes($"{_save}.{i}"), File.GetLastWriteTimeUtc($"{_save}.{i}"));
            foreach (var k in backups.Value) if (found == null || k.When > at && k.Why != "before" && Same(k, Hero(found))) if (Whole(k, true) is { } b && (found == null || Hero(b["rider.save"]).Seconds >= Hero(found).Seconds)) { (all, found, at) = (b, b["rider.save"], k.When); break; }
            if (there) Aside(_save);
            if (found == null)
            {
                bool old = there; for (int i = 1; i <= 3; i++) if (File.Exists($"{_save}.{i}")) { old = true; Aside($"{_save}.{i}"); }
                return old ? "Your rider's file is damaged and there is no backup of it. The damaged file was kept: save a report and ask whoever gave you the game." : null;
            }
            // everything is gone: whatever the backup has comes back with the rider
            if (all != null) foreach (var (name, b) in all) if (name != "rider.save" && Place(name) is { } to && !File.Exists(to)) Save.Put(to, b);
            Save.Put(_save, found); told = $"Your rider's file was {(there ? "damaged" : "missing")}. A backup from {at.ToLocalTime():d MMMM, HH:mm} took its place."; _log(told);
        }
        var who = new Lazy<Hero?>(() => File.Exists(_save) ? Hero(Bytes(_save)) : null); var own = new Lazy<Kept[]>(() => who.Value is { } h ? [.. backups.Value.Where(k => Same(k, h))] : []);
        // the rest: less than a rider, but nobody wants to tell their trainer and their weight again, or lose their best times
        foreach (string name in (string[])["person.json", "jog.json", "rider.save.routes", "rider.save.trip", "Rides/records.json", "Rides/outings.jsonl"])
        {
            try
            {
                string path = Place(name)!; bool here = File.Exists(path); if (here ? Reads(name, Bytes(path)) : !same || name is "jog.json" or "rider.save.trip" || own.Value.Length == 0) continue;
                byte[]? good = null; foreach (var k in own.Value) if (Whole(k) is { } b) { if (b.TryGetValue(name, out var was) && Reads(name, was)) { good = was; break; } if (!here) break; }
                if (good == null && !here) continue; if (here) Aside(path); if (good != null) Save.Put(path, good); _log($"{name} was {(here ? "damaged" : "missing")}{(good != null ? " and came back from a backup" : "")}");
            }
            catch (Exception e) when (Disk(e)) { _log($"{name} stays as it is: {e.Message}"); }
        }
        return told;
    }
    /// <param name="stop">A rider from a newer game stops everything, rather than being passed over for an older one.</param>
    Dictionary<string, byte[]>? Whole(Kept k, bool stop = false) { try { return Unpack(k.File); } catch (Exception e) when (Disk(e) && !(stop && e is NewerSave)) { _log($"{Path.GetFileName(k.File)}: {e.Message}"); return null; } }
    /// <summary>A save that can be read. One from a newer game is no damage, and stops everything.</summary>
    bool Sound(string path)
    {
        for (int i = 0; ; i++)
            try { if (!File.Exists(path)) return false; Hero(Bytes(path)); return true; }
            catch (NewerSave) { throw; }
            catch (Exception e) when (Held(e)) { if (i < 40) Thread.Sleep(250); else throw new IOException("another program holds your rider's file. Close it, then start the game again. Nothing was changed.", e); }
            catch (Exception e) when (Disk(e)) { _log($"{Path.GetFileName(path)}: {e.Message}"); return false; }
    }
    /// <summary>Of a list with a ride on each line, one line that can be read is enough: the game leaves out the others.</summary>
    static bool Reads(string name, byte[] all)
    {
        foreach (string line in name.EndsWith("l") ? System.Text.Encoding.UTF8.GetString(all).Split('\n') : [System.Text.Encoding.UTF8.GetString(all)]) try { using var d = JsonDocument.Parse(line); if (d.RootElement.ValueKind == JsonValueKind.Object) return true; } catch (JsonException) { }
        return false;
    }
}
