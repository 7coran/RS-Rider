using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Rider.Bike;
using Sapien.Core;
using Sapien.Engine;
using SDL;

namespace Rider.Game;

/// <summary>
/// What a game on a computer nobody of us has seen needs: a log, a plain word in a window of its own when it can't go on, and one file on the desktop with everything
/// somebody would ask for. The names of the person and of their folders never go into that file.
/// </summary>
public static class Report
{
    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "RS Rider");
    /// <summary>Where a second copy of the rider lies, away from the folder of the game: Windows has a place for saved games. Null when there is none.</summary>
    public static string? Afar => OperatingSystem.IsWindows() && SDL3.SDL_GetUserFolder(SDL_Folder.SDL_FOLDER_SAVEDGAMES) is { Length: > 0 } games && Directory.Exists(games) ? Path.Combine(games, "RS Rider") : null;
    /// <summary>A rider's file that was double-clicked. It comes in once, never again when the game starts itself anew.</summary>
    public static bool Brought(string arg) => arg.EndsWith(Rules.Keepsafe.Ending, StringComparison.OrdinalIgnoreCase);
    static string Logs => Path.Combine(Home, "Log");
    /// <summary>Whatever has to happen even when the game falls over: the trainer goes light.</summary>
    static Action? s_last;

    /// <summary>The game itself, with somebody to catch it.</summary>
    public static int Safely(string[] args, Func<string[], int> game)
    {
        // two at once would write the same files. One that starts the game again needs a moment to end
        using var only = new Mutex(false, "RS Rider " + Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(Home)))[..8]);
        try { if (!only.WaitOne(8000)) { Tell("RS Rider is already running." + (args.Any(Brought) ? " Close it first, then open the rider's file again." : "")); return 1; } } catch (AbandonedMutexException) { }
        // before the crash notes: after a lost card they start the game again and end this one on the spot
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Last();
        // an unseen program has no console, and Windows would open one for it
        CrashNote.Watch(Logs, true, [.. args.Where(a => !Brought(a))]); CrashNote.About = About;
        // programs that draw over games (OBS, RivaTuner) sit inside the driver and are the likeliest reason: this once without them
        if (CrashNote.Died) Environment.SetEnvironmentVariable("VK_LOADER_LAYERS_DISABLE", "~implicit~");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception fault) Say(fault); };
        try { return game(args); }
        catch (Rules.NewerSave e) { Log.Fail(e.Message); Last(); Tell(e.Message); return 1; }
        catch (CardUnfit e) { Log.Fail(e.Message); Last(); Tell(e.Message); return 1; }
        // a lost card starts the game again by itself (CrashNote), which only an uncaught fault does
        catch (Exception e) when (!CrashNote.Lost(e) || Start.Option(args, "-after-loss") == "3") { Last(); CrashNote.Keep(e); Say(e); return 1; }
    }
    public static void AtTheLast(Action does) => s_last = does;
    static void Last() { try { Interlocked.Exchange(ref s_last, null)?.Invoke(); } catch (Exception e) { Log.Warn("Not everything was put away: " + e.Message); } }

    static void Say(Exception e)
    {
        string? file = Save(null);
        Tell((CrashNote.Lost(e) ? "The graphics card's driver gave up, several times in a row. A newer driver often helps." : "RS Rider fell over: " + Plain(e.Message)) + "\n\nYour rider was saved less than a minute ago." + (file != null ? $"\n\nA report lies {Where(file)}: {Path.GetFileName(file)}. Please send it to whoever gave you the game." : ""));
    }

    /// <summary>For tests: where the words go instead of a window.</summary>
    public static Action<string>? Instead;
    static unsafe void Tell(string text) { if (Instead != null) Instead(text); else if (!SDL3.SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, "RS Rider", text, default)) Console.WriteLine(text); }

    /// <summary>The computer, in a few lines.</summary>
    static string About
    {
        get
        {
            string chip = "unknown"; try { if (OperatingSystem.IsWindows()) chip = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? chip; } catch (Exception e) when (e is IOException or System.Security.SecurityException) { }
            return $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}; {chip.Trim()}, {Environment.ProcessorCount} threads; {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20} MB of memory";
        }
    }

    static string? s_card; static double s_since; static int s_frames; static float s_slowest;
    /// <summary>The start of a ride's log: what draws, how large, and what the rider set.</summary>
    internal static void Begin(Gpu gpu, Person who) { s_card = gpu.Name; Log.Say($"{gpu.Name}, {gpu.Whole >> 20} MB, rays {gpu.Rays}, meshes {gpu.Mesh != null}. Draws {Renderer.DrawnWidth} by {Renderer.DrawnHeight} for {Renderer.Width} by {Renderer.Height}. {About}"); Log.Say("Set: " + JsonSerializer.Serialize(who with { Bike = new(), Kilograms = 0, Ftp = 0, Wants = who.Wants.Nameless })); }

    static readonly Dictionary<string, string> s_devices = [];
    /// <summary>Once a frame: the pace once a minute, and what the trainer's connection does whenever that changes.</summary>
    public static void Frame(float dt, Play play, bool riding)
    {
        s_frames++; s_since += dt; s_slowest = MathF.Max(s_slowest, dt);
        if (s_since >= 60)
        {
            var at = play.Riding.At; Log.Say(string.Create(CultureInfo.InvariantCulture, $"{s_frames / s_since:0} FPS, slowest frame {1 / s_slowest:0}, {Environment.WorkingSet >> 20} MB, {(riding ? $"{play.Game.Doing} at {at.X:0},{at.Z:0}, {play.Now.Watts:0} W, {play.Now.Cadence:0} rpm" : "first page")}")); (s_since, s_frames, s_slowest) = (0, 0, 0);
        }
        foreach (var d in play.Bike.Devices) { string now = $"{d.Stage}, can {d.Can}, {d.Words}, software {d.Firmware}"; if (s_devices.TryGetValue(d.Address, out var was) && was == now) continue; s_devices[d.Address] = now; Log.Say($"{d.Name}: {now}"); }
        if (play.Bike.Trouble is { } wrong && s_devices.GetValueOrDefault("") != wrong) Log.Warn(s_devices[""] = wrong);
    }

    /// <summary>The guided test of the trainer goes into the report as well, also into one that is saved after another start.</summary>
    public static void Keep(string test, bool written = true) { s_test = test; if (written) try { Directory.CreateDirectory(Home); File.WriteAllText(Test, Plain(test)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("The trainer test couldn't be written: " + e.Message); } }
    static string? s_test; static string Test => Path.Combine(Home, "trainer-test.txt");

    /// <summary>Where a report went, in words.</summary>
    public static string Where(string file) => Path.GetDirectoryName(file) == Home ? "in " + Home : "on your desktop";
    /// <summary>Everything in one file on the desktop, or beside the saved game when Windows guards the desktop. Its name, or null when it couldn't be written.</summary>
    public static string? Save(BikeLink? bike, string? into = null)
    {
        bike?.Note(""); if (into != null) return Write(into);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); return desktop != "" && Directory.Exists(desktop) && Write(desktop) is { } there ? there : Write(Home);
    }
    static string? Write(string into)
    {
        try
        {
            string file = Path.Combine(into, $"RS Rider report {DateTime.Now:yyyy-MM-dd HHmm}.zip"); File.Delete(file);
            using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
            void Put(string name, string text) { using var to = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open()); to.Write(Plain(text)); }
            Put("about.txt", $"RS Rider {Newer.Version}, {DateTime.Now:yyyy-MM-dd HH:mm}, running for {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMinutes:0} minutes\n{About}\nCard: {s_card}\n\nThe last lines:\n{string.Join("\n", Log.Last())}\n");
            if ((s_test ?? (File.Exists(Test) ? File.ReadAllText(Test) : null)) is { } test) Put("trainer-test.txt", test);
            // newest first; a file that is being written can still be read
            foreach (var (folder, most) in new[] { (Logs, 8), (Path.Combine(Home, "Bike"), 2) })
                if (Directory.Exists(folder)) foreach (var one in new DirectoryInfo(folder).GetFiles().Where(f => f.Extension is ".log" or ".txt").OrderByDescending(f => f.LastWriteTimeUtc).Take(most))
                { using var from = new StreamReader(new FileStream(one.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); Put(Path.GetFileName(folder) + "/" + one.Name, from.ReadToEnd()); }
            Log.Say("A report was saved"); return file;
        }
        catch (Exception e) { Log.Warn("No report: " + e.Message); return null; }
    }

    /// <summary>Without the names of the person, the computer and their folders.</summary>
    public static string Plain(string text)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (string s in new[] { home, home.Replace("\\", "\\\\"), home.Replace('\\', '/') }) if (s.Length > 3) text = text.Replace(s, "~", StringComparison.OrdinalIgnoreCase);
        foreach (string s in new[] { Environment.UserName, Environment.MachineName }) if (s.Length > 2) text = System.Text.RegularExpressions.Regex.Replace(text, $@"\b{System.Text.RegularExpressions.Regex.Escape(s)}\b", "~", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // a watch or a strap is often called after whoever wears it
        return System.Text.RegularExpressions.Regex.Replace(text, @"\b\p{L}+['\u2019]s\b(?= )", "~", System.Text.RegularExpressions.RegexOptions.None);
    }
}
