using System;
using System.Numerics;
using System.Threading;

namespace Sapien.Sound
{
    /// <summary>What a voice is told to play. Everything but the clip can be told anew while it plays.</summary>
    public struct Play
    {
        public Clip? Clip;
        /// <summary>In the world; ignored for a flat sound.</summary>
        public Vector3 At;
        /// <summary>Flat: the player's own, from no direction.</summary>
        public bool Flat, Loop;
        /// <summary>Loudness before distance, 0 to 1.</summary>
        public float Loud;
        public float Near, Heard, Pitch;
        /// <summary>Seconds until it starts.</summary>
        public float After;
        /// <summary>0 in plain sight, 1 behind stone.</summary>
        public float Blocked;
        /// <summary>0 a point, 1 from all around.</summary>
        public float Spread;
        /// <summary>How much of it the room answers.</summary>
        public float Send;
        /// <summary>Loops: where in the clip to begin, 0 to 1, so that the same loop from two places never runs in step.</summary>
        public float From;
    }

    /// <summary>
    /// Turns voices into two channels of sound. The game's thread writes orders into a ring and never waits; whoever
    /// calls <see cref="Render"/> (the sound card's thread, or a test that writes a file) carries them out. Nothing in
    /// Render allocates, locks or reads the clock, so the same orders always give the same samples.
    /// </summary>
    public sealed class Mixer
    {
        public const int Rate = 48000;
        /// <summary>Frames between two looks at the world: about 5 ms. Whatever changes, glides over one of these.</summary>
        public const int Block = 256;
        const int Orders = 1024;
        /// <summary>Room above one ordinary sound, and the level from which on a fight counts as a crowd.</summary>
        const float Headroom = 0.7f, Busy = 0.1f;
        /// <summary>So many voices get measured ears (each about as dear as five plain ones); in a crowd the rest make do with <see cref="Head"/>.</summary>
        const int Measured = 16;

        enum Kind : byte { Start, Stop, Tell, Listen, Room, Master }

        struct Order
        {
            public Kind What;
            public int Voice;
            public Play Play;
            public Listener Ear;
            public RoomEcho Echo;
            public float Value;
        }

        struct Ear { public float Gain, Late, Highs, Dull1, Dull2, Shade; }

        struct Voice
        {
            public Play P;
            public bool On, Fresh, Ending, Measured;
            public double At, Step;
            /// <summary>What the game asked for, reached over a tenth of a second.</summary>
            public float Loud, Blocked, Cutoff, Send;
            public Ear Left, Right;
        }

        readonly Voice[] _voices;
        readonly Order[] _orders = new Order[Orders];
        int _head, _tail;
        readonly float[] _dry = new float[Block * 2], _send = new float[Block * 2], _mono = new float[Block], _alone = new float[Block * 2];
        readonly Echo _echo = new Echo(Rate);
        readonly RoomSense _walls;
        readonly Peak _peak = new Peak(0.89f, 0.12f);
        Listener _ear = Listener.Origin;
        float _master = 1f, _masterNow = Headroom, _crowd = 1f, _power;
        int _left, _measured;
        long _frames;
        int _lost;

        public Speakers Mode = Speakers.Headphones;
        /// <summary>Steam Audio, or null for the mixer's own head and echo. Set before the first Render.</summary>
        internal Space? Space;
        /// <summary>Long pieces, from no direction and without echo.</summary>
        public readonly Music Music = new Music();

        /// <param name="walls">The rays the game fills in; the mixer only reads the distances.</param>
        public Mixer(int voices, RoomSense walls)
        {
            _voices = new Voice[voices];
            _walls = walls;
        }

        /// <summary>Orders dropped because the ring was full: nobody has rendered for a while.</summary>
        public int Lost => _lost;
        public long Frames => Volatile.Read(ref _frames);
        /// <summary>How far the last block had to be held down, 0 to 1.</summary>
        public float Held => _peak.Held;

        public int Playing { get { int n = 0; foreach (ref readonly Voice v in _voices.AsSpan()) if (v.On) n++; return n; } }

        // ------------------------------------------------------------------ the game's side

