using System.Numerics;
using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Body.Eyes;
using Rider.Body.Gait;
using Rider.Body.Sim;
using static Rider.Body.Tests.Check;

namespace Rider.Body.Tests;

/// <summary>Steering by leaning on the bike, with made-up riders and cameras in many places: `lean [hours]` prints the table, the tests hold it to its marks.</summary>
public static class BikeTests
{
    public static readonly (string Name, Vector3 At, float Hidden)[] Places =
    [
        ("in front", new(0, 1.3f, 2.4f), -1), ("in front, close", new(0, 1.25f, 1.55f), .95f), ("laptop low, close", new(.1f, .75f, 1.7f), -1), ("high on a TV", new(0, 1.9f, 3), -1),
        ("30 degrees aside", new(1.1f, 1.3f, 2.2f), -1), ("60 degrees aside", new(-2, 1.3f, 1.4f), -1), ("straight from the side", new(2.4f, 1.2f, .3f), -1),
    ];
    /// <summary>What makes it harder: no cadence from the bike, few pictures, a poor view, a rider who rocks a lot, one who changes how they sit every few minutes and knocks the camera.</summary>
    public sealed record Case(string Name, bool Cadence = true, float Pictures = 30, float Waver = .008f, float Drops = 0, float Sway = 0, bool Restless = false);
    public static readonly Case[] Cases = [new("as it should be"), new("no cadence known", false), new("15 pictures a second", Pictures: 15), new("poor view", Waver: .02f, Drops: .15f), new("rocks a lot", Sway: .11f), new("sits differently, knocks", Restless: true)];
    public sealed record Count { public int Rides, Learned, Wanted, Caught, Opposite, Wrong; public double Hours, Late; public string Why = ""; public Dictionary<string, int> By = []; }

