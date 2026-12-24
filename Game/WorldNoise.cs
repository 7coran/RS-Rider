using System.Numerics;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// What the world sounds like as one rides through it: Content/world/NAME.sounds beside the map says what sounds where and at which hour (the format is explained
/// at its top). Loops come from their places and fade with the way there, single sounds come when their time is up and somebody is near enough. Everything is
/// looked through four times a second, never in every frame, and only a handful sounds at once.
/// </summary>
sealed class WorldNoise
{
    enum Kind : byte { Air, Wild, Loop, Bank, Once, Far }
    /// <summary>One line of the file.</summary>
    sealed class Place
    {
        public required string Name; public Kind Kind; public Vector3[] At = []; public float Near, Heard, Loud, From, To; public int Times = 1; public float Apart;
        /// <summary>A bit for every hour it sounds at.</summary>
        public int Hours; public bool Folk, Clock, Asked;
        /// <summary>How loud it is now and should be, and where it is heard from.</summary>
        public float Now, Want; public Vector3 There;
        /// <summary>Seconds until the next single sound.</summary>
        public float Next;
    }

    /// <summary>Loops that may sound together; the engine has twenty, and the bike, the work and the fight want some.</summary>
    const int Loops = 11;
    /// <summary>Seconds between two looks at everything, and at the least between two single sounds, so that a busy corner never rattles; and what is too soft to be worth it.</summary>
    const float Tick = 0.25f, Breath = 0.45f, Faint = 0.025f;

    readonly SoundEngine _sound; readonly Play _play; readonly Place[] _all, _loops, _singles; float _tick, _breath, _alive = 1, _hush = 1, _rain; double _clock; uint _dice = 88172645;
    public Hour? At; public bool? Wet;

    public WorldNoise(SoundEngine sound, Play play)
    {
        (_sound, _play, _clock) = (sound, play, play.Time); string file = play.Roads.RouteFile[..^".routes".Length] + ".sounds";
        _all = File.Exists(file) ? Read(file) : []; _loops = [.. _all.Where(p => p.Kind <= Kind.Bank)]; _singles = [.. _all.Where(p => p.Kind > Kind.Bank)];
        foreach (var p in _singles) p.Next = Between(0, p.To);
    }

    // ---- the file

