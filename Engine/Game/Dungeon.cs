using System.Numerics;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// An extraction dungeon as its files describe it (<see cref="DungeonFile"/>), for server and player alike: the level, what the rules
/// make of it, and its ground in every arrangement of its rooms, loaded in the background when a run asks for one.
/// </summary>
sealed class DungeonPlace : IDisposable
{
    /// <summary>Where a dungeon's own zero lies: under the city, out of everybody's sight and reach.</summary>
    public static readonly Vector3 Origin = new(0f, -180f, 0f);
    /// <summary>Everything below this height is the dungeon.</summary>
    public const float Ceiling = -120f;
    const int Kept = 3;

    public readonly Level Level;
    public readonly RaidLayout Layout;
    public readonly DungeonPlan Plan;
    readonly List<(int seed, Task<LevelSolids> ground)> _grounds = [];

    /// <param name="city">The level it lies under, with a place for the way in; <paramref name="above"/> is its ground.</param>
    DungeonPlace(string file, Level city, ISolids above)
    {
        Level = new Level(file + ".level");
        Plan = DungeonFile.ReadPlan(file + ".plan.json");
        Layout = RaidLayout.From(Level.Head.Places, Origin);
        Layout.Breakables = [.. Level.Head.Buildings.Where(b => b.Kind == Breaks).Take(BrokenBits.Most).Select(Breakable)];
        var gate = city.Place("The Undercroft") ?? throw new InvalidDataException("The city has no way into the undercroft");
        float yaw = gate.Yaw;
        Vector3 On(float right, float ahead) => Realm.On(above, gate.At, yaw, right, ahead);
        (Layout.Gate, Layout.Outside, Layout.OutsideYaw, Layout.Locker) = (gate.At, On(0f, 5f) + Vector3.UnitY * 0.1f, yaw, On(s_locker.X, s_locker.Y));
        Layout.Givers = [.. s_quay.Select(g => On(g.Right, g.Ahead))];
    }

    // On the quay, metres to the right of the gate as one leaves it and ahead of it: the Locker under the left statue, the sexton with her coffins under
    // the right one, the canon at her desk, the founder and the boatman at the water's edge. Turn: away from where the gate looks, 90 is to the right.
    // Blender/envpipe/raid/kit/quay.py sets their things round these spots, DungeonQuay.cs makes them solid.
    static readonly Vector2 s_locker = new(-9.9f, 1.2f);
    static readonly (float Right, float Ahead, float Turn)[] s_quay = [(9.9f, 2f, -20f), (7.4f, 7.1f, -110f), (-7.6f, 6.3f, 100f), (5.7f, 4.1f, -70f)];
    /// <summary>Which way one of the four looks while nobody is near.</summary>
    public static float GiverYaw(RaidLayout layout, int giver) => layout.OutsideYaw + s_quay[giver].Turn;

    /// <summary>The kind of things in the level's file that break.</summary>
    public const string Breaks = "breaks";

    RaidLayout.Breakable Breakable(Building b)
    {
        int cut = b.When.LastIndexOf(':');
        bool Is(string what) => b.Name.EndsWith(what, StringComparison.Ordinal);
        var half = new Vector3(b.Size.X / 2f, 0f, b.Size.Z / 2f);
        return new()
        {
            Low = b.At + Origin - half, High = b.At + Origin + half + Vector3.UnitY * b.Size.Y,
            Room = cut < 0 ? -1 : Array.FindIndex(Layout.Rooms, r => r.Name == b.When[..cut]), Number = cut < 0 ? 0 : int.Parse(b.When.AsSpan(cut + 1)),
            Of = Is("_candlestand") ? RaidLayout.Stuff.Iron : Is("_crates") || Is("_barrels") || Is("_pew") ? RaidLayout.Stuff.Wood : RaidLayout.Stuff.Clay,
            Barrel = Is("_barrels"),
            Holds = Is("_crates") || Is("_barrels"),
        };
    }

    /// <summary>The dungeon among the game's data, or null where there is none.</summary>
    public static DungeonPlace? Find(string data, Level city, ISolids above, string name = "Undercroft")
    {
        string file = Path.Combine(data, "levels", name);
        return File.Exists(file + ".level") && File.Exists(file + ".plan.json") && city.Place("The Undercroft") != null ? new(file, city, above) : null;
    }

    /// <summary>The arrangement of every room in the run with this seed, from 1.</summary>
    public int[] Arrangement(int seed)
    {
        var n = new int[Layout.Rooms.Length];
        for (int i = 0; i < n.Length; i++) n[i] = Layout.ArrangementOf(seed, i);
        return n;
    }

    /// <summary>What stands only in some runs and stands in this one ("Library:2").</summary>
    public HashSet<string> Chosen(int seed)
    {
        var chosen = new HashSet<string>();
        for (int i = 0; i < Layout.Rooms.Length; i++) chosen.Add($"{Layout.Rooms[i].Name}:{Layout.ArrangementOf(seed, i)}");
        return chosen;
    }

