using Sapien.Online;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Threading;
using Sapien;
using Sapien.Net;



namespace NetLab
{
    /// <summary>One connection: its inputs, and what it has been told and confirmed.</summary>
    sealed unsafe class BigPlayer : GamePlayer
    {
        // inputs by tick
        public readonly PlayerInput[] In = new PlayerInput[64]; public readonly int[] InTick = new int[64], InHash = new int[64];
        public int NewestInput; public float Margin = 9f; public bool MissedNow; public int Missed, Corrections;
        public int CorrectTick; public Own Correct;
        // the close circle: characters this player hears about one by one, as differences from what it confirmed
        public const int Slots = 128, Close = 96;
        public float Cut = float.MaxValue; public ulong Leave0, Leave1, Open; 
        // side by side in memory, because every packet runs over all of it
        public readonly int* Who, Base, Since; public readonly float* Due; public readonly bool* Used;
        public BigPlayer() { var p = (int*)NativeMemory.AlignedAlloc(Slots * 17, 64); new Span<byte>(p, Slots * 17).Clear(); Who = p; Base = p + Slots; Due = (float*)(p + Slots * 2); Since = p + Slots * 3; Used = (bool*)(p + Slots * 4); new Span<int>(Base, Slots).Fill(int.MaxValue); }
        ~BigPlayer() => NativeMemory.AlignedFree(Who);
        public byte[] SlotOf; public byte[] LookKnown; public bool AllClose; public int CloseCount; public bool Eager; public float Slower = 1f;
        public readonly Told[] Ring = new Told[64]; public readonly int[] OwnedBase = new int[OwnedWords];
        public readonly int[] Foe = new int[8], FoeTick = new int[8]; public int FoeAt;
        public readonly byte[] Buf = GC.AllocateArray<byte>(2048, true), More = GC.AllocateArray<byte>(1200, true); public int Len, MoreLen; public float Want; public bool Wide; public long WideTicks; public readonly int[] PackAt = new int[1024];
        // tallies
        public long Bytes, Singles, SharedBytes, UpBytes;
        public void Init(int n) { SlotOf = new byte[n]; Array.Fill(SlotOf, (byte)255); LookKnown = new byte[n]; for (int i = 0; i < 64; i++) Ring[i] = new Told(); }
        /// <summary>Somebody this player fights or aims at: told at full rate for the next three seconds.</summary>
        public void Against(int e, int tick)
        {
            for (int i = 0; i < 8; i++) if (Foe[i] == e && FoeTick[i] != 0) { FoeTick[i] = tick; return; }
            Foe[FoeAt & 7] = e; FoeTick[FoeAt++ & 7] = tick; if (SlotOf[e] == 255) Eager = true;
        }
        public bool Fighting(int e, int tick) { for (int i = 0; i < 8; i++) if (Foe[i] == e && tick - FoeTick[i] < 180) return true; return false; }
    }

    /// <summary>What one packet held, so its confirmation can be booked.</summary>
    sealed class Told { public int Tick; public bool Done; public int N, R, W, L; public readonly ushort[] Ids = new ushort[96], Gone = new ushort[32], Looks = new ushort[4]; public readonly byte[] Slots = new byte[96], Words = new byte[16]; }

    /// <summary>
    /// Tells everybody what they need and no more, with the work split by receiver, so more cores or more machines mean more
    /// receivers. Two ways of telling: up to 96 characters one by one (near, in the crosshair, party, whoever you fight) at up
    /// to 60 a second; everybody else in shared packs of neighbours, packed once and copied to whoever is in range, a few
    /// times a second, with their speed so that the screen can move them on in between.
    /// </summary>
    sealed unsafe class Teller
    {
        public const int IdBits = 13, Payload = 1064; const int Rounds = 6, PackMost = 56;
        /// <summary>How far the close circle reaches, how far people on the ground are shown, how far flyers are.</summary>
        public const float CloseRange = 110f, GroundRange = 300f, AirRange = 1000f;
        const float Near = 25f;
        /// <summary>Of a packet, the most that shared packs may take while the close circle wants more.</summary>
        public float SharedShare = 0.45f;
        /// <summary>In a fight so big that the shared packs do not fit, a second packet a tick with nothing but them: 128 KB/s instead of 64.</summary>
        public bool MayWiden;
        /// <summary>Favour what the player looks at: people in view more often, people behind a steady trickle, and at once when they come into view.</summary>
        public bool ByLook;
        /// <summary>The last thing everybody did that shows: a skill, or 255 for a shot.</summary>
        public readonly int[] ActTick, ActId; const int ActWindow = 60;
        /// <summary>For comparison: no shared packs, everybody in range told one by one like the first test did.</summary>
        public readonly int N, Np; public readonly Vector3[] Pos; public readonly bool[] Hidden, Flies; public readonly int[][] Hist = new int[64][]; public readonly int[] Changed, Prev;
        readonly Vector3[] _vel, _seen; readonly int[] _hidAt, _hiddenNow; int _hiddenCount; readonly float[] _px, _py, _pz; readonly Grid _grid; readonly float _half; int _tick;

