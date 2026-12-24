using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>What a fan, a climb unit or anything else that acts by itself may follow. All of it is after the rider's own limits.</summary>
/// <param name="Slope">The slope the pedals feel, as rise over run: 0 while the trainer holds a power.</param>
/// <param name="Road">The slope under the wheel in the game, clean but not softened.</param>
/// <param name="Speed">Metres a second in the game, 0 when standing.</param>
/// <param name="Effort">Share of one-hour power, 0 when nobody pedals.</param>
/// <param name="Wind">How hard a fan should blow, 0 to 1, as the rider set it. 0 when it should be still.</param>
public readonly record struct Around(float Slope, float Road, float Speed, float Effort, float Heart, float Wind);

/// <summary>One message to a device.</summary>
public readonly record struct Letter(Guid To, byte[] Data);

/// <summary>
/// A language that only one maker's devices speak, beside the common standards that <c>Device</c> knows itself. A new one is made for every connection, so it may remember what was said on it.
/// Everything is called on the bike's own thread, except <see cref="Greet"/>, which is over before the rest begins.
/// </summary>
public abstract class Tongue
{
    /// <summary>The characteristic that shows that a device speaks it.</summary>
    public abstract Guid Sign { get; }
    /// <summary>Its brake follows <see cref="Say"/>. Such a tongue is only spoken when the device knows neither the standard nor Wahoo's.</summary>
    public virtual bool Trainer => false;
    /// <summary>Says hello, starts listening, and tells what the device can do. Whatever it throws means that it is not spoken after all.</summary>
    public abstract Task<(Parts Can, Reach Reach)> Greet(ILink link);
    /// <summary>One message from the device. True when it was meant for this tongue; what it measured goes into <paramref name="said"/>, and what it doesn't mention stays NaN. May come cut short or full of rubbish.</summary>
    public virtual bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press) => false;
    /// <summary>What a trainer is told, already limited by the <c>Guard</c>. At most twice a second and only when it changed.</summary>
    public virtual Letter? Say(in Order order, in Reach reach) => null;
    /// <summary>There is more to say about the order it was given last, so <see cref="Say"/> is asked again though nothing changed: for a trainer that must not be hurried.</summary>
    public virtual bool Unsaid => false;
    /// <summary>Asked twice a second while connected: what the device should be told now, or null. Also the place for signs of life that a device wants. A lost letter is not repeated, so say again now and then what must hold.</summary>
    public virtual Letter? Follow(in Around around, double now) => null;
    /// <summary>The last letter before the connection closes: the brake flat, the fan off.</summary>
    public virtual Letter? Leave(in Reach reach) => null;
    /// <summary>More for the line on the pairing screen, in the rider's words, or null.</summary>
    public virtual string? Words => null;
}

/// <summary>All languages, in the order in which they are tried, and the services a scan has to look for because of them.</summary>
public static class AllTongues
{
    public static readonly (Guid Service, Func<Tongue> Make)[] List =
    [
        // trainers and bikes
        (KickrGear.Service, () => new KickrGear()), (KickrGear.Service, () => new KickrButtons()), (Echelon.Service, () => new Echelon()), (Keiser.Service, () => new Keiser()),
        (Tacx.Service, () => new Tacx()), (EliteBrake.Service, () => new EliteBrake()), (CycleOps.Service, () => new CycleOps()), (Kinetic.Service, () => new Kinetic()),
        // buttons
        (Ids.Clicker, () => new ZwiftHand()), (Di2.Service, () => new Di2()), (Bc2.Service, () => new Bc2()), (Square.Service, () => new Square()), (ThinkRider.Service, () => new ThinkRider()), (OnelapKey.Service, () => new OnelapKey()),
        // fans, steering, climb units
        (Headwind.Service, () => new Headwind()), (EliteBrake.Service, () => new Aria()), (EliteBrake.Service, () => new Sterzo()), (EliteBrake.Service, () => new Rizer()),
    ];
    /// <summary>For devices that are found by another service than the one they talk on.</summary>
    public static readonly Guid[] Called = [Echelon.Called];
    /// <summary>What the names of devices begin with that don't say in a scan which services they have, or only when they feel like it, and what each is.</summary>
    static readonly (string Name, string What)[] Names =
    [
        ("HEADWIND", "a fan"), ("ARIA", "a fan"), ("STERZO", "steers"), ("RIZER", "tilts the bike and steers"),
        ("CYCPLUS BC2", "buttons"), ("SQUARE", "buttons"), ("THINK VS", "buttons"), ("THINKRIDER VS", "buttons"), ("Onelap Key", "buttons"), ("EWWU", "gear levers"), ("RDR", "gear levers"),
    ];
    /// <summary>Services that are no sign of anything in a scan: a ready-made serial line in all sorts of gadgets, and one that loudspeakers have too. Those devices are found by name.</summary>
    public static readonly Guid[] Common = [Bc2.Service, ThinkRider.Service];
    /// <summary>What a device of this name is, in the rider's words, or null when the name says nothing to us.</summary>
    public static string? Kind(string? name) => name == null ? null : Names.FirstOrDefault(n => name.StartsWith(n.Name, StringComparison.OrdinalIgnoreCase)).What;
    /// <summary>A trainer by its maker's own service. Elite's fans and steering plates have the same one as its trainers, but don't measure power.</summary>
    public static bool Brakes(Found f) => f.Services.Any(s => s == Tacx.Service || s == CycleOps.Service || s == Kinetic.Service) || f.Services.Contains(EliteBrake.Service) && f.Services.Contains(Ids.CyclingPower);
    /// <summary>Makes a set for one connection.</summary>
    public static IEnumerable<Tongue> For(ILink link) => List.Select(t => t.Make()).Where(t => link.Has(t.Sign));
}
