using System;
using System.Numerics;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;


namespace NetLab
{
    /// <summary>
    /// Two cells and one or more fronts in made-up time, each doing its real work on real bytes. Everything between machines goes
    /// through parcels that this file carries, so it can also be late, or never arrive because its sender is dead.
    /// </summary>
    static class MeshBench
    {
        public sealed class Plan { public int Fronts = 1, Whole = 40, Seed = 1; public double Seconds = 10, Warm = 4, Delay = 25, Jitter = 4, Loss = 1, LateShare = 0; public float Strip = 80f; public bool Moving, March, Trade = true; public double KillAt = -1; public bool Pause; public int KillStage; public bool Quiet; }

        public static string Run(BigScene scene, Plan plan)
        {
            const int First = 1000, Patience = 15; BigMap.Build(scene.Half); int np = scene.Players, n = np + scene.Creatures, total = (int)((plan.Warm + plan.Seconds) * 60), skip = (int)(plan.Warm * 60); var dice = new System.Random(plan.Seed);
            var line = new float[First + total + 100]; float Border(int t) => line[Math.Min(t, line.Length - 1)]; if (plan.Moving) { var xs = Enumerable.Range(0, np).Select(i => scene.Place(i).X).OrderBy(x => x).ToArray(); Array.Fill(line, xs[np / 2] - 40f); }
            using var crowd = new Team(Environment.ProcessorCount, 0); var paths = new BigMap.Paths(2); var cell = new MeshCell[2]; for (int i = 0; i < 2; i++) cell[i] = new MeshCell(i, scene, paths, First, plan.Strip, Border) { Trade = plan.Trade };
            var front = new MeshFront[plan.Fronts]; for (int i = 0; i < front.Length; i++) front[i] = new MeshFront(scene, cell[0].G, First); var keeper = front[0];
            // cell 0 and 1 blanked each other's characters; the front needs everybody's start
            for (int e = 0; e < n; e++) if (cell[1].G.Mine[e]) foreach (var f in front) if (e < np) f.C[e].S = cell[1].C[e].S; else { f.M[e - np].Pos = cell[1].G.M[e - np].Pos; }
            var full = new BigClient[plan.Whole]; var isFull = new bool[np]; for (int i = 0; i < full.Length; i++) { int id = (int)((long)i * np / full.Length); full[i] = new BigClient(id, scene, scene.Flies(id)); isFull[id] = true; }
            int lag = (int)Math.Ceiling((plan.Delay * 2 + plan.Jitter) * 0.06 + 1); var world = new Eyes { C = keeper.C, Pos = keeper.Pos, Alive = keeper.Alive, Hidden = keeper.Hidden, T = keeper.T, Scene = scene }; var light = Enumerable.Range(0, np).Where(i => !isFull[i]).Select(i => new LightClient(i, world, lag, plan.Loss / 100)).ToArray(); var lightN = new int[light.Length];
            var up = Array.ConvertAll(full, c => new Line(c.Id * 2 + 1, plan.Delay, plan.Jitter, plan.Loss)); var down = Array.ConvertAll(full, c => new Line(c.Id * 2 + 2, plan.Delay, plan.Jitter, plan.Loss));
            // what happened
            var said = new Dictionary<(int, int), (int who, double view, bool across)>(); var died = new Dictionary<int, List<int>>(); var owner = new sbyte[total + 1, n];
            for (int q = 0; q < 2; q++)
            {
                int me = q; cell[q].G.Log = l => { if (keeper.Dead[me]) return; var p = l.Split(' '); if (p[0] == "S") { int id = int.Parse(p[1]); if (isFull[id]) { int who = int.Parse(p[5]); said[(id, int.Parse(p[2]))] = (who, int.Parse(p[3]) - 1 + double.Parse(p[4]), who >= 0 && !cell[me].G.Mine[who]); } } else if (p[0] == "D") { int e = int.Parse(p[1]); if (!died.TryGetValue(e, out var x)) died[e] = x = new(); x.Add(int.Parse(p[2])); } };
            }
            var cost = new List<double>[2 + front.Length]; for (int i = 0; i < cost.Length; i++) cost[i] = new(); var mail = new List<(int to, Parcel p)>(); long copies = 0; int killTick = plan.KillAt < 0 ? -1 : First + skip + (int)(plan.KillAt * 60), victim = 1, awake = -1, tookOver = -1; var step = new List<double>[4]; for (int i = 0; i < 4; i++) step[i] = new(); var last = new Dictionary<long, Vector3>(); var frozen = new List<double>(); long link0 = 0, frame0 = 0; float farthest = 0;
            var watch = new Stopwatch(); double Timed(Action a) { watch.Restart(); a(); return watch.Elapsed.TotalMilliseconds; } var pend = new double[cost.Length]; int trouble = 0, stale = 0; double share = 0;
            void Pass(BigPlayer c, int t, Sapien.Net.PlayerInput i, int hash) { int by = keeper.To[c.Id] >= 0 ? keeper.To[c.Id] : keeper.By[c.Id]; bool near = Math.Abs(c.S.Pos.X - Border(t)) < 40f || c.Dead; for (int q = 0; q < 2; q++) if (!keeper.Dead[q] && (near || by == q)) cell[q].Input(c.Id, t, in i, hash, c.Acked); }
            for (int t = 0; t < total; t++)
            {
                int tick = First + t; double at = t / 60.0;
                if (plan.March) { float x = MarchX(at); foreach (var c in full) c.Lead(scene.Place(c.Id) + new Vector3(x, 0, 0)); foreach (var c in light) c.Lead(scene.Place(c.Id) + new Vector3(x, 0, 0)); }
                for (int sub = 0; sub < 4; sub++) { double now = at - (3 - sub) / 240.0; crowd.For(full.Length, i => { var c = full[i]; while (down[i].Take(now, out var p, out int len, out _)) { c.Read(p, len, now); down[i].Back(p); } if (c.Due(now)) { c.Measure = t >= skip && t < total - 60; int len = c.Tick(now); up[i].Put(c.Out, len, c.Id, now); } }, 1); }
                crowd.For(light.Length, i => lightN[i] = light[i].Tick(tick + 1));
                for (int i = 0; i < full.Length; i++) while (up[i].Take(at, out var p, out int len, out int who)) { int f = who % front.Length; pend[2 + f] += Timed(() => front[f].Read(p, len, 0.25f, Pass)); up[i].Back(p); }
                for (int i = 0; i < light.Length; i++) if (lightN[i] > 0) { int f = light[i].Id % front.Length; pend[2 + f] += Timed(() => front[f].Read(light[i].Out, lightN[i], 1.4f, Pass)); }

                // Yesterday's late mail, then a tick of each cell
                var arrived = mail; mail = new(); foreach (var (to, p) in arrived) if (!Down(to)) pend[to] += Timed(() => cell[to].Hear(p));
                bool Down(int q) => killTick >= 0 && q == victim && tick >= killTick && !(awake >= 0 && tick >= awake);
                if (awake >= 0 && tick == awake + 6) awake = int.MaxValue; // by now it has read that it was given up
                for (int q = 0; q < 2; q++)
                {
                    if (Down(q)) continue; if (awake >= 0 && awake < int.MaxValue && q == victim && tick >= awake) { cell[q].Step(); foreach (var f in front) f.Hear(q, cell[q].Frame); cell[1 - q].Hear(cell[q].Now); foreach (var p in cell[q].Held) cell[1 - q].Hear(p); cell[q].Held.Clear(); stale++; continue; }
                    pend[q] += Timed(() => cell[q].Step());
                }
                for (int q = 0; q < 2; q++)
                {
                    if (Down(q) || keeper.Dead[q]) continue; bool dying = killTick >= 0 && q == victim && tick == killTick - 1 && !plan.Pause;
                    // It can die anywhere in here: before its tick got out, after the front has it, or with half its letters sent.
                    if (dying && plan.KillStage == 0) { if (dice.Next(2) == 0) mail.Add((1 - q, cell[q].Now)); continue; }
                    mail.Add((1 - q, cell[q].Now)); foreach (var f in front) { int k = Array.IndexOf(front, f); pend[2 + k] += Timed(() => f.Hear(q, cell[q].Frame)); }
                    foreach (var p in cell[q].Held.ToArray()) { if (dying && (plan.KillStage == 1 || dice.Next(2) == 0)) continue; if (p.Commit <= tick) { mail.Add((1 - q, p)); cell[q].Held.Remove(p); } }
                }
                // In a healthy data centre all of that has arrived long before the next tick; some of it may be made late
                if (plan.LateShare > 0 && dice.NextDouble() < plan.LateShare) trouble++; else { arrived = mail; mail = new(); foreach (var (to, p) in arrived) if (!Down(to)) pend[to] += Timed(() => cell[to].Hear(p)); }
                for (int q = 0; q < 2; q++) if (!keeper.Dead[q] && tick - keeper.Heard[q] >= Patience) { Parcel will = null; pend[2] += Timed(() => will = keeper.Will(q)); foreach (var f in front) f.Dead[q] = true; pend[1 - q] += Timed(() => cell[1 - q].Adopt(will)); Array.Fill(line, q == 1 ? 1e6f : -1e6f, tick + 1, line.Length - tick - 1); tookOver = tick; if (plan.Pause) awake = tick + 20; }
                for (int f = 0; f < front.Length; f++) { int g = f; pend[2 + f] += Timed(() => front[g].Tell(g, front.Length)); }
                if (t == skip) { foreach (var f in front) { foreach (var c in f.C) { c.Bytes = c.Missed = 0; } frame0 = f.FrameBytes; } link0 = cell[0].LinkBytes + cell[1].LinkBytes; }
                if (t >= skip) { int left = 0; for (int i = 0; i < np; i++) if (keeper.By[i] == 0) left++; share += Math.Max(left, np - left) / (double)np; } if (t >= skip) { for (int i = 0; i < cost.Length; i++) cost[i].Add(pend[i]); copies += cell[0].Copies + cell[1].Copies; } Array.Clear(pend);
                for (int i = 0; i < full.Length; i++) { var c = front[full[i].Id % front.Length].C[full[i].Id]; down[i].Put(c.Buf, c.Len, c.Id, at + .003); }
                for (int e = 0; e < n; e++) owner[t, e] = (sbyte)keeper.By[e];
                if (plan.Moving && keeper.Heard[0] == keeper.Heard[1] && !keeper.Dead[0] && !keeper.Dead[1])
                {
                    if (t % 10 == 0) { var xs = new float[np]; for (int i = 0; i < np; i++) xs[i] = keeper.Pos[i].X; Array.Sort(xs); target = xs[np / 2]; }
                    float l = line[tick + 2], d = target - l; l += Math.Abs(d) < 3f ? 0f : Math.Clamp(d, -.5f, .5f); Array.Fill(line, l, tick + 3, line.Length - tick - 3);
                }
                // Somebody who just crossed, on another player's screen: does the step from frame to frame stay a step?
                if (t > skip + 5)
                {
                    foreach (var c in full) if (c.Alive) for (int e = 0; e < n; e++)
                    {
                        if (!keeper.Alive[e] || e == c.Id || c.Gone(e) || !c.Draw(e, c.View, out var p, out bool coarse) || coarse) { last.Remove((long)c.Id << 32 | (uint)e); continue; } long key = (long)c.Id << 32 | (uint)e; bool had = last.TryGetValue(key, out var was); last[key] = p; if (!had) continue; int m = (int)Math.Floor(c.View); if (m < 1010 || m < tick - 50) continue;
                        var a = keeper.T.Now(e, m - 1); var b = keeper.T.Now(e, m + 1); double real = new Vector3(Pub.F(b[0] - a[0]), Pub.F(b[1] - a[1]), Pub.F(b[2] - a[2])).Length() * 30, drawn = (p - was).Length() * 60; if (real > 100 || drawn > 200) continue;
                        bool leapt = false; for (int k = m - 12; k <= m + 1 && !leapt; k++) { if (k < 1010) continue; var s0 = keeper.T.Now(e, k - 1); var s1 = keeper.T.Now(e, k); leapt = Math.Abs(s1[0] - s0[0]) + Math.Abs(s1[2] - s0[2]) > 2 * Pub.PosScale; } if (leapt) continue; // came back to life elsewhere
                        bool crossed = m - First - 6 >= 0 && owner[m - First + (m - First + 1 < total ? 1 : 0), e] != owner[m - First - 6, e]; step[(e < np && scene.Flies(e) ? 2 : 0) + (crossed ? 1 : 0)].Add(drawn - real);
                    }
                }
            }
            // shots
            long[] shots = new long[2], agree = new long[2], seen = new long[2], given = new long[2]; long lateHits = 0; var fixNear = new List<double>(); var fixFar = new List<double>(); double nearMinutes = 0, minutes = 0;
            foreach (var c in full)
            {
                foreach (var f in c.Shots)
                {
                    if (!said.TryGetValue((c.Id, f.Tick), out var x)) continue; if (f.Who >= 0 && x.who != f.Who && died.TryGetValue(f.Who, out var d) && d.Exists(k => k >= x.view - 2 && k <= f.Tick + 2)) { lateHits++; continue; }
                    int g = f.Tick - First; int w = f.Who >= 0 && g >= 0 && g < total && owner[g, f.Who] != owner[g, c.Id] || x.across ? 1 : 0; shots[w]++; if (x.who == f.Who) agree[w]++; if (f.Who >= 0) { seen[w]++; if (x.who == f.Who) given[w]++; }
                }
                bool Near(int tick) { int g = tick - First; for (int k = Math.Max(1, g - 20); k <= g; k++) if (k < total && owner[k, c.Id] != owner[k - 1, c.Id]) return true; return false; }
                for (int g = skip; g < total - 60; g++) { minutes += 1 / 3600.0; if (Near(First + g)) nearMinutes += 1 / 3600.0; }
                foreach (var f in c.Fixes) if (!f.expected) (Near(f.tick) ? fixNear : fixFar).Add(f.mm);
            }
            var crossings = keeper.Crossings.Where(k => k.tick >= First + skip && k.tick != tookOver + 1 && (tookOver < 0 || k.tick < tookOver)).ToList(); int onWall = 0, air = 0; double P(List<double> v, double p) { if (v.Count == 0) return 0; v.Sort(); return v[(int)Math.Min(v.Count - 1, v.Count * p)]; }
            foreach (var k in crossings) if (k.e < np) { if (scene.Flies(k.e)) air++; }
            onWall = cell[0].OnWall + cell[1].OnWall; string books = Audit(keeper, np, n, First + total); double secs = cost[0].Count / 60.0; var avg = cost.Select(v => v.Average()).ToArray(); foreach (var f in front) f.Dispose();
            return $"{{\"scene\":\"{scene.Name}\",\"players\":{np},\"fronts\":{front.Length},\"strip\":{plan.Strip},\"moving\":{(plan.Moving ? 1 : 0)},\"crossings\":{crossings.Count(k => k.e < np)},\"flying\":{air},\"onWall\":{onWall},\"inTheAir\":{cell[0].InAir + cell[1].InAir},\"dashing\":{cell[0].Dashing + cell[1].Dashing},\"arrowsAlong\":{cell[0].ArrowsAlong + cell[1].ArrowsAlong},\"creatureCrossings\":{crossings.Count(k => k.e >= np)},"
                + $"\"busiestHas\":{share / cost[0].Count * 100:F0},\"cellMs\":[{avg[0]:F2},{avg[1]:F2}],\"frontMs\":[{string.Join(",", avg.Skip(2).Select(v => v.ToString("F2")))}],\"copies\":{copies / (double)cost[0].Count:F0},\"betweenCellsKBs\":{(cell[0].LinkBytes + cell[1].LinkBytes - link0) / secs / 1024:F0},\"cellsToFrontKBs\":{(front[^1].FrameBytes - frame0) / secs / 1024:F0},\"biggestCrossingBytes\":{Math.Max(cell[0].WorstRecord, cell[1].WorstRecord)},\"downKBs\":{Enumerable.Range(0, np).Average(i => (double)front[i % front.Length].C[i].Bytes) / 1024 / secs:F1},"
                + $"\"shots\":[{shots[0]},{shots[1]}],\"agree\":[{100.0 * agree[0] / Math.Max(1, shots[0]):F2},{100.0 * agree[1] / Math.Max(1, shots[1]):F2}],\"seenHitsGiven\":[{100.0 * given[0] / Math.Max(1, seen[0]):F2},{100.0 * given[1] / Math.Max(1, seen[1]):F2}],\"alreadyDead\":{lateHits},\"hitsForwarded\":{cell[0].Forwarded + cell[1].Forwarded},\"hitsLost\":{cell[0].Lost + cell[1].Lost},"
                + $"\"correctionsAtCrossing\":{fixNear.Count},\"crossingMinutes\":{nearMinutes:F2},\"correctionsElsewherePerMinute\":{fixFar.Count / Math.Max(1e-9, minutes - nearMinutes):F2},\"worstAtCrossingMm\":{(fixNear.Count > 0 ? fixNear.Max() : 0):F0},\"worstElsewhereMm\":{(fixFar.Count > 0 ? fixFar.Max() : 0):F0},"
                + $"\"stepTooFastP99\":[{string.Join(",", step.Select(v => P(v, .99).ToString("F2")))}],\"stepTooFastP999\":[{string.Join(",", step.Select(v => P(v, .999).ToString("F2")))}],\"stepSamples\":[{string.Join(",", step.Select(v => v.Count))}],\"lateTicks\":{trouble},\"tookOverAfterMs\":{(tookOver < 0 ? 0 : (tookOver - killTick + 1) / 60.0 * 1000):F0},\"staleTicksIgnored\":{stale},{books}}}";
        }
        static float target;
        public static float MarchX(double at) => 250f * MathF.Sin((float)at * 0.03f);

