using Rider.Bike;
using Rider.Body.Eyes;
using Rider.Body.Gait;
using Rider.Body.Sim;
using Rider.Rules;
using Legs = Rider.Rules.Legs;
using static Rider.Body.Tests.Check;

namespace Rider.Body.Tests;

/// <summary>
/// Whether people on their feet can do what the game asks: made-up people with their own size, tempo and habits go through the setup, read the bar on the screen like anybody and do each
/// skill, seen only through the thinking behind the camera. Beside them somebody rides a bike with the same reactions. `play` prints the table.
/// </summary>
public static class PlayTests
{
    /// <param name="Rate">Steps a minute when nothing is asked, how fast the feet can go, and how high they and the knees come usually and at most (0.1 is five centimetres).</param>
    public sealed record Somebody(string Name, bool Gentle, float Rate, float Fastest, float Lift, float Highest, float Bounce);
    public static readonly Somebody[] People =
    [
        new("jogger", false, 158, 225, .30f, .80f, .08f), new("light jogger", false, 178, 235, .20f, .75f, .06f), new("tall jogger", false, 142, 200, .35f, .75f, .09f), new("shuffler", false, 152, 205, .09f, .45f, .04f),
        new("marcher", true, 112, 145, .35f, .65f, .02f), new("walker", true, 100, 138, .16f, .45f, .015f), new("slow walker", true, 84, 118, .12f, .36f, .01f),
    ];

    /// <summary>One person before the camera: does what they are told a second late, and never quite evenly.</summary>
    public sealed class Player
    {
        public readonly Somebody Who; public readonly Jogger Jogger = new(new()); public readonly MadeUp Body; public double Time; public bool Ready; readonly Random chance; float rate, lift, push = .65f, wander, wantRate, wantLift; double nextLook;
        public Player(Somebody who, int seed) { Who = who; Body = new(seed); chance = new(seed * 31); (wantRate, wantLift) = (rate, lift) = (who.Rate, who.Lift); Setup(); }
        void Setup()
        {
            var u = new Setup(Who.Gentle); Jogger.Setup = u; var was = Part.Place; var at = 0.0;
            while (!u.Done && Time < 240)
            {
                if (u.Part != was) (was, at) = (u.Part, Time); var on = u.Part is Part.Jog or Part.Aside or Part.Sprint; Body.Aside = u.Part == Part.Aside && Time - at > 2 ? .4f : 0;
                Move(on ? u.Part == Part.Sprint ? Who.Fastest * .95f : Who.Rate : 0, u.Part == Part.Sprint ? Who.Highest * .8f : Who.Lift); u.See(Jogger, Sight.Good, Time);
            }
            Jogger.Setup = null; Jogger.Free = false; Ready = u.Done;
        }
        void Move(float r, float l)
        {
            const float dt = 1 / 30f; Time += dt; wander += (float)(chance.NextDouble() - .5) * .05f - wander * dt / 2; rate += (r - rate) * dt / .5f; lift += (l - lift) * dt / .4f;
            Body.Rate = r <= 0 ? 0 : rate * (1 + wander * .5f); Body.Lift = Math.Clamp(lift * (1 + wander * 2), .02f, 1); Body.Bounce = Who.Bounce * Math.Clamp(1.4f - .4f * rate / Who.Rate, .5f, 1.2f); Jogger.See(true, Body.Step(Time, dt), Time + .03);
        }
        /// <summary>One picture's time of doing what is asked. Harder is a little faster and higher, unless knees or feet are asked for; then the other one gives.</summary>
        public BodyNow Do(in Stretch s, float asks)
        {
            if (Time >= nextLook)
            {
                nextLook = Time + .5 + chance.NextDouble() * .4; var e = Jogger.Step(0).Effort; var mid = s.High > 3 ? s.Low * 1.1f : (s.Low + s.High) / 2; mid *= asks; var half = Math.Max(.03f, (s.High > 3 ? .2f : (s.High - s.Low) / 2 * asks));
                var off = Math.Abs(e - mid) < half * .5f ? 0 : Math.Clamp(mid - e, -.35f, .35f); push = Math.Clamp(push + off * .45f, 0, 1.6f);
                var k = push / .65f; var up = Math.Max(0, k - 1); wantRate = Math.Min(Who.Fastest, Who.Rate * (k < 1 ? .65f + .35f * k : 1 + .22f * up)); wantLift = Math.Min(Who.Highest, Who.Lift * (k < 1 ? .65f + .35f * k : 1 + .9f * up));
                var now = Jogger.Step(0);
                if (s.Legs == Legs.Heavy) { high = Math.Clamp(high + (now.Knees >= Ride.HighKnees * 1.05f ? -.02f : .1f), Who.Lift, Who.Highest); wantLift = high; wantRate = Math.Clamp(wantRate + (off < 0 ? -12 : off > 0 ? 6 : 0), Who.Rate * .62f, Who.Fastest * .9f); }
                else if (s.Legs == Legs.Quick) { fast = Math.Clamp(fast + (now.Cadence >= Ride.QuickStrides * 1.03f ? -3 : 8), Who.Rate, Who.Fastest); wantRate = fast; wantLift = Math.Max(Who.Lift * .35f, wantLift * .6f); }
                else (high, fast) = (Who.Lift * 1.5f, Who.Rate * 1.1f);
            }
            Move(wantRate, wantLift); return Jogger.Step(0);
        }
        float high, fast;
    }

