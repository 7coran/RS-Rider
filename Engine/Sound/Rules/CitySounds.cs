using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Sapien.World;

namespace Sapien.Sound
{
    /// <summary>When something in the city is heard. Each is a curve over the day (<see cref="CityClock.Open"/>).</summary>
    public enum CityHours : byte { Always, Work, Market, Tavern, Day, Night, Service, Practice }

    /// <summary>What lies over a whole part of the city and comes from everywhere at once.</summary>
    public enum CityAir : byte { Town, People, Night, Harbour, Garden, High, Count }

    /// <summary>The city's time of day, the same for everybody: it is worked out from the server's clock.</summary>
    public struct CityClock
    {
        /// <summary>The hour it starts at, and stays at while <see cref="DayMinutes"/> is 0.</summary>
        public float StartHour;
        /// <summary>Real minutes for a day and a night; 0 = the sun stands still.</summary>
        public float DayMinutes;

        /// <summary>With a sun that stands still the bells still tell real time: a quarter every five minutes.</summary>
        const float StillQuarter = 300f;

        public readonly float Hour(double seconds) =>
            DayMinutes <= 0f ? StartHour : (float)((StartHour + seconds / 60.0 / DayMinutes * 24.0) % 24.0);

        /// <summary>Quarter hours since the start: one more, and the bells speak.</summary>
        public readonly long Quarter(double seconds) =>
            DayMinutes <= 0f ? (long)Math.Floor(seconds / StillQuarter) : (long)Math.Floor((StartHour + seconds / 60.0 / DayMinutes * 24.0) * 4.0);

        /// <summary>How much is going on, 0 to 1. Everything opens and closes over a while, never all at once.</summary>
        public static float Open(CityHours hours, float hour) => hours switch
        {
            CityHours.Work => Between(hour, 6f, 7f, 18f, 19.5f),
            CityHours.Market => Between(hour, 6f, 9f, 16f, 19f),
            CityHours.Tavern => 0.3f * Between(hour, 10f, 12f, 17f, 18f) + Between(hour + (hour < 6f ? 24f : 0f), 17f, 20f, 24f, 26.5f),
            CityHours.Day => Between(hour, 5f, 8f, 18.5f, 21.5f),
            CityHours.Night => 1f - Between(hour, 5f, 6.5f, 19.5f, 22f),
            CityHours.Service => Math.Max(Between(hour, 5.8f, 6f, 6.8f, 7f), Math.Max(Between(hour, 11.8f, 12f, 12.8f, 13f), Between(hour, 17.8f, 18f, 19f, 19.3f))),
            CityHours.Practice => Math.Max(Between(hour, 9f, 9.2f, 11f, 11.2f), Between(hour, 14f, 14.2f, 16.5f, 16.7f)),
            _ => 1f,
        };

        /// <summary>The same for a place with hours of its own.</summary>
        public static float Open(in CityVoice v, float hour)
        {
            float open = Open(v.Hours, hour);
            if (v.To - v.From is <= 0f or >= 24f) return open;
            if (hour < v.From - 0.3f) hour += 24f;
            return open * Between(hour, v.From - 0.3f, v.From + 0.3f, v.To - 0.3f, v.To + 0.3f);
        }

        static float Between(float h, float from, float full, float until, float shut) => Math.Min(CitySounds.Smooth(from, full, h), 1f - CitySounds.Smooth(until, shut, h));
    }

    /// <summary>One spot that has a sound of its own: a loop, things heard from it now and then, or both.</summary>
    public struct CityVoice
    {
        public Vector3 At;
        public string? Bed, Single;
        public CityHours Hours;
        /// <summary>Hours of its own on top of that; To may pass 24. Both 0: none.</summary>
        public float From, To;
        /// <summary>The loop is at full loudness within <see cref="Near"/> metres and gone at <see cref="Heard"/>.</summary>
        public float Near, Heard, Loud;
        /// <summary>Seconds between two of its single sounds.</summary>
        public float Soonest, Latest;
        /// <summary>Behind doors: dull until the listener is in there too.</summary>
        public bool Inside;
        /// <summary>Metres around <see cref="At"/> that count as in there.</summary>
        public float Room;
    }

    /// <summary>
    /// What the city sounds like from where somebody stands, worked out from the city file alone: a forge is heard
    /// because there is a smith's house, not because somebody placed a sound. <see cref="CityBeds"/> plays it.
    /// </summary>
    public sealed class CitySounds
    {
        /// <summary>No place of the city is heard further than this: only the districts around the listener are looked at.</summary>
        public const float Reach = 128f;
        /// <summary>Loops from places at the same time.</summary>
        public const int Slots = 6;
        const float Look = 0.25f, FadeIn = 0.8f, FadeOut = 0.5f, RiverReach = 96f, FieldCell = 32f, WaterCell = 8f;

