using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace NetLab
{
    /// <summary>A bad line between client and server: delay each way, uneven arrival, lost packets.</summary>
    public sealed class Line
    {
        struct Held { public double Due; public byte[] B; public int N, Who; }

        Held[] _q = new Held[256];
        int _n;
        readonly Stack<byte[]> _pool = new Stack<byte[]>();
        readonly Random _r;
        readonly double _delay, _jitter, _loss;

        public Line(int seed, double delayMs, double jitterMs, double lossPercent)
        {
            _r = new Random(seed);
            _delay = delayMs / 1000;
            _jitter = jitterMs / 1000;
            _loss = lossPercent / 100;
        }

        public void Put(byte[] b, int n, int who, double now)
        {
            if (_r.NextDouble() < _loss) return;
            var c = _pool.Count > 0 ? _pool.Pop() : new byte[2048];
            Buffer.BlockCopy(b, 0, c, 0, n);
            if (_n == _q.Length) Array.Resize(ref _q, _n * 2);
            var x = new Held { Due = now + _delay + _r.NextDouble() * _jitter, B = c, N = n, Who = who };
            int i = _n++;
            while (i > 0 && _q[(i - 1) / 2].Due > x.Due) { _q[i] = _q[(i - 1) / 2]; i = (i - 1) / 2; }
            _q[i] = x;
        }

        public bool Take(double now, out byte[] b, out int n, out int who)
        {
            b = null;
            n = who = 0;
            if (_n == 0 || _q[0].Due > now) return false;
            b = _q[0].B;
            n = _q[0].N;
            who = _q[0].Who;
            var x = _q[--_n];
            int i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= _n) break;
                if (c + 1 < _n && _q[c + 1].Due < _q[c].Due) c++;
                if (_q[c].Due >= x.Due) break;
                _q[i] = _q[c];
                i = c;
            }
            _q[i] = x;
            _q[_n] = default;
            return true;
        }

        public void Back(byte[] b) => _pool.Push(b);
    }

    /// <summary>
    /// The same bad line for a program that brings its own networking: clients connect here, every one of them gets
    /// a socket of its own towards the server, and packets are counted, held back and dropped on the way.
    /// </summary>
    public static class Relay
    {
        sealed class End { public EndPoint Client; public Socket Up; public long UpBytes, DownBytes, Biggest; }

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);

        static Socket Open(int port)
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 22, SendBufferSize = 1 << 22, Blocking = false };
            // Windows reports a closed far end on the next receive; a relay must not stop for that.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) s.IOControl(-1744830452, new byte[4], null);
            s.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return s;
        }

        /// <summary>Runs for <paramref name="seconds"/>; bytes are counted after <paramref name="warm"/> (both from the first packet), with 28 bytes of headers per packet. With <paramref name="until"/> it keeps carrying until that says so; with <paramref name="start"/> its clock begins when that says so.</summary>
        public static string Run(int listen, int server, double delay, double jitter, double loss, int seconds, int warm, Func<bool> until = null, Func<bool> start = null)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) timeBeginPeriod(1);
            var down = Open(listen);
            var ends = new List<End>();
            var known = new Dictionary<EndPoint, int>();
            EndPoint to = new IPEndPoint(IPAddress.Loopback, server), from = new IPEndPoint(IPAddress.Any, 0);
            var buf = new byte[2048];
            Line up = new Line(1, delay, jitter, loss), back = new Line(2, delay, jitter, loss);
            var watch = Stopwatch.StartNew();
            double first = -1, worst = 0, last = 0, asked = 0, counted = 0;
            while (true)
            {
                double now = watch.Elapsed.TotalSeconds;
                bool over = first >= 0 ? now > first + seconds : now > 300;
                if (until == null ? over : now > asked + 0.25)
                {
                    asked = now;
                    if (until == null || until()) break;
                    if (first < 0 && start != null && start()) first = now;
                }
                bool count = first >= 0 && now > first + warm && !over;
                if (count) worst = Math.Max(worst, now - last);
                last = now;
                if (count) counted = now;
                bool idle = true;
                while (down.Available > 0)
                {
                    int n;
                    try { n = down.ReceiveFrom(buf, ref from); } catch (SocketException) { break; }
                    if (!known.TryGetValue(from, out int who))
                    {
                        if (first < 0 && start == null) first = now;
                        known[from] = who = ends.Count;
                        ends.Add(new End { Client = from, Up = Open(0) });
                        from = new IPEndPoint(IPAddress.Any, 0);
                    }
                    if (count) ends[who].UpBytes += n + 28;
                    up.Put(buf, n, who, now);
                    idle = false;
                }
                for (int i = 0; i < ends.Count; i++)
                {
                    var e = ends[i];
                    while (e.Up.Available > 0)
                    {
                        int n;
                        try { n = e.Up.ReceiveFrom(buf, ref from); } catch (SocketException) { break; }
                        if (count) { e.DownBytes += n + 28; e.Biggest = Math.Max(e.Biggest, n); }
                        back.Put(buf, n, i, now);
                        idle = false;
                    }
                }
                while (up.Take(now, out var p, out int len, out int w)) { try { ends[w].Up.SendTo(p, 0, len, SocketFlags.None, to); } catch (SocketException) { } up.Back(p); idle = false; }
                while (back.Take(now, out var p, out int len, out int w)) { try { down.SendTo(p, 0, len, SocketFlags.None, ends[w].Client); } catch (SocketException) { } back.Back(p); idle = false; }
                if (idle) down.Poll(500, SelectMode.SelectRead);
            }
            double t = Math.Max(1, counted - first - warm) * 1024;
            double sumUp = 0, sumDown = 0, worstDown = 0;
            long biggest = 0;
            foreach (var e in ends) { sumUp += e.UpBytes; sumDown += e.DownBytes; worstDown = Math.Max(worstDown, e.DownBytes); biggest = Math.Max(biggest, e.Biggest); }
            int c = Math.Max(1, ends.Count(e => e.DownBytes > worstDown * 0.05)); // a client that joined again left a dead end behind
            var s = new StringBuilder("{");
            FormattableString f = $"\"line\":{c},\"delayMsEachWay\":{delay},\"jitterMs\":{jitter},\"lossPercent\":{loss},\"downKBs\":{sumDown / c / t:F2},\"downWorstKBs\":{worstDown / t:F2},\"upKBs\":{sumUp / c / t:F2},\"biggestPacket\":{biggest},\"worstLoopMs\":{worst * 1000:F1}";
            return s.Append(FormattableString.Invariant(f)).Append('}').ToString();
        }
    }
}
