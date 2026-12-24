using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// What next? Four to six good things to do for this rider now, each begun with one press: the trip rides there, does it and ends by itself. Nothing is ever offered
/// that can't be done yet. The first page shows the first few, the window "What next?" all of them.
/// </summary>
public sealed partial class Play
{
    /// <summary>What a place is told and drawn as when it is work: the picture is one of Content/look/osrs.</summary>
    static readonly Dictionary<string, (string Does, string Icon)> s_works = new()
    {
        ["mine"] = ("Dig", "map_mine"), ["chop"] = ("Chop wood", "map_wood"), ["fish"] = ("Go fishing", "map_fish"), ["cook"] = ("Cook", "food0"), ["smelt"] = ("Smelt", "bar0"), ["fire"] = ("Light fires", "skill_firemaking"), ["steal"] = ("Steal a little", "skill_thieving"), ["hunt"] = ("Go hunting", "skill_hunter"),
    };

    /// <summary>
    /// What there is to do besides riding, the best first: four to six of them. Best is what brings the rider on the most just now, worked out anew each time from where they stand:
    /// a boss they are ready for, then a story under way, then whatever is only minutes from done, then new things to begin. Each says why it stands where it does.
    /// </summary>
    public Quick[] QuickDeeds()
    {
        List<Quick?> all = [];
        // whatever was begun and set aside goes on first
        if (Tour.Held) { var (_, text) = Tour.Sign(); all.Add(new("Go on where you were", Fits(Tour.Names(Tour.Stops[Tour.At])), "map_route", () => { Adventure(); Tour.GoOn(); }) { More = text, Worth = 100, Why = "You were in the middle of it" }); }
        all.Add(Story()); all.Add(Contract()); all.Add(Waits()); all.Add(Grows()); all.Add(Fights()); all.Add(Hero.Contract == null ? Hired() : null); all.Add(Board()); all.Add(Surprise());
        var good = all.OfType<Quick>().OrderByDescending(q => q.Worth).ToList();
        // six at most: the surprise stays, it is the one that is never the same
        while (good.Count > 6) good.RemoveAt(good.Count - 2);
        return [.. good];
    }

    // ---- the kinds

    /// <summary>The quest on the sign, or the first that somebody has.</summary>
    Quick? Story()
    {
        var running = Game.Journal.Leading.ToArray();
        if (running.Length > 0)
        {
            var (q, s, _) = running.FirstOrDefault(r => r.Item1.Name == GoalName, running[0]); string mins = Mine(Lasts(q, Hero.Quests[q.Id]));
            return Deed(q.Name, $"{Fits(s.Short, 46 - mins.Length)}, {mins}", "tab_quests", $"Go on with this quest. {Brings(q)}", new Stop("quest:" + q.Id)) with { Worth = 80, Why = Because("Your quest is under way", Brings(q)) };
        }
        foreach (var q in Game.Journal.Offers) if (Nearest("talk", q.Giver) is { } who) return New(q, who);
        return null;
    }
    Quick New(Quest q, Spot who) => Deed(q.Name, $"New quest from {q.Giver}, {Mine(Way(who) + Lasts(q, 0))}", "tab_quests", Brings(q), new Stop("quest:" + q.Id)) with { Worth = 60, Why = Because("Somebody needs you", Brings(q)) };
    static string Because(string why, string brings) => brings.Length == 0 ? why : $"{why}. {brings.Split(", ")[0].TrimEnd('.')}";
    static string Brings(Quest q)
    {
        List<string> all = []; if (q.Teaches.Length > 0) all.Add(string.Join(" and ", q.Teaches.Select(t => t.Skill.ToString()).Distinct().Take(3)) + " experience"); foreach (var g in q.Wear) all.Add(g.Name); foreach (var (item, n) in q.Gives) all.Add(item == "coins" ? $"{n:N0} coins" : (n > 1 ? $"{n} x " : "") + Items.Of(item).Name.ToLowerInvariant());
        return all.Count == 0 ? "" : "Gives " + string.Join(", ", all.Take(3)) + ".";
    }

