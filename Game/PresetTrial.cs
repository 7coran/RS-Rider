using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider presets [-foot] [-tell]`: the preset adventures of four kinds of riders, each ridden from its beginning to its end by legs that only pedal, and how long they really take.</summary>
static class PresetTrial
{
    [Verb("presets")]
    static int Run(string[] args)
    {
        bool good = true; object one = new(); List<(int, string)> told = []; bool foot = args.Contains("-foot"), tells = args.Contains("-tell");
        (string Who, int Agility, int Seals, int Levels)[] riders = [("somebody new", 5, 0, 1), ("somebody at level 15", 15, 1, 15), ("somebody at level 40", 40, 4, 40), ("somebody at level 80", 80, 8, 80)];
        Parallel.For(0, riders.Length * 2, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i =>
        {
            var (who, agility, seals, levels) = riders[i / 2]; int which = i % 2; List<string> lines = []; void Good(string what, bool ok) { if (!ok) good = false; lines.Add((ok ? "ok     " : "WRONG  ") + what); }
            try
            {
                var (p, legs) = RouteTrial.Game(args, new("presets", 200, 75, 0.7f, 1), agility, seals); foreach (var s in Enum.GetValues<Skill>()) p.Hero.Points[(int)s] = Math.Max(p.Hero.Points[(int)s], Levels.Total(levels)); var feet = foot ? new RobotFeet(p.Bike) : null;
                var page = p.Presets(); var all = Strung(p); var it = all[which]; Good($"{who}: {it.Name}, {Play.Mins(it.Minutes)}: {it.Line}", page.Length == 3 && it.Name.Length <= 38 && it.Line.Length <= 48); lines.Add($"       {string.Join(", ", it.Stops.Select(s => $"{p.Tour.Names(s)} ({p.Tour.Long(s)})"))}");
                it.Go(); double began = p.Time, end = began + 3600 * 5; int at = -1; Good("it leads at once", p.Tour.Goes && p.Tour.Title == it.Name); int waited = 0; bool held = false;
                while (p.Tour.On && p.Time < end)
                {
                    var (e, from, to) = p.Unmoved(); (legs.Effort, legs.From, legs.To) = (e, from, to); if (feet == null) p.Bike.Steer(0); else feet.Step(p.Time, legs, 0); p.Bike.Pump(p.Time); p.Step(1 / 60f); if (p.Tour.Held && !held) waited++; held = p.Tour.Held;
                    if (tells && p.Tour.At != at) { at = p.Tour.At; lines.Add($"       {(p.Time - began) / 60,5:0.0} {(p.Tour.On ? p.Tour.Names(p.Tour.Stops[at]) : "over")}"); }
                }
                double took = (p.Time - began) / 60; Good($"over after {took:0} minutes, said {it.Minutes:0}; waited {waited} times", !p.Tour.On && took < Math.Max(it.Minutes * 1.8, it.Minutes + 10) && took > it.Minutes * 0.4);
                Good($"the card: {(p.Ended is { } c ? $"{c.Name}, {c.Seconds / 60:0} min, {c.Metres / 1000:0.0} km, {c.Done.Length} things, {c.Coins} coins, {string.Join(", ", c.Learnt.Take(4).Select(l => $"{l.Points} {l.Skill}{(l.Level > 0 ? $" to {l.Level}" : "")}"))}" : "none")}", p.Ended is { Learnt.Length: > 0, Done.Length: > 0 });
            }
            catch (Exception x) { Good($"{who} {which}: {x}", false); }
            lock (one) told.Add((i, string.Join("\n", lines)));
        });
        // something else in the middle of it only comes before it, the game may be shut, and one press drops it all
        {
            string file = Path.Combine(Path.GetTempPath(), $"rider-presets-{Environment.ProcessId}.save"); List<string> lines = []; void Good(string what, bool ok) { if (!ok) good = false; lines.Add((ok ? "ok     " : "WRONG  ") + what); }
            KeyLegs legs = new(); Play New() { legs = new(); return Start.Game([.. args, "-ftp", "200"], legs, file); } var p = New(); void Go(Func<bool> done, double seconds) { for (double end = p.Time + seconds; !done() && p.Time < end;) { (legs.Effort, legs.From, legs.To) = p.Unmoved(); p.Bike.Pump(p.Time); p.Step(1 / 60f); } }
            var it = Strung(p)[1]; it.Go(); Go(() => p.Tour.At == 1, 3600); double before = p.Hero.Seconds; var bank = p.Roads.Spots.First(s => s.Kind == "bank"); p.Tour.Errand([new(bank.Id)]); Good("something else comes first", p.Tour.Title == "" && p.Tour.Goes); Go(() => p.Tour.Title != "", 600); Good($"then it goes on: {p.Tour.Title}, {p.Tour.At + 1} of {p.Tour.Stops.Count}", p.Tour.Title == it.Name && p.Tour.At == 1 && p.Tour.On);
            var front = p.Presets(); Good($"the first page has it in front: {front[0].Name}, {front[0].Line}", front.Length == 3 && front[0].Name.StartsWith("Go on") && front[0].Name.Length <= 38); p.Keep(); p = New(); Good("shut and started again, it waits", p.Tour.Title == it.Name && p.Tour is { Held: true, At: 1 }); p.Tour.GoOn(); Go(() => !p.Tour.On, 3600 * 3);
            Good($"and ends with all that was done, {p.Ended?.Done.Length} things in {p.Ended?.Seconds / 60:0} minutes", p.Ended is { } e && e.Done.Length >= it.Stops.Length - 2 && e.Seconds > before - 60); p.Bike.Press(Bike.Press.Back); Go(() => p.Ended == null, 1); Good("Back shuts the card", p.Ended == null);
            Strung(p)[0].Go(); Go(() => false, 5); p.Tour.Errand([new(bank.Id)]); Go(() => false, 5); p.Roam(true); Go(() => false, 2); Good("one press drops it all", p.Roaming && p.Goal == null && p.Tour.Title == "" && p.Tour.Stops.Count == 0); 
            // the first page in the middle of it: what goes on goes on
            p.Tour.Errand([new(p.Roads.Spots.First(s => s.Kind == "job" && s.What == "mine").Id, Enough.Minutes, 3)], "Mine"); Go(() => p.Game.Doing == Rules.Doing.Working, 900); Go(() => false, 20); Strung(p)[0].Go(); Go(() => false, 5); Good("going on in the middle of work disturbs nothing", p.Tour.Goes && p.Game.Doing == Rules.Doing.Working && p.Tour.Time > 15);
            p.Tour.Hold(); p.Tour.GoOn(); Go(() => p.Game.Doing == Rules.Doing.Working, 60); Go(() => false, 5); Good("and after it waited it works again", p.Tour.Goes && p.Game.Doing == Rules.Doing.Working);
            p.Tour.Errand([new(bank.Id)]); Strung(p)[1].Go(); p.Tour.Clear(); Go(() => false, 3); Good("a cleared trip leaves nothing behind", p.Tour is { On: false, Stops.Count: 0, Title: "" }); p.Tour.Errand([new(bank.Id)], "One"); p.Tour.Errand([new(bank.Id)]); p.Tour.Errand([new(bank.Id)], "Two"); Go(() => !p.Tour.On, 900); Good("one adventure takes the place of another", p.Tour is { On: false, Title: "" } && p.Ended?.Name == "Two");
            told.Add((99, string.Join("\n", lines))); foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + "*")) File.Delete(f);
        }
        foreach (var (_, t) in told.OrderBy(t => t.Item1)) Console.WriteLine(t); Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }
    /// <summary>The adventures made of stops; the outing of two hours that stands before them has a trial of its own.</summary>
    static Quick[] Strung(Play p) => [.. p.Presets().Where(q => q.Stops.Length > 0 || q.Name.StartsWith("Go on"))];
}
