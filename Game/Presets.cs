using Rider.Rules;

namespace Rider.Game;

/// <summary>What an adventure came to, for the card at its end.</summary>
public sealed record Ended(string Name, double Seconds, double Metres, string[] Done, (Skill Skill, long Points, int Level)[] Learnt, long Coins);

/// <summary>
/// Preset adventures: a handful of the best things to do now, strung together so that each leads to the next, with a beginning, a length and an end. Made anew for the rider every time from
/// what "What next?" would offer, so nothing is in one that can't be done yet. A trip rides it (Trip.cs), by hand and for full pay.
/// </summary>
public sealed partial class Play
{
    /// <summary>The three on the first page: two hours first, that is how it is meant, then a short one and one for an evening. One that is under way stands in front of them.</summary>
    public Quick[] Presets()
    {
        List<Quick> all = []; if (Tour.On) { var (_, text) = Tour.Sign(); all.Add(new(Tour.Title != "" ? "Go on: " + Small(Tour.Title) : "Go on where you were", Fits($"{(Tour.Stops.Count > 1 ? $"{Tour.At + 1} of {Tour.Stops.Count}: " : "")}{Tour.Names(Tour.Stops[Tour.At])}"), "map_route", () => { Adventure(); Tour.GoOn(); }) { More = text, Why = "You were in the middle of it" }); }
        if (Routes.Now == RouteRide.Stage.None && Outing1() is { } two) all.Add(two with { Go = () => { Adventure(); Wish = null; _again = null; Tour.Hold(); two.Go(); } });
        var deeds = QuickDeeds().Where(d => d.Stops.Length > 0).Select(d => d.Stops).ToList(); if (deeds.Count == 0) return [.. all];
        var first = QuickDeeds().First(d => d.Stops.Length > 0); var more = Fillers(deeds); float least = 0;
        foreach (var (name, minutes) in new[] { ("A quick one", 15f), ("A proper outing", 40f), ("The long way round", 90f) })
        {
            float most = MathF.Max(minutes, least * 1.6f); var stops = Strung(deeds, more, most); float takes = Takes1(stops); least = takes;
            all.Add(new(name, Tells(stops), minutes < 30 ? first.Icon : minutes < 60 ? "tab_quests" : "skull", () => { Adventure(); Wish = null; _again = null; Tour.Errand(stops, name); }) { Stops = stops, Minutes = takes, Why = first.Why, More = $"{stops.Length} stops, about {Mins(takes)}. {first.More}" });
        }
        return [.. all.Take(3)];
    }

    /// <summary>The best thing first, then as much of the rest as fits: quests and small things on the way, the fights towards the end, and the bank last.</summary>
    Stop[] Strung(List<Stop[]> deeds, List<Stop[]> more, float minutes)
    {
        List<Stop[]> took = [deeds[0]]; float room = minutes - Takes1(deeds[0]) - 1;
        foreach (var d in deeds.Skip(1).Concat(more))
        {
            // one place is gone to once, and one kind of thing only so often
            if (d.Any(s => took.Any(t => t.Any(o => o.At == s.At))) || took.Count >= 8) continue; float takes = Takes1(d); if (takes > room) continue; took.Add(d); room -= takes;
        }
        List<Stop> all = [.. took[0], .. took.Skip(1).OrderBy(Rank).SelectMany(d => d)];
        if (room >= 5) all.Add(new("goals", Enough.Minutes, Math.Min(30, (int)(room / 5) * 5)));
        if (Nearest("bank", "") is { } bank) all.Add(new(bank.Id)); return [.. all];
    }
    int Rank(Stop[] d) => d[0] switch { { Quest: not "" } => 0, { Route: not "" } => 2, var s when s.At == Trip.Contract => 3, var s => Tour.Where(s)?.Kind switch { "contract" => 3, "foe" => Foes.Of(Tour.Where(s)!.What).Boss ? 5 : 4, _ => 1 } };
    /// <summary>What a longer one is filled up with: today's route, more quests, and the skills that were left alone longest.</summary>
    List<Stop[]> Fillers(List<Stop[]> deeds)
    {
        List<Stop[]> all = []; var offers = Game.Journal.Offers.Where(q => Nearest("talk", q.Giver) != null).Select(q => new Stop[] { new("quest:" + q.Id) }).ToArray();
        all.AddRange(offers.Take(2)); if (Routes.Today is { } today && Routes.Book.Waits == null && Routes.Tell(today).Easy < 2400) all.Add([new("route:" + today.Id)]);
        all.AddRange(Roads.Spots.Where(s => s.Kind == "job" && Pickable(s.What) is { In.Length: 0 }).GroupBy(s => s.What).Select(g => (At: Nearest("job", g.Key)!, Of: Pickable(g.Key)!.Skill)).OrderBy(s => Hero.Points[(int)s.Of]).Take(3).Select(s => new Stop[] { new(s.At.Id, Enough.Minutes, 10) }));
        all.AddRange(offers.Skip(2).Take(2)); return all;
    }