    /// <summary>Its ground in the run with this seed. The last few stay in memory; server and player share them.</summary>
    public Task<LevelSolids> Ground(int seed)
    {
        lock (_grounds)
        {
            foreach (var g in _grounds) if (g.seed == seed) return g.ground;
            var made = Task.Run(() => { var s = new LevelSolids(Level, 1, Chosen(seed), Breaks); s.LoadAll(); return s; });
            _grounds.Add((seed, made));
            if (_grounds.Count > Kept) { _grounds[0].ground.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion); _grounds.RemoveAt(0); }
            return made;
        }
    }

    public void Dispose()
    {
        foreach (var (_, g) in _grounds) { g.Wait(); g.Result.Dispose(); }
        Level.Dispose();
    }
}

/// <summary>
/// The city above and the dungeon under it as one world to bump into. The dungeon follows its shared facts: which run it is, which
/// locked doors are open. Server and player each have their own, because a player's lies a few ticks ahead.
/// </summary>
sealed class TwoGrounds : ISolids, IDisposable
{
    /// <summary>The run's ground, once it is there.</summary>
    sealed class Now : ISolids
    {
        public LevelSolids? Is;
        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) { hit = default; return Volatile.Read(ref Is) is { } g && g.Cast(a, b, radius, way, far, out hit); }
        public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) { hit = default; return Volatile.Read(ref Is) is { } g && g.Ray(from, way, far, out hit); }
        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => Volatile.Read(ref Is)?.Overlap(a, b, radius, into) ?? 0;
        public bool Ready(Vector3 at, float around) => Volatile.Read(ref Is)?.Ready(at, around) ?? false;
    }

    readonly DungeonQuay _above;
    /// <summary>The city alone.</summary>
    public readonly ISolids Above;
    readonly DungeonPlace _place;
    readonly Now _now = new();
    readonly MovingSolids _below;
    Task<LevelSolids>? _coming;
    int? _seed;

    /// <summary>The dungeon alone, in its own coordinates.</summary>
    public ISolids Below => _below;
    /// <summary>The three ways of a guild's expedition, far to the side of the dungeon.</summary>
    public readonly DepthsGround Depths = new();

    public TwoGrounds(ISolids above, DungeonPlace place)
    {
        (Above, _above, _place) = (above, new(above, place.Layout.Gate, place.Layout.OutsideYaw), place);
        _below = new(_now);
        foreach (var d in place.Layout.Doors) _below.Add([Slab(d.Low - DungeonPlace.Origin, d.High - DungeonPlace.Origin)], Vector3.Zero, 0f);
        _breaks = _place.Layout.Doors.Length;
        foreach (var b in place.Layout.Breakables) _below.Add([Slab(b.Low - DungeonPlace.Origin, b.High - DungeonPlace.Origin)], Vector3.Zero, 0f, false, true);
    }

    /// <summary>The number of the first breakable thing among what lies over the still ground.</summary>
    readonly int _breaks;
    BrokenBits _broken;

    void Stand(in RaidScene scene)
    {
        _broken = scene.Broken;
        var l = _place.Layout;
        for (int i = 0; i < l.Breakables.Length; i++) _below.Set(_breaks + i, !scene.Broken.Has(i) && l.Stands(in l.Breakables[i], scene.Seed));
    }

    /// <summary>Once a tick, before anybody moves.</summary>
    public void Follow(in RaidScene scene, int tick)
    {
        if (_seed != scene.Seed) Stand(in scene);
        else for (int w = 0; w < BrokenBits.Words; w++) if (scene.Broken[w] != _broken[w]) { Stand(in scene); break; }
        if (_seed != scene.Seed) { _seed = scene.Seed; Volatile.Write(ref _now.Is, null); _coming = _place.Ground(scene.Seed); }
        if (_coming is { IsCompleted: true }) { Volatile.Write(ref _now.Is, _coming.Result); _coming = null; }
        for (int i = 0; i < _place.Layout.Doors.Length; i++) _below.Set(i, !scene.IsOpen(i, tick));
    }

    /// <summary>A box between two corners.</summary>
    public static Shape Slab(Vector3 a, Vector3 b, Surface of = Surface.Wood) => new(of,
        [new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z)],
        [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5]);

    static bool IsBelow(Vector3 at) => at.Y < DungeonPlace.Ceiling;

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit)
    {
        if (Guild.Depths.Within(a)) return Depths.Cast(a, b, radius, way, far, out hit);
        if (!IsBelow(a)) return _above.Cast(a, b, radius, way, far, out hit);
        if (!_below.Cast(a - DungeonPlace.Origin, b - DungeonPlace.Origin, radius, way, far, out hit)) return false;
        hit.Point += DungeonPlace.Origin;
        return true;
    }

    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit)
    {
        if (Guild.Depths.Within(from)) return Depths.Ray(from, way, far, out hit);
        if (!IsBelow(from)) return _above.Ray(from, way, far, out hit);
        if (!_below.Ray(from - DungeonPlace.Origin, way, far, out hit)) return false;
        hit.Point += DungeonPlace.Origin;
        return true;
    }

    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => Guild.Depths.Within(a) ? Depths.Overlap(a, b, radius, into) : IsBelow(a) ? _below.Overlap(a - DungeonPlace.Origin, b - DungeonPlace.Origin, radius, into) : _above.Overlap(a, b, radius, into);
    public bool Ready(Vector3 at, float around) => Guild.Depths.Within(at) || (IsBelow(at) ? _below.Ready(at - DungeonPlace.Origin, around) : _above.Ready(at, around));
    public void Dispose() { _above.Dispose(); _below.Dispose(); Depths.Dispose(); }
}
