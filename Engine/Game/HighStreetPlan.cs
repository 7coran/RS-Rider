using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.World;
using Solid = Sapien.World.Shape;

namespace Sapien.Game
{
    /// <summary>What the slice's street has beyond the style thread's: houses in its gaps, a blocked lane, an edge to the world, and the plan its creatures read.</summary>
    static class HighStreetPlan
    {
        // name, x, z, yaw: as in places.json
        static readonly (string name, float x, float z, float yaw)[] Closed =
        [
            ("warehouse6", -32.3f, -18f, -180f), ("merchant1", -43.3f, -18f, -180f), ("merchant1", -55.3f, 0f, 0f), ("college9", 77.8f, 0f, 0f), ("bridgehouse3", 91.4f, 0f, 0f),
            ("cart", -6.6f, 20.5f, 80f), ("cart", -2.6f, 20.9f, 100f), ("crate", -4.6f, 19.6f, 12f), ("crate", -4.5f, 20.6f, -20f), ("barrel", -8.2f, 19.4f, 0f), ("barrel", -0.9f, 19.5f, 40f), ("barrel", -5.4f, 19.2f, 70f),
            // seen through the archway under the bridge house
            ("townhouse5", 23f, 17f, 0f), ("merchant8", 33f, 17f, 0f),
            // cover where the market had none: both sides, 4 to 8 m apart
            ("cart", -15f, -12.4f, 70f), ("crate", -16.6f, -5.2f, 15f), ("crate", -15.6f, -5.5f, -8f), ("barrel", -16.2f, -6.2f, 0f), ("stall1", -1.8f, -13.2f, -170f),
            ("cart", 52.6f, -12.2f, 35f), ("barrel", 51.2f, -13.4f, 10f), ("stall2", 58.5f, -5.4f, 4f), ("crate", 63.4f, -11.4f, 20f), ("crate", 64.4f, -11.1f, -6f), ("barrel", 63.7f, -12.4f, 0f),
            ("cart", 68.6f, -5.8f, 120f), ("stall3", 74.5f, -12.8f, -176f), ("crate", 82.2f, -5.2f, 10f), ("crate", 83.2f, -5.6f, 33f), ("barrel", 82.4f, -6.2f, 0f), ("cart", 84f, -13.2f, 15f),
        ];

        /// <summary>Puts what closes the street into places.json, once. True: something was missing. With <paramref name="look"/> it only looks.</summary>
        public static bool Close(string folder, bool look = false)
        {
            string file = Path.Combine(folder, "places.json");
            var all = JsonNode.Parse(File.ReadAllText(file))!.AsArray();
            int added = 0;
            foreach (var (name, x, z, yaw) in Closed)
                // every style has its own copy of a house, under its own name
                foreach (var like in all.Select(p => p!.AsArray()).Where(p => p.Count < 10 && ((string)p[1]! == name || ((string)p[1]!).EndsWith("_" + name))).GroupBy(p => (string)p[1]!).ToArray())
                {
                    if (like.Any(p => Math.Abs(p[3]!.GetValue<double>() - x) < 0.01 && Math.Abs(p[5]!.GetValue<double>() - z) < 0.01)) continue;
                    var one = like.First().DeepClone().AsArray();
                    (one[3], one[4], one[5], one[6]) = ((double)x, 0.0, (double)z, (double)yaw);
                    all.Add(one);
                    added++;
                }
            // the tree in the middle hid the cathedral's door from the whole street: it stands at the kerb now
            foreach (var p in all.Select(p => p!.AsArray()).Where(p => ((string)p[1]!).StartsWith("plane_a") && Math.Abs(p[3]!.GetValue<double>() - 46) < 0.01 && Math.Abs(p[5]!.GetValue<double>() + 9) < 0.01))
            {
                (p[3], p[4], p[5]) = (47.0, 0.14, -15.0);
                added++;
            }
            if (added > 0 && !look) File.WriteAllText(file, all.ToJsonString());
            return added > 0;
        }

        /// <summary>The end of the world, behind the houses: tall enough for whoever got onto the roofs.</summary>
        public static Solid Edge()
        {
            Vector2[] round = [new(-66, -30), new(106, -30), new(106, 11), new(11, 11), new(11, 22), new(-20, 22), new(-20, 11), new(-66, 11)];
            var at = new List<Vector3>(); var corners = new List<int>();
            for (int i = 0; i < round.Length; i++)
            {
                var (a, b) = (round[i], round[(i + 1) % round.Length]);
                int n = at.Count;
                at.AddRange([new(a.X, -2, a.Y), new(b.X, -2, b.Y), new(b.X, 70, b.Y), new(a.X, 70, a.Y)]);
                corners.AddRange([n, n + 1, n + 2, n, n + 2, n + 3, n, n + 2, n + 1, n, n + 3, n + 2]);
            }
            return new(Surface.Stone, [.. at], [.. corners]);
        }

