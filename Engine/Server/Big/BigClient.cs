using Sapien.Online;
using System;
using System.Collections.Generic;
using Sapien;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Net;
using System.Numerics;


namespace NetLab
{
    /// <summary>
    /// A whole client for the big world: predicts itself, draws the close circle from two confirmed moments and everybody else
    /// from shared packs, moved on by their speed and pulled gently onto the next pack.
    /// </summary>
    sealed class BigClient : INetLabView
    {
        public const int Ring = 32; const int Unseen = -100000;
        public readonly int Id; readonly int _n, _np; readonly bool _flies; readonly INetLabBot _bot; readonly AbilityLoadout _l = PlayerSim.Loadout();
        readonly int[] _state, _tag, _newest; readonly bool[] _here; int _latest; uint _mask;
        /// <summary>How far characters are drawn: false = where they should be by now (guessed on from their speed), true = a little
        /// late, on the path between the last two packs.</summary>
        public static bool Late = true;
        /// <summary>How late news is made good: false = the picture slides onto the new path, true = the body runs or flies after it.</summary>
        public static bool Believe = true;
        readonly FarBody[] _body; public long BodyTicks, BodySteps, FadeCount;
        /// <summary>For filming: stands still and only looks.</summary>
        public bool Still; public Func<int, float> StillYaw;
        const float Coast = 0.6f; public static float Keep = .85f, Spare = 1.1f, Extra = 4f; struct Coarse { public byte Yaw; public int Span; public bool Down; public int Tick, Tick0; public Vector3 Pos, Vel, Pos0, Vel0, Off; public double OffAt, LagAt; public float LagFrom, LagTo; public bool Dead;
            public readonly float Lag(double view) { float most = (float)Math.Max(0, view - LagAt) * (Believe ? .25f : .15f); return LagFrom + Math.Clamp(LagTo - LagFrom, -most, most); } }
        readonly Vector3[] _off; readonly double[] _offAt;
        readonly Coarse[] _far;
        Own _s; readonly Own[] _hist = new Own[128]; readonly int[] _histTick = new int[128]; readonly PlayerInput[] _in = new PlayerInput[128]; readonly bool[] _deadAt = new bool[128];
        readonly ulong[] _owned = new ulong[GamePlayer.OwnedWords]; readonly int[] _ownedTick = new int[GamePlayer.OwnedWords];
        int _tick; double _nextAt; readonly float[] _margins = new float[128]; int _marginN; double _slew; int _slewLeft, _lastTrouble = Unseen, _lastGap = Unseen, _nextTune;
        readonly double[] _arrive = new double[120]; int _arriveN; double _behind, _view; readonly byte[] _out = new byte[1024];
        // what happened, for the comparison
        public struct Fired { public int Tick, Who; public double View; public bool Coarse; public float Dist; public Vector3 At; }
        public readonly List<Fired> Shots = new(); public readonly List<(int tick, float mm, bool expected)> Fixes = new(); public bool Measure; public double ViewTicks; public long ViewN, Undecodable;
        /// <summary>News per character by distance: how many were in range, how often something came.</summary>
        public static readonly float[] Bands = { 15, 30, 60, 110, 300, 1000 }; public readonly long[] Seen = new long[6], News = new long[6], SeenFront = new long[6], NewsFront = new long[6];
        bool Front(Vector3 p) { p -= _s.Pos; float y = _s.M.ViewYaw * Maths.ToRadians; return p.X * MathF.Sin(y) + p.Z * MathF.Cos(y) > .7f * p.Length(); }

        public BigClient(int id, BigScene s, bool flies)
        {
            Id = id; _np = s.Players; _n = s.Players + s.Creatures; _flies = flies; _state = new int[_n * Ring * Pub.Words]; _tag = new int[_n * Ring]; _newest = new int[_n]; _here = new bool[_n]; _far = new Coarse[_n]; _off = new Vector3[_n]; _offAt = new double[_n]; _body = new FarBody[_n]; _path = new Point[_n * Path]; _pathN = new int[_n]; CastTick = new int[_n]; CastId = new byte[_n];
            for (int i = 0; i < _n; i++) _far[i].Tick = Unseen; _bot = s.Bot(id); Flies = s.Flies;
        }