    /// <summary>The same reactions on a bike: watts that waver, legs that turn as asked.</summary>
    sealed class Cyclist(int seed) { readonly Random chance = new(seed); float e = .65f, turn = 80, wander; public Pedal Do(in Stretch s, float asks) { const float dt = 1 / 30f; wander += (float)(chance.NextDouble() - .5) * .05f - wander * dt / 2; e += ((s.High > 3 ? s.Low * 1.1f : (s.Low + s.High) / 2) * asks - e) * dt / 1.2f; turn += ((s.To == 0 ? 80 : (s.From + s.To) / 2f) - turn) * dt / 1.2f; return new(e * (1 + wander), turn * (1 + wander)); } }

    /// <summary>How much of a skill's time counts, over four rounds. The parts are the hard ones to meet.</summary>
    static (float All, float Heavy, float Quick) Share(Func<Stretch, Pedal> person, Way way)
    {
        int n = 0, fits = 0, h = 0, hf = 0, q = 0, qf = 0; for (var t = 0.0; t < way.Seconds * 4; t += 1 / 30.0) { var s = way.At(t); var p = person(s); var was = way.At(Math.Max(0, t - 2)); var ok = s.Fits(p) || !was.Equals(s) && was.Fits(p); if (t < way.Seconds) continue; n++; if (ok) fits++; if (s.Legs == Legs.Heavy) { h++; if (ok) hf++; } if (s.Legs == Legs.Quick) { q++; if (ok) qf++; } }
        return (fits / (float)n, h == 0 ? float.NaN : hf / (float)h, q == 0 ? float.NaN : qf / (float)q);
    }
    static Pedal Feet(Player p, in Stretch s, float asks) { var b = p.Do(s, asks); return new(b.Effort / asks, b.Cadence, b.Steer, OnFoot: true, Knees: b.Knees, Walks: p.Who.Gentle); }