        // slots between houses, sills and window bays where a body gets in and not out again (found by HighStreetWalk): filled, unseen.   x0, y0, z0, x1, y1, z1
        static readonly float[][] Filled =
        [
            [31.2f, 0f, 0.3f, 32.3f, 6f, 2.8f], [-9.5f, 0f, -21f, -8.5f, 6f, -18.6f], [-17.3f, 0f, -21f, -16.3f, 6f, -18.6f], [56.9f, 0f, -21f, 57.9f, 6f, -18.6f], [38.6f, 0f, 0.1f, 40f, 6f, 2.8f],
            [66f, 0f, -0.55f, 67.6f, 1.6f, 0f], [-9f, 0f, 16.2f, -8.4f, 1.6f, 17.8f], [-56f, 0f, -17.8f, -55.1f, 2f, -16.9f], [90.9f, 0f, -18f, 91.7f, 2f, -17.3f],
            [11f, -2f, 11f, 106f, 70f, 14f], [11f, -2f, 14f, 14f, 70f, 25f], [-20f, -2f, 22f, 11f, 70f, 25f],        // the edge of the world is thick where houses lean on it
            [-9f, 0f, 19.4f, 0f, 14f, 22f], [64.5f, 0f, -21f, 65.5f, 6f, -18.6f], [-14.4f, 0f, -12.4f, -13.6f, 0.9f, -11.6f],
            // too narrow for the smugglers to follow, wide enough for a player: beside the arch, and the strip behind the houses north of the market
            [30.45f, 0f, -0.2f, 31.3f, 3f, 11f], [8f, -1f, 9.9f, 26.6f, 3f, 11f], [25.8f, 3f, 10.5f, 26.8f, 14f, 11.8f], [26.4f, 0f, 9.9f, 27.7f, 3f, 11f],
            [-27.4f, 3f, -18f, -24.6f, 5.4f, -16.3f], [18.5f, 3f, -18f, 22f, 5.8f, -16.3f], [29.6f, 3f, -18f, 33f, 6.2f, -16.3f], [-39.9f, 3f, -1.7f, -36.9f, 5.8f, 0f], [71.2f, 3f, -1.1f, 72.8f, 5.8f, 0f], [-56f, 3f, -13.7f, -55.1f, 5.6f, -12.7f],
        ];

        public static IEnumerable<Solid> Fillings() => Filled.Select(b =>
        {
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++) p[i] = new(b[(i & 1) * 3], b[(i >> 1 & 1) * 3 + 1], b[(i >> 2) * 3 + 2]);
            return new Solid(Surface.Stone, p, [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5]);
        });

        /// <summary>Whether what was hit there is one of those: nothing to see, so nothing to chip.</summary>
        public static bool Unseen(Vector3 at)
        {
            const float Near = 0.03f;
            foreach (var b in Filled)
                if (at.X > b[0] - Near && at.X < b[3] + Near && at.Y > b[1] - Near && at.Y < b[4] + Near && at.Z > b[2] - Near && at.Z < b[5] + Near) return true;
            return false;
        }

        static readonly DungeonPlan.Room[] Rooms =
        [
            Room("The square", -43, -18, -20, 0), Room("The lane's mouth", -20, -18, 0, 0), Room("The market", 0, -18, 30, 0),
            Room("The far stalls", 30, -18, 56, 0), Room("Before the cathedral", 56, -18, 92, 0), Room("The lane", -9, 0, 0, 19),
            // gaps between the houses lead round behind them, and whoever goes there must not be safe
            Yard("The west end", -66, -18, -43, 0), Yard("Behind the inns", -66, -30, 20, -18), Yard("Behind the far houses", 20, -30, 106, -18), Yard("Beside the cathedral", 92, -18, 106, 0),
            Yard("The yards", -66, 0, -9, 11), Yard("Under the bridge house", 0, 0, 50, 11), Yard("The far yards", 50, 0, 106, 11),
        ];
        static DungeonPlan.Room Room(string name, float x0, float z0, float x1, float z1) => new() { name = name, kind = "street", step = "stone", y = 0, high = 8, rect = [x0, z0, x1, z1] };

        /// <summary>Where nobody strolls to, but whoever goes there can be followed.</summary>
        static DungeonPlan.Room Yard(string name, float x0, float z0, float x1, float z1) { var r = Room(name, x0, z0, x1, z1); r.kind = "yard"; return r; }

        const float Cell = 0.25f;

