namespace Rider.Rules;

/// <summary>Saved by number: only ever add at the end.</summary>
public enum Skill : byte { Strength, Ranged, Magic, Defence, Hitpoints, Prayer, Slayer, Agility, Thieving, Mining, Smithing, Woodcutting, Crafting, Cooking, Runecraft, Attack, Fishing, Firemaking, Fletching, Herblore, Farming, Hunter, Construction }

/// <summary>Levels 1 to 99. Everything here is thought of as minutes of riding, not as points: see <see cref="Minutes"/>.</summary>
public static class Levels
{
    public const int Most = 99, Count = (int)Skill.Construction + 1;

    /// <summary>Minutes of ordinary riding from this level to the next: not quite three at the start, a quarter of an hour at 60, fifty at the end. The late ones are what keeps the last boss a hundred hours away.</summary>
    public static double Minutes(double level) => 2.7 * Math.Pow(1.0300, level);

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
    /// <summary>Asked for many times a tick: a table by the first bits of the number says about where, and a step or two the rest.</summary>
    public static int Of(double points)
    {
        int at = Bits(points); if (at < 0) return 1;
        int l = s_from[Math.Min(at, s_from.Length - 1)];
        while (l < Most && points >= s_total[l + 1]) l++;
        return l;
    }
    static int Bits(double points) => points < 1 ? -1 : (int)(BitConverter.DoubleToInt64Bits(points) >> 49) - (1023 << 3);
    static readonly byte[] s_from = From();
    static byte[] From()
    {
        var f = new byte[Bits(s_total[Most]) + 1]; int l = 1;
        for (int at = 0; at < f.Length; at++) { double low = BitConverter.Int64BitsToDouble((long)(at + (1023 << 3)) << 49); while (l < Most && low >= s_total[l + 1]) l++; f[at] = (byte)l; }
        return f;
    }
    /// <summary>How far to the next level, 0 to 1.</summary>
    public static float Part(double points)
    {
        int l = Of(points);
        return l >= Most ? 1 : (float)((points - Total(l)) / (Total(l + 1) - Total(l)));
    }
}
