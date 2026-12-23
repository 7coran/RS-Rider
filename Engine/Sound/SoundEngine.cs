using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;

namespace Sapien.Sound
{
    /// <summary>
    /// All the game needs to be heard: play by name, once a frame say where the ears are. A name is a file or several
    /// takes of it (Swing1, Swing2 ...); how loud, how far and how important stands in <see cref="SoundSheet"/>.
    /// Belongs to one thread. Silent until <see cref="Open"/>: a program that never opens it costs and plays nothing.
    /// </summary>
    /// <summary>One sound that was started; harmless to keep after it ended. The default is none.</summary>
    public readonly record struct Voice(int Index, int Serial);

    public sealed class SoundEngine : IDisposable
    {
        const int Voices = 48, Loops = 20, Looks = 6;

        sealed class Takes
        {
            public Clip[] Clips = Array.Empty<Clip>();
            public SoundSpec Spec;
            public TakePicker Picker;
        }

        /// <summary>Lasts as long as somebody asks for it every frame.</summary>
        struct Held
        {
            public string? Name;
            public Vector3 At;
            public float Asked, Loud, Blocked, Spread, Pitch;
            public bool Flat, Told;
        }

        struct Placed { public Vector3 At; public float Loud, Blocked; public bool Flat; public int Serial; }

        public readonly Mixer Mixer;
        readonly SoundRay? _ray;
        readonly WallAnswer _walls;
        readonly RoomSense _sense = new RoomSense();
        readonly VoiceTable _table = new VoiceTable(Voices);
        readonly Placed[] _placed = new Placed[Voices];
        readonly Held[] _held = new Held[Loops];
        readonly Dictionary<string, Takes> _takes = new Dictionary<string, Takes>(256);
        readonly Dictionary<string, string[]> _files = new Dictionary<string, string[]>(256);
        readonly ConcurrentQueue<(string name, Clip[] clips)> _ready = new ConcurrentQueue<(string, Clip[])>();
        readonly Dictionary<string, string> _pieces = new Dictionary<string, string>();
        readonly HashSet<string> _asked = new HashSet<string>();
        readonly Dictionary<string, string> _lines = new Dictionary<string, string>();
        readonly float[] _groups = { 1f, 1f, 1f, 1f, 1f };
        Listener _ear = Listener.Origin;
        RoomEcho _room = RoomEcho.Outdoors;
        Ducker _duck;
        SoundCard? _card;
        SilentCard? _silent;
        Space? _space;
        uint _dice = 2463534242u;
        float _now, _roomTold;
        int _looks, _turn, _loop, _serial, _heard;
        bool _open;

        /// <param name="content">The folder "sound" of the finished content; everything in its folders is known by file name.</param>
        /// <param name="ray">Asked a handful of times a frame, from the thread that calls <see cref="Frame"/>. Null: no walls anywhere.</param>
        public SoundEngine(string content, SoundRay? ray = null)
        {
            Mixer = new Mixer(Voices + Loops, _sense);
            _ray = ray;
            _walls = new WallAnswer(this, ray);
            if (Directory.Exists(content)) foreach (string folder in Directory.GetDirectories(content))
                if (Path.GetFileName(folder) == "music") foreach (string path in Directory.EnumerateFiles(folder, "*.ogg")) _pieces[Path.GetFileNameWithoutExtension(path)] = path;
                else if (Path.GetFileName(folder) == "speech") foreach (string path in Directory.EnumerateFiles(folder, "*.ogg", SearchOption.AllDirectories)) _lines[Path.GetFileNameWithoutExtension(path)] = path;
                else Index(folder);
        }

        /// <summary>For tests and films: told the name of every sound that starts.</summary>
        public Action<string>? Started;

        public Vector3 Ear => _ear.At;
        public RoomEcho Room => _room;
        public bool Playing(Voice v) => v.Serial != 0 && _placed[v.Index].Serial == v.Serial && _table[v.Index].Until > _now;
        public bool Playing(string name) { for (int i = 0; i < Voices; i++) if (_table[i].Name == name && _table[i].Until > _now) return true; return false; }

        /// <summary>From here on there is sound. False when this computer has no sound device: the game goes on in silence.</summary>
        public bool Open()
        {
            if (_open) return true;
            Prepare();
            _card = SoundCard.TryOpen(Mixer);
            return _open = _card != null;
        }

        /// <summary>From here on somebody else calls <see cref="Sound.Mixer.Render"/>: a test, or a program that writes a film.</summary>
        public void OpenWithoutCard() { Prepare(); _open = true; }

