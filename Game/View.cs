using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Interface;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>The world, the bodies, the camera and the screen of one running game.</summary>
sealed class View
{
    readonly Play _play; readonly Dolls _dolls; readonly Boxes _boxes; readonly Stage _stage; readonly RideScreen _screen; readonly Land _land; readonly RouteDolls _route; readonly Hours _hours; bool _cut;
    readonly Renderer _renderer; readonly FootScreen? _foot; readonly Way _way = new() { Sun = true, Corners = true, KeepSun = true, Interface = true, Fill = false };
    Vector3 _at, _look; bool _first = true; float _side, _tip;

    public View(Gpu gpu, Play play, int inFlight, OnFoot? foot = null)
    {
        _play = play;
        var scene = Scene.Empty("");
        _land = new(scene, play.Roads); _dolls = new(scene); _route = new(scene, _dolls, _land);
        scene.Close();
        _boxes = new(scene, 1100);
        _stage = new(Path.Combine(AppContext.BaseDirectory, "look"));
        _screen = new(_stage, play, _land); if (foot != null) _foot = new(_stage, foot);
        _renderer = new(gpu, scene, inFlight) { Over = new(gpu, _stage, inFlight) };
        _hours = new(_renderer, _way, play.Roads);
        Console.WriteLine($"{play.Roads.Name}: {scene.Objects.Count} objects, {scene.Triangles.Count / 3} triangles");
    }

    public void Frame(float dt, IShow? to)
    {
        var p = _play; var r = p.Riding; var g = p.Game;
        _boxes.Begin();
        float yaw = r.Yaw; var ahead = r.Ahead; var right = new Vector3(ahead.Z, 0, -ahead.X);
        if (p.Now.OnFoot) _dolls.Runner(_boxes, r.At + Vector3.UnitY * 0.06f, yaw, g.Work == null ? r.Lean * 0.5f : 0, p.Turned, p.Now.Cadence > 0 ? 0.35f + p.Now.Knees * 0.65f : 0, p.Hero);
        else _dolls.Bike(_boxes, r.At + Vector3.UnitY * 0.06f, yaw, r.Slope, g.Work == null ? r.Lean : 0, p.Turned, p.Wheel, Math.Clamp(p.Now.Effort - 0.4f, 0, 1), p.Hero);
        if (g.Fight is { } f)
        {
            float until = f.Until, strike = until < 1 ? 1 - until : until > f.Foe.Every * 0.6f ? 0 : 0;
            var at = r.At + ahead * (p.FoeAt - 2.2f * MathF.Max(0, strike - 0.5f) * 2) - right * (r.Across + 0.3f); at.Y = OnRoad(at);
            _dolls.Foe(_boxes, f.Foe.Id, at, yaw + MathF.PI * (until < 2.5f || p.FoeAt > 9 ? 1 : 0), (float)p.Time * (4 + p.Speed), strike, p.Time - p.HitAt < 0.25);
            if (until < Fight.Warned && f.Next is Blow.SweepLeft or Blow.SweepRight && until < Fight.Warned)
            {
                float side = f.Next == Blow.SweepLeft ? -1 : 1;
                for (int i = 0; i < 6; i++) { var q = r.At + ahead * (1 + i * 0.9f) + right * (side * 1.1f - r.Across * 0); q.Y = OnRoad(q) + 0.1f; _boxes.Put(Pose.Yaw(yaw * 180 / MathF.PI, q), new(1.5f, 0.03f, 0.35f), _dolls.Danger); }
            }
        }
        else foreach (var s in p.Roads.Spots)
        {
            if (s.Kind != "foe" || Vector3.Distance(s.At, r.At) > 90) continue;
            var (at, turn) = _land.Beside(s); float walk = (float)p.Time;
            for (int i = 0; i < (Foes.Of(s.What).Boss ? 1 : 3); i++)
            {
                float a = i * 2.1f + walk * 0.15f; var q = at + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * (i == 0 ? 0.3f : 2.2f); q.Y = _land.Height(q.X, q.Z);
                _dolls.Foe(_boxes, s.What, q, a + MathF.PI / 2, walk * 3 + i, 0, false);
            }
        }
        if (g.Doing == Doing.Hunted && g.Chase is { } c) { var at = r.At - ahead * MathF.Min(c.Gap, 30); at.Y = OnRoad(at); _dolls.Foe(_boxes, "black_knight", at, yaw, (float)p.Time * 12, 0, false); }
        _route.Frame(_boxes, p);
        if (p.Goal != null && (p.Routes.Now == RouteRide.Stage.None || p.Routes.Detour != null) && g.Doing == Doing.Riding && Vector3.Distance(p.Goal.At, r.At) < 120) _dolls.Beacon(_boxes, p.Goal.At, (float)p.Time);
        _boxes.End();

        // behind the rider; beside them while the bike stands and turns a millstone; a little back in a fight
        _side += ((g.Work != null ? 1 : 0) - _side) * MathF.Min(1, dt * 1.5f);
        float back = g.Fight != null ? 5.2f : g.Doing == Doing.Hunted ? 6 : 4.4f + p.Speed * 0.05f, swing = _side * (1.9f + 0.25f * MathF.Sin((float)p.Time * 0.12f));
        var way = Vector3.Normalize(ahead * MathF.Cos(swing) + right * MathF.Sin(swing));
        Vector3 eye = r.At - way * back + Vector3.UnitY * (2.35f - 0.6f * _side - r.Slope * back), look = r.At + ahead * (5 * (1 - _side)) + Vector3.UnitY * (1.25f - 0.25f * _side + r.Slope * 4);
        // a hill that is only in the legs tips the picture like a real one: the road ahead comes up, the eye behind drops back
        float tip = _tip += (p.Routes.Hill - _tip) * (_first ? 1 : MathF.Min(1, dt * 1.5f)); eye.Y += back * tip; look.Y -= 5 * tip;
        float follow = _first ? 1 : MathF.Min(1, dt * 7);
        _at = _first || Vector3.Distance(_at, eye) > 25 ? eye : Vector3.Lerp(_at, eye, follow); _look = _first || Vector3.Distance(_look, look) > 25 ? look : Vector3.Lerp(_look, look, MathF.Min(1, dt * 10));
        _at.Y = MathF.Max(_at.Y, _land.Height(_at.X, _at.Z) + 0.8f); _first = false;
        var camera = Renderer.Camera(_at, _look - _at, 58 + Math.Clamp(p.Speed - 6, 0, 8), 0.15f, (float)p.Time);
        _hours.Frame(p.Routes.Now == RouteRide.Stage.None ? Hour.Day : p.Routes.Track!.Route.Hour, r.At, ahead, dt, _cut); _cut = false;
        _screen.Frame(camera, dt); _foot?.Frame();
        _stage.Frame(dt, (int)Renderer.Width, (int)Renderer.Height);
        _renderer.Draw(camera, _way, to);
    }
    float OnRoad(Vector3 at) => _land.Height(at.X, at.Z) + 0.12f;

    public byte[] Picture() { _renderer.Finish(); return _renderer.Read(); }
    public void Finish() => _renderer.Finish();
    /// <summary>A jump in time, for scripts: nothing glides from where it was.</summary>
    public void Cut() { _first = _cut = true; _renderer.Cut(); }
}
