using Rider.Bike.Pack;

namespace Rider.Game;

/// <summary>What the push bar says on the automatic ride. The numbers are <see cref="Race.Stays"/>'s; the words are here, short enough to read while pedalling.</summary>
public sealed partial class Race
{
    /// <summary>Metres to whoever is last in the group, 0 while the rider is among them.</summary>
    public float Dropped => Pack!.Tail < double.MaxValue && Pack.Tail - You.Metres > 4 ? (float)(Pack.Tail - You.Metres) : 0;
    /// <summary>The rider's place on the road, 1 is the first.</summary>
    public int PlaceNow => 1 + Pack!.All.Count(m => m != You && m.Done == null && m.Metres > You.Metres);
    public static string Spared(float saved) => saved < .05f ? "Full wind" : $"{saved * 100:0}% less wind";

    /// <param name="now">The legs, judged as the bar judges them, or its arrow and its words would disagree.</param>
    public Need Told(in Bike.BikeNow now)
    {
        var need = Stays(); var me = You; int push = need.Push(now); float back = Dropped; bool front = me.Seat == Seat.Front, race = Pack!.Level == Level.Race, low = push < 0, high = push > 0;
        var (call, says) = _waiting ? ("They wait for you", "Pedal to go on")
            : back > 0 ? (race ? "They ride away" : "Back to the group", low ? race ? "Push to catch them" : "Push, they wait" : "Keep going")
            : (me.Wants && !front ? "Moving up" : me.Seat switch { Seat.Front => "At the front", Seat.Tail => "At the back", Seat.Alone => "On your own", _ => "In the group" },
               low ? "A bit more" : !high ? "Just right" : me.Wants && !front ? "Ease off to stay here" : "You can ease off");
        return need with { Call = call, Says = says, For = _waiting ? "" : back > 0 ? $"{back:0} m to the group" : Spared(1 - me.Share) };
    }
}
