using System;
using System.Numerics;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime;
using Sapien;


namespace NetLab
{
    /// <summary>
    /// The big world in made-up time: the server's work is done and timed for real, packets go through real sockets, but the
    /// clock only moves on when a tick is finished. So thousands of players can share the machine with the server without
    /// stealing from it: their work happens while the server's stopwatch stands still.
    /// </summary>
    static class BigBench
    {
        /// <summary>In view and behind, up to 60 m and up to 300 m: how far off people are drawn; how believable the crowd moves, drawn and for real.</summary>
        static readonly List<double>[] s_view = { new(), new(), new(), new(), new(), new(), new() }; static readonly long[] s_odd = new long[8]; static long s_castsDone, s_castsSeen;
        /// <summary>For filming: one player hangs above the middle of the crowd, looks around and turns on their heel; what they are shown goes to this file.</summary>
        public static string Film;
        /// <summary>Adds up every byte every player is told, so that two builds can be shown to do exactly the same.</summary>
        public static bool Check; public static ulong Told; static ulong s_sum; static void Mix(byte[] b, int n) { ulong h = s_sum ^ (ulong)n; for (int i = 0; i < n; i++) h = (h ^ b[i]) * 1099511628211ul; s_sum = h; }
        static float Look(int tick) { float t = (tick - 1360) / 60f; return t < 0f ? 0f : t < 6f ? 14f * MathF.Sin(t * .7f) : 14f * MathF.Sin(4.2f) + 180f * Math.Clamp((t - 6f) / .35f, 0f, 1f) + 10f * MathF.Sin((t - 6f) * .8f); }
        public static string Run(BigScene scene, int threads, int whole, double seconds, double warm, double delay, double jitter, double loss, Action<Teller> tune = null)
        {
            BigMap.Build(scene.Half); using var team = new Team(threads); using var crowd = new Team(Environment.ProcessorCount, 0); using var s = new BigServer(scene, team, new BigMap.Paths(64), scene.Flies); tune?.Invoke(s.T);
            int np = scene.Players; whole = Math.Min(whole, np); var full = new BigClient[whole]; var isFull = new bool[np]; for (int i = 0; i < whole; i++) { int id = (int)((long)i * np / whole); full[i] = new BigClient(id, scene, scene.Flies(id)); isFull[id] = true; }
            BigClient star = null; System.IO.BinaryWriter reel = null; ulong check = 0;
            if (Film != null)
            {
                int id = Enumerable.Range(np / 2, np / 2).First(scene.Flies); foreach (var c in full) isFull[c.Id] = false; full = new[] { star = new BigClient(id, scene, true) { Still = true, StillYaw = Look } }; whole = 1; isFull[id] = true; reel = new(System.IO.File.Create(Film)); reel.Write(np);
                System.IO.File.WriteAllText(Film + ".boxes", "[" + string.Join(",", from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) from i in Enumerable.Range(0, BigMap.TileBoxes.Length) where i < 1 || i > 4 let b = BigMap.TileBoxes[i] select $"[{b.Centre.X + x * 320:F2},{b.Centre.Y:F2},{b.Centre.Z + z * 320:F2},{b.Half.X:F2},{b.Half.Y:F2},{b.Half.Z:F2},{b.Pitch:F1},{b.Yaw:F1}]") + "]");
            }
            var eyes = new Eyes { C = s.C, Pos = s.G.Pos, Alive = s.G.Alive, Hidden = s.G.Hidden, T = s.T, Scene = scene }; int lag = (int)Math.Ceiling((delay * 2 + jitter) * 0.06 + 1); var light = Enumerable.Range(0, np).Where(i => !isFull[i]).Select(i => new LightClient(i, eyes, lag, loss / 100)).ToArray(); var lightN = new int[light.Length];
            var up = Array.ConvertAll(full, c => new Line(c.Id * 2 + 1, delay, jitter, loss)); var down = Array.ConvertAll(full, c => new Line(c.Id * 2 + 2, delay, jitter, loss));
            var ports = Array.ConvertAll(s.Ports, p => new IPEndPoint(IPAddress.Loopback, p).Serialize()); var send = new Socket[BigServer.Doors]; for (int i = 0; i < send.Length; i++) send[i] = Net.Socket(0); var pack = new byte[2048]; long sent = 0;
            void Post(byte[] b, int n, int id, float early) { Buffer.BlockCopy(b, 0, pack, 0, n); BitConverter.TryWriteBytes(pack.AsSpan(n), early); int d = id % BigServer.Doors; send[d].SendTo(pack.AsSpan(0, n + 4), SocketFlags.None, ports[d]); sent++; }
            var said = new Dictionary<(int, int), (int who, double view)>(); var died = new Dictionary<int, List<int>>();
            s.G.Log = l => { var p = l.Split(' '); if (p[0] == "S") { int id = int.Parse(p[1]); if (isFull[id]) said[(id, int.Parse(p[2]))] = (int.Parse(p[5]), int.Parse(p[3]) - 1 + double.Parse(p[4])); } else if (p[0] == "D") { int e = int.Parse(p[1]); if (!died.TryGetValue(e, out var x)) died[e] = x = new(); x.Add(int.Parse(p[2])); } };
            int total = (int)((warm + seconds) * 60), skip = (int)(warm * 60); var cost = new List<double>(); s_last.Clear(); Frames = TooFast = WrongWay = 0; Lag = 0; var err = new List<double>[2, 6]; for (int i = 0; i < 12; i++) err[i / 6, i % 6] = new(); int gc0 = 0; long alloc0 = 0;
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
            for (int t = 0; t < total; t++)
            {
                double at = t / 60.0;
                for (int sub = 0; sub < 4; sub++)
                {
                    double now = at - (3 - sub) / 240.0;
                    crowd.For(whole, i => { var c = full[i]; while (down[i].Take(now, out var p, out int n, out _)) { c.Read(p, n, now); down[i].Back(p); } if (c.Due(now)) { c.Measure = t >= skip && t < total - 60; int n = c.Tick(now); up[i].Put(c.Out, n, c.Id, now); } }, 1);
                }
                for (int i = 0; i < whole; i++) while (up[i].Take(at, out var p, out int n, out int who)) { Post(p, n, who, 0.25f); up[i].Back(p); }
                crowd.For(light.Length, i => lightN[i] = light[i].Tick(s.Tick + 1)); for (int i = 0; i < light.Length; i++) if (lightN[i] > 0) Post(light[i].Out, lightN[i], light[i].Id, 1.4f);
                if (star != null)
                {
                    var c = s.C[star.Id]; c.Hp = 500; c.S.Pos = new Vector3(0f, 9f, 0f); c.S.M.Velocity = default;
                    if (t >= skip)
                    {
                        for (int e = 0; e < np; e++) check = check * 31 + (ulong)(uint)s.T.Now(e, s.Tick - 1)[0]; reel.Write(Look(s.Tick) ); 
                        for (int e = 0; e < np; e++)
                        {
                            if (e == star.Id || star.Gone(e) || !star.Draw(e, star.View, out var p, out bool far)) { reel.Write(0f); reel.Write(-999f); reel.Write(0f); reel.Write(0f); reel.Write(0f); continue; }
                            float since = star.Since(e, out int what); reel.Write(p.X); reel.Write(p.Y); reel.Write(p.Z); reel.Write(star.Yaw(e)); reel.Write((far ? 1 : 0) | (scene.Flies(e) ? 2 : 0) | (int)(star.Visible(e) * 15f) << 2 | Math.Clamp((int)(since * 60f), 0, 255) << 6 | what << 14);
                        }
                    }
                }
                if (t == skip) { Prof.Clear(); Array.Clear(s.Stage); foreach (var v in s_view) v.Clear(); Array.Clear(s_odd); s_castsDone = s_castsSeen = 0; foreach (var c in full) { c.BodyTicks = c.BodySteps = c.FadeCount = c.Casts = c.Gists = 0; } foreach (var c in s.C) c.WideTicks = 0; foreach (var c in s.C) { c.Bytes = c.Singles = c.SharedBytes = c.UpBytes = 0; c.Missed = c.Corrections = 0; } s.G.Kills = s.G.Looted = s.G.Hits = s.G.ShotCount = s.G.GunHits = 0; gc0 = GC.CollectionCount(0); alloc0 = GC.GetTotalAllocatedBytes(); }
                double ms = s.Step(); if (t >= skip) cost.Add(ms); if (Check) { ms = 20; for (int i = 0; i < np; i++) { var c = s.C[i]; Mix(c.Buf, c.Len); Mix(c.More, c.MoreLen); } }
                for (int i = 0; i < whole; i++) { var c = s.C[full[i].Id]; down[i].Put(c.Buf, c.Len, c.Id, at + ms / 1000); if (c.MoreLen > 0) down[i].Put(c.More, c.MoreLen, c.Id, at + ms / 1000); }
                if (t >= skip) { for (int i = 0; i < Math.Min(whole, 12); i++) Compare(s, full[i], err); if (t % 5 == 0) for (int i = t % 3; i < whole; i += 3) Places(s, full[i], err); }
                s.Tick++;
            }
            // the shooter's screen against the server's answer
            long shots = 0, agree = 0, seen = 0, given = 0, late = 0, extra = 0, coarse = 0, coarseGiven = 0; var fixes = new List<double>(); int forced = 0; double view = 0, viewN = 0; long bad = 0;
            foreach (var c in full)
            {
                foreach (var f in c.Shots)
                {
                    if (!said.TryGetValue((c.Id, f.Tick), out var x)) continue; if (f.Who >= 0 && x.who != f.Who && died.TryGetValue(f.Who, out var d) && d.Exists(k => k >= x.view - 2 && k <= f.Tick + 1)) { late++; continue; }
                    shots++; if (x.who == f.Who) agree++; if (f.Who >= 0) { seen++; if (x.who == f.Who) given++; if (f.Coarse) { coarse++; if (x.who == f.Who) coarseGiven++; } } else if (x.who >= 0) extra++;
                }
                foreach (var f in c.Fixes) if (f.expected) forced++; else fixes.Add(f.mm); view += c.ViewTicks; viewN += c.ViewN; bad += c.Undecodable;
            }
            var o = cost.OrderBy(v => v).ToArray(); double avg = o.Average(), secs = cost.Count / 60.0, k1 = 1.0 / 1024 / secs; double P(List<double> v, double p) { if (v.Count == 0) return -1; v.Sort(); return v[(int)Math.Min(v.Count - 1, v.Count * p)]; }
            string Arr(IEnumerable<double> v, string f = "F1") => "[" + string.Join(",", v.Select(x => x.ToString(f))) + "]";
            Prof.Say(cost.Count); if (Check) { Console.Error.WriteLine($"every byte told: {s_sum:X16}"); Told = s_sum; s_sum = 0; }
            foreach (var x in send) x.Dispose(); if (reel != null) { reel.Dispose(); Console.Error.WriteLine($"the same crowd: {check:X}"); }
            return $"{{\"scene\":\"{scene.Name}\",\"players\":{np},\"flying\":{Enumerable.Range(0, np).Count(scene.Flies)},\"creatures\":{scene.Creatures},\"threads\":{threads},\"updatesPerSecond\":{1000 / avg:F0},\"avgMs\":{avg:F2},\"p99Ms\":{o[(int)(o.Length * .99)]:F2},\"worstMs\":{o[^1]:F2},"
                + string.Join(",", BigServer.Names.Select((n, i) => $"\"{n}\":{s.Stage[i] / cost.Count:F2}")) + $",\"downKBs\":{s.C.Average(c => (double)c.Bytes) * k1:F1},\"downWorstKBs\":{s.C.Max(c => c.Bytes) * k1:F1},\"sharedKBs\":{s.C.Average(c => (double)c.SharedBytes) * k1:F1},\"upKBs\":{s.C.Average(c => (double)c.UpBytes) * k1:F1},\"singlesPerPacket\":{s.C.Average(c => (double)c.Singles) / cost.Count:F1},\"close\":{s.C.Average(c => (double)c.CloseCount):F0},\"slower\":{s.C.Average(c => (double)c.Slower):F2},\"packs\":{s.T.PackCount},"
                + $"\"missedInputs\":{s.C.Sum(c => (double)c.Missed) / cost.Count / np * 100:F2},\"lostOnSockets\":{sent - s.Received},\"shotsPerSecond\":{s.G.ShotCount / secs:F0},\"hits\":{s.G.Hits},\"kills\":{s.G.Kills},\"looted\":{s.G.Looted},\"gc\":{GC.CollectionCount(0) - gc0},\"allocPerTick\":{(GC.GetTotalAllocatedBytes() - alloc0) / cost.Count},"
                + $"\"checkedShots\":{shots},\"agree\":{100.0 * agree / Math.Max(1, shots):F2},\"seenHitsGiven\":{100.0 * given / Math.Max(1, seen):F2},\"hitsNotSeen\":{100.0 * extra / Math.Max(1, shots):F2},\"alreadyDead\":{late},\"coarseHits\":{coarse},\"coarseGiven\":{100.0 * coarseGiven / Math.Max(1, coarse):F1},\"viewDelayMs\":{view / Math.Max(1, viewN) / 60 * 1000:F0},\"undecodable\":{bad},"
                + $"\"wideShare\":{s.C.Average(c => (double)c.WideTicks) / cost.Count * 100:F0},\"bodyMsPerFrame\":{full.Sum(c => (double)c.BodyTicks) * 1000 / Stopwatch.Frequency / Math.Max(1, cost.Count * whole):F2},\"bodies\":{full.Sum(c => (double)c.BodySteps) / Math.Max(1, cost.Count * whole):F0},\"fadesPerSecond\":{full.Sum(c => (double)c.FadeCount) / secs / whole:F1},\"castNotesPerSecond\":{full.Sum(c => (double)c.Casts) / secs / whole:F0},\"castsFarPerSecond\":{full.Sum(c => (double)c.Gists) / secs / whole:F0},\"castsHeard\":{100.0 * s_castsSeen / Math.Max(1, s_castsDone):F1},"
                + $"\"viewErrMm\":{Arr(s_view.Select(v => P(v, .5)), "F0")},\"viewErr95Mm\":{Arr(s_view.Select(v => P(v, .95)), "F0")},\"viewErr99Mm\":{Arr(s_view.Select(v => P(v, .99)), "F0")},\"trackN\":{Arr(s_view.Skip(4).Select(v => (double)v.Count), "F0")},\"oddFrames\":{s_odd[0]},\"jerksPerMinute\":[{s_odd[1] * 3600.0 / Math.Max(1, s_odd[0]):F1},{s_odd[2] * 3600.0 / Math.Max(1, s_odd[0]):F1}],\"tooFastPct\":[{s_odd[3] * 100.0 / Math.Max(1, s_odd[0]):F2},{s_odd[4] * 100.0 / Math.Max(1, s_odd[0]):F2}],\"throughWallsPerMinute\":[{s_odd[5] * 3600.0 / Math.Max(1, s_odd[0]):F2},{s_odd[6] * 3600.0 / Math.Max(1, s_odd[0]):F2}],\"ownCorrectionsPerMinute\":{fixes.Count / (whole * (secs - 1) / 60):F2},\"ownWorstMm\":{(fixes.Count > 0 ? fixes.Max() : 0):F0},\"pushedPerMinute\":{forced / (whole * (secs - 1) / 60):F1},\"bands\":{Arr(BigClient.Bands.Select(b => (double)b), "F0")},\"inBand\":{Arr(Enumerable.Range(0, 6).Select(b => full.Sum(c => (double)c.Seen[b]) / Math.Max(1, viewN)))},\"newsPerSecond\":{Arr(Enumerable.Range(0, 6).Select(b => full.Sum(c => (double)c.News[b]) / Math.Max(1, full.Sum(c => (double)c.Seen[b])) * 60))},"
                + $"\"newsInView\":{Arr(Enumerable.Range(0, 6).Select(b => full.Sum(c => (double)c.NewsFront[b]) / Math.Max(1, full.Sum(c => (double)c.SeenFront[b])) * 60))},\"newsBehind\":{Arr(Enumerable.Range(0, 6).Select(b => full.Sum(c => (double)(c.News[b] - c.NewsFront[b])) / Math.Max(1, full.Sum(c => (double)(c.Seen[b] - c.SeenFront[b]))) * 60))},\"closeErrMm\":{Arr(Enumerable.Range(0, 6).Select(b => P(err[0, b], .5)), "F0")},\"closeErr95Mm\":{Arr(Enumerable.Range(0, 6).Select(b => P(err[0, b], .95)), "F0")},\"farLateMs\":{Lag / Math.Max(1, Frames) / 60 * 1000:F0},\"farTooFast\":{100.0 * TooFast / Math.Max(1, Frames):F2},\"farWrongWay\":{100.0 * WrongWay / Math.Max(1, Frames):F2},\"farSamples\":{Arr(Enumerable.Range(0, 6).Select(b => (double)err[1, b].Count), "F0")},\"farErrMm\":{Arr(Enumerable.Range(0, 6).Select(b => P(err[1, b], .5)), "F0")},\"farErr95Mm\":{Arr(Enumerable.Range(0, 6).Select(b => P(err[1, b], .95)), "F0")}}}";
        }

