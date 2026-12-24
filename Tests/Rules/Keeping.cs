using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rider.Rules;
namespace Rider.Tests;

/// <summary>A rider is never lost: damaged files, crashes at every step, riders from elsewhere, hostile files, a year of backups and a disk that refuses. `keeping` runs this alone.</summary>
static class Keeping
{
    static Action<bool, string> Is = null!; static string s_old = "";
    // each part has a folder and dice of its own: they run side by side
    [ThreadStatic] static string s_root; [ThreadStatic] static int s_dirs; [ThreadStatic] static Random s_dice;

    public static void Run(Action<bool, string> check, string old)
    {
        var clock = Stopwatch.StartNew(); string name = $"rider-keeping-{Environment.ProcessId}", root = Path.Combine(Path.GetTempPath(), name), quick = Directory.Exists("/dev/shm") ? Path.Combine("/dev/shm", name) : root;        // a year of backups needs no real disk
        var one = new object(); (Is, s_old) = ((good, what) => { if (!good) lock (one) check(false, what); }, old);
        try { Parallel.ForEach(Partitioner.Create(new Action[] { Hostile, Thins, Killed, Mixed, Damage, Torn, Moves, Trouble, Others, Reads, Gone, Newer }, EnumerablePartitionerOptions.NoBuffering), part => { (s_root, s_dirs, s_dice) = (Path.Combine(part == Thins ? quick : root, part.Method.Name), 0, new(11)); Directory.CreateDirectory(s_root); try { part(); } catch (Exception e) { Is(false, $"{part.Method.Name}: {e}"); } }); }
        finally { foreach (string dir in new[] { root, quick }) if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        Console.WriteLine($"Riders kept in {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // ---------- somebody to lose ----------

    static string New() { string dir = Path.Combine(s_root, $"{++s_dirs}", "home"); Directory.CreateDirectory(dir); return dir; }
    static string At(string dir) => Path.Combine(dir, "rider.save");
    static string Far(string dir) => Path.Combine(Path.GetDirectoryName(dir)!, "far");
    static Keepsafe Safe(string dir) => new(At(dir), Far(dir));
    static Hero Somebody(string name, double seconds, int level = 20) { var h = Checks.Equal(level, 2, Style.Melee); (h.Name, h.Id) = (name, name.ToLowerInvariant()); h.Seconds = seconds; h.Marks.Add("met_cook"); h.Counts["caskets"] = level; h.Sweep(); return h; }
    /// <summary>All that lies beside a save, each file different for each person.</summary>
    static void Beside(string dir, string name, int rides, int size = 2)
    {
        Directory.CreateDirectory(Path.Combine(dir, "Rides")); void Put(string file, string text) => File.WriteAllText(Path.Combine(dir, file), text);
        Put("person.json", JsonSerializer.Serialize(new { Kilograms = 60 + name.Length, Bike = name, Wants = new { Size = size, Whole = size == 2, Frames = 30 * size, Level = name } })); Put("jog.json", $"{{\"Who\":\"{name}\"}}");
        Put("rider.save.routes", $"{{\"Bests\":{{\"{name}\":1}}}}"); Put("rider.save.trip", $"{{\"Trip\":\"{name}\"}}"); Put("Rides/records.json", $"{{\"Rides\":[],\"Of\":\"{name}\"}}"); Put("Rides/outings.jsonl", string.Concat(Enumerable.Range(0, rides).Select(i => $"{{\"Start\":{i},\"Of\":\"{name}\"}}\n")));
        for (int i = 0; i < rides; i++) { var b = new byte[3000]; new Random(name.Sum(c => c) * 100 + i).NextBytes(b); File.WriteAllBytes(Path.Combine(dir, "Rides", $"2026-{i % 12 + 1:00}-{i % 28 + 1:00} 180{i % 10} {name}.fit"), b); }
    }
    static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
    /// <summary>Everything of the rider in a folder, without backups and without what is only half written.</summary>
    static SortedDictionary<string, string> Files(string dir, bool all = false) => new(Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => (Name: Path.GetRelativePath(dir, f).Replace('\\', '/'), f)).Where(f => all || !f.Name.StartsWith("Backups") && !f.Name.EndsWith(".new") && !f.Name.EndsWith(".1") && !f.Name.EndsWith(".2") && !f.Name.EndsWith(".3")).ToDictionary(f => f.Name, f => Sum(File.ReadAllBytes(f.f))), StringComparer.Ordinal);
    static bool Same(SortedDictionary<string, string> a, SortedDictionary<string, string> b, params string[] but) => a.Where(x => !but.Contains(x.Key)).SequenceEqual(b.Where(x => !but.Contains(x.Key)));
    static string Differ(SortedDictionary<string, string> a, SortedDictionary<string, string> b) => string.Join(", ", a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)));
    static string Sum(byte[] all) => Convert.ToHexString(SHA256.HashData(all));
    static void Copy(string from, string to) { foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string t = Path.Combine(to, Path.GetRelativePath(from, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t, true); } }
    /// <summary>The same home and second folder once more, to be broken.</summary>
    static string Again(string dir) { string to = New(); Copy(Path.GetDirectoryName(dir)!, Path.GetDirectoryName(to)!); return to; }
    static bool Lies(string dir, byte[] what) => Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Any(f => new FileInfo(f).Length == what.Length && File.ReadAllBytes(f).AsSpan().SequenceEqual(what));
    static string? Loaded(string dir) { try { return Save.Load(At(dir)) is { } h ? Save.Text(h) : null; } catch (Exception e) { return e.GetType().Name; } }
    static string? Opened(string dir, string what) { try { return Safe(dir).Open(); } catch (Exception e) { Is(false, $"{what}: Open throws {e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n')[0]}"); return null; } }
    static void Kept(string dir, string why = "") { var s = Safe(dir); s.KeepBoth(why); Is(s.Wait(), "a backup takes for ever"); }
    static void Older(string file, double hours) => File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-hours));

    /// <summary>What a disk, a power cut or a hand can do to a file. Null for one that is gone.</summary>
    static IEnumerable<(string What, byte[]? Left)> Ways(byte[] was, int cuts, int flips)
    {
        yield return ("gone", null); yield return ("empty", []); yield return ("all zeros", new byte[was.Length]); yield return ("something else", B("<html>")); yield return ("twice", [.. was, .. was]); yield return ("one byte more", [.. was, 0]); yield return ("one byte short", was[..^1]);
        for (int i = 0; i < cuts; i++)
        {
            int n = i < 12 && cuts > 12 ? i + 1 : s_dice.Next(1, was.Length); yield return ($"cut after {n}", was[..n]);
            var z = (byte[])was.Clone(); Array.Clear(z, n, z.Length - n); yield return ($"zeros from {n}", z);
        }
        for (int i = 0; i < flips; i++) { var f = (byte[])was.Clone(); for (int k = s_dice.Next(1, 5); k > 0; k--) f[s_dice.Next(f.Length)] ^= (byte)(1 << s_dice.Next(8)); if (!f.AsSpan().SequenceEqual(was)) yield return ("bits turned", f); }
    }
    static void Leave(string file, byte[]? what) { if (what == null) File.Delete(file); else File.WriteAllBytes(file, what); }

    // ---------- damage ----------

    /// <summary>The save alone: whatever is done to it, it is never read as somebody else.</summary>
    static void Reads()
    {
        foreach (string text in new[] { s_old, Save.Text(Somebody("Reader", 100, 60)) })
            foreach (var (what, left) in Ways(B(text), 300, 1500)) if (left != null)
                try { var h = Save.Read(Encoding.UTF8.GetString(left)); Is(false, $"{what}: read as {h.Name}"); } catch (Exception e) when (e is InvalidDataException or JsonException) { } catch (Exception e) { Is(false, $"{what}: {e.GetType().Name}"); }
    }

    /// <summary>Two riders on one computer, back and forth by whole files and by small ones: nobody gets the other's rides, nobody loses their own.</summary>
    static void Mixed()
    {
        string a = New(), b = New(), dir = Path.GetDirectoryName(a)!; Save.Write(At(a), Somebody("Ann", 9000)); Beside(a, "Ann", 4); Save.Write(At(b), Somebody("Bob", 5000)); Beside(b, "Bob", 3); string bob = Safe(b).Export(dir);
        var safe = Safe(a); safe.Open(); safe.Keep(); safe.Wait(); string small = safe.List().First(k => !k.Whole).File; string[] Fits() => [.. Directory.GetFiles(Path.Combine(a, "Rides"), "*.fit").Select(f => Path.GetFileName(f)!).Order()]; var anns = Fits();
        for (int turn = 0; turn < 5; turn++)
        {
            Is(safe.Offer(bob) == null && safe.Open() != null && Save.Load(At(a))!.Name == "Bob", "Bob doesn't come in"); Is(Fits().Length == 3 && Fits().All(f => f.Contains("Bob")), $"Bob rides with {string.Join(", ", Fits())}");
            safe.KeepBoth(); safe.Wait(); Is(safe.Offer(bob)?.Contains("already") == true, "Bob comes in twice"); Is(safe.Open() == null, "something came in unasked");
            safe.Stage(small); safe.Open(); Is(Save.Load(At(a))!.Name == "Ann" && Fits().SequenceEqual(anns), $"turn {turn}: Ann came back with {string.Join(", ", Fits())}"); safe.KeepBoth(); safe.Wait();
        }
        // an earlier day of the same rider, from a file with all rides of then: what was ridden since was ridden
        string early = safe.Export(dir); File.WriteAllBytes(Path.Combine(a, "Rides", "2027-01-01 10.00 RS Rider.fit"), [1, 2, 3]); Save.Write(At(a), Somebody("Ann", 12000)); Is(safe.Offer(early) != null, "an older day comes in by a double click"); safe.Stage(early); safe.Open(); Is(Fits().Length == anns.Length + 1 && Save.Load(At(a))!.Seconds == 9000, "a ride went with an earlier day");
        // somebody holds one of the rides: then nobody is taken along without it, and nobody replaced
        string one = Path.Combine(a, "Rides", anns[0]); using (new FileStream(one, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            bool threw = false; try { safe.Export(dir); } catch (IOException) { threw = true; } Is(threw, "a rider is taken along without one ride"); safe.Stage(bob); Is(safe.Open()?.Contains("couldn't") == true && Save.Load(At(a))!.Name == "Ann", "Ann was replaced while a ride of hers couldn't be kept");
        }
        // a held save is no damaged one
        using (new FileStream(At(a), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Is(safe.Open()?.Contains("another program") == true, "a held save is taken for a damaged one"); Is(Save.Load(At(a))!.Seconds == 9000, "a held save was replaced");
    }

    static void Damage()
    {
        string dir = New(), save = At(dir); var was = Enumerable.Range(0, 5).Select(i => Somebody("Ann", 1000 + i * 60, 20 + i)).ToArray(); var says = was.Select(Save.Text).ToArray(); Beside(dir, "Ann", 3);
        for (int i = 0; i < 4; i++) Save.Write(save, was[i]);
        Kept(dir); string early = Again(dir); Save.Write(save, was[4]); string between = Again(dir); Kept(dir); byte[] now = File.ReadAllBytes(save);
        void Broken(string from, string what, byte[]? left, string want, Action<string>? also = null)
        {
            string d = Again(from); foreach (string f in Directory.GetFiles(d, "rider.save*")) File.SetLastWriteTimeUtc(f, File.GetLastWriteTimeUtc(Path.Combine(from, Path.GetFileName(f)))); also?.Invoke(d); Leave(At(d), left); string? told = Opened(d, what);
            Is(Loaded(d) == want && File.ReadAllText(At(d)) == want, $"{what}: {(Array.IndexOf(says, Loaded(d)) is >= 0 and var n ? $"save {n} instead of {Array.IndexOf(says, want)}" : "no rider")} comes back"); Is(told != null, what + ": nobody is told"); if (left != null) Is(Lies(d, left), what + ": the damaged file is gone"); Is(!Lies(d, now) || want == says[4], what + ": a whole one was passed over");
            Is(Opened(d, what) == null && Loaded(d) == want, what + ": not mended for good"); Directory.Delete(Path.GetDirectoryName(d)!, true);
        }
        // the backup was made after the last save: not a minute is lost
        foreach (var (what, left) in Ways(now, 24, 40)) Broken(dir, "save " + what, left, says[4]);
        // it was made before that: the save before this one is newer
        foreach (var (what, left) in Ways(now, 6, 6)) Broken(between, $"save {what}, older backup", left, says[3]);
        Broken(between, "save cut, and the files lost their dates", now[..70], says[4], d => { File.WriteAllText(At(d) + ".1", says[4]); for (int i = 1; i <= 3; i++) Older($"{At(d)}.{i}", 9e4); });
        foreach (var (what, left) in Ways(now, 3, 3)) for (int n = 1; n <= 3; n++) Broken(between, $"save and the last {n} {what}", left, says[n == 3 ? 3 : 3 - n], d => { for (int i = 1; i <= n; i++) Leave($"{At(d)}.{i}", left); if (n < 3) Directory.Delete(Path.Combine(d, "Backups"), true); if (n < 3) Directory.Delete(Far(d), true); });
        // backups damaged as well: the next one that is whole, wherever it lies
        void Spoil(string f) { var b = File.ReadAllBytes(f); switch (s_dice.Next(4)) { case 0: b = b[..(b.Length / 2)]; break; case 1: Array.Clear(b); break; case 2: b = []; break; default: for (int i = 60; i < b.Length; i += 97) b[i] ^= 4; break; } File.WriteAllBytes(f, b); }
        string[] Near(string d) => [.. Directory.GetFiles(Path.Combine(d, "Backups"), "*.rider").Order(StringComparer.Ordinal)]; string[] Afar(string d) => [.. Directory.GetFiles(Far(d), "*.rider").Order(StringComparer.Ordinal)];
        foreach (var (what, left) in Ways(now, 4, 4))
        {
            void Three(string d) { for (int i = 1; i <= 3; i++) Leave($"{At(d)}.{i}", left); }
            Broken(dir, $"all four and the near backups {what}", left, says[4], d => { Three(d); foreach (string f in Near(d)) Spoil(f); });
            Broken(dir, $"all four and the newest of both {what}", left, says[3], d => { Three(d); Spoil(Newest(Near(d))); Spoil(Newest(Afar(d))); });
        }
        string Newest(string[] all) => all.MaxBy(f => Keepsafe.Look(f).When)!;
        // nothing whole anywhere: told so, everything laid aside, and the game begins anew
        string none = Again(dir); Leave(At(none), now[..50]); for (int i = 1; i <= 3; i++) Leave($"{At(none)}.{i}", now[..(50 + i)]); foreach (string f in Near(none).Concat(Afar(none))) Spoil(f);
        Is(Opened(none, "nothing whole")?.Contains("no backup") == true && Loaded(none) == null, "nothing whole: the game doesn't begin"); for (int i = 0; i <= 3; i++) Is(Lies(none, now[..(50 + i)]), "nothing whole: a damaged file is gone");
        // a save of the first version, before there were backups
        string old = New(); File.WriteAllText(At(old), s_old); Is(Opened(old, "an old save") == null && File.ReadAllText(At(old)) == s_old, "an old save is changed"); Kept(old); File.WriteAllText(At(old), s_old[..200]); Opened(old, "an old save"); Is(File.ReadAllText(At(old)) == s_old, "an old save doesn't come back");
        // somebody quite new
        string fresh = New(); Is(Opened(fresh, "nobody") == null && Loaded(fresh) == null && Files(fresh, true).Count == 0, "a new rider finds something");
    }

    /// <summary>The whole folder is gone, and the second one has everything.</summary>
    static void Gone()
    {
        string dir = New(); Beside(dir, "Gone", 5); Save.Write(At(dir), Somebody("Gone", 500)); Kept(dir); var was = Files(dir); Is(was.Count == 12, "not everything is there to lose");
        Directory.Delete(dir, true); Opened(dir, "everything gone"); Is(Same(was, Files(dir)), "from the far copy doesn't come back: " + Differ(was, Files(dir)));
        Directory.Delete(dir, true); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "person.json"), "{\"New\":1}"); Opened(dir, "all but settings gone"); Is(Same(was, Files(dir), "person.json"), "beside new settings doesn't come back: " + Differ(was, Files(dir)));
    }

    /// <summary>What lies beside the save.</summary>
    static void Others()
    {
        string dir = New(); Beside(dir, "Ann", 2); Save.Write(At(dir), Somebody("Ann", 500)); Kept(dir); var was = Files(dir);
        foreach (string f in new[] { "person.json", "jog.json", "rider.save.routes", "rider.save.trip", "Rides/records.json", "Rides/outings.jsonl" }) foreach (byte[] left in new byte[][] { [], new byte[40], B("{\"a\":"), B("null"), B("[1]"), [0xff, 0xfe, 0xfd] })
            { string d = Again(dir); File.WriteAllBytes(Path.Combine(d, f), left); Opened(d, f); Is(Same(was, Files(d)), $"damaged {f} doesn't come back"); Is(left.Length == 0 || Lies(d, left), $"damaged {f} is thrown away"); }
        foreach (string f in new[] { "person.json", "rider.save.routes", "Rides/records.json", "Rides/outings.jsonl" }) { string d = Again(dir); File.Delete(Path.Combine(d, f)); Opened(d, f); Is(Same(was, Files(d)), $"missing {f} doesn't come back"); }
    }

    // ---------- crashes ----------

    /// <summary>A power cut at each step, by hand, in the order of the code: every file that is being written is there not at all, empty, half, as zeros, and whole.</summary>
    static void Torn()
    {
        var was = Enumerable.Range(0, 5).Select(i => Save.Text(Somebody("Torn", 1000 + i * 60, 20 + i))).ToArray(); var steps = new (string File, string? What)[] { (".new", was[4]), (".3", was[1]), (".2", was[2]), (".1", was[3]) };
        string dir = New(), save = At(dir); File.WriteAllText(save, was[3]); for (int i = 1; i <= 3; i++) File.WriteAllText($"{save}.{i}", was[3 - i]);
        foreach (var (file, what) in steps)
        {
            var whole = B(what!); foreach (byte[] left in new[] { [], whole[..(whole.Length / 2)], new byte[whole.Length], whole })
            {
                string d = Again(dir); File.WriteAllBytes(At(d) + file, left); Is(Opened(d, "Write") == null && Loaded(d) == was[3], $"Write cut at {file}: another rider"); Kept(d); Is(Safe(d).List() is [{ } k, ..] && Keepsafe.Look(k.File).Name == "Torn", "no backup after a cut");
                // and the save itself is hit as well
                File.WriteAllBytes(At(d), whole[..20]); Directory.Delete(Path.Combine(d, "Backups"), true); Directory.Delete(Far(d), true); Opened(d, "Write, twice"); string? got = Loaded(d); Is(Array.IndexOf(was, got) >= (file == ".1" && left != whole ? 2 : file == ".1" ? 3 : 1), $"Write cut at {file} and a damaged save: {Array.IndexOf(was, got)}");
            }
            File.WriteAllText(save + file, what);
        }
        File.Move(save + ".new", save, true); Is(Opened(dir, "Write") == null && Loaded(dir) == was[4] && File.ReadAllText(save + ".1") == was[3], "after Write the one before is gone");

        // a backup, and a chosen rider that was only half laid down
        string mine = New(), theirs = New(); Beside(mine, "Mine", 3); Save.Write(At(mine), Somebody("Mine", 900)); Beside(theirs, "Theirs", 4, 3); Save.Write(At(theirs), Somebody("Theirs", 400)); string file2 = Safe(theirs).Export(theirs + "-out"); byte[] all = File.ReadAllBytes(file2); var here = Files(mine);
        foreach (string name in new[] { "Backups/2026-01-01 100000 Mine.rider.new", "Backups/2026-01-01 100000 Mine.rider", "Backups/coming.next.new", "Backups/coming.next" }) foreach (byte[] left in new[] { [], all[..(all.Length / 2)], all[..^3], new byte[all.Length] })
        {
            string d = Again(mine); Directory.CreateDirectory(Path.Combine(d, "Backups")); File.WriteAllBytes(Path.Combine(d, name), left); Opened(d, name); Is(Same(here, Files(d)), $"half a {name} changes {Differ(here, Files(d))}"); Kept(d);
            Leave(At(d), null); Opened(d, name); Is(Loaded(d) == Loaded(mine), $"half a {name} hides the backups"); if (name.EndsWith(".next")) Is(!File.Exists(Path.Combine(d, name)), "a damaged rider is chosen again and again");
        }
        // half a file of a crash doesn't lie there for ever
        string left2 = Again(mine), half = Path.Combine(left2, "Backups/2026-01-01 100000 Mine.rider.new"); Directory.CreateDirectory(Path.Combine(left2, "Backups")); File.WriteAllBytes(half, all[..500]); Older(half, 50); Kept(left2); Is(!File.Exists(half), "half a backup stays for ever");
    }

    /// <summary>In a process of its own: plays, or changes riders, without end.</summary>
    public static int Crash(string how, string dir)
    {
        using var end = new Timer(_ => Environment.Exit(1), null, 30000, -1);        // nobody came to kill it
        var safe = new Keepsafe(At(dir), null); var h = Save.Load(At(dir))!; Console.WriteLine("going"); Console.Out.Flush();
        if (how == "write") for (int i = 1; ; i++) { h.Seconds++; Save.Write(At(dir), h); if (i % 4 == 0) { safe.Keep(); safe.Wait(); } }
        for (; ; ) { string other = Save.Load(At(dir))!.Name == "Mine" ? "Theirs" : "Mine"; safe.Stage(Path.Combine(Path.GetDirectoryName(dir)!, other + ".rider")); new Keepsafe(At(dir), null).Open(); }
    }
    static void Killed()
    {
        string mine = New(), theirs = New(); Beside(mine, "Mine", 6); Save.Write(At(mine), Somebody("Mine", 900)); Beside(theirs, "Theirs", 5, 3); Save.Write(At(theirs), Somebody("Theirs", 400));
        File.Copy(Safe(theirs).Export(theirs + "-out"), Path.Combine(Path.GetDirectoryName(mine)!, "Theirs.rider")); File.Copy(Safe(mine).Export(mine + "-out"), Path.Combine(Path.GetDirectoryName(mine)!, "Mine.rider")); foreach (string d in new[] { mine, theirs }) Directory.Delete(d + "-out", true);
        var whole = new Dictionary<string, SortedDictionary<string, string>> { ["Mine"] = Files(mine), ["Theirs"] = Files(theirs) }; int half = 0, redone = 0; string program = Environment.ProcessPath!; const int Times = 12;
        var waits = Enumerable.Range(0, Times * 2).Select(i => (i, Write: i >= Times, Dir: Again(mine), For: s_dice.Next(200))).ToArray();
        Parallel.ForEach(waits, new ParallelOptions { MaxDegreeOfParallelism = 4 }, w =>
        {
            var how = new ProcessStartInfo(program) { RedirectStandardOutput = true }; if (Path.GetFileNameWithoutExtension(program) == "dotnet") how.ArgumentList.Add(typeof(Keeping).Assembly.Location); foreach (string a in new[] { "keeping-crash", w.Write ? "write" : "bring", w.Dir }) how.ArgumentList.Add(a);
            using var p = Process.Start(how)!; p.StandardOutput.ReadLine(); Thread.Sleep(w.For); Is(!p.HasExited, "the other process ended by itself"); p.Kill(); p.WaitForExit();
        });
        foreach (var (i, write, dir, wait) in waits)
        {
            string what = $"killed {(write ? "playing" : "changing riders")} after {wait} ms"; bool coming = !write && Directory.Exists(Path.Combine(dir, "Backups")) && Directory.GetFiles(Path.Combine(dir, "Backups"), "coming*").Length > 0; if (coming) redone++;
            foreach (var k in Safe(dir).List()) try { Keepsafe.Look(k.File); } catch (Exception e) { Is(false, $"{what}: half a backup, {e.Message}"); }
            string was = Loaded(dir)!; if (File.Exists(At(dir) + ".new")) half++;
            string? told = Opened(dir, what); var h = Save.Load(At(dir))!;
            if (write) { Is(told == null && Loaded(dir) == was, what + ": the save was damaged"); Is(h.Seconds < 902 || new[] { ".1", ".2" }.Any(x => { try { return Save.Read(File.ReadAllText(At(dir) + x)).Seconds == h.Seconds - 1; } catch (InvalidDataException) { return false; } }), what + ": the one before is gone"); continue; }
            Is(Same(whole[h.Name], Files(dir), "person.json"), $"{what}: {h.Name} is mixed with somebody else: {Differ(whole[h.Name], Files(dir))}"); Is(File.ReadAllText(Path.Combine(dir, "person.json")).Contains($"\"Bike\":\"{h.Name}\""), what + ": somebody else's settings");
            // each that was played before is there with everything, and none is a mixture
            foreach (var k in Safe(dir).List().Where(k => k.Why == "before")) { var has = Inside(k.File); Is(Same(whole[k.Name], has, "person.json"), $"{what}: the {k.Name} of before is mixed: {Differ(whole[k.Name], has)}"); }
            string other = h.Name == "Mine" ? "Theirs" : "Mine"; Is(h.Name == "Mine" && Safe(dir).List().Length == 0 || Safe(dir).List().Any(k => k.Why == "before" && k.Name == other), $"{what}: {other} is gone");
        }
        Console.WriteLine($"Killed {Times} times playing, {half} in the middle of a file, and {Times} times changing riders, {redone} in the middle");
    }
    static SortedDictionary<string, string> Inside(string file) { using var zip = ZipFile.OpenRead(file); return new(zip.Entries.Where(e => e.FullName != "about.json").ToDictionary(e => e.FullName, e => { using var s = e.Open(); var m = new MemoryStream(); s.CopyTo(m); return Sum(m.ToArray()); }), StringComparer.Ordinal); }

    // ---------- from one computer to another ----------

    static void Moves()
    {
        string a = New(), b = New(), empty = New(); Beside(a, "Traveller", 7, 2); File.WriteAllText(Path.Combine(a, "Rides", "ride.journal"), "half a ride"); File.WriteAllText(Path.Combine(a, "Rides", "outing.json"), "{\"Half\":1}"); File.WriteAllText(Path.Combine(a, "Rides", "notes.txt"), "mine"); Save.Write(At(a), Somebody("Traveller", 7200, 33));
        string file = Safe(a).Export(a + "-out"); var was = Files(a); Is(was.Remove("Rides/notes.txt") && was.Count == 16, "not everything is there to take along"); Is(Path.GetFileName(file) == $"RS Rider Traveller {DateTime.Now:yyyy-MM-dd}.rider", "a strange name: " + file); Is(Safe(a).Export(a + "-out") != file, "a second one takes the place of the first");
        var said = Keepsafe.Look(file); Is(said is { Name: "Traveller", Whole: true, Rides: 7, Hours: 2 } && said.Total == Save.Load(At(a))!.Total, $"it says {said}");
        void In(string dir, string from) { var s = Safe(dir); var before = Files(dir); s.Stage(from); Is(Same(before, Files(dir)), "chosen, and already changed"); string? told = Opened(dir, "a rider from elsewhere"); Is(told?.Contains("is here") == true, "nobody is told who came: " + told); Kept(dir, "start"); }
        In(empty, file); Is(Same(was, Files(empty)), "in an empty folder is not the same: " + Differ(was, Files(empty)));
        Beside(b, "Host", 3, 3); Save.Write(At(b), Somebody("Host", 100, 12)); Save.Write(At(b), Somebody("Host", 160, 12)); var host = Files(b); In(b, file);
        Is(Same(was, Files(b), "person.json"), "where somebody played is not the same: " + Differ(was, Files(b))); Is(!File.Exists(At(b) + ".1"), "the saves of somebody else stay");
        var wants = JsonNode.Parse(File.ReadAllText(Path.Combine(b, "person.json")))!; Is((int)wants["Wants"]!["Size"]! == 3 && !(bool)wants["Wants"]!["Whole"]! && (int)wants["Wants"]!["Frames"]! == 90 && (string)wants["Wants"]!["Level"]! == "Traveller" && (string)wants["Bike"]! == "Traveller", "the picture isn't as it was on this computer: " + wants);
        // and back
        var before = Safe(b).List().Where(k => k.Why == "before").ToArray(); Is(before is [{ Name: "Host", Whole: true, Rides: 3 }], "the rider of before isn't in the list"); In(b, before[0].File); Is(Same(host, Files(b)), "back is not the same: " + Differ(host, Files(b)));
        var again = Safe(b).List().First(k => k.Why == "before"); Is(again.Name == "Traveller" && Same(was, Inside(again.File), "person.json"), "the traveller isn't kept"); In(b, again.File); Is(Same(was, Files(b), "person.json"), "there once more, not the same");
        // whoever is damaged is laid aside, not thrown away, when somebody else comes
        string d = Again(a); Leave(At(d), B("broken")); for (int i = 1; i <= 3; i++) File.Delete($"{At(d)}.{i}"); var parts = Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(File.ReadAllBytes).ToArray(); Safe(d).Stage(before[0].File is var x && File.Exists(x) ? x : file); Opened(d, "instead of a damaged one"); foreach (byte[] p in parts) Is(Lies(d, p), "of a damaged rider something is gone");
        // damaged, and the save before is whole: that one is mended first, and so it is kept
        string m = Again(b); Save.Write(At(m), Save.Load(At(m))!); string last = File.ReadAllText(At(m)); Directory.Delete(Path.Combine(m, "Backups"), true); Leave(At(m), B("broken")); Safe(m).Stage(before.Length > 0 && File.Exists(before[0].File) ? before[0].File : file); Opened(m, "instead of one that can be mended"); Is(Safe(m).List().Any(k => k.Why == "before" && Whole(k.File, last)), "a damaged save, and the one before it isn't kept");
        // chosen and taken back
        string u = Again(a); Safe(u).Unstage(); Safe(u).Stage(file); Safe(u).Unstage(); Is(Opened(u, "taken back") == null && Same(Files(a), Files(u)), "taken back, and here all the same");
        // what can't be kept must not be thrown away, and stops nothing
        string l = Again(b), film = Path.Combine(l, "Rides", "2026-05-05 1200 Film.fit"); using (var f = File.Create(film)) f.SetLength(130 << 20); Directory.Delete(Far(l), true); Kept(l); Is(Safe(l).List().Any(k => k.Whole), "one large file, and no backup at all"); Safe(l).Stage(file); Is(Opened(l, "a file too large")?.Contains("is here") == true, "a large file keeps everybody out"); Is(Directory.GetFiles(l, "*Film.fit", SearchOption.AllDirectories).Length == 1, "a file that couldn't be kept was thrown away");
        // a place that can't be written: whoever was here is here still, with everything
        string w = Again(b); In(w, before[0].File is var y && File.Exists(y) ? y : file); var now = Files(w); string wall = Path.Combine(w, "rider.save.zzz"); string evil = Zip("wall", new() { ["rider.save"] = B(Save.Text(Somebody("Wall", 5))), ["rider.save.zzz"] = B("{}"), ["person.json"] = B("{}"), ["Rides/records.json"] = B("{}") }); Directory.CreateDirectory(Path.Combine(wall, "in the way"));
        Safe(w).Stage(evil); string? word = Opened(w, "a file that can't be written"); Is(word != null && !word.Contains("is here") && Same(now, Files(w)), $"half brought in: {word}, {Differ(now, Files(w))}"); Is(Opened(w, "and after it") == null && Same(now, Files(w)), "tried again and again");
    }

    // ---------- from hand to hand ----------

    static string Zip(string name, Dictionary<string, byte[]> all, Func<JsonObject, string>? about = null, Dictionary<string, byte[]>? instead = null)
    {
        string file = Path.Combine(s_root, name + ".rider"); var sums = new JsonObject(); foreach (var (n, b) in all) sums[n] = Sum(b);
        var note = new JsonObject { ["Format"] = 1, ["When"] = DateTime.UtcNow, ["Name"] = "Evil", ["Total"] = 99, ["Hours"] = 5, ["Rides"] = 1, ["Whole"] = true, ["Why"] = "", ["Mark"] = "x", ["Sums"] = sums }; File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create); foreach (var (n, b) in (instead ?? all).Prepend(new("about.json", B(about?.Invoke(note) ?? note.ToJsonString())))) { if (b.Length == 0 && n == "about.json") continue; using var e = zip.CreateEntry(n).Open(); e.Write(b); }
        return file;
    }
    static byte[] Forged(Action<JsonObject> does) { string t = Save.Text(Somebody("Evil", 10)); var o = JsonNode.Parse(t[(t.IndexOf('\n') + 1)..])!.AsObject(); does(o); string body = o.ToJsonString(); return B(Convert.ToHexString(Crc32.Hash(B(body))) + "\n" + body); }
    static bool Allowed(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException or NewerSave;
    static void Hostile()
    {
        byte[] good = B(Save.Text(Somebody("Evil", 10))); string dir = New(), save = At(dir), above = Path.GetDirectoryName(dir)!; Beside(dir, "Host", 2); Save.Write(save, Somebody("Host", 777)); Kept(dir); string host = Loaded(dir)!; var files = new List<(string What, string File, bool Bad)>(); int n = 0;
        void Add(string what, Dictionary<string, byte[]> all, bool bad, Func<JsonObject, string>? about = null, Dictionary<string, byte[]>? instead = null) => files.Add((what, Zip("evil" + n++, all, about, instead), bad));
        foreach (string name in new[] { "../evil", "../../evil.fit", "/tmp/rider-evil.fit", s_root + "/evil.fit", "..\\evil", "C:\\evil", "C:evil.fit", "\\\\host\\evil", "Rides/../../evil.fit", "Rides/2026/../../../evil.fit", "Rides/2026\\..\\..\\evil.fit", "Rides\\2026 evil.fit", "Rides/CON", "NUL", "Rides/NUL.fit", "Rides/2026.fit\n", "Rides/2026:evil.fit", "Rides/2026 evil.exe", "Rides/ride..journal", "Rides/ride.1/2.journal", "rider.save.", "rider.save.1", "rider.save.damaged", "rider.save.new", "rider.save.x/../../evil", "Backups/evil.rider", "evil.dll", "", " ", ".", "..", "person.json/", "PERSON.JSON", "Rides/", "Rides/2026" + new string('a', 200) + ".fit" })
            Add("a file named " + name.Replace("\n", "\\n"), new() { ["rider.save"] = good, [name == "" ? "?" : name] = B("evil") }, false);
        Add("a wrong sum", new() { ["rider.save"] = good }, true, null, new() { ["rider.save"] = B(Save.Text(Somebody("Evil", 11))) }); Add("an entry missing", new() { ["rider.save"] = good, ["jog.json"] = B("{}") }, true, null, new() { ["rider.save"] = good }); Add("no save", new() { ["jog.json"] = B("{}") }, true); Add("nothing", [], true);
        Add("a damaged save", new() { ["rider.save"] = good[..50] }, true); Add("a bomb", new() { ["rider.save"] = good, ["jog.json"] = new byte[(32 << 20) + 1] }, true);
        Add("no about", new() { ["rider.save"] = good }, true, _ => ""); Add("a huge about", new() { ["rider.save"] = good }, true, o => { o["Why"] = new string('a', 17 << 20); return o.ToJsonString(); }); Add("a newer kind", new() { ["rider.save"] = good }, true, o => { o["Format"] = 2; return o.ToJsonString(); });
        foreach (string bad in new[] { "{", "null", "[]", "5", "\"x\"", "{}", "\0\0\0", new string('[', 100000), "{\"Name\":\"a\"}", "{\"Name\":\"a\",\"Sums\":null}", "{\"Name\":null,\"Sums\":{}}", "{\"Name\":\"a\",\"Sums\":{\"rider.save\":null}}", "{\"Name\":\"a\",\"Sums\":{\"\":\"\"}}", "{\"Name\":\"a\",\"Sums\":{\"about.json\":\"\"}}" }) Add($"an about of {bad[..Math.Min(40, bad.Length)]}", new() { ["rider.save"] = good }, true, _ => bad);
        foreach (string key in new[] { "Why", "Mark", "Format", "When", "Total", "Hours", "Rides", "Whole" }) { Add($"{key} missing", new() { ["rider.save"] = good }, false, o => { o.Remove(key); return o.ToJsonString(); }); Add($"{key} null", new() { ["rider.save"] = good }, key is not ("Why" or "Mark"), o => { o[key] = null; return o.ToJsonString(); }); }
        foreach (string when in new[] { "0001-01-01T00:00:00Z", "9999-12-31T23:59:59Z", "9999-12-31T23:59:59-14:00" }) Add("made " + when, new() { ["rider.save"] = good }, when.Contains("-14:"), o => { o["When"] = when; return o.ToJsonString(); });
        Add("a name with everything", new() { ["rider.save"] = Forged(o => o["Name"] = "../..\\\n\0:*?\"<>|") }, false, o => { o["Name"] = "../../x\0"; return o.ToJsonString(); }); Add("a long name", new() { ["rider.save"] = Forged(o => o["Name"] = new string('n', 5000)) }, false);
        foreach (string s in new[] { "{}", "{\"Wants\":null}", "[]", "null", "", "{\"Wants\":{\"Size\":1,\"Size\":2}}", "{\"Wants\":{},\"Wants\":{}}", "{\"Wants\":{\"Size\":{\"a\":[1]}}}" }) Add("settings of " + s, new() { ["rider.save"] = good, ["person.json"] = B(s) }, false);
        foreach (string key in JsonNode.Parse(Encoding.UTF8.GetString(good).Split('\n')[1])!.AsObject().Select(p => p.Key)) { Add($"a save with {key} null", new() { ["rider.save"] = Forged(o => o[key] = null) }, false, o => { o["Null"] = 1; return o.ToJsonString(); }); Add($"a save without {key}", new() { ["rider.save"] = Forged(o => o.Remove(key)) }, false, o => { o["Null"] = 1; return o.ToJsonString(); }); }
        foreach (var (what, does) in new (string, Action<JsonObject>)[] { ("tier -5", o => o["Owned"]![0]!["Tier"] = -5), ("slot 200", o => o["Owned"]![0]!["Slot"] = 200), ("style 77", o => o["Owned"]![0]!["Style"] = 77), ("nothing owned", o => o["Owned"]![0] = null), ("own style 99", o => o["Style"] = 99), ("skill 999", o => o["Points"]!["999"] = 5), ("skill -1", o => o["Points"]!["-1"] = 5), ("points without end", o => o["Points"]!["Attack"] = 1e308), ("points below nothing", o => o["Points"]!["Attack"] = -1e308), ("a patch of nothing", o => o["Patches"] = new JsonObject { ["hill"] = null }), ("a patch of tier -1", o => o["Patches"] = new JsonObject { ["hill"] = new JsonObject { ["Tier"] = -1 } }), ("a null mark", o => o["Marks"] = new JsonArray((JsonNode?)null)), ("a null prayer", o => o["Praying"] = new JsonArray((JsonNode?)null)), ("a null look", o => o["Shown"] = new JsonObject { ["Helm"] = null }), ("a room of -9", o => o["Home"] = new JsonObject { ["shed"] = -9 }) })
            Add("a save with " + what, new() { ["rider.save"] = Forged(does) }, false, o => { o["Null"] = 1; return o.ToJsonString(); });
        foreach (var (what, b) in new[] { ("an empty file", Array.Empty<byte>()), ("no zip", B("hello")), ("a save by itself", good), ("the old save", B(s_old)), ("zeros", new byte[5000]), ("only the end of a zip", [0x50, 0x4b, 5, 6, .. new byte[18]]), ("an end that lies", [0x50, 0x4b, 5, 6, .. Enumerable.Repeat((byte)0xff, 16), 0, 0]) }) { string f = Path.Combine(s_root, $"evil{n++}.rider"); File.WriteAllBytes(f, b); files.Add((what, f, true)); }
        string whole = Zip("whole", new() { ["rider.save"] = good, ["person.json"] = B("{}"), ["Rides/records.json"] = B("{}") }); byte[] was = File.ReadAllBytes(whole);
        foreach (var (what, left) in Ways(was, 15, 120)) if (left != null) { string f = Path.Combine(s_root, $"evil{n++}.rider"); File.WriteAllBytes(f, left); files.Add(("a file " + what, f, false)); }
        string start = Again(dir); int taken = 0; string[] outside = Files(above, true).Keys.Where(k => !k.StartsWith("home/")).ToArray(), mine = Files(s_root, true).Keys.Where(k => !k.StartsWith(Path.GetFileName(above) + "/")).ToArray(); var there = Files(above, true);
        void Clean() { Directory.Delete(above, true); Copy(Path.GetDirectoryName(start)!, above); }
        foreach (var (what, file, bad) in files)
        {
            bool ok = false; try { Keepsafe.Look(file); ok = true; } catch (Exception e) { Is(Allowed(e), $"{what}: Look throws {e.GetType().Name}"); }
            try { Safe(dir).Stage(file); Is(ok, what + ": taken, though it can't be read"); } catch (Exception e) { Is(Allowed(e), $"{what}: Stage throws {e.GetType().Name}"); Is(!ok, $"{what}: not taken: {e.Message}"); }
            Is(!(ok && bad), what + " is taken"); if (what.StartsWith("a file named") || what.StartsWith("settings") || what == "a long name") Is(ok, what + " isn't taken");
            Opened(dir, what); if (ok) { taken++; Is(Loaded(dir)?.Contains("\"Version\"") == true, what + ": taken, and can't be played"); Kept(dir, "start"); Is(Safe(dir).List().Any(k => k.Why == "start"), what + ": can't be kept"); Is(Safe(dir).List().Any(k => k.Why == "before" && k.Name == "Host"), what + ": the rider of before is gone"); Is(Loaded(dir) is { } l && !l.Contains("Exception"), what); } else Is(Loaded(dir) == host, what + ": the rider here is another");
            foreach (string f in Files(dir).Keys) Is(f is "rider.save" or "person.json" or "jog.json" or "rider.save.routes" or "rider.save.trip" or "Rides/records.json" or "Rides/outings.jsonl" || f.StartsWith("Rides/2026") && f.EndsWith(".fit") && !f.Contains("evil"), $"{what}: wrote {f}");
            // laid straight where the chosen one lies, and among the backups while the save is damaged
            if (!ok || bad || what.StartsWith("a save"))
            {
                Clean(); File.Copy(file, Path.Combine(dir, "Backups", "coming.next")); Opened(dir, what + ", unasked"); if (!ok) Is(Loaded(dir) == host, what + ", unasked: the rider here is another");
                Clean(); File.Copy(file, Path.Combine(dir, "Backups", "2099 evil.rider")); foreach (string f in Directory.GetFiles(dir, "rider.save*").Where(f => char.IsDigit(f[^1]) || f == save)) File.WriteAllText(f, "x"); Opened(dir, what + ", as a backup"); if (!ok) Is(Loaded(dir) == host, what + ", as a backup: the rider doesn't come back");
            }
            Clean();
        }
        Is(Files(s_root, true).Keys.Where(k => !k.StartsWith(Path.GetFileName(above) + "/")).Except(mine).ToArray() is [], "something was written outside"); Is(Files(above, true).Keys.Where(k => !k.StartsWith("home/") && !k.StartsWith("far/")).Except(outside).ToArray() is [], "something was written beside"); Is(!File.Exists("/tmp/rider-evil.fit") && !File.Exists(Path.Combine(s_root, "evil.fit")), "something was written far outside");
        Console.WriteLine($"{files.Count} broken or hostile riders' files, {taken} of them harmless enough to be taken");
    }

    // ---------- a newer game ----------

    static void Newer()
    {
        string dir = New(); Beside(dir, "New", 2); Save.Write(At(dir), Somebody("New", 100)); Kept(dir); byte[] newer = Forged(o => o["Version"] = 2);
        void Stops(string what, Action<string> does) { string d = Again(dir); does(d); var was = Files(d, true); try { Safe(d).Open(); Is(false, what + ": goes on"); } catch (NewerSave) { } catch (Exception e) { Is(false, $"{what}: {e.GetType().Name}"); } Is(Same(was, Files(d, true)), $"{what}: changed {Differ(was, Files(d, true))}"); Safe(d).KeepBoth(); Is(Same(was, Files(d, true)), what + ": kept"); }
        string other = New(); Save.Write(At(other), Somebody("Other", 5)); string file = Safe(other).Export(other);
        Stops("a newer save", d => File.WriteAllBytes(At(d), newer)); Stops("a newer save, and another rider chosen", d => { Safe(d).Stage(file); File.WriteAllBytes(At(d), newer); });
        Stops("a damaged save, and a newer one before it", d => { File.WriteAllText(At(d), "x"); File.WriteAllBytes(At(d) + ".1", newer); });
        Stops("a damaged save, and a newer backup", d => { File.WriteAllText(At(d), "x"); File.Copy(Zip("newer", new() { ["rider.save"] = newer }), Path.Combine(d, "Backups", "newer.rider")); });
        try { Safe(dir).Stage(Zip("newer2", new() { ["rider.save"] = newer })); Is(false, "a rider from a newer game is taken"); } catch (NewerSave) { } Is(Opened(dir, "after a newer one") == null, "a newer one was staged all the same");
    }

    // ---------- a year ----------

    /// <summary>As if the newest backup had been made at that time: only what it says about itself is written anew.</summary>
    static void Dated(string dir, DateTime when, string? file = null)
    {
        file ??= Directory.GetFiles(dir, "*.rider").Where(f => !Path.GetFileName(f).StartsWith("day")).Single(); using (var zip = ZipFile.Open(file, ZipArchiveMode.Update)) { var e = zip.GetEntry("about.json")!; JsonNode o; using (var s = e.Open()) o = JsonNode.Parse(s)!; e.Delete(); o["When"] = when; using var to = zip.CreateEntry("about.json").Open(); to.Write(B(o.ToJsonString())); }
        File.Move(file, Path.Combine(dir, $"day {when:yyyy-MM-dd HHmmss}.rider"));
    }
    static void Thins()
    {
        const int Year = 365, Again = 60; string dir = New(), near = Path.Combine(dir, "Backups"); var safe = new Keepsafe(At(dir), null); var today = DateTime.UtcNow; var then = today.AddDays(-Again); int most = 0, best = 0; Beside(dir, "Year", 0); var h = Somebody("Year", 0, 5); string? furthest = null; long year = 0;
        void Day(int ago, string line)
        {
            foreach (int hour in ago < Again + 80 ? new[] { 2, 1 } : [1])
            {
                h.Seconds += 1300; if (hour == 1) File.AppendAllText(Path.Combine(dir, "Rides", "outings.jsonl"), line); Save.Write(At(dir), h); if (h.Total >= best) (best, furthest) = (h.Total, Save.Text(h));
                safe.Keep(); safe.Wait(); Dated(near, today.AddDays(-ago).AddMinutes(-hour * 20)); most = Math.Max(most, Directory.GetFiles(near).Length);
            }
        }
        // a line for each outing, about as long as the game's own
        string Line(int d) => JsonSerializer.Serialize(new { Start = today.AddDays(-d), Bike = new { Metres = s_dice.NextDouble() * 30000, Seconds = s_dice.NextDouble() * 3000, Up = s_dice.NextDouble() * 300, Joules = s_dice.NextDouble() * 6e5 }, Power = Enumerable.Range(0, 12).Select(_ => s_dice.Next(90, 400)), Points = Enumerable.Range(0, 8).Select(_ => s_dice.NextDouble() * 9000), File = $"{d} ride.fit" }) + "\n";
        for (int d = Year; d > 0; d--) { for (int s = 0; s < Levels.Count; s++) h.Points[s] = Levels.Total(5 + (Year - d) / 6); Day(d + Again, Line(d + Again)); }
        var all = safe.List(); year = all.Sum(k => new FileInfo(k.File).Length); Console.WriteLine($"A year of daily play: {all.Length} are left, {year / 1e6:0.00} MB, never more than {most}; days back: {string.Join(" ", all.Select(k => (int)(then - k.When).TotalDays))}");
        Is(all.Length is >= 20 and <= 34 && all.Count(k => (then - k.When).TotalDays < 14.5) >= 14 && all.Any(k => (then - k.When).TotalDays > 45), "backups are thinned wrongly");
        // the same rider begins anew and is kept for weeks: the furthest is still there, whole
        h = Somebody("Year", 0, 1);
        for (int d = Again; d > 0; d--) { h.Points[0] = Levels.Total(1 + (Again - d) / 10); Day(d, Line(d)); }
        all = safe.List(); Is(all.Any(k => k.Total == best && Whole(k.File, furthest!)), "the furthest rider was thinned out"); Is(all.Length <= 34, $"{all.Length} backups after a new beginning");
        // the furthest one says so, but is damaged: the next one must not go for it
        string t = New(), b = Path.Combine(t, "Backups"); var hero = Somebody("Far", 5000, 60); Save.Write(At(t), hero); Kept(t); hero.Points[0] = Levels.Total(61); Save.Write(At(t), hero); Kept(t); var top = new Keepsafe(At(t)).List()[0]; var bytes = File.ReadAllBytes(top.File); int at = bytes.AsSpan().IndexOf("rider.save"u8) + 40; bytes[at] ^= 255; File.WriteAllBytes(top.File, bytes);
        try { Keepsafe.Look(top.File); Is(false, "not damaged at all"); } catch (InvalidDataException) { }
        foreach (string f in Directory.GetFiles(b)) Dated(b, today.AddDays(-400 - (f == top.File ? 0 : 1)), f);
        safe = new Keepsafe(At(t)); for (int i = 0; i < 32; i++) { hero = Somebody("Far", i, 1); Save.Write(At(t), hero); safe.Keep(); safe.Wait(); Dated(b, today.AddDays(i * 3 - 97)); } Is(safe.List().Any(k => k.Total > 500 && Ok(k.File)), "a damaged one drove out the furthest whole one");
        // the clock was once years ahead: those backups are not the newest for ever
        string c = New(), cb = Path.Combine(c, "Backups"); Save.Write(At(c), Somebody("Clock", 10)); safe = new Keepsafe(At(c)); safe.Keep(); safe.Wait(); Dated(cb, today.AddYears(70)); Save.Write(At(c), Somebody("Clock", 5000)); safe.Keep(); safe.Wait(); string last = Loaded(c)!; int had = safe.List().Length; safe.Keep(); safe.Wait(); Is(safe.List().Length == had, "with a clock ahead the same is kept twice"); foreach (string f in Directory.GetFiles(c)) File.Delete(f); Opened(c, "a clock ahead"); Is(Loaded(c) == last, "a clock ahead brings an older rider back");
        // the second folder: with all rides, three at most
        string g = New(); Beside(g, "Rides", 100); hero = Somebody("Rides", 0); for (int i = 0; i < 6; i++) { hero.Seconds += 60; Save.Write(At(g), hero); Kept(g); }
        Is(Directory.GetFiles(Far(g)).Length is 2 or 3, "the second folder isn't thinned"); Console.WriteLine($"The second folder: {Directory.GetFiles(Far(g)).Length} files of {new FileInfo(Directory.GetFiles(Far(g))[0]).Length / 1e6:0.00} MB for 100 rides of 0.003 MB");
    }
    static bool Ok(string file) { try { Keepsafe.Look(file); return true; } catch (InvalidDataException) { return false; } }
    static bool Whole(string file, string text) => Ok(file) && Inside(file)["rider.save"] == Sum(B(text));

    // ---------- a disk that refuses ----------

    static void Trouble()
    {
        string dir = New(); Beside(dir, "Disk", 2); var one = Somebody("Disk", 60); Save.Write(At(dir), one); one.Seconds = 120; Save.Write(At(dir), one); string file = Safe(dir).Export(Path.Combine(s_root, "trouble")), first = Loaded(dir)!, second = File.ReadAllText(At(dir) + ".1");
        var walls = new List<(string, Action<string>)> { ("a file in its place", at => File.WriteAllText(at, "")) };
        // root may write everywhere but in /proc
        if (OperatingSystem.IsLinux()) walls.Add(("a folder nobody may write in", at => Directory.CreateSymbolicLink(at, "/proc/sys/kernel/random")));
        if (!OperatingSystem.IsWindows()) walls.Add(("a folder for reading only", at => { if (OperatingSystem.IsWindows()) return; Directory.CreateDirectory(at); File.SetUnixFileMode(at, UnixFileMode.UserRead | UnixFileMode.UserExecute); }));
        foreach (var (what, wall) in walls)
        {
            string d = Again(dir); wall(Path.Combine(d, "Backups")); void Goes(string when) { Kept(d); Kept(d, "end"); Is(Loaded(d) != null, $"{what}, {when}: no rider"); one.Seconds = 180; Save.Write(At(d), one); Is(Loaded(d) == Save.Text(one), $"{what}, {when}: can't be saved"); }
            Is(Opened(d, what) == null && Loaded(d) == first, what + ": another rider"); Goes("whole"); Is(Safe(d).List().Any(k => k.Whole), what + ": the second folder gets nothing either");
            Directory.Delete(Far(d), true); byte[] broken = B("broken"); Save.Write(At(d), Save.Read(first)); File.WriteAllBytes(At(d), broken); Opened(d, what + ", damaged"); Is(Loaded(d) != null && Lies(d, broken), $"{what}, damaged: {Loaded(d)}, the damaged file {(Lies(d, broken) ? "is there" : "is gone")}"); Goes("damaged");
            foreach (string f in Directory.GetFiles(d, "rider.save*")) if (f == At(d) || char.IsDigit(f[^1])) File.WriteAllBytes(f, broken); Directory.Delete(Far(d), true); if (Directory.Exists(Path.Combine(d, "Backups"))) foreach (string f in Directory.GetFiles(Path.Combine(d, "Backups"), "*.rider")) File.Delete(f); Is(Opened(d, what + ", all damaged") != null && Loaded(d) == null, what + ", all damaged: the game can't begin");
            string e = Again(dir); wall(Path.Combine(e, "Backups")); try { Safe(e).Stage(file); Is(what.Contains("reading"), what + ": chosen all the same"); } catch (Exception x) { Is(Allowed(x), $"{what}: Stage throws {x.GetType().Name}"); } Opened(e, what + ", chosen"); Is(Loaded(e) == first, what + ", chosen: another rider");
            string g = Again(dir); wall(Far(g)); Is(Opened(g, "second folder: " + what) == null, "told of nothing"); Kept(g); Is(Safe(g).List().Any(k => !k.Whole), $"second folder: {what}: no backup in the first");
            foreach (string x in new[] { d, e, g }) foreach (string y in new[] { Path.Combine(x, "Backups"), Far(x) }) if (Directory.Exists(y) && !OperatingSystem.IsWindows()) if (new DirectoryInfo(y).LinkTarget != null) Directory.Delete(y); else File.SetUnixFileMode(y, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        // things in the way that nobody expects
        foreach (string name in new[] { "person.json", "jog.json", "rider.save.routes", "rider.save.new", "Rides/records.json" }) { string d = Again(dir), at = Path.Combine(d, name); File.Delete(at); Directory.CreateDirectory(Path.Combine(at, "in the way")); Kept(d); Opened(d, "a folder named " + name); Is(Loaded(d) == first, $"a folder named {name}: another rider"); Kept(d); Is(Safe(d).List().Length > 0, $"a folder named {name}: no backup"); }
        string z = Again(dir); File.Delete(At(z)); Directory.CreateDirectory(Path.Combine(At(z), "in the way")); Is(Opened(z, "a folder in place of the save") != null && Loaded(z) == second, "a folder in place of the save: no rider"); Kept(z);
        if (!OperatingSystem.IsWindows()) { string y = Path.Combine(Again(dir), "Rides"); File.SetUnixFileMode(y, 0); string h = Path.GetDirectoryName(y)!; try { Opened(h, "rides nobody may read"); Kept(h); Is(Loaded(h) == first && Safe(h).List().Length > 0, "rides nobody may read: no backup"); } finally { File.SetUnixFileMode(y, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } }
        string r = Again(dir); Directory.Delete(Path.Combine(r, "Rides"), true); File.WriteAllText(Path.Combine(r, "Rides"), ""); Is(Opened(r, "a file named Rides") == null, "a file named Rides stops the rest"); Kept(r); Opened(r, "a file named Rides"); Is(Loaded(r) == first && Safe(r).List().Length > 0, "a file named Rides: no rider");
    }
}
