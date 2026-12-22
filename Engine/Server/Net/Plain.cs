using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Sapien.Online;

/// <summary>
/// Any struct of plain numbers as 32-bit words, to compare it and to send only what differs. New fields travel by themselves.
/// Padding between fields is left out: a copy may hold anything there, and equal values must give equal words.
/// </summary>
public static unsafe class Plain<T> where T : unmanaged
{
    public static readonly int Words = sizeof(T) / 4;
    static readonly uint[] s_mask = Mask();

    static uint[] Mask()
    {
        if (sizeof(T) % 4 != 0) throw new NotSupportedException($"{typeof(T)}: {sizeof(T)} bytes, which is no whole number of words");
        var bytes = new byte[sizeof(T)];
        if (Walk(typeof(T), 0, bytes) != bytes.Length) throw new NotSupportedException($"{typeof(T)} is not laid out field after field");
        var mask = new uint[Words];
        Buffer.BlockCopy(bytes, 0, mask, 0, bytes.Length);
        return mask;
    }

    static FieldInfo[] Fields(Type t) => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    static int SizeOf(Type t) => Type.GetTypeCode(t) switch
    {
        TypeCode.Boolean or TypeCode.Byte or TypeCode.SByte => 1, TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 2,
        TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Double => 8, _ => 4,
    };
    static int Align(Type t) => t.IsEnum || t.IsPrimitive ? SizeOf(t) : Fields(t).Max(f => Align(f.FieldType));

    static int Walk(Type t, int at, byte[] mask)
    {
        if (t.IsEnum || t.IsPrimitive)
        {
            mask.AsSpan(at, SizeOf(t)).Fill(255);
            return at + SizeOf(t);
        }
        int p = at, whole = Align(t), times = t.GetCustomAttribute<InlineArrayAttribute>()?.Length ?? 1;
        for (int i = 0; i < times; i++)
            foreach (var f in Fields(t))
            {
                int a = Align(f.FieldType);
                p = Walk(f.FieldType, (p + a - 1) / a * a, mask);
            }
        return (p + whole - 1) / whole * whole;
    }

    public static bool Same(in T a, in T b)
    {
        fixed (T* p = &a, q = &b)
        {
            uint* u = (uint*)p, v = (uint*)q;
            int i = 0;
            fixed (uint* mask = s_mask)
                for (; i + 8 <= Words; i += 8) if (((Vector256.Load(u + i) ^ Vector256.Load(v + i)) & Vector256.Load(mask + i)) != Vector256<uint>.Zero) return false;
            for (; i < Words; i++) if (((u[i] ^ v[i]) & s_mask[i]) != 0) return false;
        }
        return true;
    }

    /// <summary>Which of the eight words from this one on differ, a bit for each.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Group(uint* u, uint* v, int g)
    {
        if (g + 8 <= Words) return ~Vector256.ExtractMostSignificantBits(Vector256.Equals((Vector256.Load(u + g) ^ Vector256.Load(v + g)) & Vector256.Create(s_mask, g), Vector256<uint>.Zero)) & 255;
        uint m = 0;
        for (int i = g; i < Words; i++) if (((u[i] ^ v[i]) & s_mask[i]) != 0) m |= 1u << i - g;
        return m;
    }

    /// <summary>The numbers of the words in which they differ; gives how many.</summary>
    public static int Differ(in T a, in T b, Span<ushort> which)
    {
        int n = 0;
        fixed (T* p = &a, q = &b)
        {
            uint* u = (uint*)p, v = (uint*)q;
            for (int g = 0; g < Words; g += 8)
                for (uint m = Group(u, v, g); m != 0; m &= m - 1) which[n++] = (ushort)(g + BitOperations.TrailingZeroCount(m));
        }
        return n;
    }

    public static ref uint Word(ref T of, int i) => ref Unsafe.Add(ref Unsafe.As<T, uint>(ref of), i);
    /// <summary>Which word a field is, or begins with.</summary>
    public static int WordOf<F>(ref T of, ref F field) => (int)(Unsafe.ByteOffset(ref Unsafe.As<T, byte>(ref of), ref Unsafe.As<F, byte>(ref field)) / 4);

    /// <summary>16 bits that differ when the values do, but for one time in 65,536. Never 0: that says "I do not know".</summary>
    public static uint Hash(in T a)
    {
        ulong h = 0xCBF29CE484222325UL;
        fixed (T* p = &a)
        {
            uint* u = (uint*)p;
            for (int i = 0; i < Words; i++) h = (h ^ (u[i] & s_mask[i])) * 0x9E3779B97F4A7C15UL ^ h >> 29;
        }
        return Math.Max(1, (uint)(h >> 40) & 0xFFFF);
    }

    /// <summary>The words that differ from what the reader already has, in groups of eight. A small step costs 9 bits, anything else 33.</summary>
    public static void Write(ref BitWriter w, in T now, in T before)
    {
        fixed (T* p = &now, q = &before)
        {
            uint* u = (uint*)p, v = (uint*)q;
            for (int g = 0; g < Words; g += 8)
            {
                uint m = Group(u, v, g);
                w.B(m != 0);
                if (m == 0) continue;
                w.U(m, 8);
                for (int i = g; m != 0; i++, m >>= 1)
                {
                    if ((m & 1) == 0) continue;
                    uint word = u[i] & s_mask[i], step = word - (v[i] & s_mask[i]) + 128;
                    w.B(step < 256);
                    if (step < 256) w.U(step, 8); else w.U(word, 32);
                }
            }
        }
    }

    public static T Read(ref BitReader r, in T before)
    {
        T now = before;
        uint* u = (uint*)&now;
        for (int g = 0; g < Words; g += 8)
        {
            uint m = r.B() ? r.U(8) : 0;
            for (int i = g; m != 0 && i < Words; i++, m >>= 1)
                if ((m & 1) != 0) u[i] = r.B() ? (u[i] & s_mask[i]) + r.U(8) - 128 : r.U(32);
        }
        return now;
    }
}