        /// <summary>A loudspeaker for one place's loop.</summary>
        public struct Slot
        {
            /// <summary>Index into <see cref="Voices"/>, or -1.</summary>
            public int Voice;
            public float Loud, Want;
            /// <summary>0 far away, 1 in the middle of it: then it comes from all around.</summary>
            public float Around;
            public bool Dull;
        }

        /// <summary>A single sound to play now, by its name in the SoundSheet.</summary>
        public struct Single { public string Name; public Vector3 At; public float Loud, Pitch; }

        public static readonly string[] AirBeds = { "AirTown", "AirPeople", "AirNight", "AirHarbour", "AirGarden", "AirHigh" };
        public const string RiverBed = "River";
        /// <summary>How loud the loops without a place are at most.</summary>
        static readonly float[] AirLoud = { 0.30f, 0.34f, 0.30f, 0.42f, 0.36f, 0.50f };
        const float RiverLoud = 0.50f;

        public readonly CityVoice[] Voices;
        public readonly Slot[] Playing = new Slot[Slots];
        /// <summary>Loudness of each <see cref="CityAir"/> now.</summary>
        public readonly float[] Air = new float[(int)CityAir.Count];
        /// <summary>Single sounds of this step; whoever plays them clears it by calling <see cref="Step"/> again.</summary>
        public readonly List<Single> Singles = new List<Single>(16);
        public float River { get; private set; }
        /// <summary>The nearest water.</summary>
        public Vector3 RiverAt { get; private set; }

        readonly Level _level;
        readonly Land _land;
        readonly bool _lived; // people and carts are there: none have to be made up
        readonly float[] _next; // when each voice makes its next single sound
        readonly List<int>?[] _near; // voices by area
        readonly bool[] _water;
        readonly int _waterX, _waterZ, _fieldX, _fieldZ;
        readonly float[] _harbour, _green, _people;
        readonly float[] _airWant = new float[(int)CityAir.Count];
        readonly int[] _best = new int[Slots];
        readonly float[] _bestLoud = new float[Slots];
        readonly float[] _nextStray = new float[Strays.Length];
        readonly List<(float at, Single what)> _waiting = new List<(float, Single)>(48);
        float _time, _look, _riverWant;
        long _quarter = long.MinValue;
        uint _dice = 0x5A91E11Fu;

        /// <summary>Reads the ground of the whole level: do it on another thread, while the city loads. The level stays open for the names.</summary>
        /// <param name="life">Its people and animals, when they are known: then sounds come from where they are.</param>
        public CitySounds(Level level, City.CityData? life = null)
        {
            if (level.DistrictSize < Reach) throw new InvalidDataException($"districts of {level.DistrictSize} m are smaller than what is heard ({Reach} m)");
            _level = level;
            var land = _land = new Land(level);
            Voices = Find(level, life).ToArray();
            _lived = life != null;
            _next = new float[Voices.Length];
            _near = new List<int>?[level.Head.Districts.Length];
            for (int i = 0; i < Voices.Length; i++)
            {
                int x = Math.Clamp(AreaX(Voices[i].At), 0, level.Head.DistrictsX - 1), z = Math.Clamp(AreaZ(Voices[i].At), 0, level.Head.DistrictsZ - 1);
                (_near[z * level.Head.DistrictsX + x] ??= new List<int>()).Add(i);
            }
            for (int i = 0; i < Slots; i++) Playing[i].Voice = -1;

            _waterX = (int)Math.Ceiling(land.Columns * land.Cell / WaterCell);
            _waterZ = (int)Math.Ceiling(land.Rows * land.Cell / WaterCell);
            _water = new bool[_waterX * _waterZ];
            _fieldX = (int)Math.Ceiling(land.Columns * land.Cell / FieldCell) + 1;
            _fieldZ = (int)Math.Ceiling(land.Rows * land.Cell / FieldCell) + 1;
            _harbour = new float[_fieldX * _fieldZ];
            _green = new float[_fieldX * _fieldZ];
            _people = new float[_fieldX * _fieldZ];
            for (int r = 0; r < land.Rows; r++)
                for (int c = 0; c < land.Columns; c++)
                {
                    Surface s = land.Surfaces[r * land.Columns + c];
                    float x = land.X + c * land.Cell, z = land.Z + r * land.Cell;
                    if (s == Surface.RiverBed) _water[(int)(r * land.Cell / WaterCell) * _waterX + (int)(c * land.Cell / WaterCell)] = true;
                    else if (s == Surface.Green) Spread(_green, x, z, 0.006f);
                    else if (s == Surface.Square) Spread(_people, x, z, 0.004f);
                    else if (s == Surface.Street) Spread(_people, x, z, 0.002f);
                }
            foreach (Prop p in level.Head.Props) if (p.Kind == "Tree") Spread(_green, p.At.X, p.At.Z, 0.12f);
            foreach (Building b in level.Head.Buildings)
            {
                bool wet = b.Kind == "Pier" || b.Ward == "Harbour" || b.Ward == "Fishers";
                if (wet) Spread(_harbour, b.At.X, b.At.Z, b.Kind == "Pier" ? 1f : 0.16f);
                if (b.Kind == "House") Spread(_people, b.At.X, b.At.Z, Busy(b.Ward));
            }
            foreach (float[] field in new[] { _harbour, _green, _people }) { Blur(field); Blur(field); }
        }

