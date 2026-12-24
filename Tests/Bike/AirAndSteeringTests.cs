using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Tongues;

/// <summary>Fans, steering plates and climb units.</summary>
public static class AirAndSteeringTests
{
    static SimTrainer Kickr(string script = "0.8 at 90", SimKind kind = SimKind.Kickr) => new(kind, "sim:1", new SimRider(script));
    static BikeAsk Riding(float speed) => BikeAsk.Road(0) with { Speed = speed };
    static string Hex(IEnumerable<(Guid To, byte[] Data)> told) => string.Join(' ', told.Select(t => Convert.ToHexString(t.Data)));

    // ---------- fans ----------
    public static void HeadwindHearsExactlyThis()
    {
        var fan = new SimHeadwind("sim:2"); var g = new Gathering(new(), Kickr(), fan) { Wish = Riding(0) }; g.Go(5);
        Check.That(fan.Told.Count == 0, "nobody rides yet, so the fan is left as it is: " + Hex(fan.Told));
        g.Wish = Riding(6.25f); g.Go(5); Check.That(Hex(fan.Told) == "0404 0232", "by hand, then half: " + Hex(fan.Told)); Check.That(fan.Told.All(t => t.To == SimHeadwind.Point), "all to one place");
        g.Wish = Riding(20); g.Go(3); Check.That(Hex(fan.Told).EndsWith("0264"), "never more than all of it: " + Hex(fan.Told));
        g.Wish = Riding(0); g.Go(2); Check.That(Hex(fan.Told).EndsWith("0264 0200") && fan.Speed == 0, "and still: " + Hex(fan.Told));
        g.Wish = Riding(5); g.Go(3); g.Link.DisposeAsync().AsTask().Wait(); Check.That(Hex(fan.Told).EndsWith("0228 0401") && fan.Mode == 1, "off at the end: " + Hex(fan.Told));
    }

    public static void AriaHearsExactlyThis()
    {
        var fan = new SimAria("sim:2"); var g = new Gathering(new(), Kickr(), fan) { Wish = Riding(6.25f) }; g.Go(8);
        Check.That(Hex(fan.Told) == "0400 0500 030132", "awake, by hand, half: " + Hex(fan.Told)); Check.That(fan.Told.All(t => t.To == SimAria.Point), "to the right place");
        g.Link.DisposeAsync().AsTask().Wait(); Check.That(Hex(fan.Told).EndsWith("030100") && fan.Speed == 0, "still at the end");
    }

    public static void FansFollowWhatTheRiderChose()
    {
        foreach (var make in new Func<(SimThing, Func<int>)>[] { () => { var f = new SimHeadwind("sim:2"); return (f, () => f.Speed); }, () => { var f = new SimAria("sim:2"); return (f, () => f.Speed); } })
        {
            var (fan, speed) = make(); var set = new BikeSettings { FanMost = .5f }; var g = new Gathering(set, Kickr("0.7 at 90"), fan) { Wish = Riding(12.5f) };
            g.Go(8); Check.Near(speed(), 50, 2, "speed, no stronger than allowed"); Check.That(g.Link.Now.Live.HasFlag(Parts.Fan), "the game knows of it");
            set.FanMost = 1; set.Fan = FanMode.Effort; g.Go(12); Check.Near(speed(), 50, 6, "effort: 0.7 is half");
            set.Fan = FanMode.Off; g.Go(3); Check.That(speed() == 0, "switched off in the game");
        }
        var strap = new SimTrainer(SimKind.HeartStrap, "sim:3", new SimRider("1.1")); var wind = new SimHeadwind("sim:2"); var h = new Gathering(new() { Fan = FanMode.Heart }, Kickr("1 at 90"), wind, strap); h.Go(90);
        Check.Near(wind.Speed, Math.Clamp((h.Link.Now.Heart - 90) / .8f, 0, 100), 5, "heart, at " + h.Link.Now.Heart);
    }

