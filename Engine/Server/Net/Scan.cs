using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Sapien.Online;

/// <summary>The loops that every player's packet runs over the whole crowd, eight at a time.</summary>
static class Scan
{
    /// <summary>Where somebody is and which way they look; Flat is the same way without up and down.</summary>
    public readonly struct Eye(Vector3 at, Vector3 way, Vector3 flat) { public readonly Vector3 At = at, Way = way, Flat = flat; }

    /// <summary>
    /// How near everybody is, for choosing who is told one by one: the distance, made shorter for whoever stands in the crosshair or is in
    /// the circle already, longer behind the back. Out of range = infinite; the range is a little longer for those in the circle. Gives how many are in range.
    /// </summary>
    public static int Keys(float[] px, float[] py, float[] pz, byte[] slotOf, int n, in Eye eye, float enter, float leave, float[] key)
    {
        int i = 0, found = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> V(float v) => Vector256.Create(v);
            var (ex, ey, ez, fx, fy, fz, gx, gz) = (V(eye.At.X), V(eye.At.Y), V(eye.At.Z), V(eye.Way.X), V(eye.Way.Y), V(eye.Way.Z), V(eye.Flat.X), V(eye.Flat.Z));
            var (most, some, none) = (V(leave * leave), V(enter * enter), V(float.PositiveInfinity));
            ref float x = ref px[0], y = ref py[0], z = ref pz[0], k = ref key[0];
            ref byte slot = ref slotOf[0];
            for (; i + 8 <= n; i += 8)
            {
                nuint at = (nuint)i;
                var dx = Vector256.LoadUnsafe(ref x, at) - ex;
                var dy = Vector256.LoadUnsafe(ref y, at) - ey;
                var dz = Vector256.LoadUnsafe(ref z, at) - ez;
                var d2 = dx * dx + dy * dy + dz * dz;
                if (Vector256.GreaterThanAll(d2, most)) { none.StoreUnsafe(ref k, at); continue; }
                var known = ~Vector256.Equals(Vector256.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe8(ref slot, i)).AsByte()).ToVector256Unsafe()).AsInt32(), Vector256.Create(255)).AsSingle();
                var far = Vector256.GreaterThan(d2, Vector256.ConditionalSelect(known, most, some));
                uint miss = Vector256.ExtractMostSignificantBits(far);
                found += 8 - BitOperations.PopCount(miss);
                var d = Vector256.Sqrt(d2);
                var aimed = Vector256.LessThan(d, V(70f)) & Vector256.GreaterThan(dx * fx + dy * fy + dz * fz, V(0.985f) * d);
                var behind = Vector256.GreaterThan(d, V(12f)) & Vector256.LessThan(dx * gx + dz * gz, V(0.5f) * d);
                d *= Vector256.ConditionalSelect(aimed, V(0.3f), V(1f)) * Vector256.ConditionalSelect(behind, V(1.5f), V(1f)) * Vector256.ConditionalSelect(known, V(0.8f), V(1f));
                Vector256.ConditionalSelect(far, none, d).StoreUnsafe(ref k, at);
            }
        }
        for (; i < n; i++)
        {
            key[i] = Key(new(px[i], py[i], pz[i]), slotOf[i] != 255, in eye, slotOf[i] != 255 ? leave : enter);
            if (!float.IsPositiveInfinity(key[i])) found++;
        }
        return found;
    }

    static ulong Unsafe8(ref byte from, int at) => System.Runtime.CompilerServices.Unsafe.ReadUnaligned<ulong>(ref System.Runtime.CompilerServices.Unsafe.Add(ref from, at));

    public static float Key(Vector3 p, bool known, in Eye eye, float range)
    {
        var to = p - eye.At;
        float d2 = to.LengthSquared();
        if (!(d2 <= range * range)) return float.PositiveInfinity;
        float d = MathF.Sqrt(d2);
        return d * (d < 70f && Vector3.Dot(to, eye.Way) > 0.985f * d ? 0.3f : 1f) * (d > 12f && Vector3.Dot(to, eye.Flat) < 0.5f * d ? 1.5f : 1f) * (known ? 0.8f : 1f);
    }

    /// <summary>Everybody whose key is at most this, in the order of their numbers.</summary>
    public static int Below(float[] key, int n, float most, int[] who)
    {
        int i = 0, m = 0;
        ref float k = ref key[0];
        for (; i + 8 <= n; i += 8)
            for (uint hit = Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(Vector256.LoadUnsafe(ref k, (nuint)i), Vector256.Create(most))); hit != 0; hit &= hit - 1)
                who[m++] = i + BitOperations.TrailingZeroCount(hit);
        for (; i < n; i++) if (key[i] <= most) who[m++] = i;
        return m;
    }

    /// <summary>How often somebody is told of: everybody near and everybody in front at each tick, the rest less with distance, behind the back least.</summary>
    public static float Rate(Vector3 to, in Eye eye, float near, bool dear)
    {
        float d = to.Length();
        if (d < near || dear) return 1f;
        float ahead = Vector3.Dot(to, eye.Flat);
        return ahead > 0.966f * d ? 1f : near / d * (d > 12f && ahead < 0.5f * d ? 0.35f : 1f);
    }

    /// <summary>
    /// How much each of the circle is due by now; gives those whose turn it is as sortable numbers. Slots in <paramref name="apart"/>
    /// are left to the caller, and those who are nowhere to be seen are added to it. Nothing new about somebody: nothing due. Whoever moved on otherwise than expected (<paramref name="sudden"/>) counts as near.
    /// </summary>
    public static int Rates(Circle c, float[] px, float[] py, float[] pz, int[] changed, int[] sudden, int tick, in Eye eye, float near, ref UInt128 apart, ulong[] turn)
    {
        int m = 0;
        if (Avx2.IsSupported)
        {
            Vector256<float> V(float v) => Vector256.Create(v);
            var (ex, ey, ez, gx, gz, close) = (V(eye.At.X), V(eye.At.Y), V(eye.At.Z), V(eye.Flat.X), V(eye.Flat.Z), V(near));
            var bit = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
            unsafe
            {
                fixed (float* x = px, y = py, z = pz, due = c.Due)
                fixed (int* news = changed, turns = sudden, who = c.Who, bases = c.Base)
                    for (int q = 0; q < Circle.Slots; q += 8)
                    {
                        int skip = (int)(uint)(apart >> q) & 255;
                        if (skip == 255) continue;
                        var w = Vector256.Load(who + q);
                        var dx = Avx2.GatherVector256(x, w, 4) - ex;
                        var dy = Avx2.GatherVector256(y, w, 4) - ey;
                        var dz = Avx2.GatherVector256(z, w, 4) - ez;
                        var fresh = Vector256.GreaterThan(Avx2.GatherVector256(news, w, 4), Vector256.Load(bases + q)).AsSingle();
                        var d = Vector256.Sqrt(dx * dx + dy * dy + dz * dz);
                        // hidden, or gone from the world
                        uint lost = Vector256.ExtractMostSignificantBits(Vector256.GreaterThan(d, V(1e8f)) & Vector256.LessThan(Vector256.Load(bases + q), Vector256.Create(int.MaxValue)).AsSingle()) & ~(uint)skip;
                        if (lost != 0) { skip |= (int)lost; apart |= (UInt128)lost << q; }
                        var ahead = dx * gx + dz * gz;
                        var behind = Vector256.GreaterThan(d, V(12f)) & Vector256.LessThan(ahead, V(0.5f) * d);
                        var rate = close / d * Vector256.ConditionalSelect(behind, V(0.35f), V(1f));
                        rate = Vector256.ConditionalSelect(Vector256.LessThan(d, close) | Vector256.GreaterThan(ahead, V(0.966f) * d) | Vector256.Equals(Avx2.GatherVector256(turns, w, 4), Vector256.Create(tick)).AsSingle(), V(1f), rate);
                        var was = Vector256.Load(due + q);
                        var now = (was + rate) & fresh;
                        Vector256.ConditionalSelect(Vector256.Equals(Vector256.Create(skip) & bit, bit).AsSingle(), was, now).Store(due + q);
                        for (uint hit = Vector256.ExtractMostSignificantBits(Vector256.GreaterThanOrEqual(now, V(0.999f))) & ~(uint)skip; hit != 0; hit &= hit - 1)
                        {
                            int k = q + BitOperations.TrailingZeroCount(hit);
                            turn[m++] = Turn(due[k], k);
                        }
                    }
            }
            return m;
        }
        for (int q = 0; q < Circle.Slots; q++)
        {
            if ((apart >> q & 1) != 0) continue;
            int id = c.Who[q];
            if (c.Used[q] && px[id] > 1e8f) { apart |= Circle.Bit(q); continue; }
            if (changed[id] <= c.Base[q]) { c.Due[q] = 0f; continue; }
            c.Due[q] += Rate(new Vector3(px[id], py[id], pz[id]) - eye.At, in eye, near, sudden[id] == tick);
            if (c.Due[q] >= 0.999f) turn[m++] = Turn(c.Due[q], q);
        }
        return m;
    }

    /// <summary>A number that sorts the most overdue first and, at a tie, the lower slot.</summary>
    public static ulong Turn(float due, int slot) => (ulong)(uint.MaxValue - BitConverter.SingleToUInt32Bits(due)) << 32 | (uint)slot;

    /// <summary>
    /// The most overdue first, in steps of an eighth of a turn; within a step in the order they came. Who waits rises to the next step, so
    /// the exact order would change nothing but cost four times as much.
    /// </summary>
    public static void InTurn(ulong[] turn, int n, ulong[] sorted)
    {
        const int Steps = 32;
        Span<int> from = stackalloc int[Steps + 1];
        from.Clear();
        for (int i = 0; i < n; i++) from[Step(turn[i]) + 1]++;
        for (int k = 1; k < Steps; k++) from[k + 1] += from[k];
        for (int i = 0; i < n; i++) sorted[from[Step(turn[i])]++] = turn[i];
        static int Step(ulong t) => Steps - 1 - Math.Clamp((int)(BitConverter.UInt32BitsToSingle(uint.MaxValue - (uint)(t >> 32)) * 8f) - 7, 0, Steps - 1);
    }

    /// <summary>A bit for each spot whose first number is lower than the second.</summary>
    public static void Behind(int[] has, int[] news, int n, ulong[] bits)
    {
        ref int a = ref has[0], b = ref news[0];
        Array.Clear(bits);
        int i = 0;
        for (; i + 8 <= n; i += 8)
            bits[i >> 6] |= (ulong)Vector256.ExtractMostSignificantBits(Vector256.LessThan(Vector256.LoadUnsafe(ref a, (nuint)i), Vector256.LoadUnsafe(ref b, (nuint)i))) << (i & 63);
        for (; i < n; i++) if (has[i] < news[i]) bits[i >> 6] |= 1UL << (i & 63);
    }

    /// <summary>The value that would stand at place k if these were sorted.</summary>
    public static float Nth(Span<float> a, int k)
    {
        int lo = 0, hi = a.Length - 1;
        while (lo < hi)
        {
            float p = a[(lo + hi) / 2];
            int i = lo, j = hi;
            while (i <= j)
            {
                while (a[i] < p) i++;
                while (a[j] > p) j--;
                if (i <= j) { (a[i], a[j]) = (a[j], a[i]); i++; j--; }
            }
            if (k <= j) hi = j; else if (k >= i) lo = i; else break;
        }
        return a[k];
    }

    /// <summary>Of things that happened at two places each (where, and where who did it stands), those with either within reach of here.</summary>
    public static int Heard(HeardAt at, int n, Vector3 me, float far, int[] which)
    {
        int m = 0;
        var most = Vector256.Create(far * far);
        for (int i = 0; i < n; i += 8)
        {
            nuint k = (nuint)i;
            Vector256<float> Off(float[] a, float from) => Vector256.LoadUnsafe(ref a[0], k) - Vector256.Create(from);
            var (ax, ay, az) = (Off(at.X, me.X), Off(at.Y, me.Y), Off(at.Z, me.Z));
            var (bx, by, bz) = (Off(at.Bx, me.X), Off(at.By, me.Y), Off(at.Bz, me.Z));
            var d2 = Vector256.Min(ax * ax + ay * ay + az * az, bx * bx + by * by + bz * bz) * Vector256.LoadUnsafe(ref at.Quiet[0], k);
            for (uint hit = Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(d2, most)); hit != 0; hit &= hit - 1)
            {
                int j = i + BitOperations.TrailingZeroCount(hit);
                if (j < n) which[m++] = j;
            }
        }
        return m;
    }
}