    /// <summary>Minutes all of it takes, roughly and without hurry, the road between the stops with it.</summary>
    public float Takes1(params Stop[] stops)
    {
        float all = 0; int from = Riding.Node;
        foreach (var s in stops)
        {
            if (s.Quest is { Length: > 0 } id) { var q = Game.Journal.All[id]; all += Lasts(q, Hero.Quests.GetValueOrDefault(id)); if (Nearest("talk", q.Giver) is { } who) from = Roads.Nearest(who.At); continue; }
            if (s.Goals) { all += s.Many; continue; } if (s.Route != "") { all += Routes.Tell(Routes.All.First(r => r.Id == s.Route)).Easy / 60 * s.Many; continue; }
            if (s.At == Trip.Contract) { all += 1 + (Hero.Contract is { } c ? Math.Max(1, Hero.ContractLeft) * Takes(Foes.Of(c)) : 9 * Takes(Bounty.Fit(Hero)[0])); continue; }
            if (Tour.Where(s) is not { } at) continue; all += Far(at)[from] / Pace / 7 / 60; from = Roads.Nearest(at.At); var job = at.Kind == "job" ? Pickable(at.What) : null;
            all += s.Until switch
            {
                Enough.Minutes => s.Many, Enough.Pieces => s.Many * (at.Kind == "foe" ? Takes(Foes.Of(at.What)) : (job?.Each ?? 6) / 60), Enough.Full => 5,
                Enough.Level => job == null ? 10 : Math.Clamp((float)((Levels.Total(s.Many) - Hero.Points[(int)job.Skill]) / (Levels.Pays(job.Level, Hero[job.Skill]) * job.Teaches)), 1, 120), _ => at.Kind == "foe" ? Takes(Foes.Of(at.What)) : 0.5f,
            };
        }
        return all;
    }

    /// <summary>"Five a Day, then thieving and 5 giant rats": as many of them as a line has room for.</summary>
    string Tells(Stop[] stops)
    {
        string[] all = [.. stops.Where(s => Tour.Where(s)?.Kind is not ("bank" or "contract")).Select(Tells).Distinct()]; string line = all[0];
        for (int i = 1; i < all.Length; i++) { int left = all.Length - i; string next = $"{line}, {all[i]}", rest = left > 1 ? $" and {left - 1} more" : ""; if (next.Length + rest.Length > 48) return Fits($"{line} and {left} more"); line = next; }
        return Fits(line);
    }
    string Tells(Stop s) => s.Goals ? "the story" : s.Quest != "" ? Game.Journal.All[s.Quest].Name : s.Route != "" ? Routes.All.First(r => r.Id == s.Route).Name : s.At == Trip.Contract ? "a contract"
        : Tour.Where(s) switch { { Kind: "foe" } f => (s.Many > 1 ? $"{s.Many} x " : "") + Low(Foes.Of(f.What)), { Kind: "job" } j => Pickable(j.What)?.Skill.ToString().ToLowerInvariant() ?? "work", { Kind: "patch" } => "the harvest", var o => o?.Say ?? "" };
    static string Small(string s) => s == "" ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>The adventure that is just over, until the rider has seen it.</summary>
    public Ended? Ended => Time - _endedAt < 90 ? _ended : null; Ended? _ended; double _endedAt;
    public void Seen() => _ended = null;
    void Over(string name, Trip.Began? from, string[] done)
    {
        from ??= new(Hero.Seconds, Hero.Metres, Hero.Has("coins"), [.. Hero.Points], 0);
        var learnt = Enum.GetValues<Skill>().Where(s => (int)s < from.Points.Length).Select(s => (Skill: s, Points: (long)(Hero.Points[(int)s] - from.Points[(int)s]), Was: Levels.Of(from.Points[(int)s]))).Where(l => l.Points > 0).OrderByDescending(l => l.Points).Select(l => (l.Skill, l.Points, Hero[l.Skill] > l.Was ? Hero[l.Skill] : 0)).ToArray();
        _ended = new(name, Hero.Seconds - from.Seconds, Hero.Metres - from.Metres, [.. done.Distinct()], learnt, Hero.Has("coins") - from.Coins); _endedAt = Time;
        Put($"{name} is done: {Far(_ended.Metres, Now.OnFoot)} in {RouteWords.Minutes((float)_ended.Seconds)}, {done.Length} things done. N, or Back on the bike, shows what else there is.", Channel.Game, "", 0x0000B0); Tell($"{name} is done", 2);
    }
    /// <summary>The buttons of the bike on the card at the end: OK asks what next, Back shuts it.</summary>
    bool Closes(Rider.Bike.Press press)
    {
        if (Ended == null || Game.Doing != Doing.Riding || Said != null || Choices.Length > 0 || Sheet || Reading || press is not (Rider.Bike.Press.Ok or Rider.Bike.Press.Back)) return false; _ended = null; if (press == Rider.Bike.Press.Ok) { Sheet = true; Opens?.Invoke("next"); } return true;
    }
}