        /// <summary>The street as the creatures know it: everything between knee and head is a box, cut from the same shapes a body bumps into.</summary>
        public static DungeonPlan Of(List<(string name, Vector3[] at, int[] corners)> things)
        {
            float x0 = Rooms.Min(r => r.rect[0]), z0 = Rooms.Min(r => r.rect[1]), x1 = Rooms.Max(r => r.rect[2]), z1 = Rooms.Max(r => r.rect[3]);
            int wide = (int)((x1 - x0) / Cell), deep = (int)((z1 - z0) / Cell);
            var blocks = new List<DungeonPlan.Block>();
            var taken = new bool[wide * deep];
            var tops = things.Select(t => Tops(t.at, t.corners)).ToArray();
            var walked = Walked(tops);
            for (int n = 0; n < tops.Length; n++)
            {
                var (name, top) = (things[n].name, tops[n]);
                // the inside of what is only a skin: closed along x between two of its own cells, unless it is an arch or a porch somebody can walk into
                for (int z = 0; z < deep; z++)
                {
                    int last = -1;
                    for (int x = 0; x < wide; x++)
                    {
                        if (top[z * wide + x] <= 0) continue;
                        if (last >= 0 && x - last is > 1 and < 12) for (int k = last + 1; k < x; k++) if (!walked[z * wide + k]) top[z * wide + k] = MathF.Min(top[z * wide + last], top[z * wide + x]);
                        last = x;
                    }
                }
                for (int z = 0; z < deep; z++)
                    for (int x = 0; x < wide; x++)
                    {
                        bool Free(int cx, int cz) => cx < wide && cz < deep && top[cz * wide + cx] > 0 && !taken[cz * wide + cx];
                        if (!Free(x, z)) continue;
                        int w = 1, d = 1;
                        // one box for what is about as high: a stall's counter is seen over, its posts are not
                        float high = top[z * wide + x];
                        bool Like(int cx, int cz) => Free(cx, cz) && MathF.Abs(top[cz * wide + cx] - high) < 0.15f;
                        while (Like(x + w, z)) w++;
                        while (z + d < deep && Enumerable.Range(x, w).All(k => Like(k, z + d))) d++;
                        for (int j = 0; j < d; j++) for (int k = 0; k < w; k++) { high = MathF.Max(high, top[(z + j) * wide + x + k]); taken[(z + j) * wide + x + k] = true; }
                        blocks.Add(new() { kind = name, lo = [x0 + x * Cell, 0, z0 + z * Cell], hi = [x0 + (x + w) * Cell, high, z0 + (z + d) * Cell] });
                    }
            }
            return new()
            {
                rooms = Rooms,
                air = [.. Rooms.Select((r, i) => new DungeonPlan.Air { room = i, lo = [r.rect[0], 0, r.rect[1]], hi = [r.rect[2], 8, r.rect[3]] })],
                solid = [.. blocks],
            };

            // how high a thing stands in each cell, between knee and head
            float[] Tops(Vector3[] at, int[] corners)
            {
                var top = new float[wide * deep];
                // whatever of a house stands in the way of a body goes on up out of sight
                bool tall = at.Max(p => p.Y) > 4.5f;
                for (int i = 0; i < corners.Length; i += 3)
                {
                    var (a, b, c) = (at[corners[i]], at[corners[i + 1]], at[corners[i + 2]]);
                    if (Math.Min(a.Y, Math.Min(b.Y, c.Y)) > 1.9f || Math.Max(a.Y, Math.Max(b.Y, c.Y)) < 0.45f) continue;
                    int steps = (int)(MathF.Max(Vector3.Distance(a, b), MathF.Max(Vector3.Distance(b, c), Vector3.Distance(c, a))) / (Cell * 0.5f)) + 1;
                    for (int u = 0; u <= steps; u++)
                        for (int v = 0; v <= steps - u; v++)
                        {
                            var p = a + (b - a) * ((float)u / steps) + (c - a) * ((float)v / steps);
                            if (p.Y is < 0.45f or > 1.9f) continue;
                            int x = (int)MathF.Floor((p.X - x0) / Cell), z = (int)MathF.Floor((p.Z - z0) / Cell);
                            if (x >= 0 && z >= 0 && x < wide && z < deep) top[z * wide + x] = MathF.Max(top[z * wide + x], tall && p.Y > 1.2f ? 8f : p.Y);
                        }
                }
                return top;
            }

            // where a body can get to from the gate
            bool[] Walked(float[][] tops)
            {
                const int Body = 1;       // cells to each side: a player is 0.7 m wide
                var free = new bool[wide * deep]; var been = new bool[wide * deep];
                for (int z = Body; z < deep - Body; z++)
                    for (int x = Body; x < wide - Body; x++)
                    {
                        bool open = true;
                        for (int j = -Body; j <= Body; j++) for (int k = -Body; k <= Body; k++) foreach (var t in tops) open &= t[(z + j) * wide + x + k] <= 0;
                        free[z * wide + x] = open;
                    }
                var next = new Queue<int>([(int)((-9f - z0) / Cell) * wide + (int)((-27f - x0) / Cell)]);
                while (next.TryDequeue(out int c))
                {
                    if (!free[c]) continue;
                    free[c] = false;
                    for (int j = -Body; j <= Body; j++) for (int k = -Body; k <= Body; k++) been[c + j * wide + k] = true;
                    foreach (int to in (int[])[c - 1, c + 1, c - wide, c + wide]) next.Enqueue(to);
                }
                return been;
            }
        }

        public static void Write(DungeonPlan plan, string file) => File.WriteAllText(file, JsonSerializer.Serialize(plan, new JsonSerializerOptions { IncludeFields = true }));
    }
}
