using Rider.Bike;
using Rider.Bike.Pack;

namespace Rider.Bike.Tests;

/// <summary>The shelter behind others against what was measured in wind tunnels and worked out by the big flow simulations.</summary>
public static class AirTests
{
    static float[] Line(int riders, float gap) { var all = Enumerable.Range(0, riders).Select(i => new Wheel(1000 - i * (Air.Bike + gap), 0)).ToArray(); return [.. all.Select((_, i) => Air.Share(all, i))]; }
    static void In(float got, float low, float high, string what) => Check.That(got >= low && got <= high, $"{what}: {got:P1}, measured {low:P0} to {high:P0}");

    public static void Behind_one_two_and_more()
    {
        foreach (float gap in new[] { .05f, .15f, .5f, 1, 5 }) for (int n = 2; n <= 9; n++)
        {
            var s = Line(n, gap); In(s[0], .965f, 1, $"first of {n} at {gap} m"); In(s[1], .59f, .71f, $"second of {n} at {gap} m"); if (n > 2) In(s[2], .48f, .64f, $"third of {n} at {gap} m");
            for (int i = 2; i < n - 1; i++) Check.That(s[i] <= s[i - 1] + .01f, "every place further back is calmer");
        }
        Check.Near(Line(9, .15f).Average(), .51, .03, "nine at 15 cm"); Check.Near(Line(9, .5f).Average(), .53, .03, "nine at half a metre"); Check.Near(Line(9, 1).Average(), .56, .03, "nine at a metre"); Check.Near(Line(9, 5).Average(), .66, .03, "nine at five metres");
        Check.Near(Line(9, .5f)[6], .45, .03, "deep in a line, half a metre"); Check.Near(Line(9, 1)[6], .48, .03, "deep in a line, a metre"); Check.Near(Line(9, 5)[6], .60, .03, "deep in a line, five metres");
    }
    /// <summary>Rows of 1, 2, 3 and so on to 10, then 9 and 10 in turn: 121 riders, each in the gap between the two ahead.</summary>
    public static Wheel[] Peloton(float rows, float aside)
    {
        int[] wide = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 9, 10, 9, 10, 9, 10, 9]; return [.. wide.SelectMany((n, r) => Enumerable.Range(0, n).Select(k => new Wheel(1000 - r * rows, (k - (n - 1) / 2f) * aside)))];
    }
    public static void A_bunch_of_121()
    {
        foreach (var (rows, name) in new[] { (1.45f, "dense"), (1.75f, "loose") })
        {
            var all = Peloton(rows, .8f); var s = all.Select((_, i) => Air.Share(all, i)).ToArray(); In(s[0], .83f, .97f, name + ", its leader");
            In(s[1], .57f, .75f, name + ", front edge, second row"); In(s[4], .25f, .45f, name + ", middle of the third row"); int calm = s.Count(x => x is >= .045f and <= .105f); Check.That(calm is > 40 and < 80, $"{name}: {calm} riders have 5 to 10% of the wind, measured 48 to 57");
            for (int r = 3, i = 6; r < 10; i += ++r) In(s[i], .45f, .72f, $"{name}, front edge, row {r + 1}");
        }
    }
    public static void Beside_far_and_side_wind()
    {
        Wheel[] two = [new(100, 0), new(98.1, 0)]; float right = Air.Share(two, 1), aside = Air.Share([two[0], new(98.1, .4f)], 1); Check.That(aside > right + .1f, "forty centimetres to the side is clearly windier");
        In(Air.Share([two[0], new(98.1, 1.5f)], 1), .78f, 1, "a metre and a half to the side"); In(Air.Share([new(100, 0), new(78, 0)], 1), .85f, .97f, "twenty metres behind"); Check.That(Air.Share([new(100, 0), new(40, 0)], 1) == 1, "nobody near");
        // wind from the left: the best place is no longer straight behind but to the right of the wheel
        float drift = 4f / 10; float best = 0, least = 1; for (float x = -2; x <= 2; x += .05f) { float s = Air.Share([two[0], new(98.1, x)], 1, drift); if (s < least) (best, least) = (x, s); }
        In(best, .5f, 1, "metres to the lee side"); Check.That(Air.Share(two, 1, drift) > least + .15f, "straight behind is worse in a side wind");
    }
    public static void Alone_nothing_changed()
    {
        foreach (float slope in new[] { -.05f, 0, .02f, .08f }) foreach (float watts in new[] { 0f, 120, 260, 700 })
        {
            float a = 6, b = 6; var road = BikeAsk.Road(slope); var build = new Build(84); for (int i = 0; i < 600; i++) { a = RideModel.Step(a, .1f, watts, 84, road); b = Physics.Step(b, .1f, watts, build, new(slope), 1); }
            Check.Near(b, a, 2e-3, $"{watts} W on {slope:P0}");
        }
        Check.That(Physics.Now.Version == Physics.History.Length && Physics.History.Select((h, i) => h.Version == i + 1).All(x => x), "every version has its line");
    }
    /// <summary>The road power of Martin et al. 1998, worked out by hand for one rider: 200 W, 84 kg, no wind.</summary>
    public static void Speed_is_what_a_calculator_says()
    {
        float v = Physics.Settled(200, new(84), new(0), 1); Check.Near(200 * .97, (84 * 9.80665 * .0045 + .6 * .34 * v * v) * v, .2, "force times speed is power"); Check.Near(v * 3.6, 33.6, .5, "200 W on the flat"); 
        Check.Near(Physics.Settled(200, new(84), new(.08f), 1) * 3.6, 9.9, .3, "200 W up 8%");
    }
}
