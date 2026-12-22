using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NetLab
{
    /// <summary>
    /// `NetLab loops LIBRARY`: the busiest arithmetic loop (how near is everybody) in C#, plain and with vector instructions,
    /// against the same loop in C from Native/loops.c. All must give the same bits.
    /// </summary>
    static unsafe class Loops
    {
        [StructLayout(LayoutKind.Sequential)] struct CEye { public float X, Y, Z, Fx, Fy, Fz, Gx, Gz; }
        public static void Run(string library)
        {
            const int n = 2304; var r = new Random(5); var x = new float[n + 16]; var y = new float[n + 16]; var z = new float[n + 16]; var slot = new byte[n + 16]; var key = GC.AllocateArray<float>(n + 16, true); var want = new float[n];
            for (int i = 0; i < n; i++) { x[i] = (float)(r.NextDouble() * 300 - 150); y[i] = (float)(r.NextDouble() * 60); z[i] = (float)(r.NextDouble() * 300 - 150); slot[i] = (byte)(r.Next(20) == 0 ? r.Next(128) : 255); }
            float a = 0.7f, p = 0.1f; var eye = new Fast.Eye { X = 3, Y = 2, Z = 5, Fx = MathF.Sin(a) * MathF.Cos(p), Fy = -MathF.Sin(p), Fz = MathF.Cos(a) * MathF.Cos(p), ByLook = true }; var ce = new CEye { X = eye.X, Y = eye.Y, Z = eye.Z, Fx = eye.Fx, Fy = eye.Fy, Fz = eye.Fz };
            Fast.Vector = false; int found = Fast.Keys(x, y, z, slot, n, in eye, 110f, key); key.AsSpan(0, n).CopyTo(want);
            var lib = NativeLibrary.Load(library); var runs = new System.Collections.Generic.List<(string, Func<int>)> { ("C# plain", () => { Fast.Vector = false; return Fast.Keys(x, y, z, slot, n, in eye, 110f, key); }), ("C# AVX2", () => { Fast.Vector = true; return Fast.Keys(x, y, z, slot, n, in eye, 110f, key); }) };
            foreach (var name in new[] { "keys_plain", "keys_avx2", "keys_avx512" }) if (NativeLibrary.TryGetExport(lib, name, out var f)) { var call = (delegate* unmanaged<float*, float*, float*, byte*, int, CEye*, float, float*, int>)f; runs.Add(("C " + name, () => { fixed (float* px = x, py = y, pz = z, k = key) fixed (byte* s = slot) { var e = ce; return call(px, py, pz, s, n, &e, 110f, k); } })); }
            var best = new double[runs.Count]; Array.Fill(best, 1e9);
            for (int round = 0; round < 12; round++) for (int i = 0; i < runs.Count; i++) { var run = runs[i].Item2; int times = 4000; long t = Stopwatch.GetTimestamp(); for (int k = 0; k < times; k++) run(); if (round > 2) best[i] = Math.Min(best[i], (Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency / times); }
            for (int i = 0; i < runs.Count; i++) { key.AsSpan().Clear(); int got = runs[i].Item2(); bool same = got == found && MemoryMarshal.Cast<float, int>(key.AsSpan(0, n)).SequenceEqual(MemoryMarshal.Cast<float, int>(want.AsSpan())); Console.WriteLine($"{runs[i].Item1,-14} {best[i],7:F2} us for {n} characters  {(same ? "same bits" : "DIFFERENT")}"); }
        }
    }
}
