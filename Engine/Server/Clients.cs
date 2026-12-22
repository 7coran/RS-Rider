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
using Sapien.Net;
using System.Numerics;


// Prototypes/OwnEngine draws what a client knows and holds its mouse.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sapien")]

namespace NetLab
{
    /// <summary>A person instead of a scripted player: fills one tick of input.</summary>
    delegate void Hand(int tick, Vector3 feet, bool dead, ref PlayerInput input);

    /// <summary>A whole game client without pictures: predicts itself, decodes and draws others, and a scripted player holds the mouse.</summary>
    sealed class BotClient : INetLabView
    {
        public const int Ring = 32;
        public readonly int Id; readonly int _n, _np; readonly NetLabBot _bot; readonly AbilityLoadout _l = PlayerSim.Loadout();
        // others
        readonly int[] _state, _tag, _newest; readonly bool[] _here; int _latest; uint _mask;
        // self
        Own _s; readonly Own[] _hist = new Own[128]; readonly int[] _histTick = new int[128]; readonly PlayerInput[] _in = new PlayerInput[128]; readonly bool[] _deadAt = new bool[128];
        readonly ulong[] _owned = new ulong[Client.OwnedWords]; readonly int[] _ownedTick = new int[Client.OwnedWords];
        int _tick; double _nextAt; readonly float[] _margins = new float[128]; int _marginN; double _slew; int _slewLeft, _lastTrouble = -100000, _lastGap = -100000, _nextTune;
        // drawing clock: server ticks shown = now * 60 - _behind
        readonly double[] _arrive = new double[120]; int _arriveN; double _behind; double _view;
        readonly byte[] _out = new byte[1024]; readonly StreamWriter _log; readonly BinaryWriter _drawn;
        public long Corrections, Received, Lost, Undecodable; public int TooFar; public double ViewTicks; public long ViewN;

        /// <summary>Who plays, instead of the scripted player.</summary>
        public Hand Hand;
        public bool Joined => _tick != 0;
        public ref readonly Own Self => ref _s;
        public ulong Private(int word) => _owned[word];
        /// <summary>Where we are between our last two ticks, for a picture drawn now.</summary>
        public Vector3 Feet(double now)
        {
            int a = _tick - 2 & 127; if (_tick < 3 || _histTick[a] != _tick - 2) return _s.Pos;
            Vector3 from = _hist[a].Pos; if ((from - _s.Pos).LengthSquared() > 9f) return _s.Pos;
            return Vector3.Lerp(from, _s.Pos, (float)Math.Clamp((now - _nextAt) * 60 + 1, 0, 1));
        }
        /// <summary>Somebody else as they are to be drawn now; false when they are not in sight of this client.</summary>
        public bool Seen(int e, double now, out Vector3 at, out ReadOnlySpan<int> newest)
        {
            newest = default; if (!Draw(e, now * 60 - _behind, out at)) return false;
            newest = At(e, _newest[e]); return true;
        }

        public BotClient(int id, in NetLabScene scene, StreamWriter log, BinaryWriter drawn)
        {
            Id = id; _np = scene.Players; _n = scene.Players + scene.Creatures; _log = log; _drawn = drawn;
            _state = new int[_n * Ring * Pub.Words]; _tag = new int[_n * Ring]; _newest = new int[_n]; _here = new bool[_n];
            _bot = new NetLabBot(id, NetLabMap.Place(id % scene.Places, scene.Places), scene.Roam);
        }

        Span<int> At(int e, int tick) => _state.AsSpan((e * Ring + (tick & Ring - 1)) * Pub.Words, Pub.Words);
        bool Has(int e, int tick) => _tag[e * Ring + (tick & Ring - 1)] == tick;
        bool Dead => (_owned[Client.HpAt] & 0xFFFF) == 0;

