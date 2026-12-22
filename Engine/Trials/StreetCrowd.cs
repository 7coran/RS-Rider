using System;
using System.IO;

namespace Sapien.Engine
{
    /// <summary>
    /// The moment both engines are measured on: 200 armoured players in the city's main street, standing about, moving and
    /// spamming skills all at once without killing anybody: many animations, and effects on top of each other. Unity and our own engine compile
    /// this same file, so neither can move, show or light less than the other. Everything follows from the time alone: the same second
    /// is the same picture. No engine types, nothing random, no memory taken after the constructor. Places are Unity's: metres, y up.
    /// Not in it: the game's own simulation, prediction and network, on either side.
    /// </summary>
    public sealed class StreetCrowd
    {
        /// <summary>One player: feet, turn in degrees (Unity's Euler y), and one clip fading into another (From is -1 when there is none).</summary>
        public struct Fighter { public float X, Y, Z, Yaw; public int Clip, From; public float Time, FromTime, Fade; }
        /// <summary>
        /// A spark, puff or streak that faces the camera. X, Y, Z is its tip, D leads from there to its tail (0: round), Size is its half width.
        /// Its shape, the same on both sides: d = the distance on the picture from the line tip to tail, in half widths (a round one: from
        /// its middle); k = saturate((1 - d) / Soft); cover = k * k * (3 - 2 * k), times 1 - (share of the way to the tail) for a streak.
        /// Where it nears what is behind it, it fades: cover *= saturate((depth of the scene - depth of the piece) / Size) for pieces with Size over 0.1.
        /// Colour is linear light before the tone curve; the picture becomes RGB * cover + picture * (1 - A * cover), so A = 0 only adds.
        /// Tested against the depth, not written to it. The list is sorted, far to near: draw it in one go.
        /// </summary>
        public struct Spark { public float X, Y, Z, Size, DX, DY, DZ, Soft, R, G, B, A; }
        /// <summary>A point light without shadow: a street lamp or a muzzle flash. Unity's intensity is already in the colour (linear).</summary>
        public struct Light { public float X, Y, Z, Range, R, G, B; }
        /// <summary>A flat piece of the interface in pixels of a 1920 by 1080 picture. U0 is -1 for a plain box, else a place on the letter sheet
        /// (its red channel is how much ink). Colour is sRGB, laid over the picture after everything else.</summary>
        public struct Quad { public float Left, Top, Right, Bottom, U0, V0, U1, V1, R, G, B, A; }
        public struct View { public float X, Y, Z, LookX, LookY, LookZ, Fov; }

        public const int Count = 200;
        /// <summary>How many there are; <see cref="Count"/> unless asked otherwise.</summary>
        public readonly int People;
        public const int MostSparks = 16384, MostLights = 240, MostQuads = 8192;
        /// <summary>Seconds of the two routes: a walk up and down the street, and a run straight through the crowd and back.</summary>
        public const float Walk = 60f, Dash = 16f;
        public const float Fov = 60f, Near = 0.3f;
        /// <summary>The eight moments of the walk both sides take pictures at, in seconds.</summary>
        public static readonly float[] Moments = { 2f, 9f, 16f, 23f, 31f, 38f, 46f, 54f };

        // ---- the light, the same on both sides (linear unless it says sRGB)
        /// <summary>The way the sunlight travels, its colour (sRGB) and Unity's intensity.</summary>
        public static readonly float[] SunWay = { 0.7784f, -0.4384f, 0.4494f }, SunColour = { 1f, 0.9f, 0.76f };
        public const float SunIntensity = 2f, ShadowFar = 120f, ShadowSplit = 30f;
        public const int ShadowMap = 2048;
        /// <summary>One flat colour from everywhere, and the empty sky (sRGB). No fog, no bounced light.</summary>
        public static readonly float[] Ambient = { 0.50f, 0.53f, 0.60f }, SkyColour = { 0.55f, 0.62f, 0.72f };
        /// <summary>The clips of poses.bytes, in the order <see cref="Fighter.Clip"/> means.</summary>
        public static readonly string[] Clips = { "idle", "walk", "run", "sprint", "jump", "sword", "hit_front", "hit_left", "hit_heavy", "death" };
        const int Idle = 0, WalkClip = 1, Run = 2, Sprint = 3, Jump = 4, Sword = 5;
        enum Skill { None, Shots, Blades, Nova, Flames, Blessing }

        public readonly Fighter[] Fighters;
        public readonly Spark[] Sparks = new Spark[MostSparks];
        public readonly Light[] Lights = new Light[MostLights];
        public readonly Quad[] Quads = new Quad[MostQuads];
        public int SparkCount, LightCount, QuadCount;
        public View Camera;

        // the street: from here, this way, this long, this far to each side
        const float StartX = -342f, StartZ = 162f, Turn = 10f * Rad, Long = 100f, Half = 13f, Rad = MathF.PI / 180f;
        static readonly float AlongX = MathF.Cos(Turn), AlongZ = MathF.Sin(Turn);

        const int Stops = 4;
        struct Leg { public float X, Z, Yaw, Aim, Leave, Arrive, End, Reach; public int Clip, Does; public Skill Casts; }      // Leave from the last stop, Arrive, then act until End
        readonly Leg[] _legs;
        readonly float[] _offset;
        readonly string[] _names;

