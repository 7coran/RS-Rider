using System.Buffers.Binary;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Tongues;

/// <summary>Bikes that are their own trainer, and the ways in which gym bikes stretch the standard.</summary>
public static class SmartBikeTests
{
    static Gathering Meet(params IRadio[] things) => new(new(), things);

    // ---------- the standard, as it is really spoken ----------
    public static void PromisedButMissingFieldsAreForgiven()
    {
        // 20 km/h, 80 rpm, 150 W; energy and pulse promised, nothing of them sent
        Check.That(Sensors.BikeData(Convert.FromHexString("4403D007A0009600"), out var s) && s.Watts == 150 && s.Cadence == 80 && float.IsNaN(s.Heart), "what is there counts");
        Check.That(!Sensors.BikeData(Convert.FromHexString("4403D007A00096"), out _), "half a number is none");
        // the three-byte distance and the two-byte resistance level come before the watts
        Check.That(Sensors.BikeData(Convert.FromHexString("7402" + "D007" + "A000" + "010203" + "0800" + "9600" + "8C"), out s) && s.Watts == 150 && s.Heart == 140, "all of it in its place, got " + s.Watts + " W and " + s.Heart);
        // the second half of a message that came in two: no speed, for the first bit says so
        Check.That(Sensors.BikeData(Convert.FromHexString("41009600"), out s) && s.Watts == 150 && float.IsNaN(s.WheelSpeed) && float.IsNaN(s.Cadence), "the second half");
    }

    public static void OtherMachinesAreNoBikes()
    {
        Check.That(Machine.MayBeBike([1, 0x20, 0]) && Machine.MayBeBike([1, 0x21, 0]) && Machine.MayBeBike([]) && Machine.MayBeBike([1, 0, 0]) && Machine.MayBeBike([1, 0, 0x20]), "bikes, and who doesn't say");
        Check.That(!Machine.MayBeBike([1, 1, 0]) && !Machine.MayBeBike([1, 0x10, 0]) && !Machine.MayBeBike([0, 2, 0]), "treadmill, rower, cross trainer");
        var mill = new SimGymBike("sim:1") { Kind = Ids.TreadmillData, Target = 0x2006 }; var r = Meet(mill); r.Wish = BikeAsk.Road(.1f); r.Go(20);
        Check.That(mill.Told.Count == 0, "a treadmill is never told to climb"); Check.That(!r.Link.Now.Connected && r.Link.Devices[0].Words.Contains("not a bike"), r.Link.Devices[0].Words);
    }

    public static void AKnobThatPretendsToObey()
    {
        // Schwinn IC4 and Bowflex C6: offered as controllable, turned by hand
        foreach (var way in new[] { SimAnswer.WriteFails, SimAnswer.Fails, SimAnswer.NotKnown, SimAnswer.NotAllowed })
        {
            var b = new SimGymBike("sim:1") { Answers = way }; var r = Meet(b); r.Wish = BikeAsk.Road(.08f); r.Go(40); var opened = b.Connections; var told = b.Told.Count; var gaps = 0;
            r.Go(60, () => { if (!r.Link.Now.Connected) gaps++; });
            Check.That(gaps == 0 && b.Connections == opened, $"{way}: rides on undisturbed, {gaps} gaps, {b.Connections - opened} new connections"); Check.Near(r.Link.Now.Watts, 150, 1, way + ": watts");
            Check.That(b.Told.Count - told < 5, $"{way}: is not pestered, {b.Told.Count - told} orders"); Check.That(r.Link.Devices[0].Words.Contains("cannot be changed"), way + ": " + r.Link.Devices[0].Words);
        }
        var held = new SimGymBike("sim:1") { Answers = SimAnswer.WriteFails }; var g = Meet(held); g.Wish = BikeAsk.Road(.08f); g.Go(40); held.Answers = SimAnswer.Done; g.Go(150); Check.That(held.Level > 7, "but asked again later, for another program may have held it: " + held.Level);
    }

    public static void FewWholeLevelsAreRespected()
    {
        var b = new SimGymBike("sim:1") { Levels = 8 }; var r = Meet(b); r.Wish = BikeAsk.Road(.15f); r.Go(30); Check.That(b.Level is >= 5 and <= 8 && b.MostLevel <= 8, $"eight levels: at {b.Level}, never above {b.MostLevel}");
        r.Wish = BikeAsk.Road(0); r.Go(15); Check.That(b.Level is >= 1 and <= 3, "and back to light: " + b.Level);
    }

    public static void OnlyFixedPowerGoesLightOnTheRoad()
    {
        var b = new SimGymBike("sim:1") { Target = 8 }; var r = Meet(b); r.Wish = BikeAsk.Fixed(.9f); r.Go(20); Check.Near(b.Held, 180, 2, "holds the power"); r.Wish = BikeAsk.Road(.05f); r.Go(3); Check.That(b.Held <= 50, "the road lets go: " + b.Held);
        r.Wish = BikeAsk.Fixed(.9f); r.Go(20); r.Link.Stop(); r.Go(1); Check.That(b.Held <= 50, "and so does the rider's stop: " + b.Held); Check.That(r.Link.Devices[0].Words.Contains("hold a power"), r.Link.Devices[0].Words);
    }

    public static void StartsAgainAfterAStop()
    {
        var b = new SimGymBike("sim:1") { Target = 0x2008, NeedsStart = true }; var r = Meet(b); r.Wish = BikeAsk.Road(.1f); r.Go(15); Check.Near(b.Slope, .05, .001, "started when it was connected");
        b.TakeControl(); r.Go(6); Check.Near(b.Slope, .05, .001, "started anew when control came back");
        b.PressStop(); r.Go(10); Check.That(b.Slope == 0, "who pressed stop while pedalling meant it"); b.Rests = true; r.Go(5); b.Rests = false; r.Go(12); Check.Near(b.Slope, .05, .001, "legs that rested and start again go on");
        b.PullKey(); b.Rests = true; r.Go(5); b.Rests = false; r.Go(10); Check.That(b.Slope == 0, "a pulled safety key is never overruled"); b.PressStart(); r.Go(5); Check.Near(b.Slope, .05, .001, "until the machine is started by hand");
    }

    public static void WhatTheMainMessageLeavesOutIsFilled()
    {
        // speed and cadence in one message, watts only in the other, which must not be heard just every third second
        var b = new SimGymBike("sim:1") { WattsApart = true }; var r = Meet(b); r.Go(10); b.Watts = 250; r.Go(1.6); Check.Near(r.Link.Now.Watts, 250, 1, "a new effort is seen at the next message");
        // a third message with a wheel of another size does not make the gear jump about
        b = new SimGymBike("sim:1") { SpeedApart = true }; r = Meet(b); r.Go(5); float lo = 99, hi = 0; r.Go(20, () => { lo = Math.Min(lo, r.Link.Now.WheelSpeed); hi = Math.Max(hi, r.Link.Now.WheelSpeed); }); Check.That(hi - lo < .1f, $"one speed, not two: {lo} to {hi}");
    }
}
