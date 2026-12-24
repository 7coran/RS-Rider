using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider roam [-foot]`: free-roam. No goal may stand anywhere, whatever is going on in the journal; everything beside the road still answers whoever stops; and one press drops whatever led the rider.</summary>
static class RoamTrial
{
    [Verb("roam")]
    static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        foreach (bool keys in args.Contains("-foot") ? new[] { false } : [false, true])
        {
            string by = args.Contains("-foot") ? "on foot" : keys ? "by keyboard" : "by bike"; Console.WriteLine($"--- {by}");
            var (p, legs) = RouteTrial.Game(args, new("roam", 200, 75, 0.7f, 1), 5, 0); var feet = args.Contains("-foot") ? new RobotFeet(p.Bike) : null; (p.ByKeys, p.Guided) = (keys, false);
            bool holds = false; void Step() { var (e, from, to) = keys ? p.Unmoved() : (0.7f, 0, 0); (legs.Effort, legs.From, legs.To) = (keys && holds && e == 0 ? 0.8f : e, from, to); if (feet == null) p.Bike.Steer(0); else feet.Step(p.Time, legs, 0); p.Bike.Pump(p.Time); p.Step(1 / 60f); }
            bool Until(Func<bool> done, double seconds) { double end = p.Time + seconds; while (!done() && p.Time < end) Step(); return done(); }
            bool Quiet() => p.Goal == null && p.GoalName == "" && !p.Tour.On && p.Riding.Goal == null;

            Until(() => false, 2); Good($"the adventure has a goal: {p.GoalName}", p.GoalName != ""); p.Roam(true); Step(); Good("one press, and it is gone", p.Roaming && Quiet());
            // twenty minutes without a hand: a word in passing, never a goal, and nothing begins by itself
            bool quiet = true; string loud = ""; var roads = new HashSet<int>(); HashSet<string> offers = []; double metres = p.Hero.Metres, stood = 0, points = p.Hero.Points.Sum();
            holds = true; if (!keys) p.Travel(true, false); double end = p.Time + 1200;
            while (p.Time < end) { Step(); roads.Add(p.Riding.Road); if (p.Offer != null) offers.Add(p.Offer); if (p.Speed < 0.3f) stood += 1 / 60d; if (quiet && !Quiet()) (quiet, loud) = (false, $"{p.GoalName} {p.GoalText}"); }
            Good($"twenty minutes and no goal {loud}", quiet); Good($"rode on by itself, {p.Hero.Metres - metres:0} m on {roads.Count} roads, stood {stood:0} s", roads.Count > (keys ? 5 : 15) && stood < 30); Good($"{offers.Count} things on the way offered themselves: {string.Join(", ", offers.Take(4))}", offers.Count > 5); Good($"{p.Hero.Points.Sum() - points:0} experience came in", p.Hero.Points.Sum() > points);

            holds = false;
            // a click still leads, and after it the sign is empty again
            var tree = p.Roads.Spots.Where(s => s.Kind == "job" && s.What == "chop").MaxBy(s => Vector3.Distance(s.At, p.Riding.At))!; p.Do(tree); Step(); Good($"a click leads: {p.GoalName} {p.GoalText}", p.Goal == tree); Good("and begins", Until(() => p.Game.Doing == Doing.Working, 1500));
            Until(() => false, 30); double wood = p.Hero.Points[(int)Skill.Woodcutting]; Good("work teaches", wood > 0); p.Bike.Press(Bike.Press.Back); Good("afterwards nothing is wanted", Until(() => p.Game.Doing == Doing.Riding && Quiet(), 30));
            // a quest is begun by stopping at whoever has it, and still sets no goal
            var giver = p.Roads.Spots.First(s => s.Kind == "talk" && p.Game.Journal.Offers.Any(q => q.Giver == s.What)); p.Do(giver); Good($"talked to {giver.What}", Until(() => p.Said != null || p.Choices.Length > 0, 1500));
            Until(() => { if (p.Choices.Length > 0) p.Choose(0); return p.Hero.Quests.Count > 0 && p.Said == null && p.Choices.Length == 0; }, 300); Good($"{p.Hero.Quests.Count} quest begun", p.Hero.Quests.Count > 0); Until(() => false, 20); Good("and the sign stays empty", Quiet());

            // one thing from the list leads to its end, or until the rider has had enough
            var deed = p.QuickDeeds().First(d => d.Stops.Length > 0); deed.Go(); Until(() => false, 3); Good($"\"{deed.Name}\" leads: {p.GoalName}", p.Tour.Goes && p.GoalName != ""); p.Roam(true); Step(); Good("one press, and it is gone", Quiet() && p.Roaming); Until(() => false, 60); Good("and stays away", Quiet());
            p.Tour.Make([new("goals", Enough.Minutes, 5)], false); Until(() => false, 3); p.Tour.Errand([new(tree.Id)]); Until(() => false, 3); p.Roam(true); Step(); Good("so does a trip of one's own that waited behind it", Quiet()); Good("whose stops stay", p.Tour.Stops.Count == 1);
            // both doors, in the middle of it
            p.JustRide(); Until(() => false, 5); p.Adventure(); Until(() => false, 3); Good("back from just riding it still is free-roam", p.Roaming && Quiet());
            p.Roam(false); Step(); Good($"led again: {p.GoalName}", p.GoalName != "" && !p.Roaming);
            if (p.Routes.All.FirstOrDefault(r => r.Riders == 0 && p.Routes.Open(r)) is { } route) { p.Tour.Errand([new("route:" + route.Id)]); Until(() => p.Routes.Now == RouteRide.Stage.On, 900); p.Roam(true); Until(() => false, 3); Good("a route that belonged to it is left", p.Routes.Now == RouteRide.Stage.None && Quiet()); }
        }
        Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }
}