        /// <summary>Every token that ever landed must be in exactly one place, and every one promised must have been answered.</summary>
        static string Audit(MeshFront k, int np, int n, int now)
        {
            var held = new Dictionary<ulong, int>(); void Hold(ulong t) => held[t] = held.GetValueOrDefault(t) + 1; int inFlight = 0;
            for (int e = 0; e < np; e++) { foreach (var t in k.X[e].Tokens) Hold(t); foreach (var p in k.C[e].Piles) if (p != null) Hold(p.Id); }
            var given = new HashSet<ulong>(); for (int e = 0; e < n; e++) foreach (var g in k.X[e].Out) { if (k.X[g.To].Knows(g.Number)) continue; inFlight++; if (g.Gift) Hold(g.Token); else given.Add(g.Token); }
            var landed = new Dictionary<ulong, int>(); var gone = new HashSet<ulong>(); var minted = new HashSet<ulong>(); var nothing = new HashSet<ulong>(); int sent = 0, got = 0;
            foreach (var b in k.Books) switch (b.what) { case MeshCell.Landed: landed[b.token] = landed.GetValueOrDefault(b.token) + 1; break; case MeshCell.Expired: gone.Add(b.token); break; case MeshCell.Minted: minted.Add(b.token); break; case MeshCell.Nothing: nothing.Add(b.token); break; case MeshCell.Sent: sent++; break; case MeshCell.Received: got++; break; }
            int doubled = held.Values.Count(v => v > 1) + landed.Values.Count(v => v > 1) + held.Keys.Count(gone.Contains), lost = landed.Keys.Count(t => !gone.Contains(t) && !held.ContainsKey(t)), fromNowhere = held.Keys.Count(t => !landed.ContainsKey(t)), unanswered = minted.Count(t => !landed.ContainsKey(t) && !nothing.Contains(t) && !given.Contains(t));
            return $"\"piles\":{landed.Count},\"taken\":{k.Books.Count(b => b.what == MeshCell.Taken)},\"farKills\":{minted.Count},\"gifts\":{sent},\"giftsArrived\":{got},\"onTheWay\":{inFlight},\"DOUBLED\":{doubled},\"LOST\":{lost},\"FROM_NOWHERE\":{fromNowhere},\"UNANSWERED\":{unanswered}";
        }
    }
}
