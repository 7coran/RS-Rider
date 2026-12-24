namespace Rider.Setup;

/// <summary>What happened, in the folder that "Save a report" in the game looks through.</summary>
static class Log
{
    static readonly string s_file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RS Rider", "Log", "setup.log"); static readonly Lock s_one = new();
    public static void Say(string line)
    {
        lock (s_one) try { Directory.CreateDirectory(Path.GetDirectoryName(s_file)!); if (new FileInfo(s_file) is { Exists: true, Length: > 200_000 }) File.Move(s_file, s_file + ".old", true); File.AppendAllText(s_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
