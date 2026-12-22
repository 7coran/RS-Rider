using System;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>
    /// The open space of a dungeon as columns of a quarter metre: every column lists its stretches of air from
    /// floor to ceiling. Answers "what floor is under this", "can A see B" and "how bright is it here" without
    /// the physics engine, so creatures think the same on the server, in tests and in the cloud.
    /// </summary>
    public sealed class DungeonMap
    {
        public const float Cell = 0.25f;

        /// <summary>One stretch of open air above a floor.</summary>
        public struct Span
        {
            public float Lo, Hi;
            /// <summary>Slope it lies on, or -1 for a level floor.</summary>
            public short Ramp;
            public short Room;
        }

        struct Slope { public float X0, Z0, Y0, Dx, Dz; }
        struct Box { public Vec Lo, Hi; }

        public readonly DungeonPlan Plan;
        public readonly int W, H;
        public readonly float X0, Z0;
        /// <summary>First span of each column (z * W + x), and one past the last column.</summary>
        public readonly int[] First;
        public readonly Span[] Spans;
        readonly Slope[] _slopes;
        readonly Box[] _doors;
        readonly bool[] _open;

        public int Doors => _doors.Length;
        public bool IsOpen(int door) => _open[door];
        /// <summary>Goes up with every door that opens or shuts.</summary>
        public int DoorVersion { get; private set; }

        public void SetDoor(int door, bool open)
        {
            if (_open[door] == open) return;
            _open[door] = open;
            DoorVersion++;
        }

        public DungeonMap(DungeonPlan plan)
        {
            Plan = plan;
            float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f;
            foreach (var a in plan.air) { x0 = Math.Min(x0, a.lo[0]); z0 = Math.Min(z0, a.lo[2]); x1 = Math.Max(x1, a.hi[0]); z1 = Math.Max(z1, a.hi[2]); }
            foreach (var r in plan.ramps)
            {
                x0 = Math.Min(x0, Math.Min(r.a[0], r.b[0]) - r.wide); x1 = Math.Max(x1, Math.Max(r.a[0], r.b[0]) + r.wide);
                z0 = Math.Min(z0, Math.Min(r.a[1], r.b[1]) - r.wide); z1 = Math.Max(z1, Math.Max(r.a[1], r.b[1]) + r.wide);
            }
            X0 = MathF.Floor(x0) - 1f; Z0 = MathF.Floor(z0) - 1f;
            W = (int)MathF.Ceiling((x1 + 1f - X0) / Cell); H = (int)MathF.Ceiling((z1 + 1f - Z0) / Cell);

            _doors = new Box[plan.gates.Length];
            _open = new bool[plan.gates.Length];
            for (int i = 0; i < _doors.Length; i++) _doors[i] = new Box { Lo = V(plan.gates[i].lo), Hi = V(plan.gates[i].hi) };

            // ---- air, as a linked list of intervals per column
            var head = new int[W * H];
            Array.Fill(head, -1);
            var next = new int[1 << 20];
            var part = new Span[1 << 20];
            int n = 0;
            void Add(int c, Span s)
            {
                if (n == part.Length) { Array.Resize(ref part, n * 2); Array.Resize(ref next, n * 2); }
                part[n] = s; next[n] = head[c]; head[c] = n++;
            }
            foreach (var a in plan.air)
            {
                Range(a.lo[0], a.hi[0], X0, W, out int i0, out int i1); Range(a.lo[2], a.hi[2], Z0, H, out int j0, out int j1);
                for (int j = j0; j < j1; j++) for (int i = i0; i < i1; i++) Add(j * W + i, new Span { Lo = a.lo[1], Hi = a.hi[1], Ramp = -1, Room = (short)a.room });
            }
            _slopes = new Slope[plan.ramps.Length];
            for (int k = 0; k < _slopes.Length; k++)
            {
                var r = plan.ramps[k];
                float dx = r.b[0] - r.a[0], dz = r.b[1] - r.a[1], len2 = dx * dx + dz * dz, half = r.wide * 0.5f, len = MathF.Sqrt(len2);
                _slopes[k] = new Slope { X0 = r.a[0], Z0 = r.a[1], Y0 = r.y0, Dx = (r.y1 - r.y0) * dx / len2, Dz = (r.y1 - r.y0) * dz / len2 };
                Range(Math.Min(r.a[0], r.b[0]) - half, Math.Max(r.a[0], r.b[0]) + half, X0, W, out int i0, out int i1);
                Range(Math.Min(r.a[1], r.b[1]) - half, Math.Max(r.a[1], r.b[1]) + half, Z0, H, out int j0, out int j1);
                for (int j = j0; j < j1; j++)
                    for (int i = i0; i < i1; i++)
                    {
                        float px = X(i) - r.a[0], pz = Z(j) - r.a[1], along = (px * dx + pz * dz) / len2, side = (px * dz - pz * dx) / len;
                        if (along < 0f || along > 1f || MathF.Abs(side) > half) continue;
                        float y = r.y0 + (r.y1 - r.y0) * along;
                        Add(j * W + i, new Span { Lo = y, Hi = y + r.high, Ramp = (short)k, Room = -1 });
                    }
            }

            // ---- blocks per column
            var blockHead = new int[W * H];
            Array.Fill(blockHead, -1);
            var blockNext = new System.Collections.Generic.List<int>();
            var blockOf = new System.Collections.Generic.List<int>();
            for (int b = 0; b < plan.solid.Length; b++)
            {
                var s = plan.solid[b];
                Range(s.lo[0], s.hi[0], X0, W, out int i0, out int i1); Range(s.lo[2], s.hi[2], Z0, H, out int j0, out int j1);
                for (int j = j0; j < j1; j++) for (int i = i0; i < i1; i++) { int c = j * W + i; blockNext.Add(blockHead[c]); blockOf.Add(b); blockHead[c] = blockOf.Count - 1; }
            }

            First = new int[W * H + 1];
            var spans = new System.Collections.Generic.List<Span>(n);
            var tmp = new Span[64];
            for (int c = 0; c < W * H; c++)
            {
                First[c] = spans.Count;
                int m = 0;
                for (int k = head[c]; k >= 0 && m < 32; k = next[k])
                {
                    int at = m++;
                    while (at > 0 && tmp[at - 1].Lo > part[k].Lo) { tmp[at] = tmp[at - 1]; at--; }
                    tmp[at] = part[k];
                }
                if (m == 0) continue;
                int u = 0;
                for (int k = 1; k < m; k++)
                    if (tmp[k].Lo <= tmp[u].Hi + 1e-3f) { if (tmp[k].Hi > tmp[u].Hi) tmp[u].Hi = tmp[k].Hi; if (tmp[u].Room < 0 && tmp[u].Ramp < 0) tmp[u].Room = tmp[k].Room; }
                    else tmp[++u] = tmp[k];
                m = u + 1;
                for (int k = blockHead[c]; k >= 0; k = blockNext[k])
                {
                    var s = plan.solid[blockOf[k]];
                    float lo = s.lo[1], hi = s.hi[1];
                    for (int q = 0; q < m; q++)
                    {
                        if (hi <= tmp[q].Lo || lo >= tmp[q].Hi) continue;
                        bool below = lo > tmp[q].Lo + 1e-3f, above = hi < tmp[q].Hi - 1e-3f;
                        if (below && above && m < tmp.Length)
                        {
                            for (int z = m; z > q + 1; z--) tmp[z] = tmp[z - 1];
                            tmp[q + 1] = tmp[q]; tmp[q + 1].Lo = hi; tmp[q + 1].Ramp = -1; tmp[q].Hi = lo;
                            m++; q++;
                        }
                        else if (below) tmp[q].Hi = lo;
                        else if (above) { tmp[q].Lo = hi; tmp[q].Ramp = -1; }
                        else { for (int z = q; z < m - 1; z++) tmp[z] = tmp[z + 1]; m--; q--; }
                    }
                }
                for (int q = 0; q < m; q++) if (tmp[q].Hi - tmp[q].Lo > 0.05f) spans.Add(tmp[q]);
            }
            First[W * H] = spans.Count;
            Spans = spans.ToArray();
        }

        static Vec V(float[] a) => new Vec(a[0], a[1], a[2]);

        /// <summary>Cells whose middle lies between lo and hi.</summary>
        static void Range(float lo, float hi, float origin, int size, out int i0, out int i1)
        {
            i0 = Math.Clamp((int)MathF.Ceiling((lo - origin) / Cell - 0.5f - 1e-3f), 0, size);
            i1 = Math.Clamp((int)MathF.Floor((hi - origin) / Cell - 0.5f + 1e-3f) + 1, 0, size);
        }

        public float X(int i) => X0 + (i + 0.5f) * Cell;
        public float Z(int j) => Z0 + (j + 0.5f) * Cell;
        public int Column(float x, float z)
        {
            int i = (int)MathF.Floor((x - X0) / Cell), j = (int)MathF.Floor((z - Z0) / Cell);
            return i < 0 || j < 0 || i >= W || j >= H ? -1 : j * W + i;
        }

        /// <summary>Exact floor height of a span at a place.</summary>
        public float FloorOf(in Span s, float x, float z)
        {
            if (s.Ramp < 0) return s.Lo;
            var r = _slopes[s.Ramp];
            return r.Y0 + (x - r.X0) * r.Dx + (z - r.Z0) * r.Dz;
        }

        /// <summary>The span whose floor is nearest to y in a column, within reach, or -1.</summary>
        public int SpanNear(int column, float y, float within)
        {
            if (column < 0) return -1;
            int best = -1;
            for (int k = First[column]; k < First[column + 1]; k++)
            {
                float d = MathF.Abs(Spans[k].Lo - y);
                if (d <= within) { within = d; best = k; }
            }
            return best;
        }

        /// <summary>The floor under a point (up to a step above it), or NaN where there is none.</summary>
        public float FloorUnder(Vec p)
        {
            int c = Column(p.X, p.Z);
            if (c < 0) return float.NaN;
            float y = float.NaN;
            for (int k = First[c]; k < First[c + 1]; k++) if (Spans[k].Lo <= p.Y + 0.5f) y = FloorOf(in Spans[k], p.X, p.Z);
            return y;
        }

        /// <summary>Room a point is in, or -1.</summary>
        public int RoomAt(Vec p)
        {
            int c = Column(p.X, p.Z);
            if (c < 0) return -1;
            for (int k = First[c]; k < First[c + 1]; k++) if (p.Y >= Spans[k].Lo - 0.6f && p.Y < Spans[k].Hi) return Spans[k].Room;
            return -1;
        }

        /// <summary>Nothing but air on the straight line between two points. Shut doors block it.</summary>
        public bool Clear(Vec a, Vec b)
        {
            if (!DoorsClear(a, b)) return false;
            float dx = b.X - a.X, dz = b.Z - a.Z, dy = b.Y - a.Y;
            float fx = (a.X - X0) / Cell, fz = (a.Z - Z0) / Cell, gx = dx / Cell, gz = dz / Cell;
            int i = (int)MathF.Floor(fx), j = (int)MathF.Floor(fz), ei = (int)MathF.Floor(fx + gx), ej = (int)MathF.Floor(fz + gz);
            int si = gx > 0 ? 1 : -1, sj = gz > 0 ? 1 : -1;
            float ti = gx != 0f ? 1f / MathF.Abs(gx) : float.MaxValue, tj = gz != 0f ? 1f / MathF.Abs(gz) : float.MaxValue;
            float ni = gx != 0f ? (gx > 0 ? i + 1 - fx : fx - i) * ti : float.MaxValue, nj = gz != 0f ? (gz > 0 ? j + 1 - fz : fz - j) * tj : float.MaxValue;
            float t = 0f;
            for (int guard = Math.Abs(ei - i) + Math.Abs(ej - j) + 2; guard > 0; guard--)
            {
                if (i < 0 || j < 0 || i >= W || j >= H) return false;
                float t1 = Math.Min(1f, Math.Min(ni, nj));
                float y0 = a.Y + dy * t, y1 = a.Y + dy * t1;
                if (y0 > y1) (y0, y1) = (y1, y0);
                int c = j * W + i;
                bool air = false;
                for (int k = First[c]; k < First[c + 1]; k++) if (y0 >= Spans[k].Lo - 0.2f && y1 <= Spans[k].Hi + 1e-3f) { air = true; break; }
                if (!air) return false;
                if (t1 >= 1f) return true;
                t = t1;
                if (ni < nj) { i += si; ni += ti; } else { j += sj; nj += tj; }
            }
            return true;
        }

        bool DoorsClear(Vec a, Vec b)
        {
            for (int d = 0; d < _doors.Length; d++)
            {
                if (_open[d]) continue;
                ref Box q = ref _doors[d];
                float t0 = 0f, t1 = 1f;
                if (Slab(a.X, b.X - a.X, q.Lo.X, q.Hi.X, ref t0, ref t1) && Slab(a.Y, b.Y - a.Y, q.Lo.Y, q.Hi.Y, ref t0, ref t1) && Slab(a.Z, b.Z - a.Z, q.Lo.Z, q.Hi.Z, ref t0, ref t1)) return false;
            }
            return true;
        }

        static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-6f) return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Math.Max(t0, a); t1 = Math.Min(t1, b);
            return t0 <= t1;
        }

        /// <summary>The door a place stands in (grown by r), or -1.</summary>
        public int DoorAt(float x, float y, float z, float r)
        {
            for (int d = 0; d < _doors.Length; d++)
            {
                ref Box q = ref _doors[d];
                if (x > q.Lo.X - r && x < q.Hi.X + r && z > q.Lo.Z - r && z < q.Hi.Z + r && y > q.Lo.Y - 0.5f && y < q.Hi.Y) return d;
            }
            return -1;
        }

        /// <summary>0 = as dark as it gets, 1 = under a lamp.</summary>
        public float Light(Vec p)
        {
            float best = 0f;
            foreach (var l in Plan.lamps)
            {
                float dx = p.X - l.at[0], dy = p.Y - l.at[1], dz = p.Z - l.at[2];
                float d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d < l.reach) best = Math.Max(best, 1f - d / l.reach);
            }
            return Math.Min(1f, best * 1.6f);
        }
    }
}