        // ------------------------------------------------------------ from the server
        public void Read(byte[] b, int len, double now)
        {
            var r = new BitReader(b, 3, len); int tick = (int)r.U(32); float margin = (sbyte)r.U(8) / 8f; bool missed = r.B();
            Received++;
            bool first = _tick == 0;
            if (first)
            {
                _tick = tick + 5; _nextAt = now; _behind = now * 60 - tick + 3; _s = PlayerSim.Fresh(default, in _l);
            }
            // Fell far behind (the window was dragged, the machine slept): start again just ahead of the server instead of creeping back.
            else if (tick > _tick + 2) { _tick = tick + 5; _nextAt = now; _marginN = 0; _nextTune = _tick + 90; }
            if (missed && tick > _nextTune) _lastTrouble = _tick;
            if (margin < 15f) _margins[_marginN++ & 127] = margin;
            if (_latest != 0 && tick > _latest + 1) { Lost += tick - _latest - 1; _lastGap = _tick; }
            if (tick > _latest) { int by = tick - _latest; _mask = by > 32 ? 0 : by == 32 ? 1u << 31 : _mask << by | 1u << (by - 1); _latest = tick; }
            else if (tick < _latest && _latest - tick <= 32) { _mask |= 1u << (_latest - tick - 1); Lost--; }
            _arrive[_arriveN++ % _arrive.Length] = now * 60 - tick;

            if (r.B()) { int at = tick - (int)r.U(6); bool ext = r.B(); var o = default(Own); OwnWire.Read(ref r, ref o); if (!r.Bad) Correct(at, in o, ext || first); }
            int words = (int)r.U(4);
            for (int i = 0; i < words; i++) { int k = (int)r.U(7); ulong v = r.B() ? r.U(16) : r.L(); if (!r.Bad && tick > _ownedTick[k]) { _owned[k] = v; _ownedTick[k] = tick; } }
            int gone = (int)r.U(5); for (int i = 0; i < gone; i++) { int e = (int)r.U(10); if (tick >= _newest[e]) _here[e] = false; }
            Span<int> none = stackalloc int[Pub.Words]; none.Clear(); Span<int> tmp = stackalloc int[Pub.Words];
            while (r.B() && !r.Bad)
            {
                int e = (int)r.U(10), back = (int)r.U(5); bool still = r.B();
                if (back != 0 && !Has(e, tick - back)) { Undecodable++; break; }
                ReadOnlySpan<int> from = back == 0 ? none : At(e, tick - back);
                Pub.Read(ref r, tmp, from); if (r.Bad) break;
                if (still && back > 1 && _tag[e * Ring + (tick - 1 & Ring - 1)] < tick - 1) { from.CopyTo(At(e, tick - 1)); _tag[e * Ring + (tick - 1 & Ring - 1)] = tick - 1; }
                if (_tag[e * Ring + (tick & Ring - 1)] < tick) { tmp.CopyTo(At(e, tick)); _tag[e * Ring + (tick & Ring - 1)] = tick; }
                if (tick > _newest[e]) { _newest[e] = tick; _here[e] = true; }
                float dx = Pub.F(tmp[0]) - _s.Pos.X, dz = Pub.F(tmp[2]) - _s.Pos.Z; if (dx * dx + dz * dz > 130f * 130f && !first && !Dead && _tick - _fixedAt > 60) TooFar++;
            }
        }

        /// <summary>The server's word on one of our past ticks. If we had it right, nothing happens; else replay from there.</summary>
        int _fixedAt;
        void Correct(int at, in Own truth, bool expected)
        {
            _fixedAt = _tick;
            int k = at & 127;
            if (_histTick[k] == at && OwnWire.Same(in _hist[k], in truth)) return;
            if (at >= _tick) { _s = truth; return; }
            if (_histTick[k] != at) { _s = truth; return; }
            Vector3 before = _s.Pos; var was = _hist[k]; _hist[k] = truth; _s = truth;
            for (int t = at + 1; t < _tick; t++)
            {
                var ev = new AbilityEvents(); int j = t & 127; if (_histTick[j] != t) continue;
                PlayerSim.Step(ref _s, _in[j], in _l, _deadAt[j], t, ref ev); _hist[j] = _s;
            }
            Corrections++; _log?.WriteLine($"K {Id} {at} {(_s.Pos - before).Length() * 1000f:F1} {(expected ? 1 : 0)} {(expected || NetLabDebug.Off ? "" : NetLabDebug.Diff(before, in was, in truth))}");
        }