        /// <summary>How many people live in the street in front of a house there.</summary>
        static float Busy(string ward) => ward switch
        {
            "Merchants" => 0.16f, "Rookery" => 0.13f, "Hillfoot" => 0.10f, "Harbour" => 0.10f, "Weavers" => 0.09f, "Fishers" => 0.08f,
            "Foundry" => 0.07f, "Colleges" => 0.05f, "Eastgate" => 0.05f, "Garrison" => 0.04f, "Highgate" => 0.03f, _ => 0.02f,
        };

        // ------------------------------------------------------------------ who makes a sound

        static List<CityVoice> Find(Level level, City.CityData? life)
        {
            var all = new List<CityVoice>(600);
            foreach (Building b in level.Head.Buildings)
            {
                if (b.Kind != "House" && b.Kind != "Landmark" && b.Kind != "Pier" || !Trade(b.Type, out CityVoice v)) continue;
                float yaw = b.Yaw * (float)Math.PI / 180f;
                Vector3 front = new Vector3((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));
                v.Room = Math.Max(4f, Math.Min(b.Size.X, b.Size.Z) * 0.5f);
                // Behind doors it comes from the middle of the house, open trades sit at the front.
                v.At = v.Inside ? b.At + new Vector3(0f, 2f, 0f) : b.At + front * (b.Size.Z * 0.5f + 0.5f) + new Vector3(0f, 1.6f, 0f);
                v.Near = Math.Max(v.Near, v.Inside ? v.Room : 0f);
                v.Heard += v.Inside ? v.Room : 0f;
                all.Add(v);
            }
            int houses = all.Count;
            foreach (Place p in level.Head.Places)
                foreach (CityVoice v in Spot(p)) { CityVoice at = v; at.At = p.At + new Vector3(0f, 1.8f, 0f); all.Add(at); }
            if (life != null) CitySpots.Add(life, all, all.Count - houses);
            return all;
        }

        static CityVoice Make(string? bed, CityHours hours, float near, float heard, float loud, string? single = null, float soonest = 8f, float latest = 20f, bool inside = false) =>
            new CityVoice { Bed = bed, Hours = hours, Near = near, Heard = heard, Loud = loud, Single = single, Soonest = soonest, Latest = latest, Inside = inside };

        /// <summary>What a kind of building sounds like. The names are the ones Blender/city gives its houses.</summary>
        static bool Trade(string type, out CityVoice v)
        {
            v = type switch
            {
                "smithy" => Make("Forge", CityHours.Work, 5f, 60f, 0.65f, "Anvil", 3f, 9f),
                "forge hall" or "forge sheds" or "founders' hall" => Make("Forge", CityHours.Work, 5f, 55f, 0.60f, "Anvil", 3f, 10f),
                "armourer" => Make("Forge", CityHours.Work, 3f, 38f, 0.40f, "Anvil", 6f, 18f),
                "foundry" => Make("Foundry", CityHours.Always, 14f, 120f, 0.75f, "DropHammer", 5f, 11f),
                "furnace house" or "gasworks" => Make("Foundry", CityHours.Always, 8f, 70f, 0.50f, "DropHammer", 14f, 35f),
                "chimney works" or "brick kilns" => Make("Foundry", CityHours.Work, 6f, 55f, 0.38f),
                "tavern" or "soldiers' tavern" or "sailors' great inn" => Make("Tavern", CityHours.Tavern, 5f, 46f, 0.75f, inside: true),
                "sailors' inn" or "grand inn" or "coaching inn" or "inn" => Make("Tavern", CityHours.Tavern, 5f, 40f, 0.65f, inside: true),
                "covered market" or "rag market" or "markethall" or "shopping passage" => Make("Market", CityHours.Market, 8f, 60f, 0.55f),
                "fish sheds" => Make("Market", CityHours.Market, 6f, 45f, 0.42f, "Gull", 7f, 20f),
                "loom mill" or "weavers" => Make("Looms", CityHours.Work, 8f, 60f, 0.60f),
                "loom house" or "weavers' court" => Make("Looms", CityHours.Work, 4f, 38f, 0.45f),
                "shipyard" or "hull hall" or "drydock" or "works yard" => Make(null, CityHours.Work, 0f, 80f, 1f, "Mallet", 5f, 14f),
                "pattern shop" or "workshop court" or "sail loft" or "crane yard" => Make(null, CityHours.Work, 0f, 45f, 1f, "Sawing", 9f, 26f),
                "stables" or "cavalry stables" or "carriage house" or "carriage court" => Make(null, CityHours.Day, 0f, 40f, 1f, "Horse", 14f, 45f),
                "drill hall" or "barracks" or "barrack fort" => Make(null, CityHours.Day, 0f, 70f, 1f, "Blades", 6f, 18f),
                "arena" or "bearpit" => Make(null, CityHours.Day, 0f, 110f, 1f, "Cheer", 12f, 34f),
                "playhouse" => Make(null, CityHours.Tavern, 0f, 60f, 0.8f, "Cheer", 14f, 40f),
                "mill" or "fulling mill" => Make("MillWheel", CityHours.Always, 6f, 60f, 0.55f),
                "song school" => Make("Choir", CityHours.Practice, 4f, 46f, 0.55f, inside: true),
                "cathedral" => Make("Choir", CityHours.Service, 30f, 60f, 0.70f, inside: true),
                "church" or "college chapel" => Make("Choir", CityHours.Service, 8f, 44f, 0.60f, inside: true),
                "pier" => Make("Moored", CityHours.Always, 5f, 50f, 0.55f),
                _ => default,
            };
            return v.Bed != null || v.Single != null;
        }

