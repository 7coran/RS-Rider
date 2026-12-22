using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using SteamAudio;
using Phonon = SteamAudio.IPL;

namespace Sapien.Sound
{
    /// <summary>What a ray met.</summary>
    public struct SoundHit
    {
        public float Far;
        public Vector3 Normal;
        public Matter Matter;
    }

    /// <summary>What walls are made of, as far as an echo can tell.</summary>
    public enum Matter : byte { Stone, Wood, Cloth, Earth, Metal, Glass, Water, Bone, Count }

    /// <summary>The solid world, asked from any thread: the first solid thing from here along a unit vector within far metres.</summary>
    public delegate bool SoundRay(Vector3 from, Vector3 way, float far, out SoundHit hit);

    /// <summary>
    /// Valve's Steam Audio: a measured pair of ears for every voice, and one echo made from thousands of rays that bounce
    /// through the real walls around the listener, on a thread of its own. When its library is missing, the mixer's own
    /// <see cref="Head"/> and <see cref="Echo"/> do the work.
    /// </summary>
    sealed unsafe class Space : IDisposable
    {
        const int Rays = 1536, Bounces = 128, Order = 1, Channels = (Order + 1) * (Order + 1);
        /// <summary>The longest echo that is worked out ray by ray (seconds); a nave rings a little longer.</summary>
        const float Longest = 2.5f;

        readonly SoundRay? _ray;
        readonly Phonon.ClosestHitCallback? _closest;
        readonly Phonon.AnyHitCallback? _any;
        readonly Phonon.Material* _matter;
        Phonon.Context _context;
        Phonon.Hrtf _ears;
        Phonon.Scene _scene;
        Phonon.Simulator _rays;
        Phonon.Source _source;
        Phonon.ReflectionEffect _echo;
        Phonon.AmbisonicsDecodeEffect _decode;
        readonly Phonon.BinauralEffect[] _voices;
        Phonon.AudioBuffer _mono, _pair, _around, _answer;
        readonly Thread? _thread;
        readonly AutoResetEvent _asked = new AutoResetEvent(false);
        readonly Phonon.ReflectionEffectParams[] _known = new Phonon.ReflectionEffectParams[2];
        volatile int _newest = -1;
        volatile bool _ends;
        Vector3 _wanted, _traced = new Vector3(float.NaN);
        readonly object _place = new object();

        /// <summary>Milliseconds the last look at the room took, on its own thread.</summary>
        public double Took { get; private set; }
        public bool HasEcho => _newest >= 0;

        /// <summary>The bindings ask for "phonon.dll" by that name everywhere; Linux calls the same library libphonon.so.</summary>
        static Space() => NativeLibrary.SetDllImportResolver(typeof(Phonon).Assembly, (name, assembly, path) =>
            NativeLibrary.TryLoad(Path.GetFileNameWithoutExtension(name), assembly, path, out IntPtr found) ? found : IntPtr.Zero);

