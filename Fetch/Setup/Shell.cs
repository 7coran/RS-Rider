using System.Runtime.InteropServices;
using Microsoft.Win32;
using Rider.Fetch;

namespace Rider.Setup;

/// <summary>What Windows is told about the game, all of it for this person only, so that nobody needs an administrator: the start menu, the desktop, the list of programs and what a .rider file is.</summary>
static unsafe class Shell
{
    const string Programs = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\RS Rider", Ending = @"Software\Classes\.rider", Kind = @"Software\Classes\RSRider.Character";
    [DllImport("ole32", ExactSpelling = true)] static extern int CoInitializeEx(nint reserved, uint how);
    [DllImport("ole32", ExactSpelling = true)] static extern int CoCreateInstance(Guid* what, nint outer, uint where, Guid* as_, void*** made);
    [DllImport("shell32", ExactSpelling = true)] static extern void SHChangeNotify(int what, uint flags, nint a, nint b);
    [StructLayout(LayoutKind.Sequential)] struct Browse { public nint Owner, Root; public char* Name, Title; public uint Flags; public nint Callback, Data; public int Image; }
    [DllImport("shell32", ExactSpelling = true)] static extern nint SHBrowseForFolderW(Browse* how);
    [DllImport("shell32", ExactSpelling = true)] static extern int SHGetPathFromIDListW(nint list, char* path);
    [DllImport("ole32", ExactSpelling = true)] static extern void CoTaskMemFree(nint what);

    static string[] Links => [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RS Rider.lnk"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "RS Rider.lnk")];

    /// <summary>Where it was installed the last time, or null.</summary>
    public static string? Installed { get { try { return Registry.CurrentUser.OpenSubKey(Programs)?.GetValue("InstallLocation") as string is { Length: > 0 } at && Directory.Exists(at) ? at : null; } catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; } } }

    /// <summary>The version Windows lists for the copy in this folder, or null when it lists none or another one.</summary>
    public static string? Listed(string home) => Installed is { } at && Path.GetFullPath(at).TrimEnd('\\').Equals(Path.GetFullPath(home).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? Registry.CurrentUser.OpenSubKey(Programs)?.GetValue("DisplayVersion") as string : null;

    /// <summary>Loads every part of this program now. They lie inside its own file and are read when first needed, and after an update another file has its name.</summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "What was trimmed away isn't needed either")]
    public static void Whole()
    {
        var seen = new HashSet<string>(); var next = new Queue<System.Reflection.Assembly>([typeof(Shell).Assembly]);
        while (next.TryDequeue(out var one)) foreach (var name in one.GetReferencedAssemblies()) if (seen.Add(name.Name!)) try { next.Enqueue(System.Reflection.Assembly.Load(name)); } catch (Exception e) when (e is IOException or BadImageFormatException) { }
    }

    /// <param name="first">The first time. Later nobody gets back a shortcut that they threw away.</param>
    public static void Register(string home, Listing list, bool first)
    {
        string starter = Path.Combine(home, Fetcher.Starter);
        using (var key = Registry.CurrentUser.CreateSubKey(Programs))
        {
            key.SetValue("DisplayName", "RS Rider"); key.SetValue("DisplayVersion", list.Version); key.SetValue("DisplayIcon", starter); key.SetValue("InstallLocation", home); key.SetValue("Publisher", "A fan game"); key.SetValue("UninstallString", $"\"{starter}\" -remove");
            key.SetValue("ModifyPath", $"\"{starter}\" -repair"); key.SetValue("EstimatedSize", (int)(list.Files.Sum(f => f.Size) >> 10), RegistryValueKind.DWord);
        }
        using (var key = Registry.CurrentUser.CreateSubKey(Ending)) key.SetValue("", "RSRider.Character");
        using (var key = Registry.CurrentUser.CreateSubKey(Kind)) { key.SetValue("", "RS Rider character"); using var icon = key.CreateSubKey("DefaultIcon"); icon.SetValue("", starter); using var open = key.CreateSubKey(@"shell\open\command"); open.SetValue("", $"\"{starter}\" \"%1\""); }
        SHChangeNotify(0x08000000, 0, 0, 0);
        if (first) foreach (string link in Links) try { Link(link, starter, home); } catch (Exception e) when (e is IOException or COMException or UnauthorizedAccessException) { Log.Say($"No shortcut at {link}: {e.Message}"); }
    }

    public static void Forget()
    {
        foreach (string link in Links) try { File.Delete(link); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (string key in new[] { Programs, Ending, Kind }) Registry.CurrentUser.DeleteSubKeyTree(key, false); SHChangeNotify(0x08000000, 0, 0, 0);
    }

    /// <summary>A shortcut, through the shell's own object. By hand, since a trimmed program has no COM of its own.</summary>
    static void Link(string file, string to, string folder)
    {
        CoInitializeEx(0, 2); Guid shell = new("00021401-0000-0000-C000-000000000046"), link = new("000214F9-0000-0000-C000-000000000046"), persist = new("0000010b-0000-0000-C000-000000000046"); void** made; void** save;
        static void Must(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        Must(CoCreateInstance(&shell, 0, 1, &link, (void***)&made)); void** it = made, can = *(void***)it;
        try
        {
            void Set(int which, string text) { fixed (char* t = text) Must(((delegate* unmanaged[Stdcall]<void*, char*, int>)can[which])(it, t)); }
            Set(20, to); Set(9, folder); Set(7, "Ride through Varrock"); Must(((delegate* unmanaged[Stdcall]<void*, char*, int, int>)can[17])(it, Pinned(to), 0));
            Must(((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)can[0])(it, &persist, (void**)&save)); void** also = *(void***)save;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!); try { fixed (char* f = file) Must(((delegate* unmanaged[Stdcall]<void*, char*, int, int>)also[6])(save, f, 1)); } finally { ((delegate* unmanaged[Stdcall]<void*, uint>)also[2])(save); }
        }
        finally { ((delegate* unmanaged[Stdcall]<void*, uint>)can[2])(it); }
    }
    static char* Pinned(string s) => (char*)Marshal.StringToHGlobalUni(s);        // once per link, and the program ends soon

    /// <summary>Another place for the game, or null.</summary>
    public static string? Folder()
    {
        CoInitializeEx(0, 2); char* path = stackalloc char[1024]; fixed (char* title = "Where should RS Rider go? It makes a folder of its own there.")
        {
            var how = new Browse { Name = path, Title = title, Flags = 0x51 }; nint list = SHBrowseForFolderW(&how); if (list == 0) return null; bool good = SHGetPathFromIDListW(list, path) != 0; CoTaskMemFree(list); if (!good) return null;
        }
        string at = new(path); return Path.GetFileName(at.TrimEnd('\\')).Equals("RS Rider", StringComparison.OrdinalIgnoreCase) ? at : Path.Combine(at, "RS Rider");
    }
}