        /// <summary>With the cap on: how many players' effects are drawn in full, and how many more in a third of the pieces.</summary>
        public const int InFull = 16, InPart = 48;
        const float OutOfView = 1e6f;
        readonly int[] _order;
        readonly float[] _score;
        int _every = 1;
        readonly float[] _lamps, _far = new float[MostSparks];
        readonly float[] _height;
        readonly int _wide, _deep;
        readonly float _x0, _z0, _cell;

        struct Letter { public float L, T, R, B, X, Y, Step; }
        readonly Letter[] _letters = new Letter[95];
        readonly float _letterSize;
        public readonly byte[] Sheet;
        public readonly int SheetWidth, SheetHeight;

        /// <param name="ground">city_ground.bytes.</param>
        /// <param name="letters">letters.bin: the letters' places and one grey picture, top row first.</param>
        /// <param name="lamps">The street lamps of city_plan.json: x, y, z of each in turn.</param>
        public StreetCrowd(byte[] ground, byte[] letters, float[] lamps, int people = Count)
        {
            People = people;
            Fighters = new Fighter[people]; _legs = new Leg[people * Stops]; _offset = new float[people]; _names = new string[people]; _order = new int[people]; _score = new float[people];
            _lamps = lamps;
            using (var r = new BinaryReader(new MemoryStream(ground)))
            {
                _wide = r.ReadInt32(); _deep = r.ReadInt32();
                _x0 = r.ReadSingle(); _z0 = r.ReadSingle(); _cell = r.ReadSingle();
                _height = new float[_wide * _deep];
                for (int i = 0; i < _height.Length; i++) _height[i] = r.ReadSingle();
            }
            using (var r = new BinaryReader(new MemoryStream(letters)))
            {
                r.ReadInt32();
                SheetWidth = r.ReadInt32(); SheetHeight = r.ReadInt32(); _letterSize = r.ReadInt32(); r.ReadInt32();
                for (int i = 0; i < _letters.Length; i++)
                    _letters[i] = new Letter { L = r.ReadSingle(), T = r.ReadSingle(), R = r.ReadSingle(), B = r.ReadSingle(), X = r.ReadSingle(), Y = r.ReadSingle(), Step = r.ReadSingle() };
                Sheet = r.ReadBytes(SheetWidth * SheetHeight);
            }
            string[] first = { "Ash", "Bram", "Corvin", "Dusk", "Ember", "Frost", "Grim", "Hollow" }, last = { "ward", "blade", "helm", "song", "fall" };
            for (int i = 0; i < People; i++)
            {
                _names[i] = first[i % 8] + last[i / 8 % 5] + (i / 40 > 0 ? " " + (i / 40 + 1) : "");
                Plan(i);
            }
        }

        // ---- who goes where

        static float Chance(int a, int b) { uint h = (uint)a * 374761393u + (uint)b * 668265263u + 1274126177u; h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16; h *= 2246822519u; h ^= h >> 13; return (h & 0xffffff) / 16777216f; }
        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Yaw(float dx, float dz) => MathF.Atan2(dx, dz) / Rad;

        void Place(float along, float side, out float x, out float z) { x = StartX + AlongX * along - AlongZ * side; z = StartZ + AlongZ * along + AlongX * side; }

        // a player goes round four spots near its own part of the street; at each it stands about or casts one of five skills again and again
        void Plan(int i)
        {
            float home = 4f + (Long - 8f) * ((i * 0.618034f) % 1f), side = (Chance(i, 1) * 2f - 1f) * (Half - 3f), clock = 0f;
            for (int s = 0; s < Stops; s++)
            {
                ref var l = ref _legs[i * Stops + s];
                float a = (s + Chance(i, 10 + s) * 0.7f) * MathF.PI * 0.5f, far = 4f + 5f * Chance(i, 20 + s);
                Place(Clamp(home + MathF.Cos(a) * far, 1f, Long - 1f), Clamp(side + MathF.Sin(a) * far, -Half, Half), out l.X, out l.Z);
            }
            for (int s = 0; s < Stops; s++)
            {
                ref var l = ref _legs[i * Stops + s];
                ref var before = ref _legs[i * Stops + (s + Stops - 1) % Stops];
                float dx = l.X - before.X, dz = l.Z - before.Z, way = MathF.Sqrt(dx * dx + dz * dz);
                float pace = Chance(i, 30 + s);
                l.Yaw = Yaw(dx, dz);
                l.Clip = pace < 0.4f ? WalkClip : pace < 0.75f ? Run : Sprint;
                l.Leave = clock;
                l.Arrive = clock += way / (l.Clip == WalkClip ? 1.7f : l.Clip == Run ? 4.8f : 7f);
                // at a stop some only stand about; most press their buttons
                float what = Chance(i, 40 + s);
                l.Casts = what < 0.12f ? Skill.None : (Skill)(1 + (i + s * 2) % 5);
                l.Does = l.Casts == Skill.Blades ? Sword : l.Casts == Skill.None && what < 0.04f ? Jump : Idle;
                l.End = clock += l.Does == Jump ? 2.4f : l.Does == Sword ? 2.4f : 3.5f + 3f * Chance(i, 45 + s);
                l.Aim = l.Yaw + (Chance(i, 50 + s) - 0.5f) * 120f;
                l.Reach = 9f + 16f * Chance(i, 60 + s);
            }
            _offset[i] = Chance(i, 2) * clock;
        }