    Quick? Contract()
    {
        if (Hero.Contract is not { } c || !Game.MayFight(Foes.Of(c)) || !Fair(Foes.Of(c)) || Nearest("foe", c) is not { } at) return null; var f = Foes.Of(c); int n = Math.Max(1, Hero.ContractLeft);
        return Deed("Finish your contract", $"{n} more: {Low(f)}, {Mine(Way(at) + n * Takes(f))}", "skill_slayer", "Pays coins, bounty points and Slayer.", new Stop(Trip.Contract)) with { Worth = n <= 5 ? 72 : 56, Why = n <= 5 ? "Nearly done, and it only pays when it is finished" : "It only pays when it is finished" };
    }
    /// <summary>A contract to take, and to fight to its end. The very first ones are too much for somebody new, so they come once the rider can win them.</summary>
    Quick? Hired() => Roads.Spots.Where(s => s.Kind == "contract").MinBy(s => Far(s)[Riding.Node]) is not { } clerk || !Bounty.Fit(Hero).All(f => Fair(f) && Nearest("foe", f.Id) != null) ? null
        : Deed("Take a contract", $"Coins and Slayer, {Mine(Way(clerk) * 2 + 9 * Takes(Bounty.Fit(Hero)[0]))}", "skill_slayer", "Somebody wants something gone. It pays coins, bounty points and Slayer.", new Stop(clerk.Id), new Stop(Trip.Contract)) with { Worth = 50, Why = "Fights you would have anyway, paid twice" };

    /// <summary>Whom this rider beats more often than not: a little above their own level, and early on hardly that. One who has beaten them more often than the other way round has to wait until they are stronger.</summary>
    bool Fair(Foe f) => f.Level <= Hero.Best * 1.06f + 1 - 2 * Math.Max(0, Hero.Counts.GetValueOrDefault("grudge " + f.Id) - Hero.Killed.GetValueOrDefault(f.Id));

    /// <summary>What lies ready: ripe beds, then raw food, ore and logs, then seeds.</summary>
    Quick? Waits()
    {
        var beds = Roads.Spots.Where(s => s.Kind == "patch").ToArray(); var ripe = beds.Where(s => Game.Patch(s.What).State == Growth.Ready).OrderBy(s => Far(s)[Riding.Node]).ToArray();
        if (ripe.Length > 0)
        {
            var crop = Items.Of("crop" + Game.Patch(ripe[0].What).Tier); return Deed(ripe.Length == 1 ? "Bring in the harvest" : $"Bring in {ripe.Length} harvests", $"Ripe {crop.Name.ToLowerInvariant()}, {Mine(ripe.Sum(s => Way(s) + 2))}", "crop" + Game.Patch(ripe[0].What).Tier, "Farming, and something for the pot. New seeds go in at once.",
                [.. ripe.SelectMany(s => Game.Seed >= 0 ? new Stop[] { new(s.Id), new(s.Id) } : [new(s.Id)])]) with { Worth = 70, Why = "It is ripe, and nothing new grows there until it is in" };
        }
        foreach (var (what, name, least) in new[] { ("cook", "Cook what you have", 8), ("smelt", "Smelt your ore", 10), ("fire", "Burn your logs", 10) })
        {
            if (Pickable(what) is not { } j || Nearest("job", what) is not { } at) continue; int n = j.In.Min(i => Hero.Has(i.Item) / i.Count); if (n < least) continue; int some = Math.Min(n, 25);
            return Deed(name, $"{some} x {j.Name.ToLowerInvariant()}, {Mine(Way(at) + some * j.Each / 60)}", s_works[what].Icon, $"{j.Skill}, with what lies in your bags and the bank.", new Stop(at.Id, Enough.Pieces, some)) with { Worth = 45, Why = "You carried it home, now it is worth something" };
        }
        if (Game.Seed is >= 0 and var t && beds.Where(s => Game.Patch(s.What).State == Growth.Empty).MinBy(s => Far(s)[Riding.Node]) is { } bed) return Deed("Plant something", $"{Items.Of("crop" + t).Name}, ripe while you ride, {Mine(Way(bed) + 1)}", "seed" + t, "It grows while you do something else.", new Stop(bed.Id)) with { Worth = 30, Why = "It grows while you do something else" };
        return null;
    }

