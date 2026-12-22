using Rider.Bike;
using Rider.Bike.Company;
using Rider.Bike.Signals;
using Rider.Bike.Sim;

public static class RideTests
{
    static float Kmh(float watts, BikeAsk road) => RideModel.Settled(watts, 84, road) * 3.6f;

    public static void SpeedsAreWhatRidersKnow()
    {
        Check.Near(Kmh(200, BikeAsk.Road(0)), 34, 2, "200 W on the flat"); Check.Near(Kmh(100, BikeAsk.Road(0)), 25.5, 2, "100 W on the flat");
        Check.Near(Kmh(200, BikeAsk.Road(.08f)), 9.9, 1, "200 W up eight percent"); Check.That(Kmh(0, BikeAsk.Road(-.05f)) is > 45 and < 65, "rolling down five percent: " + Kmh(0, BikeAsk.Road(-.05f)));
        var d = Kmh(200, BikeAsk.Road(0, draft: 1)) / Kmh(200, BikeAsk.Road(0)); Check.That(d is > 1.08f and < 1.16f, "a wheel helps by about a tenth of the speed: " + d);
        Check.That(Kmh(150, BikeAsk.Road(0, Surface.Mud)) is > 10 and < 20, "mud is slow but no crawl: " + Kmh(150, BikeAsk.Road(0, Surface.Mud)));
    }
    public static void FrameRateChangesNothing()
    {
        float a = 0, b = 0, c = 0; for (var i = 0; i < 600; i++) a = RideModel.Step(a, .05f, 220, 84, BikeAsk.Road(.02f)); for (var i = 0; i < 1800; i++) b = RideModel.Step(b, 1 / 60f, 220, 84, BikeAsk.Road(.02f)); for (var i = 0; i < 7200; i++) c = RideModel.Step(c, 1 / 240f, 220, 84, BikeAsk.Road(.02f));
        Check.Near(a, b, .01, "20 against 60"); Check.Near(c, b, .02, "240 against 60");
    }
    public static void NeverBackwardsNeverNonsense()
    {
        var v = 0f; for (var i = 0; i < 100; i++) v = RideModel.Step(v, .05f, 0, 84, BikeAsk.Road(.15f)); Check.That(v == 0, "stands on a hill");
        foreach (var x in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -5, 1e30f })
        {
            v = RideModel.Step(x, x, x, x, new() { Slope = x, ExtraSlope = x, Draft = x }, x); Check.That(v is >= 0 and <= RideModel.Fastest, "nonsense gives a speed: " + v);
            v = RideModel.Step(5, .05f, x, x, new() { Slope = x, ExtraSlope = x, Draft = x }, x); Check.That(v is >= 0 and <= RideModel.Fastest, "nonsense gives a speed: " + v);
        }
        v = 10; var s = 0f; while (v > 0) { v = RideModel.Step(v, .05f, 0, 84, BikeAsk.Road(0), 1); s += .05f; } Check.That(s is > 1.2f and < 2.5f, "brakes in " + s);
    }

    static BikeNow B(float push, float cadence, bool pedalling = true) => new() { Connected = true, Push = push, Effort = push, Cadence = cadence, Pedalling = pedalling, Watts = push * 200 };
    static void Go(Feats f, float seconds, BikeNow b) { for (var i = 0; i < seconds * 20; i++) f.Step(.05f, b); }
    public static void FeatsAreSeen()
    {
        var f = new Feats(); Go(f, 15, B(.8f, 85)); Check.Near(f.EvenCadenceFor, 15, .2, "even cadence"); Check.That(f.Stray < .02f, "steady"); Check.That(f.CoastingFor == 0, "not coasting");
        Go(f, .2f, B(.02f, 80)); Check.That(f.CoastingFor >= .15f, "power falls first"); Go(f, 1, B(0, 0, false)); Check.Near(f.CoastingFor, 1.2, .1, "coasts on");
        Go(f, 6, B(1.9f, 110)); Check.Near(f.SprintFor, 6, .1, "sprint"); Check.Near(f.SprintTop, 1.9, .01, "its top"); Go(f, 5, B(.9f, 55)); Check.Near(f.GrindFor, 5, .1, "grind"); Check.Near(f.SprintTop, 1.9, .01, "remembered");
        f.Reset(); var spun = 0; for (var i = 0; i < 100; i++) { f.Step(.05f, B(.7f, 70 + Math.Min(i, 40) * .75f)); if (f.SpunUp) spun++; } Check.That(spun == 1, "spun up once: " + spun);
        var h = new Held(.7f, .9f); for (var i = 0; i < 200; i++) h.Step(.05f, i % 40 < 10 ? .6f : .8f); Check.That(h.For > 6, "short slips are forgiven"); for (var i = 0; i < 40; i++) h.Step(.05f, .3f); Check.That(h.For == 0, "long ones are not");
    }
    public static void SameRideSameFeats()
    {
        static string Run() { var f = new Feats(); var s = new SimRider("0.7 at 80 for 20 s, then 1.8 at 105 for 9 s, then rest for 4 s, repeat"); var t = ""; for (var i = 0; i < 4000; i++) { s.Step(.05f, 200, out var w, out var c, out _); f.Step(.05f, B(w / 200, c, c > 25)); if (i % 97 == 0) t += $"{f.CoastingFor:R} {f.SprintFor:R} {f.Stray:R} {f.Work:R};"; } return t; }
        Check.That(Run() == Run(), "replays to the last digit");
    }
    public static void ScriptsAreRead()
    {
        var s = new SimRider("0.65 of FTP at 85 rpm for 60 s, then 1.2 for 15 s, then rest for 1 min, repeat").Script; Check.That(s.Count == 3 && s[1].Cadence == 85 && s[2].Seconds == 60 && s[2].Effort == 0, "script");
        try { _ = new SimRider("fast please"); Check.That(false, "nonsense is refused"); } catch (FormatException e) { Check.That(e.Message.Contains("fast please"), "and named"); }
    }
    public static void CompanyRides()
    {
        Check.That(Draft.Behind(1, 0) == 1 && Draft.Behind(15, 0) == 0 && Draft.Behind(-1, 0) == 0 && Draft.Behind(3, 2) == 0, "draft"); Check.That(Draft.Together([1, .8f, .8f]) <= 1, "never more than whole");
        var p = PaceRider.For("Bob", .7f, new() { Ftp = 200, Kilograms = 75 }); for (var i = 0; i < 2400; i++) p.Step(.05f, BikeAsk.Road(0)); Check.Near(p.Speed, RideModel.Settled(140, 84, BikeAsk.Road(0)), .1, "as fast as the rider at that effort");
        var at = p.Distance; double friend = at - 60; for (var i = 0; i < 2400; i++) { friend += 6 * .05; p.Step(.05f, BikeAsk.Road(0), friend); } Check.That(p.Distance - friend < 35, "waits: " + (p.Distance - friend));
        var g = new Ghost([(0, 0), (10, 100), (20, 150), (20, 150), (30, 300)]); Check.Near(g.At(15), 125, .01, "ghost place"); Check.Near(g.Lead(8, 100), 2, .01, "two seconds ahead");
        // three friends of very different strength stay within sight, and the weak one still has to ride
        double[] d = [0, 0, 0]; float[] v = [0, 0, 0], w = [120, 200, 320];
        for (var i = 0; i < 20 * 1200; i++) { var mid = d.Average(); for (var k = 0; k < 3; k++) { v[k] = RideModel.Step(v[k], .05f, w[k] * KeepTogether.Share(d[k], mid, true), 84, BikeAsk.Road(i / 4000 % 2 == 0 ? .04f : -.01f)); d[k] += v[k] * .05; } }
        Check.That(d.Max() - d.Min() < 60, "together after twenty minutes: " + (d.Max() - d.Min()));
    }
}

