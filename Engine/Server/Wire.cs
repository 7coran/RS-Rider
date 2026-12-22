using System;
using System.Numerics;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;
using Sapien.Abilities;


namespace NetLab
{
    /// <summary>What everybody may know about a character: 16 numbers. Private things are not in here.</summary>
    public static class Pub
    {
        public const int Words = 16;
        public const int X = 0, Y = 1, Z = 2, Yaw = 3, Pitch = 4, Flags = 5, Hp = 6, Skill = 7, SkillStart = 8, Off = 9, OffStart = 10, Shots = 11, G0 = 12, G1 = 13, G2 = 14, G3 = 15;
        /// <summary>Positions travel in 4 mm steps.</summary>
        public const float PosScale = 250f;
        public static int P(float v) => (int)MathF.Round(v * PosScale);
        public static float F(int v) => v / PosScale;

        public static void Write(ref BitWriter w, ReadOnlySpan<int> s, ReadOnlySpan<int> b)
        {
            bool move = s[0] != b[0] || s[1] != b[1] || s[2] != b[2];
            w.B(move);
            if (move) { w.Diff(s[0] - b[0]); w.Diff(s[1] - b[1]); w.Diff(s[2] - b[2]); }
            bool turn = s[Yaw] != b[Yaw] || s[Pitch] != b[Pitch];
            w.B(turn);
            if (turn) { w.Diff(s[Yaw] - b[Yaw]); w.Diff(s[Pitch] - b[Pitch]); }
            uint mask = Fast.Differ(s, b) >> Flags;
            w.B(mask != 0);
            if (mask == 0) return;
            w.U(mask, Words - Flags);
            for (; mask != 0; mask &= mask - 1) { int i = Flags + System.Numerics.BitOperations.TrailingZeroCount(mask); w.Diff(s[i] - b[i]); }
        }

        public static void Read(ref BitReader r, Span<int> s, ReadOnlySpan<int> b)
        {
            b.CopyTo(s);
            if (r.B()) { s[0] += r.Diff(); s[1] += r.Diff(); s[2] += r.Diff(); }
            if (r.B()) { s[Yaw] += r.Diff(); s[Pitch] += r.Diff(); }
            if (!r.B()) return;
            uint mask = r.U(Words - Flags);
            for (int i = Flags; i < Words; i++) if ((mask & 1u << (i - Flags)) != 0) s[i] += r.Diff();
        }
    }


    /// <summary>
    /// Exact copy of <see cref="Own"/> as 32-bit words. Padding between fields is masked out, because the
    /// compiler may leave anything in it: two equal states must give equal words and equal hashes.
    /// </summary>
    public static unsafe class OwnWire
    {
        public static readonly int Words = Unsafe.SizeOf<Own>() / 4;
        static readonly uint[] s_mask = Mask();
        static readonly uint[] s_base = Base();

        static uint[] Base() { var o = new Own { M = MotorState.Initial }; var w = new uint[Words]; ToWords(in o, w); return w; }

        static uint[] Mask()
        {
            var bytes = new byte[Unsafe.SizeOf<Own>()];
            int end = Walk(typeof(Own), 0, bytes, out int align);
            end = (end + align - 1) / align * align;
            if (end != bytes.Length) throw new Exception($"layout {end} is not {bytes.Length}");
            var m = new uint[Words];
            Buffer.BlockCopy(bytes, 0, m, 0, bytes.Length);
            return m;
        }

        static int Walk(Type t, int at, byte[] mask, out int align)
        {
            if (t.IsEnum) t = Enum.GetUnderlyingType(t);
            if (t.IsPrimitive)
            {
                align = t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte) ? 1 : t == typeof(short) || t == typeof(ushort) ? 2 : t == typeof(long) || t == typeof(ulong) || t == typeof(double) ? 8 : 4;
                for (int i = 0; i < align; i++) mask[at + i] = 255;
                return at + align;
            }
            align = 1; int p = at;
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                int a = AlignOf(f.FieldType); align = Math.Max(align, a);
                p = (p + a - 1) / a * a;
                p = Walk(f.FieldType, p, mask, out _);
            }
            return (p + align - 1) / align * align;
        }

        static int AlignOf(Type t)
        {
            if (t.IsEnum) t = Enum.GetUnderlyingType(t);
            if (t.IsPrimitive) return t == typeof(bool) || t == typeof(byte) || t == typeof(sbyte) ? 1 : t == typeof(short) || t == typeof(ushort) ? 2 : t == typeof(long) || t == typeof(ulong) || t == typeof(double) ? 8 : 4;
            int a = 1;
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)) a = Math.Max(a, AlignOf(f.FieldType));
            return a;
        }

        public static void ToWords(in Own o, Span<uint> w)
        {
            fixed (Own* p = &o) { uint* u = (uint*)p; for (int i = 0; i < Words; i++) w[i] = u[i] & s_mask[i]; }
        }

        public static uint Hash(in Own o)
        {
            ulong h = 0xCBF29CE484222325UL;
            fixed (Own* p = &o) { uint* u = (uint*)p; for (int i = 0; i < Words; i++) h = (h ^ (u[i] & s_mask[i])) * 0x9E3779B97F4A7C15UL ^ h >> 29; }
            return (uint)(h >> 40) & 0xFFFF;
        }

        public static bool Same(in Own a, in Own b)
        {
            fixed (Own* p = &a, q = &b) { uint* u = (uint*)p, v = (uint*)q; for (int i = 0; i < Words; i++) if (((u[i] ^ v[i]) & s_mask[i]) != 0) return false; }
            return true;
        }

        /// <summary>Words that differ from a fresh character, in groups of eight.</summary>
        public static void Write(ref BitWriter w, in Own o)
        {
            Span<uint> s = stackalloc uint[Words]; ToWords(in o, s);
            for (int g = 0; g < Words; g += 8)
            {
                uint m = 0; int n = Math.Min(8, Words - g);
                for (int i = 0; i < n; i++) if (s[g + i] != s_base[g + i]) m |= 1u << i;
                w.B(m != 0); if (m == 0) continue;
                w.U(m, 8);
                for (int i = 0; i < n; i++) if ((m & 1u << i) != 0) w.U(s[g + i], 32);
            }
        }

        public static void Read(ref BitReader r, ref Own o)
        {
            fixed (Own* p = &o)
            {
                uint* u = (uint*)p;
                for (int g = 0; g < Words; g += 8)
                {
                    int n = Math.Min(8, Words - g); uint m = r.B() ? r.U(8) : 0;
                    for (int i = 0; i < n; i++) u[g + i] = (m & 1u << i) != 0 ? r.U(32) : s_base[g + i];
                }
            }
        }
    }
}
