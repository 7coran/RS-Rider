using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider travel [-foot]`: somebody who takes the turns by what the screen says, somebody who never does, and auto-travel, with what each of them earns.</summary>
public static class TravelTrial
{
    public static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); } bool afoot = args.Contains("-foot");
        (Play P, Action<float, double> Go) New()
        {
            var (p, legs) = RouteTrial.Game(args, new("travel", 200, 75, 0.7f, 1), 60, 3); p.Guided = false; var feet = afoot ? new RobotFeet(p.Bike) : null;
            return (p, (steer, seconds) => { for (double end = p.Time + seconds; p.Time < end;) { (legs.Effort, legs.From, legs.To) = (0.7f, 0, 0); if (feet == null) p.Bike.Steer(steer); else feet.Step(p.Time, legs, steer); p.Bike.Pump(p.Time); p.Step(1 / 60f); } });
        }
        // to ten places all over the map: how long it takes, and whether they get there at all
        (int There, double Took, int Words) Tour(bool auto, bool steers, float strong)
        {
            var (p, go) = New(); (p.SteerBike, p.SteerFoot) = (strong, strong); p.Travel(auto); go(0, 5); var dice = new Random(5); var to = p.Roads.Spots.Where(s => s.Kind is "bank" or "talk" or "job").OrderBy(_ => dice.Next()).Take(10).ToArray(); int there = 0, words = 0; double took = 0;
            foreach (var spot in to)
            {
                p.Lead(spot); double began = p.Time, seen = -1, rest = 0; string was = "";
                while (p.Time - began < 900 && p.Here != spot)
                {
                    // they read what the screen says, and do it a moment later; a road that is lit in green is where they want to go
                    float steer = 0; string say = p.Steers; if (say != "" && say != was) words++; was = say; var r = p.Riding;
                    if (steers && r.Best is { } best && r.ToNext < r.Within && r.Next.Road != best.Road) { if (seen < 0) seen = p.Time + 0.7; var ways = r.Ways(); if (p.Time > seen && p.Time > rest) steer = Math.Sign(Array.FindIndex(ways, w => w.Road == best.Road && w.Forward == best.Forward) - Array.FindIndex(ways, w => w.Road == r.Next.Road && w.Forward == r.Next.Forward)) * 0.6f / strong; } else { if (seen > 0) rest = p.Time + 0.4; seen = -1; }
                    if (steers && r.GoalBehind && r.ToNext > 25 && p.Time > rest) { p.Bike.Press(Press.Down); rest = p.Time + 5; }
                    go(steer, 1 / 30.0); if (p.Game.Doing != Doing.Riding) p.Game.Leave(); if (p.Choices.Length > 0) p.Bike.Press(Press.Ok);
                }
                if (p.Here == spot) { there++; took += p.Time - began; } else p.Lead((Spot?)null); go(0, 1);
            }
            return (there, took / Math.Max(1, there), words);
        }
        // what "What next?" offers is ridden to by hand, at full pay, and begins by itself
        {
            var (first, _) = New(); int many = first.QuickDeeds().Length, begun = 0; bool paid = true;
            for (int i = 0; i < many; i++)
            {
                var (p, go) = New(); go(0, 3); var deed = p.QuickDeeds()[Math.Min(i, p.QuickDeeds().Length - 1)]; deed.Go(); double seen = -1, rest = 0, began = p.Time; bool on = false;
                while (!on && p.Time - began < 900)
                {
                    float steer = 0; var r = p.Riding; paid &= !p.Costs && p.Game.Share == 1;
                    if (p.Routes.Now == RouteRide.Stage.None && r.Best is { } best && r.ToNext < r.Within && r.Next.Road != best.Road) { if (seen < 0) seen = p.Time + 0.7; var ways = r.Ways(); if (p.Time > seen && p.Time > rest) steer = Math.Sign(Array.FindIndex(ways, w => w.Road == best.Road && w.Forward == best.Forward) - Array.FindIndex(ways, w => w.Road == r.Next.Road && w.Forward == r.Next.Forward)) * 0.6f; } else { if (seen > 0) rest = p.Time + 0.4; seen = -1; }
                    if (r.Own && r.GoalBehind && r.ToNext > 25 && p.Time > rest) { p.Bike.Press(Press.Down); rest = p.Time + 5; }
                    go(steer, 1 / 30.0); on = p.Game.Doing != Doing.Riding || p.Said != null || p.Routes.Now == RouteRide.Stage.On;
                }
                if (on && !p.Tour.Held) begun++; else Console.WriteLine($"   {deed.Name}: {deed.Line}, not begun, {p.Tour.Held} {p.GoalName} {p.GoalText}");
            }
            Good($"{begun} of {many} things from \"What next?\" begun by somebody who takes the turns, at full pay", begun == many && paid);
        }
        var auto = Tour(true, false, 1); Good($"auto-travel, no hand: {auto.There} of 10 places, {auto.Took:0} s each", auto.There == 10);
        foreach (float strong in new[] { 0.6f, 1, 2 }) { var own = Tour(false, true, strong); Good($"taking the turns, steering at {strong * 100:0}%: {own.There} of 10 places, {own.Took:0} s each", own.There == 10 && own.Took < auto.Took * 1.25); }
        var never = Tour(false, false, 1); Good($"never steering: {never.There} of 10 places, {never.Words} times told how", never.There < 8 && never.Words > 10);
        {
            // the same work and the same foe, with it on and off
            double Points(bool on, out double coins) { var (p, go) = New(); go(0, 3); p.Travel(on); var skill = Skill.Mining; double was = p.Hero.Points[(int)skill]; p.Game.Begin(Jobs.List.First(j => j.Id.StartsWith("mine"))); go(0, 60); double got = p.Hero.Points[(int)skill] - was; coins = p.Game.Share; return got; }
            double full = Points(false, out _), less = Points(true, out _); Good($"a minute at the rocks teaches {full:0} and with auto-travel {less:0}", less > 0 && Math.Abs(less / full - Adventure.Led) < 0.02);
            var (p, go) = New(); go(0, 2); Good("off by default, and full pay", !p.Travels && !p.Costs && !p.Follows && p.Game.Share == 1); double metres = p.Hero.Metres; p.Travel(true); go(0, 30); double led = p.Hero.Metres - metres; Good($"on: 10% less; {led:0} m count in full; it says so: {p.Chat[^1].Text}", p.Costs && p.Game.Share == Adventure.Led && p.Chat.Any(l => l.Text.Contains(Play.Less)));
            p.JustRide(); go(0, 3); Good("just riding costs nothing", !p.Costs && p.Follows && p.Game.Share == 1); p.Adventure(); p.Routes.Begin(p.Routes.All.First(r => p.Routes.Open(r) && r.Riders == 0)); go(0, 3); Good("a route costs nothing", !p.Costs && p.Follows); p.Routes.Leave(); go(0, 1); Good("after it, it does again", p.Costs); p.Travel(false); go(0, 1); Good("and off is off", !p.Costs && p.Game.Share == 1 && !p.Follows);
            p.Tour.Make([new(p.Roads.Spots.First(o => o.Kind == "bank").Id)], false); go(0, 1); Good("a trip travels by itself and says what it costs", p.Costs && p.Follows && p.Chat.TakeLast(4).Any(l => l.Text.Contains("trip travels by itself"))); p.Tour.Stop(); go(0, 1); Good("and ends with it", !p.Costs);
            p.ByKeys = true; p.Travel(true); go(0, 1); Good("mouse and keyboard have their own share, and it isn't taken twice", !p.Costs && p.Follows && p.Game.Share == Play.Keyed); p.ByKeys = false; go(0, 1); Good("which ends with the first push of the pedals", p.Game.Share == Adventure.Led);
        }
        Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }
}
