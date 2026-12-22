using System.Numerics;
using Sapien.Engine;
using Sapien.Loot;
using Stream = Sapien.Engine.Stream;

namespace Sapien.Game;

/// <summary>
/// The dungeon's finished models: the rooms as this run arranged them, and everything in them that changes while one plays. All of it is
/// known to the <see cref="Stream"/> from the start, once for every place and state; this only says which of them are to be seen.
/// </summary>
sealed class DungeonModels
{
    const string Parts = "dungeon/undercroft/parts/";

    /// <summary>What the kit made in two states, the second being open, out or gone off.</summary>
    static readonly string[] s_boxes = Enum.GetNames<RaidSource>();

    readonly DungeonPlace _place;
    readonly (Stream stream, int level) _from;
    /// <summary>For every container and place it may stand at: the first of two items, or -1.</summary>
    readonly int[][] _containers;
    /// <summary>The ways out in the layout's order, then the lever; -1 where the level names no model.</summary>
    readonly int[] _ways;
    readonly int[] _cords, _startles, _gates, _breaks;
    /// <summary>The flames of the lamps, each with its cord.</summary>
    readonly (int item, int cord)[] _flames;
    /// <summary>The colour and strength of every lamp of the layout.</summary>
    readonly Vector3[] _shine;
    readonly int[] _wentOff;
    int _startled;

    /// <summary>What the stream has to know beforehand, for <see cref="Stream.Part.More"/>, in the dungeon's own space.</summary>
    public static (string Model, Pose At)[] Wanted(DungeonPlace place)
    {
        var all = new List<(string, Pose)>();
        // the kit's things face away from where the engine looks
        void Both(string what, Vector3 at, float yaw)
        {
            var pose = Pose.Yaw(yaw + 180f, at - DungeonPlace.Origin);
            all.Add(($"{Parts}box_{what}_shut", pose)); all.Add(($"{Parts}box_{what}_open", pose));
        }
        foreach (var c in place.Layout.Containers) foreach (var p in c.Poses) Both(Box(c), RaidLayout.V(p), p.W);
        foreach (var (at, yaw) in place.Layout.Cords) Both("cord", at + Vector3.UnitY * 1.4f, yaw);
        foreach (var p in place.Level.Head.Places) if (p.Kind == "startle") Both(Word(p), p.At + DungeonPlace.Origin, p.Yaw);
        foreach (var (what, at, yaw) in Ways(place)) if (what != "") Both(what, at, yaw);
        return [.. all];
    }

    static string Box(RaidLayout.Container c) => s_boxes[(int)c.Spot.Source].ToLowerInvariant();
    static string Word(World.Place p) => p.Data!.Value.GetProperty("what").GetString()!.ToLowerInvariant();

    /// <summary>What stands at every way out and at the lever, "" where the level is older than these models. A door hangs on the wall nearby.</summary>
    static IEnumerable<(string What, Vector3 At, float Yaw)> Ways(DungeonPlace place)
    {
        var l = place.Layout;
        foreach (string name in l.Exits.Select(e => e.Name).Append(null!))
        {
            var p = place.Level.Head.Places.FirstOrDefault(p => name == null ? p.Kind == "lever" : p.Kind == "exit" && p.Name == name);
            if (p?.Data is not { } data || !data.TryGetProperty("model", out var m)) { yield return ("", default, 0f); continue; }
            var at = m.GetProperty("at");
            yield return (m.GetProperty("what").GetString()!, new Vector3(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle()) + DungeonPlace.Origin, m.GetProperty("yaw").GetSingle());
        }
    }