        public sealed class Pack { public float X, Y, Z, R; public uint Hash; public int First, Count, Len; public bool Air; public readonly byte[] B = new byte[900], Acts = new byte[128], Gist = new byte[8]; public int ActsLen, GistLen; public int Size(bool near) => Len + 2 + (near ? ActsLen : GistLen); }
        readonly List<Pack> _packs = new(), _spare = new(); readonly int[] _order; readonly uint[] _key; int _groundCount, _total; readonly Pack[][] _byPhase = new Pack[Rounds][]; readonly int[] _phaseCount = new int[Rounds];
        /// <summary>Everybody by place, this tick.</summary>
        public Grid Around => _grid;
        public int PackCount => _packs.Count; public long PackBytes;
        static bool SameParty(int a, int b) => a / 5 == b / 5;

        public Teller(int np, int n, float half, Vector3[] pos, bool[] hidden, bool[] flies)
        {
            N = n; Np = np; Pos = pos; Hidden = hidden; Flies = flies; _half = half; _grid = new Grid(n, half + 40f); Changed = new int[n]; Prev = new int[n]; _vel = new Vector3[n]; _seen = new Vector3[n]; _hidAt = new int[n]; _order = new int[n]; _px = new float[n + 8]; _py = new float[n + 8]; _pz = new float[n + 8]; _hiddenNow = new int[n]; _news = (ulong*)NativeMemory.AlignedAlloc((nuint)(n * NewsBack * 32), 64); new Span<ulong>(_news, n * NewsBack * 4).Clear(); ActTick = new int[n]; ActId = new int[n]; _key = new uint[n];
            for (int i = 0; i < 64; i++) Hist[i] = new int[n * Pub.Words]; for (int i = 0; i < Rounds; i++) _byPhase[i] = new Pack[64];
        }

        public Span<int> Now(int e, int tick) => Hist[tick & 63].AsSpan(e * Pub.Words, Pub.Words);
        /// <summary>Call after writing <see cref="Now"/> for this tick.</summary>
        public void Note(int e, int tick)
        {
            var s = Now(e, tick); var o = Now(e, tick - 1); if (!s.SequenceEqual(o)) { Prev[e] = Changed[e]; Changed[e] = tick; }
            if (e < Np) { if (s[Pub.SkillStart] != 0 && s[Pub.SkillStart] != o[Pub.SkillStart]) { ActTick[e] = tick; ActId[e] = Math.Min(254, s[Pub.Skill]); } else if (s[Pub.Shots] != o[Pub.Shots] && tick - ActTick[e] > 6) { ActTick[e] = tick; ActId[e] = 255; } }
            if (!Hidden[e]) { _seen[e] = Pos[e]; _hidAt[e] = tick; }
            var w = Now(e, tick - 4); _vel[e] = new Vector3(Pub.F(s[0] - w[0]), Pub.F(s[1] - w[1]), Pub.F(s[2] - w[2])) * 15f; if (_vel[e].LengthSquared() > 90f * 90f) _vel[e] = default;
        }

        // ------------------------------------------------------------ shared packs
        static uint Spread(uint v) { v = (v | v << 8) & 0x00FF00FF; v = (v | v << 4) & 0x0F0F0F0F; v = (v | v << 2) & 0x33333333; return (v | v << 1) & 0x55555555; }

