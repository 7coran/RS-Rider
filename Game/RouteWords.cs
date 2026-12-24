using Rider.Rules;

namespace Rider.Game;

/// <summary>A route in words, for whoever chooses one.</summary>
static class RouteWords
{
    static string Km(float metres, bool foot) => foot ? $"{metres / Body.RunModel.Reach / 1000:0.0} km on foot" : $"{metres / 1000:0.0} km";
    static readonly string[] Medals = ["", "Bronze", "Silver", "Gold"];

    public static IEnumerable<string> Asks(Track t, bool foot)
    {
        var r = t.Route; if (r.Riders > 0) yield return $"A race against {r.Riders} others"; float steep = 0; for (float x = 0; x < t.Length; x += t.Length / 200) steep = MathF.Max(steep, t.Slope(x));
        string foes = string.Join(", ", t.Asks.Where(a => a.Part.What == Lies.Foe).Select(a => Foes.Of(a.Part.Name).Name).GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key));
        string asked = Tasks(t); float cart = r.Parts.Where(p => p.What == Lies.Cart).Select(p => p.Much[0]).DefaultIfEmpty().Max();
        if (r.Minutes > 0)
        {
            yield return $"{r.Minutes / 60:0.#} hours for your legs: {Km(t.Length, foot)}"; yield return $"{t.Climb:0} m up, steepest {steep * 100:0}%"; if (asked != "") yield return "Tasks, if you like: " + asked;
            var air = r.Chapters.Where(c => c.Weather.What != Luck.None).Select(c => c.Weather.What.ToString().ToLowerInvariant()).Distinct().ToArray(); yield return "From " + string.Join(" to ", r.Chapters.Select(c => c.Hour).Where((h, i) => i == 0 || h != r.Chapters[i - 1].Hour).Select(h => h.ToString().ToLowerInvariant())) + (air.Length > 0 ? ", with " + string.Join(" and ", air) : "");
            yield return r.Company && !foot ? "Others ride with you and keep the wind off" : "Leave it anywhere. It waits, also until another day"; yield break;
        }
        yield return Km(t.Length, foot) + (t.LapEnds.Length > 1 ? $" in {t.LapEnds.Length} laps" : ""); yield return t.Climb < 15 ? "Flat" : $"{t.Climb:0} m up, steepest {steep * 100:0}%";
        if (r.Parts.Any(p => p.What == Lies.Hill) && t.Share < 1) yield return $"Hills cut to your legs: {t.Share * 100:0}%";
        if (asked != "") yield return "Tasks: " + asked; if (foes != "") yield return "In the way: " + foes; if (r.Wind.Speed > 0) yield return $"Wind {r.Wind.Speed * 3.6f:0} km/h from the {Track.From(r.Wind.From)}"; if (cart > 0) yield return $"A cart of {cart:0} kg";
        if (t.Happens.Count(h => h.What != Luck.None) is > 0 and var other) yield return $"Something else on {(other == 1 ? "one lap" : other + " laps")}: wind, rain or market day";
        if (r.Hours.Length > 0) yield return "From " + string.Join(" to ", r.Hours.Where((h, i) => i == 0 || h != r.Hours[i - 1]).Select(h => h.ToString().ToLowerInvariant())); else if (r.Hour != Hour.Day) yield return r.Hour == Hour.Dawn ? "At first light" : r.Hour == Hour.Dusk ? "At dusk" : "In the dark";
    }
    static string Tasks(Track t)
    {
        string Count(Lies what, string one, string many) { int n = t.Asks.Count(a => a.Part.What == what); return n == 0 ? "" : n == 1 ? one : $"{n} {many}"; }
        return string.Join(", ", new[] { Count(Lies.Sprint, "a sprint", "sprints"), Count(Lies.Spin, "quick legs once", "times quick legs"), Count(Lies.Grind, "heavy legs once", "times heavy legs"), Count(Lies.Steady, "an even stretch", "even stretches") }.Where(s => s != ""));
    }
    public static IEnumerable<string> Gives(RouteRide routes, Route r, Track t, Pay pay, float silver, float gold)
    {
        yield return $"{pay.Coins:N0} coins, half of them on the road"; yield return $"{pay.Lesson:N0} Agility XP at the finish"; if (Tasks(t) != "") yield return "All tasks: half as much again";
        if (r.Riders > 0)
        {
            yield return $"First: twice as much. Second: {Race.Prize(2, r.Riders) * 100:0}% more. Third: {Race.Prize(3, r.Riders) * 100:0}%"; yield return "They keep the wind off you, and you off them";
            if (routes.Won(r.Id) == 0) yield return $"First win: {pay.First:N0} more Agility{(r.Prize is { } w ? $", {(w.Count > 1 ? w.Count + " " : "")}{Items.Of(w.Item).Name}" : "")}"; yield break;
        }
        if (r.Minutes <= 0) { yield return $"Silver under {RouteRide.Time(silver)}: a tenth more"; yield return $"Gold under {RouteRide.Time(gold)}: a fifth more"; }
        if (routes.Finishes(r.Id) == 0) yield return $"First time: {pay.First:N0} more Agility{(r.Prize is { } z ? $", {(z.Count > 1 ? z.Count + " " : "")}{Items.Of(z.Item).Name}" : "")}"; if (r.Finds.Length > 0) yield return "To find: " + string.Join(", ", r.Finds.Select(f => Items.Of(f + r.Tier).Name.ToLowerInvariant()));
    }
    public static IEnumerable<string> Yours(RouteRide routes, Hero h, Route r, Track t, Gait gait)
    {
        var best = routes.Book.Of(t, gait); int medal = routes.Medal(r.Id); yield return routes.Finishes(r.Id) is > 0 and var n ? $"Finished {n} {(n == 1 ? "time" : "times")}{(medal > 0 ? ", " + Medals[medal].ToLowerInvariant() : "")}" : "Never finished";
        if (r.Riders > 0) { int won = routes.Won(r.Id); yield return won > 0 ? $"Won {won} {(won == 1 ? "time" : "times")}" : "Not won yet"; int form = h.Counts.GetValueOrDefault("race form"); if (form != 0) yield return form > 0 ? "They know you: the field is stronger" : "They pity you: the field is weaker"; }
        if (r.Minutes > 0) yield break;
        if (best != null) yield return $"Best time {RouteRide.Time(best.Seconds)}"; if (best is { Lap: < 1e6f } && t.LapEnds.Length > 1) yield return $"Best lap {RouteRide.Time(best.Lap)}";
        yield return RoutePrizes.Next(h) is { } next ? $"All routes: {RoutePrizes.Medals(h)} of {next.Medals} medals to the {Items.Of(next.Item).Name}" : $"All routes: {RoutePrizes.Medals(h)} medals"; if (r.Both && routes.Finishes(r.Id) == 0) yield return "Finish it to ride it backwards";
    }
    public static string Minutes(float s) => s < 90 ? "1 minute" : s < 5400 ? $"{MathF.Max(1, MathF.Round(s / 60)):0} minutes" : $"{s / 3600:0.0} hours";
    /// <summary>One word for time and hills together.</summary>
    public static string Hard(float seconds, float climb) => (seconds / 600 + climb / 70) switch { < 1.5f => "Easy", < 4 => "Fair", < 8 => "Hard", < 15 => "Very hard", _ => "Brutal" };
}