        public float Ground(float x, float z)
        {
            float u = Clamp((x - _x0) / _cell, 0f, _wide - 1.001f), v = Clamp((z - _z0) / _cell, 0f, _deep - 1.001f);
            int i = (int)u, j = (int)v, n = j * _wide + i;
            u -= i; v -= j;
            return Mix(Mix(_height[n], _height[n + 1], u), Mix(_height[n + _wide], _height[n + _wide + 1], u), v);
        }

        /// <summary>Works out the whole moment.</summary>
        /// <param name="dash">The camera runs straight through the crowd instead of walking.</param>
        /// <param name="capped">Effects in full only for the few players that matter most to this camera (near, and where it looks), a third of
        /// the pieces for the next ones, a twelfth, larger, for the rest, and none out of view. Otherwise everybody's in full.</param>
        public void At(float time, bool dash = false, bool capped = false)
        {
            SparkCount = LightCount = QuadCount = 0;
            Look(time, dash);
            for (int i = 0; i < People; i++) Move(i, time);
            Rank();        // names and bars go by it too
            for (int n = 0; n < People && !Bare; n++)
            {
                if (capped && _score[n] >= OutOfView) break;
                _every = !capped || n < InFull ? 1 : n < InFull + InPart ? 3 : 12;
                Effects(_order[n], time);
            }
            Lamps();
            // far to near, by the distance along the view
            for (int i = 0; i < SparkCount; i++) { ref var s = ref Sparks[i]; _far[i] = -((s.X - Camera.X) * Camera.LookX + (s.Y - Camera.Y) * Camera.LookY + (s.Z - Camera.Z) * Camera.LookZ); }
            Array.Sort(_far, Sparks, 0, SparkCount);
            Interface(time);
        }

        void Look(float time, bool dash)
        {
            float t = time / (dash ? Dash : Walk); t -= MathF.Floor(t);
            bool back = t >= 0.5f;                                               // the second half looks the other way
            float u = back ? 2f - t * 2f : t * 2f;
            Place(dash ? 2f + (Long - 4f) * u : 6f + (Long - 12f) * u, dash ? 3f * MathF.Sin(t * 25f) : 5f * MathF.Sin(t * MathF.PI * 6f), out float x, out float z);
            float a = Turn + (back ? MathF.PI : 0f) + (dash ? 0.15f : 0.5f) * MathF.Sin(t * MathF.PI * 10f);
            float x1 = MathF.Cos(a), z1 = MathF.Sin(a), n = 1f / MathF.Sqrt(1f + 0.05f * 0.05f);
            Camera = new View { X = x, Y = Ground(x, z) + (dash ? 1.8f : 2.4f), Z = z, LookX = x1 * n, LookY = -0.05f * n, LookZ = z1 * n, Fov = Fov };
        }

        // the street lamps the picture can show: in front, or close enough behind to reach in
        void Lamps()
        {
            const float Range = 14f;
            for (int i = 0; i + 2 < _lamps.Length && LightCount < MostLights; i += 3)
            {
                float dx = _lamps[i] - Camera.X, dy = _lamps[i + 1] - Camera.Y, dz = _lamps[i + 2] - Camera.Z, ahead = dx * Camera.LookX + dy * Camera.LookY + dz * Camera.LookZ;
                if (ahead < -Range || ahead > 220f) continue;
                float side = MathF.Abs(dx * Camera.LookZ - dz * Camera.LookX);     // a 60 degree view of a wide picture reaches 1.03 m aside per metre
                if (side > MathF.Max(ahead, 0f) * 1.03f + Range * 1.44f) continue;
                Lights[LightCount++] = new Light { X = _lamps[i], Y = _lamps[i + 1], Z = _lamps[i + 2], Range = Range, R = 14f, G = 14f * 0.4770f, B = 14f * 0.1470f };
            }
        }

        void Move(int i, float time)
        {
            float whole = _legs[i * Stops + Stops - 1].End, clock = time + _offset[i];
            clock -= MathF.Floor(clock / whole) * whole;
            int s = 0;
            while (s < Stops - 1 && clock >= _legs[i * Stops + s].End) s++;
            ref var l = ref _legs[i * Stops + s];
            ref var before = ref _legs[i * Stops + (s + Stops - 1) % Stops];
            const float Fade = 0.18f, Swing = 0.3f;
            var f = new Fighter { From = -1, Fade = 1f };
            if (clock < l.Arrive)
            {
                float since = clock - l.Leave, t = since / (l.Arrive - l.Leave);
                f.X = Mix(before.X, l.X, t); f.Z = Mix(before.Z, l.Z, t);
                f.Clip = l.Clip; f.Time = clock;
                f.Yaw = TurnTo(before.Aim, l.Yaw, since / Swing);
                if (since < Fade) { f.From = before.Does; f.FromTime = before.End - before.Arrive + since; f.Fade = since / Fade; }
            }
            else
            {
                float since = clock - l.Arrive;
                f.X = l.X; f.Z = l.Z;
                f.Clip = l.Does; f.Time = since;
                f.Yaw = TurnTo(l.Yaw, l.Aim, since / Swing);
                if (since < Fade) { f.From = l.Clip; f.FromTime = clock; f.Fade = since / Fade; }
            }
            f.Y = Ground(f.X, f.Z);
            Fighters[i] = f;
        }