        Span<int> At(int e, int tick) => _state.AsSpan((e * Ring + (tick & Ring - 1)) * Pub.Words, Pub.Words);
        bool Has(int e, int tick) => _tag[e * Ring + (tick & Ring - 1)] == tick;
        bool Dead => (_owned[GamePlayer.HpAt] & 0xFFFF) == 0;
        public Vector3 Feet => _s.Pos; public double View => _view; public bool Alive => _tick != 0 && !Dead;
        int Band(Vector3 p) { float d = (p - _s.Pos).Length(); for (int i = 0; i < 6; i++) if (d < Bands[i]) return i; return -1; }

        public void Read(byte[] b, int len, double now)
        {
            if (b[0] == 3) { if (_tick == 0) return; var x = new BitReader(b, 3, len); int t = (int)x.U(32); for (int packs = (int)x.U(5); packs > 0 && !x.Bad; packs--) { bool near = x.B(); x.Align(); Pack(ref x, t, near); } return; }
            var r = new BitReader(b, 3, len); int tick = (int)r.U(32); float margin = (sbyte)r.U(8) / 8f; bool missed = r.B(), first = _tick == 0;
            if (first) { _tick = tick + 5; _nextAt = now; _behind = now * 60 - tick + 3; _s = PlayerSim.Fresh(default, in _l); }
            if (missed && tick > _nextTune) _lastTrouble = _tick; if (margin < 15f) _margins[_marginN++ & 127] = margin;
            if (_latest != 0 && tick > _latest + 1) _lastGap = _tick;
            if (tick > _latest) { int by = tick - _latest; _mask = by > 32 ? 0 : by == 32 ? 1u << 31 : _mask << by | 1u << (by - 1); _latest = tick; } else if (tick < _latest && _latest - tick <= 32) _mask |= 1u << (_latest - tick - 1);
            _arrive[_arriveN++ % _arrive.Length] = now * 60 - tick;
            if (r.B()) { int at = tick - (int)r.U(6); bool ext = r.B(); var o = default(Own); OwnWire.Read(ref r, ref o); if (!r.Bad) Correct(at, in o, ext || first); }
            int words = (int)r.U(4);
            for (int i = 0; i < words; i++) { int k = (int)r.U(7); ulong v = r.B() ? r.U(16) : r.L(); if (!r.Bad && tick > _ownedTick[k]) { _owned[k] = v; _ownedTick[k] = tick; } }
            int gone = (int)r.U(5); for (int i = 0; i < gone; i++) { int e = (int)r.U(Teller.IdBits); bool hid = r.B(); if (tick < _newest[e]) continue; if (hid) { _body[e].On = false; _here[e] = false; _far[e].Tick = Unseen; } else if (_here[e]) Leave(e); }
            int looks = (int)r.U(2); for (int i = 0; i < looks; i++) { r.U(Teller.IdBits); for (int g = 0; g < 4; g++) r.U(24); }
            Span<int> none = stackalloc int[Pub.Words]; none.Clear(); Span<int> tmp = stackalloc int[Pub.Words]; bool whole = true;
            while (r.B() && !r.Bad)
            {
                int e = (int)r.U(Teller.IdBits), back = (int)r.U(5); bool still = r.B(); if (back != 0 && !Has(e, tick - back)) { Undecodable++; whole = false; break; }
                ReadOnlySpan<int> from = back == 0 ? none : At(e, tick - back); Pub.Read(ref r, tmp, from); if (r.Bad) break;
                if (still && back > 1 && _tag[e * Ring + (tick - 1 & Ring - 1)] < tick - 1) { from.CopyTo(At(e, tick - 1)); _tag[e * Ring + (tick - 1 & Ring - 1)] = tick - 1; }
                if (_tag[e * Ring + (tick & Ring - 1)] < tick) { tmp.CopyTo(At(e, tick)); _tag[e * Ring + (tick & Ring - 1)] = tick; }
                if (tick > _newest[e])
                {
                    // Into the close circle: from where it was drawn, pulled onto the exact place within a sixth of a second.
                    bool came = !_here[e] && FarAt(e, _view, out var was) && !_far[e].Dead; _off[e] = default; var from0 = came ? FarNow(e) : default; 
                    if (Believe && came && _body[e].On && Aim != e)
                    {
                        // It was drawn a little late. Now that its real path is known it runs that path a quarter faster until it is on time.
                        came = false; ref var f = ref _far[e]; var p = Pos(e, tick); float lag = f.Lag(_view), span = (tick - f.Tick) / 60f; f.Tick0 = f.Tick; f.Pos0 = f.Pos; f.Vel0 = f.Vel; f.Tick = tick; f.Pos = p; if (span > 0f && (p - f.Pos0).Length() < 90f * span + 1f) f.Vel = (p - f.Pos0) / span; f.LagFrom = lag; f.LagTo = 0f; f.LagAt = _view; Said(e, false);
                    }
                    else _body[e].On = false; _newest[e] = tick; _here[e] = true;
                    if (came) { var gap = from0 - Pos(e, tick); if (gap.LengthSquared() < 900f) { _off[e] = gap; _offAt[e] = _view; } }
                }
                if (Measure) { int band = Band(Pos(e, tick)); if (band >= 0) { News[band]++; if (Front(Pos(e, tick))) NewsFront[band]++; } }
            }
            if (!whole || r.Bad) return;
            for (int packs = (int)r.U(5); packs > 0 && !r.Bad; packs--) { bool near = r.B(); r.Align(); Pack(ref r, tick, near); }
        }

