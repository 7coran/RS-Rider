using System.Diagnostics;
using System.Net.Http;
using Rider.Fetch;

namespace Rider.Setup;

/// <summary>
/// Not installed yet: asks, fetches everything and puts it in place. Installed: starts the game at once and looks for a newer version while it runs; that is put in place
/// when the game has ended, or at the next start. Nobody ever waits for an update before riding.
/// "RS Rider.exe" [FILE.rider or anything for the game] | -repair | -remove. For tests: -quiet, -from ADDRESS or FOLDER, -to FOLDER, -no-start.
/// </summary>
static class Program
{
    static string s_from = Source.Home, s_here = Path.GetDirectoryName(Environment.ProcessPath)!; static bool s_start = true;

    [STAThread]
    static int Main(string[] args)
    {
        var rest = args.ToList(); string? Take(string name) { int i = rest.IndexOf(name); if (i < 0 || i + 1 >= rest.Count) return null; string v = rest[i + 1]; rest.RemoveRange(i, 2); return v; }
        string? from = Take("-from"), to = Take("-to"), gone = Take("-remove-from"); Dialog.Quiet = rest.Remove("-quiet"); s_start = !rest.Remove("-no-start"); if (from != null) s_from = from;
        try
        {
            if (gone != null) return Remove(gone);
            if (Fetcher.Installed(s_here) is { } has && Directory.Exists(Path.Combine(s_here, "game")))
            {
                if (from == null && File.Exists(Path.Combine(s_here, "source.txt"))) s_from = File.ReadAllText(Path.Combine(s_here, "source.txt")).Trim();
                return rest.Contains("-remove") ? AskRemove() : rest.Contains("-repair") ? Bring(s_here, has, true) ? Say("RS Rider is whole again.") : 1 : Start(rest, has);
            }
            return Install(from, to);
        }
        catch (Exception e) { Log.Say(e.ToString()); Dialog.Ask("That didn't work", Words(e), Dialog.Sign.Error); return 1; }
    }
    static int Say(string words) { Dialog.Ask(words, "", Dialog.Sign.Info); return 0; }

