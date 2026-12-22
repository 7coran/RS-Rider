using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What a route puts into the world: bags to steer over, ghosts, the cart, and signs for what is only in the legs, so that nobody wonders why a flat road is hard.</summary>
sealed class RouteDolls(Scene scene, Dolls dolls, Ground land)
{
    static uint Tone(Scene s, float r, float g, float b, float shine = 0.1f) => s.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);
    readonly uint _gold = Tone(scene, 1f, 0.78f, 0.22f, 0.5f), _bag = Tone(scene, 0.55f, 0.36f, 0.20f), _mine = Tone(scene, 0.45f, 0.75f, 0.98f), _pacer = Tone(scene, 0.98f, 0.84f, 0.42f), _wood = Tone(scene, 0.42f, 0.29f, 0.18f), _ore = Tone(scene, 0.36f, 0.33f, 0.33f, 0.3f), _black = Tone(scene, 0.1f, 0.1f, 0.1f),
        _mud = Tone(scene, 0.25f, 0.16f, 0.09f, 0.05f), _air = Tone(scene, 0.92f, 0.95f, 0.97f);
    readonly uint[] _steep = [Tone(scene, 0.66f, 0.64f, 0.30f), Tone(scene, 0.86f, 0.64f, 0.22f), Tone(scene, 0.90f, 0.44f, 0.16f), Tone(scene, 0.84f, 0.20f, 0.14f)]; readonly uint _down = Tone(scene, 0.30f, 0.56f, 0.70f);

    Vector3 On(Vector3 at) => at with { Y = MathF.Max(at.Y, land.Height(at.X, at.Z)) + 0.08f };
    static float Yaw(Vector3 v) => MathF.Atan2(v.X, v.Z);

    public void Frame(Boxes b, Play p)
    {
        var r = p.Routes; float time = (float)p.Time; var ride = p.Riding;
        if (r.Now == RouteRide.Stage.ToStart) { var at = r.Track!.At(0).At; if (Vector3.Distance(at, ride.At) < 120) dolls.Beacon(b, at, time); }
        if (r.Now == RouteRide.Stage.Waits && r.Detour == null) { var at = r.Track!.At(r.Metres).At; if (Vector3.Distance(at, ride.At) < 120) dolls.Beacon(b, at, time); }
        if (r.Now != RouteRide.Stage.On || r.Track is not { } t || p.Game.Work != null) return;

        foreach (var f in r.Ahead(110))
        {
            var at = On(t.At(f.At, f.Across).At) + Vector3.UnitY * (0.55f + 0.08f * MathF.Sin(time * 3 + f.At)); var pose = Pose.Yaw(time * 90 + f.At * 40, at); bool coins = f.Item == "coins";
            b.Put(pose, new Vector3(0.34f, 0.36f, 0.34f), coins ? _gold : _bag); b.Put(pose with { At = at + Vector3.UnitY * 0.23f }, new(0.16f, 0.12f, 0.16f), coins ? _bag : _gold);
        }

        // arrows on the road wherever the legs climb or fall, closer together the steeper it is
        float step = 5; int first = (int)(r.Metres / step) + 1;
        for (int i = first; i < first + 14; i++)
        {
            float m = i * step; if (m >= t.Length) break;
            if (t.On(Lies.Mud, m) != null) for (int k = 0; k < 3; k++) { float a = MathF.Sin(i * 12.9f + k * 78.2f) * 1.9f; var (q, w) = t.At(m + k * 1.6f, a); b.Put(Pose.Yaw(i * 47 + k * 71, On(q)), new(0.9f + 0.5f * MathF.Sin(i + k), 0.03f, 0.7f), _mud); }
            float s = t.Hill(m); if (MathF.Abs(s) < 0.012f || i % (MathF.Abs(s) > 0.055f ? 1 : 2) != 0) continue;
            var (at, ahead) = t.At(m); at = On(at); var fore = Vector3.Normalize(new Vector3(ahead.X, 0, ahead.Z)); var side = new Vector3(fore.Z, 0, -fore.X); uint tone = s < 0 ? _down : _steep[Math.Clamp((int)((s - 0.02f) / 0.018f), 0, 3)]; float up = s < 0 ? -1 : 1;
            foreach (float x in new[] { -1f, 1f }) b.Stick(at + side * x * 1.0f - fore * 0.7f * up, at + fore * 0.7f * up, 0.14f, tone);
        }

        if (r.Clean) { Ghost(r.Mine, _mine, -0.75f); Ghost(r.Pacer, _pacer, 0.15f); }
        void Ghost(Bike.Company.Ghost? g, uint tone, float across)
        {
            if (g == null) return; float m = g.At((float)r.Clock);
            // never inside the rider, and not worth drawing far away or behind the camera
            if (m >= t.Length || m - r.Metres is < 2.5f and > -2.5f || m < r.Metres - 6 || m > r.Metres + 130) return;
            var (at, ahead) = t.At(m, across); if (p.Now.OnFoot) dolls.Runner(b, On(at) - Vector3.UnitY * 0.02f, Yaw(ahead), 0, m * 2.4f, 0.8f, p.Hero, tone); else dolls.Bike(b, On(at) - Vector3.UnitY * 0.02f, Yaw(ahead), 0, 0, m * 0.9f, m / 0.34f, 0.3f, p.Hero, tone);
        }

        var way = ride.Ahead; var right = new Vector3(way.Z, 0, -way.X);
        if (t.Cart(r.Metres) is > 0 and var kilos)
        {
            var at = On(ride.At - way * 2.1f); var pose = Pose.Yaw(Yaw(way) * 180 / MathF.PI, at); Vector3 P(float x, float y, float z) => pose.Move(new(x, y, z));
            b.Put(pose with { At = P(0, 0.62f, 0) }, new(0.95f, 0.10f, 1.3f), _wood); foreach (float x in new[] { -0.47f, 0.47f }) b.Put(pose with { At = P(x, 0.82f, 0) }, new(0.06f, 0.36f, 1.3f), _wood); b.Put(pose with { At = P(0, 0.82f, -0.64f) }, new(0.95f, 0.36f, 0.06f), _wood);
            foreach (float x in new[] { -0.56f, 0.56f }) for (int i = 0; i < 8; i++) { float a = i * MathF.PI / 4 + p.Wheel; b.Stick(P(x, 0.4f + 0.34f * MathF.Cos(a), 0.34f * MathF.Sin(a)), P(x, 0.4f + 0.34f * MathF.Cos(a + MathF.PI / 4), 0.34f * MathF.Sin(a + MathF.PI / 4)), 0.06f, _black); }
            b.Stick(P(0, 0.62f, 0.65f), P(0, 0.8f, 1.75f), 0.05f, _wood);
            int lumps = Math.Clamp((int)(kilos / 9), 3, 9); for (int i = 0; i < lumps; i++) b.Put(Pose.Yaw(i * 50, P(i % 3 * 0.27f - 0.27f, 0.86f + i / 3 * 0.17f, i / 3 % 2 * 0.3f - 0.3f + i % 2 * 0.25f)), new(0.3f, 0.26f, 0.3f), _ore);
        }

        float wind = t.Route.Wind.Speed;
        if (wind > 0)
        {
            float from = t.Route.Wind.From * MathF.PI / 180; var blows = -new Vector3(MathF.Sin(from), 0, MathF.Cos(from));
            for (int i = 0; i < 16; i++)
            {
                // each streak crosses the view, vanishes and begins again somewhere else
                float speed = wind * 2.4f, at = time * speed / 26 + i * 0.618f, part = at - MathF.Floor(at), seed = MathF.Floor(at) * 7 + i;
                var c = ride.At + way * 5 + blows * (part - 0.5f) * 26 + new Vector3(-blows.Z, 0, blows.X) * (MathF.Sin(seed * 12.9f) * 7) + Vector3.UnitY * (0.5f + 2.6f * MathF.Abs(MathF.Sin(seed * 4.1f)));
                b.Stick(c, c + blows * (0.35f + wind * 0.09f), 0.012f, _air);
            }
        }
    }
}