    /// <summary>A side step that is held goes on steering, and coming back from it never steers the other way.</summary>
    public static void ASideStepComesBackToNothing()
    {
        var j = new Jogger(new() { Chat = 1, Sprint = 2.4f, Ready = true }); var b = new MadeUp { Rate = 155 }; double t = 0; float wrong = 0; void Go(double s, float to) { for (double end = t + s; t < end;) { t += 1 / 30.0; b.Aside += Math.Clamp(to - b.Aside, -.04f, .04f); j.See(true, b.Step(t, 1 / 30f), t); wrong = MathF.Min(wrong, j.Step(0).Steer); } }
        Go(10, 0); Go(.6, .4f); That(j.Step(0).Steer > .8f, "it steers within 0.6 s"); Go(6, .4f); That(j.Step(0).Steer > .8f, "and goes on for as long as it is held"); Go(3, 0); That(wrong > -.05f, $"coming back steered the other way by {wrong:0.00}"); Near(j.Step(0).Steer, 0, .01, "the middle");
    }
    public static void QuickAndHighAreOnesOwn()
    {
        That(Ride.QuickStrides * 2 == Own.Quick && Ride.HighKnees == Own.High, "the game's marks moved: move them in Own too");
        var walker = new JogProfile { Chat = .25f, Rate = 100, Lift = .16f }; Near(Own.Steps(Own.QuickFor(walker), walker), 170, .1, "a walker's quick feet"); Near(Own.Knees(Own.HighFor(walker), walker), .55, .001, "a walker's high knees"); That(Own.QuickFor(walker) is > 105 and < 120, "clearly quicker than an easy walk");
        foreach (var who in new[] { new JogProfile(), walker, new() { Rate = 158, Lift = .3f }, new() { Rate = 180, Lift = .7f }, new() { Rate = 60, Lift = .02f }, new() { Rate = float.NaN, Lift = float.PositiveInfinity } })
        {
            float was = -1, high = -1; for (var r = 0f; r <= 320; r++) { var s = Own.Steps(r, who); That(s >= r && s > was, $"never harder, never backwards: {r} {s}"); was = s; }
            for (var l = 0f; l <= 1; l += .01f) { var k = Own.Knees(l, who); That(k >= l - 1e-5f && k > high && k <= 1.0001f, $"knees {l} {k}"); high = k; } That(Own.Steps(who.Rate is > 0 and < 170 ? who.Rate : 150, who) < 170, "the easy pace alone is never quick feet");
        }
    }
    public static void EverybodyCanDoTheSkills()
    {
        foreach (var (name, knees, feet) in new[] { ("jogger", .55f, .8f), ("tall jogger", .4f, .8f), ("marcher", .25f, .8f), ("walker", .45f, .35f) })
        {
            var who = People.First(p => p.Name == name); var k = Enumerable.Range(1, 3).Average(i => { var p = new Player(who, i); That(p.Ready, name + " got through the setup"); return Share(s => Feet(p, s, 1), Ways.All.First(w => w.Name == "The grind")).Heavy; });
            var q = Enumerable.Range(1, 3).Average(i => { var p = new Player(who, i); return Share(s => Feet(p, s, 1), Ways.All.First(w => w.Name == "The spindle")).Quick; }); Console.WriteLine($"        {name}: high knees {k * 100:0}%, quick feet {q * 100:0}% of the time"); That(k > knees && q > feet, $"{name}: {k:0.00} {q:0.00}");
        }
    }
    public static void ASlowWalkIsCounted()
    {
        foreach (var (rate, lift) in new[] { (84f, .12f), (84f, .08f), (100f, .1f), (75f, .15f) }) { var s = new Steps(); var b = new MadeUp(3) { Rate = rate, Lift = lift, Bounce = .01f }; for (var t = 0.0; t < 60; t += 1 / 30.0) s.See(b.Step(t, 1 / 30f)); That(s.Count > b.Taken * .93, $"{rate:0} a minute, {lift * 55:0} cm: {s.Count} of {b.Taken}"); }
    }

