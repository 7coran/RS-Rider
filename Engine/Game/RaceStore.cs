using System.Text.Json;
using Sapien.Courses;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>Keeps the races of one level in a file beside the game, for a host inside it, until accounts keep them.</summary>
sealed class RaceStore(string file, RaceGround ground)
{
    sealed record Time(long Who, int Thousandths, ulong Rules, int[]? Splits, byte[]? Ghost);
    sealed record Saved(int Id, long Maker, string Name, int Laps, ulong Rules, float[] Gates, Time[] Times, Time? Relay = null);
    int _version;

    public void Load()
    {
        try
        {
            if (File.Exists(file))
                foreach (var s in JsonSerializer.Deserialize<Saved[]>(File.ReadAllBytes(file)) ?? [])
                {
                    var gates = new Gate[s.Gates.Length / 6];
                    for (int i = 0; i < gates.Length; i++) { var g = s.Gates.AsSpan(i * 6); gates[i] = new() { Foot = new(g[0], g[1], g[2]), Yaw = g[3], HalfWidth = g[4], Height = g[5] }; }
                    var c = new Course { Id = s.Id, Maker = s.Maker, Name = s.Name, Laps = s.Laps, Rules = (Twist)s.Rules, Gates = gates };
                    var board = ground.Add(c, s.Times.Length > 0 ? s.Times.Select(t => new CourseTime { Who = t.Who, Thousandths = t.Thousandths, Rules = (Twist)t.Rules }) : null);
                    if (board == null) continue;
                    if (s.Relay is { } r) board.RestoreRelay(new() { Who = r.Who, Thousandths = r.Thousandths, Rules = (Twist)r.Rules });
                    foreach (var t in s.Times) ground.Keep(c.Id, t.Who, t.Ghost == null ? null : Ghost.Load(t.Ghost), t.Splits ?? []);
                }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // keep what cannot be read, play without it
            Console.WriteLine($"Races could not be read: {e.Message}");
            try { File.Move(file, file + ".unread", true); } catch (IOException) { }
        }
        _version = ground.Version;
    }

    /// <summary>Writes when something changed. The new file takes the old one's place only once it is whole.</summary>
    public void Save()
    {
        if (_version == ground.Version) return;
        _version = ground.Version;
        var all = ground.Boards.Where(b => b.Course.Maker != 0).Select(b => new Saved(b.Course.Id, b.Course.Maker, b.Course.Name, b.Course.Laps, (ulong)b.Course.Rules,
            [.. b.Course.Gates.SelectMany(g => new[] { g.Foot.X, g.Foot.Y, g.Foot.Z, g.Yaw, g.HalfWidth, g.Height })],
            [.. b.Times.Select(t => new Time(t.Who, t.Thousandths, (ulong)t.Rules, ground.SplitsOf(b.Course.Id, t.Who), ground.GhostOf(b.Course.Id, t.Who)?.Save()))],
            b.Relay.Thousandths > 0 ? new(b.Relay.Who, b.Relay.Thousandths, (ulong)b.Relay.Rules, null, null) : null)).ToArray();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllBytes(file + ".new", JsonSerializer.SerializeToUtf8Bytes(all));
            File.Move(file + ".new", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"Races could not be saved: {e.Message}"); }
    }
}
