using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Interface;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>The world, the bodies, the camera and the screen of one running game.</summary>
sealed class View
{
    readonly Play _play; readonly Dolls _dolls; readonly Boxes _boxes; readonly Stage _stage; readonly Old.OldScreen _screen; int _moved; readonly Ground _land; readonly Town? _town; readonly Bicycle? _bike; readonly RouteDolls _route; readonly Hours _hours; bool _cut;
    readonly Renderer _renderer; readonly Way _way = new() { Sun = true, Corners = true, KeepSun = true, Interface = true, Fill = false };
    Vector3 _at, _look; bool _first = true; Vector3 _toWork; float _side, _pull, _tip, _still, _fell = -1; string? _foe; Vector3 _foeAt; float _foeYaw; int _spot; Line? _told; Folk.Person? _waved;

    readonly Begin? _begin; double _loading;
    /// <summary>The interface, and what the mouse and the keyboard do to it in this picture.</summary>
    public Old.OldScreen Screen => _screen; public Old.Hand Hand;
    /// <summary>Where the eye can be, metres behind the rider and up, the usual one first. tools/net/roads.py picks among the same ones for every place of the road.</summary>
    public static readonly Vector2[] Eyes = [new(5.5f, 3), new(5.5f, 2.3f), new(4.2f, 2.4f), new(5.5f, 4.4f), new(3.4f, 2.9f), new(3, 2.1f)]; Vector2 _from = Eyes[0];
    readonly Scene _scene; readonly Things? _things; readonly Blows? _blows; readonly Spoils? _spoils; readonly Workplace? _workplace; readonly Treasure? _treasure; readonly Placed? _placed; float _rise; Eye _eye;

    readonly Old.Wants _wants;
    public View(Gpu gpu, Play play, int inFlight, OnFoot? foot = null, Begin? begin = null, Old.Wants? wants = null)
    {
        _wants = wants ??= new();
        _play = play;
        if (play.Level is { } level)
        {
            var scene = _scene = Scene.Empty(Path.Combine(level, "packs"));
            scene.Close();
            _dolls = new(scene); _land = _town = new(scene, level, play.Roads.Name, play.Roads);
            var moved = new Moved(scene); _bike = new(scene); _things = Things.Of(scene); _workplace = new(scene, _land); _workplace.Open(); _treasure = new(scene, _land); _treasure.Open(play.Roads); _placed = new(scene, _land); _blows = new(scene); _spoils = new(scene); _route = new(scene, _dolls, _land, moved, _town.Folk); _boxes = new(scene, 1100);
            AfterDark.Tell(scene); Growing.Tell(scene); _town.Open(gpu, scene);
        }
        else
        {
            var scene = _scene = Scene.Empty("");
            _land = new Land(scene, play.Roads); _dolls = new(scene);
            scene.Close();
            _route = new(scene, _dolls, _land, new(scene), null);
            _boxes = new(scene, 1100);
        }
        _stage = new(Path.Combine(AppContext.BaseDirectory, "look"));
        _begin = begin; if (begin != null) (begin.Wants, begin.Hero, begin.Play) = (wants, play.Hero, play);
        // only the finer light makes a whole picture of fewer pixels
        Fills = _town != null && !play.Plain && (gpu.Rays || File.Exists(play.Light ?? Path.Combine(play.Level!, play.Roads.Name + ".light"))); if (!Fills) Renderer.Drawn = 1;
        _renderer = new(gpu, _scene, inFlight) { Over = new(gpu, _stage, inFlight) };
        _screen = new(gpu, _stage, _renderer.Over, play, _land, _town?.Folk, wants, inFlight) { Emote = Emote, First = begin, Camera = foot }; if (_town != null) { var faces = new Old.Faces(Town.Find(play.Level, "gielinor")!, _town.Folk); (_screen.Head, _screen.Chart) = (faces.Of, faces.Land()); }
        if (_town != null)
        {
            // the light the place was made for
            _renderer.PlainSun = Town.Sun;
            _way.Fill = true; uint parts = Fine.Play; string level_ = play.Level!;
            if (!play.Plain && Settled.Open(play.Light ?? Path.Combine(level_, play.Roads.Name + ".light")) is var ahead && (ahead != null || gpu.Rays)) { if (ahead != null) { parts = Fine.Still; Fine.Roofs = _town.Tops; } _renderer.UseFine(ahead, ahead == null || play.Rays && gpu.Rays); (_way.Fine, _way.HalfCorners, _way.Parts) = (true, true, parts); _renderer.Fine!.Beyond = _town.Beyond; }
        }
        _hours = new(_renderer, _way, play.Roads);
        // loading leaves four times as much behind as the ride needs: handed back now, while nobody rides yet
        _scene.Loaded(); GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        Sapien.Core.Log.Say($"{play.Roads.Name}: {_scene.Objects.Count} objects, {(_town != null ? "the finished level" : "plain shapes")}, {(_way.Fine ? "fine" : "plain")} light, {Environment.WorkingSet >> 20} MB of memory");
    }

