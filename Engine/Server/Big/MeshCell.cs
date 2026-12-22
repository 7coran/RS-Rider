using System;
using System.Numerics;
using System.Collections.Generic;
using Sapien;
using Sapien.Abilities;
using Sapien.Loot;
using Sapien.Net;


namespace NetLab
{
    /// <summary>
    /// One machine that runs part of the world. It owns the characters on its side of the border, knows copies of those just
    /// beyond it, and never talks to players: a <see cref="MeshFront"/> does. Hits on somebody else's character are decided
    /// here, on the shooter's side, from the same past positions the shooter's screen was sent, and then told to the owner.
    /// </summary>
    sealed class MeshCell
    {
        public readonly int Id; public readonly NetLabGame G; public readonly BigPlayer[] C; public readonly Baggage[] X; readonly int _np, _n; public int Tick; readonly float _strip;
        /// <summary>To the other cell: at once (copies, hits), and what must wait until our tick is safe (characters, things of worth).</summary>
        public Parcel Now = new(); public readonly List<Parcel> Held = new(); public Parcel Frame = new(); public bool PeerDead;
        readonly int[] _since, _left, _copyTick; readonly bool[] _copy; readonly List<int> _mine = new(); readonly Func<int, float> _border; readonly Parcel _hits = new(); readonly List<(byte what, ulong token, int who)> _book = new(); public bool Trade = true;
        public long LinkBytes, Crossed, Lost, Forwarded; public int Copies, WorstRecord, OnWall, InAir, Dashing, ArrowsAlong;
        const float Past = 2f; const int Stay = 15;
        // messages
        const byte Copied = 1, Hit = 2, Record = 3, Give = 4, Got = 5;
        // the books
        public const byte Landed = 0, Expired = 1, Taken = 2, Sent = 3, Received = 4, Nothing = 5, Minted = 6;

        public MeshCell(int id, BigScene scene, INetLabNav nav, int tick, float strip, Func<int, float> border)
        {
            Id = id; Tick = tick; _strip = strip; _border = border; _np = scene.Players; _n = _np + scene.Creatures;
            G = new NetLabGame(new NetLabScene { Name = scene.Name, Players = _np, Creatures = scene.Creatures, Places = 1, Roam = scene.Roam }, BigMap.TileBoxes, nav, tick, () => new BigPlayer(), BigMap.Spot, scene.Place, scene.Half + 60f) { SentScale = Pub.PosScale, Slack = 17f };
            C = Array.ConvertAll(G.P, p => (BigPlayer)p); X = new Baggage[_n]; for (int i = 0; i < _n; i++) X[i] = new Baggage(); _since = new int[_n]; _left = new int[_n]; _copyTick = new int[_n]; _copy = new bool[_n];
            foreach (var c in C) { c.Flies = scene.Flies(c.Id); if (c.Flies) c.S.Pos.Y = 20f + c.Id % 40; }
            for (int e = 0; e < _n; e++) { var at = e < _np ? C[e].S.Pos : G.M[e - _np].Pos; if (!(G.Mine[e] = Side(at.X, tick) == id)) G.Absent(e); }
            G.FarHurt = (v, by, amount, slow, push) => { _hits.Put(Hit); _hits.Put(v); _hits.Put(by); _hits.Put(amount); _hits.Put(slow); _hits.Put(push); };
            G.FarKill = (m, helper) => Queue(m.Id, new Grant { Token = NetLabGame.PileId(m, helper), To = helper, Level = m.Level, Kind = m.K, At = m.Pos });
            G.Book = (c, pile, what) => { if (what == 2) X[c.Id].Tokens.Add(pile.Id); X[c.Id].Touched = Tick; _book.Add(((byte)what, pile.Id, c.Id)); };
        }
        int Side(float x, int tick) => x < _border(tick) ? 0 : 1;
        void Queue(int from, Grant g) { var x = X[from]; g.Number = (ulong)(from + 1) << 32 | ++x.Count; x.Out.Add(g); x.Touched = Tick; _book.Add((g.Gift ? Sent : Minted, g.Token, g.To)); }

