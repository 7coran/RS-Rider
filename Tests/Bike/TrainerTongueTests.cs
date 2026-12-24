using Rider.Bike;
using Rider.Bike.Ant;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Tongues;

/// <summary>Trainers from before the standard. Bytes come from what was published or caught from real ones, or were worked out by hand from it; where from stands beside them.</summary>
public static class TrainerTongueTests
{
    static SimRider Legs(string script = "0.8 at 90") => new(script);
    static SimBrake[] All(string script = "0.8 at 90") => [new SimTacx("sim:1", Legs(script)), new SimElite("sim:1", Legs(script)), new SimCycleOps("sim:1", Legs(script)), new SimKinetic("sim:1", Legs(script)), new SimKinetic("sim:1", Legs(script)) { Short = true }];
    static bool Hilly(SimBrake t) => t is not SimCycleOps;
    static string Hex(byte[] b) => Convert.ToHexString(b);
    static string Last(SimThing t) => Hex(t.Told[^1].Data);

    public static void AllTellWattsAndCadence()
    {
        foreach (var t in All())
        {
            var g = new Gathering(new(), t); g.Go(20); var b = g.Link.Now;
            Check.That(b.Connected && b.Pedalling && !b.PowerEstimated, t.Name + " connected"); Check.Near(b.Watts, 160, 10, t.Name + " watts"); Check.Near(b.Cadence, 90, 4, t.Name + " cadence");
            Check.That(b.Live.HasFlag(Parts.FixedPower) && b.Live.HasFlag(Parts.Slope) == Hilly(t), $"{t.Name} can {b.Live}"); Check.That(b.Delay < 1.1f, t.Name + " tells often: " + b.Delay);
            if (t is SimTacx or SimKinetic) Check.Near(b.WheelSpeed, 8.2, .3, t.Name + " speed");
        }
    }

    public static void AllFollowWhatIsAsked()
    {
        foreach (var t in All())
        {
            var g = new Gathering(new(), t) { Wish = BikeAsk.Road(.08f) }; g.Go(2); Check.That(t.Now.Slope < .035f, t.Name + ": a hill does not hit at once"); g.Go(15); Check.Near(t.Now.Slope, Hilly(t) ? .04 : 0, .0005, t.Name + " slope");
            g.Wish = BikeAsk.Fixed(1); g.Go(20); Check.That(t.Now.Fixed && t.Now.Watts == 200, $"{t.Name} holds {t.Now}"); Check.Near(g.Link.Now.Watts, 200, 5, t.Name + " and so do the legs");
            g.Wish = BikeAsk.Road(-.08f); g.Go(20); Check.Near(t.Now.Slope, Hilly(t) ? -.02 : 0, .0005, t.Name + " downhill"); Check.That(!t.Now.Fixed, t.Name + " let go");
        }
    }

    public static void AllGoLight()
    {
        foreach (var t in All("1 at 90 for 25 s, then stop"))
        {
            var g = new Gathering(new(), t) { Wish = BikeAsk.Fixed(1) }; g.Go(22); Check.That(t.Now.Fixed, t.Name + " holding"); g.Go(12); Check.That(!t.Now.Fixed && t.Now.Slope == 0 || t.Now.Watts == 0, $"{t.Name} lets go when they stop: {t.Now}");
        }
        foreach (var t in All("1 at 90"))
        {
            var g = new Gathering(new(), t) { Wish = BikeAsk.Fixed(1) }; g.Go(20); Check.That(t.Now.Watts == 200, t.Name + " holding"); g.Silent = true; g.Go(8); Check.That(!t.Now.Fixed && t.Now.Slope == 0 || t.Now.Watts == 0, $"{t.Name} when the game hangs: {t.Now}");
        }
        foreach (var t in All("1 at 90")) foreach (var ask in new[] { BikeAsk.Road(.15f), BikeAsk.Fixed(1) })
        {
            var g = new Gathering(new(), t) { Wish = ask }; g.Go(20); g.Link.DisposeAsync().AsTask().Wait(); Check.That(t.Now.Slope == 0 && t.Now.Watts == 0, $"{t.Name} flat at the end: {t.Now}");
        }
    }