    /// <summary>For trials of the picture (<see cref="Views"/>): the finer light's parts, 0 for the plain light; changes of its mood; no interface.</summary>
    public Hour? At; public bool? Wet; public uint? Try; public string? Mood; public bool Bare; public Fine.Ways Does { set { if (_renderer.Fine is { } fine) fine.Does = value; if (_town != null) _town.Wider = value.HasFlag(Fine.Ways.Beyond); _renderer.Blow = value.HasFlag(Fine.Ways.Wind) ? 1 : 0; } }
    /// <summary>Fewer pixels can be drawn than there are.</summary>
    public bool Fills { get; }
    /// <summary>What the last frame drew, in words; and what each step of the finer light took on average since <see cref="Restart"/>.</summary>
    public string Work => $"{_renderer.Finish().Counts.Triangles} triangles, {_scene.Stream?.State}"; public string Means => Fine.Means(_way.Fine ? _renderer.Fine : null); public void Restart() => _renderer.Fine?.Restart();
    /// <summary>What the finer light's steps took in the newest frame the card has told of, in milliseconds; and how many bytes of pictures have come so far, and how many were changed for another size.</summary>
    public double[] Steps => _renderer.Fine?.Newest ?? []; public (long Came, int Turned) Pictures => (_renderer.Pictures?.Read ?? 0, _renderer.Pictures?.Switched ?? 0);
    /// <summary>The next frame starts from nothing, with everything where it is.</summary>
    public void Fresh() { _cut = true; _renderer.Cut(); _renderer.Fine?.Sure(); }

    /// <summary>How much of the picture's width is really drawn: at most what 1080 lines have. On a finer screen the frames before fill in the rest (steady.comp), and the card stays cooler. The interface always has every pixel.</summary>
    public static float Share(string? asked) => asked != null ? Math.Clamp(float.Parse(asked, System.Globalization.CultureInfo.InvariantCulture), 0.5f, 1) : MathF.Min(1, 1080f / Renderer.Height);
    /// <summary>For trials: the middle of the picture alone, this many times as large, so that a small picture shows the pixels of a large one.</summary>
    public float Closer = 1;
    /// <summary>For trials: degrees the view widens by in every frame, as it does while a rider speeds up.</summary>
    public float Swells; float _swollen;

