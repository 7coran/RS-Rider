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
