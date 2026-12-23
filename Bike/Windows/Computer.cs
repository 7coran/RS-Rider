using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Rider.Bike.Windows;

/// <summary>What the game would have to run on: Windows, processor, memory, graphics card and screen. No names, no numbers that belong to one computer.</summary>
static class Computer
{
    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] static extern int GetDeviceCaps(nint dc, int what);

    public static IEnumerable<string> Lines()
    {
        yield return "Windows " + Environment.OSVersion.Version;
        yield return $"Processor: {Try(() => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)}, {Environment.ProcessorCount} threads";
        yield return $"Memory: {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1e9:0} GB";
        foreach (var card in Cards()) yield return "Graphics: " + card;
        yield return "Screen: " + Try(() => { var dc = GetDC(0); try { return $"{GetDeviceCaps(dc, 118)} x {GetDeviceCaps(dc, 117)}, {GetDeviceCaps(dc, 116)} Hz"; } finally { ReleaseDC(0, dc); } }); // the real size, whatever the scaling
    }

    static List<string> Cards()
    {
        var all = new List<string>();
        try
        {
            using var kind = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var n in kind?.GetSubKeyNames() ?? [])
                try
                {
                    if (!n.All(char.IsAsciiDigit)) continue;
                    using var k = kind!.OpenSubKey(n); if (k?.GetValue("DriverDesc") is not string name) continue;
                    var bytes = k.GetValue("HardwareInformation.qwMemorySize") is long m ? m : 0;
                    all.Add($"{name}{(bytes > 0 ? $", {bytes / 1073741824.0:0.#} GB" : "")}, driver {k.GetValue("DriverVersion")}");
                }
                catch (System.Security.SecurityException) { }
        }
        catch (Exception) { }
        if (all.Count == 0) all.Add("unknown");
        return all;
    }
    static string Try(Func<string?> f) { try { return f()?.Trim() ?? "unknown"; } catch (Exception) { return "unknown"; } }
}
