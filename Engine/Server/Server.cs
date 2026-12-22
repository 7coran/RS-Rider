using Sapien.Online;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Sapien;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Mobs;
using Sapien.Net;
using Sapien.Player;
using Sapien.Progression;
using System.Numerics;


namespace NetLab
{
    /// <summary>Worn gear (the game's own GearSlots sits in a file full of Netcode attributes).</summary>
    public struct GearSlots : IItemSlots
    {
        [System.Runtime.CompilerServices.InlineArray(16)] struct Row { ulong _; }
        Row _r; public readonly int Length => 16; public readonly Item Get(int i) => new Item(_r[i]); public void Set(int i, Item item) => _r[i] = item.Bits;
    }

    /// <summary>One connection and its player.</summary>
    sealed class Client : GamePlayer
    {
        public SocketAddress Addr; public bool Joined;
        // inputs by tick
        public readonly PlayerInput[] In = new PlayerInput[64]; public readonly int[] InTick = new int[64]; public readonly int[] InHash = new int[64];
        public int NewestInput; public float Margin = 9f; public bool MissedNow; public int Missed;
        // what this client has confirmed
        public float[] Due; public int[] Base, Since; public bool[] Known;
        public readonly Sent[] Ring = new Sent[64]; public readonly int[] OwnedBase = new int[OwnedWords];
        // correction
        public int CorrectTick; public Own Correct;
        // tallies
        public long Bytes, Packets, Entities, Corrections, UpBytes;
        public byte[] Buf = new byte[2048]; public int[] Pick; public float[] Key;
    }

    sealed class Sent { public int Tick; public bool Done; public int N, R, W; public ushort[] Ids = new ushort[256]; public ushort[] Gone = new ushort[32]; public byte[] Words = new byte[16]; }

    public sealed class Server
    {
        public const int Payload = 1090; const float Near = 25f, Enter = 110f, Leave = 125f;
        readonly NetLabScene _scene; readonly int _threads, _np, _n; readonly Client[] _c; readonly NetLabGame _g;
        readonly int[][] _hist = new int[64][]; readonly int[] _changed, _prevChanged; readonly Vector3[] _pos;
        readonly StreamWriter _log; readonly BinaryWriter _truth; readonly Socket _sock; int _tick = 1000;
        static bool SameParty(int a, int b) => a / 5 == b / 5;

