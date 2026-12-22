using System;
using System.Threading;

namespace NetLab
{
    /// <summary>Threads that split one loop. They spin for a moment between loops, because a tick has a dozen of them.</summary>
    sealed class Team : IDisposable
    {
        readonly Thread[] _t; Action<int> _work; int _count, _next, _step, _open; volatile int _round; volatile bool _stop; readonly object _sleep = new();
        public readonly int Threads; readonly int _patience;
        /// <param name="patience">How long to spin before sleeping; 0 for helpers that must leave the cores alone.</param>
        public Team(int threads, int patience = 3000) { _patience = patience; Threads = threads; _t = new Thread[threads - 1]; for (int i = 0; i < _t.Length; i++) { int id = i + 1; _t[i] = new Thread(() => Loop(id)) { IsBackground = true }; _t[i].Start(); } }

        void Loop(int id)
        {
            NetLabGame.Worker = id; int seen = 0;
            while (true)
            {
                for (int spin = 0; _round == seen && spin < _patience; spin++) Thread.SpinWait(20);
                if (_round == seen) lock (_sleep) while (_round == seen) Monitor.Wait(_sleep);
                seen = _round; if (_stop) return;
                Take(); Interlocked.Decrement(ref _open);
            }
        }
        void Take() { int i, step = _step, n = _count; var w = _work; while ((i = Interlocked.Add(ref _next, step) - step) < n) for (int k = i, e = Math.Min(i + step, n); k < e; k++) w(k); }

        public void For(int count, Action<int> work) => For(count, work, 8);
        public void For(int count, Action<int> work, int step)
        {
            if (_t.Length == 0 || count <= step) { for (int i = 0; i < count; i++) work(i); return; }
            _work = work; _count = count; _step = step; _next = 0; Volatile.Write(ref _open, _t.Length);
            lock (_sleep) { _round++; Monitor.PulseAll(_sleep); }
            Take(); while (Volatile.Read(ref _open) != 0) Thread.SpinWait(5);
        }
        public void Dispose() { lock (_sleep) { _stop = true; _round++; Monitor.PulseAll(_sleep); } }
    }
}
