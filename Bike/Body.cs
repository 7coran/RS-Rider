namespace Rider.Bike;

/// <summary>What a body in front of a camera does, or anything else that moves without a bike.</summary>
public readonly record struct BodyNow
{
    /// <summary>Exactly one person is seen well enough. When not, the game waits.</summary>
    public bool Seen { get; init; }
    /// <summary>As a share of what this person can hold for an hour, not smoothed: standing 0, an easy jog about 0.65, a sprint 1.5 and more.</summary>
    public float Effort { get; init; }
    /// <summary>Strides a minute, two steps each: 160 steps are 80.</summary>
    public float Cadence { get; init; }
    /// <summary>They walk rather than jog. Effort is then measured against their own easy walk.</summary>
    public bool Walks { get; init; }
    /// <summary>-1 left to 1 right, by leaning or stepping aside.</summary>
    public float Steer { get; init; }
    /// <summary>How high the knees come up, 0 to 1.</summary>
    public float Knees { get; init; }
    /// <summary>Seconds between a movement and this number, measured.</summary>
    public float Delay { get; init; }
}

/// <summary>
/// Moves the rider in place of the bike: set it as <see cref="BikeLink.Body"/>. It does its looking on a thread of its own; <see cref="Step"/> only hands over the newest numbers, at once.
/// Gestures go through <see cref="BikeLink.Press"/>. A trainer that is still connected stays light meanwhile, and a heart strap goes on counting.
/// </summary>
public interface IBody
{
    BodyNow Step(float dt);
}