    Place[] Read(string file)
    {
        var all = new List<Place>(); int n = 0;
        foreach (string line in File.ReadLines(file))
        {
            n++; if (line.Length == 0 || line[0] == '#') continue;
            var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); int i = 2;
            float Number() => i < w.Length && float.TryParse(w[i++], out float x) ? x : throw new InvalidDataException($"{file}, line {n}: a number is missing");
            (float, float) Span() { var s = i < w.Length ? w[i++].Split('-') : []; return s.Length == 2 && float.TryParse(s[0], out float a) && float.TryParse(s[1], out float b) && a <= b ? (a, b) : throw new InvalidDataException($"{file}, line {n}: 6-14 is missing"); }
            Vector3 There() { float x = Number(); return OnGround(x, Number()); }
            var p = new Place { Name = w.Length > 2 ? w[1] : "", Kind = Enum.TryParse<Kind>(w[0], true, out var kind) ? kind : throw new InvalidDataException($"{file}, line {n}: what is {w[0]}?") };
            if (!_sound.Has(p.Name)) Console.Error.WriteLine($"{file}, line {n}: there is no sound {p.Name}");
            switch (kind)
            {
                case Kind.Air: p.At = [There()]; p.Near = Number(); p.Heard = p.Near + Number(); p.Loud = Number(); break;
                case Kind.Wild: (p.From, p.To, p.Loud) = (Number(), Number(), Number()); break;
                case Kind.Loop: p.At = [There()]; (p.Near, p.Heard, p.Loud) = (Number(), Number(), Number()); break;
                case Kind.Bank: (p.Near, p.Heard, p.Loud) = (Number(), Number(), Number()); var bends = new List<Vector3>(); while (i + 1 < w.Length && float.TryParse(w[i], out _)) bends.Add(There()); p.At = [.. bends]; break;
                // here Near is how far around the place, and From to To the seconds between two
                case Kind.Once: p.At = [There()]; (p.Near, p.Loud) = (Number(), Number()); if (w.Length > i && float.TryParse(w[i], out float full)) { (p.Clock, p.From, p.To) = (true, full, full); i++; } else (p.From, p.To) = Span(); break;
                // and here the depth goes from Near to Heard, and how far away it is stands in At
                case Kind.Far: (p.Near, p.Heard, p.Loud) = (Number(), Number(), Number()); var (a, b) = Span(); p.At = [new(a, b, 0)]; (p.From, p.To) = Span(); break;
            }
            float up = 1.5f;
            for (; i < w.Length; i++)
                if (w[i] == "folk") p.Folk = true;
                else if (w[i] == "up") { i++; up = Number(); i--; }
                else if (w[i] == "times" && i + 1 < w.Length && w[i + 1].Split('/') is [var many, var apart]) { (p.Times, p.Apart) = (int.Parse(many), float.Parse(apart)); i++; }
                else if (Enum.TryParse<Hour>(w[i], true, out var hour)) p.Hours |= 1 << (int)hour;
                else throw new InvalidDataException($"{file}, line {n}: what is {w[i]}?");
            if (p.Hours == 0) p.Hours = ~0; if (kind is Kind.Loop or Kind.Bank or Kind.Once) for (int k = 0; k < p.At.Length; k++) p.At[k].Y += up;
            all.Add(p);
        }
        return [.. all];
    }

    /// <summary>As high as the road nearest to it.</summary>
    Vector3 OnGround(float x, float z)
    {
        float near = float.MaxValue, y = 0; foreach (var road in _play.Roads.All) foreach (var p in road.Points) if ((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) is var d && d < near) (near, y) = (d, p.Y);
        return new(x, y, z);
    }

    // ---- the game

    /// <param name="loud">How loud the world may be now: the player's setting, and less while somebody speaks.</param>
    /// <param name="hushed">The first page is open: the world goes on behind it, softly and without surprises.</param>
    public void Frame(Vector3 ear, float loud, float dt, bool hushed)
    {
        // the town hums less the fewer pedal: when the legs stop, its people hold their breath
        bool moves = _play.Now.Cadence > 1 || _play.Speed > 0.5f || _play.Game.Doing != Rules.Doing.Riding;
        _alive = Ease(_alive, moves ? 1 : 0.25f, dt / 1.5f); _hush = Ease(_hush, hushed ? 0.5f : 1, dt / 1.5f);
        if ((_tick -= dt) <= 0) { _tick += Tick; if (_tick < 0) _tick = Tick; Look(ear, loud, hushed); }
        // as slowly as the clouds draw in (Look)
        if ((_rain = Ease(_rain, Wet is { } wet ? wet ? 1 : 0 : _play.Sky.Rain, dt / 12)) > 0 && loud > 0) _sound.Bed("RainOpen", 0.55f * _rain * loud * _hush);
        foreach (var p in _loops)
        {
            p.Now = Ease(p.Now, p.Want, dt / 1.2f); if (p.Now < 0.002f || loud <= 0) continue;
            float now = p.Now * loud * _hush * (p.Folk ? _alive : 1);
            if (p.Kind <= Kind.Wild) _sound.Bed(p.Name, now);
            else { if (p.Kind == Kind.Bank) p.There = Closest(p.At, ear); _sound.Place(p.Name, p.There, now, Around(p, ear), 0, p.Kind == Kind.Bank); }
        }
    }

    /// <summary>Four times a second: what sounds here, how loud, and whose turn it is.</summary>
    void Look(Vector3 ear, float loud, bool hushed)
    {
        int hour = 1 << (int)(At ?? Daytime.Now(_play)); float deep = ear.Z - _play.Roads.WildFrom;
        foreach (var p in _loops)
        {
            p.Want = 0; if ((p.Hours & hour) == 0) continue;
            if (p.Kind == Kind.Wild) { p.Want = p.Loud * Smooth((deep - p.From) / (p.To - p.From)); continue; }
            if (p.Kind == Kind.Bank) p.There = Closest(p.At, ear); else p.There = p.At[0];
            float far = Vector3.Distance(p.There with { Y = ear.Y }, ear);
            if (!p.Asked && far < p.Heard + 25) Ask(p);
            p.Want = p.Loud * (p.Kind == Kind.Air ? Smooth((p.Heard - far) / (p.Heard - p.Near)) : Hearing.Gain(far, p.Near, p.Heard));
        }
        // two circles of one air are one air, and only the loudest loops get to sound
        foreach (var p in _loops) if (p.Kind <= Kind.Wild && p.Want > 0) foreach (var o in _loops) if (o != p && o.Kind <= Kind.Wild && o.Want > 0 && o.Name == p.Name) { if (o.Want > p.Want) p.Want = 0; else o.Want = 0; }
        for (int many = 0; ; many++)
        {
            Place? best = null; foreach (var p in _loops) if (p.Want > 0.003f && (best == null || p.Want > best.Want)) best = p;
            if (best == null) break;
            // put aside with its sign turned round until all have been counted
            best.Want = many < Loops ? -best.Want : 0;
        }
        foreach (var p in _loops) p.Want = MathF.Abs(p.Want) is > 0.003f and var w ? w : 0;

        _breath -= Tick; double before = _clock; _clock = _play.Time; if (hushed || loud <= 0) return;
        Place? turn = null;
        foreach (var p in _singles)
        {
            if ((p.Hours & hour) == 0) continue;
            var spec = SoundSheet.Get(p.Name); float carries = spec.Heard, chance = 1;
            if (p.Kind == Kind.Far) { chance = Smooth((deep - p.Near) / (p.Heard - p.Near)); if (chance <= 0) continue; }
            else
            {
                float far = Vector3.Distance(p.At[0], ear); if (!p.Asked && far < carries + 30) Ask(p); 
                // what would hardly be heard doesn't take its turn away from what is near
                if (!p.Clock && Hearing.Gain(far, spec.Near, carries) * spec.Loud * p.Loud < Faint) continue;
                if (p.Clock) { if (Math.Floor(before / p.From) < Math.Floor(_clock / p.From) && far < carries) Sound(p, p.At[0], loud); continue; }
            }
            if (!p.Asked) Ask(p);
            p.Next -= Tick * (0.35f + 0.65f * chance) * (p.Folk ? _alive : 1); if (p.Next <= 0 && (turn == null || p.Next < turn.Next)) turn = p;
        }
        if (turn == null || _breath > 0) return;
        turn.Next = Between(turn.From, turn.To); _breath = Breath + Between(0, 0.5f);
        float round = Between(0, MathF.Tau); var way = new Vector3(MathF.Sin(round), 0, MathF.Cos(round));
        if (turn.Kind == Kind.Far) Sound(turn, ear + way * Between(turn.At[0].X, turn.At[0].Y) + Vector3.UnitY * 3, loud * Smooth((deep - turn.Near) / (turn.Heard - turn.Near)));
        else Sound(turn, turn.At[0] + way * (turn.Near * MathF.Sqrt(Between(0, 1))), loud * (turn.Folk ? 0.4f + 0.6f * _alive : 1));
    }

    void Sound(Place p, Vector3 at, float loud) { for (int i = 0; i < p.Times; i++) _sound.At(p.Name, at, p.Loud * loud, 1, i * p.Apart, matters: 0.3f); }
    /// <summary>Read from disk before somebody is there, on other threads.</summary>
    void Ask(Place p) { p.Asked = true; foreach (var o in _all) if (o.Name == p.Name) o.Asked = true; _ = _sound.Load([p.Name]); }

    /// <summary>In the middle of it it is all around, from outside it has a side.</summary>
    static float Around(Place p, Vector3 ear) => 0.12f + 0.68f * Smooth(1.5f - Vector3.Distance(p.There with { Y = ear.Y }, ear) / MathF.Max(p.Near, 1));
    static Vector3 Closest(Vector3[] line, Vector3 to)
    {
        var best = line[0]; float near = float.MaxValue;
        for (int i = 0; i + 1 < line.Length; i++) { var along = line[i + 1] - line[i]; var at = line[i] + along * Math.Clamp(Vector3.Dot(to - line[i], along) / along.LengthSquared(), 0, 1); float d = Vector3.DistanceSquared(at, to); if (d < near) (near, best) = (d, at); }
        return best;
    }
    static float Ease(float now, float want, float by) => now < want ? MathF.Min(want, now + by) : MathF.Max(want, now - by);
    static float Smooth(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    /// <summary>Chance of its own, the same in every run: no clock on the wall has a say.</summary>
    float Between(float a, float b) { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return a + (b - a) * ((_dice >> 8) * (1f / (1 << 24))); }
}
