using Sapien.Online;
using System;
using System.Numerics;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Sapien.Net;


namespace NetLab
{
    /// <summary>
    /// What players are connected to. It takes their inputs, passes them to whichever cell owns them, hears from every cell what
    /// changed and tells the players, so a player never notices which cell runs them. Because it holds the last state of
    /// everybody, a cell that dies loses nothing: the other cell gets its characters from here.
    /// </summary>
    sealed class MeshFront : IDisposable
    {
        public readonly BigPlayer[] C; public readonly Mob[] M; public readonly Baggage[] X; public readonly Teller T; public readonly Vector3[] Pos; public readonly bool[] Hidden, Alive; readonly bool[] _flies; readonly int _np, _n; public int Tick;
        /// <summary>Who sent the newest state of a character, when, and to whom it was let go.</summary>
        public readonly int[] By, AsOf, To; public readonly bool[] Dead = new bool[2]; public readonly int[] Heard = new int[2]; readonly List<Shot>[] _arrows = { new(), new() };
        public readonly List<(int tick, byte what, ulong token, int who)> Books = new(); public readonly List<(int tick, int e, int to)> Crossings = new(); public bool Books_ = true; public long FrameBytes;
        readonly Socket _out = Net.Socket(0), _hole = Net.Socket(0); readonly SocketAddress _sink;

        public MeshFront(BigScene scene, NetLabGame like, int tick)
        {
            _np = scene.Players; _n = _np + scene.Creatures; Tick = tick; C = new BigPlayer[_np]; M = new Mob[scene.Creatures]; X = new Baggage[_n]; Pos = new Vector3[_n]; Hidden = new bool[_n]; Alive = new bool[_n]; _flies = new bool[_n]; By = new int[_n]; AsOf = new int[_n]; To = new int[_n];
            for (int i = 0; i < _np; i++) { var c = C[i] = new BigPlayer { Id = i, Hp = like.P[i].Hp }; c.Init(_n); c.Flies = _flies[i] = scene.Flies(i); c.S = like.P[i].S; for (int w = 0; w < GamePlayer.OwnedWords; w++) c.SetOwned(w, like.P[i].Owned[w], tick - 1); for (int k = 0; k < 4; k++) c.GearLook[k] = like.P[i].GearLook[k]; }
            for (int i = 0; i < M.Length; i++) M[i] = new Mob { Id = _np + i, K = like.M[i].K, Level = like.M[i].Level, Home = like.M[i].Home, Pos = like.M[i].Pos, Hp = like.M[i].Hp };
            for (int i = 0; i < _n; i++) { X[i] = new Baggage(); To[i] = -1; }
            T = new Teller(_np, _n, scene.Half + 20f, Pos, Hidden, _flies); _hole.ReceiveBufferSize = 4096; _sink = _hole.LocalEndPoint.Serialize(); Heard[0] = Heard[1] = tick - 1;
        }

        /// <summary>A player's packet. Gives every input not seen before to <paramref name="pass"/>.</summary>
        public void Read(byte[] b, int n, float early, Action<BigPlayer, int, PlayerInput, int> pass)
        {
            var r = new BitReader(b, 0, n); if (r.U(8) != 1) return; int id = (int)r.U(16); if (id >= _np) return; var c = C[id]; c.UpBytes += n + 28;
            int newest = (int)r.U(32), acked = (int)r.U(32); uint mask = r.U(32), hash = r.U(16); bool sure = r.B(); int aim = r.B() ? (int)r.U(Teller.IdBits) : -1;
            T.Ack(c, acked, mask); if (aim >= 0 && aim < _n && aim != id && newest > c.NewestInput && !Hidden[aim]) c.Against(aim, Tick); if (newest > c.NewestInput) { c.NewestInput = newest; c.Margin = Math.Min(c.Margin, newest - Tick + early); }
            var prev = default(PlayerInput); var eye = default(Mm);
            for (int k = 0; k < 4; k++)
            {
                int t = newest - k; var i = InputWire.Read(ref r, in prev, t, ref eye); prev = i; if (r.Bad) break; if (t < Tick || t >= Tick + 60 || c.InTick[t & 63] == t) continue;
                c.In[t & 63] = i; c.InTick[t & 63] = t; c.InHash[t & 63] = k == 0 && sure ? (int)hash : -1; pass(c, t, i, c.InHash[t & 63]);
            }
        }

