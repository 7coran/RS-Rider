namespace Rider.Rules;

/// <summary>Saved by number: only ever add at the end.</summary>
public enum Skill : byte { Strength, Ranged, Magic, Defence, Hitpoints, Prayer, Slayer, Agility, Thieving, Mining, Smithing, Woodcutting, Crafting, Cooking, Runecraft, Attack, Fishing, Firemaking, Fletching, Herblore, Farming, Hunter, Construction }

/// <summary>Levels 1 to 99. Everything here is thought of as minutes of riding, not as points: see <see cref="Minutes"/>.</summary>
public static class Levels
{
    public const int Most = 99, Count = (int)Skill.Construction + 1;

    /// <summary>Minutes of ordinary riding from this level to the next: two and a half at the start, a quarter of an hour at 60, three quarters of one at the end.</summary>
    public static double Minutes(double level) => 2.5 * Math.Pow(1.030, level);

    /// <summary>Points from this level to the next, on RuneScape's own curve but without its rounding: twice as many every seven levels.</summary>
    static double Need(double level) => (level + 300 * Math.Pow(2, level / 7)) / 4;

    /// <summary>Points a minute of ordinary riding earns for somebody of this level at something made for it.</summary>
    public static double Rate(double level) => Need(level) / Minutes(level);

    /// <summary>
    /// Points a minute at something made for one level by somebody of another. The curve is steep, so a practised hand gets more out of old work (as a good
    /// miner does out of iron); without that the last levels before the next metal would take twice as long as they should.
    /// </summary>
    public static double Pays(double made, double own) => Rate(made + 0.4 * (own - made));

    static readonly long[] s_total = Make();
    static long[] Make()
    {
        var t = new long[Most + 1]; long sum = 0;
        for (int l = 1; l < Most; l++) { sum += (long)Math.Floor(l + 300 * Math.Pow(2, l / 7.0)); t[l + 1] = sum / 4; }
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
