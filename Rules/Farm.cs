namespace Rider.Rules;

/// <summary>What grows in one patch. It grows by riding, minutes and metres alike, and waits as long as it has to.</summary>
/// <param name="Grown">Minutes of growth so far.</param>
/// <param name="Left">Picks still in it.</param>
public readonly record struct Plot(int Tier, double Grown, int Left = Farm.Picks);
public enum Growth : byte { Empty, Growing, Ready }
/// <param name="Part">0 to 1.</param>
public readonly record struct Patch(Growth State, int Tier = 0, float Part = 0);

public static class Farm
{
    public const int Picks = 9;
    /// <summary>Every third pick is a herb.</summary>
    public const int HerbEvery = 3;
    /// <summary>Minutes of ordinary riding from seed to harvest.</summary>
    public static double Needs(int tier) => 95 + 8 * tier;
    /// <summary>Half for the time, half for the way: 450 metres count as much as a minute.</summary>
    public static double Grows(double seconds, double metres) => seconds / 120 + metres / 900;
    /// <summary>Minutes of lessons for a patch picked clean, on top of the picking.</summary>
    public const double Teaches = 2;
    /// <summary>A bed of one's own garden, 1 to 3.</summary>
    public static string Bed(int number) => "home_" + number;
}