    /// <summary>The skill whose next real thing is closest, worked at until it is there.</summary>
    Quick? Grows()
    {
        (Skill Skill, Job Job, Spot At, int Level, string Text, float Minutes)? best = null;
        foreach (var s in Enum.GetValues<Skill>())
        {
            var (level, text) = Unlocks.Next(Hero, s); if (level == 0) continue;
            foreach (var j in Jobs.List.Where(j => j.Skill == s && Hero[s] >= j.Level).OrderByDescending(j => j.Level))
            {
                if (Nearest("job", Place(j)) is not { } at || Pickable(at.What)?.Id != j.Id) continue;
                float minutes = (float)((Levels.Total(level) - Hero.Points[(int)s]) / (Levels.Pays(j.Level, Hero[s]) * j.Teaches)); if (j.In.Any(i => Hero.Has(i.Item) < i.Count * minutes * 60 / j.Each)) continue;
                minutes += Way(at); if (best is not { } b || minutes < b.Minutes) best = (s, j, at, level, text, minutes); break;
            }
        }
        if (best is not { } on) return null; bool whole = on.Minutes <= 30; string mins = Mine(whole ? on.Minutes : 20);
        return Deed($"{on.Skill} to level {on.Level}", $"{Fits(on.Text.Split(": ") is [_, var says] && says.Length <= 46 - mins.Length ? says : on.Text.Split(": ")[0], 46 - mins.Length)}, {mins}", "skill_" + on.Skill.ToString().ToLowerInvariant(), $"{on.At.Say}. Level {on.Level} brings: {on.Text}.{(whole ? "" : " Twenty minutes of the way there.")}", whole ? new Stop(on.At.Id, Enough.Level, on.Level) : new Stop(on.At.Id, Enough.Minutes, 20))
            with { Worth = on.Minutes <= 10 ? 75 : whole ? 52 : 40, Why = on.Minutes <= 10 ? $"Only {mins} from something new" : $"The quickest way to something new, {Mine(on.Minutes)} in all" };
    }

    /// <summary>The next seal's boss for whoever is about its equal, or somebody of the rider's own size.</summary>
    Quick? Fights()
    {
        if (Foes.List.FirstOrDefault(f => f.Seal == Hero.Seals + 1) is { } gate && Game.MayFight(gate) && Hero.Best >= gate.Level + 3 * _beaten && Nearest("foe", gate.Id) is { } door)
            return Deed("Fight " + gate.Name, $"Seal {gate.Seal} of 8, better gear, {Mine(Way(door) + Takes(gate))}", "skull", $"A boss about your size. Seal {gate.Seal} lets you wear better gear.", new Stop(door.Id)) with { Worth = 90, Why = "You are strong enough now, and it opens the next gear" };
        if (Equal(f => f.Id != Hero.Contract) is not { } prey) return null; var at = Nearest("foe", prey.Id)!; string found = Drops.Of(prey.Id).Often.Select(d => Items.Of(d.Item).Name.ToLowerInvariant()).FirstOrDefault("coins");
        return Deed($"Fight: {Low(prey)}", $"5 of them, often {Fits(found, 20)}, {Mine(Way(at) + 5 * Takes(prey))}", "skill_attack", $"About your size. Makes you stronger at {(Hero.Style == Style.Melee ? "Attack and Strength" : Hero.Style.ToString())}.", new Stop(at.Id, Enough.Pieces, 5))
            with { Worth = 48, Why = Foes.List.FirstOrDefault(f => f.Seal == Hero.Seals + 1) is { } next && Hero.Best < next.Level ? $"{next.Name} waits at level {next.Level}, and you are {Hero.Best}" : "About your size, so it teaches the most" };
    }
    Foe? Equal(Func<Foe, bool> may) => Foes.List.Where(f => !f.Boss && Fair(f) && Game.MayFight(f) && may(f) && Nearest("foe", f.Id) != null).MaxBy(f => f.Level);

