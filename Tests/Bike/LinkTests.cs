using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;

/// <summary>A ride on the make-believe bike, on a clock of its own.</summary>
sealed class Ride
{
    public readonly BikeLink Link; public readonly SimTrainer[] Things; public double Time = 100; public BikeAsk Wish = BikeAsk.Road(0); public bool Silent;
    public float MostSlopeStep, MostWattStep; Order before; 
    readonly SimRadio radio;
    public Ride(RiderProfile rider, params SimTrainer[] things) : this(rider, new(), things) { }
    public Ride(RiderProfile rider, BikeSettings settings, params SimTrainer[] things)
    {
        Things = things; radio = new(things);
        foreach (var t in things) if (!settings.Devices.Any(d => d.Address == t.Address)) settings.Devices.Add(new(t.Address, t.Address));
        Link = new(rider, settings, radio);
    }
    public void Go(double seconds, Action? each = null)
    {
        for (var end = Time + seconds; Time < end - 1e-9;)
        {
            Time += .02; radio.Step(Time); Link.Pump(Time); if (!Silent) Link.Ask(Wish);
            var o = Things[0].Now;
            if (o.Fixed == before.Fixed) { MostSlopeStep = Math.Max(MostSlopeStep, o.Slope - before.Slope); MostWattStep = Math.Max(MostWattStep, o.Watts - before.Watts); }
            before = o; each?.Invoke();
        }
    }
}

public static class LinkTests
{
    static readonly RiderProfile Rider = new() { Ftp = 200, Kilograms = 75 };
    static SimTrainer Kickr(string script, SimKind kind = SimKind.Kickr) => new(kind, "sim:1", new SimRider(script));

    public static void AStrapIsAddedDuringTheRide()
    {
        var set = new BikeSettings(); var bike = Kickr("0.7"); set.Devices.Add(new(bike.Address, "KICKR")); var strap = new SimTrainer(SimKind.HeartStrap, "sim:2", new SimRider("0.7")); var radio = new SimRadio(bike, strap); var link = new BikeLink(Rider, set, radio); double time = 100;
        void Go(double s, bool open) { for (var end = time + s; time < end; time += .02) { radio.Step(time); if (open) link.Looking(); link.Pump(time); link.Ask(BikeAsk.Road(0)); } }
        Go(5, false); Check.That(link.Now.Connected && link.Now.Heart == 0 && link.Around.Length == 0, "rides without a strap, and nobody looks around"); Go(3, true); var f = link.Around.FirstOrDefault(f => f.Address == "sim:2"); Check.That(f != null, "the window finds the strap");
        link.Pair(f!); Go(5, false); Check.That(link.Now.Heart > 60 && link.Now.Connected, "the heart is told, got " + link.Now.Heart); link.Forget("sim:2"); Go(10, false); Check.That(link.Now is { Heart: 0, Connected: true } && link.Around.All(a => a.Address != "sim:1"), "and forgotten");
    }