    /// <summary>One rider: the try first, then an hour of riding with turns, bottles, standing up and sitting up.</summary>
    public static void Ride(int seed, int place, float cadence, double hours, Count c, Case how)
    {
        var dt = 1 / how.Pictures; var rnd = new Random(seed * 7919 + place * 31 + (int)cadence); var (_, at, hidden) = Places[place]; at += new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f) * .2f;
        var body = new MadeUpRider(seed, at) { Cadence = cadence, Sway = .02f + .05f * (float)rnd.NextDouble(), Pitch = .55f + .4f * (float)rnd.NextDouble(), HiddenBelow = hidden, Waver = how.Waver, Drops = how.Drops }; if (how.Sway > 0) body.Sway = how.Sway; var next = 200.0; var usual = .19f + .16f * (float)rnd.NextDouble();
        var lean = new BikeLean(); var ask = new LeanTry(); double t = 0; void Step() { t += dt; lean.Cadence = how.Cadence ? cadence : 0; lean.See(body.Step(t, dt)); }
        while (!ask.Done && !ask.Unclear && t < 90) { Step(); ask.See(lean, Sight.Good, t); body.Over = ask.Part == LeanPart.Left ? -usual : ask.Part == LeanPart.Right ? usual * (.8f + .4f * (float)rnd.NextDouble()) : 0; if (ask.Part == LeanPart.Left && ask.Help.StartsWith("A little")) usual = MathF.Max(usual, .3f); }
        lock (c) { c.Rides++; if (ask.Done) c.Learned++; } if (!ask.Done) return; body.Over = 0;
        int wanted = 0, caught = 0, opposite = 0, wrong = 0; double late = 0; var by = new Dictionary<string, int>(); void Bad(string what) { wrong++; by[what] = by.GetValueOrDefault(what) + 1; }
        void Quiet(double secs, string what) { var end = t + secs; var on = false; while (t < end) { Step(); if (lean.Steer != 0 && !on) Bad(what); on = lean.Steer != 0; } }
        Quiet(4, "after the try"); var until = t + hours * 3600; t += 0;
        while (t < until)
        {
            if (how.Restless && t > next)
            {
                next = t + 120 + rnd.NextDouble() * 240; if (rnd.Next(3) == 0) body.Knocked += new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, 0) * .1f; else body.Pitch = .45f + .55f * (float)rnd.NextDouble();
                Quiet(12, "after sitting differently");
            }
            Quiet(4 + rnd.NextDouble() * 14, "riding"); var r = rnd.NextDouble();
            if (r < .62)
            {
                var way = rnd.Next(2) * 2 - 1; body.Over = way * usual * (.85f + .4f * (float)rnd.NextDouble()); wanted++; double from = t, hold = 1.6 + rnd.NextDouble() * 2.5; var got = false; var bad = false;
                while (t < from + hold) { Step(); if (!got && lean.Steer * way > .3f) { got = true; late += t - from; } if (lean.Steer * way < 0) bad = true; }
                if (got) caught++; if (bad) opposite++; body.Over = 0; var back = t + 1.6; while (t < back) { Step(); if (lean.Steer * way < 0 && !bad) { bad = true; opposite++; } }
            }
            else
            {
                body.OtherHand = rnd.Next(2) == 0; body.Doing = r < .7 ? MadeUpRider.Does.Stands : r < .78 ? MadeUpRider.Does.Bottle : r < .84 ? MadeUpRider.Does.SitsUp : r < .92 ? MadeUpRider.Does.LooksAside : MadeUpRider.Does.WipesFace;
                var what = body.Doing.ToString(); Quiet(body.Doing == MadeUpRider.Does.Stands ? 5 + rnd.NextDouble() * 25 : 2 + rnd.NextDouble() * 5, what); body.Doing = MadeUpRider.Does.Rides; Quiet(3, "after " + what);
            }
        }
        lock (c) { c.Wanted += wanted; c.Caught += caught; c.Opposite += opposite; c.Wrong += wrong; c.Hours += hours; c.Late += late; foreach (var (k, v) in by) c.By[k] = c.By.GetValueOrDefault(k) + v; }
    }

    static void Marks(Count c, double caught, double wrong, string where)
    {
        That(c.Learned == c.Rides, $"{where}: {c.Learned} of {c.Rides} got through the try"); That(c.Caught >= c.Wanted * caught, $"{where}: caught {c.Caught} of {c.Wanted}");
        That(c.Wrong <= wrong * c.Hours + 1, $"{where}: {c.Wrong} wrong turns in {c.Hours:0.0} hours: {string.Join(", ", c.By)}"); That(c.Opposite <= c.Wanted / 200, $"{where}: {c.Opposite} went the other way");
    }
    public static void LeaningIsSeenFromInFront() { foreach (var p in new[] { 0, 1, 2, 3, 4 }) Marks(At(p, .15, 12, Cases[0]), .98, .4, Places[p].Name); }
    public static void LeaningIsSeenFromTheSide() { foreach (var p in new[] { 5, 6 }) Marks(At(p, .15, 12, Cases[0]), .88, 3.5, Places[p].Name); }
    public static void HardCasesStillSteer() { foreach (var how in Cases.Skip(1)) Marks(At(2, .15, 12, how), .97, 1, how.Name); }
    public static void NoLeanNoSteering()
    {
        // somebody who doesn't lean at all is asked again, never let through
        var body = new MadeUpRider(4, Places[0].At); var lean = new BikeLean { Cadence = 80 }; var ask = new LeanTry(); for (var t = 0.0; t < 60; t += 1 / 30.0) { lean.See(body.Step(t, 1 / 30f)); ask.See(lean, Sight.Good, t); }
        That(ask.Part == LeanPart.Left && !lean.Known, $"without a lean the try got to {ask.Part}");
        // and one who leans the same way twice is told so
        lean = new(); ask = new(); for (var t = 0.0; t < 90 && !ask.Unclear; t += 1 / 30.0) { body.Over = ask.Part is LeanPart.Left or LeanPart.Right ? .28f : 0; lean.Cadence = 80; lean.See(body.Step(t, 1 / 30f)); ask.See(lean, Sight.Good, t); }
        That(ask.Unclear, $"the same lean twice ended in {ask.Part}");
    }
    public static void TheBikeKeepsItsLegs()
    {
        // both at once: watts from the bike, turns from the camera; keys still win; without the camera the ride goes on
        var link = new BikeLink(new RiderProfile { Kilograms = 75, Ftp = 200 }, new BikeSettings()) { Pretend = new Steady() }; var seat = new Leaner(); var body = new MadeUpRider(2, Places[0].At); var t = 0.0; link.Lean = seat; seat.Try = new();
        void Go(double secs, float over, bool seen = true) { for (var end = t + secs; t < end; t += 1 / 30.0) { body.Over = over; seat.Cadence(link.Now.Cadence); seat.Pretend(body.Step(t, 1 / 30f), 640, 480, seen ? Sight.Good : Sight.Nobody); link.Pump(t); } }
        while (!seat.Try.Done && t < 60) Go(.1, seat.Try.Part == LeanPart.Left ? -.27f : seat.Try.Part == LeanPart.Right ? .27f : 0); That(seat.Try.Done, "the try ended"); seat.Try = null;
        Go(4, 0); That(link.Now is { Steer: 0, OnFoot: false } && link.Now.Watts > 100, "straight on, with watts"); Go(1.8, .27f); That(link.Now.Steer > .5f && link.Now.Watts > 100, $"right: {link.Now.Steer}"); Go(3, 0); Go(1.8, -.27f); That(link.Now.Steer < -.5f, $"left: {link.Now.Steer}");
        Go(3, 0, false); That(link.Now is { Steer: 0, Connected: true } && link.Now.Watts > 100, "nobody seen, still riding"); link.Lean = null; Go(1, 0); That(link.Now.Watts > 100, "without it");
    }
    sealed class Steady : IPedals { public void Step(float dt, float ftp, out float watts, out float cadence, out float heart) => (watts, cadence, heart) = (150, 80, 0); }

    public static int Table(double hours)
    {
        Console.WriteLine($"{"camera",-26}{"tries passed",14}{"caught",9}{"after",8}{"other way",11}{"wrong an hour",15}");
        for (var place = 0; place < Places.Length; place++) Say(Places[place].Name, At(place, hours, 24, Cases[0]));
        Console.WriteLine("camera in front, laptop low and 30 degrees aside, taken together:");
        foreach (var how in Cases) { var c = new Count(); foreach (var p in new[] { 0, 2, 4 }) At(p, hours, 12, how, c); Say(how.Name, c); }
        return 0;
        static void Say(string name, Count c) => Console.WriteLine($"{name,-26}{c.Learned + " of " + c.Rides,14}{100.0 * c.Caught / Math.Max(1, c.Wanted),8:0.0}%{c.Late / Math.Max(1, c.Caught),7:0.00}s{c.Opposite,11}{c.Wrong / Math.Max(.01, c.Hours),15:0.00}   {string.Join(", ", c.By.OrderByDescending(x => x.Value).Take(5).Select(x => x.Key + " " + x.Value))}");
    }
    static Count At(int place, double hours, int riders, Case how, Count? into = null) { var c = into ?? new Count(); Parallel.For(0, riders, i => Ride(i + 1, place, 60 + i * 10 % 60, hours, c, how)); return c; }
}