        /// <summary>Where a client draws people, against where they were at that moment.</summary>
        static void Compare(BigServer s, BigClient c, List<double>[,] err)
        {
            Odd(s, c);
            // Does the crowd move like people? One in 37 characters, frame against frame.
            for (int e = 0; e < s.N; e++)
            {
                if ((e + c.Id) % 37 != 0 || e == c.Id || !s.G.Alive[e] || c.Gone(e)) continue; bool ok = c.Draw(e, c.View, out var p, out bool coarse); long key = (long)c.Id << 32 | (uint)e; bool had = s_last.TryGetValue(key, out var l); if (!ok) { s_last.Remove(key); continue; }
                s_last[key] = (p, s.Tick); if (!had || l.tick != s.Tick - 1 || !coarse || (p - c.Feet).Length() > 300f) continue; double at = c.Moment(e); int m = (int)Math.Floor(at); if (m < s.Tick - 58 || m < 1010) continue; var a = s.T.Now(e, m); var b = s.T.Now(e, m + 1);
                var real = new Vector3(Pub.F(b[0] - a[0]), 0, Pub.F(b[2] - a[2])) * 60f; var drawn = (p - l.at) * 60f; drawn.Y = 0f; if (real.Length() > 100f) continue; Frames++; Lag += c.View - at;
                if (drawn.Length() > (s.C.Length > e && s.C[e].Flies ? 80f : 22f)) TooFast++; if (real.Length() > 3f && Vector3.Dot(real, drawn) < 0f) WrongWay++;
            }
        }
        /// <summary>Drawn against real: jumps in speed no body makes, speeds nobody has, and steps through walls. Everybody within 300 m, near ones too.</summary>
        static void Odd(BigServer s, BigClient c)
        {
            for (int e = (c.Id + s.Tick / 120) % 11; e < s.Np; e += 11)
            {
                if (e == c.Id) continue; long key = (long)c.Id << 32 | (uint)e; bool ok = s.G.Alive[e] && !c.Gone(e) && c.Visible(e) > .5f; Vector3 p = default; ok = ok && c.Draw(e, c.View, out p, out _) && (p - c.Feet).Length() < 300f; if (!ok) { s_odds.Remove(key); continue; }
                bool had = s_odds.TryGetValue(key, out var l) && l.tick == s.Tick - 1; var v = had ? (p - l.at) * 60f : default; bool two = had && l.moving; s_odds[key] = (p, v, s.Tick, had); if (!two) continue; int m = (int)Math.Floor(c.Moment(e)); if (m < s.Tick - 56 || m < 1010) continue;
                Vector3 T(int t) { var x = s.T.Now(e, t); return new Vector3(Pub.F(x[0]), Pub.F(x[1]), Pub.F(x[2])); } var a = T(m - 1); var b = T(m); var d = T(m + 1); var r0 = (b - a) * 60f; var r1 = (d - b) * 60f; if (r0.Length() > 100f || r1.Length() > 100f) continue;
                bool fly = s.C[e].Flies; float limit = fly ? 80f : 26f; static float Flat(Vector3 x) => MathF.Sqrt(x.X * x.X + x.Z * x.Z); s_odd[0]++; var dv = v - l.vel; if (Flat(dv) > 5f) s_odd[1]++; if (Flat(r1 - r0) > 5f) s_odd[2]++; if (Flat(v) > limit) s_odd[3]++; if (Flat(r1) > limit) s_odd[4]++;
                if (Wall(l.at, p)) s_odd[5]++; if (Wall(b, d)) s_odd[6]++;
            }
            static bool Wall(Vector3 a, Vector3 b) { a.Y += .9f; b.Y += .9f; var d = b - a; float l = d.Length(); return l > .01f && Solid.Hit(a, d / l, l); }
            // Of the skills used in view within 110 m about half a second ago, how many does this screen know of?
            for (int e = 0; e < s.Np; e++) { int at = s.T.ActTick[e]; if (e == c.Id || at != s.Tick - 50) continue; var p = s.G.Pos[e]; float dist = (p - c.Feet).Length(); if (dist > 105f || !InView(s, c, p, dist)) continue; s_castsDone++; if (c.Here(e) || c.CastTick[e] >= at - 6) s_castsSeen++; }
        }
        static bool InView(BigServer s, BigClient c, Vector3 p, float d) { float y = s.C[c.Id].S.M.ViewYaw * Maths.ToRadians; return (p.X - c.Feet.X) * MathF.Sin(y) + (p.Z - c.Feet.Z) * MathF.Cos(y) > d * .7f; }
        static readonly Dictionary<long, (Vector3 at, Vector3 vel, int tick, bool moving)> s_odds = new();
        static readonly Dictionary<long, (Vector3 at, int tick)> s_last = new(); static long Frames, TooFast, WrongWay; static double Lag;