    static string Words(Exception e) => e switch
    {
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } => "There is no version to fetch at the moment. Please try again later.",
        HttpRequestException or OperationCanceledException => "The internet can't be reached. Check the connection and try again. What was fetched so far is kept.",
        IOException when (e.HResult & 0xffff) is 112 or 39 => "The disk is full. Make some room, then start this again. What was fetched so far is kept.",
        UnauthorizedAccessException => "Windows doesn't allow writing there. Choose another folder, or look whether a virus scanner holds the files.\n\n" + e.Message, _ => e.Message,
    };
    static string Size(long bytes) => bytes >= 1000 << 20 ? $"{bytes / 1e9:0.0} GB" : $"{Math.Max(bytes / 1e6, 1):0} MB";
    static string Time(double seconds) => seconds < 60 ? "less than a minute" : seconds < 5400 ? $"about {Math.Ceiling(seconds / 60):0} minutes" : $"about {seconds / 3600:0.0} hours";

    // ---------- the first time ----------

    static int Install(string? from, string? to)
    {
        // on a stick, or in an unpacked folder, everything lies beside this program
        bool beside = from == null && File.Exists(Path.Combine(s_here, Listing.Name)); if (beside) s_from = s_here; string home = to ?? Shell.Installed ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RS Rider");
        using var source = Source.Of(s_from); Listing? list = null;
        while (list == null)
        {
            var asks = Task.Run(() => source.Newest(default)); if (!Dialog.Watch(() => ("Looking for the newest version", "One moment.", -1, asks.IsCompleted))) return 2;
            try { list = Listing.Read(asks.GetAwaiter().GetResult()); } catch (Exception e) when (!Dialog.Quiet && e is HttpRequestException or OperationCanceledException) { Log.Say(e.ToString()); if (Dialog.Ask("That didn't work", Words(e), Dialog.Sign.Warning, "Try again") < 0) return 2; }
        }
        if (Fetcher.Installed(home) is { } old && old.Build >= list.Build && new Fetcher(home, source).Missing(old).Length == 0) { Launch(home, []); return 0; }
        while (true)
        {
            var (download, room) = Fetcher.Cost(list, new Fetcher(home, source).Missing(list)); long free = Free(home); bool fits = free > room + (300 << 20); string where = $"{(beside ? "It is copied from here" : $"It downloads {Size(download)}")} and takes {Size(list.Files.Sum(f => f.Size))} in\n{home}";
            int chose = Dialog.Ask(fits ? "Install RS Rider?" : "There isn't enough room", fits ? where + "\n\nIt needs no administrator, and keeps itself up to date." : where + $"\n\nOnly {Size(free)} are free there. Choose a folder on another disk.", fits ? Dialog.Sign.Own : Dialog.Sign.Warning, fits ? ["Install", "Another folder"] : ["Another folder"]);
            if (chose < 0) return 2; if (fits && chose == 0) break; if (Dialog.Quiet) return 3; if (Shell.Folder() is { } other) home = other;
        }
        if (!Bring(home, list, false)) return 2;
        if (from != null) File.WriteAllText(Path.Combine(home, "source.txt"), from); Shell.Register(home, list, true); Log.Say($"Installed {list.Version} in {home}");
        if (Dialog.Ask("RS Rider is ready", "You find it on your desktop and in the start menu.", Dialog.Sign.Info, "Start it") == 0) Launch(home, []); return 0;
    }
    static long Free(string home) { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(home))!).AvailableFreeSpace; } catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return long.MaxValue / 2; } }

    /// <summary>Fetches a version into a folder while somebody watches, and puts it in place. False when they broke it off.</summary>
    static bool Bring(string home, Listing list, bool doubt)
    {
        using var source = Source.Of(s_from); using var stop = new CancellationTokenSource(); var fetcher = new Fetcher(home, source); Directory.CreateDirectory(home); int hands = Math.Clamp(Environment.ProcessorCount - 1, 1, 8);
        // each hand holds up to 150 MB
        hands = (int)Math.Clamp(Math.Min(hands, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2 / (300 << 20)), 1, 8); string stage = "Looking at what is there";
        var work = Task.Run(async () => { var missing = fetcher.Missing(list, doubt); stage = "Fetching RS Rider"; await fetcher.Fetch(list, missing, hands, stop.Token); while (fetcher.Busy) { stage = "Please close RS Rider"; await Task.Delay(500, stop.Token); } stage = "Putting it in place"; Shell.Whole(); if (!fetcher.Swap()) throw new IOException("Some files went missing meanwhile. Please start this again."); });
        var clock = Stopwatch.StartNew(); double pace = 0, was = 0, share = 0; long before = 0;
        bool seen = Dialog.Watch(() =>
        {
            // half the work is the line's, half the unpacking's
            double now = clock.Elapsed.TotalSeconds; share = fetcher.ToGet > 0 ? (fetcher.Got / (double)fetcher.ToGet + fetcher.Done / (double)Math.Max(fetcher.ToDo, 1)) / 2 : 0; if (now - was > 1) { double p = (fetcher.Got - before) / (now - was); pace = pace == 0 ? p : pace * 0.9 + p * 0.1; (was, before) = (now, fetcher.Got); }
            string say = stage != "Fetching RS Rider" || fetcher.ToGet == 0 ? "One moment." : fetcher.Waits != null ? "The connection is gone. It goes on by itself as soon as it is back." : fetcher.Got >= fetcher.ToGet ? "Everything is here. Unpacking." : $"{Size(fetcher.Got)} of {Size(fetcher.ToGet)}{(share > 0.02 && pace > 0 ? ", " + Time(now * (1 - share) / share) + " left" : "")}\n\nYou can cancel and go on later; what is here stays.";
            return (stage, say, share > 0 ? share : -1, work.IsCompleted);
        });
        if (!seen && !work.IsCompleted) { stop.Cancel(); try { work.Wait(); } catch (AggregateException) { } return false; }
        work.GetAwaiter().GetResult(); Log.Say($"{list.Version} in place after {clock.Elapsed.TotalSeconds:0} s, {fetcher.Got >> 20} MB fetched, {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB of memory at most"); return true;
    }

    // ---------- every other time ----------

    static Process? Launch(string home, IEnumerable<string> args)
    {
        if (!s_start) return null; var how = new ProcessStartInfo(Path.Combine(home, "game", "Rider.exe")) { WorkingDirectory = home }; foreach (string a in args) how.ArgumentList.Add(a); return Process.Start(how);
    }

    static int Start(List<string> args, Listing has)
    {
        // one looks after updates, any other only starts the game, which itself says when it runs already
        using var only = new Mutex(false, "RS Rider starter " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s_here.ToLowerInvariant())))[..8]); bool first; try { first = only.WaitOne(0); } catch (AbandonedMutexException) { first = true; }
        if (!first) { Launch(s_here, args); return 0; }
        using var source = Source.Of(s_from); var fetcher = new Fetcher(s_here, source); fetcher.Tidy(); Settle(fetcher, ref has);
        // the starter of 2026.12.24 couldn't tell Windows any more once it had replaced itself
        if (Shell.Listed(s_here) is { } listed && listed != has.Version) try { Shell.Register(s_here, has, false); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Say("Windows wasn't told: " + e.Message); }
        // a virus scanner or a tidy hand took something away
        if (fetcher.Missing(has) is { Length: > 0 } lost) { Log.Say($"{lost.Length} files are missing, {lost[0].Path} the first"); if (Dialog.Ask("Some files are missing", "A virus scanner may have taken them. They can be fetched again.", Dialog.Sign.Warning, "Fetch them") < 0 || !Bring(s_here, has, false)) return 1; }
        fetcher.Tell("Looking for a newer version."); var began = Stopwatch.StartNew(); using var game = Launch(s_here, args);
        var newer = Task.Run(async () =>
        {
            try
            {
                var list = Listing.Read(await source.Newest(default)); if (list.Build <= has.Build) { fetcher.Tell("This is the newest version."); return null; }
                var missing = fetcher.Missing(list); string size = Size(Fetcher.Cost(list, missing).Download); fetcher.Tell($"Version {list.Version} is on its way, {size}."); Log.Say($"{list.Version} is new, {size}");
                // the ride goes first
                using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.Idle; await fetcher.Fetch(list, missing, 1, default); fetcher.Tell($"Version {list.Version} is ready. It is there the next time you start."); return list;
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException) { Log.Say("No newer version: " + e.Message); fetcher.Tell("It couldn't look for a newer version."); return null; }
        });
        game?.WaitForExit();
        // it fell over right away: a newer version may be the cure, so this one time it is worth waiting for
        if (game is { ExitCode: not 0 } && began.Elapsed.TotalMinutes < 2)
        {
            Log.Say($"The game ended with {game.ExitCode} after {began.Elapsed.TotalSeconds:0} s"); if (!newer.Wait(10000)) { using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.Normal; if (!Dialog.Watch(() => ("Fetching a newer version", "It may mend what just went wrong.", fetcher.ToGet > 0 ? fetcher.Got / (double)fetcher.ToGet : -1, newer.IsCompleted))) return 1; }
            if (newer.Result != null && Settle(fetcher, ref has)) { if (Dialog.Ask("There is a newer version", "It may mend what just went wrong.", Dialog.Sign.Info, "Start it") == 0) Launch(s_here, args); }
            return 0;
        }
        // the game may have started itself again, and so holds its files still
        newer.Wait(); if (newer.Result != null) { while (fetcher.Busy) Thread.Sleep(3000); Settle(fetcher, ref has); } return 0;
    }

    /// <summary>Puts a fetched version in place if one waits and the game doesn't run.</summary>
    static bool Settle(Fetcher fetcher, ref Listing has)
    {
        if (fetcher.Waiting is not { } next || fetcher.Busy) return false;
        try { Shell.Whole(); if (!fetcher.Swap()) return false; has = next; Shell.Register(fetcher.Home, next, false); fetcher.Tell("This is the newest version."); Log.Say("Now " + next.Version); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Say("Not yet in place: " + e); return false; }        // it goes on at the next start
    }

    // ---------- the last time ----------

    static int AskRemove()
    {
        if (Dialog.Ask("Remove RS Rider?", "Your rider, your rides and your settings stay on this computer, in case you come back.", Dialog.Sign.Own, "Remove it") < 0) return 2;
        // nobody can delete a program that runs, so a copy does it
        string copy = Path.Combine(Path.GetTempPath(), $"RS Rider remove {Environment.ProcessId}.exe"); File.Copy(Environment.ProcessPath!, copy, true); var how = new ProcessStartInfo(copy); how.ArgumentList.Add("-remove-from"); how.ArgumentList.Add(s_here); if (Dialog.Quiet) how.ArgumentList.Add("-quiet"); Process.Start(how); return 0;
    }
    static int Remove(string home)
    {
        using var source = Source.Of(home); var fetcher = new Fetcher(home, source); if (Fetcher.Installed(home) == null) return 1;
        while (fetcher.Busy) if (Dialog.Ask("RS Rider is still running", "Close it first.", Dialog.Sign.Warning, "Go on") < 0) return 2; else Thread.Sleep(500);
        // the starter needs a moment to end
        for (int i = 0; File.Exists(Path.Combine(home, Fetcher.Starter)) && i < 50; i++) try { File.Delete(Path.Combine(home, Fetcher.Starter)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        File.Delete(Path.Combine(home, "source.txt")); Shell.Forget(); fetcher.Remove(); Log.Say("Removed from " + home); Say("RS Rider is gone. Goodbye!");
        // and the copy itself, once it has ended
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & del \"{Environment.ProcessPath}\"") { CreateNoWindow = true, UseShellExecute = false }); return 0;
    }
}
