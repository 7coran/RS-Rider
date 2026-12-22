namespace Rider.Bike.Training;

/// <summary>Workouts and plans of our own. All start easy and end easy.</summary>
public static class Library
{
    static Block Hold(float e, float min, float rpm = 0, string say = "") => new(e, e, min * 60, rpm, false, say);
    static Block Slide(float a, float b, float min, string say = "") => new(a, b, min * 60, 0, false, say);
    static IEnumerable<Block> Times(int n, params Block[] b) => Enumerable.Range(0, n).SelectMany(_ => b);
    static Workout W(string name, Aim aim, string about, float warm, float cool, params IEnumerable<Block>[] middle) =>
        new(name, about, aim, [Slide(.4f, .7f, warm, "Warm up, breathe easy."), .. middle.SelectMany(b => b), Slide(.6f, .4f, cool, "Easy now, that was it.")]);
    static IEnumerable<Block> One(params Block[] b) => b;

    public static readonly Workout[] All =
    [
        W("Soft legs", Aim.Easy, "Twenty minutes to loosen up after a hard day.", 4, 3, One(Hold(.5f, 13, 90))),
        W("Tea break", Aim.Easy, "Half an hour so easy that you could hold a cup.", 5, 5, One(Hold(.55f, 20))),
        W("Quick feet", Aim.Easy, "Light, but fast: one minute of high cadence at a time.", 6, 5, Times(8, Hold(.6f, 1, 105), Hold(.5f, 1, 85))),
        W("Long lane", Aim.Endurance, "Forty-five steady minutes.", 6, 4, One(Hold(.65f, 35))),
        W("Rolling fields", Aim.Endurance, "An hour of small waves.", 7, 5, Times(8, Hold(.62f, 4), Hold(.75f, 2))),
        W("Sunday road", Aim.Endurance, "Ninety minutes for a day with time.", 10, 5, Times(5, Hold(.65f, 12), Hold(.72f, 3, 95))),
        W("Low gear mill", Aim.Tempo, "Strength: heavy pedals, slow legs.", 8, 5, Times(5, Hold(.82f, 3, 60, "Stay seated, turn slowly."), Hold(.55f, 2, 90))),
        W("Steady cart", Aim.Tempo, "Two long pulls, never out of breath.", 8, 5, One(Hold(.82f, 12), Hold(.55f, 4), Hold(.85f, 12))),
        W("Market run", Aim.Tempo, "Tempo with a kick at the end of each stretch.", 8, 5, Times(4, Hold(.83f, 5), Hold(1.05f, .5f), Hold(.55f, 2.5f))),
        W("Just below", Aim.Threshold, "Three times ten minutes a little under your one-hour power.", 10, 5, Times(3, Hold(.92f, 10), Hold(.5f, 4))),
        W("Over and under", Aim.Threshold, "Above the line and back below it, without rest.", 10, 5, Times(3, Hold(.93f, 2), Hold(1.06f, 1), Hold(.93f, 2), Hold(1.06f, 1), Hold(.93f, 2), Hold(.5f, 4))),
        W("Four fours", Aim.Hard, "Four minutes hard, three easy, four times.", 12, 6, Times(4, Hold(1.08f, 4), Hold(.5f, 3))),
        W("Short breath", Aim.Hard, "Thirty seconds on, thirty off. Two rounds.", 12, 6, Times(10, Hold(1.18f, .5f), Hold(.5f, .5f)), One(Hold(.5f, 5)), Times(10, Hold(1.18f, .5f), Hold(.5f, .5f))),
        W("Hill hunger", Aim.Hard, "Five climbs of two minutes.", 12, 6, Times(5, Slide(1.0f, 1.18f, 2, "It gets steeper."), Hold(.5f, 3))),
        W("Ten matches", Aim.Sprint, "Ten sprints of ten seconds, as hard as you like, with plenty of rest.", 12, 6, Times(10, new Block(0, 0, 10, 0, true, "Go!"), new Block(.5f, .5f, 170))),
        W("Late for supper", Aim.Sprint, "Sprints on tired legs.", 10, 6, Times(4, Hold(.85f, 5), new Block(0, 0, 15, 0, true, "Go!"), Hold(.5f, 3))),
    ];