        // who matters most to this camera: near ones first, and twice as far counts the same in the middle of the picture as at its side
        void Rank()
        {
            for (int i = 0; i < People; i++)
            {
                float dx = Fighters[i].X - Camera.X, dz = Fighters[i].Z - Camera.Z, far = MathF.Sqrt(dx * dx + dz * dz), ahead = (dx * Camera.LookX + dz * Camera.LookZ) / MathF.Max(far, 0.01f);
                _order[i] = i;
                _score[i] = far < 6f ? far : ahead < 0.55f ? OutOfView : far * (3f - 2f * ahead);
            }
            Array.Sort(_score, _order);
        }

        /// <summary>Leaves the effects out: somebody else draws them, told by <see cref="Casts"/>.</summary>
        public bool Bare;

        /// <summary>Every cast that began after from and up to: skill (1 shot, 2 blow, 3 nova, 4 flames, 5 blessing), when, whether a shot is a blue bolt, from where, to where, and the ground there.</summary>
        public void Casts(double from, double to, Action<int, double, bool, System.Numerics.Vector3, System.Numerics.Vector3, float> cast)
        {
            for (int i = 0; i < People; i++)
            {
                float whole = _legs[i * Stops + Stops - 1].End;
                for (int k = 0; k < Stops; k++)
                {
                    ref var l = ref _legs[i * Stops + k];
                    if (l.Casts == Skill.None) continue;
                    float first = l.Casts == Skill.Shots ? 0.35f : l.Casts == Skill.Blades ? 0.7f : 0.25f, every = l.Casts == Skill.Shots ? 0.25f : 1.2f, long_ = l.End - l.Arrive;
                    int most = l.Casts == Skill.Blades ? 1 : l.Casts == Skill.Shots ? (int)((long_ - first) / every) : (int)MathF.Ceiling((long_ - first) / every);
                    // when this stop was last reached, and the times before that may still matter
                    double reached = Math.Floor((to + _offset[i] - l.Arrive) / whole) * whole + l.Arrive - _offset[i];
                    for (double at = reached; at + long_ > from; at -= whole)
                        for (int n = 0; n < most; n++)
                        {
                            double start = at + first + n * every;
                            if (start <= from || start > to) continue;
                            float sin = MathF.Sin(l.Aim * Rad), cos = MathF.Cos(l.Aim * Rad), ground = Ground(l.X, l.Z);
                            var here = new System.Numerics.Vector3(l.X, ground, l.Z);
                            if (l.Casts != Skill.Shots) { cast((int)l.Casts, start, false, here, here + new System.Numerics.Vector3(sin, 0, cos), ground); continue; }
                            float up = (Chance(i * 256 + k * 64 + n, 3) - 0.6f) * 0.06f, hx = l.X + sin * (0.8f + l.Reach), hz = l.Z + cos * (0.8f + l.Reach), floor = Ground(hx, hz);
                            cast(1, start, i % 6 == 0, new(l.X + sin * 0.8f, ground + 1.42f, l.Z + cos * 0.8f), new(hx, MathF.Max(ground + 1.42f + up * l.Reach, floor + 0.05f), hz), MathF.Min(floor, ground));
                        }
                }
            }
        }

        void Effects(int i, float time)
        {
            float whole = _legs[i * Stops + Stops - 1].End, clock = time + _offset[i];
            clock -= MathF.Floor(clock / whole) * whole;
            // a skill goes on glowing and smoking after its caster has left
            for (int k = 0; k < Stops; k++)
            {
                ref var v = ref _legs[i * Stops + k];
                float since = clock - v.Arrive, long_ = v.End - v.Arrive;
                if (since < 0f) since += whole;
                if (v.Casts == Skill.None || since > long_ + 1.6f) continue;
                if (v.Casts == Skill.Shots) Shots(i, k, since, long_);
                else if (v.Casts == Skill.Blades) Blows(i, k, since);
                else Cast(i, k, since, long_);
            }
            // one in three has a blessing that never ends
            if (i % 3 == 0)
                for (int p = 0; p < 8; p++)
                {
                    float a = time * 1.6f + p * 0.785f, h = 0.4f + 1.5f * ((time * 0.35f + p * 0.37f) % 1f);
                    Add(p, Fighters[i].X + MathF.Cos(a) * 0.75f, Fighters[i].Y + h, Fighters[i].Z + MathF.Sin(a) * 0.75f, 0.045f, 0f, 0f, 0f, 1f, i % 2 == 0 ? 2.4f : 0.5f, 1.6f, i % 2 == 0 ? 0.4f : 2.8f, 0f);
                }
        }

        static float TurnTo(float from, float to, float t)
        {
            float d = (to - from) % 360f;
            if (d > 180f) d -= 360f; else if (d < -180f) d += 360f;
            t = Clamp(t, 0f, 1f);
            return from + d * t * t * (3f - 2f * t);
        }

        // ---- shots, sparks and smoke

