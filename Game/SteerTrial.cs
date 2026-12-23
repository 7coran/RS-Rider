using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider steer`: somebody who sees the signs, thinks for a moment and then steers, at every junction, to every road of it, by keyboard, on foot and leaning on a bike, slow and fast. Then all that a hand may do by mistake.</summary>
public static class SteerTrial
{
    /// <param name="Late">Seconds until what the body does is known to the game, and how fast it comes over.</param><param name="Much">How far over it comes.</param>
    sealed record Way(string Name, float Speed, float Late, float Rise, float Much);
    static readonly Way[] s_ways = [new("keyboard", 1.5f, 0, 0, 1), new("keyboard, all levels", 7, 0, 0, 1), new("walking", 1.2f, 0.17f, 0.3f, 0.45f), new("jogging", 2.8f, 0.17f, 0.3f, 0.6f), new("bike, a small lean", 6, 0.8f, 0, 0.3f), new("bike, a sprint", 12, 0.8f, 0, 0.8f)];

    public static int Run(string[] args)
    {
        var p = Start.Game([.. args, "-ftp", "200"], new KeyLegs(), null); bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); } const float dt = 1 / 60f; var roads = p.Roads; bool tell = args.Contains("-tell");
        foreach (var way in s_ways)
        {
            int all = 0, right = 0, tight = 0; double need = 0;
            for (int road = 0; road < roads.All.Length; road++) foreach (bool forward in new[] { true, false })
            {
                var r = new Riding(roads, roads.Start); r.Put(road, forward, 0); var ways = r.Ways(); if (ways.Length < 2) continue; float v = way.Speed * Play.Pace, whole = roads.All[road].Length;
                foreach (var to in ways)
                {
                    r = new(roads, roads.Start); r.Put(road, forward, 0); var body = new Body(way); double t = 0, seen = -1; float rest = 0; bool still = false;
                    while (r.Road == road && r.Forward == forward && t < 400)
                    {
                        // they see what is lit, and lean until their road is, with a third of a second to see it
                        int at = Array.FindIndex(ways, w => w.Road == r.Next.Road && w.Forward == r.Next.Forward), goal = Array.IndexOf(ways, to); if (seen < 0 && r.ToNext < r.Within) seen = t + 0.6; float want = 0;
                        if (seen >= 0 && t > seen) { if (at != goal && rest <= 0) want = Math.Sign(goal - at); else if (at == goal && !still) (still, rest) = (true, 0.3f); if (at != goal) still = false; }
                        rest -= dt; r.Move(v * dt, body.Step(want, dt), dt); t += dt;
                    }
                    all++; bool ok = r.Road == to.Road && r.Forward == to.Forward; if (ok) right++; else if (whole / v < 2.2f + way.Late) { tight++; all--; } else if (tell) Console.WriteLine($"   {way.Name}: {roads.Nodes[roads.All[road].From]} to {roads.Nodes[roads.All[road].To]} {forward}, {whole:0} m, {Array.IndexOf(ways, to) + 1} of {ways.Length}, got {r.Road}"); need = Math.Max(need, whole);
                }
            }
            Good($"{way.Name}, {way.Speed * 3.6f:0} km/h: {right} of {all} roads chosen as meant, {tight} that come too soon after the last corner", right >= all * 0.97);
        }
        // what a hand does by the way
        {
            int road = Enumerable.Range(0, roads.All.Length).Where(i => { var q = new Riding(roads, roads.Start); q.Put(i, true, 0); return q.Ways().Length >= 2; }).MaxBy(i => roads.All[i].Length); Riding New(float from) { var q = new Riding(roads, roads.Start); q.Put(road, true, from); return q; } float l = roads.All[road].Length;
            var r = New(0); r.Move(0.1f, 0, dt); var led = r.Next; float most = 0; for (int i = 0; i < 40; i++) { r.Move(0.1f, 1, dt); most = MathF.Max(most, r.Across); } for (int i = 0; i < 20; i++) r.Move(0.1f, 0, dt); Good($"far from a corner a lean only crosses the road, {most:0.0} m", !r.Picked && r.Next == led);
            r = New(l - 40); for (int i = 0; i < 12; i++) r.Move(0.1f, 1, dt); for (int i = 0; i < 6; i++) r.Move(0.1f, 0, dt); var one = r.Next; for (int i = 0; i < 12; i++) r.Move(0.1f, -1, dt); for (int i = 0; i < 6; i++) r.Move(0.1f, 0, dt); Good("one lean to the right and one to the left is where it was", r.Next.Road == led.Road || one.Road == led.Road);
            r = New(l - 6); r.Drift = null; int was = r.Road, corners = 0; bool kept = false; for (int i = 0; i < 200; i++) { r.Move(0.1f, -1, dt); if (r.Road != was) { corners++; was = r.Road; kept |= r.Picked; } if (r.Picked && corners > 0) kept = true; } Good($"a hand held over through {corners} corners only means the first", corners > 0 && !kept);
        }
        {
            var play = Start.Game([.. args, "-ftp", "200"], new KeyLegs(), null); void Go(float steer, double s) { for (double t = 0; t < s; t += dt) { play.Bike.Steer(steer); play.Bike.Pump(play.Time); play.Step(dt); } } play.ByKeys = true; Go(0, 1); play.Riding.Put(play.Riding.Road, true, play.Roads.All[play.Riding.Road].Length / 2); Go(0, 1); bool f = play.Riding.Forward; int road = play.Riding.Road; Go(1, 0.6); bool said = play.Steers.Contains("turn round"); Go(1, 0.9); bool round = play.Riding.Forward != f && play.Riding.Road == road; Go(1, 4); bool once = play.Riding.Forward != f; Go(0, 0.5); Go(-1, 1.5);
            Good("standing still, a lean that is held turns round, once, and says so", said && round && once && play.Riding.Forward == f);
        }
        Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }

    sealed class Body(Way way)
    {
        readonly Queue<(double At, float Steer)> _on = new(); double _t; float _now, _said;
        public float Step(float want, float dt)
        {
            _t += dt; _on.Enqueue((_t + way.Late, want * way.Much)); while (_on.Count > 0 && _on.Peek().At <= _t) _said = _on.Dequeue().Steer;
            _now = way.Rise <= 0 ? _said : _now + Math.Clamp(_said - _now, -dt / way.Rise * way.Much, dt / way.Rise * way.Much); return _now;
        }
    }
}
