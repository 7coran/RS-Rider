using System.Text.Json;
using Rider.Bike.Company;
using Rider.Rules;

namespace Rider.Game;

/// <summary>The best clean ride over one route, on wheels or on foot.</summary>
/// <param name="Way">Metres at every second second: the ghost.</param>
/// <param name="Hills">Seconds for each hill, by its place on the route.</param>
public sealed record Best(float Seconds, float Lap, float[] Way, DateTime Day, float[] Hills, float Length);
/// <summary>One finish, for the table of times. <paramref name="Place"/> is 0 outside races.</summary>
public sealed record Try(float Seconds, DateTime Day, int Place);
/// <summary>A route that waits. Its clock is gone, what was met and found stays.</summary>
public sealed record Paused(string Route, float Share, int Met, double Clock, int Found, bool OnFoot);

/// <summary>
/// Times, ghosts and the route that waits, in a file beside the save. Losing it costs a record, never a rider: finishes, medals and pay are in the save itself
/// (<see cref="Hero.Counts"/>: "route ID" finishes, "medal ID" 1 to 3, "route prizes").
/// </summary>
public sealed class RouteBook
{
    public sealed record File1(int Version, Dictionary<string, Best> Bests, Paused? Waits, int TodayDone, Dictionary<string, List<Try>>? Tries = null);
    public Dictionary<string, Best> Bests = []; public Paused? Waits;
    /// <summary>The day whose route was finished already.</summary>
    public int TodayDone;
    /// <summary>The best clean times over each route, the best first.</summary>
    public Dictionary<string, List<Try>> Tries = []; public const int Kept = 5;
    readonly string? _file;
    /// <summary>Seconds between two marks of a ghost.</summary>
    public const float Every = 2;

    public RouteBook(string? file)
    {
        _file = file;
        if (file == null || !File.Exists(file)) return;
        try { var f = JsonSerializer.Deserialize<File1>(File.ReadAllText(file))!; (Bests, Waits, TodayDone, Tries) = (f.Bests ?? [], f.Waits, f.TodayDone, f.Tries ?? []); }
        catch (Exception e) when (e is JsonException or NullReferenceException) { File.Move(file, file + ".damaged", true); }
    }
    public void Write()
    {
        if (_file == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
        File.WriteAllText(_file + ".new", JsonSerializer.Serialize(new File1(1, Bests, Waits, TodayDone, Tries))); File.Move(_file + ".new", _file, true);
    }
    /// <summary>Times are only held against each other over the same hills: on foot and on wheels, and for each share of them, apart.</summary>
    static string Key(Track t, bool onFoot) => t.Route.Id + (onFoot ? "/foot" : t.Share < 1 ? $"/{t.Share * 10:0}" : "");
    public Best? Of(Track t, bool onFoot) => Bests.GetValueOrDefault(Key(t, onFoot));
    public void Put(Track t, bool onFoot, Best b) => Bests[Key(t, onFoot)] = b;
    /// <summary>The rows of the table for one route. A best from before there was a table is its first row.</summary>
    public IReadOnlyList<Try> Table(Track t, bool onFoot) => Tries.TryGetValue(Key(t, onFoot), out var all) ? all : Of(t, onFoot) is { } b ? [new(b.Seconds, b.Day, 0)] : [];
    /// <returns>The row it took, from 1, or 0.</returns>
    public int Add(Track t, bool onFoot, Try one)
    {
        string key = Key(t, onFoot); if (!Tries.TryGetValue(key, out var all)) Tries[key] = all = [];
        all.Add(one); all.Sort((a, b) => a.Seconds.CompareTo(b.Seconds)); int at = all.IndexOf(one) + 1; if (all.Count > Kept) all.RemoveRange(Kept, all.Count - Kept); return at > Kept ? 0 : at;
    }
    /// <summary>The ghost, unless the road has changed since.</summary>
    public Ghost? Ghost(Track t, bool onFoot) => Of(t, onFoot) is { } b && MathF.Abs(b.Length - t.Length) < 5 && b.Way.Length > 2 ? new(b.Way.Select((m, i) => (i * Every, m)).Append((b.Seconds, b.Length))) : null;
}

/// <summary>What the medals of all routes together bring. Bronze counts one, silver two, gold three.</summary>
public static class RoutePrizes
{
    public static readonly (int Medals, string Item, int Count)[] List =
        [(3, "bell_cow", 1), (8, "scroll1", 1), (14, "flag_lantern", 1), (22, "scroll2", 1), (32, "cape_dots", 1), (44, "scroll3", 1), (60, "scroll3", 2), (75, "cape_yellow", 1)];
    public static int Medals(Hero h) => h.Counts.Where(c => c.Key.StartsWith("medal ")).Sum(c => c.Value);
    public static (int Medals, string Item, int Count)? Next(Hero h) { int k = h.Counts.GetValueOrDefault("route prizes"); return k < List.Length ? List[k] : null; }
}