/// <summary>Places of what happened this tick, side by side. Quiet: things heard from less far count as farther away.</summary>
sealed class HeardAt
{
    public float[] X = new float[64], Y = new float[64], Z = new float[64], Bx = new float[64], By = new float[64], Bz = new float[64], Quiet = new float[64];
    public void Room(int n)
    {
        if (X.Length >= n + 8) return;
        int room = n * 2 + 8;
        (X, Y, Z, Bx, By, Bz, Quiet) = (new float[room], new float[room], new float[room], new float[room], new float[room], new float[room], new float[room]);
    }
}

/// <summary>Those one player is told about one by one, up to 96: numbered slots, side by side in memory because every packet runs over them.</summary>
sealed class Circle
{
    public const int Slots = 128, Most = 96;
    public readonly int[] Who = new int[Slots], Base = new int[Slots], Since = new int[Slots];
    /// <summary>What is owed to them, 1 = a turn. Below 0: leaving, until the player has confirmed it.</summary>
    public readonly float[] Due = new float[Slots];
    public readonly bool[] Used = new bool[Slots];
    public readonly byte[] SlotOf;
    public UInt128 Leaving;
    /// <summary>Everybody in range fits in; the key of the farthest who did, a little more.</summary>
    public bool Whole = true;
    public float Cut = float.MaxValue;
    public int Count;

