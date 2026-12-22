using System;
using System.Collections.Generic;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    public enum StepKind : byte
    {
        Walk = 0,
        /// <summary>Up a block no higher than a jump.</summary>
        Climb = 1,
        /// <summary>Down a ledge; there may be no way back.</summary>
        Drop = 2,
        Ladder = 3,
    }

    /// <summary>A way through the dungeon: corners to walk to, one after another.</summary>
    public sealed class DungeonPath
    {
        public const int Max = 128;
        public readonly Vec[] At = new Vec[Max];
        /// <summary>How the stretch that ends at this corner is travelled.</summary>
        public readonly StepKind[] How = new StepKind[Max];
        public int Count, Next;
        public float Length;
        public bool Done => Next >= Count;
        public Vec End => Count > 0 ? At[Count - 1] : default;

        internal void Add(Vec p, StepKind how)
        {
            if (Count >= Max) return;
            if (Count > 0)
            {
                float d = Vec.Distance(At[Count - 1], p);
                if (d < 0.02f && how == StepKind.Walk) return;
                Length += d;
            }
            At[Count] = p; How[Count++] = how;
        }
        public void Clear() { Count = Next = 0; Length = 0f; }
    }

    /// <summary>What a creature minds on its way.</summary>
    public struct WayRules
    {
        /// <summary>Water costs this much more (1 = no matter, below 0 = never enters).</summary>
        public float Water;
        /// <summary>Dry floor costs this much more (below 0 = never leaves the water).</summary>
        public float Dry;
        /// <summary>Never climbs, drops or uses ladders.</summary>
        public bool FlatOnly;
        /// <summary>Keeps clear of this place.</summary>
        public Vec Danger;
        public float DangerRadius;

        public static WayRules Any => new WayRules { Water = 1.15f, Dry = 1f };
    }

    /// <summary>
    /// Where a body of a given width can walk: the floors of a <see cref="DungeonMap"/>, less a margin along every
    /// wall, cut into rectangles that touch. Paths run over the rectangles (A*) and are pulled tight, so a creature
    /// takes the line a player would. Also carries sound: a noise travels along the same rooms and doors.
    /// One thread at a time; no allocations after construction.
    /// </summary>
    public sealed class DungeonNav
    {
        public struct Rect
        {
            public float X0, Z0, X1, Z1;
            /// <summary>Floor height at (X0, Z0) and its slope.</summary>
            public float Y, Dx, Dz;
            public short Room, Door;
            public bool Water, Bones;
            public float YAt(float x, float z) => Y + (x - X0) * Dx + (z - Z0) * Dz;
            public Vec Middle => new Vec((X0 + X1) * 0.5f, YAt((X0 + X1) * 0.5f, (Z0 + Z1) * 0.5f), (Z0 + Z1) * 0.5f);
            public float Area => (X1 - X0) * (Z1 - Z0);
        }

        /// <summary>A step from one rectangle to another: across a shared edge (A to B), or from A down or up to B.</summary>
        struct Edge { public int To; public StepKind How; public Vec A, B; }

        const float StepUp = 0.45f, JumpUp = 1.2f, MaxDrop = 5.5f;

        public readonly DungeonMap Map;
        public readonly float Radius, Height;
        public readonly Rect[] Rects;
        readonly int[] _label; // rectangle of each span of the map, -1 = no standing here
        readonly int[] _first;
        readonly Edge[] _edges;
        /// <summary>Places that can all reach one another share a number (doors as they stand now).</summary>
        readonly int[] _group;
        int _groupsFor = -1, _main;

        // search scratch
        readonly float[] _cost, _heard;
        readonly int[] _from, _stamp, _closed, _heardStamp;
        readonly Vec[] _entry, _heardAt;
        readonly int[] _heap;
        readonly float[] _rank;
        int _heapCount, _run, _hearRun;
        readonly int[] _chain = new int[1024];
        readonly Vec[] _left = new Vec[1024], _right = new Vec[1024];

        public DungeonNav(DungeonMap map, float radius, float height)
        {
            Map = map; Radius = radius; Height = height;
            var spans = map.Spans;
            _label = new int[spans.Length];
            Array.Fill(_label, -1);
            int reach = (int)MathF.Round(radius / DungeonMap.Cell);
            var near = new List<(int, int)>();
            for (int a = -reach; a <= reach; a++) for (int b = -reach; b <= reach; b++) if (a * a + b * b <= reach * reach + 1) near.Add((a, b));

            // ---- places a body fits: floor all round at about the same height, and headroom
            for (int j = reach; j < map.H - reach; j++)
                for (int i = reach; i < map.W - reach; i++)
                {
                    int c = j * map.W + i;
                    for (int k = map.First[c]; k < map.First[c + 1]; k++)
                    {
                        float y = spans[k].Lo;
                        if (spans[k].Hi - y < height) continue;
                        bool ok = true;
                        for (int q = 0; q < near.Count && ok; q++)
                        {
                            int s = map.SpanNear(c + near[q].Item2 * map.W + near[q].Item1, y, StepUp + 0.2f * reach * (spans[k].Ramp >= 0 ? 1 : 0.6f));
                            ok = s >= 0 && spans[s].Hi - y >= height;
                        }
                        if (ok) _label[k] = -2;
                    }
                }

            // ---- rectangles
            var rects = new List<Rect>();
            const int Cap = 48;
            for (int j = 0; j < map.H; j++)
                for (int i = 0; i < map.W; i++)
                {
                    int c = j * map.W + i;
                    for (int k = map.First[c]; k < map.First[c + 1]; k++)
                    {
                        if (_label[k] != -2) continue;
                        var s = spans[k];
                        int door = map.DoorAt(map.X(i), s.Lo, map.Z(j), radius);
                        int wide = 1, deep = 1;
                        while (wide < Cap && i + wide < map.W && Same(c + wide, i + wide, j, in s, door) >= 0) wide++;
                        for (; deep < Cap && j + deep < map.H; deep++)
                        {
                            bool all = true;
                            for (int x = 0; x < wide && all; x++) all = Same(c + deep * map.W + x, i + x, j + deep, in s, door) >= 0;
                            if (!all) break;
                        }
                        for (int z = 0; z < deep; z++) for (int x = 0; x < wide; x++) _label[Same(c + z * map.W + x, i + x, j + z, in s, door)] = rects.Count;
                        float x0 = map.X0 + i * DungeonMap.Cell, z0 = map.Z0 + j * DungeonMap.Cell;
                        string step = s.Room >= 0 ? map.Plan.rooms[s.Room].step : null;
                        float y0 = map.FloorOf(in s, x0, z0);
                        rects.Add(new Rect
                        {
                            X0 = x0, Z0 = z0, X1 = x0 + wide * DungeonMap.Cell, Z1 = z0 + deep * DungeonMap.Cell, Y = y0,
                            Dx = map.FloorOf(in s, x0 + 1f, z0) - y0, Dz = map.FloorOf(in s, x0, z0 + 1f) - y0,
                            Room = s.Room, Door = (short)door, Water = step == "water" && s.Lo < map.Plan.rooms[s.Room].y + 0.3f, Bones = step == "bones",
                        });
                    }
                }
            Rects = rects.ToArray();

            // ---- which touch, and where one can climb or drop
            var edges = new List<Edge>[Rects.Length];
            for (int r = 0; r < Rects.Length; r++) edges[r] = new List<Edge>();
            for (int r = 0; r < Rects.Length; r++) for (int side = 0; side < 4; side++) Border(r, side, edges, reach);
            foreach (var l in map.Plan.ladders)
            {
                Vec a = new Vec(l.a[0], l.a[1], l.a[2]), b = new Vec(l.b[0], l.b[1], l.b[2]);
                int ra = Near(ref a, 2f), rb = Near(ref b, 2f);
                if (ra < 0 || rb < 0) throw new ArgumentException($"A ladder at {a} ends where nobody can stand");
                edges[ra].Add(new Edge { To = rb, How = StepKind.Ladder, A = a, B = b });
                edges[rb].Add(new Edge { To = ra, How = StepKind.Ladder, A = b, B = a });
            }
            _first = new int[Rects.Length + 1];
            var flat = new List<Edge>();
            for (int r = 0; r < Rects.Length; r++) { _first[r] = flat.Count; flat.AddRange(edges[r]); }
            _first[Rects.Length] = flat.Count;
            _edges = flat.ToArray();

            int n = Rects.Length;
            _group = new int[n]; _cost = new float[n]; _heard = new float[n]; _from = new int[n]; _stamp = new int[n]; _closed = new int[n]; _heardStamp = new int[n];
            _entry = new Vec[n]; _heardAt = new Vec[n]; _heap = new int[_edges.Length + n + 8]; _rank = new float[_edges.Length + n + 8];
            Regroup();
        }

        int Same(int c, int i, int j, in DungeonMap.Span s, int door)
        {
            for (int k = Map.First[c]; k < Map.First[c + 1]; k++)
            {
                if (_label[k] != -2) continue;
                var o = Map.Spans[k];
                if (o.Ramp != s.Ramp || o.Room != s.Room || s.Ramp < 0 && MathF.Abs(o.Lo - s.Lo) > 0.01f) continue;
                if (Map.DoorAt(Map.X(i), o.Lo, Map.Z(j), Radius) == door) return k;
            }
            return -1;
        }

        void Border(int r, int side, List<Edge>[] edges, int reach)
        {
            var q = Rects[r];
            int i0 = Cells(q.X0 - Map.X0), i1 = Cells(q.X1 - Map.X0), j0 = Cells(q.Z0 - Map.Z0), j1 = Cells(q.Z1 - Map.Z0);
            bool alongX = side < 2;
            int di = side == 2 ? -1 : side == 3 ? 1 : 0, dj = side == 0 ? -1 : side == 1 ? 1 : 0;
            int from = alongX ? i0 : j0, to = alongX ? i1 : j1, run = -1, start = from;
            float line = side == 0 ? q.Z0 : side == 1 ? q.Z1 : side == 2 ? q.X0 : q.X1;
            void Close(int end)
            {
                if (run < 0) return;
                float a = (alongX ? Map.X0 : Map.Z0) + start * DungeonMap.Cell, b = (alongX ? Map.X0 : Map.Z0) + end * DungeonMap.Cell;
                // Half a hand's breadth in from the ends, so a tight corner is not cut on the line itself.
                float cut = Math.Min(0.05f, (b - a) * 0.25f);
                a += cut; b -= cut;
                Vec A = alongX ? new Vec(a, q.YAt(a, line), line) : new Vec(line, q.YAt(line, a), a), B = alongX ? new Vec(b, q.YAt(b, line), line) : new Vec(line, q.YAt(line, b), b);
                edges[r].Add(new Edge { To = run, How = StepKind.Walk, A = A, B = B });
            }
            for (int t = from; t < to; t++)
            {
                int i = alongX ? t : side == 2 ? i0 : i1 - 1, j = alongX ? side == 0 ? j0 : j1 - 1 : t;
                float x = Map.X(i), z = Map.Z(j), y = q.YAt(x, z);
                int hit = -1;
                int c = Column(i + di, j + dj);
                if (c >= 0)
                    for (int k = Map.First[c]; k < Map.First[c + 1]; k++) if (_label[k] >= 0 && MathF.Abs(Map.Spans[k].Lo - y) <= StepUp) { hit = _label[k]; break; }
                if (hit != run) { Close(t); run = hit; start = t; }
                if (hit < 0 && (t - from) % 4 == 2) Ledge(r, i, j, di, dj, y, edges, reach);
            }
            Close(to);
        }

        static int Cells(float metres) => (int)MathF.Round(metres / DungeonMap.Cell);
        int Column(int i, int j) => i < 0 || j < 0 || i >= Map.W || j >= Map.H ? -1 : j * Map.W + i;

        /// <summary>From the brink of one floor to another at a different height, a stride away.</summary>
        void Ledge(int r, int i, int j, int di, int dj, float y, List<Edge>[] edges, int reach)
        {
            for (int d = 2; d <= reach * 2 + 3; d++)
            {
                int c = Column(i + di * d, j + dj * d);
                if (c < 0) return;
                for (int k = Map.First[c]; k < Map.First[c + 1]; k++)
                {
                    int to = _label[k];
                    if (to < 0 || to == r) continue;
                    float y2 = Map.Spans[k].Lo, fall = y - y2;
                    if (fall <= StepUp || fall > MaxDrop) continue; // seen from the upper side only
                    Vec a = new Vec(Map.X(i), y, Map.Z(j)), b = new Vec(Map.X(i + di * d), y2, Map.Z(j + dj * d));
                    Vec over = new Vec(b.X, y + 0.6f, b.Z);
                    if (!Map.Clear(a + new Vec(0, 0.6f, 0), over) || !Map.Clear(a + new Vec(0, 1.6f, 0), over + new Vec(0, 1f, 0)) || !Map.Clear(over, b + new Vec(0, 0.3f, 0))) continue;
                    if (Near(edges[r], to, a)) return;
                    edges[r].Add(new Edge { To = to, How = StepKind.Drop, A = a, B = b });
                    if (fall <= JumpUp) edges[to].Add(new Edge { To = r, How = StepKind.Climb, A = b, B = a });
                    return;
                }
            }
        }

        static bool Near(List<Edge> list, int to, Vec at)
        {
            foreach (var e in list) if (e.To == to && e.How == StepKind.Drop && Vec.DistanceSquared(e.A, at) < 4f) return true;
            return false;
        }

        // ------------------------------------------------------------------ places

        /// <summary>The rectangle somebody stands in, or -1.</summary>
        public int At(Vec p)
        {
            int r = AtColumn(Map.Column(p.X, p.Z), p.Y);
            if (r >= 0) return r;
            // Ways run along the very edge of the floor, where rounding may put a foot on either side of it.
            const float e = 0.01f;
            for (int k = 0; k < 4 && r < 0; k++) r = AtColumn(Map.Column(p.X + ((k & 1) == 0 ? e : -e), p.Z + (k < 2 ? e : -e)), p.Y);
            return r;
        }

        int AtColumn(int c, float y)
        {
            if (c < 0) return -1;
            int best = -1;
            float reach = 0.7f;
            for (int k = Map.First[c]; k < Map.First[c + 1]; k++)
            {
                if (_label[k] < 0) continue;
                float d = MathF.Abs(Map.Spans[k].Lo - y);
                if (d < reach) { reach = d; best = _label[k]; }
            }
            return best;
        }

        /// <summary>Moves a point to the nearest place a body fits, within a distance. Returns its rectangle, or -1.</summary>
        public int Near(ref Vec p, float within, bool mainOnly = false)
        {
            int r = At(p);
            if (r >= 0 && (!mainOnly || InMain(r))) { p.Y = Rects[r].YAt(p.X, p.Z); return r; }
            float best = within * within;
            int found = -1;
            Vec at = p;
            for (int i = 0; i < Rects.Length; i++)
            {
                ref Rect q = ref Rects[i];
                float x = Math.Clamp(p.X, q.X0 + 0.02f, q.X1 - 0.02f), z = Math.Clamp(p.Z, q.Z0 + 0.02f, q.Z1 - 0.02f);
                float dx = x - p.X, dz = z - p.Z;
                if (dx * dx + dz * dz >= best) continue;
                float y = q.YAt(x, z), dy = (y - p.Y) * 2f, d = dx * dx + dz * dz + dy * dy;
                if (d >= best || mainOnly && !InMain(i)) continue;
                best = d; found = i; at = new Vec(x, y, z);
            }
            if (found >= 0) p = at;
            return found;
        }

        /// <summary>Everything from here can be walked to and back.</summary>
        public bool InMain(int rect) { if (_groupsFor != Map.DoorVersion) Regroup(); return rect >= 0 && _group[rect] == _main; }

        /// <summary>Strongly connected parts, with the doors as they stand (Tarjan, without recursion).</summary>
        void Regroup()
        {
            _groupsFor = Map.DoorVersion;
            int n = Rects.Length, time = 0, top = 0, work = 0, groups = 0;
            var low = new int[n]; var num = new int[n]; var stack = new int[n]; var on = new bool[n]; var call = new int[n + 1]; var edge = new int[n];
            var size = new List<float>();
            Array.Fill(_group, -1);
            for (int s = 0; s < n; s++)
            {
                if (num[s] != 0 || Shut(s)) continue;
                call[work++] = s;
                while (work > 0)
                {
                    int v = call[work - 1];
                    if (num[v] == 0) { num[v] = low[v] = ++time; stack[top++] = v; on[v] = true; edge[v] = _first[v]; }
                    bool went = false;
                    for (; edge[v] < _first[v + 1]; edge[v]++)
                    {
                        int w = _edges[edge[v]].To;
                        if (Shut(w)) continue;
                        if (num[w] == 0) { call[work++] = w; went = true; break; }
                        if (on[w]) low[v] = Math.Min(low[v], low[w]);
                    }
                    if (went) continue;
                    work--;
                    if (low[v] != num[v]) continue;
                    float area = 0f;
                    int x;
                    do { x = stack[--top]; on[x] = false; _group[x] = groups; area += Rects[x].Area; } while (x != v);
                    size.Add(area); groups++;
                }
            }
            _main = 0;
            for (int i = 1; i < size.Count; i++) if (size[i] > size[_main]) _main = i;
        }

        bool Shut(int r) => Rects[r].Door >= 0 && !Map.IsOpen(Rects[r].Door) && Map.Plan.gates[Rects[r].Door].kind != "swing";

        // ------------------------------------------------------------------ ways

        void Push(int r, float rank)
        {
            int i = _heapCount++;
            while (i > 0) { int p = (i - 1) >> 1; if (_rank[p] <= rank) break; _heap[i] = _heap[p]; _rank[i] = _rank[p]; i = p; }
            _heap[i] = r; _rank[i] = rank;
        }

        int Pop()
        {
            int top = _heap[0], last = _heap[--_heapCount];
            float rank = _rank[_heapCount];
            int i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= _heapCount) break;
                if (c + 1 < _heapCount && _rank[c + 1] < _rank[c]) c++;
                if (_rank[c] >= rank) break;
                _heap[i] = _heap[c]; _rank[i] = _rank[c]; i = c;
            }
            _heap[i] = last; _rank[i] = rank;
            return top;
        }

        /// <summary>Where a straight line towards the goal crosses an edge, or the nearer end of it.</summary>
        static Vec Cross(in Edge e, Vec from, Vec goal)
        {
            if (e.How != StepKind.Walk) return e.A;
            float t;
            if (MathF.Abs(e.A.X - e.B.X) > MathF.Abs(e.A.Z - e.B.Z))
            {
                float dz = goal.Z - from.Z, s = MathF.Abs(dz) > 1e-4f ? Math.Clamp((e.A.Z - from.Z) / dz, 0f, 1f) : 0f;
                t = (from.X + (goal.X - from.X) * s - e.A.X) / (e.B.X - e.A.X);
            }
            else
            {
                float dx = goal.X - from.X, s = MathF.Abs(dx) > 1e-4f ? Math.Clamp((e.A.X - from.X) / dx, 0f, 1f) : 0f, w = e.B.Z - e.A.Z;
                t = MathF.Abs(w) > 1e-5f ? (from.Z + (goal.Z - from.Z) * s - e.A.Z) / w : 0f;
            }
            return Vec.Lerp(e.A, e.B, Math.Clamp(t, 0f, 1f));
        }

        float Price(int r, in WayRules w)
        {
            ref Rect q = ref Rects[r];
            float c = q.Water ? w.Water : w.Dry;
            if (w.DangerRadius > 0f)
            {
                float x = Math.Clamp(w.Danger.X, q.X0, q.X1) - w.Danger.X, z = Math.Clamp(w.Danger.Z, q.Z0, q.Z1) - w.Danger.Z, y = q.Middle.Y - w.Danger.Y;
                float d = MathF.Sqrt(x * x + z * z);
                if (MathF.Abs(y) < 5f && d < w.DangerRadius) c *= 1f + 5f * (1f - d / w.DangerRadius);
            }
            return c;
        }

        /// <summary>Finds a way. Both ends move to the nearest standing place first. False when there is none.</summary>
        public bool Find(Vec from, Vec to, in WayRules rules, DungeonPath path)
        {
            path.Clear();
            int a = Near(ref from, 3f), b = Near(ref to, 3f);
            if (a < 0 || b < 0) return false;
            path.Add(from, StepKind.Walk);
            if (a != b && !Search(a, b, from, to, in rules)) { path.Clear(); return false; }
            Pull(a, b, from, to, path);
            path.Next = Math.Min(1, path.Count);
            return true;
        }

        bool Search(int a, int b, Vec from, Vec to, in WayRules rules)
        {
            _run++;
            _heapCount = 0;
            _stamp[a] = _run; _cost[a] = 0f; _entry[a] = from; _from[a] = -1;
            Push(a, 0f);
            while (_heapCount > 0)
            {
                int r = Pop();
                if (r == b) return true;
                if (_closed[r] == _run) continue;
                _closed[r] = _run;
                float price = Price(r, in rules);
                for (int e = _first[r]; e < _first[r + 1]; e++)
                {
                    ref Edge q = ref _edges[e];
                    if (Shut(q.To) || rules.FlatOnly && q.How != StepKind.Walk) continue;
                    if (Rects[q.To].Water ? rules.Water < 0f : rules.Dry < 0f) continue;
                    Vec p = Cross(in q, _entry[r], to);
                    float g = _cost[r] + Vec.Distance(_entry[r], p) * MathF.Abs(price);
                    if (q.How != StepKind.Walk) { g += q.How == StepKind.Ladder ? Vec.Distance(q.A, q.B) * 2.5f : 2.5f + Vec.Distance(q.A, q.B); p = q.B; }
                    if (Rects[q.To].Door >= 0) g += 1.5f;
                    if (_stamp[q.To] == _run && _cost[q.To] <= g + 1e-3f || _closed[q.To] == _run) continue;
                    _stamp[q.To] = _run; _cost[q.To] = g; _entry[q.To] = p; _from[q.To] = e;
                    Push(q.To, g + Vec.Distance(p, to));
                }
            }
            return false;
        }

        int Owner(int edge)
        {
            int lo = 0, hi = Rects.Length;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (_first[m] <= edge) lo = m; else hi = m; }
            return lo;
        }

        /// <summary>Pulls the way tight through the edges it crosses (funnel).</summary>
        void Pull(int a, int b, Vec from, Vec to, DungeonPath path)
        {
            int n = 0;
            for (int r = b; r != a && n < _chain.Length; r = Owner(_from[r])) _chain[n++] = _from[r];
            Vec at = from;
            int k = n - 1;
            while (k >= 0)
            {
                int m = 0;
                while (k >= 0 && _edges[_chain[k]].How == StepKind.Walk)
                {
                    ref Edge e = ref _edges[_chain[k]];
                    Vec inside = Rects[Owner(_chain[k])].Middle;
                    // left and right as seen when crossing
                    float side = (e.B.X - e.A.X) * (inside.Z - e.A.Z) - (e.B.Z - e.A.Z) * (inside.X - e.A.X);
                    _left[m] = side > 0f ? e.B : e.A; _right[m++] = side > 0f ? e.A : e.B;
                    k--;
                }
                if (k < 0) { Funnel(at, to, m, path); return; }
                ref Edge link = ref _edges[_chain[k--]];
                Funnel(at, link.A, m, path);
                path.Add(link.B, link.How);
                at = link.B;
            }
            path.Add(to, StepKind.Walk);
        }

        static float Turn(Vec a, Vec b, Vec c) => (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);

        void Funnel(Vec from, Vec to, int m, DungeonPath path)
        {
            _left[m] = _right[m] = to;
            m++;
            Vec apex = from, l = from, r = from;
            int li = -1, ri = -1;
            for (int i = 0; i < m; i++)
            {
                Vec nl = _left[i], nr = _right[i];
                if (Turn(apex, r, nr) >= 0f)
                {
                    if (Flat(apex, r) || Turn(apex, l, nr) < 0f) { r = nr; ri = i; }
                    else { path.Add(l, StepKind.Walk); apex = l; int s = li; r = l = apex; ri = li = s; i = s; continue; }
                }
                if (Turn(apex, l, nl) <= 0f)
                {
                    if (Flat(apex, l) || Turn(apex, r, nl) > 0f) { l = nl; li = i; }
                    else { path.Add(r, StepKind.Walk); apex = r; int s = ri; r = l = apex; ri = li = s; i = s; continue; }
                }
            }
            path.Add(to, StepKind.Walk);
        }

        static bool Flat(Vec a, Vec b) => MathF.Abs(a.X - b.X) + MathF.Abs(a.Z - b.Z) < 1e-4f;

        // ------------------------------------------------------------------ sound

        /// <summary>
        /// Spreads a noise from a place through rooms, doors and shafts, as far as it carries. Ask
        /// <see cref="Heard"/> afterwards, until the next noise.
        /// </summary>
        public void Spread(Vec from, float carries)
        {
            _hearRun++;
            int a = Near(ref from, 6f);
            if (a < 0) return;
            _heapCount = 0;
            _heardStamp[a] = _hearRun; _heard[a] = 0f; _heardAt[a] = from;
            Push(a, 0f);
            while (_heapCount > 0)
            {
                float d = _rank[0];
                int r = Pop();
                if (d > _heard[r] + 1e-3f) continue;
                for (int e = _first[r]; e < _first[r + 1]; e++)
                {
                    ref Edge q = ref _edges[e];
                    Vec p = q.How == StepKind.Walk ? Nearest(q.A, q.B, _heardAt[r]) : q.B;
                    float g = d + Vec.Distance(_heardAt[r], p) + (Shut(q.To) ? 12f : 0f);
                    if (g > carries || _heardStamp[q.To] == _hearRun && _heard[q.To] <= g) continue;
                    _heardStamp[q.To] = _hearRun; _heard[q.To] = g; _heardAt[q.To] = p;
                    Push(q.To, g);
                }
            }
        }

        static Vec Nearest(Vec a, Vec b, Vec p)
        {
            Vec d = b - a;
            float l = d.LengthSquared();
            return l < 1e-6f ? a : a + d * Math.Clamp(Vec.Dot(p - a, d) / l, 0f, 1f);
        }

        /// <summary>How far the last noise had to travel to somebody standing here, and the way it came in. Infinity = not heard.</summary>
        public float Heard(int rect, Vec at, out Vec cameFrom)
        {
            cameFrom = default;
            if (rect < 0 || _heardStamp[rect] != _hearRun) return float.PositiveInfinity;
            cameFrom = _heardAt[rect];
            return _heard[rect] + Vec.Distance(cameFrom, at);
        }
    }
}