        // ------------------------------------------------------------ drawing others
        bool Draw(int e, double view, out Vector3 at)
        {
            at = default; int newest = _newest[e]; if (newest == 0 || !_here[e]) return false;
            int lo = (int)Math.Floor(view), a = 0, b = 0;
            for (int t = Math.Min(lo, newest), end = Math.Max(1, newest - Ring + 1); t >= end; t--) if (Has(e, t)) { a = t; break; }
            for (int t = Math.Max(lo + 1, newest - Ring + 1); t <= newest; t++) if (Has(e, t)) { b = t; break; }
            if (a == 0 && b == 0) return false;
            if (a == 0) { at = Pos(e, b); return true; }
            if (b != 0) { at = Vector3.Lerp(Pos(e, a), Pos(e, b), (float)((view - a) / (b - a))); return true; }
            at = Pos(e, a); int p = 0; for (int t = a - 1; t > a - 12 && t > 0; t--) if (Has(e, t)) { p = t; break; }
            // Nothing newer yet. If an update was due and did not come it stands still; otherwise guess ahead briefly.
            if (p == 0 || _latest - a > a - p) return true;
            var step = (Pos(e, a) - Pos(e, p)) / (a - p); if (step.Length() < 1f) at += step * (float)Math.Min(view - a, a - p + 2);
            return true;
        }
        Vector3 Pos(int e, int tick) { var s = At(e, tick); return new Vector3(Pub.F(s[0]), Pub.F(s[1]), Pub.F(s[2])); }
        bool Foe(int e) => e != Id && _here[e] && _newest[e] != 0 && (e >= _np || e / 5 != Id / 5) && (At(e, _newest[e])[Pub.Flags] & (e < _np ? 32 : 512)) == 0;

