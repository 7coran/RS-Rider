using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Sapien.Core;

/// <summary>The graphics card went away: its driver was replaced or gave up, or the computer slept. Nothing made on it can be used again.</summary>
public sealed class CardLost(string what) : Exception("The graphics card was lost: " + what);

/// <summary>
/// What there is to know when the program dies: one text file, on this computer only, with the fault, the machine and the last lines of the log.
/// A fault inside a driver ends the program without any of its code running again; then the mark left at the start is still there the next time, and the
/// log of that run is kept as the note.
/// </summary>
public static class CrashNote
{
    const int Most = 20, Again = 3;
    static string _folder = "", _mark = "";
    static int _written;
    /// <summary>The run before this one ended without a word, as only a driver or something inside it does.</summary>
    public static bool Died { get; private set; }

    /// <summary>More about this run, such as the card and the level: added to while things are found out.</summary>
    public static string About = "";

    /// <param name="folder">Where notes and the log go.</param>
    /// <param name="restart">Start the program again when the card was lost, at most three times one after the other.</param>
    public static void Watch(string folder, bool restart, string[] args)
    {
        try
        {
            Directory.CreateDirectory(_folder = Path.GetFullPath(folder));
            string log = Path.Combine(_folder, "game.log");
            _mark = Path.Combine(_folder, "running");
            bool died = Died = File.Exists(_mark) && File.Exists(log);
            if (died) File.Copy(log, Path.Combine(_folder, Name("silent")), true);
            File.WriteAllText(_mark, "");
            foreach (string old in Directory.GetFiles(_folder, "crash_*.txt").OrderDescending().Skip(Most)) File.Delete(old);
            Log.Open(log);
            if (died) Log.Warn("The last run ended without a word; its log is kept as a crash note");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("No crash notes: " + e.Message); }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Done();
        // asked before anything is taken down, on whichever thread it happened
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (Interlocked.Exchange(ref _written, 1) != 0) return;
            var fault = e.ExceptionObject as Exception;
            Write(fault);
            int before = Array.IndexOf(args, "-after-loss") is var i and >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int n) ? n : 0;
            if (!restart || before >= Again || !Lost(fault) || Environment.ProcessPath is not { } program || Path.GetFileNameWithoutExtension(program) == "dotnet") return;
            var start = new ProcessStartInfo(program);
            for (int k = 0; k < args.Length; k++) if (args[k] == "-after-loss") k++; else start.ArgumentList.Add(args[k]);
            start.ArgumentList.Add("-after-loss"); start.ArgumentList.Add((before + 1).ToString());
            try { Process.Start(start); } catch (Exception no) { Console.WriteLine("Could not start again: " + no.Message); }
            // taking things down on a lost card can hang for good
            Process.GetCurrentProcess().Kill();
        };
    }

    static void Done() { try { if (_mark != "") File.Delete(_mark); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    public static bool Lost(Exception? e) { for (; e != null; e = e.InnerException) if (e is CardLost) return true; return false; }

    static string Name(string kind) => $"crash_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{kind}.txt";

    /// <summary>The same note for a fault that somebody caught.</summary>
    public static void Keep(Exception fault) { if (Interlocked.Exchange(ref _written, 1) == 0) Write(fault); }

    static void Write(Exception? fault)
    {
        try
        {
            string file = Path.Combine(_folder, Name(Lost(fault) ? "card" : "fault"));
            var memory = GC.GetGCMemoryInfo();
            File.WriteAllLines(file, [
                $"{Assembly.GetEntryAssembly()?.GetName().Name} {Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}, {DateTime.UtcNow:u}, after {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMinutes:0.0} minutes",
                $"{RuntimeInformation.OSDescription}, {Environment.ProcessorCount} threads, {memory.TotalAvailableMemoryBytes >> 20} MB, of which this program {Environment.WorkingSet >> 20}",
                About, "", fault?.ToString() ?? "No fault was handed over", "", "The last of the log:", .. Log.Last()]);
            Console.WriteLine("Crash note: " + file);
            Done();
        }
        catch (Exception e) { Console.WriteLine("No crash note: " + e.Message); }
    }
}