    public DungeonModels(DungeonPlace place, Stream stream, int level)
    {
        (_place, _from) = (place, (stream, level));
        var l = place.Layout;
        int next = stream.FirstMore(level);
        int Two() { next += 2; return next - 2; }
        _containers = [.. l.Containers.Select(c => c.Poses.Select(_ => Two()).ToArray())];
        _cords = [.. l.Cords.Select(_ => Two())];
        _startles = [.. l.Startles.Select(_ => Two())];
        _wentOff = new int[_startles.Length];
        _ways = [.. Ways(place).Select(w => w.What == "" ? -1 : Two())];
        var gates = stream.ItemsOf(level, "gate").ToArray();
        _gates = [.. l.Doors.Select(d => gates.Where(g => Vector3.Distance(g.At, d.At) < 1f).Select(g => g.Number).DefaultIfEmpty(-1).First())];
        // the kit's own order need not be the level's
        var breaks = stream.ItemsOf(level, DungeonPlace.Breaks).ToList();
        _breaks = [.. l.Breakables.Select(b => breaks.Where(i => Vector3.DistanceSquared(i.At, (b.Middle with { Y = b.Low.Y })) < 0.5f && Number(i.When) == b.Number).Select(i => i.Number).DefaultIfEmpty(-1).First())];
        // a lamp and its flame hang at the same place
        _flames = [.. stream.ItemsOf(level, "flame").Select(f => (f.Number, l.Lamps.MinBy(q => Vector3.DistanceSquared(q.At, f.At)).Cord))];
        var lamps = stream.LampsOf(level);
        _shine = [.. l.Lamps.Select(q => lamps.MinBy(k => Vector3.DistanceSquared(new(k.At), q.At)) is { } k ? new Vector3(k.Colour) * k.Power : default)];
    }

    static int Number(string when) => when is { Length: > 0 } && int.TryParse(when.AsSpan(when.LastIndexOf(':') + 1), out int n) ? n : 0;

    /// <summary>What lamp number <paramref name="lamp"/> of the layout gives.</summary>
    public Vector3 Shine(int lamp) => _shine[lamp];

    /// <summary>Whether any of it is to be seen; nothing of it is drawn while the player is in the city.</summary>
    public void Seen(bool on) => _from.stream.ShowLevel(_from.level, on);

    /// <summary>Everything the last picture asked for is there.</summary>
    public bool Ready => _from.stream.Settled;

    /// <summary>Another run.</summary>
    public void Arrange(IReadOnlySet<string> chosen) { _from.stream.Arrange(_from.level, chosen); Array.Clear(_wentOff); _startled = 0; }

    void Set(int first, bool there, bool open) { _from.stream.Show(first, there && !open); _from.stream.Show(first + 1, there && open); }

    /// <summary>Once a tick.</summary>
    public void Follow(in RaidScene run, in RaidGoods mine, int tick)
    {
        var l = _place.Layout;
        for (int i = 0; i < _containers.Length; i++)
        {
            bool there = l.IsThere(i, run.Seed), open = mine.SeenEmpty[i] || mine.OpenStash == i + 1;
            int stands = Array.IndexOf(l.Containers[i].Poses, l.Stands(i, run.Seed));
            for (int k = 0; k < _containers[i].Length; k++) Set(_containers[i][k], there && k == stands, open);
        }
        for (int i = 0; i < _cords.Length; i++) Set(_cords[i], true, run.IsOut(i));
        foreach (var (item, cord) in _flames) _from.stream.Show(item, !run.IsOut(cord));
        for (int i = 0; i < _gates.Length; i++) if (_gates[i] >= 0) _from.stream.Show(_gates[i], !run.IsOpen(i, tick));
        for (int i = 0; i < _breaks.Length; i++) if (_breaks[i] >= 0) _from.stream.Show(_breaks[i], !run.Broken.Has(i));
        // shut until the player knows better: how a way out looks from afar tells nobody anything
        float hour = run.Run(tick);
        for (int i = 0; i < _ways.Length; i++)
        {
            if (_ways[i] < 0) continue;
            bool lever = i == l.Exits.Length;
            Set(_ways[i], true, lever ? run.LeverRuns(tick) : mine.KnowsExit(i) && mine.IsExitOpen(i) && l.Exits[i].InTime(hour) && (!l.Exits[i].NeedsLever || run.LeverRuns(tick)));
        }
        if (run.StartledTick != _startled && (_startled = run.StartledTick) != 0 && run.Startled < _wentOff.Length) _wentOff[run.Startled] = _startled;
        for (int i = 0; i < _startles.Length; i++) Set(_startles[i], true, _wentOff[i] != 0 && tick < _wentOff[i] + l.Startles[i].Rest * 60f);
    }
}