        public int Nearest(Vector3 from, float range, out Vector3 chest)
        {
            chest = default; int best = -1; float bd = range * range;
            for (int e = 0; e < _n; e++) { if (!Foe(e)) continue; float d = ((Vector3)from - Pos(e, _newest[e])).LengthSquared(); if (d < bd) { bd = d; best = e; } }
            if (best < 0 || !TryGet(best, out chest)) return -1;
            var to = (Vector3)chest - (Vector3)from; float l = to.Length();
            return l > 1f && Solid.Hit(from, to / l, l) ? -1 : best;
        }
        public bool TryGet(int id, out Vector3 chest) { chest = default; if (!Foe(id) || !Draw(id, _view, out var p)) return false; chest = p + Vector3.UnitY * 1.18f; return true; }
        public bool LootInReach(Vector3 from, out byte sequence)
        {
            sequence = LootEdit.Next((byte)_owned[Client.AckAt]);
            for (int i = 0; i < Client.PileCount; i++)
            {
                ulong v = _owned[Client.PileAt + i]; if (v == 0) continue; float dx = (short)(ushort)v / GamePlayer.PileScale - from.X, dz = (short)(ushort)(v >> 16) / GamePlayer.PileScale - from.Z;
                if (dx * dx + dz * dz < 100f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ our own tick
        public bool Due(double now) => _tick != 0 && now >= _nextAt;
        public int Hello() { var w = new BitWriter(_out); w.U(1, 8); w.U((uint)Id, 16); w.U(0, 32); w.U(0, 32); w.U(0, 32); w.U(0, 16); return w.Finish(); }
        public byte[] Out => _out;

        public int Tick(double now, bool measure)
        {
            Tune(now);
            // Show others as late as the line demands and no later.
            int n = Math.Min(_arriveN, _arrive.Length); double m1 = double.MinValue, m2 = double.MinValue;
            for (int i = 0; i < n; i++) { double v = _arrive[i]; if (v > m1) { m2 = m1; m1 = v; } else if (v > m2) m2 = v; }
            double want = m2 + 1.0 + (_tick - _lastGap < 600 ? 1.0 : 0.0); _behind += Math.Clamp(want - _behind, -0.02, 0.1); _view = now * 60 - _behind;
            _view = Math.Floor(_view) + Math.Clamp((int)((_view - Math.Floor(_view)) * 255.0), 1, 255) / 255.0; // the moment exactly as it is told to the server

            PlayerInput input = default; bool dead = Dead; Vector3 feet = _s.Pos;
            if (Hand != null) Hand(_tick, feet, dead, ref input); else _bot.Think(_tick, feet, dead, this, ref input);
            input.InterpolationTick = (uint)Math.Max(1, (int)Math.Floor(_view) + 1); input.InterpolationFractionPacked = (ushort)(Math.Clamp((int)Math.Round((_view - Math.Floor(_view)) * 255.0), 1, 255) * 257);
            Vector3 eye = input.AimOrigin; input.FromFeet(feet);
            int k = _tick & 127; _in[k] = input; _deadAt[k] = dead; var ev = new AbilityEvents();
            PlayerSim.Step(ref _s, input, in _l, dead, _tick, ref ev); _hist[k] = _s; _histTick[k] = _tick;
            if (measure)
            {
                ViewTicks += _tick - _view; ViewN++;
                if (!dead && input.Fire.IsSet) Shoot(eye, in input);
                if (Id % 10 == 0 && _tick % 7 == 0) Sample();
            }
            var w = new BitWriter(_out); w.U(1, 8); w.U((uint)Id, 16); w.U((uint)_tick, 32); w.U((uint)_latest, 32); w.U(_mask, 32); w.U(OwnWire.Hash(in _s), 16);
            var prev = default(PlayerInput); var rel = new Mm();
            for (int i = 0; i < 4; i++) { int j = _tick - i & 127; var x = _histTick[j] == _tick - i ? _in[j] : input; InputWire.Write(ref w, in x, in prev, _tick - i, rel); prev = x; rel = x.EyeMm(); }
            _tick++; _nextAt += 1.0 / 60; if (_slewLeft > 0) { _nextAt -= _slew / 60; _slewLeft--; }
            if (now - _nextAt > 0.25) _nextAt = now;
            return w.Finish();
        }

        /// <summary>Run just early enough that inputs reach the server in time: a third of a tick spare, one more tick while packets go missing.</summary>
        void Tune(double now)
        {
            if (_tick < _nextTune) return;
            int n = Math.Min(_marginN, 40); if (n < 20) return;
            float m = float.MaxValue; for (int i = 1; i <= n; i++) m = Math.Min(m, _margins[_marginN - i & 127]);
            float want = (_tick - Math.Max(_lastTrouble, _lastGap) < 600 ? 1f : 0f) + 0.35f; float err = Math.Clamp(want - m, -4f, 4f); if (Math.Abs(err) < 0.12f) err = 0f;
            _slewLeft = 20; _slew = err * 0.7 / 20; _nextTune = _tick + 90; _marginN = 0;
        }

        void Shoot(Vector3 o, in PlayerInput input)
        {
            input.Sanitized(out var i); Vector3 d = Maths.Look(i.Yaw, i.Pitch);
            float best = Solid.Hit(o, d, out var h, 60f) ? h.Far : 60f; int who = -1; var region = HitRegion.None; Vector3 at = default;
            for (int e = 0; e < _n; e++)
            {
                if (!Foe(e) || !Draw(e, _view, out var p)) continue; var v = Volumes.Of(p, 0f, 0);
                for (var g = HitRegion.Head; g <= HitRegion.Legs; g++) { float t = CapsuleMath.Raycast(o, d, best, v.Get(g)); if (t < 0f || t > best || who == e && t >= best - 1e-4f) continue; best = t; who = e; region = g; at = p; }
            }
            _log?.WriteLine($"C {Id} {_tick} {_view:F3} {who} {(int)region} {at.X:F3} {at.Y:F3} {at.Z:F3}{(NetLabDebug.Off ? "" : $" {o.X:F4} {o.Y:F4} {o.Z:F4} {d.X:F5} {d.Y:F5} {d.Z:F5} {best:F3} {h.Far:F3}")}");
        }

        void Sample()
        {
            if (_drawn == null) return;
            for (int e = 0; e < _n; e++)
            {
                if (e == Id || !Draw(e, _view, out var p)) continue; float d = (p - _s.Pos).Length(); if (d > 120f) continue;
                _drawn.Write((float)(_view - Math.Floor(_view))); _drawn.Write((int)Math.Floor(_view)); _drawn.Write((ushort)e); _drawn.Write((ushort)d); _drawn.Write(p.X); _drawn.Write(p.Y); _drawn.Write(p.Z);
            }
        }
    }

    static class NetLabDebug
    {
        public static readonly bool Off = Environment.GetEnvironmentVariable("NETLAB_WHY") == null;
        /// <summary>Which parts of the prediction were off.</summary>
        public static string Diff(Vector3 _, in Own a, in Own b)
        {
            var o = ""; if (a.Pos.X != b.Pos.X || a.Pos.Y != b.Pos.Y || a.Pos.Z != b.Pos.Z) o += " pos";
            foreach (var f in typeof(Sapien.Player.MotorState).GetFields()) if (!f.IsStatic && !f.GetValue(a.M).Equals(f.GetValue(b.M))) o += " " + f.Name;
            foreach (var f in typeof(AbilityState).GetFields()) if (!f.IsStatic && !f.IsLiteral && !f.GetValue(a.A).Equals(f.GetValue(b.A))) o += " A." + f.Name;
            return o;
        }
    }

    static class InputExt { public static void Sanitized(this in PlayerInput i, out PlayerInput o) { o = i; o.Sanitize(PlayerSim.Motor.minPitch, PlayerSim.Motor.maxPitch); } }

    /// <summary>Many clients in one process, sharing one socket (the server still sends each its own packets).</summary>
    static class Clients
    {
        public static string Run(NetLabScene scene, int first, int count, int port, int seconds, int warm, double delay, double jitter, double loss, string outDir)
        {
            World.Build(); var log = outDir == null ? null : new StreamWriter(Path.Combine(outDir, $"clients{first}.txt")); var drawn = outDir == null ? null : new BinaryWriter(new BufferedStream(File.Create(Path.Combine(outDir, $"drawn{first}.bin")), 1 << 20));
            var bots = new BotClient[count]; for (int i = 0; i < count; i++) bots[i] = new BotClient(first + i, in scene, log, drawn);
            var sock = Net.Socket(0); var to = new IPEndPoint(IPAddress.Loopback, port).Serialize(); var from = new SocketAddress(AddressFamily.InterNetwork); var buf = new byte[2048];
            var up = new Line(first + 1, delay, jitter, loss); var down = new Line(first + 2, delay, jitter, loss);
            var watch = Stopwatch.StartNew(); double Now() => watch.Elapsed.TotalSeconds; double started = 0, end = 1e9, lastHello = -1, worst = 0, last = 0;
            while (Now() < end)
            {
                double now = Now(); if (started > 0 && now > started + warm) worst = Math.Max(worst, now - last); last = now;
                if (started == 0 && now - lastHello > 0.25) { lastHello = now; foreach (var b in bots) { int n = b.Hello(); sock.SendTo(b.Out.AsSpan(0, n), SocketFlags.None, to); } }
                bool idle = true;
                for (int i = 0; i < 400 && sock.Available > 0; i++) { int n; try { n = sock.ReceiveFrom(buf, SocketFlags.None, from); } catch (SocketException) { break; } if (n < 8 || buf[0] != 2) continue; down.Put(buf, n, buf[1] | buf[2] << 8, now); idle = false; }
                while (down.Take(now, out var p, out int len, out int who)) { if (started == 0) { started = now; end = now + seconds - 1; } bots[who - first].Read(p, len, now); down.Back(p); idle = false; }
                foreach (var b in bots) if (b.Due(now)) { int n = b.Tick(now, now > started + warm && now < end - 2); up.Put(b.Out, n, b.Id, now); idle = false; }
                while (up.Take(now, out var p, out int len, out _)) { try { sock.SendTo(p.AsSpan(0, len), SocketFlags.None, to); } catch (SocketException) { } up.Back(p); idle = false; }
                if (idle) Thread.Sleep(TimeSpan.FromMilliseconds(0.15));
            }
            log?.Dispose(); drawn?.Dispose();
            return $"{{\"clients\":{count},\"viewDelayMs\":{bots.Sum(b => b.ViewTicks) / Math.Max(1, bots.Sum(b => b.ViewN)) / 60 * 1000:F1},\"corrections\":{bots.Sum(b => b.Corrections)},\"received\":{bots.Sum(b => b.Received)},\"undecodable\":{bots.Sum(b => b.Undecodable)},\"tooFar\":{bots.Sum(b => b.TooFar)},\"worstLoopMs\":{worst * 1000:F1}}}";
        }
    }
}