        /// <summary>Once a tick before anybody is told: places, and every sixth tick new neighbourhoods.</summary>
        public void Sort(int tick, Action<int, Action<int>> par)
        {
            _tick = tick; _grid.Build(Pos, N); _hiddenCount = 0;
            for (int e = 0; e < N; e++) { var p = Pos[e]; if (Hidden[e]) _hiddenNow[_hiddenCount++] = e; if (Hidden[e] || p.Y < -1000f) p = new Vector3(1e9f, 0f, 1e9f); _px[e] = p.X; _py[e] = p.Y; _pz[e] = p.Z; } // out of sight = out of range
            if (tick % Rounds == 0)
            {
                _spare.AddRange(_packs); _packs.Clear(); _total = 0;
                for (int air = 0; air < 2; air++)
                {
                    int from = _total;
                    for (int e = 0; e < N; e++)
                    {
                        if (Hidden[e] ? tick - _hidAt[e] > 90 : false) continue; // whoever hides is in the packs for a moment longer, as gone, where they were last seen
                        if (Pos[e].Y < -1000f || Flies[e] != (air == 1)) continue;
                        _key[_total] = Spread((uint)Math.Clamp((_seen[e].X + _half) / 2f, 0f, 4095f)) | Spread((uint)Math.Clamp((_seen[e].Z + _half) / 2f, 0f, 4095f)) << 1; _order[_total++] = e;
                    }
                    Array.Sort(_key, _order, from, _total - from); Cut(from, _total, 24, air == 1);
                }
                Array.Clear(_phaseCount); foreach (var p in _packs) { int ph = (int)(p.Hash % Rounds); if (_phaseCount[ph] == _byPhase[ph].Length) Array.Resize(ref _byPhase[ph], _byPhase[ph].Length * 2); _byPhase[ph][_phaseCount[ph]++] = p; }
            }
            par(_phaseCount[tick % Rounds], _fill ??= Fill);
            if (tick % Rounds == 0) PackBytes = 0; for (int i = 0; i < _phaseCount[tick % Rounds]; i++) PackBytes += _byPhase[tick % Rounds][i].Len;
        }
        Action<int> _fill;

        /// <summary>Halve the area until a piece holds at most 56 and spans at most 128 m. A piece's name depends on its place only.</summary>
        void Cut(int lo, int hi, int bits, bool air)
        {
            if (lo >= hi) return;
            if (hi - lo <= PackMost && bits <= 12 || bits == 0)
            {
                for (int a = lo; a < hi; a += PackMost)
                {
                    Pack p; if (_spare.Count > 0) { p = _spare[^1]; _spare.RemoveAt(_spare.Count - 1); } else p = new Pack();
                    p.First = a; p.Count = Math.Min(PackMost, hi - a); p.Air = air; uint h = ((_key[lo] >> bits) << 5 | (uint)bits) * 2654435761u; h ^= h >> 15; p.Hash = (h * 2246822519u >> 8) + (uint)(a - lo) / PackMost + (air ? 3u : 0u); p.Len = 0; _packs.Add(p);
                }
                return;
            }
            uint bit = 1u << (bits - 1); int m = lo, z = hi; while (m < z) { int c = (m + z) / 2; if ((_key[c] & bit) != 0) z = c; else m = c + 1; }
            Cut(lo, m, bits - 1, air); Cut(m, hi, bits - 1, air);
        }

