using Sapien.Online;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Sapien.Net;

namespace NetLab
{
    /// <summary>
    /// One world on one machine, no borders inside it: every stage of a tick is split over the threads by how many characters
    /// there are, never by where they stand. What characters do to each other is written down and applied in a fixed order, so
    /// the result does not depend on how many threads ran.
    /// </summary>
    sealed class BigServer : IDisposable
    {
        public readonly NetLabGame G; public readonly Teller T; public readonly BigPlayer[] C; public readonly BigScene Scene; public readonly int Np, N;
        readonly Team _team; readonly Socket[] _in, _outs; readonly SocketAddress _sink; readonly byte[][] _rx; readonly bool[] _flies;
        public int Tick = 1000; public const int Doors = 16;
        public readonly double[] Stage = new double[8]; public static readonly string[] Names = { "receive", "movement", "creatures", "combat", "loot", "publish", "packs", "telling" };
        public int[] Ports => Array.ConvertAll(_in, s => ((IPEndPoint)s.LocalEndPoint).Port); public long Received;

        public BigServer(BigScene scene, Team team, INetLabNav nav, Func<int, bool> flies)
        {
            Scene = scene; _team = team; Np = scene.Players; N = Np + scene.Creatures;
            G = new NetLabGame(new NetLabScene { Name = scene.Name, Players = Np, Creatures = scene.Creatures, Places = 1, Roam = scene.Roam }, BigMap.TileBoxes, nav, Tick, () => new BigPlayer(), BigMap.Spot, scene.Place, scene.Half + 60f)
                { SentScale = Pub.PosScale, Par = (n, w) => team.For(n, w), Slack = 17f, Peace = scene.Peace };
            C = Array.ConvertAll(G.P, p => (BigPlayer)p); _flies = new bool[N];
            foreach (var c in C) { c.Init(N); c.Flies = _flies[c.Id] = flies(c.Id); if (c.Flies) c.S.Pos.Y = 20f + c.Id % 40; }
            T = new Teller(Np, N, scene.Half + 20f, G.Pos, G.Hidden, _flies);
            G.Fights = (a, b) => { if (a < Np && G.Mine[a]) C[a].Against(b, Tick); };
            _in = new Socket[Doors]; for (int i = 0; i < Doors; i++) _in[i] = Net.Socket(0);
            _outs = new Socket[team.Threads]; for (int i = 0; i < _outs.Length; i++) _outs[i] = Net.Socket(0);
            var hole = Net.Socket(0); hole.ReceiveBufferSize = 4096; _sink = hole.LocalEndPoint.Serialize(); _hole = hole; _rx = new byte[Doors][]; for (int i = 0; i < Doors; i++) _rx[i] = new byte[2048];
            _door = Door; _move = i => Pilot(C[i]); _look = Publish; _tell = Tell; _post = new Post[team.Threads]; for (int i = 0; i < _post.Length; i++) _post[i] = new Post(_outs[i], (IPEndPoint)hole.LocalEndPoint);
        }
        readonly Inbox[] _box = new Inbox[Doors]; readonly Socket _hole; readonly Action<int> _door, _move, _look, _tell;

        /// <summary>One of sixteen sockets; a player always comes through the same one, so threads never share a player.</summary>
        void Door(int d)
        {
            var s = _in[d]; var b = _rx[d]; int got = 0;
            if (Post.Works) { var box = _box[d] ??= new Inbox(s); int m; Prof.Start(); while ((m = box.Take()) > 0) { Prof.Lap(10); got += m; for (int i = 0; i < m; i++) { var x = box.Letter(i, out int len); Read(x, len - 4, BitConverter.ToSingle(x, len - 4)); } if (m < Inbox.Most) break; Prof.Start(); } if (got > 0) System.Threading.Interlocked.Add(ref Received, got); return; }
            while (true)
            {
                Prof.Start(); int n; try { n = s.Receive(b, 0, b.Length, SocketFlags.None, out var err); if (err != SocketError.Success) break; } catch (SocketException) { break; }
                Prof.Lap(10); got++; Read(b, n - 4, BitConverter.ToSingle(b, n - 4));
            }
            if (got > 0) System.Threading.Interlocked.Add(ref Received, got);
        }

