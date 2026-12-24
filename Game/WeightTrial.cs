using System.Globalization;
using System.Numerics;
using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// `Rider weight [DIR]`: how the bike answers the legs, in numbers and without a picture: getting going, a sprint, the brakes, a dropped reading, hills, the way up to a workbench, the keys, and whether all of it is the
/// same at any number of frames. With DIR every frame of each goes there as a table.
/// </summary>
static class WeightTrial
{
    /// <summary>Real legs behind a trainer that tells of them only every so often, in steps.</summary>
    sealed class Reports : IPedals
    {
        public float Effort, Rpm = 85, Every = 0.5f; public bool Drops; float _effort, _turn, _since = 9, _watts, _rpm; public double Turned;
        public void Step(float dt, float ftp, out float watts, out float cadence, out float heart)
        {
            _effort += (Effort - _effort) * (1 - MathF.Exp(-dt / 0.15f)); _turn += ((Effort > 0 ? Rpm : 0) - _turn) * (1 - MathF.Exp(-dt / 0.15f)); if (Effort == 0 && _effort < 0.02f) _effort = _turn = 0;
            if ((_since += dt) >= Every - 1e-4f) { _since = _since > 2 * Every ? 0 : _since - Every; (_watts, _rpm) = Drops ? (0, 0) : (_effort * ftp, _turn); Drops = false; }
            (watts, cadence, heart) = (_watts, _rpm, 0); Turned += _rpm / 60 * Math.Tau * dt;
        }
    }
    readonly record struct Row(double T, float Dt, float Speed, double Turned, double Wheel, Vector3 At, float Watts, float Cadence, float Asked, float Road, double Ridden);

