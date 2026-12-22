using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NetLab
{
    /// <summary>
    /// Joins what clients saw with what the server decided. Reads the same plain files from either side of the
    /// comparison: truth.bin (every character every tick), server.txt (S lines), clients*.txt (C and K lines), drawn*.bin.
    /// </summary>
    static class Analyze
    {
        static double Pct(List<double> v, double p) { if (v.Count == 0) return 0; v.Sort(); return v[Math.Min(v.Count - 1, (int)(v.Count * p))]; }

        public static string Run(string dir, int players)
        {
            var truth = new Dictionary<int, float[]>(); int n;
            using (var r = new BinaryReader(new BufferedStream(File.OpenRead(Path.Combine(dir, "truth.bin")), 1 << 20)))
            {
                n = r.ReadInt32(); r.ReadInt32(); var b = new byte[n * 12];
                while (r.BaseStream.Position + 4 + b.Length <= r.BaseStream.Length) { int t = r.ReadInt32(); if (r.Read(b, 0, b.Length) < b.Length) break; var f = new float[n * 3]; Buffer.BlockCopy(b, 0, f, 0, b.Length); truth[t] = f; }
            }
            bool True(int e, double view, out double x, out double y, out double z, out double step)
            {
                x = y = z = step = 0; int t = (int)Math.Floor(view); double k = view - t; if (!truth.TryGetValue(t, out var a) || !truth.TryGetValue(t + 1, out var b)) return false; int i = e * 3;
                double dx = b[i] - a[i], dy = b[i + 1] - a[i + 1], dz = b[i + 2] - a[i + 2]; x = a[i] + dx * k; y = a[i + 1] + dy * k; z = a[i + 2] + dz * k; step = Math.Sqrt(dx * dx + dy * dy + dz * dz); return true;
            }
            // Shots: did the server agree with what the shooter's screen showed?
            var deaths = new Dictionary<int, List<int>>(); var server = new Dictionary<(int, int), (int who, int region, double view)>();
            foreach (var l in File.ReadLines(Path.Combine(dir, "server.txt"))) { var p = l.Split(' '); if (p[0] == "S") server[(int.Parse(p[1]), int.Parse(p[2]))] = (int.Parse(p[5]), int.Parse(p[6]), int.Parse(p[3]) - 1 + double.Parse(p[4])); else if (p[0] == "D") { int e = int.Parse(p[1]); if (!deaths.TryGetValue(e, out var d)) deaths[e] = d = new(); d.Add(int.Parse(p[2])); } }
            bool Died(int e, double from, double to) => deaths.TryGetValue(e, out var d) && d.Exists(x => x >= from && x <= to);
            long shots = 0, arrived = 0, agree = 0, seenHits = 0, givenHits = 0, extra = 0, late = 0; var delay = new List<double>(); var aim = new List<double>(); var own = new List<double>(); var forced = new List<double>(); long ticks = 0; int minT = int.MaxValue, maxT = 0;
            foreach (var file in Directory.GetFiles(dir, "clients*.txt"))
                foreach (var l in File.ReadLines(file))
                {
                    var p = l.Split(' ');
                    if (p[0] == "C")
                    {
                        shots++; int c = int.Parse(p[1]), t = int.Parse(p[2]), who = int.Parse(p[4]); minT = Math.Min(minT, t); maxT = Math.Max(maxT, t);
                        if (who >= 0) seenHits++;
                        if (!server.TryGetValue((c, t), out var s)) continue;
                        // Shot at somebody who had just died on the server: nobody's fault, counted apart.
                        if (who >= 0 && s.who != who && Died(who, s.view - 2, t + 1)) { late++; seenHits--; continue; }
                        arrived++; delay.Add((t - s.view) / 60 * 1000); if (s.who == who) agree++; if (who >= 0 && s.who == who) givenHits++; if (who < 0 && s.who >= 0) extra++;
                        if (who >= 0 && True(who, s.view, out var x, out var y, out var z, out var step) && step < 1.5) aim.Add(Math.Sqrt(Math.Pow(x - double.Parse(p[6]), 2) + Math.Pow(y - double.Parse(p[7]), 2) + Math.Pow(z - double.Parse(p[8]), 2)) * 1000);
                    }
                }
            foreach (var file in Directory.GetFiles(dir, "clients*.txt"))
                foreach (var l in File.ReadLines(file)) { var p = l.Split(' '); if (p[0] == "K" && int.Parse(p[2]) >= minT && int.Parse(p[2]) <= maxT) (p[4] == "1" ? forced : own).Add(double.Parse(p[3])); }
            ticks = Math.Max(1, maxT - minT);
            var near = new List<double>(); var mid = new List<double>(); var far = new List<double>();
            foreach (var file in Directory.GetFiles(dir, "drawn*.bin"))
                using (var r = new BinaryReader(new BufferedStream(File.OpenRead(file), 1 << 20)))
                    while (r.BaseStream.Position + 24 <= r.BaseStream.Length)
                    {
                        double view = r.ReadSingle(); view += r.ReadInt32(); int e = r.ReadUInt16(), d = r.ReadUInt16(); double px = r.ReadSingle(), py = r.ReadSingle(), pz = r.ReadSingle();
                        if (!True(e, view, out var x, out var y, out var z, out var step) || step > 1.5) continue; // respawns jump on purpose
                        (d < 25 ? near : d < 60 ? mid : far).Add(Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py) + (z - pz) * (z - pz)) * 1000);
                    }
            double minutes = ticks / 3600.0 * players, moved = own.Count(v => v >= 1);
            return $"{{\"shots\":{shots},\"alreadyDead\":{late},\"arrived\":{100.0 * (arrived + late) / Math.Max(1, shots):F2},\"agree\":{100.0 * agree / Math.Max(1, arrived):F2},\"seenHits\":{seenHits},\"seenHitsGiven\":{100.0 * givenHits / Math.Max(1, seenHits):F2},\"hitsNotSeen\":{100.0 * extra / Math.Max(1, arrived):F2}," +
                $"\"targetErrorMm\":{(aim.Count > 0 ? aim.Average() : 0):F1},\"targetErrorP99Mm\":{Pct(aim, .99):F1},\"viewDelayMs\":{(delay.Count > 0 ? delay.Average() : 0):F1},\"viewDelayP99Ms\":{Pct(delay, .99):F1}," +
                $"\"ownCorrectionsPerMinute\":{own.Count / minutes:F3},\"ownVisiblePerMinute\":{moved / minutes:F3},\"ownP99Mm\":{Pct(own, .99):F1},\"ownWorstMm\":{(own.Count > 0 ? own.Max() : 0):F1},\"pushedCorrectionsPerMinute\":{forced.Count / minutes:F2},\"pushedMedianMm\":{Pct(forced, .5):F0}," +
                $"\"drawnNearMeanMm\":{(near.Count > 0 ? near.Average() : 0):F1},\"drawnNearP99Mm\":{Pct(near, .99):F1},\"drawnMidP99Mm\":{Pct(mid, .99):F1},\"drawnFarP99Mm\":{Pct(far, .99):F1},\"samples\":{near.Count + mid.Count + far.Count}}}";
        }
    }
}