        static int BitsFor(int v) => 32 - BitOperations.LeadingZeroCount((uint)v);
        [ThreadStatic] static int[] t_ids;
        void Fill(int index)
        {
            var p = _byPhase[_tick % Rounds][index]; var ids = t_ids ??= new int[PackMost]; int n = p.Count; Array.Copy(_order, p.First, ids, 0, n); Array.Sort(ids, 0, n);
            Vector3 lo = Vector3.One * 1e9f, hi = Vector3.One * -1e9f; float fast = 0f; int gap = 0;
            for (int i = 0; i < n; i++) { var q = _seen[ids[i]]; lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); var v = _vel[ids[i]]; fast = Math.Max(fast, Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)))); if (i > 0) gap = Math.Max(gap, ids[i] - ids[i - 1]); }
            p.X = (lo.X + hi.X) / 2; p.Y = (lo.Y + hi.Y) / 2; p.Z = (lo.Z + hi.Z) / 2; p.R = (hi - lo).Length() / 2;
            int ox = (int)MathF.Floor(lo.X * 10f), oy = (int)MathF.Floor(lo.Y * 10f), oz = (int)MathF.Floor(lo.Z * 10f);
            int bx = BitsFor((int)(hi.X * 10f) - ox + 1), by = BitsFor((int)(hi.Y * 10f) - oy + 1), bz = BitsFor((int)(hi.Z * 10f) - oz + 1), bg = BitsFor(gap); int scale = Math.Clamp((int)MathF.Ceiling(fast / 15f * 4f), 1, 31); float per = scale / 4f;
            var w = new BitWriter(p.B); w.U((uint)n, 6); w.U((uint)(ox + 65536), 17); w.U((uint)(oy + 4096), 14); w.U((uint)(oz + 65536), 17); w.U((uint)bx, 4); w.U((uint)by, 4); w.U((uint)bz, 4); w.U((uint)bg, 4); w.U((uint)scale, 5); w.U((uint)ids[0], IdBits);
            for (int i = 0; i < n; i++)
            {
                int e = ids[i]; var q = _seen[e]; var v = Hidden[e] ? default : _vel[e]; var s = Now(e, _tick);
                if (i > 0) w.U((uint)(e - ids[i - 1]), bg);
                w.U((uint)Math.Max(0, (int)MathF.Round(q.X * 10f) - ox), bx); w.U((uint)Math.Max(0, (int)MathF.Round(q.Y * 10f) - oy), by); w.U((uint)Math.Max(0, (int)MathF.Round(q.Z * 10f) - oz), bz);
                bool moves = v.LengthSquared() > .04f; w.B(moves);
                if (moves) { w.U((uint)((int)MathF.Round(v.X / per) + 16), 5); w.U((uint)((int)MathF.Round(v.Y / per) + 16), 5); w.U((uint)((int)MathF.Round(v.Z / per) + 16), 5); }
                w.U((uint)(s[Pub.Yaw] >> 4) & 31, 5); w.B(Hidden[e] || (s[Pub.Flags] & (e < Np ? 32 : 512)) != 0); w.B((s[Pub.Flags] & 1) != 0);
            }
            p.Len = w.Finish();
            // What they did: nearby one by one (who, what, when), far away only the three commonest things and how many did them
            var acts = new BitWriter(p.Acts); Span<ushort> what = stackalloc ushort[PackMost], many = stackalloc ushort[PackMost]; int kinds = 0;
            for (int i = 0; i < n; i++)
            {
                int e = ids[i], ago = _tick - ActTick[e]; bool did = !Hidden[e] && ActTick[e] != 0 && ago < ActWindow; acts.B(did); if (!did) continue; acts.U((uint)ActId[e], 8); acts.U((uint)(ago / 4), 4);
                if (ago >= 30) continue; int k = 0; while (k < kinds && what[k] != ActId[e]) k++; if (k == kinds) { what[k] = (ushort)ActId[e]; many[kinds++] = 0; } many[k]++;
            }
            p.ActsLen = acts.Finish(); var gist = new BitWriter(p.Gist); int tell = Math.Min(3, kinds); gist.U((uint)tell, 2);
            for (int i = 0; i < tell; i++) { int b = i; for (int k = i; k < kinds; k++) if (many[k] > many[b]) b = k; (what[i], what[b]) = (what[b], what[i]); (many[i], many[b]) = (many[b], many[i]); gist.U(what[i], 8); gist.U((uint)Math.Min(63, (int)many[i]), 6); }
            p.GistLen = gist.Finish();
        }
        static void Put(ref BitWriter w, Pack p, bool near) { w.B(near); w.Bytes(p.B, p.Len); if (near) w.Bytes(p.Acts, p.ActsLen); else w.Bytes(p.Gist, p.GistLen); }

        // ------------------------------------------------------------ confirmations
        public void Ack(BigPlayer c, int newest, uint mask)
        {
            for (ulong heard = 1 | (ulong)mask << 1; heard != 0; heard &= heard - 1)
            {
                int t = newest - BitOperations.TrailingZeroCount(heard); if (t <= 0) break; if ((c.Open >> (t & 63) & 1) == 0) continue; var s = c.Ring[t & 63]; if (s.Tick != t) continue;
                s.Done = true; c.Open &= ~(1UL << (t & 63));
                for (int i = 0; i < s.N; i++) { int q = s.Slots[i]; if (c.Who[q] == s.Ids[i] && c.Used[q] && t > c.Base[q] && t >= c.Since[q]) { if (c.Base[q] == 0) c.LookKnown[s.Ids[i]] = 2; c.Base[q] = t; } }
                for (int i = 0; i < s.R; i++) { int q = c.SlotOf[s.Gone[i]]; if (q != 255 && c.Due[q] < 0f) { c.Used[q] = false; c.SlotOf[s.Gone[i]] = 255; c.Due[q] = 0f; c.Base[q] = int.MaxValue; if (q < 64) c.Leave0 &= ~(1UL << q); else c.Leave1 &= ~(1UL << (q - 64)); } }
                for (int i = 0; i < s.W; i++) if (t > c.OwnedBase[s.Words[i]]) c.OwnedBase[s.Words[i]] = t;
                for (int i = 0; i < s.L; i++) c.LookKnown[s.Looks[i]] = 2;
            }
            if (newest > c.Acked) c.Acked = newest;
        }

        // ------------------------------------------------------------ who is worth hearing about one by one
        [ThreadStatic] static float[] t_key, t_near1, t_sel; [ThreadStatic] static int[] t_who; [ThreadStatic] static bool[] t_keep;
        void Choose(BigPlayer c)
        {
            const int close = BigPlayer.Close; var key = t_key ??= new float[N + 16]; var some = t_near1 ??= new float[N + 16]; var who = t_who ??= new int[N + 16]; var keep = t_keep ??= new bool[BigPlayer.Slots]; int ci = c.Id;
            Vector3 me = c.S.Pos; float yaw = c.S.M.ViewYaw * Maths.ToRadians, pitch = c.S.M.ViewPitch * Maths.ToRadians, cp = MathF.Cos(pitch); var eye = new Fast.Eye { X = me.X, Y = me.Y, Z = me.Z, Fx = MathF.Sin(yaw) * cp, Fy = -MathF.Sin(pitch), Fz = MathF.Cos(yaw) * cp, ByLook = ByLook };
            int inRange = Fast.Keys(_px, _py, _pz, c.SlotOf, N, in eye, CloseRange, key);
            void Set(int e, float k) { if (!float.IsPositiveInfinity(key[e])) inRange--; if (!float.IsPositiveInfinity(k)) inRange++; key[e] = k; }
            Set(ci, float.PositiveInfinity); for (int e = ci / 5 * 5, end = Math.Min(e + 5, Np); e < end; e++) if (e != ci) Set(e, Pos[e].Y < -1000f ? float.PositiveInfinity : Fast.Key(Pos[e].X, Pos[e].Y, Pos[e].Z, c.SlotOf[e] != 255, in eye, CloseRange) * 0.4f);
            for (int i = 0; i < 8; i++) if (_tick - c.FoeTick[i] < 180 && c.FoeTick[i] != 0 && !float.IsPositiveInfinity(key[c.Foe[i]])) key[c.Foe[i]] = 0f;
            c.AllClose = inRange <= close; int n = Fast.Below(key, N, c.AllClose ? float.MaxValue : c.Cut, some, who); if (!c.AllClose && n < close) n = Fast.Below(key, N, float.MaxValue, some, who);
            if (n > close)
            {
                // The 96th nearest, then everybody nearer in the order of their numbers; most of the crowd never got this far
                var sel = t_sel ??= new float[N + 16]; Array.Copy(some, sel, n); float most = Nth(sel, n, close - 1); int less = 0; for (int i = 0; i < n; i++) if (some[i] < most) less++;
                int level = close - less, m = 0; for (int i = 0; i < n; i++) if (some[i] < most || some[i] == most && level-- > 0) who[m++] = who[i]; n = m; c.Cut = most * 1.2f;
            }
            Array.Clear(keep); int fresh = 0;
            for (int i = 0; i < n; i++) { int q = c.SlotOf[who[i]]; if (q == 255) who[fresh++] = who[i]; else { keep[q] = true; if (c.Due[q] < 0f) { c.Due[q] = 3f; c.Base[q] = 0; c.Since[q] = _tick; } } }
            int free = 0; c.CloseCount = n; c.Leave0 = c.Leave1 = 0;
            for (int q = 0; q < BigPlayer.Slots; q++) if (c.Used[q] && !keep[q]) { c.Due[q] = -1f; if (q < 64) c.Leave0 |= 1UL << q; else c.Leave1 |= 1UL << (q - 64); }
            for (int i = 0; i < fresh; i++)
            {
                while (free < BigPlayer.Slots && c.Used[free]) free++; if (free == BigPlayer.Slots) break;
                c.Used[free] = true; c.Who[free] = who[i]; c.SlotOf[who[i]] = (byte)free; c.Due[free] = 3f; c.Base[free] = 0; c.Since[free] = _tick;
            }
        }

        /// <summary>The value that would stand at place k if these were sorted.</summary>
        static float Nth(float[] a, int n, int k)
        {
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                float p = a[(lo + hi) / 2]; int i = lo, j = hi;
                while (i <= j) { while (a[i] < p) i++; while (a[j] > p) j--; if (i <= j) { (a[i], a[j]) = (a[j], a[i]); i++; j--; } }
                if (k <= j) hi = j; else if (k >= i) lo = i; else break;
            }
            return a[k];
        }

        // ------------------------------------------------------------ one packet
        // Thousands of players confirm the same few ticks, so the same news about somebody goes to many of them. The first one to
        // need it packs it; the others copy the bits. Four numbers each: tick and length, then up to 192 bits.
        readonly ulong* _news; const int NewsBack = 32; public static bool Share = true;
        void News(ref BitWriter w, int e, int known)
        {
            int back = known == 0 || _tick - known > 30 ? 0 : _tick - known; ulong* at = _news + (back * N + e) * 4;
            if (Share) { ulong h = Volatile.Read(ref *at); if (h >> 16 == (ulong)_tick) { int n = (int)(h & 0xFFFF); w.Raw(at[1], Math.Min(n, 64)); if (n > 64) { w.Raw(at[2], Math.Min(n - 64, 64)); if (n > 128) w.Raw(at[3], n - 128); } return; } }
            Write(ref w, e, known, back, at);
        }
        void Write(ref BitWriter w, int e, int known, int back, ulong* at)
        {
            var b = t_news ??= new byte[256]; var x = new BitWriter(b); bool full = back == 0; Span<int> none = stackalloc int[Pub.Words]; none.Clear();
            x.B(true); x.U((uint)e, IdBits); x.U((uint)back, 5); x.B(!full && Prev[e] <= known); Pub.Write(ref x, Now(e, _tick), full ? none : Now(e, known)); int bits = x.Bits; int len = x.Finish(); b.AsSpan(len, 24).Clear(); var words = MemoryMarshal.Cast<byte, ulong>(b.AsSpan());
            for (int i = 0, left = bits; left > 0; i++, left -= 64) w.Raw(words[i], Math.Min(left, 64));
            if (Share && bits <= 192) { at[1] = words[0]; at[2] = words[1]; at[3] = words[2]; Volatile.Write(ref *at, (ulong)_tick << 16 | (uint)bits); } // the head last: whoever sees it sees the rest
        }
        [ThreadStatic] static byte[] t_news;
        [ThreadStatic] static Pack[] t_take; [ThreadStatic] static bool[] t_near; [ThreadStatic] static float[] t_late; [ThreadStatic] static ulong[] t_pick;
        public void Tell(BigPlayer c)
        {
            Prof.Start(); int ci = c.Id; if (c.CloseCount == 0 || (_tick + ci) % 6 == 0 || c.Eager) { c.Eager = false; Choose(c); }
            Prof.Lap(0); var rec = c.Ring[_tick & 63]; if (rec.Tick != 0 && !rec.Done) for (int i = 0; i < rec.L; i++) if (c.LookKnown[rec.Looks[i]] == 1) c.LookKnown[rec.Looks[i]] = 0;
            rec.Tick = _tick; rec.Done = false; c.Open |= 1UL << (_tick & 63); rec.N = rec.R = rec.W = rec.L = 0;
            var w = new BitWriter(c.Buf); w.U(2, 8); w.U((uint)ci, 16); w.U((uint)_tick, 32);
            w.U((uint)(sbyte)Math.Clamp((int)MathF.Floor(c.Margin * 8f), -127, 127) & 255, 8); c.Margin = 15.8f; w.B(c.MissedNow); c.MissedNow = false;
            if (c.LastExternal == _tick) { c.CorrectTick = _tick; c.Correct = c.S; }
            w.B(c.CorrectTick != 0);
            if (c.CorrectTick != 0) { w.U((uint)(_tick - c.CorrectTick), 6); w.B(c.CorrectTick - c.LastExternal < 45); OwnWire.Write(ref w, in c.Correct); c.CorrectTick = 0; }
            rec.W = Fast.Newer(c.OwnedChanged, c.OwnedBase, GamePlayer.OwnedWords, rec.Words, 12);
            w.U((uint)rec.W, 4); for (int i = 0; i < rec.W; i++) { w.U(rec.Words[i], 7); ulong v = c.Owned[rec.Words[i]]; bool small = v < 65536; w.B(small); if (small) w.U((uint)v, 16); else w.L(v); }

            Prof.Lap(1); // Shared packs whose turn it is
            Vector3 me = c.S.Pos; int ph = _tick % Rounds, round = _tick / Rounds; var take = t_take ??= new Pack[32]; var near = t_near ??= new bool[32]; var late = t_late ??= new float[32]; float lookX = MathF.Sin(c.S.M.ViewYaw * Maths.ToRadians), lookZ = MathF.Cos(c.S.M.ViewYaw * Maths.ToRadians); int taken = 0, reserve = 0; float want = 0f; var list = _byPhase[ph];
            for (int i = 0, m = _phaseCount[ph]; i < m; i++)
            {
                var p = list[i]; float dx = p.X - me.X, dy = p.Y - me.Y, dz = p.Z - me.Z, d2 = dx * dx + dy * dy + dz * dz, far = (p.Air ? AirRange : GroundRange) + p.R; if (d2 > far * far) continue;
                float d = MathF.Sqrt(d2); if (c.AllClose && d + p.R < CloseRange - 5f) continue;
                int every = p.Air ? d < 110f ? 2 : d < 400f ? 3 : 10 : d < 40f ? 2 : d < 110f ? 4 : 8;
                bool by = d < CloseRange + p.R; int size = p.Size(by);
                if (!ByLook)
                {
                    want += (float)size / every; int k = Math.Max(1, (int)(every * c.Slower + .5f));
                    if ((round + (int)(p.Hash >> 4 & 0xFFFF) + ci) % k == 0 && taken < take.Length) { near[taken] = by; late[taken] = 0f; take[taken++] = p; } continue;
                }
                float flat = MathF.Sqrt(dx * dx + dz * dz); bool inView = flat < p.R + 8f || dx * lookX + dz * lookZ > flat * 0.6f - p.R; every = d < 40f ? 1 : d < 110f ? 2 : d < 400f ? 4 : 6; if (!inView) every = Math.Min(every * 3, 9);
                want += (float)size / every; ref int sent = ref c.PackAt[p.Hash & 1023]; float over = (_tick - sent) / (Rounds * every * c.Slower); if (over < 0.92f) continue;
                int put = taken < take.Length ? taken++ : take.Length - 1; if (put == take.Length - 1 && taken == take.Length && take[put] != null && late[put] >= over) continue; while (put > 0 && late[put - 1] < over) { late[put] = late[put - 1]; take[put] = take[put - 1]; near[put] = near[put - 1]; put--; } late[put] = over; take[put] = p; near[put] = by;
            }
            Prof.Lap(2); // want = bytes this tick at the wished rate; slower for all alike when that is too much
            float room = Payload * (c.AllClose ? 0.7f : SharedShare); c.Want += (want - c.Want) * 0.08f; c.Wide = MayWiden && c.Want > room * (c.Wide ? 0.9f : 1.05f); if (c.Wide) { room = Payload - 10f; c.WideTicks++; }
            c.Slower = Math.Max(c.Wide ? 1f : 0.34f, c.Slower + (want / room - c.Slower) * 0.08f);
            c.MoreLen = 0;
            if (c.Wide)
            {
                var x = new BitWriter(c.More); x.U(3, 8); x.U((uint)ci, 16); x.U((uint)_tick, 32); int fit = 0, size = 8; for (int i = 0; i < taken; i++) if (size + take[i].Size(near[i]) <= Payload) { size += take[i].Size(near[i]); (take[fit], take[i]) = (take[i], take[fit]); (near[fit], near[i]) = (near[i], near[fit]); fit++; }
                x.U((uint)fit, 5); for (int i = 0; i < fit; i++) { Put(ref x, take[i], near[i]); c.PackAt[take[i].Hash & 1023] = _tick; } c.MoreLen = x.Finish(); c.Bytes += c.MoreLen + 28; c.SharedBytes += c.MoreLen; taken -= fit; Array.Copy(take, fit, take, 0, taken); Array.Copy(near, fit, near, 0, taken);
            }
            int limit = Payload - w.Bits / 8 - 60, kept = 0; for (int i = 0; i < taken; i++) if (reserve + take[i].Size(near[i]) <= Math.Min(limit, Payload * (c.Wide ? SharedShare : 0.8f))) { reserve += take[i].Size(near[i]); near[kept] = near[i]; take[kept++] = take[i]; }
            taken = kept;

            Prof.Lap(3); // Who left the circle
            var pick = t_pick ??= new ulong[BigPlayer.Slots]; float yaw = c.S.M.ViewYaw * Maths.ToRadians; var eye = new Fast.Eye { X = me.X, Y = me.Y, Z = me.Z, Gx = MathF.Sin(yaw), Gz = MathF.Cos(yaw), ByLook = ByLook };
            ulong s0 = c.Leave0, s1 = c.Leave1; void Special(int e) { int q = c.SlotOf[e]; if (q == 255) return; if (q < 64) s0 |= 1UL << q; else s1 |= 1UL << (q - 64); }
            for (int e = ci / 5 * 5, end = Math.Min(e + 5, Np); e < end; e++) Special(e); for (int i = 0; i < 8; i++) if (c.FoeTick[i] != 0 && _tick - c.FoeTick[i] < 180) Special(c.Foe[i]); for (int i = 0; i < _hiddenCount; i++) Special(_hiddenNow[i]);
            int nPick = Fast.Rates(c, _px, _py, _pz, Changed, in eye, Near, s0, s1, pick);
            for (int half = 0; half < 2; half++) for (ulong left = half == 0 ? s0 : s1; left != 0; left &= left - 1)
            {
                int q = half * 64 + BitOperations.TrailingZeroCount(left), e = c.Who[q]; if (!c.Used[q]) continue; bool party = SameParty(ci, e); if (c.Due[q] >= 0f && Hidden[e] && !party) { c.Due[q] = -1f; if (half == 0) c.Leave0 |= left & (0 - left); else c.Leave1 |= left & (0 - left); }
                if (c.Due[q] < 0f) { if (rec.R < 31) rec.Gone[rec.R++] = (ushort)e; continue; }
                if (Changed[e] <= c.Base[q]) { c.Due[q] = 0f; continue; }
                c.Due[q] += Fast.Rate(Pos[e].X - me.X, Pos[e].Y - me.Y, Pos[e].Z - me.Z, in eye, Near, c.Fighting(e, _tick), party); if (c.Due[q] >= 0.999f) pick[nPick++] = Fast.Order(c.Due[q], q);
            }
            Prof.Lap(4); w.U((uint)rec.R, 5); for (int i = 0; i < rec.R; i++) { w.U(rec.Gone[i], IdBits); w.B(Hidden[rec.Gone[i]]); } // one bit: gone from sight, or only gone from the circle
            // How somebody looks who is only known from shared packs: once, a few per packet
            for (int i = 0; i < taken && rec.L < 3; i++) { var p = take[i]; for (int k = 0; k < p.Count && rec.L < 3; k++) { int e = _order[p.First + k]; if (e < Np && e != ci && c.LookKnown[e] == 0) { c.LookKnown[e] = 1; rec.Looks[rec.L++] = (ushort)e; } } }
            w.U((uint)rec.L, 2); for (int i = 0; i < rec.L; i++) { var s = Now(rec.Looks[i], _tick); w.U(rec.Looks[i], IdBits); for (int g = 0; g < 4; g++) w.U((uint)s[Pub.G0 + g], 24); }
            Prof.Lap(5); Fast.Sort(pick, nPick); int stop = (Payload - reserve - 46) * 8;
            Prof.Lap(6); for (int i = 0; i < nPick && rec.N < rec.Ids.Length && w.Bits < stop; i++)
            {
                int q = (int)(uint)pick[i], e = c.Who[q]; if (i + 5 < nPick) { int p = (int)(uint)pick[i + 5], b = c.Base[p]; b = b == 0 || _tick - b > 30 ? 0 : _tick - b; if (Sse.IsSupported) Sse.Prefetch0(_news + (b * N + c.Who[p]) * 4); } News(ref w, e, c.Base[q]); rec.Slots[rec.N] = (byte)q; rec.Ids[rec.N++] = (ushort)e; c.Due[q] = Math.Max(0f, Math.Min(c.Due[q] - 1f, 0.9f));
            }
            Prof.Lap(7); w.B(false); w.U((uint)taken, 5); for (int i = 0; i < taken; i++) { Put(ref w, take[i], near[i]); c.PackAt[take[i].Hash & 1023] = _tick; }
            c.Len = w.Finish(); c.Bytes += c.Len + 28; c.Singles += rec.N; c.SharedBytes += reserve; Prof.Lap(8);
        }
    }
}