    public Circle(int most)
    {
        SlotOf = new byte[most + 8];
        Array.Fill(SlotOf, (byte)255);
        Array.Fill(Base, int.MaxValue);
    }

    public static UInt128 Bit(int slot) => UInt128.One << slot;
    public void Leave(int slot) { Due[slot] = -1f; Leaving |= Bit(slot); }
    public void Start(int slot, int tick) { Due[slot] = 3f; Base[slot] = 0; Since[slot] = tick; Leaving &= ~Bit(slot); }
    /// <summary>They know this one from another server: told of from the start, and told when it goes.</summary>
    public void Know(int id, int tick)
    {
        if (id >= SlotOf.Length || SlotOf[id] != 255) return;
        for (int q = 0; q < Slots; q++) if (!Used[q]) { (Used[q], Who[q], SlotOf[id]) = (true, id, (byte)q); Start(q, tick); return; }
    }
    /// <summary>They have the news of this tick about these slots: what comes next is told as the difference to it.</summary>
    public void Confirm(UInt128 told, int tick)
    {
        var bit = Vector256.Create(1, 2, 4, 8, 16, 32, 64, 128);
        var now = Vector256.Create(tick);
        for (int q = 0; q < Slots; q += 8)
        {
            int these = (int)(uint)(told >> q) & 255;
            if (these == 0) continue;
            var had = Vector256.Create(Base, q);
            // not for whoever got the slot after that; an empty slot has a base above every tick
            var takes = Vector256.Equals(Vector256.Create(these) & bit, bit) & Vector256.GreaterThan(now, had) & Vector256.GreaterThanOrEqual(now, Vector256.Create(Since, q));
            Vector256.ConditionalSelect(takes, now, had).CopyTo(Base, q);
        }
    }
    public void Free(int slot)
    {
        (Used[slot], SlotOf[Who[slot]], Due[slot], Base[slot]) = (false, 255, 0f, int.MaxValue);
        Leaving &= ~Bit(slot);
    }
}