    /// <summary>How even the numbers are while somebody keeps one even pace, and how low a foot may come up: `even`.</summary>
    internal static int Even()
    {
        Console.WriteLine("steps lift |  easy: seen  effort +-  | quicker and lower: steps seen");
        foreach (var (rate, lift, bounce) in new[] { (158f, .3f, .08f), (152, .09f, .04f), (112, .35f, .02f), (100, .16f, .015f), (84, .12f, .01f), (84, .08f, .01f), (100, .06f, .01f), (150, .05f, .02f), (170, .07f, .02f), (130, .05f, .01f) })
        {
            var j = new Jogger(new()); var b = new MadeUp(3) { Rate = rate, Lift = lift, Bounce = bounce }; double t = 0; var went = new List<float>(); int seen = 0, all = 0; var chat = 0f;
            for (; t < 20; t += 1 / 30.0) { j.See(true, b.Step(t, 1 / 30f), t); if (t > 8) chat += j.Working / 360; }
            j.Who = new() { Chat = Math.Max(.1f, chat), Sprint = 2 * chat }; int from = j.Count, real = b.Taken; var lifts = new List<float>(); var rates = new List<float>();
            for (; t < 80; t += 1 / 30.0) { j.See(true, b.Step(t, 1 / 30f), t); all++; if (j.Pace > 0) { seen++; went.Add(j.Step(0).Effort); lifts.Add(j.Lifting); rates.Add(j.Pace); } }
            static string Sd(List<float> v) => v.Count == 0 ? "-" : $"{v.Average():0.00}+-{Math.Sqrt(v.Select(x => (x - v.Average()) * (x - v.Average())).Average()):0.00}";
            Console.WriteLine($"{rate,5:0} {lift:0.00} ({lift * 55:0.0} cm) | steps {j.Count - from}/{b.Taken - real}, there {100.0 * seen / all:0}% | effort {Sd(went)} lift {Sd(lifts)} rate {Sd(rates)}");
        }
        return 0;
    }

    public static int Table(float asks)
    {
        var rows = new string[Ways.All.Length + 4]; var all = new (float, float, float)[People.Length + 1, Ways.All.Length]; var setups = new string[People.Length];
        Parallel.For(0, (People.Length + 1) * Ways.All.Length, i => { int who = i / Ways.All.Length, w = i % Ways.All.Length; if (who == 0) { var c = new Cyclist(w + 1); all[0, w] = Share(s => c.Do(s, asks) is var p ? p with { Effort = p.Effort / asks } : p, Ways.All[w]); } else { var p = new Player(People[who - 1], w + 1); setups[who - 1] = p.Ready ? $"{p.Jogger.Who.Chat:0.00}/{p.Jogger.Who.Sprint:0.00}" : "stuck"; all[who, w] = Share(s => Feet(p, s, asks), Ways.All[w]); } });
        Console.WriteLine($"{"share of time that counts",-26}{"cyclist",13}" + string.Concat(People.Select(p => $"{p.Name,13}"))); Console.WriteLine($"{"setup: chat/sprint",-39}" + string.Concat(setups.Select(s => $"{s,13}")));
        for (var w = 0; w < Ways.All.Length; w++) Console.WriteLine($"{Ways.All[w].Skill + ", " + Ways.All[w].Name,-26}" + string.Concat(Enumerable.Range(0, People.Length + 1).Select(i => { var (a, h, q) = all[i, w]; return $"{$"{a * 100:0}" + (float.IsNaN(h) ? "" : $" k{h * 100:0}") + (float.IsNaN(q) ? "" : $" q{q * 100:0}"),13}"; })));
        // the three ways to fight, a minute each
        foreach (var style in Enum.GetValues<Style>())
        {
            var ask = style switch { Style.Melee => new Stretch(60, .9f, 1.05f, 50, 70, ""), Style.Ranged => new Stretch(60, .6f, .9f, 100, 110, ""), _ => new Stretch(60, .7f, .85f, 0, 0, "") };
            string One(Func<Pedal> person) { float mean = .65f, steady = 0, sum = 0; var n = 0; for (var t = 0.0; t < 70; t += 1 / 30.0) { var p = person(); mean += (p.Effort - mean) / 120; var off = MathF.Abs(p.Effort - mean) / MathF.Max(mean, .3f); var near = p.OnFoot ? .1f : .07f; steady += ((off < near ? 1 : off < near * 2 ? .4f : 0) - steady) / 45; if (t > 10) { sum += Fight.Quality(style, p, steady); n++; } } return $"{sum / n,13:0.00}"; }
            var c = new Cyclist(5); Console.WriteLine($"{"Fight, " + style,-26}" + One(() => c.Do(ask, 1)) + string.Concat(People.Select(w => { var p = new Player(w, 5); return One(() => Feet(p, ask, 1)); })));
        }
        return 0;
    }
}
