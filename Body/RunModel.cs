namespace Rider.Body;

/// <summary>
/// Speed on foot from effort. The same input always gives the same speed: no clock and no chance, so rules may replay it. It asks for effort alone, so a heavier or slower player gets just as far.
/// </summary>
public static class RunModel
{
    /// <summary>Metres a second on the flat at an effort of 1, before <see cref="Reach"/>.</summary>
    public const float HourPace = 3.6f;
    /// <summary>
    /// The world is laid out for bikes. On foot each metre counts this many times over, so that an hour of jogging leads as far as an hour of riding at the same effort.
    /// For showing: speed divided by this is the pace of a real run.
    /// </summary>
    public const float Reach = 2.6f;
    /// <summary>A walk gets this much of the way of a jog that is as hard for its runner: about 5.5 kilometres an hour beside 8.5.</summary>
    public const float Walk = .65f;
    public const float Fastest = 14;

    /// <param name="slope">Rise over run: 0.05 is five percent up.</param>
    /// <returns>Metres a second in the game's world after <paramref name="dt"/> seconds.</returns>
    public static float Step(float speed, float dt, float effort, float slope, bool walks = false)
    {
        speed = float.IsFinite(speed) ? Math.Clamp(speed, 0, Fastest) : 0;
        if (!(dt > 0)) return speed;
        dt = Math.Min(dt, 1); effort = float.IsFinite(effort) ? Math.Clamp(effort, 0, 2.5f) : 0;
        var want = effort < .05f ? 0 : Math.Min(Fastest, effort * HourPace * Reach * (walks ? Walk : 1) * Cost(0) / Cost(slope));
        // a runner gets going within two seconds and stands within one
        speed += (want - speed) * (1 - MathF.Exp(-dt / (want > speed ? .8f : .45f)));
        return want == 0 && speed < .15f ? 0 : speed;
    }

    /// <summary>What a metre costs a runner on a slope (Minetti and others 2002), in joules a kilogram. Held level beyond a hill of thirty percent, and downhill where braking begins.</summary>
    public static float Cost(float slope)
    {
        var i = float.IsFinite(slope) ? Math.Clamp(slope, -.12f, .30f) : 0;
        return ((((155.4f * i - 30.4f) * i - 43.3f) * i + 46.3f) * i + 19.5f) * i + 3.6f;
    }
}
