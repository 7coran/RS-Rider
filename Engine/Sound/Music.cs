using System;
using System.Diagnostics;
using System.Threading;

namespace Sapien.Sound
{
    /// <summary>
    /// Long pieces, read from disk while they play: a second and a half in memory, never the whole. One piece at a time,
    /// and a soft change to the next; two versions of one piece (day and night) can change places in step.
    /// Three threads meet here without locks: the game asks, a thread of its own reads, the sound card's takes. Who may
    /// touch a slot is said by its <see cref="Slot.State"/>, which each hands on to the next.
    /// </summary>
    public sealed class Music : IDisposable
    {
        /// <summary>Frames of a piece held ready.</summary>
        const int Ahead = Mixer.Rate * 3 / 2;
        const int Slots = 3, Part = 4096;

        /// <summary>Free: the game's. Asked: the reader's, to open. Ready: read into by the reader, played by the card. Over: the reader's, to close.</summary>
        enum State { Free, Asked, Ready, Over }

        sealed class Slot
        {
            public int State;
            public string Name = "", Path = "";
            public Piece? File;
            public readonly float[] Ring = new float[Ahead * 2];
            /// <summary>Frames since the piece was opened: written by the reader, taken by the card.</summary>
            public long Written, Taken;
            /// <summary>Where in the piece the first of them stands, and how long the piece is.</summary>
            public long First, Length;
            /// <summary>Set by the game at any time: how loud it should become, and how much of the way a second.</summary>
            public float Loud, Speed;
            /// <summary>The slot this one keeps step with until it has begun; -1: none.</summary>
            public int With;
            public bool Straight, Begun;
            public float Way, Now;
            /// <summary>Where the piece stood when the card's block began, whichever slot comes first.</summary>
            public long Then;

            public long Place => (First + Volatile.Read(ref Taken)) % Math.Max(1, Length);
        }

        readonly Slot[] _slots = new Slot[Slots];
        readonly float[] _part = new float[Part * 2];
        readonly AutoResetEvent _wake = new(false);
        Thread? _reader;
        volatile bool _closing;
        int _current = -1;
        float _duck = 1f;
        int _late;

        public Music() { for (int i = 0; i < Slots; i++) _slots[i] = new Slot(); }

        /// <summary>Blocks in which the disk was not quick enough.</summary>
        public int Late => _late;
        /// <summary>What plays, or is about to.</summary>
        public string? Name => _current < 0 ? null : _slots[_current].Name;
        /// <summary>Seconds of the piece heard so far and how long it is; 0 while it is being opened. Heard past its length, it has begun again.</summary>
        public (float Heard, float Long) Way => _current >= 0 && _slots[_current] is var s && Volatile.Read(ref s.State) == (int)State.Ready ? ((float)Volatile.Read(ref s.Taken) / Mixer.Rate, (float)s.Length / Mixer.Rate) : default;
        /// <summary>The last piece asked for could not be read.</summary>
        public bool Broken => _current >= 0 && _slots[_current] is var s && Volatile.Read(ref s.State) == (int)State.Ready && s.Length == 0;
        /// <summary>0 to 1: the player's setting.</summary>
        public float Volume = 1f;

        // ------------------------------------------------------------------ the game's side

        /// <summary>Changes to this piece within <paramref name="fade"/> seconds; harmless to ask for every frame. It goes round until another is asked for.</summary>
        /// <param name="inStep">Goes on where the last one stands: for two versions of one piece, equally long.</param>
        /// <returns>False while two earlier changes are still under way: ask again.</returns>
        internal bool Play(string name, string path, float loud, float fade, bool inStep)
        {
            float speed = 1f / Math.Max(0.02f, fade);
            if (_current >= 0 && _slots[_current].Name == name) { _slots[_current].Loud = loud; return true; }
            int free = Array.FindIndex(_slots, s => Volatile.Read(ref s.State) == (int)State.Free);
            if (free < 0) return false;
            Slot next = _slots[free];
            (next.Name, next.Path, next.Loud, next.Speed) = (name, path, loud, speed);
            next.With = inStep ? _current : -1;
            next.Straight = inStep;
            next.Begun = false;
            // one that comes in step sends the last away itself, once it has begun
            if (!inStep) LeaveCurrent(speed);
            _current = free;
            Volatile.Write(ref next.State, (int)State.Asked);
            if (_reader == null)
            {
                _reader = new Thread(Read) { IsBackground = true, Name = "Music" };
                _reader.Start();
            }
            _wake.Set();
            return true;
        }

        internal void Stop(float fade)
        {
            LeaveCurrent(1f / Math.Max(0.02f, fade));
            _current = -1;
        }

        void LeaveCurrent(float speed)
        {
            if (_current < 0) return;
            Slot s = _slots[_current];
            if (s.With >= 0 && !Volatile.Read(ref s.Begun)) Leave(_slots[s.With], speed, false);
            Leave(s, speed, false);
        }

        static void Leave(Slot s, float speed, bool straight) { s.Speed = -speed; s.Straight = straight; }

