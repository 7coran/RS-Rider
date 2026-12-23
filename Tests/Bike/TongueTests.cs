using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;

/// <summary>A ride with any mix of make-believe devices, on a clock of its own.</summary>
sealed class Gathering
{
    public readonly BikeLink Link; public readonly BikeSettings Settings; public double Time = 100; public BikeAsk Wish = BikeAsk.Road(0); public bool Silent;
    public readonly List<Press> Presses = [];
    readonly SimAir air;
    public Gathering(BikeSettings settings, params IRadio[] things)
    {
        Settings = settings; air = new(things);
        foreach (var t in things) { var a = t is SimThing s ? s.Address : ((SimTrainer)t).Address; if (!settings.Devices.Any(d => d.Address == a)) settings.Devices.Add(new(a, a)); }
        Link = new(new() { Ftp = 200, Kilograms = 75 }, settings, air);
    }
    public void Go(double seconds, Action? each = null)
    {
        for (var end = Time + seconds; Time < end - 1e-9;) { Time += .02; air.Step(Time); Link.Pump(Time); if (!Silent) Link.Ask(Wish); while (Link.TryPress(out var p)) Presses.Add(p); each?.Invoke(); }
    }
}

public static class TogetherTests
{
    /// <summary>A KICKR of 2018 with everything a rider could own beside it: each does its own part and none gets in the trainer's way.</summary>
    public static void AKickrWithEverythingBesideIt()
    {
        var set = new BikeSettings(); var kickr = new SimTrainer(SimKind.Kickr, "sim:k", new SimRider("0.8 at 90")); var fan = new SimHeadwind("sim:f"); var plate = new SimSterzo("sim:s"); var strap = new SimTrainer(SimKind.HeartStrap, "sim:h", new SimRider("0.8"));
        var g = new Gathering(set, kickr, fan, plate, strap) { Wish = BikeAsk.Road(.08f) with { Speed = 9 } }; g.Go(15); var n = g.Link.Now;
        Check.That(g.Link.Devices.All(d => d.Stage == DeviceStage.Ready), "all four are there: " + string.Join("; ", g.Link.Devices.Select(d => d.Name + " " + d.Words)));
        Check.Near(n.Watts, 160, 12, "the trainer's watts"); Check.Near(kickr.Now.Slope, .04, .002, "the hill"); Check.That(n.Heart > 80, "the heart"); Check.That((n.Live & (Parts.Fan | Parts.Steering)) == (Parts.Fan | Parts.Steering), "wind and steering");
        Check.That(fan.Speed > 50, "the fan blows: " + fan.Speed); fan.Gone = plate.Gone = true; g.Go(15); Check.That(g.Link.Now.Connected && Math.Abs(kickr.Now.Slope - .04) < .002, "the ride goes on without them");
        fan.Gone = plate.Gone = false; g.Go(25); Check.That(fan.Speed > 50, "and they come back"); g.Link.Stop(); g.Go(3); Check.That(fan.Speed == 0 && kickr.Now.Slope <= .001, "stop means everything");
    }
}
