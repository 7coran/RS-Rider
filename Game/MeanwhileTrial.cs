using System.Diagnostics;
using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// `Rider meanwhile [-quick] [-tell]`: people who only pedal and never press anything ride outing after outing, and the adventure has to go on by itself. Beside them somebody plays the same hours by
/// hand, as well as a robot can: nobody who only pedals may fall far behind, and nobody may be better off for not playing.
/// </summary>
static class MeanwhileTrial
{
    static bool s_failed; static readonly object s_out = new();
    static void Good(string what, bool good) { s_failed |= !good; Console.WriteLine($"{(good ? "ok  " : "FAIL")} {what}"); }

    sealed record Told(string Name, List<string> Lines, List<(bool, string)> Checks);

    [Verb("meanwhile")]
    static int Run(string[] args)
    {
        s_failed = false; args = args.Contains("-world") ? args : [.. args, "-world", "gielinor"]; bool quick = args.Contains("-quick"), tell = args.Contains("-tell"); int rides = quick ? 1 : 3; var watch = Stopwatch.StartNew();
        Somebody ordinary = new("ordinary", 200, 75, 0.72f, 1), lazy = new("lazy", 200, 75, 0.45f, 1), strong = new("strong", 330, 72, 0.9f, 1), jogging = new("jogging", 200, 75, 0.72f, 1, true);
        (string Name, Func<Told> Does)[] work =
        [
            ("alone", () => Rides(args, "a beginner, alone", ordinary, 0, rides, "adventure")), ("hand", () => Plays(args, ordinary, 0, rides)), ("just", () => Rides(args, "a beginner, just riding", ordinary, 0, 1, "just")),
            ("group", () => Rides(args, "a beginner in the group", ordinary, 0, 1, "group")), ("lazy", () => Rides(args, "somebody lazy", lazy, 0, 1, "adventure")), ("strong", () => Rides(args, "somebody strong", strong, 0, 1, "adventure")),
            ("foot", () => Rides(args, "jogging", jogging, 0, 1, "adventure")), ("30", () => Rides(args, "level 30", ordinary, 30, 1, "adventure")), ("30 hand", () => Plays(args, ordinary, 30, 1)),
            ("70", () => Rides(args, "level 70", ordinary, 70, 1, "adventure")), ("70 hand", () => Plays(args, ordinary, 70, 1)), ("off", () => Off(args, ordinary)), ("take", () => Takes(args, ordinary)),
        ];
        if (Start.Option(args, "-only") is { } only) work = [.. work.Where(w => w.Name == only)]; var told = new Told[work.Length];
        Parallel.For(0, work.Length, i => { try { told[i] = work[i].Does(); } catch (Exception e) { told[i] = new(work[i].Name, [], [(false, work[i].Name + ": " + e)]); } });
        foreach (var t in told) { foreach (string l in t.Lines) if (tell || l[0] != '.') Console.WriteLine("     " + l); foreach (var (good, text) in t.Checks) Good(text, good); }
        // what only pedalling brings against playing, by the points of all skills but Agility after the first two hours (the robot that plays by hand gets stuck at its sword later on)
        List<double> shares = [];
        for (int k = 0; k + 1 < work.Length; k++) if (work[k + 1].Name.EndsWith("hand") && _earned.TryGetValue(told[k].Name, out var mine) && _earned.TryGetValue(told[k + 1].Name, out var theirs))
        { double share = mine / theirs; shares.Add(share); Good($"{told[k].Name}: {share:P0} of what playing by hand brings", share is > 0.6 and < 1.15); }
        // one ride says little, a boss beaten a minute later makes another ride of it: only together do they have to pay less than playing
        if (shares.Count > 2) Good($"together: {shares.Average():P0} of what playing by hand brings", shares.Average() is > 0.7 and < 1);
        Console.WriteLine($"{(s_failed ? "NOT ALL FINE" : "all fine")}, {watch.Elapsed.TotalSeconds:0} s"); return s_failed ? 1 : 0;
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> _earned = new();

    /// <summary>Somebody who has played for a while: levels, seals, the quests of the tiers below, and gear to go with it.</summary>
    static void Raise(Play p, int level)
    {
        if (level == 0) return; var h = p.Hero; for (int i = 0; i < h.Points.Length; i++) h.Points[i] = Levels.Total(level); int tier = Tiers.For(level); h.Seals = Foes.List.Where(f => f.Seal > 0 && f.Level < level - 3).Select(f => f.Seal).DefaultIfEmpty(0).Max();
        foreach (var q in p.Game.Journal.All.Values.Where(q => q.Tier < tier && q.Seals < h.Seals)) h.Quests[q.Id] = -1;
        foreach (var slot in Enum.GetValues<Slot>()) if (new Gear(slot, tier, Style.Melee) is var g && h.MayWear(g)) h.Give(g); else if (tier > 0) h.Give(new Gear(slot, tier - 1, Style.Melee)); h.WearBest(); Hero.Add(h.Bank, Items.Meals[^1], 40); p.Fresh();
    }
    /// <summary>What was learnt but for Agility, which two hours of road teach anybody and a robot at a workbench nobody.</summary>
    static double Taught(Play p) => p.Hero.Points.Sum() - p.Hero.Points[(int)Skill.Agility];
    static string State(Play p) => $"{p.Hero.Quests.Count(q => q.Value < 0)} quests, total {p.Hero.Total}, fighting {p.Hero.Best:0}, seal {p.Hero.Seals}, {p.Hero.Points.Sum():N0} points";

    static Told Rides(string[] args, string name, Somebody who, int level, int rides, string how)
    {
        var (p, legs) = RouteTrial.Game(args, who, 12, 0); List<string> lines = []; List<(bool, string)> checks = []; Raise(p, level); var feet = who.Feet ? new RobotFeet(p.Bike) : null; const float dt = 1 / 60f;
        void Once() { legs.Effort = how == "group" && p.Need.Must ? (p.Need.Low + MathF.Min(p.Need.High, 2)) / 2 : who.Usual; feet?.Step(p.Time, legs, 0); p.Bike.Pump(p.Time); p.Step(dt); }
        for (int i = 0; i < 120; i++) Once(); double before = Taught(p); int talks = 0, stood = 0; double dull = 0, dullest = 0; string goals = ""; Line? said = null;
        for (int r = 0; r < rides; r++)
        {
            var o = p.Routes.Outings[r % p.Routes.Outings.Count]; p.Routes.Last = null; int quests = p.Hero.Quests.Count(q => q.Value < 0), total = p.Hero.Total; double points = p.Hero.Points.Sum();
            if (how == "group") p.Automatic(p.Group, o); else { if (how == "just") p.JustRide(); p.Routes.Begin(o); }
            double end = p.Time + 9000, idle = 0; string was = ""; while (p.Routes.Last == null && p.Time < end)
            {
                Once(); if (p.Said != null && p.Said != said) talks++; said = p.Said; if (p.Speed < 0.3f && p.Routes.Clock > 20) stood++; idle = p.Game.Sideline == null && p.Said == null ? idle + dt : 0; if (idle > dullest) dullest = idle;
                string now = p.Beside is { } b ? b.Name : ""; if (now != was && now != "") { lines.Add($". {p.Routes.Clock / 60,5:0.0}  {now,-24} {p.GoalName}: {p.GoalText}"); } if (now != "") was = now;
            }
            if (p.Routes.Last is not { } l) { checks.Add((false, $"{name}: never came home, {p.Routes.Now}, {p.Game.Doing}")); break; }
            _earned.TryAdd(name, Taught(p) - before); lines.Add($"{name}, {o.Name}, {l.Seconds / 60:0} minutes: {string.Join("; ", l.Moved)}. Now {State(p)}");
            // late in the game quests are hours apart, and a level takes longer than a ride
            checks.Add((l.Moved.Length >= 2 && p.Hero.Points.Sum() > points, $"{name}: {p.Hero.Quests.Count(q => q.Value < 0) - quests} quests, {p.Hero.Total - total} levels"));
        }
        checks.Add((stood < 60 && dullest < 240, $"{name}: never stood still ({stood / 60.0:0.0} s), at most {dullest:0} s with nothing going on, {talks} lines told")); return new(name, lines, checks);
    }

    /// <summary>The same hours by hand: a robot that goes for the quests and what they need.</summary>
    static Told Plays(string[] args, Somebody who, int level, int rides)
    {
        var (p, legs) = RouteTrial.Game(args, who, 12, 0); Raise(p, level); p.Progress = false; double before = 0; var robot = new Robot(p, legs); for (int i = 0; i < 120; i++) { p.Bike.Pump(p.Time); p.Step(1 / 60f); } before = Taught(p); string name = $"by hand from {level}"; List<string> lines = [];
        for (int r = 0; r < rides; r++) { double end = p.Time + 7200; while (p.Time < end) { robot.Step(); p.Bike.Pump(p.Time); p.Step(1 / 60f); } _earned.TryAdd(name, Taught(p) - before); lines.Add($"{name}, two hours: {State(p)}"); }
        return new(name, lines, []);
    }

    /// <summary>Whoever switches it off is left alone.</summary>
    static Told Off(string[] args, Somebody who)
    {
        var (p, legs) = RouteTrial.Game(args, who, 12, 0); p.Progress = false; legs.Effort = who.Usual; p.Routes.Begin(p.Routes.Outings[0]); bool calm = true; for (int i = 0; i < 60 * 900; i++) { p.Bike.Pump(p.Time); p.Step(1 / 60f); calm &= p.Game.Sideline == null && p.Hero.Quests.Count == 0; }
        return new("off", [], [(calm, "switched off, nothing happens by itself")]);
    }

    /// <summary>A fight that goes on by itself is taken over in the middle and given back, and leaving the outing leaves nothing going on.</summary>
    static Told Takes(string[] args, Somebody who)
    {
        List<(bool, string)> checks = []; var (p, legs) = RouteTrial.Game(args, who, 12, 0); legs.Effort = who.Usual; p.Routes.Begin(p.Routes.Outings[0]); bool Until(Func<bool> when, double most) { for (double end = p.Time + most; p.Time < end;) { if (when()) return true; p.Bike.Pump(p.Time); p.Step(1 / 60f); } return when(); }
        bool fight = Until(() => p.Game.Sideline?.Doing == Doing.Fighting && p.Said == null && p.Choices.Length == 0, 3000); checks.Add((fight && p.Game.Doing == Doing.Riding && p.Game.Fight == null, "a fight goes on beside the ride")); if (!fight) return new("take", [], checks); var foe = p.Game.Sideline!.Value.Foe;
        p.Bike.Press(Bike.Press.Ok); Until(() => false, 0.1); checks.Add((p.Game.Doing == Doing.Fighting && p.Game.Fight?.Foe == foe, $"one press, and the {foe!.Name.ToLowerInvariant()} is the rider's own")); Until(() => p.Game.Doing == Doing.Riding, 400); checks.Add((Until(() => p.Game.Sideline != null, 400), "afterwards it goes on by itself again"));
        Until(() => p.Game.Sideline != null, 400); p.Routes.Leave(); Until(() => false, 1); checks.Add((p.Game.Sideline == null && p.Game.Doing == Doing.Riding, "whoever leaves the outing has nothing going on behind their back"));
        p.Routes.Begin(p.Routes.Outings[0], true); bool again = Until(() => p.Game.Sideline != null, 400); p.JustRide(); Until(() => false, 1); p.Adventure(); Until(() => false, 1); checks.Add((again, "going on goes on")); return new("take", [], checks);
    }
}