        /// <summary>Everything runs as in the game, but what is mixed is thrown away: for runs on a computer that must stay silent. Never opens a sound device.</summary>
        public void OpenSilent()
        {
            if (_open) return;
            Prepare();
            _silent = new SilentCard(Mixer);
            _open = true;
        }

        /// <summary>After <see cref="OpenSilent"/>, one line on what loaded and what it cost.</summary>
        public string Report()
        {
            var (seconds, share, slowest) = _silent?.Cost ?? default;
            return $"Sound (silent, no sound device opened): Steam Audio {(HasSteamAudio ? "loaded" : "MISSING, own echo used")}, {_takes.Count} names ready, {_heard} sounds played, "
                + $"{seconds:0} s mixed with {share * 100:0.0}% of one core, slowest piece {slowest * 100:0}% of its time, {Mixer.Lost} orders lost, music late {Mixer.Music.Late} times";
        }

        /// <summary>Set before opening: false leaves Steam Audio out, and the mixer's own head and echo are used.</summary>
        public bool UseSteamAudio = true;

        void Prepare() { if (UseSteamAudio && Mixer.Space == null) Mixer.Space = _space = Space.TryCreate(Voices + Loops, _ray); }

        /// <summary>Waits until the echo of the place the listener stands in is known: only for tests and films.</summary>
        public void WaitForEcho() => _space?.Wait();
        public bool HasSteamAudio => _space != null;
        /// <summary>Milliseconds the last look at the room took, on its own thread; 0 without Steam Audio.</summary>
        public double EchoTook => _space?.Took ?? 0;

        public void Dispose() { _open = false; _card?.Dispose(); _card = null; _silent?.Dispose(); _silent = null; Mixer.Space = null; _space?.Dispose(); _space = null; Mixer.Music.Dispose(); }

        public void Volume(float master) => Mixer.Master(master);
        public void Volume(SoundGroup group, float loud) => _groups[(int)group] = Math.Clamp(loud, 0f, 1f);
        public Speakers Speakers { get => Mixer.Mode; set => Mixer.Mode = value; }

        // ------------------------------------------------------------------ files

        void Index(string folder)
        {
            if (!Directory.Exists(folder)) return;
            var found = new Dictionary<string, string>();
            foreach (string path in Directory.EnumerateFiles(folder))
                if (path.EndsWith(".wav", StringComparison.Ordinal) || path.EndsWith(".ogg", StringComparison.Ordinal)) found[Path.GetFileNameWithoutExtension(path)] = path;
            foreach ((string name, string path) in found)
            {
                _files.TryAdd(name, new[] { path });
                if (name[^1] != '1' || name.Length > 1 && char.IsDigit(name[^2])) continue;
                string stem = name[..^1];
                var takes = new List<string>();
                for (int i = 1; found.TryGetValue(stem + i, out string? take); i++) takes.Add(take);
                if (!found.ContainsKey(stem)) _files.TryAdd(stem, takes.ToArray());
            }
        }

        public bool Has(string name) => _files.ContainsKey(name);

        /// <summary>Loads on other threads; a sound that is not ready yet stays silent rather than holding up a frame.</summary>
        public Task Load(IEnumerable<string> names)
        {
            var wanted = new List<(string name, string[] paths)>();
            foreach (string name in names)
                if (_files.TryGetValue(name, out string[]? paths) && _asked.Add(name)) wanted.Add((name, paths));
            return Task.Run(() => Parallel.ForEach(wanted, w => _ready.Enqueue((w.name, Array.ConvertAll(w.paths, Clip.Load)))));
        }

        /// <summary>Everything the game may need from its first moment on.</summary>
        public Task LoadAll()
        {
            var names = new List<string>();
            foreach (string name in SoundSheet.Names) if (!SoundSheet.Late(name)) names.Add(name);
            return Load(names);
        }

        Takes? Find(string name)
        {
            if (_takes.TryGetValue(name, out Takes? t)) return t;
            TakeIn();
            if (_takes.TryGetValue(name, out t)) return t;
            if (!_asked.Contains(name)) Load(new[] { name });
            return null;
        }

        void TakeIn()
        {
            while (_ready.TryDequeue(out (string name, Clip[] clips) r))
            {
                uint seed = 2166136261;
                foreach (char c in r.name) seed = (seed ^ c) * 16777619; // the same on every computer, unlike GetHashCode
                _takes[r.name] = new Takes { Clips = r.clips, Spec = SoundSheet.Get(r.name), Picker = new TakePicker(seed) };
            }
        }