        /// <param name="piece">Its number within its effect: with the cap on, only every third or twelfth is drawn, larger to make up for it. -1: always drawn as it is.</param>
        void Add(int piece, float x, float y, float z, float size, float dx, float dy, float dz, float soft, float r, float g, float b, float a)
        {
            if (SparkCount == MostSparks || piece > 0 && piece % _every != 0) return;
            if (piece >= 0 && _every > 1 && dx == 0f && dy == 0f && dz == 0f)
            {
                float k = _every == 3 ? 1f : 0.8f;
                size *= _every == 3 ? 1.5f : 2.4f; r *= k; g *= k; b *= k; a = MathF.Min(a * k, 0.9f);
            }
            else if (_every > 1 && piece >= 0 && dy == 0f) { dx *= 3f; dz *= 3f; }          // a ring of dashes stays a ring
            Sparks[SparkCount++] = new Spark { X = x, Y = y, Z = z, Size = size, DX = dx, DY = dy, DZ = dz, Soft = soft, R = r, G = g, B = b, A = a };
        }

        // a shot every quarter of a second, each a streak, a flash, a puff and a burst where it lands
        void Shots(int i, int s, float since, float long_)
        {
            ref var l = ref _legs[i * Stops + s];
            const float First = 0.35f, Every = 0.25f, Speed = 90f, Puff = 1.1f, Burst = 0.55f;
            float sin = MathF.Sin(l.Aim * Rad), cos = MathF.Cos(l.Aim * Rad), ground = Ground(l.X, l.Z);
            float x = l.X + sin * 0.8f, y = ground + 1.42f, z = l.Z + cos * 0.8f;
            // some fire blue bolts, the others powder
            bool magic = i % 6 == 0;
            int shots = (int)((long_ - First) / Every), oldest = Math.Max(0, (int)((since - First - 2f) / Every));
            for (int n = oldest; n < shots; n++)
            {
                float age = since - First - n * Every;
                if (age < 0f) return;
                int seed = i * 256 + s * 64 + n;
                float up = (Chance(seed, 3) - 0.6f) * 0.06f, reach = l.Reach, fly = reach / Speed;
                float hx = x + sin * reach, hy = y + up * reach, hz = z + cos * reach, floor = Ground(hx, hz);
                if (hy < floor + 0.05f) hy = floor + 0.05f;
                if (age < fly)
                {
                    float a = age * Speed, tail = MathF.Min(a, 3.5f), k = magic ? 1.6f : 1f;
                    float px = x + sin * a, py = Mix(y, hy, a / reach), pz = z + cos * a;
                    if (magic) Add(-1, px, py, pz, 0.028f * k, -sin * tail, 0f, -cos * tail, 0.5f, 1.2f, 3.2f, 9f, 0f);
                    else Add(-1, px, py, pz, 0.028f, -sin * tail, 0f, -cos * tail, 0.5f, 9f, 5.5f, 2f, 0f);
                }
                if (age < 0.07f)
                {
                    float k = 1f - age / 0.07f;
                    Add(-1, x, y, z, 0.22f, 0f, 0f, 0f, 1f, magic ? 2f * k : 12f * k, magic ? 5f * k : 7f * k, magic ? 14f * k : 2.5f * k, 0f);
                    Shine(x, y + 0.1f, z, 7f, magic ? 1.5f : 9f, magic ? 4f : 5f, magic ? 11f : 1.8f, k);
                }
                if (age < Puff)
                {
                    float t = age / Puff, thick = 0.16f * (1f - t) * (1f - t), grow = 0.12f + 0.55f * MathF.Sqrt(t);
                    for (int p = 0; p < 2; p++)
                        Add(p, x + sin * (0.2f + p * 0.35f + t * 0.5f) + (Chance(seed, 4 + p) - 0.5f) * 0.3f * t, y + 0.5f * t, z + cos * (0.2f + p * 0.35f + t * 0.5f), grow, 0f, 0f, 0f, 1f, 0.42f * thick, 0.41f * thick, 0.40f * thick, thick);
                }
                float hit = age - fly;
                if (hit < 0f) continue;
                if (hit < Burst)
                {
                    float k = 1f - hit / Burst;
                    for (int p = 0; p < 9; p++)
                    {
                        float a = Chance(seed, 10 + p) * 6.283f, v = 1.5f + 4.5f * Chance(seed, 20 + p), rise = 1f + 4f * Chance(seed, 30 + p);
                        float vx = MathF.Cos(a) * v - sin * 1.5f, vz = MathF.Sin(a) * v - cos * 1.5f, vy = rise - 9.8f * hit;
                        float py = hy + rise * hit - 4.9f * hit * hit;
                        if (py < floor) continue;
                        Add(p, hx + vx * hit, py, hz + vz * hit, 0.012f, -vx * 0.035f, -vy * 0.035f, -vz * 0.035f, 0.4f, magic ? 0.8f * k : 8f * k, magic ? 3f * k : 4f * k, magic ? 8f * k : 1f * k, 0f);
                    }
                }
                if (hit < 1.4f)
                {
                    float t = hit / 1.4f, thick = 0.3f * (1f - t) * (1f - t);
                    for (int p = 0; p < 3; p++)
                        Add(p, hx + (Chance(seed, 40 + p) - 0.5f) * (0.4f + t), hy + 0.1f + (0.2f + 0.4f * Chance(seed, 43 + p)) * t, hz + (Chance(seed, 46 + p) - 0.5f) * (0.4f + t), 0.15f + 0.5f * MathF.Sqrt(t), 0f, 0f, 0f, 1f, 0.36f * thick, 0.33f * thick, 0.29f * thick, thick);
                }
            }
        }