        public void Start(int voice, in Play play) => Put(new Order { What = Kind.Start, Voice = voice, Play = play });
        public void Stop(int voice) => Put(new Order { What = Kind.Stop, Voice = voice });
        /// <summary>A new place, loudness or wall for something that plays.</summary>
        /// <param name="spread">-1: as it was.</param>
        /// <param name="pitch">0: as it was. Only loops glide to another.</param>
        public void Tell(int voice, Vector3 at, float loud, float blocked, float spread = -1f, float pitch = 0f) =>
            Put(new Order { What = Kind.Tell, Voice = voice, Play = new Play { At = at, Loud = loud, Blocked = blocked, Spread = spread, Pitch = pitch } });
        public void Listen(in Listener ear) => Put(new Order { What = Kind.Listen, Ear = ear });
        public void Room(in RoomEcho echo) => Put(new Order { What = Kind.Room, Echo = echo });
        public void Master(float loud) => Put(new Order { What = Kind.Master, Value = loud });

        void Put(in Order order)
        {
            int head = _head, next = (head + 1) % Orders;
            if (next == Volatile.Read(ref _tail)) { _lost++; return; }
            _orders[head] = order;
            Volatile.Write(ref _head, next);
        }

        // ------------------------------------------------------------------ the sound card's side

        /// <summary>Fills pairs of left and right, any number of them.</summary>
        public void Render(Span<float> output)
        {
            for (int done = 0; done < output.Length;)
            {
                if (_left == 0) { Next(); _left = Block * 2; }
                int n = Math.Min(_left, output.Length - done);
                _dry.AsSpan(Block * 2 - _left, n).CopyTo(output.Slice(done, n));
                _left -= n;
                done += n;
            }
        }

        void Next()
        {
            int tail = _tail, head = Volatile.Read(ref _head);
            for (; tail != head; tail = (tail + 1) % Orders) { Carry(in _orders[tail]); _orders[tail].Play.Clip = null; }
            Volatile.Write(ref _tail, tail);

            Array.Clear(_dry);
            Array.Clear(_send);
            // Those that already have measured ears first, so that a new one knows whether any are left.
            _measured = 0;
            for (int i = 0; i < _voices.Length; i++) if (_voices[i].On && !_voices[i].Fresh) Sound(i);
            for (int i = 0; i < _voices.Length; i++) if (_voices[i].On && _voices[i].Fresh) Sound(i);
            if (Space != null && Space.HasEcho) Space.Answer(_send, in _ear, 1f, _dry);
            else _echo.Process(_send, _dry);
            Ride();
            Music.Mix(_dry);
            float step = (_master * Headroom * _crowd - _masterNow) / Block;
            for (int i = 0; i < _dry.Length; i += 2)
            {
                _masterNow += step;
                _dry[i] *= _masterNow;
                _dry[i + 1] *= _masterNow;
            }
            _peak.Process(_dry);
            Volatile.Write(ref _frames, _frames + Block);
        }

        /// <summary>
        /// A single blow keeps its full weight; when two hundred people fight, the whole steps back within a moment and
        /// returns over seconds. Without this the ceiling would press everything flat for the length of the fight.
        /// </summary>
        void Ride()
        {
            float sum = 0f;
            foreach (float x in _dry) sum += x * x;
            float power = sum / _dry.Length * Headroom * Headroom;
            _power += (power - _power) * (power > _power ? 0.03f : 0.004f); // about 0.2 s up, 1.3 s down
            float level = MathF.Sqrt(_power);
            _crowd = level <= Busy ? 1f : MathF.Pow(Busy / level, 0.7f);
        }

        void Carry(in Order o)
        {
            switch (o.What)
            {
                case Kind.Start:
                    ref Voice v = ref _voices[o.Voice];
                    v = new Voice { P = o.Play, On = o.Play.Clip != null && o.Play.Clip.Frames > 0, Fresh = true, Loud = o.Play.Loop ? 0f : o.Play.Loud, Blocked = o.Play.Blocked };
                    if (!v.On) break;
                    v.Step = o.Play.Pitch * o.Play.Clip!.Rate / (double)Rate;
                    v.At = o.Play.Loop ? o.Play.From * o.Play.Clip.Frames : -Math.Max(0f, o.Play.After) * Rate * v.Step;
                    break;
                case Kind.Stop: _voices[o.Voice].Ending = true; break;
                case Kind.Tell:
                    ref Play p = ref _voices[o.Voice].P;
                    p.At = o.Play.At; p.Loud = o.Play.Loud; p.Blocked = o.Play.Blocked;
                    if (o.Play.Spread >= 0f) p.Spread = o.Play.Spread;
                    if (o.Play.Pitch > 0f) p.Pitch = o.Play.Pitch;
                    break;
                case Kind.Listen: _ear = o.Ear; break;
                case Kind.Room: _echo.Set(in o.Echo, _walls, in _ear); break;
                case Kind.Master: _master = o.Value; break;
            }
        }

