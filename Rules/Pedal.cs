namespace Rider.Rules;

/// <summary>What the rider does in one tick. Effort is power divided by what this rider can hold for an hour, so 1 is equally hard for everybody.</summary>
/// <param name="Cadence">Turns of the pedals a minute; on foot strides a minute, which is two steps each and so about the same number.</param>
/// <param name="Steer">-1 left to 1 right.</param>
/// <param name="OnFoot">Jogging in front of a camera rather than on the bike.</param>
/// <param name="Walks">On foot, walking: an easy walk is the effort of an easy jog, only the way is shorter.</param>
/// <param name="Knees">How high the knees come up on foot, 0 to 1: a jog is about 0.25, thighs level with the ground 1.</param>
public readonly record struct Pedal(float Effort, float Cadence, float Steer = 0, bool Eat = false, bool Special = false, bool Ok = false, bool OnFoot = false, float Knees = 0, bool Walks = false)
{
    /// <summary>How far beside a band still counts. A bike measures, a camera reckons; and walking has only half of jogging's room between easy and hard, so the same wavering of the legs moves the number further.</summary>
    public float Rough => !OnFoot ? 0 : Walks ? Ride.Rough * 2 : Ride.Rough;
}

/// <summary>How hard riders are asked to work. The one place for these numbers.</summary>
public static class Ride
{
    public const int Ticks = 20;
    public const float Dt = 1f / Ticks;

    /// <summary>Below this somebody is easing: legs turn or hang, but nothing is pushed.</summary>
    public const float Eased = 0.40f;
    /// <summary>Nothing in the game ever asks for more than this for longer than <see cref="PushMost"/> seconds.</summary>
    public const float Push = 1.15f, PushMost = 40f;
    /// <summary>Hard minutes (effort of 0.95 and more) in one ride that count in full. After that harder pays no more than steady.</summary>
    public const float HardMinutes = 25f;

    /// <summary>What feet do instead of heavy or quick pedals: knees at least this high, or at least so many strides a minute.</summary>
    public const float HighKnees = 0.55f, QuickStrides = 85f;
    /// <summary>A camera guesses effort more roughly than a trainer measures it, so every band is this much wider on foot at both ends.</summary>
    public const float Rough = 0.04f;

    /// <summary>
    /// What an effort is worth. Rises less and less: a talk-while-you-ride 0.6 is worth 0.73 of an hour's best, 1.2 is worth 1.11.
    /// So a tired evening still gets on, and nobody has to bury themselves to keep up.
    /// </summary>
    public static float Worth(float effort) => effort <= 0.05f ? 0 : 1.55f * (1 - MathF.Exp(-1.05f * MathF.Min(effort, 2)));
}

/// <summary>What one ride adds up to: keeps hard riding honest and says when to stop.</summary>
public sealed class Session
{
    public double Seconds, Hard, Work, Moving;
    public void Step(in Pedal p)
    {
        Seconds += Ride.Dt;
        if (p.Effort > 0.05f) Moving += Ride.Dt;
        if (p.Effort >= 0.95f) Hard += Ride.Dt;
        Work += p.Effort * Ride.Dt;
    }
    /// <summary>The hard minutes that count in full are used up.</summary>
    public bool Tired => Hard > Ride.HardMinutes * 60;
    public float Worth(float effort) => Ride.Worth(Tired ? MathF.Min(effort, 0.9f) : effort);
    /// <summary>Time to say that enough is enough; the game says it once and then stays quiet.</summary>
    public bool Enough => Tired || Moving > 100 * 60;
}