    /// <summary>Something else each time, told only on the way: a race, a skill long left alone, an old foe, somebody with a story.</summary>
    Quick Surprise() => new("Surprise me", "You see on the way, 5 to 15 min", "find_box", () => Errand([.. Surprises() is var all ? all[Random.Shared.Next(all.Count)] : []])) { More = "Something you haven't done for a while. No refunds." };
    /// <summary>All a surprise may be now. Never empty: the way to the bank is always there.</summary>
    public List<Stop[]> Surprises()
    {
        List<Stop[]> all = [];
        foreach (var r in Routes.All.Where(r => r.Riders > 0 && Routes.Open(r) && Routes.Lay(r).Length < 6000).Take(3)) all.Add([new("route:" + r.Id)]);
        foreach (var at in Roads.Spots.Where(s => s.Kind == "job" && Pickable(s.What) is { In.Length: 0 }).GroupBy(s => s.What).Select(g => (At: Nearest("job", g.Key)!, Of: Pickable(g.Key)!.Skill)).OrderBy(s => Hero.Points[(int)s.Of]).Take(3)) all.Add([new(at.At.Id, Enough.Minutes, 6)]);
        if (Equal(f => f.Id != Hero.Contract && f.Level < Hero.Best * 0.8f) is { } old) all.Add([new(Nearest("foe", old.Id)!.Id, Enough.Pieces, 5)]);
        foreach (var q in Game.Journal.Offers.Skip(1).Where(q => !q.Steps.Any(s => s.AtBoard) && Lasts(q, 0) < 15 && Nearest("talk", q.Giver) != null).Take(2)) all.Add([new("quest:" + q.Id)]);
        if (all.Count == 0) all.Add([new("goals", Enough.Minutes, 10)]); return all;
    }

    // ---- what they are made of

    Quick Deed(string name, string line, string icon, string more, params Stop[] stops) => new(name, line, icon, () => Errand(stops)) { More = more, Stops = stops };
    /// <summary>Off to do something at once. A trip of the rider's own is set aside and comes back afterwards.</summary>
    void Errand(Stop[] stops) { Adventure(); Wish = null; _again = null; Tour.Errand(stops); }

    Spot? Nearest(string kind, string what) => Roads.Spots.Where(s => s.Kind == kind && s.What == what).MinBy(s => Far(s)[Riding.Node]);
    /// <summary>Minutes to get somewhere, at an easy pace.</summary>
    float Way(Spot to) => Far(to)[Riding.Node] / Pace / 7 / 60;
    static float Takes(Foe f) => (f.Seconds + 12) / 60;
    /// <summary>Minutes a quest still takes, roughly: what each step asks, and a little road between two of them. What is played at the board takes none of the ride.</summary>
    float Lasts(Quest q, int from) => 0.7f * q.Steps.Skip(Math.Max(0, from)).TakeWhile(s => !s.AtBoard).Sum(s => 1 + s.Aim switch
    {
        Aim.Kill => s.Count * (Foes.List.FirstOrDefault(f => f.Id == s.What) is { } f ? Takes(f) : 1), Aim.Hold or Aim.Chase => s.Count / 60f, Aim.Climb => s.Count / 15f, Aim.Make => s.Count * Jobs.List.First(j => j.Out.Item == s.What).Each / 60, Aim.Bring => Math.Max(0, s.Count - Hero.Has(s.What)) * 0.4f,
        Aim.Ride => Routes.All.FirstOrDefault(r => r.Id == s.What) is { } r ? Routes.Lay(r).Length / 420 : 1, _ => 0.3f,
    });
    public static string Mins(float m) => m < 1.5f ? "1 min" : m < 10 ? $"{m:0} min" : m < 57 ? $"{MathF.Round(m / 5) * 5:0} min" : $"{MathF.Round(m / 30) / 2:0.#} h".Replace(',', '.');
    /// <summary>The same for whoever plays now: away from routes everybody gets about at the same pace.</summary>
    public string Mine(float m) => Mins(m);
    /// <summary>As many whole words as there is room for.</summary>
    static string Fits(string s, int most = 48)
    {
        s = s.TrimEnd('.'); if (s.Length <= most) return s; int cut = s.LastIndexOf(' ', most); s = (cut > 0 ? s[..cut] : s[..most]).TrimEnd(',', ':', ' ');
        // a line never ends on a word that waits for another
        while (s.LastIndexOf(' ') is > 0 and var at && s[(at + 1)..].ToLowerInvariant() is "the" or "a" or "an" or "of" or "to" or "for" or "and" or "with" or "from" or "in" or "at" or "on" or "by" or "or" or "your" or "his" or "her") s = s[..at].TrimEnd(',', ':'); return s;
    }
}
