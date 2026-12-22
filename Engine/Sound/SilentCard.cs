using System;
using System.Diagnostics;
using System.Threading;

namespace Sapien.Sound
{
    /// <summary>
    /// Stands in for the sound card where nothing may be heard: takes what is mixed as quickly as a card would and throws it away.
    /// Everything else runs as in the game, so its cost can be measured. It knows nothing of SDL and cannot make a sound.
    /// </summary>
    sealed class SilentCard : IDisposable
    {
        readonly Mixer _mixer;
        readonly Thread _thread;
        readonly float[] _part = new float[Mixer.Block * 4];
        volatile bool _closing;
        long _mixing, _blocks, _slowest;

        public SilentCard(Mixer mixer)
        {
            _mixer = mixer;
            _thread = new Thread(Run) { IsBackground = true, Name = "Silent sound", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        /// <summary>Seconds of sound mixed so far, the share of one core that took, and the slowest piece as a share of the time it had.</summary>
        public (double seconds, double share, double slowest) Cost
        {
            get
            {
                double piece = _part.Length / 2 / (double)Mixer.Rate, seconds = Volatile.Read(ref _blocks) * piece;
                return seconds == 0 ? default : (seconds, Volatile.Read(ref _mixing) / (double)Stopwatch.Frequency / seconds, Volatile.Read(ref _slowest) / (double)Stopwatch.Frequency / piece);
            }
        }

        void Run()
        {
            double piece = _part.Length / 2 / (double)Mixer.Rate;
            long begin = Stopwatch.GetTimestamp();
            for (long due = 0; !_closing;)
            {
                double now = Stopwatch.GetElapsedTime(begin).TotalSeconds;
                if (due * piece > now) { Thread.Sleep(1); continue; }
                if (now - due * piece > 0.5) due = (long)(now / piece); // the computer slept
                long start = Stopwatch.GetTimestamp();
                _mixer.Render(_part);
                long took = Stopwatch.GetTimestamp() - start;
                due++;
                if (due <= 100) continue; // the first second is the runtime's own warming up
                Volatile.Write(ref _mixing, _mixing + took);
                Volatile.Write(ref _blocks, _blocks + 1);
                if (took > _slowest) Volatile.Write(ref _slowest, took);
            }
        }

        public void Dispose() { _closing = true; _thread.Join(); }
    }
}
