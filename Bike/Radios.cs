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
            var to = TextWriter.Synchronized(new Short(new StreamWriter(now) { AutoFlush = true })); to.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm}\t{Environment.OSVersion.Version}");
            foreach (var r in all) if (r.Trouble is { } t) to.WriteLine("trouble\t" + t);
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
            to.WriteLine($"{r.Prefix} {r.Trouble ?? "works"}"); var seen = new HashSet<string>(); while (r.TryFound(out var f)) if (f.Name != "" && seen.Add(f.Address)) to.WriteLine($"  {f.Name}  {f.Signal} dBm");
            r.Dispose();
        }
        return bad;
    }

    /// <summary>Stops writing at ten megabytes, about ten hours, and never lets a full disk stop a ride.</summary>
    sealed class Short(TextWriter to) : TextWriter
    {
        long left = 10 << 20;
        public override System.Text.Encoding Encoding => to.Encoding;
        public override void WriteLine(string? line) { if (left <= 0) return; left -= line?.Length ?? 0; try { to.WriteLine(line); } catch (IOException) { left = 0; } }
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
            catch (Exception e) { all.Add(new Missing("Bluetooth could not be started: " + (e.InnerException ?? e).Message)); }
        if (blue != null) all.Add(blue); else if (all.Count == 0) all.Add(new Missing("Bluetooth is only available on Windows 10 and later, with Rider.Bike.Windows.dll beside the game."));
        all.Add(new DirectRadio()); all.Add(new Ant.AntRadio());
        return [.. all];
    }
    static Assembly? Beside(AssemblyLoadContext c, AssemblyName n) { var f = Path.Combine(AppContext.BaseDirectory, n.Name + ".dll"); return File.Exists(f) ? c.LoadFromAssemblyPath(f) : null; }

    sealed class Missing(string why) : IRadio
    {
        public string? Trouble => why;
        public void Scan(bool on) { }
        public bool TryFound(out Found found) { found = null!; return false; }
        public Task<ILink> Open(string address, CancellationToken stop) => Task.FromException<ILink>(new IOException(why));
        public void Dispose() { }
    }
}
