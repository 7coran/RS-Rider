namespace Sapien.Core;

/// <summary>
/// One line for each thing worth knowing, on screen and in a file. Never throws, and never waits for the disk in the caller's time:
/// a thread of its own writes. The last lines are kept for the crash note.
/// </summary>
public static class Log
{
    const int Kept = 200;
    static readonly Lock _lock = new();
    static readonly Queue<string> _last = new();
    static readonly System.Collections.Concurrent.BlockingCollection<string> _waiting = new(4096);
    static StreamWriter? _file;

    /// <summary>Starts a file and keeps the one before as NAME.before.log.</summary>
    public static void Open(string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            if (File.Exists(file)) File.Move(file, Path.ChangeExtension(file, ".before.log"), true);
            _file = new(file) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine("No log file: " + e.Message); return; }
        new Thread(() => { foreach (string line in _waiting.GetConsumingEnumerable()) try { _file.WriteLine(line); } catch (IOException) { return; } }) { IsBackground = true, Name = "log" }.Start();
    }

    public static void Say(string text) => Add(text, "");
    public static void Warn(string text) => Add(text, "warning: ");
    public static void Fail(string text) => Add(text, "ERROR: ");

    static void Add(string text, string kind)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff} {kind}{text}";
        lock (_lock) { _last.Enqueue(line); if (_last.Count > Kept) _last.Dequeue(); }
        Console.WriteLine(kind + text);
        if (_file != null) _waiting.TryAdd(line);
    }

    public static string[] Last() { lock (_lock) return [.. _last]; }
}