    public static void AllSurviveRubbishAndDropouts()
    {
        foreach (var t in All("0.9 at 90"))
        {
            t.RubbishEvery = 3; var g = new Gathering(new(), t) { Wish = BikeAsk.Fixed(.9f) }; g.Go(10); var most = 0f;
            g.Go(200, () => { var b = g.Link.Now; most = Math.Max(most, b.Watts); Check.That(float.IsFinite(b.Watts) && float.IsFinite(b.Effort) && b.Cadence is >= 0 and <= 220, "sane numbers"); });
            Check.That(g.Link.Now.Connected && t.Connected, t.Name + " still there"); Check.That(most < 900, $"{t.Name} spikes are kept out: {most}"); Check.That(t.Now.Watts <= 180.5f, t.Name + " never more than asked");
            t.RubbishEvery = 0; g.Go(5);
            for (var i = 0; i < 3; i++)
            {
                t.Drop(); g.Go(.1); Check.That(!g.Link.Now.Connected && g.Link.Devices[0].Stage == DeviceStage.Lost, t.Name + " is lost"); g.Go(3); Check.That(g.Link.Devices[0].Stage == DeviceStage.Ready, t.Name + " is back"); g.Go(17); Check.That(t.Now.Fixed && t.Now.Watts == 180, $"{t.Name} holds again: {t.Now}");
            }
        }
    }

    public static void TheStandardWins()
    {
        foreach (var t in All())
        {
            t.Modern = true; var g = new Gathering(new(), t) { Wish = BikeAsk.Road(.08f) }; g.Go(15); Check.Near(t.Now.Slope, .04, .0005, t.Name + " slope"); Check.Near(g.Link.Now.Watts, 160, 10, t.Name + " watts");
            g.Link.DisposeAsync().AsTask().Wait(); Check.That(t.Now == Order.Flat && t.Told.All(m => m.To == Ids.MachineControl), t.Name + " is only told in the standard way");
        }
    }

    public static void TacxBytes()
    {
        // the example in Tacx's own "How-to FE-C over BLE" (2015); a trainer's answer and two orders in the tests of incyclist/devices
        foreach (var known in new[] { "A4094E05101904000000FF2430", "A4094E01194CFF25D26B0020F4", "A4094F0533FFFFFFFF204E42F8", "A4094F0531FFFFFFFFFF20030A" })
        { var b = Convert.FromHexString(known); Check.That(Hex(Frame.Make(b[2], b.AsSpan(3, 9))) == known, "the frame of " + known); }
        var t = new SimTacx("sim:1", Legs()); var g = new Gathering(new(), t); g.Go(5);
        Check.That(Hex(t.Told[0].Data) == "A4094F0546FFFFFFFF04360192", "asks what it can: " + Hex(t.Told[0].Data)); Check.That(Last(t) == "A4094F0533FFFFFFFF204E50EA", "flat " + Last(t)); // by hand: 20000 is 4E20, rolling 0.004 is 80 steps
        g.Wish = BikeAsk.Road(.08f); g.Go(15); Check.That(Last(t) == "A4094F0533FFFFFFFFB04F507B", "4% " + Last(t)); // 20400 is 4FB0
        g.Wish = BikeAsk.Fixed(1); g.Go(15); Check.That(Last(t) == "A4094F0531FFFFFFFFFF20030A", "200 W " + Last(t));
        Said s = new(); Check.That(new Tacx().Hear(new(Tacx.From, Convert.FromHexString("A4094E01194CFF25D26B0020F4"), 1), 1, ref s, new(), _ => { }) && s.Watts == 107 && float.IsNaN(s.Cadence), "a real message says 107 W and no cadence, got " + s.Watts);
    }