        /// <summary>Squares and the like, by the names in the city plan.</summary>
        static IEnumerable<CityVoice> Spot(Place p)
        {
            switch (p.Name)
            {
                case "Great Market" when p.Kind == "Square": yield return Make("Market", CityHours.Market, 26f, 110f, 0.80f); break;
                case "Fish Market": yield return Make("Market", CityHours.Market, 16f, 80f, 0.62f, "Gull", 4f, 12f); break;
                case "Smithfield": yield return Make("Market", CityHours.Market, 14f, 70f, 0.48f, "Horse", 10f, 30f); break;
                case "Customs Square": yield return Make("Market", CityHours.Work, 10f, 60f, 0.40f, "Gull", 6f, 18f); break;
                case "Parade Ground": yield return Make(null, CityHours.Day, 0f, 80f, 1f, "Blades", 5f, 16f); break;
                case "Royal Pier": yield return Make("Moored", CityHours.Always, 8f, 60f, 0.60f, "Gull", 8f, 20f); break;
                case "Necropolis": yield return Make(null, CityHours.Day, 0f, 90f, 1f, "Crow", 7f, 20f); break;
                case "Abbey Ruins": yield return Make(null, CityHours.Always, 0f, 90f, 1f, "Crow", 12f, 35f); break;
                case "The Minster": yield return Make("Nave", CityHours.Always, 30f, 48f, 0.55f, inside: true); break;
                case "Quay Race Bridge": case "Round Race Bridge": yield return Make("Weir", CityHours.Always, 6f, 75f, 0.55f); break;
                case "Great Bridge": case "Middle Bridge": case "King's Bridge": yield return Make("Weir", CityHours.Always, 8f, 60f, 0.32f); break;
            }
        }

        /// <summary>Sounds with no place of their own: they come from somewhere around the listener.</summary>
        struct Stray
        {
            public string Name;
            public CityHours Hours;
            public float Soonest, Latest, From, To, Up;
            public CityAir With; // only where this is heard
        }

        static readonly Stray[] Strays =
        {
            new Stray { Name = "Gull", Hours = CityHours.Day, Soonest = 4f, Latest = 13f, From = 20f, To = 60f, Up = 14f, With = CityAir.Harbour },
            new Stray { Name = "Crow", Hours = CityHours.Day, Soonest = 14f, Latest = 45f, From = 25f, To = 70f, Up = 14f, With = CityAir.Town },
            new Stray { Name = "Pigeons", Hours = CityHours.Day, Soonest = 14f, Latest = 40f, From = 10f, To = 30f, Up = 4f, With = CityAir.People },
            new Stray { Name = "Cart", Hours = CityHours.Work, Soonest = 14f, Latest = 40f, From = 22f, To = 45f, Up = 0.5f, With = CityAir.People },
            new Stray { Name = "Shutter", Hours = CityHours.Always, Soonest = 14f, Latest = 45f, From = 10f, To = 35f, Up = 4f, With = CityAir.People },
            new Stray { Name = "Dog", Hours = CityHours.Always, Soonest = 30f, Latest = 90f, From = 35f, To = 75f, Up = 0.5f, With = CityAir.Town },
            new Stray { Name = "Owl", Hours = CityHours.Night, Soonest = 12f, Latest = 40f, From = 25f, To = 60f, Up = 8f, With = CityAir.Garden },
            new Stray { Name = "Gust", Hours = CityHours.Always, Soonest = 8f, Latest = 22f, From = 6f, To = 16f, Up = 2f, With = CityAir.High },
        };

        // ------------------------------------------------------------------ the bells

        struct Bell { public string Place; public float Up, Pitch, Late; }

        /// <summary>The Belfry gives the hour, the churches follow, each on its own clock and with its own bell.</summary>
        static readonly Bell[] Churches =
        {
            new Bell { Place = "St Brannoc by the Bridge", Up = 24f, Pitch = 1.12f, Late = 3.1f }, new Bell { Place = "St Osric", Up = 24f, Pitch = 0.94f, Late = 5.4f },
            new Bell { Place = "St Hild", Up = 24f, Pitch = 1.19f, Late = 2.2f }, new Bell { Place = "St Loy", Up = 24f, Pitch = 1f, Late = 6.7f },
            new Bell { Place = "St Petroc", Up = 24f, Pitch = 0.89f, Late = 4.3f }, new Bell { Place = "All Hallows", Up = 24f, Pitch = 1.06f, Late = 7.9f },
        };

