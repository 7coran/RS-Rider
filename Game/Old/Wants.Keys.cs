namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>By keyboard a bicycle is ridden instead of walking and running.</summary>
    public bool KeysRide { get; set; }
    /// <summary>W, A, S and D walk wherever there is room; otherwise they follow the roads.</summary>
    public bool KeysFree { get; set; } = true;
    /// <summary>Nobody shows the way.</summary>
    public bool Unguided { get; set; }
    /// <summary>The first ride by keyboard has asked how to get about.</summary>
    public bool KeysAsked { get; set; }
}