        // ------------------------------------------------------------------ every frame

        /// <param name="right">To the right of the ears; forward and right are unit vectors.</param>
        public void Frame(Vector3 at, Vector3 forward, Vector3 right, float dt)
        {
            if (!_open) return;
            _now += dt;
            _looks = Looks;
            _ear = new Listener { At = at, Forward = forward, Right = right };
            Mixer.Listen(in _ear);
            TakeIn();
            _duck.Step(dt);
            Mixer.Music.Duck(_duck.Gain);
            if (_card == null && _silent == null) Mixer.Music.Wait(); // a film is rendered quicker than a disk is read
            Feel(dt);
            _walls.Frame();
            _space?.At(at);

            // What plays is looked at anew in turn: a door that closes, a corner somebody runs round.
            for (int k = 0; k < Voices && _looks > 2; k++)
            {
                int i = _turn = (_turn + 1) % Voices;
                ref Placed p = ref _placed[i];
                if (_table[i].Until <= _now || p.Flat) continue;
                float blocked = Blocked(p.At);
                if (blocked == p.Blocked) continue;
                p.Blocked = blocked;
                Mixer.Tell(i, p.At, p.Loud, blocked);
            }
            // One loop a frame, for the same reason.
            ref Held held = ref _held[_loop = (_loop + 1) % Loops];
            if (held.Name != null && !held.Flat && !held.Told) held.Blocked = Blocked(held.At);
            for (int i = 0; i < Loops; i++)
            {
                if (_held[i].Name == null || _now - _held[i].Asked < 0.12f) continue;
                Mixer.Stop(Voices + i);
                _held[i].Name = null;
            }
        }

        void Feel(float dt)
        {
            if (_ray == null) return;
            for (int i = 0; i < 2; i++)
            {
                (float x, float y, float z) = RoomSense.Direction(_sense.Next);
                _sense.Tell(_ray(_ear.At, new Vector3(x, y, z), RoomSense.Reach, out SoundHit hit) && hit.Matter != Matter.Cloth ? hit.Far : -1f); // an awning is no roof
            }
            _room = RoomEcho.Lerp(in _room, _sense.Read(), 1f - MathF.Exp(-dt * 4f));
            if (_now - _roomTold < 0.2f) return;
            _roomTold = _now;
            Mixer.Room(in _room);
        }

        /// <summary>After a jump to another place: the old room is not dragged along.</summary>
        public void Moved() { _sense.Forget(); _walls.Forget(); _room = RoomEcho.Outdoors; }

        // ------------------------------------------------------------------ playing

        /// <summary>From a place in the world.</summary>
        /// <param name="take">Which take of it, counted round; -1 leaves it to chance. For words that everybody has to hear alike.</param>
        /// <param name="matters">0.3 for a crowd that decides nothing: when too much sounds at once, it goes first.</param>
        public Voice At(string name, Vector3 at, float loud = 1f, float pitch = 1f, float after = 0f, int take = -1, float matters = 1f)
        {
            if (!_open || Find(name) is not { } t) return default;
            float distance = Vector3.Distance(_ear.At, at);
            float gain = Hearing.Gain(distance, t.Spec.Near, t.Spec.Heard);
            if (gain * loud < 0.004f) return default;
            // A few looks a frame; past that a sound is taken to be in the open until its turn comes.
            float blocked = distance > 1.5f && _looks > 0 ? Blocked(at) : 0f;
            return Start(name, t, at, false, loud, gain * Hearing.WallGain(blocked), blocked, pitch, after + Hearing.Delay(distance), take, matters);
        }

        /// <summary>The player's own: flat, and from no direction.</summary>
        public Voice Own(string name, float loud = 1f, float pitch = 1f, float after = 0f) =>
            _open && Find(name) is { } t ? Start(name, t, _ear.At, true, loud, 1f, 0f, pitch, after, -1) : default;

        /// <summary>Fades it out within a few hundredths of a second, if it still plays.</summary>
        public void Stop(Voice v)
        {
            if (!Playing(v)) return;
            Mixer.Stop(v.Index);
            _table[v.Index].Until = _now;
        }

        /// <summary>Whoever makes it walks on.</summary>
        public void Move(Voice v, Vector3 at)
        {
            if (!Playing(v)) return;
            ref Placed p = ref _placed[v.Index];
            p.At = at;
            Mixer.Tell(v.Index, at, p.Loud, p.Blocked);
        }

