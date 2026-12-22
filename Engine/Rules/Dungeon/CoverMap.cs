using System;
using System.Collections.Generic;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>
    /// Every place to stand right behind stone: beside piers, blocks and door jambs. Each knows from which of 16
    /// directions it is sheltered, so finding cover from somebody is a look at the places near by.
    /// </summary>
    public sealed class CoverMap
    {
        public struct Spot
        {
            public Vec At;
            /// <summary>Bit per direction (0 = north, clockwise) with stone within a stride at chest height.</summary>
            public ushort Sheltered;
        }

        const float Bucket = 6f;
        public readonly Spot[] Spots;
        readonly DungeonMap _map;
        readonly DungeonNav _nav;
        readonly int[] _first, _list;
        readonly int _w, _h;

        public CoverMap(DungeonNav nav)
        {
            _nav = nav; _map = nav.Map;
            var found = new List<Spot>();
            for (int r = 0; r < nav.Rects.Length; r++)
            {
                if (!nav.InMain(r)) continue;
                var q = nav.Rects[r];
                // Along the edges only: the middle of a floor shelters nobody.
                for (float x = q.X0 + 0.125f; x < q.X1; x += 0.75f) { Try(r, x, q.Z0 + 0.125f, found); Try(r, x, q.Z1 - 0.125f, found); }
                for (float z = q.Z0 + 0.875f; z < q.Z1 - 0.5f; z += 0.75f) { Try(r, q.X0 + 0.125f, z, found); Try(r, q.X1 - 0.125f, z, found); }
            }
            Spots = found.ToArray();
            _w = (int)(_map.W * DungeonMap.Cell / Bucket) + 1; _h = (int)(_map.H * DungeonMap.Cell / Bucket) + 1;
            _first = new int[_w * _h + 1];
            foreach (var s in Spots) _first[Key(s.At) + 1]++;
            for (int i = 0; i < _w * _h; i++) _first[i + 1] += _first[i];
            _list = new int[Spots.Length];
            var fill = (int[])_first.Clone();
            for (int i = 0; i < Spots.Length; i++) _list[fill[Key(Spots[i].At)]++] = i;
        }

        int Key(Vec p) => (int)((p.Z - _map.Z0) / Bucket) * _w + (int)((p.X - _map.X0) / Bucket);

        static readonly Vec[] s_round = Round();
        static Vec[] Round()
        {
            var v = new Vec[16];
            for (int i = 0; i < 16; i++) v[i] = new Vec(MathF.Sin(i * MathF.PI / 8f), 0f, MathF.Cos(i * MathF.PI / 8f));
            return v;
        }

        /// <summary>Which of the 16 directions a vector points in.</summary>
        public static int Direction(Vec d) => ((int)MathF.Round(MathF.Atan2(d.X, d.Z) * (8f / MathF.PI)) + 16) & 15;

        void Try(int rect, float x, float z, List<Spot> found)
        {
            Vec p = new Vec(x, _nav.Rects[rect].YAt(x, z), z), chest = p + new Vec(0f, 1.2f, 0f);
            int mask = 0, n = 0;
            for (int i = 0; i < 16; i++) if (!_map.Clear(chest, chest + s_round[i] * 1.4f)) { mask |= 1 << i; n++; }
            if (n < 2 || n > 12) return;
            for (int i = found.Count - 1; i >= 0 && i > found.Count - 60; i--) if (Vec.DistanceSquared(found[i].At, p) < 0.3f) return;
            found.Add(new Spot { At = p, Sheltered = (ushort)mask });
        }

        /// <summary>Calls back for every spot within a distance (planar) on about the same floor. Allocation-free with a cached delegate.</summary>
        public void Near(Vec at, float within, Func<int, bool> visit)
        {
            int x0 = Math.Max(0, (int)((at.X - within - _map.X0) / Bucket)), x1 = Math.Min(_w - 1, (int)((at.X + within - _map.X0) / Bucket));
            int z0 = Math.Max(0, (int)((at.Z - within - _map.Z0) / Bucket)), z1 = Math.Min(_h - 1, (int)((at.Z + within - _map.Z0) / Bucket));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    for (int k = _first[z * _w + x]; k < _first[z * _w + x + 1]; k++)
                    {
                        Vec d = Spots[_list[k]].At - at;
                        if (d.X * d.X + d.Z * d.Z <= within * within && MathF.Abs(d.Y) < 5f && !visit(_list[k])) return;
                    }
        }
    }
}
