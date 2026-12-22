namespace Rider.Rules;

/// <summary>Saved by number: only ever add at the end.</summary>
public enum Skill : byte { Strength, Ranged, Magic, Defence, Hitpoints, Prayer, Slayer, Agility, Thieving, Mining, Smithing, Woodcutting, Crafting, Cooking, Runecraft }

/// <summary>Levels 1 to 99. Everything here is thought of as minutes of riding, not as points: see <see cref="Minutes"/>.</summary>
public static class Levels
{
    public const int Most = 99, Count = (int)Skill.Runecraft + 1;

    /// <summary>Points a minute of ordinary riding earns at something made for this level.</summary>
    public static double Rate(int level) => 40 * Math.Pow(1.04, level);

    /// <summary>Minutes of ordinary riding from this level to the next: two at the start, a quarter of an hour at 60, an hour at the end.</summary>
    public static double Minutes(int level) => 1.9 * Math.Pow(1.035, level);

    static readonly long[] s_total = Make();
    static long[] Make()
    {
        var t = new long[Most + 1];
        for (int l = 1; l < Most; l++) t[l + 1] = t[l] + (long)Math.Round(Minutes(l) * Rate(l));
        return t;
    }

    /// <summary>All points needed to stand at this level.</summary>
    public static long Total(int level) => s_total[Math.Clamp(level, 1, Most)];
    public static int Of(double points)
    {
        int l = Array.BinarySearch(s_total, 1, Most, (long)points);
        return l >= 0 ? l : ~l - 1;
    }
    /// <summary>How far to the next level, 0 to 1.</summary>
    public static float Part(double points)
    {
        int l = Of(points);
        return l >= Most ? 1 : (float)((points - Total(l)) / (Total(l + 1) - Total(l)));
    }
}