        /// <summary>One cell's tick. From this moment that tick is safe.</summary>
        public void Hear(int cell, Parcel p)
        {
            if (Dead[cell]) return; p.R = 0; FrameBytes += p.W; int t = p.Get<int>(); Heard[cell] = t;
            for (int n = p.Get<int>(); n > 0; n--)
            {
                int e = p.Get<ushort>(); if (By[e] != cell && AsOf[e] >= t) throw new Exception($"{e} told by two cells for tick {t}"); if (By[e] != cell) { if (AsOf[e] != 0) Crossings.Add((t, e, cell)); By[e] = cell; } AsOf[e] = t; To[e] = -1;
                if (e < _np) { var c = C[e]; Luggage.Load(p, c, X[e], Tick); c.MissedNow |= p.Get<bool>(); int fix = p.Get<int>(); if (fix != 0) { c.CorrectTick = fix; c.Correct = p.Get<Own>(); } }
                else Luggage.Load(p, M[e - _np], X[e]);
            }
            for (int n = p.Get<int>(); n > 0; n--) To[p.Get<ushort>()] = 1 - cell;
            _arrows[cell].Clear(); for (int n = p.Get<int>(); n > 0; n--) _arrows[cell].Add(p.Get<Shot>());
            for (int n = p.Get<int>(); n > 0; n--) { byte what = p.Get<byte>(); ulong token = p.Get<ulong>(); Books.Add((t, what, token, p.Get<int>())); }
        }

        /// <summary>Everything the dead cell had, or was about to be given, for the living one.</summary>
        public Parcel Will(int dead)
        {
            Dead[dead] = true; var p = new Parcel(); int hole = p.Hole(), n = 0;
            for (int e = 0; e < _n; e++)
            {
                if (By[e] != dead && To[e] != dead) continue; n++; p.Put((ushort)e); p.Put(AsOf[e]); if (e < _np) Luggage.Save(p, C[e], X[e], true, Tick); else Luggage.Save(p, M[e - _np], X[e], true, Tick); p.Put(Alive[e]);
                int h2 = p.Hole(), k = 0; for (int t = Math.Max(1001, Tick - 20); t < Tick; t++) { var s = T.Now(e, t); p.Put(t); p.Put(new Vector3(Pub.F(s[0]), Pub.F(s[1]), Pub.F(s[2]))); k++; } p.Fill(h2, k);
                if (e < _np) { var c = C[e]; p.Put(c.Acked); h2 = p.Hole(); k = 0; for (int t = AsOf[e] + 1; t < Tick + 60; t++) if (c.InTick[t & 63] == t) { p.Put(t); p.Put(c.InHash[t & 63]); p.Put(c.In[t & 63]); k++; } p.Fill(h2, k); }
            }
            p.Fill(hole, n); p.Put(_arrows[dead].Count); foreach (var s in _arrows[dead]) p.Put(s); return p;
        }

        /// <summary>Everything heard is told to the players this front serves.</summary>
        public void Tell(int which, int fronts)
        {
            for (int e = 0; e < _n; e++)
            {
                if (e < _np) { var c = C[e]; Pos[e] = c.S.Pos; Hidden[e] = c.S.A.IsStealthed(Tick); Alive[e] = !c.Dead; Look.Of(c, Tick, T.Now(e, Tick)); } else { var m = M[e - _np]; Pos[e] = m.Pos; Alive[e] = m.Brain.State != Sapien.Mobs.MobState.Dead; Look.Of(m, T.Now(e, Tick)); }
                T.Note(e, Tick);
            }
            T.Sort(Tick, (n, w) => { for (int i = 0; i < n; i++) w(i); });
            for (int i = which; i < _np; i += fronts) { var c = C[i]; T.Tell(c); try { _out.SendTo(c.Buf.AsSpan(0, c.Len), SocketFlags.None, _sink); } catch (SocketException) { } }
            Tick++;
        }
        public void Dispose() { _out.Dispose(); _hole.Dispose(); }
    }
}
