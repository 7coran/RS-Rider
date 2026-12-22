using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Sapien.City
{
    /// <summary>
    /// Where people can walk: points joined by straight, free stretches. Made from the level by Tests/CityWalk ("life"), never by hand.
    /// Finding a way is the same on every machine: costs are whole numbers, and equal ones are settled by number.
    /// </summary>
    public sealed class Ways
    {
        public readonly Vector3[] At;
        /// <summary>The stretches from point i are First[i] to First[i + 1].</summary>
        public readonly int[] First, To;
        /// <summary>Decimetres, dearer where it is narrow.</summary>
        public readonly int[] Cost;
        /// <summary>Free room to either side of a stretch, in metres.</summary>
        public readonly float[] Room;

        public Ways(BinaryReader r)
        {
            int n = r.ReadInt32(), m = r.ReadInt32();
            At = new Vector3[n]; First = new int[n + 1]; To = new int[m]; Cost = new int[m]; Room = new float[m];
            for (int i = 0; i < n; i++) { At[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); First[i + 1] = First[i] + r.ReadByte(); }
            for (int i = 0, a = 0; i < m; i++)
            {
                while (First[a + 1] <= i) a++;
                To[i] = r.ReadInt32(); Room[i] = r.ReadByte() * 0.1f;
                Cost[i] = Price(At[a], At[To[i]], Room[i]);
            }
        }

        static int Price(Vector3 a, Vector3 b, float room) => 1 + (int)(Vector3.Distance(a, b) * (room < 1f ? 15f : room < 2f ? 12f : 10f));

        public static void Write(BinaryWriter w, List<Vector3> at, List<(int to, float room)>[] to)
        {
            int m = 0;
            foreach (var l in to) m += l.Count;
            w.Write(at.Count); w.Write(m);
            for (int i = 0; i < at.Count; i++) { w.Write(at[i].X); w.Write(at[i].Y); w.Write(at[i].Z); w.Write(checked((byte)to[i].Count)); }
            foreach (var l in to) foreach (var (b, room) in l) { w.Write(b); w.Write((byte)Math.Clamp((int)(room * 10), 0, 255)); }
        }

        const float Square = 16f;
        Dictionary<(int, int), List<int>> _squares;

        /// <summary>The point nearest to a spot, or -1 when there is none within <paramref name="reach"/>.</summary>
        public int Near(Vector3 at, float reach = 30f)
        {
            var squares = _squares;
            if (squares == null)
            {
                squares = new Dictionary<(int, int), List<int>>();
                for (int i = 0; i < At.Length; i++)
                {
                    var k = ((int)MathF.Floor(At[i].X / Square), (int)MathF.Floor(At[i].Z / Square));
                    if (!squares.TryGetValue(k, out var l)) squares[k] = l = new List<int>();
                    l.Add(i);
                }
                _squares = squares;
            }
            int x = (int)MathF.Floor(at.X / Square), z = (int)MathF.Floor(at.Z / Square), best = -1;
            float least = reach;
            for (int r = 0; r <= (int)(reach / Square) + 1 && (r - 1) * Square <= least; r++)
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx += Math.Abs(dz) == r || r == 0 ? 1 : 2 * r)
                        if (squares.TryGetValue((x + dx, z + dz), out var l))
                            foreach (int i in l)
                            {
                                // a floor above or below is far away
                                var d = At[i] - at; float far = MathF.Sqrt(d.X * d.X + d.Z * d.Z + 9f * d.Y * d.Y);
                                if (far < least || far == least && i < best) { least = far; best = i; }
                            }
            return best;
        }

        /// <summary>
        /// The way out of danger: of all points that can be reached within <paramref name="run"/> metres without coming nearer to it, the way to
        /// the one farthest from it (the first few steps may, since a stall has one way out). Only the point itself when there is no way out.
        /// </summary>
        public int[] Away(int a, Vector3 danger, float run)
        {
            var s = Space();
            s.Turn++; s.Open.Clear();
            s.Seen[a] = s.Turn; s.Best[a] = 0; s.From[a] = -1; s.Open.Enqueue(a, (uint)a);
            int best = a; float most = float.MinValue;
            while (s.Open.TryDequeue(out int p, out long key))
            {
                if (key >> 32 > s.Best[p]) continue;
                float here = Vector3.Distance(At[p], danger), worth = here - s.Best[p] * 0.03f;
                if (worth > most) { most = worth; best = p; }
                for (int i = First[p]; i < First[p + 1]; i++)
                {
                    int q = To[i], cost = s.Best[p] + Cost[i];
                    if (cost > run * 10f || s.Seen[q] == s.Turn && s.Best[q] <= cost || Vector3.Distance(At[q], danger) < here - (p == a ? 12f : 1.5f)) continue;
                    s.Seen[q] = s.Turn; s.Best[q] = cost; s.From[q] = p;
                    s.Open.Enqueue(q, (long)cost << 32 | (uint)q);
                }
            }
            return Back(s, best);
        }

        static int[] Back(Search s, int b)
        {
            int n = 0;
            for (int q = b; q >= 0; q = s.From[q]) n++;
            var way = new int[n];
            for (int q = b; q >= 0; q = s.From[q]) way[--n] = q;
            return way;
        }

        Search Space()
        {
            var s = t_search;
            if (s == null || s.Best.Length < At.Length) t_search = s = new Search { Best = new int[At.Length], From = new int[At.Length], Seen = new int[At.Length] };
            return s;
        }

        /// <summary>One thread's working space.</summary>
        sealed class Search { public int[] Best, From, Seen; public int Turn; public readonly PriorityQueue<int, long> Open = new PriorityQueue<int, long>(); }
        [ThreadStatic] static Search t_search;

        /// <summary>The points from a to b, or null. <paramref name="most"/>: give up on ways longer than this many metres.</summary>
        public int[] Find(int a, int b, float most = 5000f)
        {
            var s = Space();
            s.Turn++; s.Open.Clear();
            var goal = At[b];
            long limit = (long)(most * 15f);
            void Reach(int p, int from, int cost)
            {
                if (s.Seen[p] == s.Turn && s.Best[p] <= cost) return;
                s.Seen[p] = s.Turn; s.Best[p] = cost; s.From[p] = from;
                long whole = cost + (int)(Vector3.Distance(At[p], goal) * 10f);
                if (whole <= limit) s.Open.Enqueue(p, whole << 32 | (uint)p);
            }
            Reach(a, -1, 0);
            while (s.Open.TryDequeue(out int p, out long key))
            {
                if (p == b) return Back(s, b);
                if (key >> 32 > s.Best[p] + (int)(Vector3.Distance(At[p], goal) * 10f)) continue; // reached more cheaply since
                for (int i = First[p]; i < First[p + 1]; i++) Reach(To[i], p, s.Best[p] + Cost[i]);
            }
            return null;
        }

        /// <summary>Free room beside the stretch between two neighbours.</summary>
        public float RoomOf(int a, int b)
        {
            for (int i = First[a]; i < First[a + 1]; i++) if (To[i] == b) return Room[i];
            return 0f;
        }
    }
}