        static void Places(BigServer s, BigClient c, List<double>[,] err)
        {
            if (!c.Alive) return;
            for (int e = 0; e < s.N; e++)
            {
                if (e == c.Id || !s.G.Alive[e] || c.Gone(e) || !c.Draw(e, c.View, out var p, out bool coarse)) continue; double at = c.Moment(e); int v = (int)Math.Floor(at); if (v < s.Tick - 58 || v < 1010) continue; float k = (float)(at - v); var a = s.T.Now(e, v); var b = s.T.Now(e, v + 1); Vector3 A = new(Pub.F(a[0]), Pub.F(a[1]), Pub.F(a[2])), B = new(Pub.F(b[0]), Pub.F(b[1]), Pub.F(b[2])); if ((B - A).LengthSquared() > 4f) continue;
                float d = (A - c.Feet).Length(); if (coarse && InView(s, c, A, d) && d < 300f) { var g = (Vector3.Lerp(A, B, k) - c.Track(e)).Length() * 1000; s_view[4 + (c.Guessing(e) ? 1 : 0)].Add(g); if (s.C.Length > e && s.C[e].Flies) s_view[6].Add((Vector3.Lerp(A, B, k) - p).Length() * 1000); } if (d < 300f && c.Visible(e) > .5f) s_view[(InView(s, c, A, d) ? 0 : 2) + (d < 60f ? 0 : 1)].Add((Vector3.Lerp(A, B, k) - p).Length() * 1000); for (int i = 0; i < 6; i++) if (d < BigClient.Bands[i]) { err[coarse ? 1 : 0, i].Add((Vector3.Lerp(A, B, k) - p).Length() * 1000); break; }
            }
        }
    }
}