        public Server(NetLabScene scene, int port, int threads, string outDir)
        {
            _scene = scene; _threads = threads; var boxes = World.Build();
            _g = new NetLabGame(scene, boxes, new Nav(boxes), _tick, () => new Client()) { SentScale = Pub.PosScale, Loud = !NetLabDebug.Off };
            _np = _g.Np; _n = _g.N; _pos = _g.Pos; _changed = new int[_n]; _prevChanged = new int[_n]; _c = Array.ConvertAll(_g.P, p => (Client)p);
            for (int i = 0; i < 64; i++) _hist[i] = new int[_n * Pub.Words];
            foreach (var c in _c) { c.Due = new float[_n]; c.Base = new int[_n]; c.Since = new int[_n]; c.Known = new bool[_n]; c.Pick = new int[_n]; c.Key = new float[_n]; for (int k = 0; k < 64; k++) c.Ring[k] = new Sent(); }
            _sock = Net.Socket(port);
            if (outDir != null) { _log = new StreamWriter(Path.Combine(outDir, "server.txt")); _truth = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(outDir, "truth.bin")), 1 << 20)); _truth.Write(_n); _truth.Write(_np); _g.Log = _log.WriteLine; }
        }

        // ---------------------------------------------------------------- receiving
        readonly byte[] _rx = new byte[2048]; readonly SocketAddress _from = new(AddressFamily.InterNetwork);
        double _tickStart; // time the next tick will run

        void Receive(double now)
        {
            while (_sock.Available > 0)
            {
                int n;
                try { n = _sock.ReceiveFrom(_rx, SocketFlags.None, _from); } catch (SocketException) { return; }
                var r = new BitReader(_rx, 0, n);
                if (r.U(8) != 1) continue;
                int id = (int)r.U(16); if (id >= _np) continue;
                var c = _c[id];
                if (!c.Joined) { c.Joined = true; c.Addr = new SocketAddress(AddressFamily.InterNetwork); _from.Buffer.Span[.._from.Size].CopyTo(c.Addr.Buffer.Span); c.Addr.Size = _from.Size; }
                c.UpBytes += n + 28;
                int newest = (int)r.U(32), acked = (int)r.U(32); uint mask = r.U(32); uint hash = r.U(16);
                if (newest == 0) continue; // still joining
                Ack(c, acked, mask);
                // How early did it come? 1 = a whole tick before it was needed.
                float margin = newest - _tick + (float)((_tickStart - now) * 60.0);
                if (newest > c.NewestInput) { c.NewestInput = newest; c.Margin = Math.Min(c.Margin, margin); }
                var prev = default(PlayerInput); var eye = default(Mm);
                for (int k = 0; k < 4; k++)
                {
                    int t = newest - k; var i = InputWire.Read(ref r, in prev, t, ref eye); prev = i;
                    if (r.Bad) break;
                    if (t < _tick || t >= _tick + 60 || c.InTick[t & 63] == t) continue;
                    c.In[t & 63] = i; c.InTick[t & 63] = t; c.InHash[t & 63] = k == 0 ? (int)hash : -1;
                }
            }
        }

        static void Ack(Client c, int newest, uint mask)
        {
            for (int k = 0; k <= 32; k++)
            {
                if (k > 0 && (mask & 1u << (k - 1)) == 0) continue;
                int t = newest - k; if (t <= 0) break; var s = c.Ring[t & 63];
                if (s.Tick != t || s.Done) continue;
                s.Done = true;
                for (int i = 0; i < s.N; i++) { int e = s.Ids[i]; if (t > c.Base[e] && t >= c.Since[e]) c.Base[e] = t; }
                for (int i = 0; i < s.R; i++) if (c.Known[s.Gone[i]] && c.Due[s.Gone[i]] < 0f) { c.Known[s.Gone[i]] = false; c.Due[s.Gone[i]] = 0f; }
                for (int i = 0; i < s.W; i++) if (t > c.OwnedBase[s.Words[i]]) c.OwnedBase[s.Words[i]] = t;
            }
            if (newest > c.Acked) c.Acked = newest;
        }

        // ---------------------------------------------------------------- one tick
        void Move()
        {
            foreach (var c in _c)
            {
                int k = _tick & 63;
                if (c.InTick[k] == _tick) c.Input = c.In[k];
                else { c.Input.Jump = c.Input.Dash = c.Input.Fire = c.Input.Interact = default; c.Input.EditIndex = 0; c.Input.InterpolationTick = 0; c.MissedNow = true; c.Missed++; }
                _g.Move(c);
                if (c.InTick[k] == _tick && c.InHash[k] >= 0 && OwnWire.Hash(in c.S) != (uint)c.InHash[k]) { c.CorrectTick = _tick; c.Correct = c.S; c.Corrections++; }
            }
        }

        // ---------------------------------------------------------------- telling everybody
        void Publish()
        {
            var now = _hist[_tick & 63]; var old = _hist[_tick - 1 & 63];
            for (int e = 0; e < _n; e++)
            {
                var s = now.AsSpan(e * Pub.Words, Pub.Words); if (e < _np) Look.Of(_c[e], _tick, s); else Look.Of(_g.M[e - _np], s);
                if (!s.SequenceEqual(old.AsSpan(e * Pub.Words, Pub.Words))) { _prevChanged[e] = _changed[e]; _changed[e] = _tick; }
            }
            if (_truth != null) { _truth.Write(_tick); for (int e = 0; e < _n; e++) { var p = e < _np ? _c[e].S.Pos : _g.M[e - _np].Pos; _pos[e] = p; _truth.Write(p.X); _truth.Write(p.Y); _truth.Write(p.Z); } }
            else for (int e = 0; e < _n; e++) _pos[e] = e < _np ? _c[e].S.Pos : _g.M[e - _np].Pos;
        }

        void Tell(int ci)
        {
            var c = _c[ci]; if (!c.Joined) return;
            var w = new BitWriter(c.Buf); var rec = c.Ring[_tick & 63]; rec.Tick = _tick; rec.Done = false; rec.N = rec.R = rec.W = 0;
            w.U(2, 8); w.U((uint)ci, 16); w.U((uint)_tick, 32);
            w.U((uint)(sbyte)Math.Clamp((int)MathF.Floor(c.Margin * 8f), -127, 127) & 255, 8); c.Margin = 15.8f; w.B(c.MissedNow); c.MissedNow = false;
            // Pushed, slowed or brought back this tick: it could not have predicted that, so say so at once.
            if (c.LastExternal == _tick) { c.CorrectTick = _tick; c.Correct = c.S; }
            // Its own character: normally one bit, "you predicted right". The whole state only when it did not.
            w.B(c.CorrectTick != 0);
            if (c.CorrectTick != 0) { w.U((uint)(_tick - c.CorrectTick), 6); w.B(c.CorrectTick - c.LastExternal < 45); OwnWire.Write(ref w, in c.Correct); c.CorrectTick = 0; }
            // Private numbers that changed and are not confirmed yet
            for (int i = 0; i < Client.OwnedWords && rec.W < 12; i++) if (c.OwnedChanged[i] > c.OwnedBase[i]) rec.Words[rec.W++] = (byte)i;
            w.U((uint)rec.W, 4); for (int i = 0; i < rec.W; i++) { w.U(rec.Words[i], 7); ulong v = c.Owned[rec.Words[i]]; bool small = v < 65536; w.B(small); if (small) w.U((uint)v, 16); else w.L(v); }
            // Who matters to this player, and how much
            Vector3 me = c.S.Pos; float yaw = c.S.M.ViewYaw * Maths.ToRadians, fx = MathF.Sin(yaw), fz = MathF.Cos(yaw); int n = 0;
            for (int e = 0; e < _n; e++)
            {
                if (e == ci) continue;
                float dx = _pos[e].X - me.X, dz = _pos[e].Z - me.Z, d2 = dx * dx + dz * dz;
                float limit = c.Known[e] ? Leave : Enter; bool see = d2 < limit * limit && !(_g.Hidden[e] && !SameParty(ci, e));
                if (!see) { if (c.Known[e] && rec.R < 31) { rec.Gone[rec.R++] = (ushort)e; c.Due[e] = -1f; } continue; }
                // New to this player, or back before the goodbye was confirmed: start from nothing.
                if (!c.Known[e] || c.Due[e] < 0f) { c.Known[e] = true; c.Due[e] = 3f; c.Base[e] = 0; c.Since[e] = _tick; }
                if (_changed[e] <= c.Base[e]) { c.Due[e] = 0f; continue; }
                float d = MathF.Sqrt(d2), rate = d < Near ? 1f : Near / d;
                if (rate < 1f && dx * fx + dz * fz > 0.966f * d) rate = 1f; // in the crosshair's direction: full rate
                c.Due[e] += rate;
                if (c.Due[e] >= 0.999f) { c.Key[n] = -c.Due[e]; c.Pick[n++] = e; }
            }
            w.U((uint)rec.R, 5); for (int i = 0; i < rec.R; i++) w.U(rec.Gone[i], 10);
            Array.Sort(c.Key, c.Pick, 0, n);
            var now = _hist[_tick & 63]; Span<int> none = stackalloc int[Pub.Words]; none.Clear();
            for (int i = 0; i < n && rec.N < 256 && w.Bits < (Payload - 48) * 8; i++)
            {
                int e = c.Pick[i], b = c.Base[e]; bool full = b == 0 || _tick - b > 30;
                w.B(true); w.U((uint)e, 10); w.U(full ? 0u : (uint)(_tick - b), 5); w.B(!full && _prevChanged[e] <= b);
                Pub.Write(ref w, now.AsSpan(e * Pub.Words, Pub.Words), full ? none : _hist[b & 63].AsSpan(e * Pub.Words, Pub.Words));
                rec.Ids[rec.N++] = (ushort)e; c.Due[e] = Math.Max(0f, Math.Min(c.Due[e] - 1f, 0.9f));
            }
            w.B(false); int len = w.Finish(); c.Bytes += len + 28; c.Packets++; c.Entities += rec.N;
            try { _sock.SendTo(c.Buf.AsSpan(0, len), SocketFlags.None, c.Addr); } catch (SocketException) { }
        }

        // ---------------------------------------------------------------- running
        public string Run(int seconds, int warm)
        {
            var watch = Stopwatch.StartNew(); double Now() => watch.Elapsed.TotalSeconds;
            _tickStart = 1e9; while (_c.Any(c => !c.Joined) && Now() < 60) { Receive(Now()); Thread.Sleep(2); }
            int joined = _c.Count(c => c.Joined); using var crew = new Crew(_threads);
            double start = Now() + 0.1; int total = seconds * 60, skip = warm * 60; var cost = new List<double>(total); var stage = new double[7]; var parts = new long[8]; long down = 0, downMax = 0, up = 0, ents = 0, packs = 0, missed = 0; int ticksIn = 1; int late = 0, gc = 0; long cpu0 = 0, alloc0 = 0; double wall0 = 0;
            for (int t = 0; t < total; t++, _tick++)
            {
                _tickStart = start + t / 60.0; double left; long rx = 0;
                while ((left = _tickStart - Now()) > 0)
                {
                    if (left > 0.0004 ? _sock.Poll((int)Math.Min(left * 1e6 - 200, 2000), SelectMode.SelectRead) : _sock.Available > 0) { long r0 = Stopwatch.GetTimestamp(); Receive(Now()); rx += Stopwatch.GetTimestamp() - r0; }
                }
                if (left < -0.004) late++;
                if (t == total - 180) { foreach (var c in _c) { down += c.Bytes; downMax = Math.Max(downMax, c.Bytes); up += c.UpBytes; ents += c.Entities; packs += c.Packets; missed += c.Missed; } ticksIn = t - skip; }
                if (t == skip)
                {
                    foreach (var c in _c) { c.Bytes = c.Packets = c.Entities = c.Corrections = c.UpBytes = 0; c.Missed = 0; }
                    Array.Clear(stage); cost.Clear(); _g.Kills = _g.Looted = _g.Hits = _g.ShotCount = _g.GunHits = 0; gc = GC.CollectionCount(0); alloc0 = GC.GetTotalAllocatedBytes(); cpu0 = Process.GetCurrentProcess().TotalProcessorTime.Ticks; wall0 = Now(); late = 0;
                }
                parts[0] = Stopwatch.GetTimestamp(); _g.Tick = _tick; Move(); parts[1] = Stopwatch.GetTimestamp(); _g.Creatures(); parts[2] = Stopwatch.GetTimestamp(); _g.Fight(); parts[3] = Stopwatch.GetTimestamp(); _g.Loot(); parts[4] = Stopwatch.GetTimestamp();
                Publish(); parts[5] = Stopwatch.GetTimestamp(); crew.For(_np, Tell); parts[6] = Stopwatch.GetTimestamp();
                stage[0] += rx; for (int i = 0; i < 6; i++) stage[i + 1] += parts[i + 1] - parts[i];
                if (t < total - 180) cost.Add((rx + parts[6] - parts[0]) * 1e3 / Stopwatch.Frequency);
            }
            double f = 1e3 / Stopwatch.Frequency / cost.Count, secs = Now() - wall0; var o = cost.OrderBy(x => x).ToArray(); double avg = o.Average();
            string line = $"{{\"scene\":\"{_scene.Name}\",\"players\":{_np},\"joined\":{joined},\"creatures\":{_g.Nm},\"threads\":{_threads},\"updatesPerSecond\":{1000 / avg:F0},\"avgMs\":{avg:F2},\"p99Ms\":{o[(int)(o.Length * .99)]:F2},\"worstMs\":{o[^1]:F2},\"lateTicks\":{late},\"cpuCores\":{(Process.GetCurrentProcess().TotalProcessorTime.Ticks - cpu0) / 1e7 / secs:F2}," +
                $"\"receive\":{stage[0] * f:F2},\"movement\":{stage[1] * f:F2},\"combat\":{stage[3] * f:F2},\"creaturesMs\":{stage[2] * f:F2},\"loot\":{stage[4] * f:F2},\"publish\":{stage[5] * f:F2},\"snapshots\":{stage[6] * f:F2}," +
                $"\"downKBs\":{down / (double)_np / (ticksIn / 60.0) / 1024:F2},\"downWorstKBs\":{downMax / (ticksIn / 60.0) / 1024:F2},\"upKBs\":{up / (double)_np / (ticksIn / 60.0) / 1024:F2},\"entitiesPerPacket\":{ents / (double)Math.Max(1, packs):F1}," +
                $"\"missedInputs\":{missed / (double)(ticksIn * _np) * 100:F3},\"shots\":{_g.ShotCount},\"gunHits\":{_g.GunHits},\"hits\":{_g.Hits},\"kills\":{_g.Kills},\"looted\":{_g.Looted},\"gc\":{GC.CollectionCount(0) - gc},\"allocPerTick\":{(GC.GetTotalAllocatedBytes() - alloc0) / cost.Count},\"memoryMB\":{Process.GetCurrentProcess().WorkingSet64 >> 20}}}";
            _log?.Dispose(); _truth?.Dispose(); return line;
        }
    }

    /// <summary>A few threads that split one loop and are waited for.</summary>
    sealed class Crew : IDisposable
    {
        readonly int _threads; readonly Thread[] _t; readonly SemaphoreSlim _go = new(0); readonly CountdownEvent _done = new(1); Action<int> _work; int _next, _count; bool _stop;
        public Crew(int threads) { _threads = threads; _t = new Thread[threads - 1]; for (int i = 0; i < _t.Length; i++) { _t[i] = new Thread(Loop) { IsBackground = true }; _t[i].Start(); } }
        void Loop() { while (true) { _go.Wait(); if (_stop) return; Take(); _done.Signal(); } }
        void Take() { int i; while ((i = Interlocked.Add(ref _next, 8) - 8) < _count) for (int k = i; k < Math.Min(i + 8, _count); k++) _work(k); }
        public void For(int count, Action<int> work) { _work = work; _count = count; _next = 0; if (_t.Length == 0) { Take(); return; } _done.Reset(_t.Length); _go.Release(_t.Length); Take(); _done.Wait(); }
        public void Dispose() { _stop = true; _go.Release(Math.Max(1, _t.Length)); }
    }

    /// <summary>What everybody may see of a character, as the numbers of <see cref="Pub"/>.</summary>
    static class Look
    {
        public static void Of(GamePlayer c, int tick, Span<int> s)
        {
            s.Clear(); ref var m = ref c.S.M; ref var a = ref c.S.A; var p = c.S.Pos;
            s[0] = Pub.P(p.X); s[1] = Pub.P(p.Y); s[2] = Pub.P(p.Z);
            s[Pub.Yaw] = (int)(m.ViewYaw * (512f / 360f)); s[Pub.Pitch] = (int)(m.ViewPitch * 0.7f);
            s[Pub.Flags] = (m.Grounded ? 1 : 0) | (m.Sprinting ? 2 : 0) | (m.OnWall ? 4 : 0) | (m.Aiming ? 8 : 0) | (m.IsDashing(tick) ? 16 : 0) | (c.Dead ? 32 : 0);
            s[Pub.Hp] = c.Hp; s[Pub.Skill] = a.Main.Ability; s[Pub.SkillStart] = a.Main.Busy ? a.Main.Start & 255 : 0; s[Pub.Off] = a.Off.Ability; s[Pub.OffStart] = a.Off.Busy ? a.Off.Start & 255 : 0;
            s[Pub.Shots] = c.Shots & 63; for (int g = 0; g < 4; g++) s[Pub.G0 + g] = c.GearLook[g];
        }
        public static void Of(Mob m, Span<int> s)
        {
            s.Clear(); s[0] = Pub.P(m.Pos.X); s[1] = Pub.P(m.Pos.Y); s[2] = Pub.P(m.Pos.Z); s[Pub.Yaw] = (int)(Maths.Repeat(m.Yaw, 360f) * (512f / 360f));
            s[Pub.Flags] = (int)m.Brain.State | m.K << 4 | m.Brain.Attack << 6 | (m.Brain.State == MobState.Dead ? 32 << 4 : 0); s[Pub.Hp] = Math.Max(0, m.Hp);
            if (m.Brain.State is MobState.Windup or MobState.Recover) { s[Pub.SkillStart] = m.StrikeTick & 255; s[Pub.G0] = Pub.P(m.Aim.X); s[Pub.G1] = Pub.P(m.Aim.Y); s[Pub.G2] = Pub.P(m.Aim.Z); }
        }
    }

    public static class World
    {
        public static NetLabBox[] Build()
        {
            var b = NetLabMap.Build(); var solid = new Solid();
            foreach (var x in b) solid.Box(x.Centre, x.Half, Solid.Turned(x.Pitch, x.Yaw));
            solid.Finish(); return b;
        }
    }

    public static class Net
    {
        public static Socket Socket(int port)
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 22, SendBufferSize = 1 << 22, Blocking = false };
            s.Bind(new IPEndPoint(IPAddress.Loopback, port)); return s;
        }
    }
}
