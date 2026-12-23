using Rider.Bike;
using Rider.Body.Eyes;
using Rider.Body.Gait;
using Rider.Body.Sim;
using static Rider.Body.Tests.Check;

namespace Rider.Body.Tests;

/// <summary>Movements made up joint by joint, where the truth is known.</summary>
public static class MovementTests
{
    /// <summary>A person, the thinking behind the camera, and a clock.</summary>
    sealed class Try(int seed = 1, float fps = 30, JogProfile? who = null)
    {
        public readonly MadeUp Body = new(seed); public readonly Jogger Jogger = new(who ?? new()); public double Time; public readonly List<Press> Presses = [];
        public float Most, Least = 9, Mean; int n;
        public BodyNow For(double seconds, bool seen = true)
        {
            Most = -9; Least = 9; Mean = 0; n = 0; var end = Time + seconds;
            while (Time < end - 1e-6)
            {
                Time += 1 / fps; var s = Body.Step(Time, 1 / fps); var p = Jogger.See(seen, s, Time + .03); if (p != Press.None) Presses.Add(p);
                var e = Jogger.Step(0).Effort; Most = Math.Max(Most, e); Least = Math.Min(Least, e); Mean += (e - Mean) / ++n;
            }
            return Jogger.Step(0);
        }
    }