        void Ring(float hour, long quarter)
        {
            int part = (int)(((quarter % 4) + 4) % 4);
            Place? belfry = _level.Place("Belfry top"), minster = _level.Place("The Minster");
            if (part != 0)
            {
                // with a day of two hours a quarter is a minute: only the half is struck
                if (_lived && part != 2) return;
                for (int i = 0; belfry != null && i < part; i++) Say("BellQuarter", belfry.At, 1f, i % 2 == 0 ? 1f : 0.89f, i * 1.3f);
                return;
            }
            int strokes = ((int)Math.Round(hour) + 11) % 12 + 1;
            // No more than six: a bell that strikes twelve holds up every other sound for half a minute.
            strokes = Math.Min(6, strokes);
            for (int i = 0; belfry != null && i < strokes; i++) Say("BellHour", belfry.At, 1f, 1f, i * 2.6f);
            for (int i = 0; minster != null && i < Math.Min(3, strokes); i++) Say("BellGreat", minster.At + new Vector3(0f, 45f, 0f), 1f, 1f, 9f + i * 4.2f);
            foreach (Bell b in Churches)
                if (_level.Place(b.Place) is { } at)
                    for (int i = 0; i < Math.Min(4, strokes); i++) Say("BellParish", at.At + new Vector3(0f, b.Up, 0f), 1f, b.Pitch, b.Late + i * 2.1f / b.Pitch);
        }

        // ------------------------------------------------------------------ every frame

        /// <param name="ear">Where the listener is.</param>
        /// <param name="hour">0 to 24.</param>
        /// <param name="quarter"><see cref="CityClock.Quarter"/>: the bells speak when it goes up.</param>
        /// <param name="closed">0 in the open, 1 with a roof and walls around (RoomEcho.Closed).</param>
        public void Step(float dt, Vector3 ear, float hour, long quarter, float closed)
        {
            Singles.Clear();
            _time += dt;
            if (_time >= _look)
            {
                bool first = _look == 0f;
                _look = _time + Look;
                Choose(ear, hour, closed);
                Cover(ear, hour, closed);
                Flow(ear, closed);
                if (first) for (int i = 0; i < _nextStray.Length; i++) _nextStray[i] = _time + Dice(1f, Strays[i].Latest * 0.6f);
                Happen(ear, hour);
            }
            if (_quarter != long.MinValue && quarter > _quarter) Ring(hour, quarter);
            _quarter = quarter;
            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                if (_waiting[i].at > _time) continue;
                Singles.Add(_waiting[i].what);
                _waiting[i] = _waiting[_waiting.Count - 1];
                _waiting.RemoveAt(_waiting.Count - 1);
            }

            for (int i = 0; i < Air.Length; i++) Air[i] = Toward(Air[i], _airWant[i], dt * 0.12f);
            River = Toward(River, _riverWant, dt * 0.25f);
            for (int i = 0; i < Slots; i++)
            {
                ref Slot s = ref Playing[i];
                if (s.Voice < 0) continue;
                s.Loud = Toward(s.Loud, s.Want, dt * (s.Want > s.Loud ? FadeIn : FadeOut) * 0.6f);
                if (s.Loud <= 0f && s.Want <= 0f) s.Voice = -1;
            }
        }

        float LoudOf(in CityVoice v, Vector3 ear, float hour, float closed, out bool dull)
        {
            float d = Vector3.Distance(ear, v.At);
            dull = v.Inside && !(closed > 0.5f && d < v.Room * 1.3f);
            if (d >= v.Heard) return 0f;
            float loud = v.Loud * CityClock.Open(in v, hour) * Hearing.Gain(d, v.Near, v.Heard);
            if (dull) return loud * (v.Bed == "Nave" ? 0f : 0.55f);
            return v.Inside ? loud : loud * (1f - 0.6f * closed);
        }