        // ------------------------------------------------------------ one tick
        public void Input(int id, int tick, in PlayerInput i, int hash, int acked) { var c = C[id]; if (acked > c.Acked) c.Acked = acked; if (tick < Tick || c.InTick[tick & 63] == tick) return; c.In[tick & 63] = i; c.InTick[tick & 63] = tick; c.InHash[tick & 63] = hash; }

        void Pilot(BigPlayer c, int tick, bool check)
        {
            int k = tick & 63; if (c.InTick[k] == tick) c.Input = c.In[k];
            else { c.Input.Jump = c.Input.Dash = c.Input.Fire = c.Input.Interact = default; c.Input.EditIndex = 0; c.Input.InterpolationTick = 0; c.MissedNow = true; c.Missed++; }
            G.Step(c); if (check && c.InTick[k] == tick && c.InHash[k] >= 0 && OwnWire.Hash(in c.S) != (uint)c.InHash[k]) { c.CorrectTick = tick; c.Correct = c.S; c.Corrections++; }
        }

        public void Step()
        {
            G.Tick = Tick; _mine.Clear(); for (int e = 0; e < _n; e++) if (G.Mine[e]) _mine.Add(e);
            foreach (int e in _mine) if (e < _np) Pilot(C[e], Tick, true); G.Settle(); G.Creatures(); G.Fight(); G.Loot();
            if (Trade) foreach (int e in _mine) if (e < _np && (Tick + e * 13) % 90 == 0) GiveAway(e);
            Now = new Parcel(); if (_hits.W > 0) { Append(Now, _hits); _hits.Clear(); }
            foreach (int e in _mine) if (X[e].Out.Count > 0) Deliver(e);
            // Copies for the neighbour, then goodbye to whoever has crossed
            float line = _border(Tick), next = _border(Tick + 1); Now.Put(Copied); Now.Put(Tick); int hole = Now.Hole(), n = 0;
            foreach (int e in _mine)
            {
                if (PeerDead) break; var at = e < _np ? C[e].S.Pos : G.M[e - _np].Pos; float into = Id == 0 ? at.X - line : line - at.X; if (into < -_strip) continue;
                Now.Put((ushort)e); Now.Put(at); Now.Put((short)((e < _np ? C[e].S.M.ViewYaw : Maths.Repeat(G.M[e - _np].Yaw, 360f)) * 60f)); Now.Put((byte)((G.Alive[e] ? 1 : 0) | (G.Hidden[e] ? 2 : 0))); n++;
            }
            Now.Fill(hole, n); Copies = n;
            Frame = new Parcel(); Frame.Put(Tick); Frame.Put(_mine.Count); foreach (int e in _mine) { Frame.Put((ushort)e); if (e < _np) { var c = C[e]; Luggage.Save(Frame, c, X[e], false, Tick); Frame.Put(c.MissedNow); c.MissedNow = false; Frame.Put(c.CorrectTick); if (c.CorrectTick != 0) Frame.Put(c.Correct); c.CorrectTick = 0; } else Luggage.Save(Frame, G.M[e - _np], X[e], false, Tick); }
            hole = Frame.Hole(); n = 0;
            if (!PeerDead) foreach (int e in _mine)
            {
                var at = e < _np ? C[e].S.Pos : G.M[e - _np].Pos; float into = Id == 0 ? at.X - next : next - at.X; if (into < Past || Tick - _since[e] < Stay) continue;
                Frame.Put((ushort)e); n++; Release(e);
            }
            Frame.Fill(hole, n); Frame.Put(G.Arrows.Count); foreach (var s in G.Arrows) Frame.Put(s); Frame.Put(_book.Count); foreach (var b in _book) { Frame.Put(b.what); Frame.Put(b.token); Frame.Put(b.who); } _book.Clear();
            LinkBytes += Now.W; Tick++; G.Tick = Tick;
        }
        static void Append(Parcel to, Parcel from) { for (int i = 0; i < from.W; i++) to.Put(from.B[i]); }
        Parcel Hold(int commit) { var p = new Parcel { Commit = commit }; Held.Add(p); return p; }