    public static void EveryStepIsCounted()
    {
        foreach (var fps in new[] { 30f, 24, 15 })
            foreach (var (rate, lift) in new[] { (100f, .3f), (130, .6f), (160, .35f), (180, .2f), (210, .3f), (230, .5f) })
            {
                var t = new Try(3, fps); t.For(2); t.Body.Rate = rate; t.Body.Lift = lift; var now = t.For(60);
                Near(t.Jogger.Count, t.Body.Taken, fps < 20 && rate > 200 ? 6 : 2, $"steps at {rate} a minute, {fps} pictures a second"); Near(now.Cadence, rate / 2, rate * .06, $"strides a minute at {rate} steps");
            }
    }
    public static void ShufflingCountsStandingDoesNot()
    {
        var t = new Try(); t.For(60); That(t.Jogger.Count == 0, $"standing for a minute counted {t.Jogger.Count}");
        t.Body.Rate = 190; t.Body.Lift = .1f; t.Body.Bounce = .02f; t.Body.Waver = .006f; t.For(30); Near(t.Jogger.Count, t.Body.Taken, 6, "small quick steps");
    }
    public static void ArmsAreNotLegs()
    {
        foreach (var arms in new[] { MadeUp.Arms.Wave, MadeUp.Arms.Jacks })
            foreach (var legs in new[] { .8f, .1f })
            {
                var t = new Try(); t.Body.Hands = arms; t.Body.Feet = t.Body.Knees = legs; t.For(40);
                That(t.Jogger.Count == 0, $"{arms} with legs {(legs > .5f ? "seen" : "hidden")} counted {t.Jogger.Count} steps"); That(t.Presses.Count == 0, $"{arms} pressed a button");
            }
    }
    public static void SquatsAndSwayingAreNotSteps()
    {
        var t = new Try(); for (var i = 0; i < 1200; i++) { t.Body.Squat = (1 - MathF.Cos(i * .1f)) / 2; t.Body.Aside = .15f * MathF.Sin(i * .13f); t.For(1 / 30.0); }
        That(t.Jogger.Count == 0, $"squats counted {t.Jogger.Count}");
    }
    public static void KneesAloneAreEnough()
    {
        var t = new Try(); t.Body.Feet = .1f; t.Body.Rate = 160; t.Body.Lift = .4f; var now = t.For(40); Near(t.Jogger.Count, t.Body.Taken, 3, "steps by the knees"); That(now.Effort > .4f, "effort by the knees");
    }
    public static void TheBounceIsEnoughWhenLegsAreHidden()
    {
        var t = new Try(); t.Body.Feet = t.Body.Knees = .1f; t.Body.Rate = 160; t.Body.Bounce = .1f; t.For(40); Near(t.Jogger.Count, t.Body.Taken, 8, "steps by the bounce");
    }
    public static void HeadAndShouldersAreEnough()
    {
        // a quiet walk, a brisk one and a jog, with the picture ending at the thighs and at the chest
        foreach (var hips in new[] { .8f, .1f })
            foreach (var (rate, bounce, sway) in new[] { (95f, .03f, .025f), (120, .035f, .02f), (165, .08f, .012f) })
            {
                var t = new Try(4); (t.Body.Feet, t.Body.Knees, t.Body.Hips) = (.1f, .1f, hips); t.For(4); That(t.Jogger.Count == 0, "standing first");
                (t.Body.Rate, t.Body.Bounce, t.Body.Sway) = (rate, bounce, sway); var from = t.Time; while (t.For(.1).Effort < .1f && t.Time < from + 9) { } That(t.Time - from < 3, $"{rate} steps: noticed after {t.Time - from:0.0} s");
                var now = t.For(40); Near(t.Jogger.Count, t.Body.Taken, t.Body.Taken * .08 + 3, $"{rate} steps, hips {hips}"); Near(t.Jogger.Pace, rate, rate * .05, "steps a minute"); That(MathF.Abs(now.Steer) < .1f, "walking steers nothing");
                t.Body.Aside = .4f; That(t.For(.5).Steer > .5f, "a side step steers"); t.Body.Aside = 0; t.For(3); t.Body.Rate = 0; t.For(1.2); That(t.For(.1).Effort < .1f, "standing again");
            }
    }
    public static void HeadAndShouldersAloneAreNotFooled()
    {
        foreach (var arms in new[] { MadeUp.Arms.Down, MadeUp.Arms.Wave, MadeUp.Arms.Jacks }) { var t = new Try(6); t.Body.Hands = arms; t.Body.Feet = t.Body.Knees = t.Body.Hips = .1f; t.For(60); That(t.Jogger.Count == 0, $"{arms} counted {t.Jogger.Count}"); }
        var s = new Try(7); s.Body.Feet = s.Body.Knees = s.Body.Hips = .1f; for (var i = 0; i < 1800; i++) { s.Body.Over = .25f * MathF.Sin(i * .1f); s.Body.Aside = .1f * MathF.Sin(i * .037f); s.For(1 / 30.0); } That(s.Jogger.Count == 0, $"leaning about counted {s.Jogger.Count}");
        s = new(8); s.Body.Feet = s.Body.Knees = .1f; for (var i = 0; i < 1800; i++) { s.Body.Squat = (1 - MathF.Cos(i * .1f)) / 2; s.For(1 / 30.0); } That(s.Jogger.Count == 0, $"squats counted {s.Jogger.Count}");
    }
    public static void LegsMayComeAndGo()
    {
        var t = new Try(9); t.Body.Rate = 110; t.Body.Bounce = .035f; t.Body.Lift = .3f; for (var i = 0; i < 20; i++) { (t.Body.Feet, t.Body.Knees, t.Body.Hips) = (i % 4) switch { 0 => (.8f, .8f, .8f), 1 => (.1f, .8f, .8f), 2 => (.1f, .1f, .8f), _ => (.1f, .1f, .1f) }; t.For(5); That(MathF.Abs(t.Jogger.Step(0).Steer) < .15f, "nothing steers"); }
        Near(t.Jogger.Count, t.Body.Taken, t.Body.Taken * .1, "steps while the legs come and go");
    }
    public static void TheSetupWorksWithoutLegs()
    {
        var j = new Jogger(new()); var u = new Setup(true); j.Setup = u; var b = new MadeUp { Feet = .1f, Knees = .1f, Hips = .1f, Bounce = .035f }; double t = 0;
        while (!u.Done && t < 200) { t += 1 / 30.0; b.Rate = u.Part is Part.Jog or Part.Aside ? 100 : u.Part == Part.Sprint ? 130 : 0; b.Aside = u.Part == Part.Aside ? .4f : 0; j.See(true, b.Step(t, 1 / 30f), t); u.See(j, Sight.LegsHidden, t); }
        That(u.Done && t < 110 && j.Who.Chat > 0, $"the setup took {t:0} s and is in {u.Part}");
    }
    public static void WalkingAndJoggingChangeByThemselves()
    {
        foreach (var legs in new[] { .8f, .1f })
        {
            var t = new Try(5); void As(float rate, float lift, float bounce, float sway) => (t.Body.Rate, t.Body.Lift, t.Body.Bounce, t.Body.Sway) = (rate, lift, bounce, sway); t.Body.Feet = t.Body.Knees = legs;
            As(155, .3f, .25f, .012f); t.For(12); t.Jogger.Who = new() { Chat = t.Jogger.Working, Rate = 155, Lift = .3f, Ready = true }; t.For(60); That(!t.Jogger.Walks, "a jogger jogs"); Near(t.Mean, .65, .08, "an easy jog");
            As(100, .22f, .03f, .02f); var from = t.Time; while (!t.Jogger.Walks && t.Time < from + 20) t.For(.1); That(t.Time - from is > 3 and < 9, $"a walk was noticed after {t.Time - from:0.0} s"); t.For(40); t.For(10); Near(t.Mean, .65, .08, "an easy walk is as good"); That(!t.Jogger.Who.Guessed && t.Jogger.Who.Other is { Guessed: false }, "both are known now");
            // quicker and higher, as a skill may ask, is still a walk
            As(132, .22f, .02f, .02f); t.For(20); That(t.Jogger.Walks, "quick feet are no jog"); As(92, .6f, .035f, .025f); t.For(20); That(t.Jogger.Walks, "high knees are no jog");
            var walk = t.Jogger.Who; As(155, .3f, .25f, .012f); from = t.Time; while (t.Jogger.Walks && t.Time < from + 20) t.For(.1); That(t.Time - from is > 3 and < 9, $"a jog was noticed after {t.Time - from:0.0} s"); t.For(5); t.For(10); Near(t.Mean, .65, .08, "the old easy jog"); That(t.Jogger.Who.Other!.Chat == walk.Chat, "the walk is kept");
            As(0, .3f, .09f, 0); t.For(30); That(!t.Jogger.Walks, "standing changes nothing"); t.Jogger.Swap(); That(t.Jogger.Walks && t.Jogger.Swapped && t.Jogger.Learned, "one press does it too");
            // nothing changes by itself while something is asked
            t.Jogger.Free = false; As(155, .3f, .25f, .012f); t.For(20); That(t.Jogger.Walks, "never in the middle of a fight");
        }
        float jog = 0, slow = 0; for (var i = 0; i < 600; i++) { jog = RunModel.Step(jog, 1 / 60f, .65f, 0); slow = RunModel.Step(slow, 1 / 60f, .65f, 0, true); } Near(slow / jog, RunModel.Walk, .01, "only the way is shorter");
    }
    public static void StoppingIsSeenWithinASecond()
    {
        foreach (var rate in new[] { 110f, 150, 180 })
        {
            // with the smoothing that the bike's link puts on top
            var link = new BikeLink(new RiderProfile(), new BikeSettings()); var t = new Try(); link.Body = t.Jogger; t.Body.Rate = rate; t.Body.Lift = .4f;
            void Run(double s) { for (var i = 0; i < s * 30; i++) { t.For(1 / 30.0); link.Pump(t.Time); } }
            t.For(12); t.Jogger.Who = t.Jogger.Who with { Chat = t.Jogger.Working }; Run(10); Near(link.Now.Effort, .65, .06, "the chatting jog"); That(link.Now.OnFoot, "on foot");
            t.Body.Rate = 0; var from = t.Time; while (link.Now.Effort > .4f && t.Time < from + 5) Run(.03);
            That(t.Time - from < 1.35, $"stopping from {rate} steps took {t.Time - from:0.00} s to drop under 0.40"); Console.WriteLine($"        stop from {rate}: {t.Time - from:0.00} s");
        }
    }
    public static void EqualEffortForEverybody()
    {
        // a runner, a walker with sore knees: each at their own chatting pace and their own sprint
        foreach (var (gentle, rate, lift, bounce, fast, high) in new[] { (false, 165f, .45f, .1f, 215f, .75f), (false, 145, .25f, .07f, 190, .4f), (true, 95, .25f, .02f, 130, .45f) })
        {
            var t = new Try(5, 30, new JogProfile { Gentle = gentle }); t.Jogger.Follows = false; (t.Body.Rate, t.Body.Lift, t.Body.Bounce) = (rate, lift, bounce);
            t.For(15); t.Jogger.Who = t.Jogger.Who with { Chat = t.Jogger.Working }; t.For(5); Near(t.Mean, .65, .07, "chatting");
            (t.Body.Rate, t.Body.Lift) = (fast, high); t.For(3); if (!gentle) { t.Jogger.Who = t.Jogger.Who with { Sprint = t.Jogger.Working }; } t.For(4); That(t.Mean > 1.4f, $"a sprint reads {t.Mean:0.00} (gentle {gentle})");
            t.Body.Rate = rate * .6f; t.Body.Lift = lift * .7f; t.For(3); t.For(4); That(t.Mean < .45f, $"slowing down reads {t.Mean:0.00}");
        }
    }
    public static void SideStepsSteerAndJoggingDoesNot()
    {
        var t = new Try(); t.Body.Rate = 160; t.For(5); float worst = 0; for (var i = 0; i < 600; i++) { t.Body.Aside = .05f * MathF.Sin(i * .02f); worst = Math.Max(worst, Math.Abs(t.For(1 / 30.0).Steer)); } That(worst < .12f, $"jogging straight steers {worst:0.00}");
        t.Body.Aside = .45f; var from = t.Time; while (t.For(1 / 30.0).Steer < .7f && t.Time < from + 2) { } That(t.Time - from < .3, $"a side step took {t.Time - from:0.00} s to steer");
        t.Body.Aside = 0; t.For(.6); t.Body.Aside = -.45f; That(t.For(.4).Steer < -.7f, "a step to the left"); t.Body.Aside = 0; Near(t.For(1.5).Steer, 0, .1, "back in the middle");
        t.Body.Over = .3f; That(t.For(.6).Steer > .3f, "leaning to the right"); t.Body.Over = 0; t.For(1);
        t.Jogger.Who = t.Jogger.Who with { Mirrored = true }; t.For(4); t.Body.Aside = .45f; That(t.For(.4).Steer < -.6f, "a mirrored camera turns it round");
    }
    public static void DriftingAwayDoesNotSteerForGood()
    {
        var t = new Try(); t.Body.Rate = 160; t.For(4); for (var i = 0; i < 1800; i++) { t.Body.Aside += .6f / 1800; t.For(1 / 30.0); } Near(t.Jogger.Step(0).Steer, 0, .12, "steering after drifting 60 cm in a minute");
    }
    public static void HandsPress()
    {
        var t = new Try(); t.Body.Rate = 150; t.For(4); t.Body.Hands = MadeUp.Arms.OneUp; t.For(1.5); That(t.Presses is [Press.Ok], "one hand is Ok, once: " + string.Join(",", t.Presses));
        t.Body.Hands = MadeUp.Arms.Swing; t.For(1); t.Body.Hands = MadeUp.Arms.BothUp; t.For(1.5); t.Body.Hands = MadeUp.Arms.OneUp; t.For(1.5); That(t.Presses is [Press.Ok, Press.Back], "both are Back, and lowering one is nothing: " + string.Join(",", t.Presses));
    }
    public static void LostSightPausesAndComesBack()
    {
        var t = new Try(); t.Body.Rate = 160; t.For(8); That(t.Jogger.Step(0).Seen, "seen"); t.For(.4, false); That(t.Jogger.Step(0).Seen, "a short gap is nothing"); var now = t.For(1.2, false); That(!now.Seen && now.Effort == 0 && now.Cadence == 0, "lost");
        now = t.For(4); That(now.Seen && now.Effort > .3f, "back again");
    }
    public static void SetupTakesUnderTwoMinutes()
    {
        foreach (var mirrored in new[] { false, true })
            foreach (var gentle in new[] { false, true })
            {
                var j = new Jogger(new()); var u = new Setup(gentle); j.Setup = u; var b = new MadeUp(); double t = 0; var way = mirrored ? -1 : 1; Part was = Part.Place; double at = 0;
                while (!u.Done && t < 200)
                {
                    t += 1 / 30.0; if (u.Part != was) { was = u.Part; at = t; }
                    b.Rate = u.Part is Part.Jog or Part.Aside ? gentle ? 105 : 155 : u.Part == Part.Sprint ? gentle ? 135 : 220 : 0; b.Aside = u.Part == Part.Aside && t - at > 2 ? .4f * way : 0; b.Lift = u.Part == Part.Sprint ? .5f : .3f; b.Bounce = gentle ? .02f : .08f;
                    j.See(true, b.Step(t, 1 / 30f), t); u.See(j, Sight.Good, t);
                }
                That(u.Done && t < 100, $"setup ended after {t:0} s in {u.Part}"); That(j.Who.Mirrored == mirrored, "the mirror was noticed"); That(j.Who.Ready && j.Who.Chat > 0 && j.Who.Sprint > j.Who.Chat && j.Who.Rate > 0 && j.Who.Lift > 0, $"what was measured: {j.Who}");
            }
    }
    public static void TheWayDependsOnEffortAlone()
    {
        static float Settled(float e, float s) { float v = 0; for (var i = 0; i < 600; i++) v = RunModel.Step(v, 1 / 60f, e, s); return v; }
        That(Settled(.65f, 0) is > 5.5f and < 7, $"a jog goes {Settled(.65f, 0):0.0} m/s"); That(Settled(.65f, .08f) < Settled(.65f, 0) * .75f, "uphill is slower"); That(Settled(.65f, -.08f) > Settled(.65f, 0) * 1.1f, "downhill is faster");
        That(Settled(0, -.1f) == 0, "nobody rolls downhill on foot"); That(float.IsFinite(RunModel.Step(float.NaN, 1, float.NaN, float.NaN)), "nonsense in, a number out");
        var bike = RideModel.Settled(.65f * 200, 84, BikeAsk.Road(0)); Console.WriteLine($"        jog {Settled(.65f, 0):0.0} m/s, bike at 200 W {bike:0.0}, at the first guess {RideModel.Settled(.65f * 112, 84, BikeAsk.Road(0)):0.0}; up 6%: {Settled(.65f, .06f):0.0} and {RideModel.Settled(130, 84, BikeAsk.Road(.06f)):0.0}");
    }
    public static void GettingFitterIsNoticedSlowly()
    {
        var f = new Fitness(new JogProfile { Chat = 1.4f, Sprint = 2.6f }); for (var i = 0; i < 540; i++) f.Step(1, 1.1f, 0); That(f.Who.Chat == 1.4f, "nine hard minutes change nothing");
        for (var i = 0; i < 7200; i++) f.Step(1, 1.1f, 0); That(f.Who.Chat is > 1.41f and < 1.49f, $"after two hours: {f.Who.Chat:0.00}");
    }
    public static void CareSpeaksUp()
    {
        var c = new Care(); var said = new List<string>(); for (var i = 0; i < 27 * 60; i++) { c.Step(1, .7f); if (c.TryAdvice(out var a)) said.Add(a); } That(said.Count == 2, "an easy start and a break: " + string.Join(" / ", said)); That(c.Ceiling > 1.6f, "warm by now"); That(new Care().Ceiling < .8f, "cold at first");
    }
}
