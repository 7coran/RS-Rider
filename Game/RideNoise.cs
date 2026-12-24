using Rider.Bike;
using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// The bike under the rider, or their feet, as they hear it: tyres on what really lies there, the wind, the chain while the legs turn it, the pawls while they rest, brakes, gears. It should be pleasant for an hour
/// and tell the speed without a look at the number. The trainer speaks one to four times a second, so nothing here follows it at once. Files: tools/sounds.py; how loud each is stands here.
/// </summary>
sealed class RideNoise(Play play, SoundEngine sound)
{
    public static readonly string[] Names = [.. StepSound.Names, "RollCobble", "GrainCobble", "RollEarth", "GrainEarth", "RollGrass", "GrainGrass", "RollWood", "RollSnow", "RollWet", "WindLow", "WindHigh", "ChainRun", "FreeSlow", "FreeWheel", "FreeFast", "BrakeRub", "Squeak", "Shift", "Thump", "Pebble", "Leaf", "Push"];
    enum Floor : byte { Cobble, Earth, Grass, Wood }
    /// <summary>Under the wheels: the loop of the frame, the loop of the rubber, and how loud both are at 25 km/h.</summary>
    static readonly (string Roll, float Low, string Grain, float High)[] s_floors = [("RollCobble", 0.30f, "GrainCobble", 0.15f), ("RollEarth", 0.23f, "GrainEarth", 0.13f), ("RollGrass", 0.24f, "GrainGrass", 0.10f), ("RollWood", 0.36f, "GrainCobble", 0.07f)];
    /// <summary>Turns of the wheel for a metre, and clicks of the hub for a turn.</summary>
    const float Turns = 1 / 2.1f, Pawls = 24;
    readonly float[] _on = new float[4]; readonly string[]? _under = Read(play.Roads); readonly Random _dice = new(5);
    float _speed, _air, _turn = 80, _chain, _push, _rub, _half, _thump = 5, _seldom = 30, _fast; int _gear;
    /// <summary>For trials: this lies everywhere.</summary>
    public Surface? Over;

    /// <summary>A line for each road, a letter for each metre of it, made by tools/under.py from the picture of the land. Without it, or for other roads than these, the rules' own two kinds are heard.</summary>
    static string[]? Read(Roads roads) { string file = Path.ChangeExtension(roads.RouteFile, ".under"); return File.Exists(file) && File.ReadAllLines(file) is var all && all.Length == roads.All.Length && all.All(l => l.Length > 0) ? all : null; }
    /// <summary>What the wheels are on, as it looks. The legs feel <see cref="Track.Under"/>, which knows only the city and the wild.</summary>
    public Surface Under()
    {
        if (Over is { } o) return o; var r = play.Riding; if (play.Routes is { Now: RouteRide.Stage.On, Track: { } t } && t.On(Lies.Mud, play.Routes.Metres) != null) return Surface.Mud;
        if (_under == null) return Track.Under(play.Roads, r.At); string line = _under[r.Road];
        return line[Math.Clamp((int)(r.Along / play.Roads.All[r.Road].Length * line.Length), 0, line.Length - 1)] switch { 'c' => Surface.Cobbles, 'g' => Surface.Grass, 'w' => Surface.Wood, _ => Surface.Dirt };
    }

    readonly StepSound _steps = new(play, (name, loud, pitch) => sound.Own(name, loud, pitch));