        /// <summary>Flat for the player who made it, from its place for everybody else.</summary>
        public void By(bool own, string name, Vector3 at, float loud = 1f, float pitch = 1f, float after = 0f)
        {
            if (own) Own(name, loud, pitch, after);
            else At(name, at, loud, pitch, after);
        }

        /// <summary>Somebody else's gun: near it is the shot itself, far off the recording made far off, late as sound is.</summary>
        public void Shot(GunVoice gun, Vector3 at, float pitch = 1f)
        {
            float distance = Vector3.Distance(_ear.At, at);
            (float a, float b) = Hearing.Crossfade(Hearing.FarShare(distance));
            if (a > 0.03f) At(gun.Shot, at, a, pitch);
            if (b > 0.03f) At(gun.Far, at, b, pitch);
            Answer(gun, at, 0.55f, pitch);
            if (distance < 14f) Duck(0.3f);
        }

        /// <summary>The walls around give back a shot, unless there is a roof over it: then the tail does (<see cref="GunVoice.TailIn"/>).</summary>
        public void Answer(GunVoice gun, Vector3 from, float loud = 1f, float pitch = 1f)
        {
            if (_open && _room.Closed <= 0.5f) _walls.Shot(gun.Slap, from, loud, pitch);
        }

        /// <summary>The first wall that way from the ear, a hand's breadth before it.</summary>
        public Vector3? WallAt(Vector3 way, float far) => _ray != null && _ray(_ear.At, way = Vector3.Normalize(way), far, out SoundHit hit) ? _ear.At + way * MathF.Max(0f, hit.Far - 0.2f) : null;

        /// <summary>0 in an open field, 1 between houses on both sides.</summary>
        public float Between => _walls.Between;

        /// <summary>A loop that lasts while this is called every frame.</summary>
        public void Hold(string name, Vector3 at, float loud = 1f) => Hold(name, at, loud, false, 0.35f, -1f, false);
        /// <summary>A room's bed or music: a loop from no direction, in both channels as it was made. Steps back while a gun speaks.</summary>
        /// <param name="pitch">May be another every frame: a chain that turns quicker.</param>
        public void Bed(string name, float loud, float pitch = 1f) => Hold(name, default, loud * _duck.Gain, true, 1f, 0f, false, false, pitch);
        /// <summary>A bed that has a place: somebody else has worked out how loud it arrives. Steps back while a gun speaks.</summary>
        /// <param name="around">0 from its place, 1 from all around: the listener stands in the middle of it.</param>
        /// <param name="blocked">1 behind a door; -1: the walls between here and there decide.</param>
        /// <param name="only">There is one of it, and it may be somewhere else in the next frame (the nearest bank of a river).</param>
        public void Place(string name, Vector3 at, float loud, float around, float blocked = -1f, bool only = false) => Hold(name, at, loud * _duck.Gain, false, around, blocked, true, only);

        void Hold(string name, Vector3 at, float loud, bool flat, float spread, float blocked, bool arrived, bool only = false, float pitch = 1f)
        {
            if (!_open || Find(name) is not { } t) return;
            int use = -1;
            for (int i = 0; i < Loops; i++)
            {
                if (_held[i].Name == name && _held[i].Flat == flat && (flat || only || (_held[i].At - at).LengthSquared() < 9f)) { use = i; break; }
                if (use < 0 && _held[i].Name == null) use = i;
            }
            if (use < 0) return;
            ref Held h = ref _held[use];
            float full = loud * t.Spec.Loud * _groups[(int)t.Spec.Group];
            bool told = blocked >= 0f;
            if (h.Name == null)
            {
                if (!told) blocked = _looks > 0 ? Blocked(at) : 0f;
                float from = flat ? 0f : MathF.Abs(at.X * 0.0381966f + at.Z * 0.0618034f) % 1f;
                Mixer.Start(Voices + use, new Play
                {
                    Clip = t.Clips[0], At = at, Flat = flat, Loop = true, Loud = full, Near = arrived ? 1e4f : t.Spec.Near, Heard = arrived ? 2e4f : t.Spec.Heard,
                    Pitch = pitch, Spread = spread, Blocked = blocked, Send = flat ? 0f : 0.4f, From = from,
                });
            }
            else
            {
                if (!told) blocked = h.Blocked;
                if (h.At != at || Math.Abs(h.Loud - full) > 0.002f || Math.Abs(h.Spread - spread) > 0.01f || told || blocked > 0f || h.Blocked != blocked || h.Pitch != pitch) Mixer.Tell(Voices + use, at, full, blocked, spread, pitch);
            }
            h = new Held { Name = name, At = at, Asked = _now, Loud = full, Flat = flat, Blocked = blocked, Spread = spread, Told = told, Pitch = pitch };
        }