        void Pack(ref BitReader r, int tick, bool near)
        {
            People(ref r, tick, out int first, out int n0); if (r.Bad) return; r.Align();
            if (near) { for (int i = 0; i < n0; i++) if (r.B()) { int id = (int)r.U(8), at = tick - (int)r.U(4) * 4, e = _ids[i]; if (at > CastTick[e] + 4 && !_here[e]) { CastTick[e] = at; CastId[e] = (byte)id; Casts++; } } }
            else for (int i = (int)r.U(2); i > 0; i--) { int id = (int)r.U(8), many = (int)r.U(6); for (int k = 0; k < many; k++) { int e = _ids[(k * 7 + tick) % n0]; if (tick - CastTick[e] > 30 && !_here[e]) { CastTick[e] = tick; CastId[e] = (byte)id; Gists++; } } }
            r.Align();
        }
        readonly int[] _ids = new int[64]; public readonly int[] CastTick; public readonly byte[] CastId; public long Casts, Gists;

        void People(ref BitReader r, int tick, out int first, out int count)
        {
            int n = (int)r.U(6), ox = (int)r.U(17) - 65536, oy = (int)r.U(14) - 4096, oz = (int)r.U(17) - 65536, bx = (int)r.U(4), by = (int)r.U(4), bz = (int)r.U(4), bg = (int)r.U(4); float per = r.U(5) / 4f; int e = (int)r.U(Teller.IdBits); first = e; count = n;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) e += (int)r.U(bg); var p = new Vector3((ox + (int)r.U(bx)) * .1f, (oy + (int)r.U(by)) * .1f, (oz + (int)r.U(bz)) * .1f); Vector3 v = default;
                if (r.B()) { v.X = ((int)r.U(5) - 16) * per; v.Y = ((int)r.U(5) - 16) * per; v.Z = ((int)r.U(5) - 16) * per; }
                byte yaw = (byte)r.U(5); bool dead = r.B(), down = r.B(); if (r.Bad || e >= _n) { r.Bad = true; return; } _ids[i] = e; if (e == Id || tick <= _far[e].Tick) continue;
                bool near = _here[e]; if (Measure && !near) { int band = Band(p); if (band >= 0) { News[band]++; if (Front(p)) NewsFront[band]++; } }
                bool had = FarAt(e, _view, out var was); ref var f = ref _far[e]; float lag = f.Lag(_view); f.Tick0 = had ? f.Tick : tick; f.Pos0 = f.Pos; f.Vel0 = f.Vel; f.Tick = tick; f.Pos = p; f.Vel = v; f.Dead = dead; f.Yaw = yaw; f.Down = down; f.Off = default; f.OffAt = _view;
                if (!had || (f.Pos0 - p).Length() > 6f + (tick - f.Tick0) * 1.2f) { f.Tick0 = tick; f.LagFrom = f.LagTo = 0f; f.LagAt = _view; Said(e, true); if (had) continue; } // came back to life elsewhere: no path to draw
                else { int span = tick - f.Tick0; f.LagFrom = lag; f.LagAt = _view; f.LagTo = near ? 0f : Math.Clamp((Believe ? f.Span = Math.Max(span, (int)(f.Span * Keep)) : span) * Spare + (Believe ? Extra : -2f), 0f, Believe ? 75f : 90f); Said(e, false); }
                if (!Believe && had && FarAt(e, _view, out var now) && (was - now).LengthSquared() < 400f) f.Off = was - now;
            }
        }

        /// <summary>Out of the close circle: carry on from where it was drawn until a pack brings it.</summary>
        void Leave(int e)
        {
            bool had = Draw(e, _view, out var was, out _); _here[e] = false; if (Believe && had && !_body[e].On) { var v0 = Vector3.Zero; int n0 = _newest[e]; for (int k = n0 - 1; k > n0 - 12 && k > 0; k--) if (Has(e, k)) { v0 = (Pos(e, n0) - Pos(e, k)) * (60f / (n0 - k)); break; } if (v0.LengthSquared() > 8000f) v0 = default; _body[e].Begin(was, v0, true); } ref var f = ref _far[e]; if (f.Tick >= _newest[e] || !had) return;
            int t = _newest[e], p = 0; for (int k = t - 1; k > t - 12 && k > 0; k--) if (Has(e, k)) { p = k; break; }
            f.LagFrom = f.LagTo = 0f; f.LagAt = _view; f.Tick = f.Tick0 = t; f.Pos = Pos(e, t); f.Vel = p == 0 ? default : (Pos(e, t) - Pos(e, p)) * (60f / (t - p)); if (f.Vel.LengthSquared() > 8000f) f.Vel = default; f.Dead = (At(e, t)[Pub.Flags] & (e < _np ? 32 : 512)) != 0; f.Off = default; Said(e, true);
            f.Down = (At(e, t)[Pub.Flags] & 1) != 0; f.Yaw = (byte)(At(e, t)[Pub.Yaw] >> 4 & 31); if (!Believe && FarAt(e, _view, out var now) && (was - now).LengthSquared() < 400f) { f.Off = was - now; f.OffAt = _view; }
        }

        const int Path = 8; struct Point { public int T; public Vector3 P, V; } readonly Point[] _path; readonly int[] _pathN;
        /// <summary>Remember where somebody was said to be; a leap starts a new path.</summary>
        void Said(int e, bool leap) { ref var f = ref _far[e]; if (leap) _pathN[e] = 0; _path[e * Path + _pathN[e] % Path] = new Point { T = f.Tick, P = f.Pos, V = f.Vel }; _pathN[e]++; }
        static Vector3 Curve(Vector3 a, Vector3 va, Vector3 b, Vector3 vb, float span, float u) { float u2 = u * u, u3 = u2 * u; return a * (2 * u3 - 3 * u2 + 1) + va * (span * (u3 - 2 * u2 + u)) + b * (3 * u2 - 2 * u3) + vb * (span * (u3 - u2)); }

        bool FarAt(int e, double view, out Vector3 at)
        {
            ref var f = ref _far[e]; at = default; if (f.Tick == Unseen || view - f.Tick > 300) return false; // five seconds without a word: gone
            if (Late)
            {
                double v = view - f.Lag(view);
                if (Believe && v < f.Tick0) // drawn so late that more news is in than the last two
                {
                    int newer = _pathN[e] - 1; for (int i = newer - 1; i >= 0 && i > newer - Path; i--)
                    {
                        ref var a = ref _path[e * Path + i % Path]; ref var b = ref _path[e * Path + (i + 1) % Path]; if (v < a.T) continue;
                        at = Curve(a.P, a.V, b.P, b.V, (b.T - a.T) / 60f, (float)((v - a.T) / (b.T - a.T))); return true;
                    }
                }
                if (v < f.Tick && f.Tick0 < f.Tick)
                {
                    float span = (f.Tick - f.Tick0) / 60f, u = (float)((v - f.Tick0) / (f.Tick - f.Tick0)); if (u < 0f) at = f.Pos0 + f.Vel0 * Math.Max(u * span, -.25f);
                    else { float u2 = u * u, u3 = u2 * u; at = f.Pos0 * (2 * u3 - 3 * u2 + 1) + f.Vel0 * (span * (u3 - 2 * u2 + u)) + f.Pos * (3 * u2 - 2 * u3) + f.Vel * (span * (u3 - u2)); }
                }
                else if (Believe) at = f.Pos + f.Vel * (v > f.Tick ? Coast * (1f - MathF.Exp((float)(f.Tick - v) / 60f / Coast)) : (float)Math.Max(v - f.Tick, -30) / 60f); // no news: ease off, never stop dead
                else at = f.Pos + f.Vel * (float)(Math.Clamp(v - f.Tick, -30, 30) / 60.0);
            }
            else at = f.Pos + f.Vel * (float)(Math.Clamp(view - f.Tick, -30, 75) / 60.0); if (f.Off != default) at += f.Off * MathF.Exp((float)-Math.Max(0, view - f.OffAt) / 12f); return true;
        }

        void Correct(int at, in Own truth, bool expected)
        {
            int k = at & 127; if (_histTick[k] == at && OwnWire.Same(in _hist[k], in truth)) return; if (at >= _tick || _histTick[k] != at) { _s = truth; return; }
            Vector3 before = _s.Pos; _hist[k] = truth; _s = truth;
            for (int t = at + 1; t < _tick; t++) { var ev = new AbilityEvents(); int j = t & 127; if (_histTick[j] != t) continue; PlayerSim.Step(ref _s, _in[j], in _l, _deadAt[j], t, ref ev, _flies); _hist[j] = _s; }
            if (Measure) Fixes.Add((at, (_s.Pos - before).Length() * 1000f, expected));
        }

        Vector3 FarNow(int e) { if (Believe && _body[e].On) return _body[e].Pos; FarAt(e, _view, out var at); return at; }
        int Aim => _bot.Target;
        /// <summary>How much of somebody is to be seen while they fade.</summary>
        public bool Here(int e) => _here[e];
        /// <summary>For filming: seconds since somebody's last skill or shot this screen knows of, and which.</summary>
        public float Since(int e, out int what) { what = 0; if (!_here[e]) { what = CastId[e]; return CastTick[e] == 0 ? 99f : (float)(Moment(e) - CastTick[e]) / 60f; } var s = At(e, _newest[e]); if (s[Pub.SkillStart] == 0) return 99f; what = s[Pub.Skill]; return (_newest[e] - s[Pub.SkillStart] & 255) / 60f; }
        public float Visible(int e) => Believe && _body[e].On ? _body[e].Visible : 1f;
        public float Yaw(int e) => _here[e] ? At(e, _newest[e])[Pub.Yaw] * (360f / 512f) : _far[e].Yaw * 11.25f;

        /// <summary>Everybody who is not drawn exactly takes a step after the place the news says.</summary>
        void Bodies()
        {
            long a = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int e = 0; e < _n; e++)
            {
                if (e == Id) continue; ref var b = ref _body[e]; bool exact = _here[e]; if (exact && !b.On) continue;
                double when = exact ? _view - _far[e].Lag(_view) : _view; if (!(exact && when >= _far[e].Tick ? Exact(e, when, out var aim, out _) : FarAt(e, _view, out aim)) || Gone(e)) { b.On = false; continue; }
                if (!b.On) b.Begin(aim, _far[e].Vel, false);
                int fades = b.Fades; bool flies = e < _np && Flies(e), there = b.Step(aim, flies, exact ? (At(e, _newest[e])[Pub.Flags] & 1) != 0 || e >= _np : _far[e].Down || e >= _np); BodySteps++; FadeCount += b.Fades - fades;
                if (exact && there && when >= _view) b.On = false;
            }
            BodyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - a;
        }
        public Func<int, bool> Flies; public Vector3 Track(int e) { FarAt(e, _view, out var at); return at; } public bool Guessing(int e) => _view - _far[e].Lag(_view) > _far[e].Tick;
        /// <summary>The moment a character is drawn at.</summary>
        public bool Gone(int e) => !_here[e] && _far[e].Dead;
        public double Moment(int e) => _here[e] && !(Believe && _body[e].On) || !Late ? _view : _view - _far[e].Lag(_view);

        public bool Draw(int e, double view, out Vector3 at, out bool coarse)
        {
            if (Believe && _body[e].On) { at = _body[e].Pos; coarse = !_here[e]; return true; }
            bool ok = Exact(e, view, out at, out coarse); if (ok && !coarse && _off[e] != default) { float k = 1f - (float)(view - _offAt[e]) / 10f; if (k > 0f) at += _off[e] * k; else _off[e] = default; }
            return ok;
        }

        bool Exact(int e, double view, out Vector3 at, out bool coarse)
        {
            coarse = false; at = default; int newest = _newest[e]; if (!_here[e]) { coarse = true; return FarAt(e, view, out at); }
            int lo = (int)Math.Floor(view), a = 0, b = 0;
            for (int t = Math.Min(lo, newest), end = Math.Max(1, newest - Ring + 1); t >= end; t--) if (Has(e, t)) { a = t; break; }
            for (int t = Math.Max(lo + 1, newest - Ring + 1); t <= newest; t++) if (Has(e, t)) { b = t; break; }
            if (a == 0 && b == 0) return false;
            if (a == 0) { if (_far[e].Tick > view - 60 && FarAt(e, view, out at)) { coarse = true; return true; } at = Pos(e, b); return true; }
            if (b != 0) { at = Vector3.Lerp(Pos(e, a), Pos(e, b), (float)((view - a) / (b - a))); return true; }
            at = Pos(e, a); int p = 0; for (int t = a - 1; t > a - 12 && t > 0; t--) if (Has(e, t)) { p = t; break; }
            if (p == 0 || _latest - a > a - p) return true;
            var step = (Pos(e, a) - Pos(e, p)) / (a - p); if (step.Length() < 2f) at += step * (float)Math.Min(view - a, a - p + 2);
            return true;
        }
        Vector3 Pos(int e, int tick) { var s = At(e, tick); return new Vector3(Pub.F(s[0]), Pub.F(s[1]), Pub.F(s[2])); }
        bool Foe(int e) => e != Id && (e >= _np || e / 5 != Id / 5) && (_here[e] ? (At(e, _newest[e])[Pub.Flags] & (e < _np ? 32 : 512)) == 0 : _far[e].Tick != Unseen && !_far[e].Dead);
        Vector3 Last(int e) => _here[e] ? Pos(e, _newest[e]) : _far[e].Pos;

        public int Nearest(Vector3 from, float range, out Vector3 chest)
        {
            chest = default; int best = -1; float bd = range * range; for (int e = 0; e < _n; e++) { if (!Foe(e)) continue; float d = ((Vector3)from - Last(e)).LengthSquared(); if (d < bd) { bd = d; best = e; } }
            if (best < 0 || !TryGet(best, out chest)) return -1; var to = (Vector3)chest - (Vector3)from; float l = to.Length();
            return l > 1f && Solid.Hit(from, to / l, l) ? -1 : best;
        }
        public bool TryGet(int id, out Vector3 chest) { chest = default; if (!Foe(id) || !Draw(id, _view, out var p, out _)) return false; chest = p + Vector3.UnitY * 1.18f; return true; }
        public bool LootInReach(Vector3 from, out byte sequence) => LightClient.Reach(_owned, from, out sequence);

        public bool Due(double now) => _tick != 0 && now >= _nextAt; public byte[] Out => _out; public void Lead(Vector3 to) => _bot.Follow(to);
        public int Tick(double now)
        {
            Tune(); int n = Math.Min(_arriveN, _arrive.Length); double m1 = double.MinValue, m2 = double.MinValue; for (int i = 0; i < n; i++) { double v = _arrive[i]; if (v > m1) { m2 = m1; m1 = v; } else if (v > m2) m2 = v; }
            double want = m2 + 1.0 + (_tick - _lastGap < 600 ? 1.0 : 0.0); _behind += Math.Clamp(want - _behind, -0.02, 0.1); _view = now * 60 - _behind; _view = Math.Floor(_view) + Math.Clamp((int)((_view - Math.Floor(_view)) * 255.0), 1, 255) / 255.0;
            if (Believe) Bodies();
            PlayerInput input = default; bool dead = Dead; Vector3 feet = _s.Pos; if (Still) { input.SetYaw(StillYaw(_tick)); input.SetPitch(8f); input.SetAimOrigin((Vector3)feet + new Vector3(0f, 1.6f, 0f)); } else _bot.Think(_tick, feet, dead, this, ref input);
            input.InterpolationTick = (uint)Math.Max(1, (int)Math.Floor(_view) + 1); input.InterpolationFractionPacked = (ushort)(Math.Clamp((int)Math.Round((_view - Math.Floor(_view)) * 255.0), 1, 255) * 257);
            Vector3 eye = input.AimOrigin; input.FromFeet(feet);
            int k = _tick & 127; _in[k] = input; _deadAt[k] = dead; var ev = new AbilityEvents(); PlayerSim.Step(ref _s, input, in _l, dead, _tick, ref ev, _flies); _hist[k] = _s; _histTick[k] = _tick;
            if (Measure)
            {
                ViewTicks += _tick - _view; ViewN++; if (!dead && input.Fire.IsSet) Shoot(eye, in input);
                for (int e = _tick % 16; e < _n; e += 16) if (e != Id && Foe(e) && Draw(e, _view, out var p, out _)) { int band = Band(p); if (band >= 0) { Seen[band] += 16; if (Front(p)) SeenFront[band] += 16; } }
            }
            var w = new BitWriter(_out); Head(ref w, Id, _tick, _latest, _mask, OwnWire.Hash(in _s), true, _bot.Target); var prev = default(PlayerInput); var rel = new Mm();
            for (int i = 0; i < 4; i++) { int j = _tick - i & 127; var x = _histTick[j] == _tick - i ? _in[j] : input; InputWire.Write(ref w, in x, in prev, _tick - i, rel); prev = x; rel = x.EyeMm(); }
            _tick++; _nextAt += 1.0 / 60; if (_slewLeft > 0) { _nextAt -= _slew / 60; _slewLeft--; } if (now - _nextAt > 0.25) _nextAt = now; return w.Finish();
        }
        public static void Head(ref BitWriter w, int id, int tick, int latest, uint mask, uint hash, bool sure, int aim) { w.U(1, 8); w.U((uint)id, 16); w.U((uint)tick, 32); w.U((uint)latest, 32); w.U(mask, 32); w.U(hash, 16); w.B(sure); w.B(aim >= 0); if (aim >= 0) w.U((uint)aim, Teller.IdBits); }

        void Tune()
        {
            if (_tick < _nextTune) return; int n = Math.Min(_marginN, 40); if (n < 20) return; float m = float.MaxValue; for (int i = 1; i <= n; i++) m = Math.Min(m, _margins[_marginN - i & 127]);
            float want = (_tick - Math.Max(_lastTrouble, _lastGap) < 600 ? 1f : 0f) + 0.35f, err = Math.Clamp(want - m, -4f, 4f); if (Math.Abs(err) < 0.12f) err = 0f; _slewLeft = 20; _slew = err * 0.7 / 20; _nextTune = _tick + 90; _marginN = 0;
        }

        void Shoot(Vector3 o, in PlayerInput input)
        {
            input.Sanitized(out var i); Vector3 d = Maths.Look(i.Yaw, i.Pitch); float best = Solid.Hit(o, d, out var h, 60f) ? h.Far : 60f; int who = -1; bool coarse = false; Vector3 at = default;
            for (int e = 0; e < _n; e++)
            {
                if (!Foe(e) || !Draw(e, _view, out var p, out bool far)) continue; if ((p - (Vector3)o).LengthSquared() > 4000f) continue; var v = Volumes.Of(p, 0f, 0);
                for (var g = HitRegion.Head; g <= HitRegion.Legs; g++) { float t = CapsuleMath.Raycast(o, d, best, v.Get(g)); if (t < 0f || t > best || who == e && t >= best - 1e-4f) continue; best = t; who = e; coarse = far; at = p; }
            }
            Shots.Add(new Fired { Tick = _tick, Who = who, View = _view, Coarse = coarse, Dist = best, At = at });
        }
    }

    /// <summary>What light clients look at: the server's own picture of the world.</summary>
    sealed class Eyes { public BigPlayer[] C; public Vector3[] Pos; public bool[] Alive, Hidden; public Teller T; public BigScene Scene; public int Np => Scene.Players; }

    /// <summary>The rest of the crowd: real packets both ways and real confirmations, but it neither predicts nor decodes, so thousands fit beside the server.</summary>
    sealed class LightClient : INetLabView
    {
        public readonly int Id; readonly Eyes _s; readonly INetLabBot _bot; readonly PlayerInput[] _in = new PlayerInput[4]; readonly byte[] _out = new byte[1024]; readonly System.Random _r; ulong _got; int _view; readonly int _lag; readonly double _loss;
        public LightClient(int id, Eyes s, int lagTicks, double loss) { Id = id; _s = s; _lag = lagTicks; _loss = loss; _r = new System.Random(id); _bot = s.Scene.Bot(id); }
        public byte[] Out => _out;
        public void Lead(Vector3 to) => _bot.Follow(to);
        /// <summary>The packet for a tick (0 bytes = lost on the way). Knows what the server told up to a round trip ago.</summary>
        public int Tick(int tick)
        {
            _got = _got << 1 | (_r.NextDouble() < _loss ? 0ul : 1ul); tick--; int latest = tick - 1 - _lag; while (latest > tick - 32 && (_got >> (tick - 1 - latest) & 1) == 0) latest--; if (latest < 1000) latest = 0; _view = latest - 2;
            uint mask = 0; for (int k = 0; k < 32; k++) { int sh = tick - 1 - latest + 1 + k; if (sh < 64 && (_got >> sh & 1) != 0) mask |= 1u << k; }
            tick++; var c = _s.C[Id]; PlayerInput input = default; _bot.Think(tick, c.S.Pos, c.Dead, this, ref input);
            (input.AimXMm, input.AimYMm, input.AimZMm) = (0, 1600, 0); input.InterpolationTick = (uint)Math.Max(1, _view); input.InterpolationFractionPacked = 65535; _in[tick & 3] = input;
            var w = new BitWriter(_out); BigClient.Head(ref w, Id, tick, latest, latest == 0 ? 0 : mask, 0, false, _bot.Target); var prev = default(PlayerInput); var rel = new Mm();
            for (int i = 0; i < 4; i++) { var x = _in[tick - i & 3]; InputWire.Write(ref w, in x, in prev, tick - i, rel); prev = x; rel = x.EyeMm(); }
            int n = w.Finish(); return _r.NextDouble() < _loss ? 0 : n;
        }
        bool Foe(int e) => e != Id && _s.Alive[e] && !_s.Hidden[e] && (e >= _s.Np || e / 5 != Id / 5);
        public int Nearest(Vector3 from, float range, out Vector3 chest)
        {
            chest = default; int best = -1; float bd = range * range; _s.T.Around.Box(from.X - range, from.Z - range, from.X + range, from.Z + range, out var box); while (box.Next(out int e)) { if (!Foe(e)) continue; float d = ((Vector3)from - _s.Pos[e]).LengthSquared(); if (d < bd) { bd = d; best = e; } }
            if (best < 0 || !TryGet(best, out chest)) return -1; var to = (Vector3)chest - (Vector3)from; float l = to.Length(); return l > 1f && Solid.Hit(from, to / l, l) ? -1 : best;
        }
        public bool TryGet(int id, out Vector3 chest) { chest = default; if (!Foe(id) || _view < 1000) return false; var s = _s.T.Now(id, _view); chest = new Vector3(Pub.F(s[0]), Pub.F(s[1]) + 1.18f, Pub.F(s[2])); return true; }
        public bool LootInReach(Vector3 from, out byte sequence) => Reach(_s.C[Id].Owned, from, out sequence);
        public static bool Reach(ulong[] owned, Vector3 from, out byte sequence)
        {
            sequence = LootEdit.Next((byte)owned[GamePlayer.AckAt]);
            for (int i = 0; i < GamePlayer.PileCount; i++) { ulong v = owned[GamePlayer.PileAt + i]; if (v == 0) continue; float dx = (short)(ushort)v / GamePlayer.PileScale - from.X, dz = (short)(ushort)(v >> 16) / GamePlayer.PileScale - from.Z; if (dx * dx + dz * dz < 100f) return true; }
            return false;
        }
    }
}
