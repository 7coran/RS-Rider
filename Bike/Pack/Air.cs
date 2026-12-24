namespace Rider.Bike.Pack;

/// <summary>Where a front wheel is: metres along the road and metres to the right of its middle.</summary>
public readonly record struct Wheel(double Metres, float Across);

/// <summary>
/// How much of the wind is left for somebody among others. Fitted to published measurements, which Tests/Bike holds it to:
/// Blocken et al. 2018, lines of two to nine riders (second 60 to 70% of the drag alone, third 50 to 63%, from the fifth on 45% at half a metre, 48% at one metre, 60% at five);
/// Blocken et al. 2018, a bunch of 121 (its leader 84 to 96%, the outer front edges 59 to 67%, deep inside 5 to 10%); Barry et al. 2015, four in a wind tunnel (55, 45, 43%).
/// </summary>
public static class Air
{
    /// <summary>Metres from the front of a bike to its back.</summary>
    public const float Bike = 1.7f;
    /// <summary>What is left in the best place there is.</summary>
    public const float Least = .05f;
    /// <summary>Behind one wheel; metres at which that has halved; what a rider in between leaves of the shelter of those further ahead.</summary>
    const float One = .49f, Half = 10, Between = .5f;
    /// <summary>What those ahead to both sides add, and the metres over which it fades; with riders on one side only the wind still comes in from the other, and there is never more than this.</summary>
    const float Many = .75f, Fades = 7, Edge = .28f;
    /// <summary>Nobody further ahead than this counts.</summary>
    public const float Reach = 45;

    /// <param name="all">Everybody, sorted from the first on the road to the last.</param><param name="me">Which of them.</param>
    /// <param name="drift">Metres that the shelter lies further to the right for every metre behind: wind from the left over the wind in the face.</param>
    /// <param name="across">To ask about another place across the road than one's own.</param>
    /// <returns>Share of the drag that they would have alone.</returns>
    public static float Share(ReadOnlySpan<Wheel> all, int me, float drift = 0, float? across = null)
    {
        double at = all[me].Metres; float x = across ?? all[me].Across, s = 0, open = 1, left = 0, right = 0, behind = 0; drift = Math.Clamp(drift, -2, 2);
        for (int i = me - 1; i >= 0; i--)
        {
            float far = (float)(all[i].Metres - at); if (far > Reach) break; if (far < .35f) continue;
            float gap = MathF.Max(0, far - Bike), off = all[i].Across + far * drift - x, wide = .42f + .03f * gap, straight = MathF.Exp(-off * off / (wide * wide)), full = Math.Clamp((far - .35f) / 1.2f, 0, 1);
            s += One / (1 + gap * gap / (Half * Half)) * straight * open * full; open *= 1 - (1 - Between) * straight * full;
            float beside = Beside(off) * MathF.Exp(-gap / Fades) * full; if (off < 0) left += beside; else right += beside;
        }
        // those behind push a little: they fill the hole that a rider leaves in the air
        for (int i = me + 1; i < all.Length; i++) { float far = (float)(at - all[i].Metres); if (far > Bike + 6) break; if (far < .35f) continue; float off = all[i].Across - x, gap = MathF.Max(0, far - Bike); behind += MathF.Exp(-gap / .9f - off * off / 1.5f); }
        s += Many * MathF.Min(left, right) + Edge * (1 - MathF.Exp(-MathF.Abs(left - right))); return (Least + (1 - Least) * MathF.Exp(-s)) * (1 - .028f * MathF.Min(behind, 4.5f));
    }
    /// <summary>Riders a little to the side shelter too, once there are several; those straight ahead are already counted.</summary>
    static float Beside(float off) { off = MathF.Abs(off); return off < .3f ? 0 : off < .8f ? (off - .3f) * 2 : MathF.Max(0, 1 - (off - .8f) / 2.2f); }
}