    public static void NoRideNoWind()
    {
        foreach (var mode in new[] { FanMode.Speed, FanMode.Effort, FanMode.Heart })
        {
            Gathering New(out SimHeadwind fan, string script = "1 at 90") { fan = new("sim:2"); var g = new Gathering(new() { Fan = mode }, Kickr(script), fan, new SimTrainer(SimKind.HeartStrap, "sim:3", new SimRider("1.1"))); g.Go(30); Check.That(fan.Speed > 20, $"{mode}: blows first, {fan.Speed}"); return g; }
            var g = New(out var fan, "1 at 90 for 32 s, then stop"); g.Go(20); Check.That(fan.Speed == 0, $"{mode}: the rider stopped, {fan.Speed}");
            g = New(out fan); g.Silent = true; g.Go(5); Check.That(fan.Speed == 0, $"{mode}: the game hangs, {fan.Speed}"); g.Silent = false; g.Go(5); Check.That(fan.Speed > 20, $"{mode}: and is back");
            g = New(out fan); g.Link.Stop(); g.Go(2); Check.That(fan.Speed == 0, $"{mode}: the rider said stop, {fan.Speed}");
            g = New(out fan); g.Link.DisposeAsync().AsTask().Wait(); Check.That(fan.Mode == 1, $"{mode}: closed");
        }
    }

    public static void TheRidersFingerWins()
    {
        foreach (var (mode, speed) in new (byte, byte)[] { (4, 75), (2, 0), (1, 0) })
        {
            var fan = new SimHeadwind("sim:2"); var g = new Gathering(new(), Kickr(), fan) { Wish = Riding(5) }; g.Go(10); fan.Press(mode, speed); var n = fan.Told.Count; float s = 5; g.Go(60, () => g.Wish = Riding(s += .002f));
            Check.That(fan.Told.Count - n <= 1 && fan.Mode == mode, $"left alone at {mode}: {Hex(fan.Told.Skip(n))}"); Check.That(g.Link.Devices[1].Words.Contains("by hand"), "says so");
            n = fan.Told.Count; g.Link.DisposeAsync().AsTask().Wait(); Check.That(fan.Told.Count == n, "nor switched off at the end");
        }
        var aria = new SimAria("sim:2"); var a = new Gathering(new(), Kickr(), aria) { Wish = Riding(5) }; a.Go(10); aria.Press(0, 90); a.Go(20); Check.That(aria.Speed == 90, "the same for a fan that says it only once");
    }

    public static void ChangingWindIsNoFinger()
    {
        var fan = new SimHeadwind("sim:2") { RubbishEvery = 4, LosesEvery = 5 }; var g = new Gathering(new(), Kickr(), fan);
        g.Go(600, () => g.Wish = Riding(6 + 5 * MathF.Sin((float)g.Time * .7f))); Check.That(!g.Link.Devices[1].Words.Contains("by hand"), "ups and downs, lost letters and rubbish are not the rider");
        g.Wish = Riding(10); g.Go(15); Check.Near(fan.Speed, 80, 2, "and it stands right in the end");
        fan = new("sim:2"); g = new(new(), Kickr(), fan) { Wish = Riding(5) }; g.Go(5); g.Wish = Riding(0); g.Go(5); fan.Press(5, 0); g.Go(30); g.Wish = Riding(5); g.Go(5); Check.Near(fan.Speed, 40, 2, "a fan that fell asleep at the lights wakes up");
    }

    public static void AFanNeverHoldsAnybodyUp()
    {
        var fan = new SimHeadwind("sim:2") { Refuses = true }; var t = Kickr("0.9"); var g = new Gathering(new(), fan, t) { Wish = BikeAsk.Road(.1f) }; g.Go(30);
        Check.Near(t.Now.Slope, .05, .001, "the hill comes all the same"); Check.That(g.Link.Now.Connected && g.Link.Devices[0].Stage == DeviceStage.Ready, "and nobody is thrown out");
        fan.Gone = true; g.Go(20); Check.That(g.Link.Now.Connected && g.Link.Now.Watts > 150, "nor when it is gone"); fan.Gone = fan.Refuses = false; g.Go(40); Check.That(fan.Speed > 20, "it comes back by itself");
        for (var i = 0; i < 5; i++) { fan.Drop(); g.Go(8); Check.That(fan.Mode == 4 && fan.Speed > 20, "again after a dropout"); }
        Check.That((g.Link.Devices[0].Can & ~Parts.Fan) == 0, "a fan is only a fan: " + g.Link.Devices[0].Can);
    }

