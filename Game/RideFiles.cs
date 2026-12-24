using System.Diagnostics;
using Sapien.Core;

namespace Rider.Game;

/// <summary>
/// Hands the rider the activity files of their rides (.fit), in a folder they can find, to upload by hand wherever they like. The game's own files stay where they are.
/// </summary>
public static class RideFiles
{
    const string Ours = "RS Rider rides";
    /// <summary>For trials: this instead of the player's Documents.</summary>
    public static string? Under;
    static string Documents => Under ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    /// <summary>Where they go when nobody says otherwise.</summary>
    public static string Folder => Path.Combine(Documents != "" ? Documents : Home, Ours);

    /// <summary>Copies the named files to a folder, the rider's Documents if none is given. What to say about it in one line, and the folder, or null when nothing is there.</summary>
    public static (string Said, string? Folder) Save(string ridesFolder, IReadOnlyList<string> names, string? to = null)
    {
        if (names.Count == 0) return ("There is no ride to save.", null);
        if (!names.All(Plain)) return ("That is not the name of a ride's file.", null);
        string where;
        if (string.IsNullOrEmpty(to))
        {
            if (Documents == "" && Home == "") return ("Couldn't be saved: there is no Documents folder.", null);
            where = (Documents != "" ? "Documents" : "your own folder") + ", " + Ours; to = Folder;
        }
        else { where = Path.GetFileName(Path.TrimEndingDirectorySeparator(to)); where = where.Length is 0 or > 32 ? "the folder you chose" : where; }

        int there = 0, gone = 0;
        try
        {
            foreach (string name in names)
            {
                string from = Path.Combine(ridesFolder, name); if (!File.Exists(from)) { gone++; continue; }
                Directory.CreateDirectory(to); Copy(File.ReadAllBytes(from), Path.Combine(to, name)); there++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("A ride's file couldn't be saved: " + e.Message);
            return ((there > 0 ? $"Only {there} of {names.Count} saved: " : "Couldn't be saved: ") + Why(e), there > 0 ? to : null);
        }
        if (there == 0) return (gone == 1 ? "The file of this ride is gone." : "The files of these rides are gone.", null);
        return (gone > 0 ? $"{there} saved in {where}. {gone} {(gone == 1 ? "is" : "are")} gone." : $"Saved in {where}.", to);
    }

    /// <summary>A name and nothing else, on any system: no folder, no drive.</summary>
    static bool Plain(string name) => !string.IsNullOrWhiteSpace(name) && name is not ("." or "..") && name.IndexOfAny(['/', '\\', ':']) < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>All of it or nothing: written beside its place first, then moved there.</summary>
    static void Copy(byte[] all, string file)
    {
        if (File.Exists(file) && new FileInfo(file).Length == all.Length && File.ReadAllBytes(file).AsSpan().SequenceEqual(all)) return;
        string half = file + ".part";
        try { File.WriteAllBytes(half, all); File.Move(half, file, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { try { File.Delete(half); } catch (Exception f) when (f is IOException or UnauthorizedAccessException) { } throw; }
    }

    /// <summary>Windows and Linux each have their own numbers for what went wrong.</summary>
    static string Why(Exception e) => (e, OperatingSystem.IsWindows() ? e.HResult & 0xFFFF : e.HResult) switch
    {
        (UnauthorizedAccessException, _) => "the folder can't be written to.",
        (_, 112 or 39) when OperatingSystem.IsWindows() => "the disk is full.",
        (_, 32 or 33) when OperatingSystem.IsWindows() => "another program has it open.",
        (_, 28 or 122) when !OperatingSystem.IsWindows() => "the disk is full.",
        (_, 30) when !OperatingSystem.IsWindows() => "the folder can't be written to.",
        _ => "something is in its place or the disk failed.",
    };

    /// <summary>Opens a folder in the system's file manager. Whether it opens or not, the game goes on.</summary>
    public static void Show(string folder) => Task.Run(() =>
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            var how = new ProcessStartInfo(OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") : "xdg-open") { UseShellExecute = false };
            how.ArgumentList.Add(Path.GetFullPath(folder)); using var _ = Process.Start(how);
        }
        catch (Exception e) { Log.Warn("The folder couldn't be opened: " + e.Message); }
    });
}