    /// <param name="Weeks">For each week, the workouts by name; a day without one is for free riding or for rest.</param>
    public sealed record Plan(string Name, string About, string[][] Weeks);
    public static readonly Plan[] Plans =
    [
        new("First month", "For somebody who has not ridden for a while: two to three short rides a week.", [["Soft legs", "Tea break"], ["Tea break", "Quick feet"], ["Quick feet", "Long lane", "Tea break"], ["Soft legs", "Long lane"]]),
        new("Stronger hour", "Six weeks to a higher one-hour power, three to four rides a week.",
            [["Steady cart", "Long lane", "Just below"], ["Low gear mill", "Rolling fields", "Just below"], ["Over and under", "Long lane", "Steady cart", "Sunday road"], ["Tea break", "Quick feet", "Long lane"], ["Over and under", "Four fours", "Rolling fields"], ["Just below", "Tea break", "Soft legs"]]),
        new("Short and sharp", "Four weeks for people with forty minutes: hard, then really easy.", [["Four fours", "Tea break", "Market run"], ["Short breath", "Tea break", "Ten matches"], ["Hill hunger", "Quick feet", "Four fours"], ["Soft legs", "Ten matches"]]),
        new("Long way round", "Five weeks to a relaxed ninety minutes.", [["Long lane", "Tea break"], ["Long lane", "Quick feet", "Rolling fields"], ["Rolling fields", "Steady cart"], ["Tea break", "Long lane"], ["Quick feet", "Sunday road"]]),
    ];
    public static Workout Get(string name) => All.First(w => w.Name == name);

    /// <summary>One idea for today, from how tired the last weeks left the rider and how much time there is.</summary>
    public static Workout Today(in Form form, float minutes, bool hardYesterday)
    {
        var aim = form.Freshness < -20 || hardYesterday ? Aim.Easy : form.Freshness < -8 ? Aim.Endurance : form.Freshness > 8 ? Aim.Hard : Aim.Tempo;
        return All.Where(w => w.Seconds <= Math.Max(minutes, 20) * 60).OrderBy(w => Math.Abs(w.Aim - aim)).ThenByDescending(w => w.Seconds).First();
    }
}

/// <summary>Finds one-hour power in about fifteen minutes: every minute a little harder until the legs say no. Stops by itself; stopping is how it ends, not a failure.</summary>
public sealed class RampTest(float kilograms)
{
    const float Warm = 300;
    readonly float start = kilograms * .9f, more = kilograms < 60 ? 15 : 20;
    readonly float[] minute = new float[60]; float at, carry, sum, best, weak; int n; double all;
    public bool Done { get; private set; }
    public float Watts => at < Warm ? start * .8f : start + more * MathF.Floor((at - Warm) / 60);
    public float Seconds => at;
    /// <summary>One-hour power, 0 when it ended too early to tell.</summary>
    public float Found => Done && at > Warm + 180 ? best * .75f : 0;

    public void Step(float dt, in BikeNow b)
    {
        if (Done || !(dt > 0)) return;
        if (at == 0 && !b.Pedalling) return;
        at += dt; sum += b.Watts * dt; carry += dt;
        if (carry >= 1) { var w = sum / carry; all += w - minute[n % 60]; minute[n % 60] = w; n++; if (n >= 60) best = Math.Max(best, (float)(all / 60)); carry = sum = 0; }
        weak = at > Warm && (!b.Pedalling || b.Cadence is > 0 and < 50 || b.Easing is not Easing.None || b.Watts < Watts * .75f) ? weak + dt : 0;
        if (weak > 8 || at > Warm + 40 * 60) Done = true;
    }
    public BikeAsk Ask(in BikeNow b) => Done ? BikeAsk.Road(0) : new() { FixedEffort = Watts / Math.Max(b.Ftp, 1), Test = true };
}

/// <summary>The long way: twenty minutes as hard as can be held evenly. The rider sets the pace; 95% of the mean is the one-hour power.</summary>
public sealed class TwentyTest
{
    float at; double work; public const float Warm = 600, Long = 1200;
    public bool Done => at >= Warm + Long;
    public float Left => Warm + Long - at;
    public float Found => Done ? (float)(work / Long * .95) : 0;
    public void Step(float dt, in BikeNow b) { if (Done || at == 0 && !b.Pedalling) return; if (at >= Warm) work += b.Watts * Math.Min(dt, Warm + Long - at); at += dt; }
    public BikeAsk Ask() => at < Warm ? BikeAsk.Fixed(.55f) : BikeAsk.Road(.01f);
}