    /// <param name="feet">The feet that are seen, if any are.</param>
    /// <param name="loud">How loud this kind of sound may be now: what the rider set for the bike, and less while somebody speaks.</param>
    public void Frame(Strides? feet, float loud, float dt)
    {
        var now = play.Now; if (now.OnFoot) _steps.Frame(feet, Under(), loud);
        loud *= 1.33f; float Near(float a, float b, float s) => RideNoise.Near(a, b, dt / s);
        _speed = Near(_speed, play.Speed, 0.1f); float v = _speed, fast = v / 7;
        Wind(dt, loud, now.OnFoot);
        if (now.OnFoot) { _chain = _push = _rub = 0; return; }

        // tyres. Quicker is brighter and denser, not only louder: the rubber gains on the frame
        var floor = Under() switch { Surface.Cobbles or Surface.Paved => Floor.Cobble, Surface.Grass or Surface.Mud => Floor.Grass, Surface.Wood => Floor.Wood, _ => Floor.Earth };
        float pitch = Math.Clamp(MathF.Sqrt(fast), 0.55f, 1.5f), low = MathF.Min(MathF.Pow(fast, 1.1f), 1.9f), high = MathF.Min(MathF.Pow(fast, 1.6f), 2.4f);
        // snow lies over all of it, takes most of its voice and crunches; on a wet road the rubber hisses
        float snow = Snow(play.Sky), bare = 1 - 0.75f * snow;
        for (int i = 0; i < 4; i++)
        {
            _on[i] = Near(_on[i], i == (int)floor ? 1 : 0, 0.12f); if (_on[i] < 0.01f) continue; var f = s_floors[i]; float share = MathF.Sqrt(_on[i]) * loud * bare;
            Bed(f.Roll, f.Low * low * share, pitch); if (i != (int)Floor.Wood) Bed(f.Grain, f.High * high * MathF.Sqrt(MathF.Min(1, _on[i] + (i == 0 ? _on[3] * 0.4f : 0))) * loud * bare, pitch);
        }
        Bed("RollSnow", 0.45f * snow * low * loud, pitch); Bed("RollWet", 0.32f * play.Sky.Wet * (1 - snow) * (1 - 0.6f * _on[(int)Floor.Grass]) * high * loud, pitch);
        // a proud stone, now and then: the front wheel, then the back one
        if (v > 2.5f && (_thump -= v * dt) < 0)
        {
            _thump = 4 + 14 * _dice.NextSingle(); bool stones = floor is Floor.Cobble or Floor.Wood; float hard = _dice.NextSingle(); hard = (0.10f + 0.34f * hard * hard) * MathF.Min(1.3f, fast) * (stones ? 1 : 0.55f) * bare * loud;
            if (stones || floor == Floor.Earth) { float tone = 0.92f + 0.2f * _dice.NextSingle(); Own("Thump", hard, tone); Own("Thump", hard * 0.75f, tone * 0.93f, 1.05f / v); }
        }
        if (v > 3 && (_seldom -= v * dt) < 0) { _seldom = 60 + 220 * _dice.NextSingle(); if (floor is Floor.Earth or Floor.Grass) Own(floor == Floor.Grass || _dice.Next(3) == 0 ? "Leaf" : "Pebble", (0.10f + 0.12f * _dice.NextSingle()) * bare * loud); }

        // the chain, or the hub instead of it. Without a sensor for cadence the legs still turn somehow
        bool legs = now.Pedalling && now.Cadence is 0 or > 12; if (legs) _turn = Near(_turn, now.Cadence > 0 ? now.Cadence : 80, 0.22f);
        _chain = Near(_chain, legs ? 1 : 0, legs ? 0.12f : 0.18f); _push = Near(_push, legs ? now.Push : 0, 0.25f); float force = Math.Clamp(_push, 0, 2);
        Bed("ChainRun", _chain * (0.035f + 0.085f * MathF.Pow(force, 0.8f)) * MathF.Min(1, _turn / 60) * loud, Math.Clamp(_turn / 90, 0.3f, 1.6f));
        // once for every leg, when it is hard: Turned goes round once for both
        float half = MathF.Floor(play.Turned / MathF.PI); if (half != _half && force > 0.95f && legs) Own("Push", MathF.Min(0.26f, (force - 0.85f) * 0.28f) * loud, 0.9f + 0.12f * force); _half = half;

        float clicks = v * Turns * Pawls, free = (1 - _chain) * (1 - _chain) * Math.Clamp((v - 0.12f) * 3, 0, 1) * loud * 0.33f;
        if (free > 0.004f)
        {
            // three loops of the same clicks, all at the hub's pace, begin together and stay in step; the pitch of a click so moves by two octaves at most while its pace goes through seven
            float x = MathF.Log(MathF.Max(clicks, 1) / 6) / MathF.Log(4);
            sound.Bed("FreeSlow", free * Math.Clamp(1 - x, 0, 1), MathF.Max(0.2f, clicks / 6)); sound.Bed("FreeWheel", free * Math.Clamp(1 - MathF.Abs(x - 1), 0, 1), MathF.Max(0.05f, clicks / 24)); sound.Bed("FreeFast", free * Math.Clamp(x - 1, 0, 1), MathF.Max(0.0125f, clicks / 96));
        }

        _rub = Near(_rub, v > 0.15f ? now.Brake : 0, 0.1f); Bed("BrakeRub", 0.20f * _rub * MathF.Min(1, 0.25f + v / 7) * loud, Math.Clamp(0.55f + v / 14, 0.55f, 1.4f));
        if (now.Brake > 0.2f) { _fast = MathF.Max(_fast, v); if (_fast > 3 && v < 1.3f) { _fast = 0; Own("Squeak", 0.17f * loud, 0.95f + 0.1f * _dice.NextSingle()); } } else _fast = 0;
        // only gears that the game makes itself: a real derailleur is heard for real, and sooner
        if (now.Gear != _gear) { if (now.Gear > 0 && _gear > 0) Own("Shift", 0.38f * loud, now.Gear > _gear ? 1.05f : 0.95f); _gear = now.Gear; }
    }

    /// <summary>
    /// Measured at cyclists' ears wind grows by 35 dB from 16 to 97 km/h, hardly more than with the square of its speed. What counts is the air that comes against them: more of it into a headwind,
    /// less behind somebody's back.
    /// </summary>
    void Wind(float dt, float loud, bool feet)
    {
        float air = play.Speed, shelter = 0;
        if (play.Speed > 0.3f && play.Routes is { Now: RouteRide.Stage.On, Track: { } track } routes) { air = MathF.Max(0, air + track.Wind(routes.Metres, play.Riding.Ahead)); shelter = routes.Race?.Shelter ?? 0; }
        _air = Near(_air, air * (1 - 0.35f * shelter), dt / 0.35f); float x = _air / 11.1f;        // 1 at 40 km/h
        loud *= feet ? 0.7f : 1; float pitch = Math.Clamp(0.72f + 0.28f * x, 0.72f, 1.3f);
        Bed("WindLow", MathF.Min(0.42f * x * x, 0.75f) * loud, pitch); Bed("WindHigh", MathF.Min(0.26f * MathF.Pow(x, 2.6f), 0.55f) * loud, pitch);
    }

    /// <summary>How much of the way is under snow: a dusting is not heard yet.</summary>
    public static float Snow(Sky sky) { float x = Math.Clamp((sky.White - 0.2f) / 0.6f, 0, 1); return x * x * (3 - 2 * x); }
    static float Near(float a, float b, float x) => a + (b - a) * (1 - MathF.Exp(-x));
    /// <summary>What can't be heard takes no voice.</summary>
    void Bed(string name, float loud, float pitch) { if (loud > 0.003f) sound.Bed(name, loud, pitch); }
    void Own(string name, float loud, float pitch = 1, float after = 0) { if (loud > 0.003f) sound.Own(name, loud, pitch, after); }
}