        void Sound(int voice)
        {
            ref Voice v = ref _voices[voice];
            Clip clip = v.P.Clip!;
            const float toward = (float)Block / Rate / 0.05f;
            float want = v.Ending ? 0f : v.P.Loud;
            v.Loud = v.Ending || v.P.Loop || !v.Fresh ? Toward(v.Loud, want, toward * 0.5f) : want;
            v.Blocked = Toward(v.Blocked, v.P.Blocked, toward * 0.5f);
            if (v.P.Loop) v.Step += (v.P.Pitch * clip.Rate / Rate - v.Step) * 0.2; // there within a few hundredths of a second

            // Where it is heard from now.
            EarView left, right;
            float gain = v.Loud, cutoff = Hearing.Clear, send = v.P.Send, spread = v.P.Spread;
            Vector3 way = _ear.Forward;
            // Decided once, at its start: changing ears in the middle would be heard.
            if (v.Fresh) v.Measured = Space != null && Mode == Speakers.Headphones && !v.P.Flat && _measured < Measured;
            bool measured = v.Measured;
            if (measured) _measured++;
            if (v.P.Flat) left = right = new EarView { Gain = 1f, Highs = 1f };
            else
            {
                Vector3 to = v.P.At - _ear.At;
                float far = to.Length();
                float close = Hearing.Gain(far, v.P.Near, v.P.Heard) * Hearing.WallGain(v.Blocked);
                gain *= close;
                cutoff = Hearing.Cutoff(far, v.Blocked);
                // Behind stone or far off, more of what arrives has gone by way of the room.
                send *= 1f + 1.2f * (1f - close);
                float near = Math.Clamp(1f - far / 1.2f, 0f, 1f);
                if (far > 0.01f) way = to / far;
                spread = Math.Max(spread, near);
                if (measured) left = right = new EarView { Gain = 1f, Highs = 1f };
                else Head.Look(in _ear, way, spread, Mode, out left, out right);
            }
            float dull = 1f - MathF.Exp(-2f * MathF.PI * Math.Min(cutoff, Rate * 0.45f) / Rate);
            Ear l = v.Left, r = v.Right;
            Aim(ref l, in left, gain); Aim(ref r, in right, gain);
            if (v.Fresh)
            {
                // The start of a blow is never faded in.
                v.Left = l; v.Right = r; v.Cutoff = dull; v.Send = send;
                if (v.P.Loop) v.Left.Gain = v.Right.Gain = 0f;
                v.Fresh = false;
                if (measured) Space!.Fresh(voice);
            }
            bool wide = clip.Channels == 2;
            if (measured)
            {
                Array.Clear(_alone);
                One(ref v.Left, in l, in v, clip, 0, -1, dull, send, _alone, true);
                v.Right = r;
                for (int i = 0; i < Block; i++) _mono[i] = _alone[i * 2];
                var local = new Vector3(Vector3.Dot(way, _ear.Right), Vector3.Dot(way, Vector3.Cross(_ear.Forward, _ear.Right)), Vector3.Dot(way, _ear.Forward));
                Space!.Voice(voice, _mono, local, 1f - spread, _dry);
            }
            else
            {
                One(ref v.Left, in l, in v, clip, 0, wide && v.P.Flat ? 0 : -1, dull, send, _dry, false);
                One(ref v.Right, in r, in v, clip, 1, wide && v.P.Flat ? 1 : -1, dull, send, _dry, false);
            }
            v.Cutoff = dull;
            v.Send = send;

            v.At += v.Step * Block;
            if (v.P.Loop) { if (v.At >= clip.Frames) v.At %= clip.Frames; }
            else if (v.At > clip.Frames + 0.002 * Rate) v.On = false; // the later ear has had it too
            if (v.Ending && v.Loud <= 0f) v.On = false;
            if (!v.On) v.P.Clip = null;
        }

        static float Toward(float a, float b, float most) => a < b ? Math.Min(b, a + most) : Math.Max(b, a - most);

        static void Aim(ref Ear e, in EarView view, float gain)
        {
            e.Gain = view.Gain * gain;
            e.Late = view.Late * Rate;
            e.Highs = view.Highs;
        }