        // the sword's arc as a fan of streaks, and sparks where it lands
        void Blows(int i, int s, float since)
        {
            ref var l = ref _legs[i * Stops + s];
            float ground = Ground(l.X, l.Z), yaw = l.Aim * Rad;
            const float Start = 0.7f, Sweep = 0.22f, Linger = 0.2f;
            for (int p = 0; p < 14; p++)
            {
                float age = since - Start - Sweep * p / 14f;
                if (age < 0f || age > Linger) continue;
                float a = yaw - 1.2f + 2.4f * p / 14f, b = a + 2.4f / 14f, k = 1f - age / Linger, h = ground + 1.55f - 0.7f * p / 14f;
                float x = l.X + MathF.Sin(a) * 1.35f, z = l.Z + MathF.Cos(a) * 1.35f;
                Add(-1, x, h, z, 0.09f, l.X + MathF.Sin(b) * 1.35f - x, -0.05f, l.Z + MathF.Cos(b) * 1.35f - z, 0.8f, 1.2f * k, 1.7f * k, 2.4f * k, 0f);
            }
            float hit = since - Start - Sweep;
            if (hit < 0f || hit > 0.6f) return;
            float fx = l.X + MathF.Sin(yaw) * 1.3f, fz = l.Z + MathF.Cos(yaw) * 1.3f, left = 1f - hit / 0.6f;
            for (int p = 0; p < 16; p++)
            {
                int seed = i * 64 + s * 8 + 7;
                float a = Chance(seed, 10 + p) * 6.283f, v = 1f + 4f * Chance(seed, 30 + p), rise = 0.5f + 3.5f * Chance(seed, 50 + p), vy = rise - 9.8f * hit, y = ground + 1.15f + rise * hit - 4.9f * hit * hit;
                if (y < ground) continue;
                float vx = MathF.Cos(a) * v, vz = MathF.Sin(a) * v;
                Add(p, fx + vx * hit, y, fz + vz * hit, 0.012f, -vx * 0.04f, -vy * 0.04f, -vz * 0.04f, 0.4f, 9f * left, 5f * left, 1.6f * left, 0f);
            }
        }

        // the three skills cast on the spot, once every 1.2 seconds: a ring of frost, a column of fire, a circle of light
        void Cast(int i, int s, float since, float long_)
        {
            ref var l = ref _legs[i * Stops + s];
            const float First = 0.25f, Every = 1.2f, Life = 1.3f;
            float ground = Ground(l.X, l.Z);
            for (int n = 0; First + n * Every < long_; n++)
            {
                float age = since - First - n * Every;
                if (age < 0f) return;
                if (age > Life) continue;
                float t = age / Life, left = 1f - t, soft = left * left;
                int seed = i * 256 + s * 64 + 200 + n;
                if (l.Casts == Skill.Nova)
                {
                    float wide = 0.6f + 3.2f * MathF.Sqrt(t);
                    for (int p = 0; p < 36; p++)
                    {
                        float a = p * 0.17453f + Chance(seed, p) * 0.12f, x = l.X + MathF.Cos(a) * wide, z = l.Z + MathF.Sin(a) * wide, h = 0.15f + 0.5f * Chance(seed, 40 + p) * MathF.Sin(t * MathF.PI);
                        Add(p, x, ground + h, z, 0.03f, -MathF.Cos(a) * 0.5f, 0.12f, -MathF.Sin(a) * 0.5f, 0.6f, 1.2f * soft, 3.4f * soft, 7f * soft, 0f);
                        if (p % 2 == 0) Add(p / 2, x, ground + 0.25f, z, 0.35f + 0.5f * t, 0f, 0f, 0f, 1f, 0.32f * soft * 0.35f, 0.42f * soft * 0.35f, 0.55f * soft * 0.35f, 0.35f * soft);
                    }
                    Add(-1, l.X, ground + 0.5f, l.Z, 1.6f, 0f, 0f, 0f, 1f, 0.5f * soft, 1.3f * soft, 2.6f * soft, 0f);
                    if (age < 0.4f) Shine(l.X, ground + 0.8f, l.Z, 7f, 2f, 5f, 11f, 1f - age / 0.4f);
                }
                else if (l.Casts == Skill.Flames)
                {
                    for (int p = 0; p < 30; p++)
                    {
                        float born = Chance(seed, p) * 0.5f, u = (t - born) / 0.5f;
                        if (u < 0f || u > 1f) continue;
                        float a = Chance(seed, 40 + p) * 6.283f + u * 2.5f, r = 0.9f * (0.35f + 0.65f * Chance(seed, 80 + p)), k = MathF.Sin(u * MathF.PI);
                        Add(p, l.X + MathF.Cos(a) * r, ground + 0.2f + u * 2.3f, l.Z + MathF.Sin(a) * r, 0.22f + 0.25f * u, 0f, 0f, 0f, 1f, 2.6f * k, 1.05f * k * (1f - 0.6f * u), 0.25f * k * (1f - u), 0.35f * k);
                        if (p % 3 == 0) Add(p / 3, l.X + MathF.Cos(a) * r, ground + 1.8f + u * 1.6f, l.Z + MathF.Sin(a) * r, 0.4f + 0.5f * u, 0f, 0f, 0f, 1f, 0.05f * k, 0.045f * k, 0.04f * k, 0.3f * k);
                    }
                    Shine(l.X, ground + 1.2f, l.Z, 7f, 9f, 4f, 1.2f, MathF.Sin(t * MathF.PI));
                }
                else
                {
                    for (int p = 0; p < 40; p++)
                    {
                        float a = p * 0.15708f + age * 1.5f, r = 1.5f, u = (Chance(seed, p) + t) % 1f, k = MathF.Sin(t * MathF.PI);
                        if (p % 2 == 0) Add(p / 2, l.X + MathF.Cos(a) * r, ground + 0.06f, l.Z + MathF.Sin(a) * r, 0.05f, -MathF.Sin(a) * 0.45f, 0f, MathF.Cos(a) * 0.45f, 0.8f, 3f * k, 2.4f * k, 0.8f * k, 0f);
                        else Add(p / 2, l.X + MathF.Cos(a * 3f) * r * 0.7f, ground + 2.2f * u, l.Z + MathF.Sin(a * 3f) * r * 0.7f, 0.05f, 0f, -0.25f, 0f, 1f, 2.4f * k * (1f - u), 2f * k * (1f - u), 0.7f * k * (1f - u), 0f);
                    }
                    for (int p = 0; p < 4; p++) Add(p, l.X, ground + 0.4f + 0.5f * p, l.Z, 0.95f, 0f, 0f, 0f, 1f, 0.45f * soft, 0.38f * soft, 0.14f * soft, 0f);
                }
            }
        }