        /// <summary>The loudest few places get the loudspeakers; one that has one keeps it unless it is clearly beaten.</summary>
        void Choose(Vector3 ear, float hour, float closed)
        {
            for (int i = 0; i < Slots; i++) { _best[i] = -1; _bestLoud[i] = 0f; Playing[i].Want = 0f; }
            int ax = AreaX(ear), az = AreaZ(ear);
            for (int z = Math.Max(0, az - 1); z <= Math.Min(_level.Head.DistrictsZ - 1, az + 1); z++)
                for (int x = Math.Max(0, ax - 1); x <= Math.Min(_level.Head.DistrictsX - 1, ax + 1); x++)
                {
                    List<int>? here = _near[z * _level.Head.DistrictsX + x];
                    if (here == null) continue;
                    foreach (int v in here)
                    {
                        if (Voices[v].Bed == null) continue;
                        float loud = LoudOf(in Voices[v], ear, hour, closed, out _);
                        if (loud < 0.004f) continue;
                        float worth = SlotOf(v) >= 0 ? loud * 1.3f : loud;
                        for (int k = 0; k < Slots; k++)
                        {
                            if (worth <= _bestLoud[k]) continue;
                            for (int m = Slots - 1; m > k; m--) { _best[m] = _best[m - 1]; _bestLoud[m] = _bestLoud[m - 1]; }
                            _best[k] = v; _bestLoud[k] = worth;
                            break;
                        }
                    }
                }
            for (int k = 0; k < Slots; k++)
            {
                if (_best[k] < 0) continue;
                int s = SlotOf(_best[k]);
                for (int i = 0; s < 0 && i < Slots; i++) if (Playing[i].Voice < 0) { Playing[i].Voice = _best[k]; Playing[i].Loud = 0f; s = i; }
                if (s < 0) continue; // all still fading: next look
                ref CityVoice v = ref Voices[_best[k]];
                // The same loop from many doors at once would only be a louder loop.
                int same = 0;
                for (int j = 0; j < k; j++) if (_best[j] >= 0 && Voices[_best[j]].Bed == v.Bed) same++;
                Playing[s].Want = LoudOf(in v, ear, hour, closed, out Playing[s].Dull) / (1f + 0.7f * same);
                Playing[s].Around = 1f - Smooth(v.Near * 0.4f, v.Near * 1.2f + 1f, Vector3.Distance(ear, v.At));
            }
        }

        int SlotOf(int voice)
        {
            for (int i = 0; i < Slots; i++) if (Playing[i].Voice == voice) return i;
            return -1;
        }

        void Cover(Vector3 ear, float hour, float closed)
        {
            float day = CityClock.Open(CityHours.Day, hour), night = CityClock.Open(CityHours.Night, hour);
            float up = ear.Y - Math.Max(_land.Water, _land.Ground(ear.X, ear.Z));
            float high = Math.Min(1f, Smooth(9f, 40f, up) + 0.35f * Smooth(34f, 50f, ear.Y));
            float open = 1f - 0.88f * closed, low = 1f - 0.75f * Smooth(12f, 45f, up);
            float harbour = Smooth(0.02f, 0.26f, At(_harbour, ear)), green = Smooth(0.04f, 0.5f, At(_green, ear)), people = Smooth(0.03f, 0.5f, At(_people, ear));
            _airWant[(int)CityAir.Town] = (0.35f + 0.65f * day) * (1f - 0.5f * harbour) * (1f - 0.4f * green) * (0.4f + 0.6f * low);
            _airWant[(int)CityAir.People] = people * day * low;
            _airWant[(int)CityAir.Night] = night * (0.6f + 0.4f * green) * low;
            _airWant[(int)CityAir.Harbour] = harbour * (0.45f + 0.55f * day) * low;
            _airWant[(int)CityAir.Garden] = green * day * low;
            _airWant[(int)CityAir.High] = high;
            for (int i = 0; i < _airWant.Length; i++) _airWant[i] *= AirLoud[i] * open;
        }

        /// <summary>The river is heard from its nearest edge, and more of it the more of it there is.</summary>
        void Flow(Vector3 ear, float closed)
        {
            int cx = (int)((ear.X - _land.X) / WaterCell), cz = (int)((ear.Z - _land.Z) / WaterCell), reach = (int)(RiverReach / WaterCell);
            float best = float.MaxValue;
            int wet = 0;
            for (int z = Math.Max(0, cz - reach); z <= Math.Min(_waterZ - 1, cz + reach); z++)
                for (int x = Math.Max(0, cx - reach); x <= Math.Min(_waterX - 1, cx + reach); x++)
                {
                    if (!_water[z * _waterX + x]) continue;
                    float dx = Math.Max(0f, Math.Abs(_land.X + (x + 0.5f) * WaterCell - ear.X) - WaterCell * 0.5f), dz = Math.Max(0f, Math.Abs(_land.Z + (z + 0.5f) * WaterCell - ear.Z) - WaterCell * 0.5f);
                    float far = dx * dx + dz * dz;
                    if (far < 48f * 48f) wet++;
                    if (far >= best) continue;
                    best = far;
                    RiverAt = new Vector3(_land.X + (x + 0.5f) * WaterCell, _land.Water, _land.Z + (z + 0.5f) * WaterCell);
                }
            float up = ear.Y - _land.Water;
            _riverWant = best > RiverReach * RiverReach ? 0f
                : RiverLoud * Hearing.Gain((float)Math.Sqrt(best + up * up * 0.5f), 7f, RiverReach) * (0.55f + 0.45f * Math.Min(1f, wet / 40f)) * (1f - 0.8f * closed);
        }

