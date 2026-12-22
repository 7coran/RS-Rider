using System.Reflection;
using System.Runtime.Loader;
using Rider.Bike.Network;
using Rider.Bike.Signals;

namespace Rider.Bike;

/// <summary>All the ways this computer has to reach a bike. Bluetooth is in a file of its own beside the program, so the game itself runs anywhere.</summary>
public static class Radios
{
    public static IRadio[] All()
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