        void Read(byte[] b, int n, float early)
        {
            var r = new BitReader(b, 0, n); if (r.U(8) != 1) return; int id = (int)r.U(16); if (id >= Np) return; var c = C[id]; c.UpBytes += n + 28;
            int newest = (int)r.U(32), acked = (int)r.U(32); uint mask = r.U(32), hash = r.U(16); bool sure = r.B(); int aim = r.B() ? (int)r.U(Teller.IdBits) : -1;
            Prof.Start(); T.Ack(c, acked, mask); Prof.Lap(11); if (aim >= 0 && aim < N && aim != id && newest > c.NewestInput && !G.Hidden[aim]) c.Against(aim, Tick); if (newest > c.NewestInput) { c.NewestInput = newest; c.Margin = Math.Min(c.Margin, newest - Tick + early); }
            var prev = default(PlayerInput); var eye = default(Mm);
            for (int k = 0; k < 4; k++)
            {
                int t = newest - k; var i = InputWire.Read(ref r, in prev, t, ref eye); prev = i; if (r.Bad) break;
                if (t < Tick || t >= Tick + 60 || c.InTick[t & 63] == t) continue;
                c.In[t & 63] = i; c.InTick[t & 63] = t; c.InHash[t & 63] = k == 0 && sure ? (int)hash : -1;
            }
        }

        void Pilot(BigPlayer c)
        {
            int k = Tick & 63;
            if (c.InTick[k] == Tick) c.Input = c.In[k];
            else { c.Input.Jump = c.Input.Dash = c.Input.Fire = c.Input.Interact = default; c.Input.EditIndex = 0; c.Input.InterpolationTick = 0; c.MissedNow = true; c.Missed++; }
            G.Step(c);
            if (c.InTick[k] == Tick && c.InHash[k] >= 0 && OwnWire.Hash(in c.S) != (uint)c.InHash[k]) { c.CorrectTick = Tick; c.Correct = c.S; c.Corrections++; }
        }

        void Publish(int e) { if (e < Np) Look.Of(C[e], Tick, T.Now(e, Tick)); else Look.Of(G.M[e - Np], T.Now(e, Tick)); T.Note(e, Tick); }
        /// <summary>Sixteen players at a time, then all their packets go to the kernel in one call.</summary>
        void Tell(int group)
        {
            var post = _post[NetLabGame.Worker]; for (int i = group * 16, end = Math.Min(i + 16, Np); i < end; i++) { var c = C[i]; T.Tell(c); if (!Post.Works) { Send(c); continue; } post.Add(c.Buf, c.Len); if (c.MoreLen > 0) post.Add(c.More, c.MoreLen); }
            Prof.Start(); post.Flush(); Prof.Lap(9);
        }
        readonly Post[] _post;
        void Send(BigPlayer c) { Prof.Start(); try { _outs[NetLabGame.Worker].SendTo(c.Buf.AsSpan(0, c.Len), SocketFlags.None, _sink); if (c.MoreLen > 0) _outs[NetLabGame.Worker].SendTo(c.More.AsSpan(0, c.MoreLen), SocketFlags.None, _sink); } catch (SocketException) { } Prof.Lap(9); }

        /// <summary>One tick; returns milliseconds.</summary>
        public double Step()
        {
            long a = Stopwatch.GetTimestamp(), z = a; int s = 0; void Lap() { long n = Stopwatch.GetTimestamp(); Stage[s++] += (n - a) * 1e3 / Stopwatch.Frequency; a = n; }
            _team.For(Doors, _door, 1); Lap();
            G.Tick = Tick; _team.For(Np, _move); G.Settle(); Lap();
            G.Creatures(); Lap(); G.Fight(); Lap(); G.Loot(); Lap();
            _team.For(N, _look, 32); Lap(); T.Sort(Tick, (n, w) => _team.For(n, w, 2)); Lap();
            _team.For((Np + 15) / 16, _tell, 1); Lap();
            return (a - z) * 1e3 / Stopwatch.Frequency;
        }
        public void Dispose() { foreach (var s in _in) s.Dispose(); foreach (var s in _outs) s.Dispose(); _hole.Dispose(); }
    }
}
