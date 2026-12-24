namespace Rider.Game;

/// <summary>
/// What this copy of the game is, and what its starter (Fetch/Setup) is doing about a newer one. The starter runs beside the game and leaves a line in "update.txt" one folder
/// up; the game itself fetches nothing. A copy that came without the starter has no such line.
/// </summary>
sealed class Newer : Extra
{
    static string? Line(string file) { try { return File.Exists(file) && File.ReadLines(file).FirstOrDefault()?.Trim() is { Length: > 0 } line ? line : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    /// <summary>The day it was packed, and from what: "2026.12.24 4b31a93". Without it, somebody builds the game themselves.</summary>
    public static readonly string Version = Line(Path.Combine(AppContext.BaseDirectory, "version.txt")) ?? "of your own making";
    /// <summary>How it stands with a newer one, in a sentence, or null.</summary>
    public static string? Says { get; private set; }
    static string File1 => Path.Combine(AppContext.BaseDirectory, "..", "update.txt");
    double _next, _time; bool _told;

    public override void Frame(float dt)
    {
        if ((_time += dt) < _next) return; _next = _time + 5; Says = Line(File1);
        // once, and only in a ride: the page before it has enough to say
        if (!_told && S.Rides && !S.Play.JustRiding && Says is { } says && says.Contains("is ready")) { _told = true; S.Play.Put(says); }
    }
}