        void Shine(float x, float y, float z, float range, float r, float g, float b, float k)
        {
            if (LightCount < 24) Lights[LightCount++] = new Light { X = x, Y = y, Z = z, Range = range, R = r * k, G = g * k, B = b * k };
        }

        // ---- the interface

        public void Box(float x, float y, float w, float h, float r, float g, float b, float a)
        {
            if (QuadCount < MostQuads) Quads[QuadCount++] = new Quad { Left = x, Top = y, Right = x + w, Bottom = y + h, U0 = -1f, U1 = -1f, R = r, G = g, B = b, A = a };
        }

        float Glyph(char ch, float x, float y, float k, float r, float g, float b, float a)
        {
            ref var l = ref _letters[ch < 32 || ch > 126 ? 0 : ch - 32];
            if (ch != ' ')
                for (int pass = 0; pass < 2 && QuadCount < MostQuads; pass++)
                {
                    float d = pass == 0 ? 1.5f : 0f, ink = pass;          // a dark copy underneath, then the letter
                    Quads[QuadCount++] = new Quad
                    {
                        Left = x + l.X * k + d, Top = y + l.Y * k + d, Right = x + (l.X + l.R - l.L) * k + d, Bottom = y + (l.Y + l.B - l.T) * k + d,
                        U0 = l.L / SheetWidth, V0 = l.T / SheetHeight, U1 = l.R / SheetWidth, V1 = l.B / SheetHeight, R = r * ink, G = g * ink, B = b * ink, A = pass == 0 ? a * 0.6f : a,
                    };
                }
            return l.Step * k;
        }

        public void Text(string s, float x, float y, float size, float r, float g, float b, float a, bool middle = false)
        {
            float k = size / _letterSize;
            if (middle) { float w = 0f; for (int i = 0; i < s.Length; i++) w += _letters[s[i] < 32 || s[i] > 126 ? 0 : s[i] - 32].Step * k; x -= w * 0.5f; }
            for (int i = 0; i < s.Length; i++) x += Glyph(s[i], x, y, k, r, g, b, a);
        }

        void Number(int n, float x, float y, float size, float r, float g, float b, float a)
        {
            int ten = 1;
            while (n / ten >= 10) ten *= 10;
            for (; ten > 0; ten /= 10) x += Glyph((char)('0' + n / ten % 10), x, y, size / _letterSize, r, g, b, a);
        }

        static readonly string[] Keys = { "1", "2", "3", "4", "5", "Q", "E", "R", "F", "C", "V", "X" };
        static readonly string[] Chat =
        {
            "[Guild] Corvinward: bank side is clear", "[Guild] Emberhelm: more coming from the bridge", "Dusksong blesses Grimfall", "Frostblade waves at Hollowward",
            "[Party] Ashblade: healing in three", "You gain 240 experience", "[Trade] Bramhelm: selling iron plate, two gold",
        };

