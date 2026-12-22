using System.Diagnostics;

namespace NetLab
{
    /// <summary>A stopwatch inside the loops, for finding what to speed up. Only in builds with -p:Prof=1; elsewhere the calls vanish.</summary>
    static class Prof
    {
        public static readonly string[] Names = { "choose", "head", "packs", "packs2", "rates", "looks", "sort", "write", "copy", "send", "recv", "ack" };
        static readonly long[] s_sum = new long[64 * 16], s_from = new long[64 * 16];
        [Conditional("PROF")] public static void Start() => s_from[NetLabGame.Worker * 16] = Stopwatch.GetTimestamp();
        [Conditional("PROF")] public static void Lap(int i) { int w = NetLabGame.Worker * 16; long now = Stopwatch.GetTimestamp(); s_sum[w + i] += now - s_from[w]; s_from[w] = now; }
        [Conditional("PROF")] public static void Clear() => System.Array.Clear(s_sum);
        /// <summary>Milliseconds a tick, added up over all threads.</summary>
        [Conditional("PROF")] public static void Say(int ticks) { for (int i = 0; i < Names.Length; i++) { long t = 0; for (int w = 0; w < 64; w++) t += s_sum[w * 16 + i]; System.Console.Error.WriteLine($"{Names[i],-8} {t * 1e3 / Stopwatch.Frequency / ticks,7:F2}"); } }
    }
}