public static class SignalTests
{
    public static void BikeDataWithEverythingInIt()
    {
        byte[] d = [0xFE, 0x1F, 0x10, 0x0E, 1, 1, 0xB4, 0, 2, 2, 1, 2, 3, 5, 0, 0xFA, 0, 9, 9, 1, 1, 2, 2, 3, 0x8C, 50, 1, 1, 2, 2];
        Check.That(Sensors.BikeData(d, out var s), "read"); Check.Near(s.WheelSpeed * 3.6, 36, .01, "speed"); Check.Near(s.Cadence, 90, .01, "cadence"); Check.Near(s.Watts, 250, .01, "watts"); Check.Near(s.Heart, 140, .01, "heart");
        for (var n = 0; n < d.Length - 6; n++) Sensors.BikeData(d.AsSpan(0, n), out _);
        Check.That(!Sensors.BikeData(d.AsSpan(0, 12), out _), "cut messages are refused");
    }
    public static void CountersStartOver()
    {
        var s = new Sensors(); byte[] M(ushort n, ushort t) => [2, (byte)n, (byte)(n >> 8), (byte)t, (byte)(t >> 8)]; ushort n = 65530, t = 64000; double now = 0; Said r = default;
        for (var i = 0; i < 20; i++) { s.SpeedCadence(M(n, t), now, out r); n++; t += 683; now += .667; } Check.Near(r.Cadence, 90, .5, "over the edge of both counters");
        for (var i = 0; i < 5; i++) { s.SpeedCadence(M((ushort)(n - 1), (ushort)(t - 683)), now, out r); now += 1; } Check.That(r.Cadence == 0, "stands still");
    }
    public static void OrdersAreWrittenAsTheStandardSays()
    {
        Check.That(Machine.Slope(.05f).SequenceEqual(new byte[] { 0x11, 0, 0, 0xF4, 1, 40, 51 }), "slope"); Check.That(Machine.Slope(-.025f)[3..5].SequenceEqual(new byte[] { 0x06, 0xFF }), "downhill"); Check.That(Machine.Watts(250).SequenceEqual(new byte[] { 5, 250, 0 }), "watts");
        Check.That(Wahoo.Slope(0).SequenceEqual(new byte[] { 0x46, 0, 0x80 }), "Wahoo flat"); Check.That(Wahoo.Watts(300).SequenceEqual(new byte[] { 0x42, 0x2C, 1 }), "Wahoo watts");
        var r = Machine.Features([0, 0, 0, 0, 0x0C, 0xA0, 0, 0]); Check.That(r is { Slope: true, Power: true, Level: true, SpinDown: true }, "features");
    }
    public static void ControllersPressOnce()
    {
        var b = new Buttons(); var got = new List<Press>();
        b.Clicker([0x37, 8, 0, 16, 1], got.Add); b.Clicker([0x37, 8, 0, 16, 1], got.Add); b.Clicker([0x37, 8, 1, 16, 1], got.Add); b.Clicker([0x37, 8, 1, 16, 0], got.Add); Check.That(got.SequenceEqual([Press.ShiftUp, Press.ShiftDown]), "clicker: " + string.Join(' ', got));
        got.Clear(); b = new(); b.Clicker([0x23, 8, 0xEF, 0xFF, 0xFF, 0xFF, 0x0F, 0x1A, 5, 8, 1, 16, 0xC8, 1], got.Add); Check.That(got.SequenceEqual([Press.Ok]), "A on the ride bar: " + string.Join(' ', got)); Check.Near(b.Steer, 1, .01, "right paddle out steers right");
        got.Clear(); b.Open([1, 0x14, 1, 0x1B, 0x94], got.Add); b.Open([1, 0x14, 1], got.Add); Check.That(got.SequenceEqual([Press.Ok]), "open standard"); Check.Near(b.Steer, 10 / 35f, .01, "ten degrees");
        var random = new Random(5); var junk = new byte[24]; for (var i = 0; i < 200000; i++) { random.NextBytes(junk); if (i % 2 == 0) junk[0] = (byte)(i % 4 == 0 ? 0x23 : 0x37); var n = random.Next(24); b.Clicker(junk.AsSpan(0, n), _ => { }); b.Open(junk.AsSpan(0, n), _ => { }); Check.That(MathF.Abs(b.Steer) <= 1 && b.Brake is >= 0 and <= 1, "junk"); }
    }
    public static void AnyBytesAreSafe()
    {
        var random = new Random(7); var s = new Sensors(); var d = new byte[40];
        for (var i = 0; i < 300000; i++) { random.NextBytes(d); var x = d.AsSpan(0, random.Next(40)); Sensors.BikeData(x, out _); s.PowerData(x, i * .1, out _); s.SpeedCadence(x, i * .1, out _); Sensors.HeartData(x, out _); Machine.Features(x); var r = new Reach(); Machine.PowerLimits(x, ref r); Machine.LevelLimits(x, ref r); Check.That(r.MostWatts > r.LeastWatts && r.MostLevel > r.LeastLevel, "limits stay in order"); }
    }
}
