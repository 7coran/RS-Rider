using System.Reflection;
using System.Runtime.Loader;
using Rider.Bike.Network;
using Rider.Bike.Signals;

namespace Rider.Bike;

/// <summary>All the ways this computer has to reach a bike. Bluetooth is in a file of its own beside the program, so the game itself runs anywhere.</summary>
public static class Radios
{
    /// <param name="diary">A folder for what the devices say and are told: this ride's and the one before it, so that a fault on a bike nobody here has can be understood. Nothing leaves the computer.</param>
    public static IRadio[] All(string? diary = null)
    {
        var all = Every(); if (diary == null) return all;
        try
        {
            Directory.CreateDirectory(diary); var now = Path.Combine(diary, "bike.txt"); if (File.Exists(now)) File.Move(now, Path.Combine(diary, "bike before.txt"), true);
            var to = TextWriter.Synchronized(new Short(now)); to.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm}\t{Environment.OSVersion.Version}");
            foreach (var r in all) if (((r as Missing)?.Raw ?? r.Trouble) is { } t) to.WriteLine("trouble\t" + t);
            return [.. all.Select(r => new Tape(r, to))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return all; }
    }

    /// <summary>Which ways to reach a bike this computer has and what is around, for eight seconds; connects to nothing. Returns 1 when a part of the program is missing or broken, not when there is no Bluetooth.</summary>
    public static int Look(TextWriter to)
    {
        var all = Every(); var bad = 0; foreach (var r in all) r.Scan(true);
        Thread.Sleep(8000);
        foreach (var r in all)
        {
            if (r is Missing) bad = 1;
            to.WriteLine($"{r.Prefix} {(r as Missing)?.Raw ?? r.Trouble ?? "works"}"); var seen = new HashSet<string>(); while (r.TryFound(out var f)) if (f.Name != "" && seen.Add(f.Address)) to.WriteLine($"  {f.Name}  {f.Signal} dBm");
            r.Dispose();
        }
        return bad;
    }

    /// <summary>Adds to the file every two seconds and closes it again, so that a report can read it at any time. Stops at ten megabytes, about ten hours, and neither a full disk nor a locked file ever stops a ride.</summary>
    sealed class Short(string file) : TextWriter
    {
        readonly System.Text.StringBuilder waiting = new(); long left = 10 << 20, wrote = Environment.TickCount64;
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
        public override void WriteLine(string? line) { if (left <= 0) return; left -= line?.Length ?? 0; waiting.Append(line).Append('\n'); if (Environment.TickCount64 - wrote > 2000) Flush(); }
        public override void Flush()
        {
            wrote = Environment.TickCount64;
            try { File.AppendAllText(file, waiting.ToString()); waiting.Clear(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (waiting.Length > 1 << 20) left = 0; } // somebody reads it just now: next time
        }
    }

    static IRadio[] Every()
    {
        var all = new List<IRadio>(); IRadio? blue = null;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            try
            {
                var file = Path.Combine(AppContext.BaseDirectory, "Rider.Bike.Windows.dll");
                if (File.Exists(file))
                {
                    // its own helpers lie beside it and are not in the game's list of files
                    AssemblyLoadContext.Default.Resolving += Beside;
                    blue = (IRadio?)Activator.CreateInstance(AssemblyLoadContext.Default.LoadFromAssemblyPath(file).GetType("Rider.Bike.Windows.BlueRadio", true)!);
                }
            }
            catch (Exception e) { all.Add(new Missing(Without, "Bluetooth could not be started: " + (e.InnerException ?? e))); }
        if (blue != null) all.Add(blue); else if (all.Count == 0) all.Add(new Missing(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) ? "A part of the game is missing: Rider.Bike.Windows.dll. Unpack the game again." : "Bluetooth needs Windows 10 of 2020 or newer."));
        all.Add(new DirectRadio()); all.Add(new Ant.AntRadio());
        return [.. all];
    }
    static Assembly? Beside(AssemblyLoadContext c, AssemblyName n) { var f = Path.Combine(AppContext.BaseDirectory, n.Name + ".dll"); return File.Exists(f) ? c.LoadFromAssemblyPath(f) : null; }

    const string Without = "Bluetooth is off or missing on this computer. Switch it on in the Windows settings and start the game again, or play with the keyboard.";
    /// <param name="raw">What Windows said about it, for the report and never for the rider.</param>
    sealed class Missing(string why, string? raw = null) : IRadio
    {
        public string? Raw => raw;
        public string? Trouble => why;
        public void Scan(bool on) { }
        public bool TryFound(out Found found) { found = null!; return false; }
        public Task<ILink> Open(string address, CancellationToken stop) => Task.FromException<ILink>(new IOException(why));
        public void Dispose() { }
    }
}