        void Release(int e)
        {
            var p = Hold(Tick); p.Put(Record); p.Put((ushort)e); p.Put(Tick); if (e < _np) Luggage.Save(p, C[e], X[e], true, Tick); else Luggage.Save(p, G.M[e - _np], X[e], true, Tick);
            int hole = p.Hole(), n = 0; for (int i = G.Arrows.Count - 1; i >= 0; i--) if (G.Arrows[i].Owner == e) { p.Put(G.Arrows[i]); G.Arrows.RemoveAt(i); n++; } p.Fill(hole, n); ArrowsAlong += n;
            if (e < _np && !C[e].Flies) { ref var m = ref C[e].S.M; if (m.OnWall) OnWall++; else if (!m.Grounded) InAir++; if (m.IsDashing(Tick)) Dashing++; }
            hole = p.Hole(); n = 0; if (e < _np) { var c = C[e]; p.Put(c.Acked); for (int k = 0; k < 64; k++) if (c.InTick[k] > Tick) { p.Put(c.InTick[k]); p.Put(c.InHash[k]); p.Put(c.In[k]); n++; } } p.Fill(hole, n);
            G.Mine[e] = false; _left[e] = Tick; Crossed++; WorstRecord = Math.Max(WorstRecord, p.W); LinkBytes += p.W;
        }

        /// <summary>A character is ours from the next tick on. If it comes late, its own ticks are made up from its inputs.</summary>
        void Welcome(int e, int asOf)
        {
            G.Mine[e] = true; _copy[e] = false; _since[e] = Tick; if (e >= _np) return; var c = C[e]; for (int t = asOf + 1; t < Tick; t++) { G.Tick = t; Pilot(c, t, false); } G.Tick = Tick; G.Settle();
        }

        // ------------------------------------------------------------ things of worth
        void GiveAway(int e)
        {
            var x = X[e]; var c = C[e]; if (c.Dead || x.Tokens.Count == 0) return; int mate = e / 5 * 5 + (e + 1) % 5; if (mate >= _np) return; int slot = 0; while (slot < GamePlayer.BagSize && c.Owned[slot] == 0) slot++;
            ulong item = slot < GamePlayer.BagSize ? c.Owned[slot] : 0; if (item != 0) c.SetOwned(slot, 0, Tick); ulong token = x.Tokens[^1]; x.Tokens.RemoveAt(x.Tokens.Count - 1); Queue(e, new Grant { Gift = true, Token = token, Item = item, To = mate });
        }
        void Deliver(int e)
        {
            var x = X[e];
            for (int i = x.Out.Count - 1; i >= 0; i--)
            {
                var g = x.Out[i]; if (g.Sent != 0 && Tick - g.Sent < 30) continue;
                if (G.Mine[g.To]) { Accept(in g); x.Out.RemoveAt(i); x.Touched = Tick; continue; }
                if (PeerDead) continue; g.Sent = Tick; x.Out[i] = g; var p = Hold(Tick); p.Put(Give); p.Put((ushort)e); p.Put(g);
            }
        }
        void Accept(in Grant g)
        {
            var x = X[g.To]; if (x.Knows(g.Number)) return; x.Remember(g.Number); x.Touched = Tick; var c = C[g.To];
            if (!g.Gift) { if (!G.Reward(c, g.Level, g.Kind, g.At, g.Token)) _book.Add((Nothing, g.Token, g.To)); return; }
            x.Tokens.Add(g.Token); _book.Add((Received, g.Token, g.To)); if (g.Item == 0) return; var bag = new OwnedSlots { P = c, First = 0, Count = GamePlayer.BagSize, Tick = Tick }; var item = new Item(g.Item); Inventory.Add(ref bag, ref c.Wallet, 60, in item);
        }