    // ---------- steering ----------
    public static void ThePlateIsAnswered()
    {
        foreach (var (asked, answer) in SimSterzo.Known) { var a = Sterzo.Answer((ushort)(asked[0] | asked[1] << 8)); Check.That(a == (answer[0] | answer[1] << 8), $"{Convert.ToHexString(asked)}: {a:x4}"); }
        var plate = new SimSterzo("sim:2"); var g = new Gathering(new(), Kickr(), plate); g.Go(3);
        Check.That(Hex(plate.Told) == "0310 0311C0EE 0202", "hello, answer, pace: " + Hex(plate.Told)); Check.That(plate.Told.All(t => t.To == SimSterzo.Point), "to the right place");
        Check.That(g.Link.Now.Live.HasFlag(Parts.Steering) && !g.Link.Now.Live.HasFlag(Parts.Tilt) && !g.Link.Now.Live.HasFlag(Parts.Fan), "steers, and nothing else: " + g.Link.Now.Live);
    }

    public static void RightIsRight()
    {
        foreach (var rizer in new[] { false, true })
        {
            var plate = new SimSterzo("sim:2"); var lift = new SimRizer("sim:2"); var g = new Gathering(new(), Kickr(), rizer ? lift : plate); g.Go(3);
            float At(float degrees) { plate.Degrees = lift.Degrees = degrees; g.Go(.5); return g.Link.Now.Steer; }
            Check.Near(At(16), .5, .01, "half to the right"); Check.Near(At(-16), -.5, .01, "half to the left"); Check.That(At(36) == 1 && At(-36) == -1, "all the way"); Check.That(At(1) == 0 && At(-1.4f) == 0, "a plate at rest wanders"); Check.Near(At(3), .036, .005, "no jump beside the middle");
        }
    }

    public static void SteeringSurvivesBadAir()
    {
        var plate = new SimSterzo("sim:2") { RubbishEvery = 3, Degrees = 16 }; var g = new Gathering(new(), Kickr(), plate); g.Go(30); Check.That(plate.Talks, "answered in spite of rubbish"); var odd = 0; var all = 0;
        g.Go(60, () => { all++; if (Math.Abs(g.Link.Now.Steer - .5f) > .01f) odd++; }); Check.That(odd < all / 20, $"rubbish does not steer: {odd} of {all}");
        for (var i = 0; i < 5; i++) { plate.Drop(); g.Go(.1); Check.That(g.Link.Now.Steer == 0, "gone means straight on"); g.Go(12); Check.Near(g.Link.Now.Steer, .5, .01, "steers again"); }
        plate.RubbishEvery = 0; g.Go(1); plate.Mute = true; g.Go(5); Check.That(g.Link.Now.Steer == 0, "a plate that falls silent lets go"); plate.Mute = false; g.Go(1); Check.Near(g.Link.Now.Steer, .5, .01, "until it speaks");
        Check.That(g.Link.Now.Connected && g.Link.Now.Watts > 130, "the ride goes on");
    }