/// <summary>The hours of the day a route can ask for. They change slowly, and back when it is over.</summary>
sealed class Hours(Renderer renderer, Sapien.Engine.Way way, Roads roads)
{
    readonly record struct Light(Vector3 Sun, Vector3 SunColour, Vector3 Around, Vector3 Sky, float Lamps);
    static Vector3 L(float r, float g, float b, float much) { static float F(float v) => MathF.Pow(v, 2.2f); return new Vector3(F(r), F(g), F(b)) * much; }
    static Vector3 Towards(float side, float rise) { side *= MathF.PI / 180; rise *= MathF.PI / 180; return new(MathF.Sin(side) * MathF.Cos(rise), MathF.Sin(rise), MathF.Cos(side) * MathF.Cos(rise)); }
    readonly Light _day = new(renderer.PlainSun, L(1, 0.9f, 0.76f, 2), L(0.62f, 0.60f, 0.57f, 1), L(0.55f, 0.62f, 0.72f, 1), 0);
    static readonly Light s_dawn = new(Towards(80, 14), L(1, 0.76f, 0.58f, 1.7f), L(0.56f, 0.55f, 0.62f, 0.9f), L(0.86f, 0.74f, 0.70f, 0.8f), 0.25f), s_dusk = new(Towards(-75, 9), L(1, 0.58f, 0.34f, 1.8f), L(0.52f, 0.46f, 0.56f, 0.8f), L(0.84f, 0.54f, 0.44f, 0.7f), 0.6f),
        s_night = new(Towards(-30, 48), L(0.50f, 0.62f, 0.95f, 0.42f), L(0.34f, 0.40f, 0.56f, 0.55f), L(0.10f, 0.13f, 0.24f, 0.6f), 1);
    Light _now; bool _set; Hour _was; readonly List<Vector3> _posts = [.. roads.All.SelectMany(r => r.Points.Where((_, i) => i % 26 == 8)).Where(p => p.Z < roads.WildFrom)];

