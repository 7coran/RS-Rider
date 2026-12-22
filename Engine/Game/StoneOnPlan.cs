using System.Collections.Concurrent;
using System.Numerics;
using Sapien.Dungeon;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// The plan is drawn before the stone: crates, barrels, pews, half columns and hearths come later, and whoever finds a way by the plan
/// alone runs on the spot against them. This stands a body on every walkable half metre of every arrangement and says where the stone
/// leaves no room for it; with <c>-write</c> it first puts everything it meets on the plan as blocks of kind "stone".
/// <c>Sapien ways FILE [-write]</c> (levels/Undercroft, without its ending); making the level's file does it as well.
/// </summary>
static class StoneOnPlan
{
    const string Kind = "stone";
    const float Body = 0.3f, Step = 0.6f, Tall = 1.8f;

    public static int Run(string file, bool write)
    {
        var level = new Level(file + ".level");
        var plan = DungeonFile.ReadPlan(file + ".plan.json");
        if (write)
        {
            plan.solid = Array.FindAll(plan.solid, b => b.kind != Kind);
            var before = Lost(level, plan);
            plan.solid = [.. plan.solid, .. Blocks(level, plan)];
            var after = Lost(level, plan);
            after.ExceptWith(before);
            Console.WriteLine($"{plan.solid.Count(b => b.kind == Kind)} blocks of stone put on the plan");
            if (after.Count > 0) Console.WriteLine("  no longer reached: " + string.Join("; ", after));
            DungeonFile.WritePlan(plan, file + ".plan.json");
        }
        return Check(level, plan);
    }

    static int Most(Level level) => level.Head.Buildings.Select(b => b.When).Where(w => w.Contains(':')).Select(w => int.Parse(w.AsSpan(w.LastIndexOf(':') + 1))).DefaultIfEmpty(1).Max();

    /// <summary>The arrangement of every room when all take their k-th (or their last, where there are fewer), as the stone has it.</summary>
    static int[] Numbers(DungeonPlan plan, HashSet<string> chosen)
    {
        var numbers = new int[plan.rooms.Length];
        Array.Fill(numbers, 1);
        foreach (string c in chosen)
        {
            int cut = c.LastIndexOf(':'), room = plan.RoomIndex(c[..cut]);
            if (room >= 0) numbers[room] = int.Parse(c.AsSpan(cut + 1));
        }
        return numbers;
    }

    /// <summary>Containers and ways in and out nobody can walk to, by arrangement.</summary>
    static HashSet<string> Lost(Level level, DungeonPlan plan)
    {
        var lost = new HashSet<string>();
        for (int k = 1; k <= Most(level); k++)
        {
            var laid = plan.Arranged(Numbers(plan, level.Arranged(k)));
            var nav = new DungeonNav(new DungeonMap(laid), 0.45f, 1.9f);
            foreach (var s in laid.loot.Concat(laid.ins).Concat(laid.exits).Concat(laid.levers))
            {
                var at = new Vector3(s.at[0], s.at[1], s.at[2]);
                if (nav.Near(ref at, 2.4f, true) < 0) lost.Add($"{(s.what != "" ? s.what : s.name)} in {s.room} at {at:0.0}{(s.number > 0 ? $", arrangement {s.number}" : "")}");
            }
        }
        return lost;
    }

    readonly record struct Tile(int X, int Z, int Floor);

