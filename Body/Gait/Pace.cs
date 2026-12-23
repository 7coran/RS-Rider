namespace Rider.Body.Gait;

/// <summary>
/// Whether somebody walks or jogs, by their steps and their bounce: with one foot always on the floor the body hardly rises. Recorded people: of the time that they walk 7 to 17 % looks like a jog for a moment,
/// of the time that they jog 5 to 12 % like a walk. So it has to last, and what lies between the two changes nothing.
/// </summary>
public sealed class Pace
{
    /// <summary>Seconds that the other way of going has to last.</summary>
    public const float Lasts = 4;
    float other;
    /// <summary>About 1 on the border: below it a walk, above it a jog.</summary>
    public static float Like(float rate, float bounce) => .6f * rate / 138 + .4f * Math.Min(bounce, .14f) / .055f;
    /// <returns>True when the player has clearly changed to the other one.</returns>
    public bool See(float dt, bool walks, float rate, float bounce)
    {
        var like = rate > 0 ? Like(rate, bounce) : 1; var changed = rate > 0 && (walks ? like > 1.1f && rate > 122 : like < .88f && rate < 130);
        // a moment's doubt takes some of it back, not all
        other = changed ? other + dt : Math.Max(0, other - dt * 2); if (other < Lasts) return false; other = 0; return true;
    }
    public void Forget() => other = 0;
}