    // the finished level: the day it was made for, and three hours that keep its colours but move the sun
    readonly Mood? _made = renderer.Fine?.Mood; Mood? _mood;
    Mood Fine(Hour hour) => hour switch
    {
        Hour.Dawn => _made! with { SunWay = Towards(80, 9), Haze = 1.6f, FogThick = 0.005f, FogColour = new(1, 0.95f, 0.92f), Clouds = 0.35f },
        Hour.Dusk => _made! with { SunWay = Towards(-75, 6), Haze = 2, FogThick = 0.003f, FogColour = new(1, 0.93f, 0.86f), Clouds = 0.5f },
        // bright enough to see the road by the moon alone, dark enough that a lamp is worth riding to
        Hour.Night => _made! with { SunWay = Towards(150, -35), MoonWay = Towards(-30, 48), MoonPower = new(0.30f, 0.38f, 0.58f), Stars = 0.5f, NightGlow = new(0.010f, 0.014f, 0.028f), Clouds = 0.2f, ExposeHigh = 5 },
        _ => _made!,
    };

    /// <summary>Hands the light over at once at a cut, otherwise within some seconds.</summary>
    public void Frame(Hour hour, Vector3 rider, Vector3 ahead, float dt, bool cut)
    {
        var want = hour switch { Hour.Dawn => s_dawn, Hour.Dusk => s_dusk, Hour.Night => s_night, _ => _day }; float part = !_set || cut ? 1 : MathF.Min(1, dt * 0.5f);
        if (!_set) _now = want;
        // the sun itself jumps while it is hardly to be seen changing: a wandering one would have every shadow drawn anew each frame
        if (hour != _was || !_set) { _was = hour; _now = _now with { Sun = want.Sun }; if (_made != null) _mood = Fine(hour); renderer.SunChanged(); }
        if (_mood != null) renderer.Fine!.Mood = _mood;
        _set = true;
        _now = new(_now.Sun, Vector3.Lerp(_now.SunColour, want.SunColour, part), Vector3.Lerp(_now.Around, want.Around, part), Vector3.Lerp(_now.Sky, want.Sky, part), _now.Lamps + (want.Lamps - _now.Lamps) * part);
        renderer.PlainLight(_now.Sun, _now.SunColour, _now.Around, _now.Sky);
        renderer.Lamps.Clear(); way.Lamps = _now.Lamps > 0.02f; if (!way.Lamps) return;
        renderer.Lamps.Add(new() { At = rider + ahead * 4.5f + Vector3.UnitY * 1.3f, Range = 13, Colour = new Vector3(1, 0.93f, 0.8f) * 5 * _now.Lamps, Closest = 0.6f });
        foreach (var p in _posts) if (Vector3.DistanceSquared(p, rider) < 90 * 90) renderer.Lamps.Add(new() { At = p + Vector3.UnitY * 3.4f, Range = 15, Colour = new Vector3(1, 0.62f, 0.28f) * 7 * _now.Lamps, Closest = 0.7f });
    }
}
