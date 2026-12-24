using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider arrive [-foot]`: every place of the map clicked with auto-travel on. The rider gets there, and what was clicked for happens or is said.</summary>
static class ArriveTrial
{
    [Verb("arrive")]
    static int Run(string[] args)
    {
        var first = Start.Game([.. args, "-ftp", "200"], new KeyLegs(), null); int count = first.Roads.Spots.Length, bad = 0; object one = new(); double most = 0;
        Parallel.For(0, count * 2, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i =>
        {
            bool does = i % 2 == 0; var legs = new KeyLegs(); var p = Start.Game([.. args, "-ftp", "200"], legs, null); p.Guided = false; p.Travel(true, false); p.Roam(true, false); var feet = args.Contains("-foot") ? new RobotFeet(p.Bike) : null; var s = p.Roads.Spots[i / 2];
            void Step() { var (e, from, to) = p.Unmoved(); (legs.Effort, legs.From, legs.To) = (e == 0 ? 0.7f : e, from, to); if (feet == null) p.Bike.Steer(0); else feet.Step(p.Time, legs, 0); p.Bike.Pump(p.Time); p.Step(1 / 60f); }
            for (int k = 0; k < 60; k++) Step(); if (does) p.Do(s); else p.Lead(s); bool there = false; double end = p.Time + 420; while (!there && p.Time < end) { Step(); there = p.Wish == null; }
            lock (one) { most = Math.Max(most, p.Time); if (!there) { bad++; Console.WriteLine($"WRONG  {(does ? "do" : "lead to")} {s.Id} {s.Kind} {s.What}: still {System.Numerics.Vector3.Distance(s.At, p.Riding.At):0.0} m away, reach {s.Reach}, here {p.Here?.Id}, offer {p.Offer}"); } }
        });
        Console.WriteLine($"{count} places, clicked and led to: {bad} never reached, the farthest took {most:0} s"); Console.WriteLine(bad == 0 ? "ok" : "WRONG"); return bad == 0 ? 0 : 1;
    }
}