    public static int Run(string[] args)
    {
        string? dir = args.Length > 1 && args[1][0] != '-' ? args[1] : null; if (dir != null) Directory.CreateDirectory(dir); bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        var who = new Somebody("weight", 220, 75, 0.8f, 1);
        // somebody on a flat piece of road, or on a route, and what they do from one frame to the next
        List<Row> Film(string name, float seconds, Action<double, Play, Reports, KeyLegs> does, float fps = 60, bool uneven = false, string? route = null, bool keys = false, Func<Play, bool>? until = null, float begin = 0)
        {
            var (play, legs) = RouteTrial.Game([.. args, "-ftp", "220"], who, 60, 4); var feet = new Reports(); if (!keys) play.Bike.Pretend = feet; foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; if (keys) for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(Levels.Most);
            play.ByKeys = keys; var dice = new Random(5); double t = 0; float now = 0; var all = new List<Row>();
            void Once(float dt) { if (keys) (legs.Alone, legs.From, legs.To) = play.Unmoved(); play.Bike.Pump(play.Time); play.Step(dt); }
            if (route != null) { feet.Effort = 0.8f; Once(1 / 60f); play.Routes.Begin(play.Routes.All.First(r => r.Id == route)); for (int i = 0; i < 60 * 1800 && (play.Routes.Now != RouteRide.Stage.On || play.Routes.Metres < begin * play.Routes.Track!.Length); i++) Once(1 / 60f); }
            else for (int i = 0; i < 60; i++) Once(1 / 60f);
            while (t < seconds && until?.Invoke(play) != true)
            {
                float dt = uneven ? 1 / fps * (0.6f + 0.8f * (float)dice.NextDouble() + (dice.Next(60) == 0 ? 2 : 0)) : 1 / fps; does(t, play, feet, legs); t += dt; Once(dt); now += play.Speed * dt * play.Hero.Roll * play.Quick;
                var ask = play.Routes.Feels(Surface.Paved, 0, 0); all.Add(new(t, dt, play.Speed, play.Turned, play.Wheel, play.Riding.At, play.Now.Watts, play.Now.Cadence, ask.Slope + ask.ExtraSlope, play.Routes.Slope, now));
            }
            if (dir != null) File.WriteAllLines(Path.Combine(dir, name + ".csv"), all.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.T:0.0000},{r.Speed:0.0000},{r.Turned:0.000},{r.Wheel:0.000},{r.Watts:0},{r.Cadence:0.0},{r.Asked * 100:0.000},{r.Road * 100:0.000},{r.Ridden:0.000},{r.At.Y:0.000}")).Prepend("t,speed,cranks,wheel,watts,cadence,asked,road,ridden,y"));
            Console.WriteLine($"{name}: {Tell(all)}"); return all;
        }
        float Push(List<Row> a, int i) => (a[i].Speed - a[i - 1].Speed) / a[i].Dt; double Spin(List<Row> a, int i) => (a[i].Turned - a[i - 1].Turned) / a[i].Dt * 60 / Math.Tau;
        float Jerk(List<Row> a) => Enumerable.Range(2, a.Count - 2).Max(i => MathF.Abs(Push(a, i) - Push(a, i - 1)) / a[i].Dt); float Pushed(List<Row> a) => Enumerable.Range(1, a.Count - 1).Max(i => MathF.Abs(Push(a, i)));
        double Cranks(List<Row> a) => Enumerable.Range(2, a.Count - 2).Max(i => Math.Abs(Spin(a, i) - Spin(a, i - 1)));
        // the rubber goes round exactly as far as the ground that is seen goes by
        double Slip(List<Row> a) { double wheel = 0, ground = 0; for (int i = 1; i < a.Count; i++) if (a[i].Speed > 0.3f) { wheel += (a[i].Wheel - a[i - 1].Wheel) * 0.31; ground += Vector3.Distance(a[i].At, a[i - 1].At); } return ground < 1 ? 0 : wheel / ground - 1; }
        float Steps(List<Row> a) { float most = 0; for (int i = 0, k = 0; i < a.Count; i++) { while (a[i].T - a[k].T > 0.25) k++; if (a[i].T > 0.5) most = MathF.Max(most, MathF.Abs(a[i].Asked - a[k].Asked)); } return most * 100; }
        float Usual(List<Row> a) { int n = Math.Max(1, (int)(a.Count * 0.25 / a[^1].T)); var all = Enumerable.Range(0, a.Count / n - 1).Select(i => MathF.Abs(a[i * n + n].Asked - a[i * n].Asked)).Order().ToArray(); return all[(int)(all.Length * 0.95f)] * 100; }
        string Tell(List<Row> a) => $"pushed {Pushed(a):0.0} m/s2 at most, jerk {Jerk(a):0} m/s3, cranks change {Cranks(a):0.0} rpm in a frame at most, wheel slips {Slip(a):P1}, asked slope changes {Steps(a):0.00}% in a quarter second, 19 times in 20 below {Usual(a):0.00}%";
        double First(List<Row> a, Func<Row, bool> what) => a.FirstOrDefault(what).T;

        var start = Film("start", 25, (t, _, f, _) => f.Effort = t is > 2.2 and < 14 ? 0.8f : 0);
        double signal = First(start, r => r.Cadence > 20), cranks = First(start, r => r.Turned > start[0].Turned + 0.035), rolls = First(start, r => r.Ridden > 0.01), quick = First(start, r => r.Speed > 2);
        Good($"cranks move {cranks - signal:0.00} s after the first signal, the bike {rolls - signal:0.00} s, 7 km/h after {quick - signal:0.0} s", cranks - signal < 0.12 && rolls - signal < 0.3 && quick - signal < 2.2); Good("from a stand without a jolt", Jerk(start) < 14 && Pushed(start) < 3);
        int stops = start.FindLastIndex(r => r.Cadence > 40); double still = start[^1].Turned - start[stops].Turned; Good($"cranks stop {still / Math.Tau:0.00} of a turn after the last signal", still > 0 && still < Math.PI * 1.1 && Cranks(start) < 25);
        var sprint = Film("sprint", 25, (t, _, f, _) => (f.Effort, f.Rpm) = t is > 10 and < 17 ? (1.9f, 105) : (0.8f, 85)); Good($"a sprint goes from {sprint.Last(r => r.T < 10).Speed * 3.6f:0.0} to {sprint.Max(r => r.Speed) * 3.6f:0.0} km/h", Jerk(sprint) < 14);
        var brake = Film("brakes", 20, (t, p, f, _) => { f.Effort = t < 10 ? 0.8f : 0; p.Bike.Steer(0, t > 10 ? 1 : 0); }); double held = First(brake, r => r.T > 10 && r.Speed <= 0) - 10, far = brake[^1].Ridden - brake.Last(r => r.T <= 10).Ridden;
        Good($"brakes stand after {held:0.0} s and {far:0.0} m from {brake.Last(r => r.T <= 10).Speed * 3.6f:0} km/h", held is > 1 and < 3.5 && Jerk(brake) < 40);
        List<Row> Drop(bool really) => Film(really ? "dropped" : "whole", 14, (t, _, f, _) => { f.Effort = 0.8f; f.Drops |= really && t is > 10 and < 10.02; }); var (drop, whole) = (Drop(true), Drop(false)); Good($"a dropped reading costs {drop.Zip(whole).Max(p => p.Second.Speed - p.First.Speed):0.00} m/s", Jerk(drop) < 14);
        var hills = Film("hills", 240, (_, _, f, _) => f.Effort = 0.8f, route: "once_round", begin: 0.3f); double late = 0, best = double.MaxValue;
        for (int lag = -60; lag <= 120; lag += 3) { double sum = 0; for (int i = 120; i < hills.Count - 120; i++) sum += Math.Pow(hills[i].Asked - hills[i - lag].Road, 2); if (sum < best) (best, late) = (sum, lag / 60.0); } Good($"hills are asked {late:0.00} s after the road", Math.Abs(late) < 0.35 && Steps(hills) < 1.6f && Usual(hills) < 0.7f);
        // up to the rocks, there to stand, and the back wheel off the ground
        Spot? mine = null; double at = 0; var work = Film("work", 1500, (t, p, f, _) => { f.Effort = 0.7f; if (mine == null) p.Do(mine = p.Roads.Spots.First(s => s.What == "mine")); if (at == 0 && p.Game.Work != null) at = t; }, until: p => at > 0 && p.Time > at + 14); int from = work.FindIndex(r => r.T >= at);
        var stop = work[from..]; Good($"at work after {at:0} s: from {stop[0].Speed * 3.6f:0} km/h to a stand {Vector3.Distance(stop[^1].At, mine!.At):0.00} m from the bench (it began at {Vector3.Distance(stop[0].At, mine.At):0.00}), pushed {Pushed(stop):0.0} m/s2, jerk {Jerk(stop):0}", stop[^1].Speed == 0 && Jerk(stop) < 40);
        // the keys: ride, sprint, let go, slow down
        var hand = Film("keys", 32, (t, p, _, l) => (l.More, l.Sprint, l.Less) = (t is > 1 and < 3, t is > 8 and < 18, t is > 22 and < 27), keys: true); double press = 1; Good($"keys: cranks move {First(hand, r => r.Turned > hand[0].Turned + 0.035) - press:0.00} s after W, the bike {First(hand, r => r.Ridden > 0.01) - press:0.00} s; Space gives {hand.Where(r => r.T is > 8 and < 9).Last(r => r.T <= 8.4).Watts / 220:0.00} after 0.4 s, {hand.Max(r => r.Watts) / 220:0.00} at most, {hand.Last(r => r.T < 18).Watts / 220:0.00} after 10 s; {hand[^1].Speed:0.0} m/s at the end", Jerk(hand) < 40);
        // the same at any number of frames
        void Does(double t, Play p, Reports f, KeyLegs _) { f.Effort = t % 30 < 3.2 ? 0 : t % 30 < 20.2 ? 0.8f : 1.6f; p.Bike.Steer(0, t is > 30.21 and < 32.21 ? 1 : 0); }
        double Far(string name, float fps, bool uneven = false) { var a = Film(name, 60, Does, fps, uneven); return a[^1].Ridden + a[^1].Speed * (60 - a[^1].T); }
        double sixty = Far("60 FPS", 60); foreach (var (name, fps, un) in new[] { ("30 FPS", 30f, false), ("120 FPS", 120f, false), ("240 FPS", 240f, false), ("uneven", 60f, true) }) { double x = Far(name, fps, un); Good($"{name}: {x:0.0} m in a minute, {(x / sixty - 1) * 100:+0.00;-0.00}% against 60 FPS", Math.Abs(x / sixty - 1) < 0.005); }
        return good ? 0 : 1;
    }
}