    public static void TheDiaryKeepsTwoRides()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bike-diary-" + Guid.NewGuid().ToString("n"));
        try
        {
            for (var i = 0; i < 3; i++) { var all = Radios.All(dir); Check.That(all.Select(r => r.Prefix).SequenceEqual(["ble:", "net:", "ant:"]), "wrapped radios keep their kind"); foreach (var r in all) r.Dispose(); }
            Check.That(Directory.GetFiles(dir).Length == 2, "this one and the one before"); Check.That(new FileInfo(Path.Combine(dir, "bike.txt")).Length > 10, "written");
        }
        finally { Directory.Delete(dir, true); }
    }

    sealed class Feet : IBody { public BodyNow Now; public BodyNow Step(float dt) => Now; }

    public static void SomebodyOnTheirFeetMovesTheRider()
    {
        var t = Kickr("0.9"); var r = new Ride(Rider, t) { Wish = BikeAsk.Road(.08f) }; r.Go(15); Check.That(t.Now.Slope > .02f, "the hill is felt on the bike");
        var feet = new Feet { Now = new() { Seen = true, Effort = .65f, Cadence = 80, Steer = -.5f, Knees = .4f, Delay = .15f } }; r.Link.Body = feet; r.Go(10); var b = r.Link.Now;
        Check.That(b.Connected && b.OnFoot && b.Pedalling && b.PowerEstimated && b.Easing == Easing.None, "running counts as riding");
        Check.Near(b.Effort, .65, .01, "effort"); Check.Near(b.Cadence, 80, .1, "strides"); Check.Near(b.Steer, -.5, .01, "leaning"); Check.Near(b.Knees, .4, .01, "knees"); Check.Near(b.Delay, .15, .01, "delay");
        Check.Near(t.Now.Slope, 0, .001, "nobody is on the trainer, so it is light"); Check.That(r.Link.Rider.Ftp == 200, "one-hour power on the bike is not learnt from a camera");
        feet.Now = feet.Now with { Effort = 0, Cadence = 0 }; r.Go(1); Check.That(r.Link.Now.Effort < .4f && !r.Link.Now.Pedalling, "standing still shows within a second, got " + r.Link.Now.Effort);
        feet.Now = feet.Now with { Effort = 1.4f, Cadence = 90 }; r.Go(120); Check.That(r.Link.Now.Reserve < .8f, "sprinting tires, got " + r.Link.Now.Reserve);
        feet.Now = new() { Seen = true, Effort = float.NaN, Cadence = float.NaN, Steer = float.NaN, Knees = 9, Delay = -3 }; r.Go(3); b = r.Link.Now; Check.That(float.IsFinite(b.Effort + b.Cadence + b.Steer + b.Watts) && b.Knees == 1 && b.Delay == 0, "nonsense does no harm");
        feet.Now = default; r.Go(1); Check.That(!r.Link.Now.Connected && r.Link.Now.Effort == 0, "out of sight");
        r.Link.Body = null; r.Go(10); Check.That(r.Link.Now is { Connected: true, OnFoot: false } && t.Now.Slope > .02f, "back on the bike");
    }

    public static void ReadsPowerAndCadence()
    {
        var r = new Ride(Rider, Kickr("0.8 at 90")); r.Go(20);
        var b = r.Link.Now;
        Check.That(b.Connected && b.Pedalling && !b.PowerEstimated, "connected and pedalling");
        Check.Near(b.Watts, 160, 10, "watts"); Check.Near(b.Cadence, 90, 4, "cadence"); Check.Near(b.Effort, .8, .04, "effort"); Check.That(b.Zone == 3, "zone 3, got " + b.Zone);
        Check.Near(b.Delay, .5, .1, "the measured gap between signals");
    }

    public static void HillReachesThePedalsSlowly()
    {
        var r = new Ride(Rider, Kickr("0.8")); r.Go(5); r.Wish = BikeAsk.Road(.10f); r.Go(1);
        Check.That(r.Things[0].Now.Slope < .03f, "a hill does not hit at once: " + r.Things[0].Now.Slope);
        r.Go(10); Check.Near(r.Things[0].Now.Slope, .05, .001, "half of a ten percent hill");
        r.Wish = BikeAsk.Road(.9f); r.Go(20); Check.Near(r.Things[0].Now.Slope, .10, .001, "never steeper than the rider allows");
        r.Wish = BikeAsk.Road(-.2f); r.Go(10); Check.That(r.Things[0].Now.Slope is < 0 and >= -.05f, "a little lighter downhill");
        Check.That(r.MostSlopeStep <= Guard.SlopeUp * .55f + .001f, "steps up are small: " + r.MostSlopeStep);
    }

    public static void TheFeelCanBeSet()
    {
        var r = new Ride(Rider, Kickr("0.8")); var set = r.Link.Settings; (set.HillFeel, set.SteepestFelt, set.HillPace) = (1, .18f, 2); r.Link.Felt(); r.Go(5); r.Wish = BikeAsk.Road(.16f); r.Go(2.5);
        Check.That(r.Things[0].Now.Slope > .06f, "a quick hill is there sooner: " + r.Things[0].Now.Slope); r.Go(10); Check.Near(r.Things[0].Now.Slope, .16, .001, "the whole hill, above fifteen percent as well");
        r.Wish = BikeAsk.Road(0, Surface.Mud); r.Go(10); var mud = r.Things[0].Now.Slope; set.GroundFeel = 0; r.Link.Felt(); r.Go(10); Check.That(mud > .015f && r.Things[0].Now.Slope < .001f, $"mud is felt, or not: {mud} and {r.Things[0].Now.Slope}");
        set.HeartLimit = 150; set.VirtualGears = true; r.Link.Felt(); Check.That(r.Link.Gears.On && r.Link.Rider.HeartLimit == 150, "gears and pulse");
        set.HillFeel = float.NaN; set.HillPace = -9; r.Link.Felt(); r.Go(1); Check.That(float.IsFinite(r.Things[0].Now.Slope), "nonsense in the file");
        set.Plain(); r.Link.Felt(); Check.That(set.HillFeel == .5f && !r.Link.Gears.On && r.Link.Rider.HeartLimit == 150, "the feel goes back, the limit stays");
    }

    public static void EffortEvensOutAsWished()
    {
        float After(float evens) { var r = new Ride(Rider, Kickr("1 at 90 for 20 s, then rest")); r.Link.Settings.Evens = evens; r.Go(22.5); return r.Link.Now.Effort; }
        var (quick, usual, calm) = (After(.5f), After(1.2f), After(2.5f)); Check.That(quick < usual && usual < calm, $"{quick}, {usual}, {calm}");
    }

    public static void GearsCanBeTriedWithoutABike()
    {
        var r = new Ride(Rider, new BikeSettings { VirtualGears = true }, Kickr("rest")); r.Things[0].Mishaps.Gone = true; r.Link.Pretend = SimRider.Tour(); r.Go(50); Check.That(r.Link.Now.Pedalling, "the tour goes round"); r.Link.Pretend = new SimRider("0.8 at 90"); r.Wish = BikeAsk.Road(.04f); r.Go(10); var before = r.Link.Now.FeltSlope;
        for (var i = 0; i < 4; i++) r.Link.Press(Press.ShiftUp); r.Go(5); Check.That(r.Link.Now.FeltSlope > before + .005f, $"a harder gear feels steeper: {before} to {r.Link.Now.FeltSlope}");
    }

    public static void OldFirmwareWorksThroughWahoosOwnControl()
    {
        var r = new Ride(Rider, Kickr("0.8 at 90", SimKind.KickrOldFirmware)); r.Wish = BikeAsk.Road(.08f); r.Go(20);
        Check.Near(r.Link.Now.Watts, 160, 10, "watts"); Check.Near(r.Link.Now.Cadence, 90, 5, "cadence from the crank counter"); Check.Near(r.Things[0].Now.Slope, .04, .001, "slope");
        r.Wish = BikeAsk.Fixed(1); r.Go(20); Check.That(r.Things[0].Now.Fixed, "fixed power"); Check.Near(r.Things[0].Now.Watts, 200, 1, "fixed watts");
    }

    public static void TrainerWithOnlyBrakingSteps()
    {
        var r = new Ride(Rider, Kickr("0.8", SimKind.LevelOnly)); r.Go(5); var flat = r.Things[0].Level; r.Wish = BikeAsk.Road(.10f); r.Go(15);
        Check.That(r.Things[0].Level > flat + 3, $"brakes harder uphill: {flat} to {r.Things[0].Level}");
        r.Wish = BikeAsk.Fixed(1); r.Go(5); Check.That(!r.Link.Now.Live.HasFlag(Parts.FixedPower), "says that it has no fixed power");
    }

    public static void FixedPowerComesInGently()
    {
        var r = new Ride(Rider, Kickr("0.5 at 90")); r.Go(5); r.Wish = BikeAsk.Fixed(1.2f); r.Go(1.2);
        Check.That(r.Things[0].Now.Fixed && r.Things[0].Now.Watts < 170, "starts near what the legs do: " + r.Things[0].Now.Watts);
        r.Go(6); Check.Near(r.Things[0].Now.Watts, 240, 1, "reaches the target"); Check.Near(r.Link.Now.Watts, 240, 12, "and so do the legs");
        Check.That(r.MostWattStep <= 31, "no jump: " + r.MostWattStep);
        r.Wish = BikeAsk.Fixed(9); r.Go(20); Check.That(r.Things[0].Now.Watts <= 300.5f, "never above the rider's own limit: " + r.Things[0].Now.Watts);
        r.Wish = BikeAsk.Fixed(float.NaN); r.Go(3); Check.That(!r.Things[0].Now.Fixed, "nonsense from the game lets go");
    }

    public static void StoppingLetsGoAtOnce()
    {
        var r = new Ride(Rider, Kickr("1 at 90 for 20 s, then stop for 20 s, then 1 at 90")); r.Wish = BikeAsk.Fixed(1); r.Go(18);
        Check.That(r.Things[0].Now.Fixed, "holding before"); r.Go(6.5);
        Check.That(r.Things[0].Now == Order.Flat, "light within a few seconds of stopping: " + r.Things[0].Now); Check.That(r.Link.Now.Easing == Easing.NotRiding, "says why");
        r.Go(25); Check.That(r.Things[0].Now.Fixed, "comes back when they ride on"); Check.Near(r.Things[0].Now.Watts, 200, 2, "to where it was");
    }

    public static void HillLetsGoWhenStopped()
    {
        var r = new Ride(Rider, Kickr("1 for 20 s, then stop")); r.Wish = BikeAsk.Road(.15f); r.Go(19); Check.That(r.Things[0].Now.Slope > .07f, "on the hill"); r.Go(9); Check.Near(r.Things[0].Now.Slope, 0, .0005, "flat after stopping");
    }

    public static void TiredLegsAreNotGroundToAHalt()
    {
        // 260 W at 90 rpm takes 28 Nm; these legs have 20
        var t = Kickr("0.9 at 90"); t.Torque = 20; var lowest = 200f; var r = new Ride(Rider, t); r.Go(5); r.Wish = BikeAsk.Fixed(1.3f);
        r.Go(60, () => { if (r.Time > 110) lowest = Math.Min(lowest, t.Cadence); });
        Check.That(lowest > 15, "the legs never stop dead: " + lowest);
        Check.That(r.Link.Now.Easing is Easing.LegsBogged or Easing.LegsEmpty or Easing.None, "eased: " + r.Link.Now.Easing);
    }

    public static void EmptyReserveEases()
    {
        var r = new Ride(Rider with { Ftp = 200 }, Kickr("1.4 at 90")); r.Wish = BikeAsk.Fixed(1.4f); r.Go(200); Check.Near(r.Things[0].Now.Watts, 280, 2, "still holding");
        Check.That(r.Link.Now.Reserve < .4f, "reserve falls"); r.Go(150); Check.That(r.Link.Now.Easing == Easing.LegsEmpty && r.Things[0].Now.Watts <= 151, $"eased when empty: {r.Things[0].Now.Watts} {r.Link.Now.Easing}");
    }

    public static void HeartLimitHolds()
    {
        var strap = new SimTrainer(SimKind.HeartStrap, "sim:2", new SimRider("1.1"));
        var r = new Ride(Rider with { HeartLimit = 150 }, Kickr("1.1 at 90"), strap); r.Wish = BikeAsk.Fixed(1.1f); r.Go(140);
        Check.That(r.Link.Now.Heart > 150 && r.Link.Now.Easing == Easing.HeartHigh && r.Things[0].Now.Watts <= 91, $"{r.Link.Now.Heart} {r.Link.Now.Easing} {r.Things[0].Now.Watts}");
        strap.Mishaps.Gone = true; r.Go(30); Check.That(r.Link.Now.Heart == 0 && r.Things[0].Now.Watts <= 91, "losing the strap does not bring the load back");
    }

    public static void SilentGameLetsGo()
    {
        var r = new Ride(Rider, Kickr("0.9")); r.Wish = BikeAsk.Road(.15f); r.Go(20); Check.That(r.Things[0].Now.Slope > .07f, "on the hill"); r.Silent = true; r.Go(4);
        Check.Near(r.Things[0].Now.Slope, 0, .0005, "flat when the game hangs"); Check.That(r.Link.Now.Easing == Easing.GameSilent, "says why");
    }

    public static void RidersStopWins()
    {
        var r = new Ride(Rider, Kickr("1 at 90")); r.Wish = BikeAsk.Fixed(1.2f); r.Go(15); r.Link.Stop(); r.Go(1.5); Check.That(r.Things[0].Now == Order.Flat, "let go"); r.Go(20); Check.That(r.Things[0].Now == Order.Flat, "and stays so"); r.Link.Resume(); r.Go(15); Check.That(r.Things[0].Now.Fixed, "until told");
    }

    public static void DropoutComesBack()
    {
        var t = Kickr("0.9 at 90"); var r = new Ride(Rider, t); r.Wish = BikeAsk.Road(.10f); r.Go(20);
        for (var i = 0; i < 5; i++)
        {
            t.Drop(); r.Go(.1); Check.That(!r.Link.Now.Connected && r.Link.Now.Effort == 0, "gone means no effort"); Check.That(r.Link.Devices[0].Stage == DeviceStage.Lost, "shown as lost");
            r.Go(1.5); Check.That(r.Link.Devices[0].Stage == DeviceStage.Ready, "back within two seconds"); Check.That(t.Now.Slope < .02f, "comes back light"); r.Go(15); Check.Near(t.Now.Slope, .05, .001, "and the hill returns");
        }
        t.Mishaps.Gone = true; r.Go(1500); Check.That(r.Link.Devices[0].Words.Contains("switched on"), "says what to do: " + r.Link.Devices[0].Words); var tries = t.Opened;
        t.Mishaps.Gone = false; r.Go(35); Check.That(r.Link.Now.Connected, "still looks for it after 25 minutes");
    }

    public static void DeadConnectionIsNoticed()
    {
        var t = Kickr("0.9"); var r = new Ride(Rider, t); r.Go(10); t.Mishaps.Mute = true; r.Go(4); Check.That(!r.Link.Now.Connected, "old numbers are not kept"); r.Go(12); Check.That(t.Opened >= 2, "opened again"); t.Mishaps.Mute = false; r.Go(10); Check.That(r.Link.Now.Connected, "and it is back");
        t.Mishaps.Deaf = true; r.Wish = BikeAsk.Road(.1f); r.Go(10); t.Mishaps.Deaf = false; r.Go(20); Check.Near(t.Now.Slope, .05, .001, "after it did not answer");
    }

    public static void TakenTrainerIsAskedAgain()
    {
        var t = Kickr("0.9"); var r = new Ride(Rider, t); r.Go(5); t.Mishaps.Taken = true; r.Wish = BikeAsk.Road(.1f); r.Go(6); Check.That(t.Orders.Count(o => o[0] == 0) >= 2, "asks for control again"); t.Mishaps.Taken = false; r.Go(20); Check.Near(t.Now.Slope, .05, .001, "has it back");
    }

    public static void RubbishDoesNoHarm()
    {
        var t = Kickr("0.9 at 90"); t.Mishaps.RubbishEvery = 3; t.Mishaps.SpikeEvery = 7; var r = new Ride(Rider, t); r.Wish = BikeAsk.Road(.06f); r.Go(10); float most = 0, slope = 0;
        r.Go(300, () => { var b = r.Link.Now; most = Math.Max(most, b.Watts); slope = Math.Max(slope, t.Now.Slope); Check.That(float.IsFinite(b.Watts) && float.IsFinite(b.Effort) && b.Cadence is >= 0 and <= 220, "sane numbers"); });
        Check.That(most < 700, "spikes are kept out: " + most); Check.That(slope <= .0301f, "slope stays right"); Check.That(r.Link.Now.Connected, "still connected");
    }

    public static void HeldPowerIsNotAStuckSensor()
    {
        var t = Kickr("0.7 at 85"); var r = new Ride(Rider, t) { Wish = BikeAsk.Fixed(.7f) }; r.Go(70);
        Check.That(r.Link.Now.Watts > 120, "watts stand still while the trainer holds them: " + r.Link.Now.Watts);
    }
    public static void StuckSensorIsSeenThrough()
    {
        var t = Kickr("0.9 at 90 for 20 s, then stop"); var r = new Ride(Rider, t); r.Go(15); t.Mishaps.Stuck = true; r.Go(35); Check.That(r.Link.Now.Watts == 0, "no free watts: " + r.Link.Now.Watts);
    }

    public static void EverySensorAloneIsEnough()
    {
        foreach (var kind in new[] { SimKind.PowerMeter, SimKind.SpeedSensor, SimKind.CadenceSensor })
        {
            var r = new Ride(Rider, Kickr("0.9 at 85 for 40 s, then stop", kind)); r.Go(30); var b = r.Link.Now;
            Check.That(b.Connected && b.Pedalling && b.Effort > .3f, $"{kind}: rides, {b.Watts} W"); Check.That(b.PowerEstimated == (kind != SimKind.PowerMeter), kind + ": says whether it is a guess");
            r.Go(20); Check.That(!r.Link.Now.Pedalling && r.Link.Now.Effort < .05f, $"{kind}: sees the stop, {r.Link.Now.Effort}");
        }
    }

    public static void BestSourceIsChosenAndReplaced()
    {
        var meter = new SimTrainer(SimKind.PowerMeter, "sim:2", new SimRider("0.5 at 70")); var t = Kickr("1 at 90"); var r = new Ride(Rider, t, meter); r.Go(10);
        Check.Near(r.Link.Now.Watts, 200, 12, "power from the trainer"); Check.Near(r.Link.Now.Cadence, 70, 4, "cadence from the crank");
        t.Mishaps.Gone = true; r.Go(5); Check.Near(r.Link.Now.Watts, 100, 8, "the meter takes over"); r.Link.Settings.PowerFrom = "sim:2"; t.Mishaps.Gone = false; r.Go(20); Check.Near(r.Link.Now.Watts, 100, 8, "unless the rider chose it");
    }

    public static void FindingIsOneQuestion()
    {
        var t = Kickr("0.9"); var strap = new SimTrainer(SimKind.HeartStrap, "sim:2", new SimRider("1")); var radio = new SimRadio(t, strap); var settings = new BikeSettings(); var link = new BikeLink(Rider, settings, radio); link.Look(true); double time = 0;
        void Go(double s) { for (var e = time + s; time < e; time += .02) { radio.Step(time); link.Pump(time); link.Ask(BikeAsk.Road(0)); } }
        Go(3); Check.That(link.Suggestion?.Address == "sim:1", "offers the trainer"); Check.That(link.Around.Length == 2 && link.Around[0].Address == "sim:1", "trainer first");
        link.Pair(link.Suggestion!); link.Look(false); Go(5); Check.That(link.Now.Connected && settings.Devices.Count == 1, "connected and remembered");
        link.Forget("sim:1"); Go(3); Check.That(!link.Now.Connected && settings.Devices.Count == 0, "forgotten");
    }

    public static void ClosingLeavesItFlat()
    {
        var t = Kickr("0.9"); var r = new Ride(Rider, t); r.Wish = BikeAsk.Road(.15f); r.Go(20); Check.That(t.Now.Slope > .05f, "on the hill"); r.Link.DisposeAsync().AsTask().Wait(); Check.Near(t.Now.Slope, 0, .0005, "flat");
    }

    public static void CalibrationWalksThrough()
    {
        var t = Kickr("0.9"); var r = new Ride(Rider, t); r.Wish = BikeAsk.Road(.15f); r.Go(15); Check.That(r.Link.Calibrate(), "starts"); r.Go(1); var c = r.Link.Calibration; Check.That(c.Stage == CalibrationStage.SpeedUp && c.Target > 5, c.Words);
        t.FinishSpinDown(true); r.Go(.1); Check.That(r.Link.Calibration.Stage == CalibrationStage.Done, "done: " + r.Link.Calibration.Stage); r.Go(20); Check.That(t.Now.Slope > .05f, "the hill is back");
    }

    public static void VirtualGearsChangeTheFeel()
    {
        var t = Kickr("0.9 at 85"); var r = new Ride(Rider, new BikeSettings { VirtualGears = true }, t); r.Go(20); var a = t.Now.Slope; for (var i = 0; i < 4; i++) r.Link.Press(Press.ShiftUp); r.Go(3); var b = t.Now.Slope; for (var i = 0; i < 10; i++) r.Link.Press(Press.ShiftDown); r.Go(3);
        Check.That(b > a + .005f && t.Now.Slope < a, $"harder up, easier down: {a} {b} {t.Now.Slope}"); Check.That(r.Link.Now.Gear == 6, "gear " + r.Link.Now.Gear);
    }

    public static void RidesWithoutABike()
    {
        var r = new Ride(Rider, Kickr("stop")); r.Link.Pretend = new SimRider("0.65 of FTP at 85 rpm for 60 s, then 1.2 for 15 s, then rest for 5 s", false); r.Go(50); Check.Near(r.Link.Now.Effort, .65, .01, "script"); Check.That(r.Link.Now.Connected, "counts as connected"); r.Go(22); Check.Near(r.Link.Now.Effort, 1.2, .02, "second part");
        var key = new KeyRider { More = true }; r.Link.Pretend = key; r.Go(3); Check.That(r.Link.Now.Effort > .7f, "keys pedal"); key.More = false; key.Coast = true; r.Go(3); Check.That(!r.Link.Now.Pedalling, "and coast");
    }

    public static void FtpLearnsFromRiding()
    {
        var r = new Ride(new RiderProfile { Kilograms = 75 }, new SimTrainer(SimKind.Kickr, "sim:1", new SimRider("1 at 88"), 230)); r.Go(60); Check.Near(r.Link.Now.Ftp, 112, 2, "a gentle first guess"); r.Go(1500);
        Check.That(r.Link.Now.Ftp is > 205 and < 235, "found by riding: " + r.Link.Now.Ftp);
    }

    public static void NoWasteWhileRiding()
    {
        var r = new Ride(Rider, Kickr("0.9")); r.Go(5); var before = GC.GetAllocatedBytesForCurrentThread(); var n = 0; long sum = 0;
        for (var i = 0; i < 1000; i++) { r.Link.Ask(BikeAsk.Road(.02f)); var b = r.Link.Now; sum += (long)b.Watts; n++; }
        Check.That(GC.GetAllocatedBytesForCurrentThread() - before < 200, "asking and reading take no memory");
    }

    // a KICKR that brakes by its own sums, for a rider of another weight than ours
    static SimTrainer Real(string script, float gear = 2.6f, float kilos = 75) => new(SimKind.Kickr, "sim:1", new SimRider(script)) { Rolls = kilos, Ratio = gear };

    public static void WorkFeelsRightInAnyGear()
    {
        foreach (var gear in new[] { 1.8f, 2.6f, 3.6f }) foreach (var (effort, rpm) in new[] { (.8f, 60f), (.6f, 85f), (.95f, 85f), (.65f, 100f) })
        {
            if (gear > 3 && effort < .7f || gear < 2 && rpm < 70) continue; // no hill makes these right: told as a shift, below
            var r = new Ride(Rider, Real($"1 at {rpm}", gear)) { Wish = BikeAsk.Work(effort, rpm, .02f) }; r.Go(25); float sum = 0; int n = 0; r.Go(5, () => { sum += r.Link.Now.Watts; n++; });
            Check.Near(sum / n / 200, effort, .07f, $"gear {gear}, {effort} at {rpm}"); Check.That(r.MostSlopeStep < .012f, "and it came gently: " + r.MostSlopeStep); Check.That(r.Link.Now.Shift == 0, "no shift asked");
        }
    }
    public static void AWrongGearIsTold()
    {
        var r = new Ride(Rider, Real("1 at 95", 4.2f)) { Wish = BikeAsk.Work(.5f, 95, 0) }; r.Go(20); Check.That(r.Link.Now.Shift == -1, "far too big: an easier one");
        r = new Ride(Rider, Real("1 at 55", 1.1f)) { Wish = BikeAsk.Work(1, 55, 0) }; r.Go(20); Check.That(r.Link.Now.Shift == 1, "far too small: a harder one"); Check.That(r.Things[0].Now.Slope <= Rider.SteepestFelt + .001f, "and never steeper than the rider allows");
    }
    public static void ShiftsAreHeard()
    {
        var t = Real("1 at 85"); var r = new Ride(Rider, t); int up = 0, down = 0; void Count() { while (r.Link.TryPress(out var p)) { if (p == Press.ShiftUp) up++; if (p == Press.ShiftDown) down++; } }
        r.Go(20, Count); Check.That(up == 0 && down == 0, "even riding is no shift"); t.Ratio = 2.6f * 1.09f; r.Go(6, Count); Check.That((up, down) == (1, 0), $"one cog harder: {up} {down}");
        t.Ratio = 2.6f; r.Go(6, Count); Check.That((up, down) == (1, 1), $"and back: {up} {down}"); r.Go(60, Count); Check.That((up, down) == (1, 1), "nothing more");
    }
    public static void AMinuteShowsWhatWorks()
    {
        var r = new Ride(Rider, Real("1 at 80")); var t = new Tryout(); void Each() { t.Step(.02f, r.Link.Now); r.Wish = t.Ask; }
        r.Go(70, Each); Check.That(t.Done && t.AllGood, string.Join("; ", t.Lines));
        var deaf = Real("1 at 80"); deaf.Mishaps.Taken = true; r = new Ride(Rider, deaf); t = new Tryout(); r.Go(90, Each); Check.That(!t.AllGood, "a trainer that another program holds is found out");
    }
}