    public static void ATacxThatOnlyBrakesInSteps()
    {
        var t = new SimTacx("sim:1", Legs()) { Can = 1 }; var g = new Gathering(new(), t) { Wish = BikeAsk.Fixed(1) }; g.Go(5); Check.That(g.Link.Now.Connected && !g.Link.Now.Live.HasFlag(Parts.FixedPower), "says that it has no fixed power");
        g.Wish = BikeAsk.Road(0); g.Go(5); Check.Near(t.Level, 20, .6, "a fifth on the flat"); g.Wish = BikeAsk.Road(.1f); g.Go(15); Check.Near(t.Level, 60, .6, "more uphill"); Check.That(Last(t) == "A4094F0530FFFFFFFFFFFF78AF", Last(t));
        g.Link.DisposeAsync().AsTask().Wait(); Check.That(t.Level == 0, "nothing at the end");
    }

    public static void EliteBytes()
    {
        // laid out as in qdomyos-zwift's stagesbike.cpp, worked out by hand: 80 steps of rolling, 0.51 of wind, 127 is still air, 100 nobody in front
        var t = new SimElite("sim:1", Legs()); var g = new Gathering(new(), t); g.Go(5); Check.That(Last(t) == "02204E50337F64", "flat " + Last(t));
        g.Wish = BikeAsk.Road(.08f); g.Go(15); Check.That(Last(t) == "02B04F50337F64", "4% " + Last(t)); g.Wish = BikeAsk.Fixed(1.5f); g.Go(20); Check.That(Last(t) == "002C01", "300 W " + Last(t));
    }

    public static void ASteeringPlateIsNoTrainer()
    {
        var t = new SimPlate("sim:1"); var g = new Gathering(new(), t); g.Go(10); Check.That(t.Told.All(m => m.To != EliteBrake.Brake) && !g.Link.Now.Live.HasFlag(Parts.Slope) && !g.Link.Now.Live.HasFlag(Parts.FixedPower), "is not told to brake");
    }

    public static void CycleOpsIsNotHurried()
    {
        var t = new SimCycleOps("sim:1", Legs("1 at 90")); var g = new Gathering(new(), t); g.Go(1); Check.That(Hex(t.Told[0].Data) == "00100100000000000000", "holds nothing first: " + Hex(t.Told[0].Data));
        g.Go(6); Check.That(t.Free && Last(t) == "00100000000000000000", "then brakes by itself: " + Last(t)); var before = t.Told.Count; // the very bytes that OpenCycle sent to a real H3, which said yes
        g.Wish = BikeAsk.Road(.1f); g.Go(10); Check.That(t.Told.Count == before, "hills are not told"); Check.That(g.Link.Devices[0].Words.Contains("not feel hills"), "the rider is told: " + g.Link.Devices[0].Words);
        g.Wish = BikeAsk.Fixed(1.4f); g.Go(25); Check.That(Last(t) == "00100118010000000000" && t.Now.Watts == 280, "280 W " + Last(t));
        Check.That(t.Told.Count - before < 9, "few letters: " + (t.Told.Count - before));
        // less comes at once, and again when it was too soon to be heard
        g.Wish = BikeAsk.Fixed(1.2f); g.Go(2); g.Wish = BikeAsk.Fixed(1); g.Go(12); Check.That(t.Now.Watts == 200, "less arrives " + t.Now); g.Link.Stop(); g.Go(1); Check.That(Last(t) == "00100100000000000000", "lets go at once " + Last(t)); g.Go(8); Check.That(t.Free, "and is left to itself");
    }

    public static void KineticBytes()
    {
        // worked out by hand with the table in the maker's published SmartControl.c, for a last byte of 0
        Check.That(Hex(Kinetic.Watts(200, 0)) == "938E0A2500", "200 W " + Hex(Kinetic.Watts(200, 0))); Check.That(Hex(Kinetic.Road(.04f, 0)) == "938D58B22765CDE4AEA23B5800", "4% " + Hex(Kinetic.Road(.04f, 0)));
        var t = new SimKinetic("sim:1", Legs()); var g = new Gathering(new(), t) { Wish = BikeAsk.Fixed(1) }; g.Go(15); var last = t.Told[^1]; Check.That(last.To == Kinetic.Control && Hex(last.Data) == Hex(Kinetic.Watts(200, last.Data[^1])), "on the wire");
    }
}