        /// <summary>One ear's share of one voice: read, dull by air and stone, shade by the head, add.</summary>
        void One(ref Ear now, in Ear then, in Voice v, Clip clip, int side, int channel, float dullThen, float sendThen, float[] into, bool both)
        {
            float gain = now.Gain, gainStep = (then.Gain - gain) / Block;
            if (gain == 0f && then.Gain == 0f) { now = then; return; }
            Read(clip, channel, v.At - now.Late * v.Step, v.Step - (then.Late - now.Late) * v.Step / Block, v.P.Loop);

            float highs = now.Highs, highsStep = (then.Highs - highs) / Block;
            float dull = v.Cutoff, dullStep = (dullThen - dull) / Block, send = v.Send, sendStep = (sendThen - send) / Block;
            float one = now.Dull1, two = now.Dull2, shade = now.Shade;
            float corner = 1f - MathF.Exp(-2f * MathF.PI * Head.Corner / Rate);
            for (int i = 0, o = side; i < Block; i++, o += 2)
            {
                float x = _mono[i];
                dull += dullStep; highs += highsStep; gain += gainStep; send += sendStep;
                one += (x - one) * dull;
                two += (one - two) * dull;
                // In the open nothing is dulled: the two filters step aside for the sample itself.
                x = two + (x - two) * Math.Clamp((dull - 0.8f) * 8f, 0f, 1f);
                shade += (x - shade) * corner;
                float y = (shade + (x - shade) * highs) * gain;
                into[o] += y;
                _send[o] += x * gain * send;
                if (both) _send[o + 1] += x * gain * send;
            }
            now = then;
            now.Dull1 = one + 1e-20f; now.Dull2 = two + 1e-20f; now.Shade = shade + 1e-20f;
        }

        /// <summary>A block of the clip at any speed, through four samples at a time.</summary>
        void Read(Clip clip, int channel, double at, double step, bool loop)
        {
            short[] d = clip.Data;
            int frames = clip.Frames, ch = clip.Channels;
            const float unit = 1f / 32768f;
            if (ch == 1 && at >= 1 && at + step * Block < frames - 3)
            {
                for (int i = 0; i < Block; i++, at += step)
                {
                    int k = (int)at;
                    _mono[i] = Curve(d[k - 1], d[k], d[k + 1], d[k + 2], (float)(at - k)) * unit;
                }
                return;
            }
            for (int i = 0; i < Block; i++, at += step)
            {
                int k = (int)Math.Floor(at);
                _mono[i] = Curve(Sample(k - 1), Sample(k), Sample(k + 1), Sample(k + 2), (float)(at - k)) * unit;
            }

            float Sample(int k)
            {
                if (loop) { k %= frames; if (k < 0) k += frames; }
                else if ((uint)k >= (uint)frames) return 0f;
                return ch == 1 ? d[k] : channel >= 0 ? d[k * 2 + channel] : (d[k * 2] + d[k * 2 + 1]) * 0.5f;
            }
        }

        static float Curve(float a, float b, float c, float d, float t) =>
            b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
    }

    /// <summary>
    /// Nothing leaves louder than the ceiling. It sees 1.5 ms ahead, so a blow is turned down before it arrives and keeps
    /// its edge instead of being cut flat.
    /// </summary>
    sealed class Peak
    {
        const int Ahead = 72;
        readonly float _ceiling, _back;
        readonly float[] _wait = new float[Ahead * 2], _need = new float[Ahead];
        int _at;
        float _gain = 1f;

        public Peak(float ceiling, float release)
        {
            _ceiling = ceiling;
            _back = 1f - MathF.Exp(-1f / (release * Mixer.Rate));
            Array.Fill(_need, 1f);
        }

        public float Held => 1f - _gain;

        public void Process(float[] data)
        {
            for (int i = 0; i < data.Length; i += 2)
            {
                float peak = Math.Max(MathF.Abs(data[i]), MathF.Abs(data[i + 1]));
                float need = peak > _ceiling ? _ceiling / peak : 1f;
                float left = _wait[_at * 2], right = _wait[_at * 2 + 1], due = _need[_at];
                _wait[_at * 2] = data[i]; _wait[_at * 2 + 1] = data[i + 1]; _need[_at] = need;
                if (++_at == Ahead) _at = 0;
                if (need < 1f)
                {
                    // Down in a straight line, there when this peak comes out.
                    _down = Math.Max(_down, (_gain - need) / Ahead);
                    _floor = Math.Min(_floor, need);
                    _until = Ahead;
                }
                if (_until > 0)
                {
                    _until--;
                    _gain = Math.Max(_floor, _gain - _down);
                }
                else { _down = 0f; _floor = 1f; _gain += (1f - _gain) * _back; }
                float g = Math.Min(_gain, due);
                data[i] = left * g; data[i + 1] = right * g;
            }
        }

        float _down, _floor = 1f;
        int _until;
    }
}
