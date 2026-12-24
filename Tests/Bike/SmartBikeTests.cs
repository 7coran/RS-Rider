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

    // ---------- languages of their own ----------
    public static void KickrBikeGearAndButtons()
    {
        var b = new SimKickrBike("sim:1"); var r = Meet(b); r.Wish = BikeAsk.Road(.1f); r.Go(15); var me = r.Link.Devices[0];
        Check.Near(b.Slope, .05, .001, "the hill comes over the standard"); Check.That(me.Words.Contains("gear 2-7"), me.Words); Check.That(me.Can.HasFlag(Parts.Slope | Parts.Buttons | Parts.Steering), "can: " + me.Can);
        void Push(int which) { r.Presses.Clear(); b.Button(which, true); r.Go(.3); b.Button(which, false); r.Go(.3); }
        foreach (var (which, press) in new[] { (0x0001, Press.Ok), (0x8000, Press.Back), (0x0200, Press.Action1), (0x0400, Press.UTurn), (0x0008, Press.Right), (0x2000, Press.Left) }) { Push(which); Check.That(r.Presses.SequenceEqual([press]), $"{which:X4} is {press}, got {string.Join(' ', r.Presses)}"); }
        foreach (var which in new[] { 0x0004, 0x0002, 0x1000, 0x0800 }) { Push(which); Check.That(r.Presses.Count == 0, "the bike shifts by itself, and is heard doing it"); }
        r.Presses.Clear(); b.Button(0x0001, true); b.Button(0x0200, true); r.Go(1); b.Button(0x0001, false); b.Button(0x0200, false); r.Go(.3); Check.That(r.Presses.Count == 0, "both on top tilt the bike"); Push(1); Check.That(r.Presses.Count == 1, "and then one counts again");
        b.Button(0x2000, true); r.Go(.5); Check.That(r.Link.Now.Steer == -1, "steers left while held"); b.Button(0x2000, false); r.Go(.1); Check.That(r.Link.Now.Steer == 0, "and straight again");
        b.Button(0x0100, true); r.Go(.1); Check.That(r.Link.Now.Brake == 1, "brakes"); b.Drop(); r.Go(.1); Check.That(r.Link.Now.Brake == 0, "a lost bike lets go of the brake"); r.Go(15); Check.Near(b.Slope, .05, .001, "comes back"); Push(1); Check.That(r.Presses.Count == 1, "with its buttons");
        b.Front = 9; r.Go(3); Check.That(r.Link.Devices[0].Words.Contains("gear 2-7"), "an impossible gear is not told: " + r.Link.Devices[0].Words);
    }

    public static void EchelonCountsLegs()
    {
        var b = new SimEchelon("sim:1"); var r = Meet(b); r.Go(8); var n = r.Link.Now; Check.That(n.Connected && n.Pedalling && n.PowerEstimated && n.Watts > 30, $"rides with a guess, {n.Watts} W"); Check.Near(n.Cadence, 85, .1, "cadence");
        Check.That(b.Told.Count == 1, "told once to begin, and nothing after"); b.Cadence = 0; r.Go(3); Check.That(!r.Link.Now.Pedalling, "sees the stop"); b.Cadence = 85; b.Drop(); r.Go(6); Check.Near(r.Link.Now.Cadence, 85, .1, "comes back after a loss");
        b.Drop(); b.Locked = true; r.Go(10); Check.That(!r.Link.Now.Connected, "a locked one tells nothing, and nothing is made up");
    }

    public static void KeiserAsTheMakerPrintsIt()
    {
        // the example of the maker's own page
        var d = Convert.FromHexString("0201063000383803460573000D00042701000A"); var t = new Keiser(); var s = new Said(); Check.That(t.Hear(new(Keiser.Called, d, 1), 1, ref s, new(), _ => { }), "heard");
        Check.Near(s.Cadence, 82.4, .01, "cadence"); Check.Near(s.Watts, 115, 0, "watts"); Check.Near(s.Heart, 135, 1, "heart"); Check.That(Keiser.Is(d, "M3", out var name) && name.EndsWith(" 56"), name);
        foreach (var (kind, counts) in new[] { (0, true), (128, true), (227, true), (255, false), (1, false), (99, false), (228, false) }) { d[4] = (byte)kind; s = new(); t.Hear(new(Keiser.Called, d, 1), 1, ref s, new(), _ => { }); Check.That(float.IsNaN(s.Watts) != counts, "kind " + kind); }
        Check.That(!Keiser.Is(d, "Somebody", out _) && !Keiser.Is(d.AsSpan(..12), "M3", out _) && !Keiser.Is([], "", out _), "others are not taken for one");
    }

    public static void KeiserIsHeardWithoutAConnection()
    {
        var b = new SimKeiser(0xA1B2C3D4E5F6) { Heart = 135 }; var link = new BikeLink(new() { Ftp = 200, Kilograms = 75 }, new(), b); double time = 100;
        void Go(double s, Action? each = null) { for (var e = time + s; time < e; time += .02) { b.Step(time); link.Pump(time); link.Ask(BikeAsk.Road(.1f)); each?.Invoke(); } }
        link.Look(true); Go(2); var f = link.Around.Single(); Check.That(f.Name == "Keiser M3 number 56", f.Name); link.Pair(f); link.Look(false); Go(5); var n = link.Now;
        Check.That(n.Connected && !n.PowerEstimated && !n.Live.HasFlag(Parts.Slope), "measured watts, no brake"); Check.Near(n.Watts, 115, 0, "watts"); Check.Near(n.Cadence, 82, .1, "cadence"); Check.Near(n.Heart, 135, .1, "heart"); Check.That(link.Devices[0].Words.Contains("cannot be changed"), link.Devices[0].Words);
        b.Review = true; b.Watts = 400; Go(5); Check.That(!link.Now.Connected, "looking back on a ride is not riding"); b.Review = false; b.Watts = 115; Go(2); Check.That(link.Now.Connected, "and on it goes");
        b.Asleep = true; Go(4); Check.That(!link.Now.Connected, "silence is seen"); Go(40); Check.That(link.Devices[0].Stage == DeviceStage.Lost, "and called a loss: " + link.Devices[0].Stage); b.Asleep = false; Go(12); Check.That(link.Now.Connected, "found again when it wakes");
    }

    public static void AnOldKeiserMayLoseACall()
    {
        var b = new SimKeiser(1, 2); var set = new BikeSettings(); set.Devices.Add(new(b.Address, "Keiser")); var link = new BikeLink(new() { Ftp = 200, Kilograms = 75 }, set, b); double time = 100; var gone = 0;
        void Go(double s, Action? each = null) { for (var e = time + s; time < e; time += .02) { b.Step(time); link.Pump(time); link.Ask(BikeAsk.Road(0)); each?.Invoke(); } }
        Go(40); Check.That(link.Now.Connected, "paired long ago, opened by its address"); b.LoseEvery = 5; Go(60, () => { if (!link.Now.Connected) gone++; }); Check.That(gone == 0, $"one lost call in five is no lost bike: {gone} rounds"); b.Asleep = true; Go(7); Check.That(!link.Now.Connected, "real silence still is");
    }

    public static void RubbishFromSmartBikes()
    {
        foreach (var thing in new SimThing[] { new SimKickrBike("sim:1") { RubbishEvery = 3 }, new SimEchelon("sim:1") { RubbishEvery = 3 }, new SimGymBike("sim:1") { RubbishEvery = 3 } })
        {
            var r = Meet(thing); r.Wish = BikeAsk.Road(.08f); r.Go(10); float most = 0; var slope = 0f;
            r.Go(200, () => { var n = r.Link.Now; most = Math.Max(most, n.Watts); if (thing is SimGymBike g) slope = Math.Max(slope, g.Slope); Check.That(float.IsFinite(n.Watts + n.Effort + n.Steer + n.Brake) && n.Cadence is >= 0 and <= 220, "sane numbers"); });
            Check.That(most < 700, $"{thing.Name}: no wild watts, {most}"); Check.That(slope <= .0401f, $"{thing.Name}: slope stays right, {slope}"); Check.That(r.Link.Now.Connected, thing.Name + ": still there"); Check.That(r.Presses.Count == 0, thing.Name + ": nobody pressed anything");
        }
        var k = new SimKeiser(1) { RubbishEvery = 3 }; var set = new BikeSettings(); set.Devices.Add(new(k.Address, "Keiser")); var link = new BikeLink(new() { Ftp = 200 }, set, k);
        for (double t = 100; t < 300; t += .02) { k.Step(t); link.Pump(t); link.Ask(BikeAsk.Road(0)); if (t > 105) Check.Near(link.Now.Watts, 115, 0, "Keiser: watts"); }
    }
}