        /// <summary>Hammers, horses, gulls: the sounds that come now and then.</summary>
        void Happen(Vector3 ear, float hour)
        {
            int ax = AreaX(ear), az = AreaZ(ear);
            for (int z = Math.Max(0, az - 1); z <= Math.Min(_level.Head.DistrictsZ - 1, az + 1); z++)
                for (int x = Math.Max(0, ax - 1); x <= Math.Min(_level.Head.DistrictsX - 1, ax + 1); x++)
                {
                    List<int>? here = _near[z * _level.Head.DistrictsX + x];
                    if (here == null) continue;
                    foreach (int i in here)
                    {
                        ref CityVoice v = ref Voices[i];
                        if (v.Single == null || _time < _next[i] || Vector3.DistanceSquared(ear, v.At) > v.Heard * v.Heard) continue;
                        bool met = _next[i] > _time - 5f; // was in reach just now: otherwise they would all start at once
                        _next[i] = _time + Dice(met ? v.Soonest : 0.3f, met ? v.Latest : v.Soonest);
                        if (met && Dice(0f, 1f) < CityClock.Open(in v, hour)) Say(v.Single, v.At, v.Bed == null ? v.Loud : Math.Min(1f, v.Loud * 1.6f), 1f, 0f);
                    }
                }
            for (int i = 0; i < Strays.Length; i++)
            {
                ref Stray s = ref Strays[i];
                if (_time < _nextStray[i] || _lived && s.Name == "Cart") continue;
                _nextStray[i] = _time + Dice(s.Soonest, s.Latest);
                float share = _airWant[(int)s.With] / AirLoud[(int)s.With];
                // Owls sit in the green, where at night no garden is heard.
                if (s.With == CityAir.Garden) share = Smooth(0.04f, 0.5f, At(_green, ear));
                if (s.With == CityAir.Town) share = 1f; // birds and dogs are everywhere
                if (Dice(0f, 1f) > share * CityClock.Open(s.Hours, hour)) continue;
                double turn = Dice(0f, 6.2832f);
                float far = Dice(s.From, s.To), sx = ear.X + (float)Math.Cos(turn) * far, sz = ear.Z + (float)Math.Sin(turn) * far;
                float floor = Math.Max(_land.Water, _land.Ground(sx, sz));
                if (s.Name == "Cart" && _land.Surface(sx, sz) is not (Surface.Street or Surface.Square)) continue; // no road there
                Say(s.Name, new Vector3(sx, Math.Max(floor, s.With == CityAir.High ? ear.Y - 2f : floor) + s.Up, sz), 1f, 1f, 0f);
            }
        }

        /// <summary>Strokes to come wait here, not on a loudspeaker.</summary>
        void Say(string name, Vector3 at, float loud, float pitch, float after)
        {
            var s = new Single { Name = name, At = at, Loud = loud, Pitch = pitch };
            if (after <= 0f) Singles.Add(s);
            else _waiting.Add((_time + after, s));
        }

        // ------------------------------------------------------------------ helpers

        int AreaX(Vector3 p) => (int)MathF.Floor((p.X - _land.X) / _level.DistrictSize);
        int AreaZ(Vector3 p) => (int)MathF.Floor((p.Z - _land.Z) / _level.DistrictSize);

        /// <summary>The ground of the whole city and what it is, a few megabytes: levels keep only what is near in memory.</summary>
        sealed class Land
        {
            public readonly float X, Z, Cell, Water;
            public readonly int Columns, Rows;
            public readonly Surface[] Surfaces;
            readonly float[] _heights;

            public Land(Level level)
            {
                LevelHead h = level.Head;
                (X, Z, Cell, Water) = (h.X, h.Z, h.Cell, h.Water ?? float.MinValue);
                (Columns, Rows) = (h.DistrictsX * h.DistrictCells + 1, h.DistrictsZ * h.DistrictCells + 1);
                Surfaces = new Surface[Columns * Rows];
                _heights = new float[Columns * Rows];
                Parallel.For(0, h.Districts.Length, () => new District(), (i, _, d) =>
                {
                    level.Read(i, d);
                    int x = i % h.DistrictsX * h.DistrictCells, z = i / h.DistrictsX * h.DistrictCells;
                    // Neighbours share their edge: each writes only up to it.
                    int wide = Math.Min(d.Columns, h.DistrictCells);
                    for (int r = 0; r < Math.Min(d.Rows, h.DistrictCells); r++)
                    {
                        d.Heights.AsSpan(r * d.Columns, wide).CopyTo(_heights.AsSpan((z + r) * Columns + x));
                        d.Surfaces.AsSpan(r * d.Columns, wide).CopyTo(Surfaces.AsSpan((z + r) * Columns + x));
                    }
                    return d;
                }, _ => { });
            }

            int At(float x, float z) => Math.Clamp((int)((z - Z) / Cell + 0.5f), 0, Rows - 1) * Columns + Math.Clamp((int)((x - X) / Cell + 0.5f), 0, Columns - 1);
            public float Ground(float x, float z) => _heights[At(x, z)];
            public Surface Surface(float x, float z) => Surfaces[At(x, z)];
        }