    // ---------- climb units ----------
    public static void RizerTiltsWithTheHill()
    {
        Check.That(Convert.ToHexString(Rizer.Tilt(48)) == "0A3000" && Convert.ToHexString(Rizer.Tilt(-35)) == "0ADDFF" && Convert.ToHexString(Rizer.Tilt(999)) == "0AC800", "the bytes");
        var lift = new SimRizer("sim:2"); var t = Kickr(); var g = new Gathering(new(), t, lift) { Wish = BikeAsk.Road(.10f) }; g.Go(20); Check.Near(lift.Asked, 5, .05, "as steep as the pedals feel"); Check.That(g.Link.Now.Live.HasFlag(Parts.Tilt | Parts.Steering), "lift and steering in one");
        g.Wish = BikeAsk.Road(-.06f); g.Go(15); Check.Near(lift.Asked, t.Now.Slope * 100, .06, "downhill"); Check.That(lift.Asked < -1, "really down: " + lift.Asked); var letters = lift.Told.Count; g.Go(60); Check.That(lift.Told.Count - letters <= 5, "does not chatter");
        g.Wish = BikeAsk.Road(.10f); g.Go(20); g.Link.Stop(); g.Go(5); Check.That(lift.Asked == 0, "flat when the rider says stop"); g.Link.Resume(); g.Go(20); g.Silent = true; g.Go(6); Check.That(lift.Asked == 0, "flat when the game hangs");
        g.Silent = false; g.Wish = BikeAsk.Fixed(.8f); g.Go(20); Check.That(lift.Asked == 0, "flat while the trainer holds a power"); g.Wish = BikeAsk.Road(.10f); g.Go(20); Check.That(lift.Asked > 4, "up again"); g.Link.DisposeAsync().AsTask().Wait(); Check.That(lift.Asked == 0, "flat at the end");
    }

    /// <summary>Wahoo's CLIMB is paired with the KICKR and moves by what the KICKR is told, in either language. So it is enough that the slope goes there, and none goes there while a power is held.</summary>
    public static void KickrIsToldWhatItsClimbNeeds()
    {
        foreach (var kind in new[] { SimKind.Kickr, SimKind.KickrOldFirmware })
        {
            var t = Kickr(kind: kind); byte slope = (byte)(kind == SimKind.Kickr ? 0x11 : 0x46); var g = new Gathering(new(), t) { Wish = BikeAsk.Road(.10f) }; g.Go(20);
            var want = kind == SimKind.Kickr ? "110000F4012833" : "46" + Convert.ToHexString(BitConverter.GetBytes((ushort)MathF.Round(1.05f * 32767.5f)));
            Check.That(Convert.ToHexString(t.Orders.Last(o => o[0] == slope)) == want, $"{kind}: five percent, {Convert.ToHexString(t.Orders[^1])}");
            g.Wish = BikeAsk.Fixed(.8f); g.Go(8); var n = t.Orders.Count; g.Go(20); Check.That(t.Now.Fixed && t.Orders.Skip(n).All(o => o[0] != slope), "no slope while it holds a power");
        }
    }

    public static void EverythingAtOnce()
    {
        var t = Kickr("0.9"); var wind = new SimHeadwind("sim:2"); var plate = new SimSterzo("sim:3") { Degrees = -36 }; var lift = new SimRizer("sim:4"); var aria = new SimAria("sim:5");
        var g = new Gathering(new(), wind, plate, lift, aria, t) { Wish = BikeAsk.Road(.10f) with { Speed = 5 } }; g.Go(20);
        Check.That(wind.Speed == 40 && aria.Speed == 40 && g.Link.Now.Steer == -1 && lift.Asked > 4, $"{wind.Speed} {aria.Speed} {g.Link.Now.Steer} {lift.Asked}"); Check.Near(t.Now.Slope, .05, .001, "the trainer among them is still the trainer");
        g.Link.Look(true); g.Go(2); foreach (var d in g.Link.Devices.Take(4)) Check.That((d.Can & (Parts.Slope | Parts.FixedPower | Parts.Power)) == 0, d.Name + " is no trainer: " + d.Can);
        Check.That((AllTongues.Kind("HEADWIND 1A2B") != null) && (AllTongues.Kind("Aria") != null) && !(AllTongues.Kind("KICKR CLIMB 0001") != null) && !(AllTongues.Kind("") != null) && !(AllTongues.Kind(null) != null), "found by name where a device keeps its service to itself");
    }
}