        Space(int voices, SoundRay? ray)
        {
            _ray = ray;
            _voices = new Phonon.BinauralEffect[voices];
            var about = new Phonon.ContextSettings { Version = Phonon.Version, SimdLevel = Phonon.SimdLevel.Avx2 };
            Must(Phonon.ContextCreate(in about, out _context));
            var sound = new Phonon.AudioSettings { SamplingRate = Mixer.Rate, FrameSize = Mixer.Block };
            var hrtf = new Phonon.HrtfSettings { Type = Phonon.HrtfType.Default, Volume = 1f };
            Must(Phonon.HrtfCreate(_context, in sound, in hrtf, out _ears));
            for (int i = 0; i < voices; i++) Must(Phonon.BinauralEffectCreate(_context, in sound, new Phonon.BinauralEffectSettings { Hrtf = _ears }, out _voices[i]));
            Must(Phonon.AudioBufferAllocate(_context, 1, Mixer.Block, ref _mono));
            Must(Phonon.AudioBufferAllocate(_context, 2, Mixer.Block, ref _pair));
            if (ray == null) return;

            _matter = MatterTable();
            _closest = Closest;
            _any = Any;
            var scene = new Phonon.SceneSettings { Type = Phonon.SceneType.Custom, ClosestHitCallback = _closest, AnyHitCallback = _any };
            Must(Phonon.SceneCreate(_context, in scene, out _scene));
            Phonon.SceneCommit(_scene);
            var look = new Phonon.SimulationSettings
            {
                Flags = Phonon.SimulationFlags.Reflections, SceneType = Phonon.SceneType.Custom, ReflectionType = Phonon.ReflectionEffectType.Convolution,
                MaxNumOcclusionSamples = 1, MaxNumRays = Rays, NumDiffuseSamples = 256, MaxDuration = Longest, MaxOrder = Order, MaxNumSources = 1,
                NumThreads = 1, RayBatchSize = 1, NumVisSamples = 1, SamplingRate = Mixer.Rate, FrameSize = Mixer.Block,
            };
            Must(Phonon.SimulatorCreate(_context, in look, out _rays));
            Phonon.SimulatorSetScene(_rays, _scene);
            Must(Phonon.SourceCreate(_rays, new Phonon.SourceSettings { Flags = Phonon.SimulationFlags.Reflections }, out _source));
            Phonon.SourceAdd(_source, _rays);
            Phonon.SimulatorCommit(_rays);

            var echo = new Phonon.ReflectionEffectSettings { Type = Phonon.ReflectionEffectType.Convolution, IrSize = (int)(Longest * Mixer.Rate), NumChannels = Channels };
            Must(Phonon.ReflectionEffectCreate(_context, in sound, in echo, out _echo));
            var decode = new Phonon.AmbisonicsDecodeEffectSettings { SpeakerLayout = new Phonon.SpeakerLayout { Type = Phonon.SpeakerLayoutType.Stereo }, Hrtf = _ears, MaxOrder = Order };
            Must(Phonon.AmbisonicsDecodeEffectCreate(_context, in sound, in decode, out _decode));
            Must(Phonon.AudioBufferAllocate(_context, Channels, Mixer.Block, ref _around));
            Must(Phonon.AudioBufferAllocate(_context, 2, Mixer.Block, ref _answer));
            _thread = new Thread(Look) { IsBackground = true, Name = "Echo", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>Null when Steam Audio cannot be used on this computer.</summary>
        public static Space? TryCreate(int voices, SoundRay? ray)
        {
            try { return new Space(voices, ray); }
            catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException)
            {
                Console.Error.WriteLine("Sound: without Steam Audio (" + e.Message.Split('\n')[0] + ")");
                return null;
            }
        }

        static void Must(Phonon.Error error) { if (error != Phonon.Error.Success) throw new InvalidOperationException("Steam Audio: " + error); }

        // ------------------------------------------------------------------ rays, on threads of their own

        /// <summary>Absorption of lows, middles and highs per bounce, and how much is thrown in all directions.</summary>
        static Phonon.Material* MatterTable()
        {
            (float low, float mid, float high, float rough)[] table =
            {
                (0.12f, 0.15f, 0.22f, 0.20f), // stone; bare stone takes a third of this, but then a hall rings over every fight in it
                (0.14f, 0.09f, 0.08f, 0.10f),
                (0.10f, 0.45f, 0.70f, 0.30f),
                (0.15f, 0.40f, 0.60f, 0.60f),
                (0.10f, 0.06f, 0.03f, 0.05f),
                (0.18f, 0.05f, 0.03f, 0.05f),
                (0.01f, 0.01f, 0.02f, 0.05f),
                (0.10f, 0.12f, 0.15f, 0.50f),
            };
            var all = (Phonon.Material*)NativeMemory.AllocZeroed((nuint)table.Length, (nuint)sizeof(Phonon.Material));
            for (int i = 0; i < table.Length; i++)
            {
                all[i].Absorption[0] = table[i].low; all[i].Absorption[1] = table[i].mid; all[i].Absorption[2] = table[i].high;
                all[i].Scattering = table[i].rough;
            }
            return all;
        }

        /// <summary>Steam Audio looks along -z where the game looks along +z; the turn is its own reverse.</summary>
        static Vector3 Turn(Vector3 v) => new Vector3(v.X, v.Y, -v.Z);
        static Phonon.Vector3 Theirs(Vector3 v) => new Phonon.Vector3 { X = v.X, Y = v.Y, Z = -v.Z };
        static Vector3 Ours(Phonon.Vector3 v) => new Vector3(v.X, v.Y, -v.Z);

        void Closest(in Phonon.Ray ray, float from, float to, ref Phonon.Hit hit, IntPtr user)
        {
            hit = new Phonon.Hit { Distance = float.PositiveInfinity, TriangleIndex = -1, ObjectIndex = -1, MaterialIndex = -1 };
            Vector3 way = Ours(ray.Direction), start = Ours(ray.Origin) + way * from;
            if (_ends || !_ray!(start, way, Math.Min(to, 1000f) - from, out SoundHit met)) return;
            hit.Distance = met.Far + from;
            hit.TriangleIndex = hit.ObjectIndex = hit.MaterialIndex = 0;
            hit.Normal = Theirs(met.Normal);
            hit.Material = (IntPtr)(_matter + Math.Min((int)met.Matter, (int)Matter.Count - 1));
        }

        void Any(in Phonon.Ray ray, float from, float to, ref byte blocked, IntPtr user)
        {
            Vector3 way = Ours(ray.Direction);
            blocked = to > from && !_ends && _ray!(Ours(ray.Origin) + way * from, way, Math.Min(to, 1000f) - from, out _) ? (byte)1 : (byte)0;
        }

        /// <summary>The listener stands here now.</summary>
        public void At(Vector3 ear)
        {
            if (_thread == null) return;
            lock (_place) _wanted = ear;
            _asked.Set();
        }

        /// <summary>Waits until the room around the listener has been looked at: for tests and for writing films.</summary>
        public void Wait(int milliseconds = 20000)
        {
            for (int i = 0; i < milliseconds && _thread != null; i++)
            {
                lock (_place) if ((_wanted - _traced).LengthSquared() < 0.25f) return;
                Thread.Sleep(1);
            }
        }

        void Look()
        {
            var clock = new System.Diagnostics.Stopwatch();
            while (true)
            {
                _asked.WaitOne();
                if (_ends) return;
                Vector3 at;
                lock (_place) { at = _wanted; if ((at - _traced).LengthSquared() < 0.25f) continue; }
                clock.Restart();
                var here = new Phonon.CoordinateSpace3 { Right = Theirs(Vector3.UnitX), Up = Theirs(Vector3.UnitY), Ahead = Theirs(Vector3.UnitZ), Origin = Theirs(at) };
                var one = new Phonon.SimulationInputs { Flags = Phonon.SimulationFlags.Reflections, Source = here };
                one.ReverbScale[0] = one.ReverbScale[1] = one.ReverbScale[2] = 1f;
                var all = new Phonon.SimulationSharedInputs { Listener = here, NumRays = Rays, NumBounces = Bounces, Duration = Longest, Order = Order, IrradianceMinDistance = 1f };
                Phonon.SourceSetInputs(_source, Phonon.SimulationFlags.Reflections, in one);
                Phonon.SimulatorSetSharedInputs(_rays, Phonon.SimulationFlags.Reflections, in all);
                Phonon.SimulatorRunReflections(_rays);
                Phonon.SourceGetOutputs(_source, Phonon.SimulationFlags.Reflections, out Phonon.SimulationOutputs got);
                got.Reflections.Type = Phonon.ReflectionEffectType.Convolution;
                got.Reflections.NumChannels = Channels;
                got.Reflections.IrSize = (int)(Longest * Mixer.Rate);
                int next = _newest == 0 ? 1 : 0;
                _known[next] = got.Reflections;
                _newest = next;
                Took = clock.Elapsed.TotalMilliseconds;
                lock (_place) _traced = at;
            }
        }

        // ------------------------------------------------------------------ on the sound card's thread

        /// <summary>One block of a voice, already dulled by air and stone, into both ears.</summary>
        /// <param name="direction">From the listener, in the listener's own right, up and ahead.</param>
        public void Voice(int voice, float[] mono, Vector3 direction, float blend, float[] into)
        {
            mono.AsSpan(0, Mixer.Block).CopyTo(new Span<float>(((float**)_mono.Data)[0], Mixer.Block));
            var how = new Phonon.BinauralEffectParams { Direction = Theirs(direction), Interpolation = Phonon.HrtfInterpolation.Bilinear, SpatialBlend = blend, Hrtf = _ears };
            Phonon.BinauralEffectApply(_voices[voice], ref how, ref _mono, ref _pair);
            Add(in _pair, 1f, into);
        }

        public void Fresh(int voice) => Phonon.BinauralEffectReset(_voices[voice]);

        /// <summary>The room's answer to everything that was sent to it.</summary>
        public void Answer(float[] send, in Listener ear, float loud, float[] into)
        {
            int newest = _newest;
            if (newest < 0) return;
            var one = new Span<float>(((float**)_mono.Data)[0], Mixer.Block);
            for (int i = 0; i < Mixer.Block; i++) one[i] = (send[i * 2] + send[i * 2 + 1]) * 0.5f;
            Phonon.ReflectionEffectParams how = _known[newest];
            Phonon.ReflectionEffectApply(_echo, ref how, ref _mono, ref _around, default);
            Vector3 up = Vector3.Cross(ear.Forward, ear.Right);
            var to = new Phonon.AmbisonicsDecodeEffectParams
            {
                Order = Order, Hrtf = _ears, Binaural = true,
                Orientation = new Phonon.CoordinateSpace3 { Right = Theirs(ear.Right), Up = Theirs(up), Ahead = Theirs(ear.Forward), Origin = Theirs(ear.At) },
            };
            Phonon.AmbisonicsDecodeEffectApply(_decode, ref to, ref _around, ref _answer);
            Add(in _answer, loud, into);
        }

        static void Add(in Phonon.AudioBuffer from, float loud, float[] into)
        {
            float* left = ((float**)from.Data)[0], right = ((float**)from.Data)[1];
            for (int i = 0; i < Mixer.Block; i++) { into[i * 2] += left[i] * loud; into[i * 2 + 1] += right[i] * loud; }
        }

        public void Dispose()
        {
            _ends = true;
            _asked.Set();
            _thread?.Join();
            for (int i = 0; i < _voices.Length; i++) Phonon.BinauralEffectRelease(ref _voices[i]);
            Phonon.AudioBufferFree(_context, ref _mono);
            Phonon.AudioBufferFree(_context, ref _pair);
            if (_ray != null)
            {
                Phonon.AudioBufferFree(_context, ref _around);
                Phonon.AudioBufferFree(_context, ref _answer);
                Phonon.AmbisonicsDecodeEffectRelease(ref _decode);
                Phonon.ReflectionEffectRelease(ref _echo);
                Phonon.SourceRemove(_source, _rays);
                Phonon.SourceRelease(ref _source);
                Phonon.SimulatorRelease(ref _rays);
                Phonon.SceneRelease(ref _scene);
                NativeMemory.Free(_matter);
            }
            Phonon.HrtfRelease(ref _ears);
            Phonon.ContextRelease(ref _context);
            _asked.Dispose();
        }
    }
}