        void Spread(float[] field, float x, float z, float much)
        {
            float u = (x - _land.X) / FieldCell, w = (z - _land.Z) / FieldCell;
            int cx = (int)Math.Floor(u), cz = (int)Math.Floor(w);
            if (cx < 0 || cz < 0 || cx >= _fieldX - 1 || cz >= _fieldZ - 1) return;
            u -= cx; w -= cz;
            field[cz * _fieldX + cx] += much * (1f - u) * (1f - w);
            field[cz * _fieldX + cx + 1] += much * u * (1f - w);
            field[(cz + 1) * _fieldX + cx] += much * (1f - u) * w;
            field[(cz + 1) * _fieldX + cx + 1] += much * u * w;
        }

        /// <summary>A sound does not end where a square of the map does.</summary>
        void Blur(float[] field)
        {
            var was = (float[])field.Clone();
            for (int z = 1; z < _fieldZ - 1; z++)
                for (int x = 1; x < _fieldX - 1; x++)
                {
                    int i = z * _fieldX + x;
                    field[i] = 0.25f * was[i] + 0.125f * (was[i - 1] + was[i + 1] + was[i - _fieldX] + was[i + _fieldX])
                        + 0.0625f * (was[i - _fieldX - 1] + was[i - _fieldX + 1] + was[i + _fieldX - 1] + was[i + _fieldX + 1]);
                }
        }

        float At(float[] field, Vector3 p)
        {
            float u = (p.X - _land.X) / FieldCell, w = (p.Z - _land.Z) / FieldCell;
            int cx = (int)Math.Floor(u), cz = (int)Math.Floor(w);
            if (cx < 0 || cz < 0 || cx >= _fieldX - 1 || cz >= _fieldZ - 1) return 0f;
            u -= cx; w -= cz;
            int i = cz * _fieldX + cx;
            return (field[i] * (1f - u) + field[i + 1] * u) * (1f - w) + (field[i + _fieldX] * (1f - u) + field[i + _fieldX + 1] * u) * w;
        }

        internal static float Smooth(float from, float to, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - from) / (to - from)));
            return t * t * (3f - 2f * t);
        }

        static float Toward(float now, float to, float by) => now < to ? Math.Min(to, now + by) : Math.Max(to, now - by);

        float Dice(float from, float to)
        {
            _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5;
            return from + (to - from) * ((_dice >> 8) / 16777216f);
        }
    }

    /// <summary>The city's air, river, trades and bells, from the time it is made until it is dropped.</summary>
    public sealed class CityBeds
    {
        readonly SoundEngine _sound;
        readonly CitySounds _city;
        /// <summary>How loud all of it is.</summary>
        public float Volume = 1f;
        /// <summary>The clock of light and people too.</summary>
        public CityClock Clock = new CityClock { StartHour = City.CityClock.FirstHour, DayMinutes = City.CityClock.MinutesPerDay };
        readonly CityTraffic? _traffic;

        CityBeds(SoundEngine sound, CitySounds city, CityTraffic? traffic) => (_sound, _city, _traffic) = (sound, city, traffic);

        /// <summary>On another thread, while the city loads.</summary>
        public static Task<CityBeds> Load(SoundEngine sound, Level level, City.CityData? life = null)
        {
            Task files = sound.Load(SoundSheet.City);
            return Task.Run(async () =>
            {
                var city = new CitySounds(level, life);
                await files;
                return new CityBeds(sound, city, life == null ? null : new CityTraffic(sound, life));
            });
        }

        /// <summary>Once a frame, after <see cref="SoundEngine.Frame"/>.</summary>
        /// <param name="seconds">The server's clock: everybody hears the same bell.</param>
        public void Frame(double seconds, float dt)
        {
            _city.Step(dt, _sound.Ear, Clock.Hour(seconds), Clock.Quarter(seconds), _sound.Room.Closed);
            for (int i = 0; i < _city.Air.Length; i++) if (_city.Air[i] > 0f) _sound.Bed(CitySounds.AirBeds[i], _city.Air[i] * Volume);
            if (_city.River > 0f) _sound.Place(CitySounds.RiverBed, _city.RiverAt, _city.River * Volume, 0.6f, 0f, true);
            foreach (ref readonly CitySounds.Slot s in _city.Playing.AsSpan())
            {
                if (s.Voice < 0 || s.Loud <= 0f) continue;
                ref readonly CityVoice v = ref _city.Voices[s.Voice];
                // Through a door it is dull; CitySounds has already made it quieter for that.
                float shut = s.Dull ? 1f : v.Inside || s.Around > 0.8f ? 0f : -1f;
                _sound.Place(v.Bed!, v.At, s.Loud * Volume / (s.Dull ? Hearing.WallGain(1f) : 1f), s.Around, shut);
            }
            _traffic?.Frame((int)(seconds * City.CityClock.TicksPerSecond), Volume, dt);
            foreach (CitySounds.Single s in _city.Singles) _sound.At(s.Name, s.At, s.Loud, s.Pitch);
        }
    }
}