        /// <summary>How far it steps back for a gun, every frame.</summary>
        internal void Duck(float gain) => _duck = gain;

        /// <summary>Until everything is read ahead: only where nobody waits for the sound, in tests and films.</summary>
        public void Wait()
        {
            long since = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(since).TotalSeconds < 5 && Array.Exists(_slots, Behind)) { _wake.Set(); Thread.Sleep(1); }

            static bool Behind(Slot s) => Volatile.Read(ref s.State) switch
            {
                (int)State.Asked => true,
                (int)State.Ready => s.File != null && Ahead - (Volatile.Read(ref s.Written) - Volatile.Read(ref s.Taken)) >= Part,
                _ => false,
            };
        }

        public void Dispose()
        {
            _closing = true;
            _wake.Set();
            _reader?.Join();
            foreach (Slot s in _slots) s.File?.Dispose();
        }

        // ------------------------------------------------------------------ the reader

        void Read()
        {
            while (!_closing)
            {
                foreach (Slot s in _slots)
                    switch ((State)Volatile.Read(ref s.State))
                    {
                        case State.Asked: Open(s); break;
                        case State.Ready: Fill(s); break;
                        case State.Over:
                            s.File?.Dispose();
                            s.File = null;
                            Volatile.Write(ref s.State, (int)State.Free);
                            break;
                    }
                _wake.WaitOne(100);
            }
        }

        void Open(Slot s)
        {
            (s.Written, s.Taken, s.First, s.Length, s.Way, s.Now, s.Begun) = (0, 0, 0, 0, 0f, 0f, false);
            try
            {
                s.File = new Piece(s.Path);
                s.Length = s.File.Length;
                if (s.With >= 0 && _slots[s.With] is { Length: > 0 } old)
                {
                    // a little ahead of the other: the card lets it in at the very frame the other reaches
                    s.First = (old.Place + Mixer.Rate / 4) % s.Length;
                    s.File.Seek(s.First);
                }
            }
            catch (Exception e)
            {
                // a broken file is silence, not the end of the game
                Console.Error.WriteLine($"{s.Path}: {e.Message}");
                s.File?.Dispose();
                s.File = null;
            }
            if (s.File != null) Fill(s);
            Volatile.Write(ref s.State, (int)State.Ready);
        }

        void Fill(Slot s)
        {
            if (s.File == null) return;
            while (Ahead - (s.Written - Volatile.Read(ref s.Taken)) >= Part)
            {
                int got = s.File.Read(_part, Part);
                if (got == 0) { s.File.Seek(0); continue; }
                for (int i = 0, o = (int)(s.Written % Ahead) * 2; i < got; i++, o = o + 2 == s.Ring.Length ? 0 : o + 2)
                {
                    s.Ring[o] = _part[i * 2];
                    s.Ring[o + 1] = _part[i * 2 + 1];
                }
                Volatile.Write(ref s.Written, s.Written + got);
            }
        }

        // ------------------------------------------------------------------ the sound card's side

        internal void Mix(float[] into)
        {
            const int Frames = Mixer.Block;
            bool low = false;
            foreach (Slot s in _slots) s.Then = Volatile.Read(ref s.State) == (int)State.Ready ? s.Place : 0;
            foreach (Slot s in _slots)
            {
                if (Volatile.Read(ref s.State) != (int)State.Ready) continue;
                long ready = Volatile.Read(ref s.Written) - s.Taken;
                if (!s.Begun && s.File != null && s.Speed > 0f && s.With >= 0 && _slots[s.With] is { Begun: true } old && Volatile.Read(ref old.State) == (int)State.Ready)
                {
                    long behind = (old.Then - s.First + s.Length) % s.Length;
                    if (behind > s.Length / 2) continue; // the other is not there yet
                    long skip = Math.Min(behind, ready);
                    Volatile.Write(ref s.Taken, s.Taken + skip);
                    ready -= skip;
                    Leave(old, s.Speed, true);
                }
                Volatile.Write(ref s.Begun, true);
                s.Way = Math.Clamp(s.Way + s.Speed * Frames / Mixer.Rate, 0f, 1f);
                float then = s.Now, want = (s.Straight ? s.Way : MathF.Sin(s.Way * MathF.PI / 2f)) * s.Loud * Volume * _duck;
                float step = (want - then) / Frames;
                int n = (int)Math.Min(ready, Frames);
                if (n < Frames && s.File != null) _late++;
                for (int i = 0, o = (int)(s.Taken % Ahead) * 2; i < n; i++, o = o + 2 == s.Ring.Length ? 0 : o + 2)
                {
                    then += step;
                    into[i * 2] += s.Ring[o] * then;
                    into[i * 2 + 1] += s.Ring[o + 1] * then;
                }
                s.Now = want;
                Volatile.Write(ref s.Taken, s.Taken + n);
                low |= s.File != null && ready - n < Ahead / 2;
                if (s.Speed < 0f && s.Way <= 0f) { Volatile.Write(ref s.State, (int)State.Over); low = true; }
            }
            // the reader also looks by itself ten times a second
            if (low) _wake.Set();
        }
    }
}
