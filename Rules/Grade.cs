namespace Rider.Rules;

public enum Difficulty : byte { Easy, Medium, Hard, Elite }

/// <summary>
/// How hard the whole game is, chosen by the rider and changed whenever they like. It moves what the legs are asked for, and pays for it: nobody is kept from
/// anything, the easier way only takes longer. Elite is the game all other numbers were made for, and somebody healthy can ride it every evening, for everything is
/// a share of what they themselves can hold for an hour.
/// </summary>
/// <param name="Asks">What is asked for, as a share of Elite.</param>
/// <param name="More">Experience and coins more than on Easy.</param>
/// <param name="Finds">Times as many rare things as on Easy.</param>
/// <param name="Superior">How often a foe turns out to be its own, much tougher boss, with much better drops.</param>
/// <param name="Slower">Seconds between big blows, against Elite.</param>
/// <param name="Softer">What a big blow that lands does, against Elite.</param>
public sealed record Grade(Difficulty Is, string Says, float Asks, float More, float Finds, float Superior, float Slower, float Softer)
{
    public static readonly Grade[] All =
    [
        new(Difficulty.Easy, "Getting over a cold, or chatting along.", 0.76f, 0, 1, 0, 1.3f, 0.7f),
        new(Difficulty.Medium, "A relaxed evening. You could still tell a story.", 0.84f, 0.15f, 1.25f, 0, 1.2f, 0.8f),
        new(Difficulty.Hard, "You'll sweat. Superior foes turn up now and then.", 0.92f, 0.30f, 1.6f, 1 / 30f, 1.1f, 0.9f),
        new(Difficulty.Elite, "For anybody healthy. A proper workout, never a race to the hospital.", 1, 0.45f, 2, 1 / 15f, 1, 1),
    ];
    public static Grade Of(Difficulty d) => All[Math.Clamp((int)d, 0, All.Length - 1)];
    public static readonly Grade Elite = All[^1];
    public string Name => Is.ToString();
    /// <summary>What everything teaches and pays, against Elite.</summary>
    public float Pays => (1 + More) / (1 + Elite.More);
    /// <summary>What multiplies the chance of rare things. The tables say what Elite gets.</summary>
    public float Luck => Finds / Elite.Finds;
    /// <summary>Bosses may leave what the next tier is made of.</summary>
    public bool Better => Superior > 0;
}