    static List<DungeonPlan.Block> Blocks(Level level, DungeonPlan plan)
    {
        // a tile in the way: which arrangements of its room have it, and how high it stands (both in the same order)
        var met = new Dictionary<Tile, (int Room, Dictionary<int, float> Tops)>();
        var ways = new Dictionary<int, HashSet<int>>();
        DungeonMap map = null!;
        for (int k = 1; k <= Most(level); k++)
        {
            var chosen = level.Arranged(k);
            using var stone = new LevelSolids(level, 2, chosen: chosen);
            stone.LoadAll();
            var numbers = Numbers(plan, chosen);
            for (int r = 0; r < numbers.Length; r++) { if (!ways.TryGetValue(r, out var w)) ways[r] = w = []; w.Add(numbers[r]); }
            map = new DungeonMap(plan.Arranged(numbers));
            var found = new ConcurrentBag<(Tile, int, float)>();
            var on = map;
            Parallel.For(0, map.H, j =>
            {
                Span<Push> push = stackalloc Push[8];
                for (int i = 0; i < on.W; i++)
                    for (int s = on.First[j * on.W + i]; s < on.First[j * on.W + i + 1]; s++)
                    {
                        ref readonly var span = ref on.Spans[s];
                        if (span.Hi - span.Lo < 1.9f || span.Ramp >= 0) continue;
                        var at = new Vector3(on.X(i), span.Lo, on.Z(j));
                        const float Thin = 0.14f;       // a little over half a tile: furniture is a shell, and no wall of it may slip between two tiles
                        int n = stone.Overlap(at + Vector3.UnitY * (Step + Thin), at + Vector3.UnitY * (Tall - Thin), Thin, push);
                        float deep = 0f;
                        for (int q = 0; q < n; q++) deep = MathF.Max(deep, push[q].Depth);
                        if (deep < 0.01f) continue;
                        float top = stone.Ray(at + Vector3.UnitY * Tall, -Vector3.UnitY, Tall - Step, out var hit) ? hit.Point.Y : span.Lo + Tall;
                        found.Add((new(i, j, (int)MathF.Round(span.Lo * 100f)), span.Room, top));
                    }
            });
            foreach (var (tile, room, top) in found)
            {
                if (!met.TryGetValue(tile, out var m)) met[tile] = m = (room, []);
                m.Tops[room < 0 ? k : numbers[room]] = top;
            }
        }
        // the same in every arrangement: written once
        var parts = new Dictionary<(int Room, int Number, int Floor, int Top), HashSet<(int X, int Z)>>();
        void Put(int room, int number, Tile t, float top)
        {
            var key = (room, number, t.Floor, (int)MathF.Ceiling(top * 5f));
            if (!parts.TryGetValue(key, out var set)) parts[key] = set = [];
            set.Add((t.X, t.Z));
        }
        foreach (var (tile, (room, tops)) in met)
        {
            if (room < 0 || tops.Count == ways[room].Count) Put(-1, 0, tile, tops.Values.Max());
            else foreach (var (number, top) in tops) Put(room, number, tile, top);
        }
        // tiles joined to rectangles, in an order that is always the same
        var blocks = new List<DungeonPlan.Block>();
        foreach (var (key, tiles) in parts.OrderBy(p => p.Key))
            foreach (var (x, z) in tiles.OrderBy(t => t.Z).ThenBy(t => t.X).ToArray())
            {
                if (!tiles.Contains((x, z))) continue;
                int wide = 1, deep = 1;
                while (tiles.Contains((x + wide, z))) wide++;
                while (Enumerable.Range(x, wide).All(i => tiles.Contains((i, z + deep)))) deep++;
                for (int j = z; j < z + deep; j++) for (int i = x; i < x + wide; i++) tiles.Remove((i, j));
                float R(double v) => (float)Math.Round(v, 3);
                blocks.Add(new()
                {
                    kind = Kind, place = key.Room, number = key.Number,
                    lo = [R(map.X0 + x * DungeonMap.Cell), key.Floor / 100f, R(map.Z0 + z * DungeonMap.Cell)],
                    hi = [R(map.X0 + (x + wide) * DungeonMap.Cell), key.Top / 5f, R(map.Z0 + (z + deep) * DungeonMap.Cell)],
                });
            }
        return blocks;
    }

    static int Check(Level level, DungeonPlan plan)
    {
        int bad = 0;
        var known = new HashSet<string>();
        var push = new Push[16];
        for (int k = 1; k <= Most(level); k++)
        {
            var chosen = level.Arranged(k);
            using var stone = new LevelSolids(level, 2, chosen: chosen);
            stone.LoadAll();
            var map = new DungeonMap(plan.Arranged(Numbers(plan, chosen)));
            var nav = new DungeonNav(map, 0.45f, 1.9f);
            var spots = new Dictionary<(string, int, int, int), (int Cells, float Deep, Vector3 At)>();
            int stood = 0;
            for (int j = 0; j < map.H; j += 2)
                for (int i = 0; i < map.W; i += 2)
                    for (int c = j * map.W + i, s = map.First[c]; s < map.First[c + 1]; s++)
                    {
                        float x = map.X(i), z = map.Z(j);
                        var at = new Vector3(x, map.FloorOf(in map.Spans[s], x, z), z);
                        int rect = nav.At(at);
                        if (rect < 0 || !nav.InMain(rect) || MathF.Abs(nav.Rects[rect].YAt(x, z) - at.Y) > 0.1f) continue;
                        stood++;
                        int n = stone.Overlap(at + Vector3.UnitY * (Step + Body), at + Vector3.UnitY * (Tall - Body), Body, push);
                        float deep = 0;
                        for (int q = 0; q < n; q++) deep = MathF.Max(deep, push[q].Depth);
                        if (deep < 0.1f) continue;
                        string room = map.Spans[s].Room >= 0 ? plan.rooms[map.Spans[s].Room].name : "a slope";
                        var key = (room, (int)MathF.Floor(x / 3), (int)MathF.Floor(at.Y / 3), (int)MathF.Floor(z / 3));
                        var was = spots.GetValueOrDefault(key);
                        spots[key] = (was.Cells + 1, MathF.Max(was.Deep, deep), was.Deep > deep ? was.At : at);
                    }
            Console.WriteLine($"Arrangement {k}: {stood} places stood on, {spots.Sum(s => s.Value.Cells)} without room");
            foreach (var (key, v) in spots.OrderByDescending(s => s.Value.Cells))
                if (known.Add($"{key} {v.Cells}")) { bad++; Console.WriteLine($"  {key.Item1,-18} {v.Cells,3} at {v.At:0.0}, {v.Deep:0.00} deep"); }
        }
        return bad == 0 ? 0 : 1;
    }
}