    public Timing? Frame(float dt, IShow? to)
    {
        var p = _play; var r = p.Riding; var g = p.Game;
        _boxes.Begin(); _town?.Folk.Begin(); _spot = 0;
        if (_town != null) _town.Folk.Rider = _wants.Rider;
        // chosen how to look: the rider alone, off the bike
        if (_poses != (_begin is { Open: true, Page: Page.Who } && _town != null)) { _poses = !_poses; _first = true; _pose = 0; _cut = true; if (_poses) _stand = Mirror(); } _turns = 0.55f * MathF.Sin(_pose * 0.5f);
        float yaw = r.Yaw; var ahead = r.Ahead; var right = new Vector3(ahead.Z, 0, -ahead.X);
        if (_town != null) { _town.Folk.Passes = (r.At, g.Doing == Doing.Riding && g.Fight == null ? Vector3.Normalize(ahead with { Y = 0 }) * p.Speed : default); Rider(yaw, dt); _workplace!.Frame(g.Work, r.At, g.Work != null && p.Bench is { } bench && _town.Beside(bench).At - r.At is var there_ && there_.LengthSquared() > 1 ? there_ : ahead, dt); _workplace.Finish(p.Routes, p.Time); _treasure!.Frame(p.ChestAt, p.Time, r.At, ahead, p.Speed, dt); }
        else if (p.Now.OnFoot) _dolls.Runner(_boxes, r.At + Vector3.UnitY * 0.06f, yaw, g.Work == null ? r.Lean * 0.5f : 0, p.Turned, p.Now.Cadence > 0 ? 0.35f + p.Now.Knees * 0.65f : 0, p.Hero);
        else _dolls.Bike(_boxes, r.At + Vector3.UnitY * 0.06f, yaw, r.Slope, g.Work == null ? r.Lean : 0, p.Turned, p.Wheel, Math.Clamp(p.Now.Effort - 0.4f, 0, 1), p.Hero);
        if (g.Fight is { } f)
        {
            if (_town != null) (_town.Folk.Fights, _town.Folk.Heading) = (Bosses.Moment.Of(f, false), yaw);
            float until = f.Until, strike = until < 1 ? 1 - until : until > f.Foe.Every * 0.6f ? 0 : 0;
            var at = r.At + ahead * (p.FoeAt - 2.2f * MathF.Max(0, strike - 0.5f) * 2) - right * (r.Across + 0.3f); at.Y = OnRoad(at);
            Foe(f.Foe.Id, 0, at, yaw + MathF.PI * (until < (f.Foe.Boss || _town != null && Folk.Winds(f.Foe.Id) ? 4.4f : 1.6f) || p.FoeAt > 9 || p.Speed < 0.5f ? 1 : 0), (float)p.Time * (4 + p.Speed), p.FoeAt > 9 ? 0 : p.Speed, strike, p.Time - p.HitAt < 0.25);
            (_foe, _foeAt, _foeYaw) = (f.Foe.Id, at, yaw + MathF.PI);
            if (until < Fight.Warned && f.Next is Blow.SweepLeft or Blow.SweepRight && until < Fight.Warned)
            {
                float side = f.Next == Blow.SweepLeft ? -1 : 1;
                for (int i = 0; i < 6; i++) { var q = r.At + ahead * (1 + i * 0.9f) + right * (side * 1.1f - r.Across * 0); q.Y = OnRoad(q) + 0.1f; _boxes.Put(Pose.Yaw(yaw * 180 / MathF.PI, q), new(1.5f, 0.03f, 0.35f), _dolls.Danger); }
            }
        }
        else { if (_town != null) _town.Folk.Fights = null; foreach (var s in p.Roads.Spots)
        {
            _spot++;
            if (s.Kind != "foe" || Vector3.Distance(s.At, r.At) > 90 || _town?.Folk.Stands(s.What, s.At, 14) == true) continue;
            var (at, turn) = _land.Beside(s); float walk = (float)p.Time;
            for (int i = 0; i < (Foes.Of(s.What).Boss ? 1 : 3); i++)
            {
                float a = i * 2.1f + walk * 0.15f; var q = at + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * (i == 0 ? 0.3f : 2.2f); q.Y = _land.Height(q.X, q.Z);
                Foe(s.What, _spot * 4 + i, q, a + MathF.PI / 2, walk * 3 + i, i == 0 ? 0 : 0.33f, 0, false);
            }
        }
        }
        // whoever was beaten falls where they stood; whoever won is simply left behind
        if (g.Fight == null && _foe != null && _town != null)
        {
            if (_fell < 0) _fell = p.FellAt > p.Time - 1 ? 0 : 99;
            _fell += dt; if (_fell > 9 || !_town.Folk.Foe(_foe, 0, _foeAt with { Y = _town.Height(_foeAt.X, _foeAt.Z) }, _foeYaw, 0, 0, false, (float)p.Time, _fell)) (_foe, _fell) = (null, -1);
        }
        if (_spoils != null && _town != null) { _spoils.Frame(p.Fallen, p.FellAt, _foeAt, r.At + Vector3.UnitY * 0.8f, _town.Height, p.Time); }
        if (g.Doing == Doing.Hunted && g.Chase is { } c) { var at = r.At - ahead * MathF.Min(c.Gap, 30); at.Y = OnRoad(at); Foe("black_knight", 1, at, yaw, (float)p.Time * 12, 5, 0, false); }
        Prey(g.Hunt, dt);
        _route.Frame(_boxes, p);
        if (p.Goal != null && r.Goal != null && p.Routes.Now == RouteRide.Stage.None && g.Doing == Doing.Riding && !r.GoalBehind || r.Picked && g.Doing == Doing.Riding) Trail(r);
        if (p.Goal != null && (p.Routes.Now == RouteRide.Stage.None || p.Routes.Detour != null) && g.Doing == Doing.Riding && Vector3.Distance(p.Goal.At, r.At) < 120) _dolls.Beacon(_boxes, p.Goal.At, (float)p.Time);
        _boxes.End();

        // behind the rider; beside them while the bike stands and turns a millstone; a little back in a fight
        _side += ((g.Work != null ? 1 : 0) - _side) * MathF.Min(1, dt * 1.5f);
        _pull += ((p.Routes is { Now: RouteRide.Stage.On, Track: { } track } && track.Cart(p.Routes.Metres) > 0 ? 1.3f : 0) - _pull) * MathF.Min(1, dt * 1.5f);
        // far and high enough that the whole bike stands above the chatbox
        // under branches and eaves the eye comes closer, or goes over or under them, a little before it gets there
        if (g.Work == null) { float soon = r.Along + (r.Forward ? 1 : -1) * p.Speed * Play.Pace * 0.5f; var eyeAt = Eyes[p.Roads.All[r.Road].Eye(soon, r.Forward)]; _from = _first ? eyeAt : Vector2.Lerp(_from, eyeAt, MathF.Min(1, dt * 3)); }
        float back = g.Fight != null ? 6 : g.Doing == Doing.Hunted ? 6.6f : 5.5f + p.Speed * 0.05f + _pull, swing = _side * (1.9f + 0.25f * MathF.Sin((float)p.Time * 0.12f));
        back *= _from.X / Eyes[0].X;
        var way = Vector3.Normalize(ahead * MathF.Cos(swing) + right * MathF.Sin(swing));
        // at work the eye goes round until what is worked at lies behind the rider: the pit, the furnace, the man with the pestle
        if (_town != null && g.Work != null && p.Bench is { } work && _town.Beside(work).At - r.At is var there && new Vector2(there.X, there.Z).LengthSquared() > 4)
        {
            there = Vector3.Normalize(there with { Y = 0 }); var aside = new Vector3(there.Z, 0, -there.X) * (Vector3.Dot(new(there.Z, 0, -there.X), ahead) < 0 ? 1 : -1);
            _toWork = Vector3.Normalize(there * 0.86f + aside * (0.5f + 0.12f * MathF.Sin((float)p.Time * 0.12f)));
        }
        if (_town != null && _toWork != default) way = Vector3.Normalize(Vector3.Lerp(ahead, _toWork, _side * _side * (3 - 2 * _side)) + new Vector3(1e-4f, 0, 0));
        Vector3 eye = r.At - way * back + Vector3.UnitY * (_from.Y - (_town != null ? 0.5f : 0.9f) * _side - r.Slope * back), look = r.At + (_town != null ? way : ahead) * (5 * (1 - _side) + (_town != null ? 2 * _side : 0)) + Vector3.UnitY * (-0.1f + 0.4f * _side + r.Slope * 4);
        // a hill that is only in the legs tips the picture like a real one: the road ahead comes up, the eye behind drops back
        float tip = _tip += (p.Routes.Hill - _tip) * (_first ? 1 : MathF.Min(1, dt * 1.5f)); eye.Y += back * tip; look.Y -= 5 * tip;
        float follow = _first ? 1 : MathF.Min(1, dt * 7);
        _at = _wish = _first || Vector3.Distance(_wish, eye) > 25 ? eye : Vector3.Lerp(_wish, eye, follow); _look = _first || Vector3.Distance(_look, look) > 25 ? look : Vector3.Lerp(_look, look, MathF.Min(1, dt * 10));
        _at.Y = MathF.Max(_at.Y, _land.Height(_at.X, _at.Z) + 0.8f); bool cut = _first; _first = false;
        if (_town != null) { var head = r.At + Vector3.UnitY * 1.5f; _at = Clear(head, _at, dt, cut); People(dt); _town.Folk.End(_at, _still > 2.5f ? 0 : dt); }
        // the first start: they stand, slowly turn from side to side and are looked at, to the right of the page with the choices
        if (_poses)
        {
            // close to the face while hair, skin and beard are chosen
            bool face = _begin!.Face; _near += ((face ? 1 : 0) - _near) * (_pose == 0 ? 1 : MathF.Min(1, dt * 4)); _pose += dt; var (stand, front) = _stand; front = Vector3.Normalize(front + new Vector3(-front.Z, 0, front.X) * 0.12f); stand.Y = _land.Height(stand.X, stand.Z);
            _look = stand + Vector3.UnitY * (1.0f + 0.4f * _near) + new Vector3(front.Z, 0, -front.X) * (0.85f - 0.43f * _near); _at = stand + front * (3.1f - 1.5f * _near) + Vector3.UnitY * (1.35f + 0.25f * _near) + (_look - stand) with { Y = 0 } * 0.6f; _round = 0;
        }
        if (Beside is { } by) { var across = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)); _at = r.At + across * by.X + Vector3.UnitY * by.Y + ahead * by.Z; _look = r.At + Vector3.UnitY * 0.8f; _round = 0; }
        if (Watch is { } w) (_at, _look, _round) = (w.Eye, w.Look, 0);
        if (_things != null) _things.Eye = _at; _placed?.Frame(); var camera = _eye = Renderer.Camera(_at, Vector3.Lerp(_look, r.At + Vector3.UnitY, MathF.Min(1, MathF.Abs(_round))) - _at, 58 + Math.Clamp(p.Speed - 6, 0, 8) + (_swollen = (_swollen + Swells) % 8), 0.15f, (float)p.Time); camera.Fx *= Closer; camera.Fy *= Closer; _eye = camera;
        _hours.Rains = Wet ?? (p.Routes.Now == RouteRide.Stage.None ? Showers(p.Time) : p.Routes.Track!.Now(p.Routes.Metres).What == Luck.Rain); _hours.Frame(At ?? (p.Routes.Now == RouteRide.Stage.None ? Clock(p.Time) : p.Routes.Track!.Route.HourAt(p.Routes.Metres / p.Routes.Track.Length)), r.At, ahead, dt, _cut); _cut = false;
        _way.Effects = _town != null && _hours.Wetness > 0.05f; if (_way.Effects) Rainfall.Fall(_renderer, _at, _look - _at, (float)p.Time, _hours.Wetness, _hours.Gleam, _town!.Top);
        if (Try is { } parts) { bool fine = parts > 0 && _renderer.Fine != null; (_way.Fine, _way.Interface) = (fine, !Bare); if (fine) { _way.Parts = parts; if (Mood != null) _renderer.Fine!.Mood = _renderer.Fine.Mood.With(Mood); } }
        _renderer.MustSee = _town != null ? ((_poses ? _stand.At : r.At) + Vector3.UnitY * 1.2f, 1f) : default;
        _screen.Foe = g.Fight is { } now ? (_foeAt, Folk.Tall(now.Foe.Id)) : null; if (_moved != p.Moved) { _moved = p.Moved; Cut(); }
        _screen.Frame(camera, dt, Hand); Hand = new() { At = Hand.At, Down = Hand.Down };
        // the first page goes once everything near stands; a slow disk doesn't hold it for more than a minute
        if (_begin is { Ready: false }) _begin.Ready = (_loading += dt) > 1 && (_scene.Stream is not { Settled: false } || _loading > 60);
        _stage.Frame(dt, (int)Renderer.Width, (int)Renderer.Height);
        return Dry ? null : _renderer.Draw(camera, _way, to);
    }
    /// <summary>For trials: everything moves, nothing is drawn. And what the last frame showed: the eye, and where the bike was, its heading and lean.</summary>
    public bool Dry; /// <summary>For trials: an eye that goes along with the rider, metres to the right, up and ahead of them.</summary>
    public Vector3? Beside; public Eye Sees => _eye; public (Vector3 At, float Yaw, float Lean) Bike => (_play.Riding.At, _play.Riding.Yaw, _play.Riding.Lean);
    bool _poses; float _pose, _turns, _near; (Vector3 At, Vector3 Ahead) _stand;
    /// <summary>Where somebody new is looked at: on the road nearest to the square with nothing in the way of the camera, on the sides or ahead.</summary>
    (Vector3, Vector3) Mirror()
    {
        var roads = _play.Roads; int square = Array.IndexOf(roads.Nodes, "square"); var from = square < 0 ? _play.Riding.At : roads.At[square]; (Vector3 At, Vector3 Ahead) best = (_play.Riding.At, Vector3.Normalize(_play.Riding.Ahead with { Y = 0 })); float least = float.MaxValue;
        foreach (var road in roads.All) for (float along = 0; along + 5 < road.Length; along += 1)
        {
            var (at, ahead) = road.Where(along); ahead = Vector3.Normalize(ahead with { Y = 0 }); float far = Vector3.Distance(at, from), room = 9; if (far > 70) continue;
            for (float on = 0; on <= 5; on += 1) { var (there, way) = road.Where(along + on); var (left, right) = road.Room(along + on); room = MathF.Min(room, MathF.Min(left, right) - MathF.Abs(Vector3.Dot(there - at, new Vector3(ahead.Z, 0, -ahead.X))) - MathF.Abs(there.Y - at.Y) * 4); }
            float worse = far * 0.05f - MathF.Min(room, 3) * 3; if (worse < least) (least, best) = (worse, (at, ahead));
        }
        return best;
    }
    /// <summary>The hour when nobody rides a route: forty minutes make a day, most of it bright.</summary>
    /// <summary>In free riding it rains for four minutes now and then, never at the same hour twice in a row.</summary>
    static bool Showers(double seconds) => (seconds / 60 % 53) is > 16 and < 20;
    static Hour Clock(double seconds) => (seconds / 60 % 40) switch { < 22 => Hour.Day, < 27 => Hour.Dusk, < 35 => Hour.Night, _ => Hour.Dawn };
    float _round, _roundTo; Vector3 _wish;
    /// <summary>Where the eye may stand: where it wants to be, as near as walls let it. In a narrow place it goes round the rider to the side with the most room, for right up against them it sees only their hands.</summary>
    Vector3 Clear(Vector3 head, Vector3 want, float dt, bool cut)
    {
        const float Enough = 0.6f; Vector3 At(float turn) => head + Vector3.Transform(want - head, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn)); float Room(float turn) => _town!.Free(head, At(turn));
        if (_roundTo != 0 && Room(0) > Enough + 0.15f) _roundTo = 0;
        else if (Room(_roundTo) < Enough)
        {
            float best = Room(0);
            _roundTo = 0;
            for (int i = 1; i <= 5; i++) foreach (float side in stackalloc[] { 1f, -1f }) { float turn = side * i * 0.4f, worth = Room(turn) - i * 0.05f; if (worth > best + 0.1f) (best, _roundTo) = (worth, turn); }
        }
        _round = cut ? _roundTo : _round + (_roundTo - _round) * MathF.Min(1, dt * 3);
        var to = At(_round); return head + (to - head) * _town!.Free(head, to);
    }
    /// <summary>What those who stand about do: they speak with their hands, wave now and then, and hold still while nobody pedals. The last is what the story is about.</summary>
    void People(float dt)
    {
        var p = _play; var folk = _town!.Folk; var at = p.Riding.At;
        _still = p.Game.Doing == Doing.Riding && p.Now.Cadence < 1 && p.Said == null && p.Speed < 0.3f ? _still + dt : 0;
        if (p.Said != _told && (_told = p.Said) is { } line && line.Who != "You" && p.Here is { } here && folk.Of(here) is { } who) folk.Gesture(who, at, Hands(line.Says), 0);
        if (p.Said == null && folk.Near(at, 7) is { } by && by != _waved && p.Speed > 1) { _waved = by; if (by.Number % 3 == 0) folk.Gesture(by, at, by.Number % 2 == 0 ? "wave" : "cheer"); }
    }
    /// <summary>The rider waves, bows or laughs, and whoever stands nearest answers.</summary>
    void Emote(string what) { if (_town?.Folk is { } folk && folk.Near(_play.Riding.At, 12) is { } by) folk.Gesture(by, _play.Riding.At, what, 0); }
    static string Hands(string says)
    {
        string s = says.ToLowerInvariant(); bool Has(params string[] any) => any.Any(s.Contains);
        return Has("ha!", "haha", "funny") ? "laugh" : s.StartsWith("no") ? "no" : s.StartsWith("yes") ? "yes" : Has("sorry", "dead", "died", "miss ") ? "cry" : says.Any(char.IsUpper) && says.Split(' ').Any(w => w.Length > 3 && w == w.ToUpperInvariant() && w.Any(char.IsLetter)) ? "angry"
            : s.Contains('?') ? "shrug" : Has("...") ? "think" : Has("!") ? "clap" : Has("come", "bring", "there") ? "beckon" : "think";
    }

    void Foe(string id, int key, Vector3 at, float yaw, float stride, float speed, float strike, bool hurt)
    {
        if (_town != null) _town.Folk.Foe(id, key, at with { Y = _town.Height(at.X, at.Z) }, yaw, speed, strike, hurt, (float)_play.Time); else _dolls.Foe(_boxes, id, at, yaw, stride, strike, hurt);
    }

    float _sidles, _way1; /// <summary>The steps of whoever plays on foot, for what is heard of them.</summary>
    public Strides? Strides => _town?.Folk is { Body.Named: true } folk ? folk.Strides : null;
    /// <summary>Whoever plays, on the finished level's ground.</summary>
    void Rider(float yaw, float dt)
    {
        var p = _play; var r = p.Riding; var ahead = r.Ahead with { Y = 0 }; ahead = Vector3.Normalize(ahead);
        float On(Vector3 at) { float h = _land.Height(at.X, at.Z); return MathF.Abs(h - r.At.Y) < 0.8f ? h : r.At.Y; }
        float front = On(r.At + ahead * 0.55f), back = On(r.At - ahead * 0.4f);
        var at = r.At with { Y = back + (front - back) * 0.42f }; var folk = _town!.Folk; float lean = p.Game.Work == null ? r.Lean : 0;
        // the weapon is in hand from when the foe is near, and what it does goes on while the legs do theirs
        var fight = p.Game.Fight; _blows!.Frame(fight, p.Hero, at + ahead * 0.65f + Vector3.UnitY * 1.35f, _foeAt + Vector3.UnitY * 0.6f * Folk.Tall(fight?.Foe.Id ?? _foe ?? ""), p.FoeAt < 9, dt); folk.Wears(Outfit.Of(p.Hero, _blows.How), _wants.Look);
        if (_poses) { _bike!.Hide(); folk.Rides(folk.Body.Walk(0, 0, (float)p.Time), _stand.At with { Y = _land.Height(_stand.At.X, _stand.At.Z) }, MathF.Atan2(_stand.Ahead.X, _stand.Ahead.Z) + _turns, Quaternion.Identity); return; }
        Puppet.Pose Fighting(Puppet.Pose pose, bool holds) => folk.Body.Named ? folk.Body.Fights(pose, _blows.Style, _blows.At, _blows.Back, _blows.Up, holds, (float)p.Time) : pose;
        if (p.Now.OnFoot)
        {
            const double Trip = 0.9; double since = p.Time - p.TrippedAt; bool trips = since is >= 0 and < Trip, aside = p.Speed < 0.6f && p.Now.Cadence > 0 && MathF.Abs(p.Now.Steer) > 0.4f; _bike!.Hide();
            if (folk.Body.Named)
            {
                // the feet keep the player's steps; what else there is to do is laid over them
                var going = new Strides.Going(at, yaw, p.Game.Work == null ? p.Speed * p.Hero.Roll * Play.Pace : 0, p.Turned, p.Now.Cadence, p.Now.Knees, p.Now.Effort, _rise + p.Routes.Hill, lean, r.Bend); folk.Strides.Step(folk.Body.Model.Body(default), going, _land, dt);
                if (aside) _way1 = -MathF.Sign(p.Now.Steer); _sidles += ((aside ? 1 : 0) - _sidles) * (1 - MathF.Exp(-dt * 12)); if (!aside && _sidles < 0.01f) _sidles = 0; float falls = trips ? MathF.Min(1, MathF.Min((float)since / 0.1f, (float)(Trip - since) / 0.2f)) : 0;
                var over = _sidles > 0 ? folk.Body.Aside(p.Turned, _way1, (float)p.Time) : _blows.Up > 0 || trips ? folk.Strides.As(folk.Body) : default; over = Fighting(over, false); if (trips) over = folk.Body.Stumble(over, (float)(since / Trip));
                folk.Walks(going, over, _blows.Up > 0 ? _blows.Up * _blows.Up * (3 - 2 * _blows.Up) : 0, MathF.Max(_sidles, falls)); return;
            }
            if (!trips && !aside && p.Game.Work == null && _blows.Up <= 0 && p.Speed > 0.2f && folk.Runs(at, yaw, p.Speed)) return;
            float stride = p.Now.Cadence > 0 ? 0.35f + p.Now.Knees * 0.65f : 0;
            var stands = aside ? folk.Body.Aside(p.Turned, -MathF.Sign(p.Now.Steer), (float)p.Time) : folk.Body.Walk(p.Turned, stride, (float)p.Time); if (trips) stands = folk.Body.Stumble(stands, (float)(since / Trip));
            folk.Rides(Fighting(stands, false), at, yaw, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -lean * 0.45f));
            return;
        }
        // the road a second ahead is where the eyes go
        bool works = p.Game.Work != null; var (_, soon) = Along(r, 4 + p.Speed * Play.Pace * 0.8f); float looks = works ? 0 : MathF.IEEERemainder(MathF.Atan2(soon.X, soon.Z) - yaw, MathF.Tau);
        var now = new Saddle.Ridden(p.Turned, p.Now.Effort, works ? 0 : p.Speed, lean, works ? 0 : r.Bend, looks, r.Slope + p.Routes.Hill, Track.Under(p.Roads, r.At) == global::Rider.Bike.Surface.Dirt ? 1 : 0.5f);
        var (high, low) = _saddle.Wheels(_land, r.At, ahead, now, dt); _saddle.Step(now, dt); (at, var tilt) = _saddle.Stands(at, high, low);
        _bike!.Put(Pose.Turned(Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * tilt, at), _saddle.Turn, p.Wheel, p.Hero, null, _saddle.Seat.Steer);
        folk.Rides(Fighting(Bicycle.Sit(folk.Body, _saddle.Seat), true), at, yaw, tilt);
    }
    /// <summary>What takes its time about the rider on the bike.</summary>
    readonly Saddle _saddle = new(); public Saddle Saddle => _saddle;
    string? _prey; int _caught, _lost; float _preyGap, _preyPace, _preyFell = -1, _preyFled = -1, _preyYaw; Vector3 _preyAt;
    /// <summary>What is hunted keeps to the road ahead and goes as fast as it seems to; caught it stays behind where it fell, lost it runs off.</summary>
    void Prey(Hunt? hunt, float dt)
    {
        var p = _play; var r = p.Riding;
        if (hunt != null && _prey != "prey" + hunt.Prey.Id[^1]) (_prey, _caught, _lost, _preyGap, _preyFell, _preyFled) = ("prey" + hunt.Prey.Id[^1], hunt.Caught, hunt.Away, hunt.Gap, -1, -1);
        if (_prey == null) return;
        if (hunt != null && hunt.Caught < _caught) _caught = hunt.Caught; if (hunt != null && hunt.Away < _lost) _lost = hunt.Away;
        if (hunt != null && hunt.Caught > _caught) (_caught, _preyFell) = (hunt.Caught, 0);
        if (hunt != null && hunt.Away > _lost) (_lost, _preyFled) = (hunt.Away, 0);
        if (_preyFell >= 0)
        {
            // it goes on tumbling the way it ran, or the rider would be past before anybody saw it
            _preyPace *= MathF.Exp(-1.5f * dt); _preyAt += new Vector3(MathF.Sin(_preyYaw), 0, MathF.Cos(_preyYaw)) * (_preyPace * dt); _preyAt.Y = OnRoad(_preyAt);
            _preyFell += dt; if (_town == null || _preyFell > 9 || !_town.Folk.Foe(_prey, 2, _preyAt, _preyYaw, 0, 0, false, (float)p.Time, _preyFell)) (_preyFell, _prey) = (-1, null);
            return;
        }
        if (_preyFled < 0 && hunt is null or { Phase: Stalk.Rest }) { if (hunt == null) _prey = null; else _preyGap = Hunt.Start; return; }
        float before = _preyGap;
        if (_preyFled >= 0) { _preyFled += dt; _preyGap += 9 * dt; if (_preyFled > 3) { _preyFled = -1; _prey = null; return; } }
        else _preyGap += (hunt!.Gap - _preyGap) * MathF.Min(1, dt * 2.5f);
        float pace = MathF.Max(0, p.Speed * Play.Pace + (dt > 0 ? (_preyGap - before) / dt : 0)); _preyPace += (pace - _preyPace) * MathF.Min(1, dt * 5);
        var (at, ahead) = Along(r, MathF.Min(_preyGap + 4, 40)); at += new Vector3(ahead.Z, 0, -ahead.X) * 0.7f; at.Y = OnRoad(at); (_preyAt, _preyYaw) = (at, MathF.Atan2(ahead.X, ahead.Z));
        Foe(_prey, 2, at, _preyYaw, (float)p.Time * 11, _preyPace < 0.15f ? 0 : _preyPace, 0, false);
    }
    /// <summary>A point of the way ahead, round the next corner if need be.</summary>
    (Vector3 At, Vector3 Ahead) Along(Riding r, float metres)
    {
        var road = _play.Roads.All[r.Road]; bool forward = r.Forward; float along = r.Along + (forward ? metres : -metres), over = forward ? along - road.Length : -along;
        if (over > 0) { road = _play.Roads.All[r.Next.Road]; forward = r.Next.Forward; along = Math.Clamp(forward ? over : road.Length - over, 0, road.Length); }
        var (at, ahead) = road.Where(along); return (at, forward ? ahead : -ahead);
    }

    /// <summary>Small gold strokes on the road, the way to the goal: some paths are hard to tell from the grass beside them.</summary>
    void Trail(Riding r)
    {
        const float Every = 3; var road = _play.Roads.All[r.Road]; float along = r.Along, gone = -((float)_play.Riding.ToNext % Every); bool forward = r.Forward, turned = false;
        for (int i = 0; i < 9; i++)
        {
            float step = i == 0 ? 6 + Every + gone : Every; along += forward ? step : -step; float over = forward ? along - road.Length : -along;
            if (over > 0) { if (turned) return; turned = true; road = _play.Roads.All[r.Next.Road]; forward = r.Next.Forward; along = forward ? over : road.Length - over; }
            if (r.Goal != null && !r.Picked && r.GoalFar < 6 + i * Every) return;
            var (at, ahead) = road.Where(along); if (!forward) ahead = -ahead; at += new Vector3(ahead.Z, 0, -ahead.X) * 0.1f; float half = (0.9f - i * 0.05f) / 2, front = OnRoad(at + ahead * half), rear = OnRoad(at - ahead * half); at.Y = (front + rear) / 2 - 0.085f;
            var lies = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(ahead.X, ahead.Z)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.Atan((front - rear) / (2 * half)));
            _boxes.Put(Pose.Turned(lies, at), new(0.17f, 0.012f, half * 2), _dolls.Ring);
        }
    }
    /// <summary>One picture from anywhere, of the place without the screen.</summary>
    bool _looked;
    /// <summary>For pictures: looks from there instead of from behind the rider.</summary>
    public (Vector3 Eye, Vector3 Look)? Watch;
    public byte[] From(Vector3 eye, Vector3 look)
    {
        if (_things != null) _things.Eye = eye; _placed?.Frame(); _town?.Folk.Begin(); _boxes.Begin(); if (_town != null) Rider(_play.Riding.Yaw, 0.02f); _boxes.End(); _town?.Folk.End(eye, 0.02f); _hours.Frame(Hour.Day, _play.Riding.At, _play.Riding.Ahead, 1 / 60f, true);
        var way = _way with { Interface = false, Fine = false, KeepSun = true }; _eye = Renderer.Camera(eye, look - eye, 60, 0.15f, (float)_play.Time); _renderer.Cut(); _renderer.Load(_eye, way, _looked ? 14 : 50); _looked = true;
        for (int i = 0; i < 3; i++) _renderer.Draw(_eye, way, null);
        return Picture();
    }
    /// <summary>A square of the ground from high above, north up, without anybody on it.</summary>
    public byte[] Above(Vector3 mid, float side, float high)
    {
        _town?.Folk.Begin(); _boxes.Begin(); _boxes.End(); _town?.Folk.End(new(0, 9999, 0), 0.02f); _hours.Frame(Hour.Day, mid, Vector3.UnitZ, 1 / 60f, true);
        var at = mid + Vector3.UnitY * high; var way = _way with { Interface = false, Fine = false, KeepSun = true }; _eye = Renderer.Camera(at, -Vector3.UnitY, 2 * MathF.Atan(side / 2 / high) * 180 / MathF.PI, 1, 0, Vector3.UnitZ); _renderer.Cut(); _renderer.Load(_eye, way, _looked ? 14 : 50); _looked = true;
        for (int i = 0; i < 3; i++) _renderer.Draw(_eye, way, null);
        return Picture();
    }
    /// <summary>Where the ears are: with the rider, not up at the camera.</summary>
    public Vector3 Ear => Vector3.Lerp(_at, _play.Riding.At + Vector3.UnitY * 1.6f, 0.7f); public Vector3 Looks => _look - _at;
    float OnRoad(Vector3 at) => _land.Height(at.X, at.Z) + 0.12f;

    /// <summary>Waits until everything the camera sees has come, for pictures and behind the first screen.</summary>
    public void Load() { if (_town != null) _renderer.Load(_eye, _way with { Fine = false, KeepSun = true }, 400); }
    /// <summary>Frames the finer light takes to come to rest.</summary>
    public int Settles => _way.Fine ? 30 : 3;

    /// <summary>Takes over a shader that was compiled anew, for trials.</summary>
    public void Reload(string name, string file) => _renderer.Reload(name, File.ReadAllBytes(file));
    public byte[] Picture() { _renderer.Finish(); return _renderer.Read(); }
    public void Finish() => _renderer.Finish();
    /// <summary>A jump in time, for scripts: nothing glides from where it was.</summary>
    public void Cut() { _first = _cut = true; _renderer.Cut(); }
}