        void Interface(float time)
        {
            var c = Camera;
            // the camera's axes, as both engines build them: look, then level
            float len = MathF.Sqrt(c.LookX * c.LookX + c.LookY * c.LookY + c.LookZ * c.LookZ), ax = c.LookX / len, ay = c.LookY / len, az = c.LookZ / len;
            float flat = MathF.Sqrt(ax * ax + az * az), rx = az / flat, rz = -ax / flat, ux = ay * rz, uy = az * rx - ax * rz, uz = -ay * rx, tall = 1f / MathF.Tan(c.Fov * Rad * 0.5f);
            // a name and a health bar over the thirty that matter most, within 40 m
            for (int n = 0; n < Math.Min(30, People); n++)
            {
                int i = _order[n];
                ref var f = ref Fighters[i];
                float dx = f.X - c.X, dy = f.Y + 2.15f - c.Y, dz = f.Z - c.Z, far = dx * ax + dy * ay + dz * az;
                if (far < 1f || far > 40f) continue;
                float x = 960f + (dx * rx + dz * rz) * tall / far * 540f, y = 540f - (dx * ux + dy * uy + dz * uz) * tall / far * 540f;
                if (x < -100f || x > 2020f || y < -40f || y > 1100f) continue;
                float near = Clamp(1.5f - far / 30f, 0.25f, 1f), wide = 46f + 34f * near, health = 0.35f + 0.65f * Chance(i, 70), size = 11f + 8f * near;
                bool foe = i % 2 == 0;
                Text(_names[i], x, y - size - 9f, size, foe ? 1f : 0.65f, foe ? 0.62f : 0.9f, foe ? 0.5f : 1f, near, true);
                Box(x - wide * 0.5f - 1f, y - 7f, wide + 2f, 7f, 0f, 0f, 0f, 0.6f * near);
                Box(x - wide * 0.5f, y - 6f, wide * health, 5f, foe ? 0.85f : 0.3f, foe ? 0.2f : 0.75f, foe ? 0.15f : 0.4f, near);
                float t = time * 0.7f + Chance(i, 71) * 3f; t -= MathF.Floor(t / 3f) * 3f;           // a heal floats up over a few
                if (t < 1f && i % 5 == 0) Number(80 + (int)(Chance(i, 72) * 900f), x + 24f, y - 30f - 50f * t, 16f + 10f * near, 0.5f, 1f, 0.45f, (1f - t) * near);
            }
            // own health and mana, target, hotbar
            Box(560f, 948f, 300f, 26f, 0f, 0f, 0f, 0.65f); Box(562f, 950f, 236f, 22f, 0.72f, 0.12f, 0.1f, 1f); Text("1184 / 1500", 710f, 952f, 17f, 1f, 1f, 1f, 1f, true);
            Box(1060f, 948f, 300f, 26f, 0f, 0f, 0f, 0.65f); Box(1062f, 950f, 180f, 22f, 0.15f, 0.35f, 0.8f, 1f); Text("610 / 1000", 1210f, 952f, 17f, 1f, 1f, 1f, 1f, true);
            Box(780f, 40f, 360f, 54f, 0.05f, 0.05f, 0.07f, 0.7f); Text("Hollowfall 3", 960f, 44f, 20f, 1f, 0.75f, 0.6f, 1f, true); Box(790f, 72f, 340f, 14f, 0f, 0f, 0f, 0.7f); Box(790f, 72f, 212f, 14f, 0.8f, 0.18f, 0.12f, 1f);
            for (int k = 0; k < Keys.Length; k++)
            {
                float x = 564f + k * 66.5f, wait = time * (0.12f + 0.05f * (k % 4)) + k * 0.37f; wait -= MathF.Floor(wait);
                Box(x, 984f, 60f, 60f, 0f, 0f, 0f, 0.75f);
                Box(x + 3f, 987f, 54f, 54f, 0.25f + 0.5f * Chance(k, 80), 0.2f + 0.4f * Chance(k, 81), 0.2f + 0.5f * Chance(k, 82), 1f);
                Box(x + 14f, 998f, 32f, 32f, 1f, 1f, 1f, 0.14f);
                if (wait < 0.6f) Box(x + 3f, 987f, 54f, 54f * (1f - wait / 0.6f), 0f, 0f, 0f, 0.6f);
                Text(Keys[k], x + 7f, 988f, 16f, 1f, 1f, 1f, 1f);
            }
            // chat
            Box(24f, 838f, 470f, 206f, 0f, 0f, 0f, 0.4f);
            for (int k = 0; k < Chat.Length; k++) Text(Chat[k], 34f, 846f + k * 27f, 17f, k < 2 ? 0.5f : 0.92f, k < 2 ? 0.95f : 0.9f, k < 2 ? 0.55f : 0.85f, 1f);
            // map: everybody within 60 m
            Box(1656f, 24f, 240f, 240f, 0f, 0f, 0f, 0.55f);
            for (int i = 0; i < People; i++)
            {
                float dx = Fighters[i].X - c.X, dz = Fighters[i].Z - c.Z;
                if (MathF.Abs(dx) > 58f || MathF.Abs(dz) > 58f) continue;
                bool foe = i % 2 == 0;
                Box(1776f + dx * 2f - 2f, 144f - dz * 2f - 2f, 4f, 4f, foe ? 1f : 0.4f, foe ? 0.35f : 0.8f, foe ? 0.25f : 1f, 1f);
            }
            Box(1773f, 141f, 6f, 6f, 1f, 1f, 1f, 1f);
            Box(958f, 534f, 4f, 12f, 1f, 1f, 1f, 0.8f); Box(954f, 538f, 12f, 4f, 1f, 1f, 1f, 0.8f);
        }
    }
}
