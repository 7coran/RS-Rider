using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace NetLab
{
    /// <summary>
    /// "Is there anything here at all?", asked before the collision library. Most of what a moving player asks has the answer no:
    /// the space ahead is free, the space above is free, nobody is stuck in a wall. The world's boxes lie in a grid of 8 m squares,
    /// eight boxes to a comparison. Never says no when the library would find something: it compares whole outlines, a little wide.
    /// </summary>
    static unsafe class Boxes
    {
        public static bool Ask = true, Vector = Avx2.IsSupported;
        const float Side = 8f, Wide = 0.002f; const int Across = 512; // 4 km; whatever lies outside is asked of the library
        static readonly List<(Vector3 lo, Vector3 hi)> s_all = new(); static float* s_lines; static int[] s_from, s_count; static bool s_ready;

        public static void Clear() { s_all.Clear(); s_ready = false; }
        public static void Add(Vector3 c, Vector3 h, Quaternion q)
        {
            Vector3 x = Vector3.Transform(new Vector3(h.X, 0, 0), q), y = Vector3.Transform(new Vector3(0, h.Y, 0), q), z = Vector3.Transform(new Vector3(0, 0, h.Z), q);
            var r = new Vector3(MathF.Abs(x.X) + MathF.Abs(y.X) + MathF.Abs(z.X) + Wide, MathF.Abs(x.Y) + MathF.Abs(y.Y) + MathF.Abs(z.Y) + Wide, MathF.Abs(x.Z) + MathF.Abs(y.Z) + MathF.Abs(z.Z) + Wide); s_all.Add((c - r, c + r));
        }
        static int Cell(float v) => (int)MathF.Floor(v / Side) + Across / 2;
        /// <summary>Per square: its boxes in groups of eight, each group six lines of eight numbers (low x y z, high x y z).</summary>
        public static void Build()
        {
            var lists = new List<int>[Across * Across];
            for (int i = 0; i < s_all.Count; i++) { var (lo, hi) = s_all[i]; for (int z = Math.Max(0, Cell(lo.Z)); z <= Math.Min(Across - 1, Cell(hi.Z)); z++) for (int x = Math.Max(0, Cell(lo.X)); x <= Math.Min(Across - 1, Cell(hi.X)); x++) (lists[z * Across + x] ??= new()).Add(i); }
            s_from = new int[Across * Across]; s_count = new int[Across * Across]; int groups = 0; for (int k = 0; k < lists.Length; k++) { s_from[k] = groups; s_count[k] = ((lists[k]?.Count ?? 0) + 7) / 8; groups += s_count[k]; }
            if (s_lines != null) NativeMemory.AlignedFree(s_lines); s_lines = (float*)NativeMemory.AlignedAlloc((nuint)Math.Max(1, groups) * 48 * 4, 64);
            for (int k = 0; k < lists.Length; k++) for (int j = 0; j < s_count[k] * 8; j++)
            {
                float* g = s_lines + (s_from[k] + j / 8) * 48 + j % 8; var (lo, hi) = j < lists[k].Count ? s_all[lists[k][j]] : (Vector3.One * 1e9f, Vector3.One * -1e9f); g[0] = lo.X; g[8] = lo.Y; g[16] = lo.Z; g[24] = hi.X; g[32] = hi.Y; g[40] = hi.Z;
            }
            s_ready = true;
        }
        /// <summary>False only when no box reaches into this space.</summary>
        public static bool Any(Vector3 lo, Vector3 hi)
        {
            if (!Ask || !s_ready) return true; int x0 = Cell(lo.X), x1 = Cell(hi.X), z0 = Cell(lo.Z), z1 = Cell(hi.Z); if (x0 < 0 || z0 < 0 || x1 >= Across || z1 >= Across || (x1 - x0 + 1) * (z1 - z0 + 1) > 16) return true;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
            {
                int k = z * Across + x; float* g = s_lines + s_from[k] * 48;
                for (int n = s_count[k]; n > 0; n--, g += 48)
                {
                    if (Vector)
                    {
                        var a = Avx.And(Avx.CompareLessThanOrEqual(Avx.LoadVector256(g + 8), Vector256.Create(hi.Y)), Avx.CompareGreaterThanOrEqual(Avx.LoadVector256(g + 32), Vector256.Create(lo.Y)));
                        var b = Avx.And(Avx.CompareLessThanOrEqual(Avx.LoadVector256(g), Vector256.Create(hi.X)), Avx.CompareGreaterThanOrEqual(Avx.LoadVector256(g + 24), Vector256.Create(lo.X)));
                        var c = Avx.And(Avx.CompareLessThanOrEqual(Avx.LoadVector256(g + 16), Vector256.Create(hi.Z)), Avx.CompareGreaterThanOrEqual(Avx.LoadVector256(g + 40), Vector256.Create(lo.Z)));
                        if (Avx.MoveMask(Avx.And(a, Avx.And(b, c))) != 0) return true;
                    }
                    else for (int i = 0; i < 8; i++) if (g[8 + i] <= hi.Y && g[32 + i] >= lo.Y && g[i] <= hi.X && g[24 + i] >= lo.X && g[16 + i] <= hi.Z && g[40 + i] >= lo.Z) return true;
                }
            }
            return false;
        }
    }
}