        /// <summary>Changes softly to this piece of the folder "music", which then goes round; null fades out. Harmless to ask for every frame.</summary>
        /// <param name="inStep">Goes on where the last piece stands: for two versions of one piece, equally long.</param>
        public void Music(string? name, float loud = 0.5f, float fade = 4f, bool inStep = false)
        {
            if (!_open) return;
            if (name == null) Mixer.Music.Stop(fade);
            else if (_pieces.TryGetValue(name, out string? path)) Mixer.Music.Play(name, path, loud, fade, inStep);
        }

        /// <summary>A piece from anywhere on the disk, under a name <see cref="Music(string?, float, float, bool)"/> then knows.</summary>
        public void Knows(string name, string path) => _pieces[name] = path;

        /// <summary>Everything soft steps back for a moment.</summary>
        public void Duck(float by) => _duck.Push(by);

        // ------------------------------------------------------------------ speech

        static readonly SoundSpec Spoken = new SoundSpec(SoundGroup.Voices, 1f, 1f, 1f, 0f, 250, 2);

        /// <summary>Whether there is such a line in the folder "speech", however deep.</summary>
        public bool Speaks(string name) => _lines.ContainsKey(name);

        /// <summary>Reads a line on another thread. Nobody keeps it but who asked: hours of speech cost only what is being said.</summary>
        public Task<Clip>? Line(string name) => _lines.TryGetValue(name, out string? path) ? Task.Run(() => Clip.Load(path)) : null;

        /// <summary>A line that was read, close to the ear and without the room.</summary>
        public Voice Speak(Clip line, float loud = 1f) =>
            _open ? Start(line.Name, new Takes { Clips = new[] { line }, Spec = Spoken, Picker = new TakePicker(1) }, _ear.At, true, loud, 1f, 0f, 1f, 0f, 0) : default;

        Voice Start(string name, Takes t, Vector3 at, bool flat, float loud, float gain, float blocked, float pitch, float after, int take, float matters = 1f)
        {
            float full = loud * t.Spec.Loud * _groups[(int)t.Spec.Group];
            if (full * gain <= 0.002f) return default;
            Clip clip = t.Clips[take < 0 ? t.Picker.Next(t.Clips.Length) : take % t.Clips.Length];
            pitch *= 1f + t.Spec.Detune * (Dice() * 2f - 1f);
            int i = _table.Take(name, in t.Spec, gain * loud, _now, after + clip.Seconds / pitch, matters);
            if (i < 0) return default;
            _heard++;
            Started?.Invoke(name);
            if (++_serial == 0) _serial = 1;
            _placed[i] = new Placed { At = at, Loud = full, Blocked = blocked, Flat = flat, Serial = _serial };
            Mixer.Start(i, new Play
            {
                Clip = clip, At = at, Flat = flat, Loud = full, Near = t.Spec.Near, Heard = t.Spec.Heard, Pitch = pitch, After = after, Blocked = blocked,
                // Guns bring their own answer of the walls; the player's own small sounds only want a little of the room.
                Send = flat ? t.Spec.Weight >= 90 ? 0f : 0.45f : 0.8f,
            });
            return new Voice(i, _serial);
        }

        float Dice() { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return (_dice >> 8) * (1f / (1 << 24)); }

        // ------------------------------------------------------------------ walls

        /// <summary>0 in plain sight, 1 behind a wall; with a way round close by (a door frame, a pillar) only half shut off.</summary>
        float Blocked(Vector3 at)
        {
            if (_ray == null) return 0f;
            _looks--;
            Vector3 to = at + new Vector3(0f, 0.25f, 0f);
            if (Sees(to)) return 0f;
            Vector3 side = Vector3.Cross(Vector3.UnitY, to - _ear.At);
            if (side.LengthSquared() < 0.01f) return 1f;
            side = Vector3.Normalize(side) * 1.6f;
            int open = (Sees(to + side) ? 1 : 0) + (Sees(to - side) ? 1 : 0);
            return open == 0 ? 1f : open == 1 ? 0.6f : 0.35f;
        }

        bool Sees(Vector3 to)
        {
            Vector3 way = to - _ear.At;
            float far = way.Length();
            if (far < 0.05f) return true;
            return !_ray!(_ear.At, way / far, far, out SoundHit hit) || hit.Far >= far - 0.02f;
        }
    }
}
