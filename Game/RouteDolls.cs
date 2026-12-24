using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What a route puts into the world: bags to steer over, ghosts, the cart, and signs for what is only in the legs, so that nobody wonders why a flat road is hard.</summary>
sealed class RouteDolls(Scene scene, Dolls dolls, Ground land, Moved moved, Folk? folk)
{
    static uint Tone(Scene s, float r, float g, float b, float shine = 0.1f) => s.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);
    readonly RouteThings _things = new(scene, moved); readonly Bicycle[] _bikes = folk == null ? [] : [new(scene), new(scene)]; readonly bool[] _there = new bool[2];
    readonly Bicycle[] _field = folk == null ? [] : [.. Enumerable.Range(0, Folk.Racing).Select(_ => new Bicycle(scene))]; readonly Rival?[] _on = new Rival?[Folk.Racing]; readonly Rode[] _rode = [.. Enumerable.Range(0, 2 + Folk.Racing).Select(_ => new Rode())]; double _time;
    readonly uint _mine = Tone(scene, 0.45f, 0.75f, 0.98f, 0.4f), _pacer = Tone(scene, 0.98f, 0.84f, 0.42f, 0.4f), _air = Tone(scene, 0.92f, 0.95f, 0.97f);
    readonly uint[] _steep = [Tone(scene, 0.66f, 0.64f, 0.30f), Tone(scene, 0.86f, 0.64f, 0.22f), Tone(scene, 0.90f, 0.44f, 0.16f), Tone(scene, 0.84f, 0.20f, 0.14f)]; readonly uint _down = Tone(scene, 0.30f, 0.56f, 0.70f);

    /// <summary>On the ground, or on the road where the two are far apart, as on a bridge.</summary>
    Vector3 On(Vector3 at, float over = 0.05f) { float h = land.Height(at.X, at.Z); return at with { Y = (MathF.Abs(h - at.Y) < 0.8f ? h : at.Y) + over }; }
    /// <summary>Flat on the ground there, however it leans.</summary>
    Pose Flat(Vector3 at, float yaw, float over)
    {
        Vector3 fore = new(MathF.Sin(yaw), 0, MathF.Cos(yaw)), side = new(fore.Z, 0, -fore.X), a = On(at + fore * 0.35f) - On(at - fore * 0.35f), r = On(at + side * 0.35f) - On(at - side * 0.35f);
        a = Vector3.Normalize(a); var up = Vector3.Normalize(Vector3.Cross(a, r)); return new(Vector3.Cross(up, a), up, a, On(at, over));
    }
    /// <summary>A painted stroke from one point to another, in pieces that follow the ground.</summary>
    void Stroke(Boxes b, Vector3 from, Vector3 to, float wide, uint tone)
    {
        const int Pieces = 3;
        for (int i = 0; i < Pieces; i++)
        {
            Vector3 p = On(Vector3.Lerp(from, to, i / (float)Pieces)), q = On(Vector3.Lerp(from, to, (i + 1f) / Pieces)), a = q - p; float l = a.Length(); a /= l;
            var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, a)); b.Put(new Pose(side, Vector3.Cross(a, side), a, (p + q) / 2), new(wide, 0.02f, l + 0.01f), tone);
        }
    }
    static float Yaw(Vector3 v) => MathF.Atan2(v.X, v.Z);

    /// <summary>What glides about somebody else on a bike, and where they were.</summary>
    sealed class Rode { public readonly Saddle Saddle = new(); public float Metres, Speed, Across, Aside; public void Forget() { Saddle.Forget(); Speed = -1; } }
    /// <summary>The way of a track, met over some metres to both sides like the rider's own (<see cref="Course"/>): place, heading, and how sharply it bends to the right.</summary>
    static (Vector3 At, float Yaw, float Bend) Smooth(Track t, float metres, float across, float reach)
    {
        const int Parts = 12; Vector3 at = default, way = default, turns = default; float all = 0, k = MathF.PI / reach; var mid = t.At(metres).At;
        for (int i = 1; i < Parts; i++) { float s = -reach + 2 * reach * i / Parts; var (sin, cos) = MathF.SinCos(k * s); var q = t.At(metres + s / Play.Pace).At - mid; at += q * (1 + cos); way += q * (k * sin); turns += q * (-k * k * cos); all += 1 + cos; }
        way /= all; turns /= all; float flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z); if (flat < 0.05f) { way = t.At(metres).Ahead with { Y = 0 }; way /= flat = way.Length(); flat = 1; }
        return (mid + at / all + new Vector3(way.Z, 0, -way.X) * (across / flat), Yaw(way), (way.Z * turns.X - way.X * turns.Z) / (flat * flat * flat));
    }
    /// <summary>Somebody else on a bike: they lean, get up and coast as the rider does.</summary>
    /// <returns>Where the bike belongs, and radians of its wheels.</returns>
    (Pose At, float Wheel) Rides(Rode o, Puppet body, int who, Play p, float metres, float across, float speed, float turned, float effort, float dt)
    {
        var t = p.Routes.Track!; float v = speed * Play.Pace, reach = Math.Clamp(1.6f + 0.55f * v, 1.6f, 5); if (o.Speed < 0) (o.Across, o.Aside) = (across, 0); o.Speed = speed; Course.Settle(ref o.Across, ref o.Aside, across, 0.25f, dt);
        var (at, yaw, bend) = Smooth(t, metres, o.Across, reach); var (_, soon, _) = Smooth(t, metres + (4 + v * 0.8f) / Play.Pace, 0, reach); yaw += MathF.Atan2(o.Aside, MathF.Max(v, 2)); var fore = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        float lean = 0.44f * MathF.Tanh(MathF.Atan(v * v * bend / 9.81f) / 0.44f); var now = new Saddle.Ridden(turned, effort, speed, lean, bend, MathF.IEEERemainder(soon - yaw, MathF.Tau), t.Slope(metres), Track.Under(p.Roads, at) == Bike.Surface.Dirt ? 1 : 0.5f);
        var (front, back) = o.Saddle.Wheels(land, at, fore, now, dt); o.Saddle.Step(now, dt); (at, var tilt) = o.Saddle.Stands(at, front, back);
        folk!.Rides(Bicycle.Sit(body, o.Saddle.Seat), at, yaw, tilt, who, body); return (Pose.Turned(Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * tilt, at), metres * Play.Pace / 0.31f % MathF.Tau);
    }

    public void Frame(Boxes b, Play p)
    {
        float dt = (float)Math.Clamp(p.Time - _time, 0, 0.1); _time = p.Time; _things.Begin(); bool cart = false, mine = false, pacer = false; Draw(b, p, dt, ref cart, ref mine, ref pacer); _things.End(cart);
        Gone(0, mine); Gone(1, pacer);
        Field(b, p, dt);
        void Gone(int i, bool there) { if (!there && _there[i]) { _bikes[i].Hide(); folk!.Gone(1 + i); _rode[i].Forget(); } _there[i] = there && folk != null; }
    }

    /// <summary>Whoever rides right behind the rider would fill the picture and hide them from the eye, so they are left out until they come past. Those already seen stay a little longer, or they would flicker.</summary>
    bool Hides(Rival o, Race race)
    {
        float behind = race.Metres - o.Metres, aside = MathF.Abs(o.Across - race.Across), more = Array.IndexOf(_on, o) >= 0 ? 0 : 0.15f;
        // among many others some are always beside the eye itself, and one of those would fill a quarter of the picture
        if (race.Pack != null && behind * Play.Pace > 2.9f - more * 2) return true;
        // in a narrow alley there is not always room to get out of the way: nobody rides through the rider either
        return behind > 0.9f ? aside < 0.55f + more : behind > -1.2f && aside < 0.35f + more;
    }
    /// <summary>The others of a race: those nearest have bodies, and each keeps theirs while they are near.</summary>
    void Field(Boxes b, Play p, float dt)
    {
        var r = p.Routes; var near = r is { Race: { } race, Now: not RouteRide.Stage.None, Track: not null } && p.Game.Fight == null && Vector3.Distance(r.Track.At(r.Metres).At, p.Riding.At) < 40 ? race.Field.Where(o => (o.Done == null || o.Metres - r.Metres > 3) && o.Metres > r.Metres - 6 && o.Metres < r.Metres + 120 && !Hides(o, race)).OrderBy(o => MathF.Abs(o.Metres - r.Metres)).Take(Folk.Racing).ToArray() : [];
        for (int i = 0; i < _on.Length; i++) if (_on[i] is { } o && !near.Contains(o)) { _on[i] = null; if (folk != null) { _field[i].Hide(); folk.Gone(3 + i); } }
        foreach (var o in near)
        {
            int i = Array.IndexOf(_on, o); if (i < 0) { _on[i = Array.IndexOf(_on, null)] = o; _rode[2 + i].Forget(); } var (metres, turned, across) = r.Race!.Seen(o); var (at, ahead) = r.Track!.At(metres, across); float yaw = Yaw(ahead), push = Math.Clamp(o.Effort - 0.5f, 0, 1);
            if (folk == null) { if (p.Now.OnFoot) dolls.Runner(b, On(at), yaw, 0, turned, 0.8f, p.Hero, _steep[o.Number % 4]); else dolls.Bike(b, On(at), yaw, 0, 0, turned, metres / 0.34f, push, p.Hero, _steep[o.Number % 4]); continue; }
            var body = folk.Racer1(o.Who.Model); if (p.Now.OnFoot) { folk.Rides(body.Walk(turned, 0.8f, (float)p.Time + i), On(at, 0), yaw, Quaternion.Identity, 3 + i, body); continue; }
            var rode = _rode[2 + i]; var (stands, wheel) = Rides(rode, body, 3 + i, p, metres, across, o.Speed, turned, o.Effort, dt); _field[i].Put(stands, rode.Saddle.Turn, wheel, o.Number % 8, (o.Number + 3) % 8, o.Number * 5 % 8, null, rode.Saddle.Seat.Steer);
        }
    }

    void Draw(Boxes b, Play p, float dt, ref bool pulls, ref bool mine, ref bool pacer)
    {
        var r = p.Routes; float time = (float)p.Time; var ride = p.Riding;
        if (r.Now == RouteRide.Stage.ToStart) { var at = r.Track!.At(0).At; if (Vector3.Distance(at, ride.At) < 120) dolls.Beacon(b, at, time); }
        if (r.Now == RouteRide.Stage.Waits && r.Detour == null) { var at = r.Track!.At(r.Metres).At; if (Vector3.Distance(at, ride.At) < 120) dolls.Beacon(b, at, time); }
        if (r.Now != RouteRide.Stage.On || r.Track is not { } t || p.Game.Work != null) return;

        foreach (var f in r.Ahead(110))
        {
            var at = On(t.At(f.At, f.Across).At, 0.22f + 0.05f * MathF.Sin(time * 3 + f.At)); float turn = time * 90 + f.At * 40;
            if (f.Item == "coins") _things.Coin(at, turn); else _things.Sack(Pose.Yaw(turn, at));
        }

        // arrows on the road wherever the legs climb or fall, closer together the steeper it is
        float step = 5; int first = (int)(r.Metres / step) + 1;
        for (int i = first; i < first + 14; i++)
        {
            float m = i * step; if (m >= t.Length) break;
            if (t.On(Lies.Mud, m) != null) for (int k = 0; k < 3; k++) { float a = MathF.Sin(i * 12.9f + k * 78.2f) * 1.6f; _things.Mud(Flat(t.At(m + k * 1.6f, a).At, i * 2 + k, 0.015f).Scaled(1.1f + 0.4f * MathF.Sin(i * 3 + k)), i + k); }
            float s = t.Hill(m); if (MathF.Abs(s) < 0.012f || i % (MathF.Abs(s) > 0.055f ? 1 : 2) != 0) continue;
            var (at, ahead) = t.At(m); var fore = Vector3.Normalize(new Vector3(ahead.X, 0, ahead.Z)); var side = new Vector3(fore.Z, 0, -fore.X); uint tone = s < 0 ? _down : _steep[Math.Clamp((int)((s - 0.02f) / 0.018f), 0, 3)]; float up = s < 0 ? -1 : 1;
            foreach (float x in new[] { -1f, 1f }) Stroke(b, at + side * x * 0.95f - fore * 0.9f * up, at + side * x * 0.05f + fore * 0.9f * up, 0.2f, tone);
        }

        if (r.Clean) { mine = Ghost(r.Mine, _mine, -0.75f, 0); pacer = Ghost(r.Pacer, _pacer, 0.15f, 1); }
        bool Ghost(Bike.Company.Ghost? g, uint tone, float across, int which)
        {
            if (g == null) return false; float m = g.At((float)r.Clock);
            // never inside the rider, and not worth drawing far away or behind the camera
            if (m >= t.Length || m - r.Metres is < 2.5f and > -2.5f || m < r.Metres - 6 || m > r.Metres + 130) return false;
            var (at, ahead) = t.At(m, across); float yaw = Yaw(ahead);
            if (folk == null) { if (p.Now.OnFoot) dolls.Runner(b, On(at), yaw, 0, m * 2.4f, 0.8f, p.Hero, tone); else dolls.Bike(b, On(at), yaw, 0, 0, m * 0.9f, m / 0.34f, 0.3f, p.Hero, tone); return true; }
            folk.Ghost(1 + which, tone);
            if (p.Now.OnFoot) { folk.Rides(folk.Body.Walk(m * 2.4f, 0.8f, time), On(at, 0), yaw, Quaternion.Identity, 1 + which); return true; }
            var rode = _rode[which]; float pace = dt > 0 && rode.Speed >= 0 ? Math.Clamp((m - rode.Metres) / dt, 0, 25) : p.Speed; rode.Metres = m;
            var (stands, wheel) = Rides(rode, folk.Body, 1 + which, p, m, across, rode.Speed < 0 ? pace : rode.Speed + (pace - rode.Speed) * (1 - MathF.Exp(-dt * 3)), m * 0.9f, 0.85f, dt); _bikes[which].Put(stands, rode.Saddle.Turn, wheel, p.Hero, tone, rode.Saddle.Seat.Steer);
            return true;
        }

        var way = ride.Ahead;
        if (t.Cart(r.Metres) is > 0 and var kilos)
        {
            // on foot it is pulled by hand
            float far = p.Now.OnFoot ? 0.25f : 0.40f, high = p.Now.OnFoot ? 0.62f : 0.31f; pulls = true;
            _things.Cart(On(ride.At - Vector3.Normalize(way with { Y = 0 }) * far, high), way, kilos, p.Wheel, at => On(at, 0).Y);
        }

        var luck = t.Now(r.Metres);
        if (luck.What == Luck.Rain && folk == null) for (int i = 0; i < 90; i++)
        {
            float at = time * 1.7f + i * 0.618f, part = at - MathF.Floor(at), seed = MathF.Floor(at) * 13 + i; var side = new Vector3(way.Z, 0, -way.X);
            var c = ride.At + way * (MathF.Abs(MathF.Sin(seed * 12.9f)) * 14 - 2) + side * (MathF.Sin(seed * 7.7f) * 8) + Vector3.UnitY * (4.6f - part * 4.8f); b.Stick(c, c + new Vector3(0.03f, -0.42f, 0.02f), 0.006f, _air);
        }
        float wind = luck.Wind.Speed;
        if (wind > 0)
        {
            float from = luck.Wind.From * MathF.PI / 180; var blows = -new Vector3(MathF.Sin(from), 0, MathF.Cos(from));
            for (int i = 0; i < 16; i++)
            {
                // each streak crosses the view, vanishes and begins again somewhere else
                float speed = wind * 2.4f, at = time * speed / 26 + i * 0.618f, part = at - MathF.Floor(at), seed = MathF.Floor(at) * 7 + i;
                var c = ride.At + way * 5 + blows * (part - 0.5f) * 26 + new Vector3(-blows.Z, 0, blows.X) * (MathF.Sin(seed * 12.9f) * 7) + Vector3.UnitY * (0.5f + 2.6f * MathF.Abs(MathF.Sin(seed * 4.1f)));
                b.Stick(c, c + blows * (0.35f + wind * 0.09f), 0.007f, _air);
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
    Light _now; bool _set; Hour _was; readonly Vector3[] _posts = AfterDark.Lanterns(roads.Name);

    // the finished level: the day it was made for, and three hours that keep its colours but move the sun
    readonly Mood? _made = renderer.Fine?.Mood; Mood? _mood;
    /// <summary>What an hour does to the mood of the place; <see cref="Settle"/> works its light out ahead with the same.</summary>
    public static Mood Fine(Mood made, Hour hour) => hour switch
    {
        // brighter, clearer and more colourful than our engine's own weather: RuneScape's days are blue and gold
        Hour.Day => Bright(made),
        Hour.Dawn => Bright(made) with { SunWay = Towards(80, 13), SkyTint = new(1.2f, 1.02f, 1.15f), Tint = new(1.05f, 0.99f, 0.91f), Haze = 1.4f, FogThick = 0.003f, FogColour = new(0.86f, 0.98f, 1.24f), Clouds = 0.35f, Mist = 0.06f, MistHigh = 1.3f, Beams = 2.6f },
        Hour.Dusk => Bright(made) with { SunWay = Towards(-75, 11), SkyTint = new(1.45f, 1.0f, 0.92f), Tint = new(1.09f, 0.985f, 0.84f), ShadowTint = new(1.0f, 0.97f, 1.05f), Haze = 1.8f, FogThick = 0.002f, FogColour = new(1, 0.93f, 0.86f), Clouds = 0.35f, Mist = 0.010f, MistHigh = 3.5f, Beams = 2.2f },
        // bright enough to see the road by the moon alone, dark enough that a lamp is worth riding to
        Hour.Night => made with { SunWay = Towards(150, -35), MoonWay = Towards(-30, 48), MoonPower = new(0.30f, 0.38f, 0.58f), Stars = 0.5f, NightGlow = new(0.010f, 0.014f, 0.028f), Clouds = 0.2f, ExposeHigh = 5, Mist = 0.014f, MistHigh = 0.9f },
        _ => made,
    };

    static Mood Bright(Mood m) => m with { SkyTint = new(1.05f, 1.2f, 1.55f), Exposure = 1.2f, Saturation = 1.22f, Contrast = 1.15f, Haze = 0.5f, FogThick = 0.0006f, Wind = new(4, 0, 2) };

    public Sky Sky = new();
    /// <summary>What a white thing in the air looks like at this hour, less coloured than the sun that is behind clouds then.</summary>
    public Vector3 Gleam { get { if (_mood == null) return _now.Sky * 2; var c = _mood.Shining().colour * 0.15f + _mood.NightGlow; if (_mood.SunWay.Y < 0) c *= 14; return Vector3.Lerp(c, new(Vector3.Dot(c, new(0.3f, 0.6f, 0.1f))), 0.6f) * new Vector3(0.94f, 1, 1.10f); } }
    float _wild = -1; WeatherLook.Step _step; Mood? _wildOf, _seen, _lit;
    /// <summary>How many fireflies are about, 0 to 1: all on a summer's night, some at dusk, none in the rain or when it gets cold.</summary>
    public float Fireflies => Math.Clamp(_flies - Sky.Rain * 3 - Sky.Snow * 3 - Sky.Turn.Y * 0.7f - Sky.Turn.Z * 1.5f - Sky.White * 3, 0, 1); float _flies;
    static Mood Grim(Mood m) => m with { SkyTint = m.SkyTint * new Vector3(0.80f, 0.66f, 0.58f), SunPower = m.SunPower * 0.72f, Clouds = MathF.Max(m.Clouds, 0.72f), Saturation = m.Saturation * 0.92f, FogThick = m.FogThick + 0.0022f, FogColour = new(0.92f, 0.84f, 0.80f) };
    const float Wander = 8; Mood? _from, _to; float _since = Wander;
    static readonly System.Reflection.FieldInfo[] s_parts = typeof(Mood).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
    static Mood Between(Mood a, Mood b, float t)
    {
        var m = b with { };
        foreach (var f in s_parts) if (f.GetValue(a) is var x && f.GetValue(b) is var y && !Equals(x, y)) { if (x is float p && y is float q) f.SetValue(m, p + (q - p) * t); else if (x is Vector3 v && y is Vector3 w) f.SetValue(m, Vector3.Lerp(v, w, t)); }
        return m;
    }

    /// <summary>Hands the light over at once at a cut, otherwise within some seconds.</summary>
    public void Frame(Hour hour, Vector3 rider, Vector3 ahead, float dt, bool cut)
    {
        var want = hour switch { Hour.Dawn => s_dawn, Hour.Dusk => s_dusk, Hour.Night => s_night, _ => _day }; float part = !_set || cut ? 1 : MathF.Min(1, dt * 0.5f);
        if (!_set) _now = want;
        if (hour != _was || !_set)
        {
            (_from, _was, _since) = (_mood, hour, _set && !cut ? 0 : Wander); _now = _now with { Sun = want.Sun }; if (_made != null) _to = _mood = Fine(_made, hour); renderer.SunChanged();
            if (renderer.Fine is { } fine) fine.AheadHour = hour.ToString().ToLowerInvariant();
        }
        // on the way from one hour to the next the sun walks over the sky; for these few seconds every shadow is drawn anew in each frame
        if (_since < Wander && _from != null)
        {
            _since += dt; float t = Math.Clamp(_since / Wander, 0, 1); t = t * t * (3 - 2 * t); _mood = Between(_from, _to!, t); renderer.SunChanged(); renderer.Fine!.AheadPart = t;
        }
        else if (renderer.Fine != null) renderer.Fine.AheadPart = 1;
        if (_mood != null)
        {
            // the Wilderness has a sky of its own: heavy and grey, from the ditch on within forty metres. In steps, for each new sky costs a little
            float wild = MathF.Round(Math.Clamp((rider.Z - roads.WildFrom + 10) / 40, 0, 1) * 40) / 40;
            var step = WeatherLook.Step.Of(Sky);
            if (_since < Wander || wild != _wild || step != _step || !ReferenceEquals(_mood, _wildOf)) { (_wild, _step, _wildOf) = (wild, step, _mood); _seen = WeatherLook.Of(wild > 0 ? Between(_mood, Grim(_mood), wild) : _mood, Sky); _lit = _seen with { }; }
            if (Sky.Flash > 0) WeatherLook.Flash(_seen!, _lit!, Sky.Flash); renderer.Fine!.Mood = Sky.Flash > 0 ? _lit! : _seen!;
        }
        _flies += ((hour switch { Hour.Night => 1, Hour.Dusk => 0.45f, _ => 0 }) - _flies) * part; _set = true;
        _now = new(_now.Sun, Vector3.Lerp(_now.SunColour, want.SunColour, part), Vector3.Lerp(_now.Around, want.Around, part), Vector3.Lerp(_now.Sky, want.Sky, part), _now.Lamps + (want.Lamps - _now.Lamps) * part);
        renderer.PlainLight(_now.Sun, _now.SunColour, _now.Around, _now.Sky);
        if (renderer.Fine is { } shines) shines.Dark = _now.Lamps;
        renderer.Lamps.Clear(); way.Lamps = _now.Lamps > 0.02f; if (!way.Lamps) return;
        renderer.Lamps.Add(new() { At = rider + ahead * 4.5f + Vector3.UnitY * 1.3f, Range = 13, Colour = new Vector3(1, 0.80f, 0.52f) * 3 * _now.Lamps, Closest = 1.8f });
        for (int i = 0; i < _posts.Length; i++) if (Vector3.DistanceSquared(_posts[i], rider) < 90 * 90) renderer.Lamps.Add(new() { At = _posts[i], Range = AfterDark.Reach, Colour = new Vector3(1, 0.60f, 0.26f) * 7 * _now.Lamps, Closest = LampShades.Mark(i) });
    }
}
