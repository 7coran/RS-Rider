using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace NetLab
{
    /// <summary>
    /// The few loops that every player's packet runs over the whole crowd, twice: in plain C#, and eight characters at a time
    /// with the processor's vector instructions (AVX2). Both give the same bits: the same sums in the same order, and no fused
    /// multiply-add, which would round differently.
    /// </summary>
    static unsafe class Fast
    {
        /// <summary>Vector instructions or the plain loops.</summary>
        public static bool Vector = Avx2.IsSupported;

        /// <summary>From where and which way somebody looks.</summary>
        public struct Eye { public float X, Y, Z, Fx, Fy, Fz, Gx, Gz; public bool ByLook; }

        /// <summary>
        /// How near everybody is, for choosing who gets told one by one: the distance, made shorter for whoever stands in the
        /// crosshair or is already in the circle and longer behind the back. Out of range = infinite. Returns how many are in range.
        /// </summary>
        public static int Keys(float[] px, float[] py, float[] pz, byte[] slotOf, int n, in Eye eye, float range, float[] key)
        {
            int i = 0, found = 0;
            if (Vector)
            {
                fixed (float* x = px, y = py, z = pz, k = key) fixed (byte* slot = slotOf)
                {
                    var ex = Vector256.Create(eye.X); var ey = Vector256.Create(eye.Y); var ez = Vector256.Create(eye.Z); var fx = Vector256.Create(eye.Fx); var fy = Vector256.Create(eye.Fy); var fz = Vector256.Create(eye.Fz);
                    var most = Vector256.Create(range * range); var inf = Vector256.Create(float.PositiveInfinity); var none = Vector256.Create(255); var look = eye.ByLook ? Vector256<float>.AllBitsSet : Vector256<float>.Zero; var one = Vector256.Create(1f);
                    var c70 = Vector256.Create(70f); var c985 = Vector256.Create(0.985f); var c03 = Vector256.Create(0.3f); var c12 = Vector256.Create(12f); var half = Vector256.Create(0.5f); var c15 = Vector256.Create(1.5f); var c08 = Vector256.Create(0.8f);
                    for (; i + 8 <= n; i += 8)
                    {
                        var dx = Avx.Subtract(Avx.LoadVector256(x + i), ex); var dy = Avx.Subtract(Avx.LoadVector256(y + i), ey); var dz = Avx.Subtract(Avx.LoadVector256(z + i), ez);
                        var xx = Avx.Multiply(dx, dx); var zz = Avx.Multiply(dz, dz); var d2 = Avx.Add(Avx.Add(xx, Avx.Multiply(dy, dy)), zz); var far = Avx.CompareGreaterThan(d2, most); int miss = Avx.MoveMask(far);
                        if (miss == 255) { Avx.Store(k + i, inf); continue; }
                        found += 8 - BitOperations.PopCount((uint)miss); var d = Avx.Sqrt(d2); var ahead = Avx.Multiply(dx, fx); var flatAhead = Avx.Add(ahead, Avx.Multiply(dz, fz));
                        var aim = Avx.And(Avx.CompareLessThan(d, c70), Avx.CompareGreaterThan(Avx.Add(Avx.Add(ahead, Avx.Multiply(dy, fy)), Avx.Multiply(dz, fz)), Avx.Multiply(c985, d)));
                        d = Avx.Multiply(d, Avx.BlendVariable(one, c03, aim));
                        var behind = Avx.And(look, Avx.And(Avx.CompareGreaterThan(d, c12), Avx.CompareLessThan(flatAhead, Avx.Multiply(half, Avx.Sqrt(Avx.Add(xx, zz)))))); d = Avx.Multiply(d, Avx.BlendVariable(one, c15, behind));
                        var known = Avx2.CompareEqual(Avx2.ConvertToVector256Int32(slot + i), none).AsSingle(); d = Avx.Multiply(d, Avx.BlendVariable(c08, one, known));
                        Avx.Store(k + i, Avx.BlendVariable(d, inf, far));
                    }
                }
            }
            for (; i < n; i++) { key[i] = Key(px[i], py[i], pz[i], slotOf[i] != 255, in eye, range); if (!float.IsPositiveInfinity(key[i])) found++; }
            return found;
        }

        public static float Key(float x, float y, float z, bool known, in Eye eye, float range)
        {
            float dx = x - eye.X, dy = y - eye.Y, dz = z - eye.Z, d2 = dx * dx + dy * dy + dz * dz; if (d2 > range * range) return float.PositiveInfinity;
            float d = MathF.Sqrt(d2); if (d < 70f && dx * eye.Fx + dy * eye.Fy + dz * eye.Fz > 0.985f * d) d *= 0.3f;
            if (eye.ByLook && d > 12f && dx * eye.Fx + dz * eye.Fz < 0.5f * MathF.Sqrt(dx * dx + dz * dz)) d *= 1.5f; return known ? d * 0.8f : d;
        }

        /// <summary>Everybody whose key is at most <paramref name="most"/>, in order, as key and id. Stops early once the list is full.</summary>
        public static int Below(float[] key, int n, float most, float[] keyOut, int[] idOut)
        {
            int i = 0, m = 0, room = Math.Min(keyOut.Length, idOut.Length) - 8;
            if (Vector)
            {
                fixed (float* k = key, ko = keyOut) fixed (int* io = idOut)
                {
                    var top = Vector256.Create(most); var ids = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7);
                    for (; i + 8 <= n && m < room; i += 8)
                    {
                        var v = Avx.LoadVector256(k + i); int hit = Avx.MoveMask(Avx.CompareLessThanOrEqual(v, top)); if (hit == 0) continue; var pull = Avx2.ConvertToVector256Int32(s_pull + hit * 8);
                        Avx.Store(ko + m, Avx2.PermuteVar8x32(v, pull)); Avx.Store(io + m, Avx2.PermuteVar8x32(Avx2.Add(ids, Vector256.Create(i)), pull)); m += BitOperations.PopCount((uint)hit);
                    }
                }
            }
            for (; i < n && m < room; i++) if (key[i] <= most) { keyOut[m] = key[i]; idOut[m++] = i; }
            return m;
        }
        /// <summary>For each of the 256 ways eight lanes can be hit: which lanes to move to the front.</summary>
        static readonly byte* s_pull = Pull();
        static byte* Pull() { var p = (byte*)NativeMemory.AlignedAlloc(2048, 64); for (int m = 0; m < 256; m++) { int k = 0; for (int b = 0; b < 8; b++) if ((m >> b & 1) != 0) p[m * 8 + k++] = (byte)b; while (k < 8) p[m * 8 + k++] = 0; } return p; }

        /// <summary>
        /// How much each of the close circle is due by now, by distance and by where the player looks; writes down who is to be
        /// told as sortable numbers. Slots in <paramref name="special"/> (leaving, hidden, party, opponents) are left alone for the caller.
        /// </summary>
        public static int Rates(BigPlayer c, float[] px, float[] py, float[] pz, int[] changed, in Eye eye, float near, ulong special0, ulong special1, ulong[] pick)
        {
            int m = 0;
            if (Vector)
            {
                fixed (float* x = px, y = py, z = pz) fixed (int* chg = changed)
                {
                    float* due = c.Due; int* who = c.Who, bas = c.Base;
                    var ex = Vector256.Create(eye.X); var ey = Vector256.Create(eye.Y); var ez = Vector256.Create(eye.Z); var gx = Vector256.Create(eye.Gx); var gz = Vector256.Create(eye.Gz); var one = Vector256.Create(1f); var nearV = Vector256.Create(near);
                    var c966 = Vector256.Create(0.966f); var half = Vector256.Create(0.5f); var c12 = Vector256.Create(12f); var c35 = Vector256.Create(0.35f); var look = eye.ByLook ? Vector256<float>.AllBitsSet : Vector256<float>.Zero; var bar = Vector256.Create(0.999f); var bit = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
                    for (int q = 0; q < BigPlayer.Slots; q += 8)
                    {
                        int skip = (int)((q < 64 ? special0 >> q : special1 >> (q - 64)) & 255); if (skip == 255) continue;
                        var w = Avx.LoadVector256(who + q); var dx = Avx.Subtract(Avx2.GatherVector256(x, w, 4), ex); var dy = Avx.Subtract(Avx2.GatherVector256(y, w, 4), ey); var dz = Avx.Subtract(Avx2.GatherVector256(z, w, 4), ez);
                        var fresh = Avx2.CompareGreaterThan(Avx2.GatherVector256(chg, w, 4), Avx.LoadVector256(bas + q)).AsSingle(); var xx = Avx.Multiply(dx, dx); var zz = Avx.Multiply(dz, dz);
                        var d = Avx.Sqrt(Avx.Add(Avx.Add(xx, Avx.Multiply(dy, dy)), zz)); var close = Avx.CompareLessThan(d, nearV); var ahead = Avx.Add(Avx.Multiply(dx, gx), Avx.Multiply(dz, gz));
                        var rate = Avx.Divide(nearV, d); var front = Avx.CompareGreaterThan(ahead, Avx.Multiply(c966, d)); var behind = Avx.And(look, Avx.And(Avx.CompareGreaterThan(d, c12), Avx.CompareLessThan(ahead, Avx.Multiply(half, Avx.Sqrt(Avx.Add(xx, zz))))));
                        rate = Avx.Multiply(rate, Avx.BlendVariable(one, c35, behind)); rate = Avx.BlendVariable(rate, one, Avx.Or(close, front));
                        var was = Avx.LoadVector256(due + q); var now = Avx.And(Avx.Add(was, rate), fresh); var mine = Avx2.CompareEqual(Avx2.And(Vector256.Create(skip), bit), bit).AsSingle(); Avx.Store(due + q, Avx.BlendVariable(now, was, mine));
                        int hit = Avx.MoveMask(Avx.CompareGreaterThanOrEqual(now, bar)) & ~skip; while (hit != 0) { int k = q + BitOperations.TrailingZeroCount(hit); hit &= hit - 1; pick[m++] = Order(due[k], k); }
                    }
                    return m;
                }
            }
            for (int q = 0; q < BigPlayer.Slots; q++)
            {
                if (((q < 64 ? special0 >> q : special1 >> (q - 64)) & 1) != 0) continue; int e = c.Who[q]; if (changed[e] <= c.Base[q]) { c.Due[q] = 0f; continue; }
                float dx = px[e] - eye.X, dy = py[e] - eye.Y, dz = pz[e] - eye.Z; c.Due[q] += Rate(dx, dy, dz, in eye, near, false, false); if (c.Due[q] >= 0.999f) pick[m++] = Order(c.Due[q], q);
            }
            return m;
        }
        public static float Rate(float dx, float dy, float dz, in Eye eye, float near, bool fighting, bool party)
        {
            float d = MathF.Sqrt(dx * dx + dy * dy + dz * dz); if (d < near) return 1f; float ahead = dx * eye.Gx + dz * eye.Gz; if (ahead > 0.966f * d || fighting) return 1f;
            float rate = near / d; return eye.ByLook && d > 12f && ahead < 0.5f * MathF.Sqrt(dx * dx + dz * dz) && !party ? rate * 0.35f : rate;
        }
        /// <summary>Which of a character's sixteen numbers differ, one bit each.</summary>
        public static uint Differ(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
        {
            if (Vector && a.Length >= 16 && b.Length >= 16)
                fixed (int* x = a, y = b) return ~((uint)Avx.MoveMask(Avx2.CompareEqual(Avx.LoadVector256(x), Avx.LoadVector256(y)).AsSingle()) | (uint)Avx.MoveMask(Avx2.CompareEqual(Avx.LoadVector256(x + 8), Avx.LoadVector256(y + 8)).AsSingle()) << 8) & 0xFFFF;
            uint m = 0; for (int i = 0; i < 16; i++) if (a[i] != b[i]) m |= 1u << i; return m;
        }

        /// <summary>Which of the owner's private numbers changed since they were last confirmed, at most so many.</summary>
        public static int Newer(int[] changed, int[] known, int n, byte[] which, int most)
        {
            int i = 0, m = 0;
            if (Vector) fixed (int* a = changed, b = known) for (; i + 8 <= n; i += 8) { int hit = Avx.MoveMask(Avx2.CompareGreaterThan(Avx.LoadVector256(a + i), Avx.LoadVector256(b + i)).AsSingle()); while (hit != 0) { if (m == most) return m; which[m++] = (byte)(i + BitOperations.TrailingZeroCount(hit)); hit &= hit - 1; } }
            for (; i < n && m < most; i++) if (changed[i] > known[i]) which[m++] = (byte)i;
            return m;
        }

        [ThreadStatic] static ulong[] t_sorted;
        /// <summary>Lowest first. How overdue somebody is lies between 1 and a few, so sixty-four drawers nearly sort it, and one pass finishes.</summary>
        public static void Sort(ulong[] a, int n)
        {
            var to = t_sorted ??= new ulong[BigPlayer.Slots]; int* count = stackalloc int[65]; for (int i = 0; i < 65; i++) count[i] = 0;
            for (int i = 0; i < n; i++) count[Drawer(a[i]) + 1]++; for (int i = 0; i < 64; i++) count[i + 1] += count[i]; for (int i = 0; i < n; i++) to[count[Drawer(a[i])]++] = a[i];
            a[0] = to[0]; for (int i = 1; i < n; i++) { ulong v = to[i]; int j = i - 1; while (j >= 0 && a[j] > v) { a[j + 1] = a[j]; j--; } a[j + 1] = v; }
        }
        static int Drawer(ulong v) => 63 - Math.Min(63, (int)((uint.MaxValue - (uint)(v >> 32)) - 0x3F7FBE77u >> 19)); // steps of a sixteenth above 0.999, wider farther up

        /// <summary>A number that sorts the most overdue first and, at a tie, the lower slot.</summary>
        public static ulong Order(float due, int slot) => (ulong)(uint.MaxValue - BitConverter.SingleToUInt32Bits(due)) << 32 | (uint)slot;
    }
}