        // ------------------------------------------------------------ from the other cell
        /// <summary>A stand-in for a duplicated or careless handover, to prove that the books notice.</summary>
        public static bool Careless;
        public void Hear(Parcel p)
        {
            if (PeerDead) return; p.R = 0;
            while (p.More)
                switch (p.Get<byte>())
                {
                    case Copied:
                    {
                        int t = p.Get<int>(); for (int n = p.Get<int>(); n > 0; n--) { int e = p.Get<ushort>(); var at = p.Get<Vector3>(); float yaw = p.Get<short>() / 60f; int f = p.Get<byte>(); if (G.Mine[e]) continue; G.Ghost(e, at, yaw, (f & 1) != 0, (f & 2) != 0, t); _copy[e] = true; _copyTick[e] = t; }
                        for (int e = 0; e < _n; e++) if (_copy[e] && !G.Mine[e] && _copyTick[e] < t && _left[e] < t - 1) { _copy[e] = false; G.Absent(e); }
                        break;
                    }
                    case Hit:
                    {
                        int v = p.Get<int>(), by = p.Get<int>(), amount = p.Get<int>(); float slow = p.Get<float>(); var push = p.Get<Vector3>();
                        if (G.Mine[v]) G.Land(v, by, amount, slow, push); else if (Tick - _left[v] < 5) { Forwarded++; G.FarHurt(v, by, amount, slow, push); } else Lost++; // crossed at the very same moment: follow it
                        break;
                    }
                    case Record:
                    {
                        int e = p.Get<ushort>(), t = p.Get<int>(); if (e < _np) Luggage.Load(p, C[e], X[e], Tick); else Luggage.Load(p, G.M[e - _np], X[e]);
                        for (int n = p.Get<int>(); n > 0; n--) G.Arrows.Add(p.Get<Shot>()); int inputs = p.Get<int>(); if (e < _np) { int acked = p.Get<int>(); if (acked > C[e].Acked) C[e].Acked = acked; for (; inputs > 0; inputs--) { int at = p.Get<int>(), hash = p.Get<int>(); Input(e, at, p.Get<PlayerInput>(), hash, 0); } }
                        Welcome(e, t); break;
                    }
                    case Give:
                    {
                        int from = p.Get<ushort>(); var g = p.Get<Grant>(); if (!G.Mine[g.To]) break; if (Careless) { X[g.To].Tokens.Add(g.Token); _book.Add((Received, g.Token, g.To)); X[g.To].Touched = Tick; break; }
                        Accept(in g); var a = Hold(Tick); a.Put(Got); a.Put((ushort)from); a.Put(g.Number); break;
                    }
                    case Got: { int e = p.Get<ushort>(); ulong number = p.Get<ulong>(); if (G.Mine[e] && X[e].Out.RemoveAll(g => g.Number == number) > 0) X[e].Touched = Tick; break; }
                }
        }

        /// <summary>The other cell is gone for good. Take its characters as the front last saw them.</summary>
        public void Adopt(Parcel p)
        {
            PeerDead = true; Held.Clear();
            for (int n = p.Get<int>(); n > 0; n--)
            {
                int e = p.Get<ushort>(), t = p.Get<int>(); bool have = G.Mine[e]; if (have) throw new Exception($"{e} has two owners");
                if (e < _np) Luggage.Load(p, C[e], X[e], Tick); else Luggage.Load(p, G.M[e - _np], X[e]); float yaw = e < _np ? C[e].S.M.ViewYaw : G.M[e - _np].Yaw; var keep = e < _np ? C[e].S : default; var at = e < _np ? default : G.M[e - _np].Pos; int respawn = e < _np ? C[e].RespawnTick : 0; bool alive = p.Get<bool>();
                for (int k = p.Get<int>(); k > 0; k--) { int when = p.Get<int>(); G.Ghost(e, p.Get<Vector3>(), yaw, alive, false, when); }
                if (e < _np) { C[e].S = keep; C[e].RespawnTick = respawn; int acked = p.Get<int>(); if (acked > C[e].Acked) C[e].Acked = acked; for (int k = p.Get<int>(); k > 0; k--) { int when = p.Get<int>(), hash = p.Get<int>(); var i = p.Get<PlayerInput>(); var c = C[e]; if (c.InTick[when & 63] < when) { c.In[when & 63] = i; c.InTick[when & 63] = when; c.InHash[when & 63] = hash; } } } else G.M[e - _np].Pos = at;
                Welcome(e, t);
            }
            for (int n = p.Get<int>(); n > 0; n--) { var s = p.Get<Shot>(); if (G.Mine[s.Owner]) G.Arrows.Add(s); }
            for (int e = 0; e < _n; e++) foreach (var g in X[e].Out.ToArray()) { X[e].Out.Remove(g); var again = g; again.Sent = 0; X[e].Out.Add(again); }
        }
    }
}
