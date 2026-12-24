namespace Rider.Body.Gait;

/// <summary>What a player on foot can set about how the camera takes them. Everything is as built until they touch it.</summary>
public sealed record Feel
{
    /// <summary>How easily something counts as a step: 0 strict, for whoever sways or dances and doesn't mean it; 1 as built; 2 generous, for small shuffles and a poor view.</summary>
    public int Steps { get; init; } = 1;
    /// <summary>How much the movement is worth: more than 1 for whoever has to work too hard, less for whoever gets it too easily.</summary>
    public float Worth { get; init; } = 1;
    /// <summary>How far above the own easy pace quick feet and high knees begin: 0 near, 1 as built, 2 far.</summary>
    public int Quick { get; init; } = 1;
    public int High { get; init; } = 1;
    /// <summary>What steers: 0 stepping aside and leaning over, 1 stepping aside alone, 2 leaning alone, 3 neither.</summary>
    public int Steers { get; init; }
    /// <summary>How far the body may drift before it steers: 0 a little, 1 as built, 2 far.</summary>
    public int Middle { get; init; } = 1;
    /// <summary>Walking and jogging change over by simply doing the other.</summary>
    public bool Follows { get; init; } = true;
    /// <summary>A lifted arm steers to its side: 0 never, 1 gently, 2 as built, 3 strongly.</summary>
    public int Arms { get; init; } = 2;
    /// <summary>A raised hand is yes, two are back.</summary>
    public bool Hands { get; init; } = true;

    /// <summary>Whatever a file says, as something that works.</summary>
    public Feel Clean() => this with { Steps = Math.Clamp(Steps, 0, 2), Worth = float.IsFinite(Worth) ? Math.Clamp(Worth, .5f, 1.5f) : 1, Quick = Math.Clamp(Quick, 0, 2), High = Math.Clamp(High, 0, 2), Steers = Math.Clamp(Steers, 0, 3), Middle = Math.Clamp(Middle, 0, 2), Arms = Math.Clamp(Arms, 0, 3) };
}
