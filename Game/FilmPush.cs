using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider film-push OUT [-sight 0|1|2] [-contrast] [-large] [-ui 0|1|2]`: the push bar with somebody who does too little, just enough and too much, with legs too slow and too fast, and before a blow to steer away from. Always on the grey land.</summary>
static class FilmPush
{
    [Verb("film-push")]
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); int missing = 0;
        // the rider as SimRider reads them (effort at turns a minute), what they do, and when it is worth a picture
        foreach (var (name, legs, begins, when) in new (string, string, string, Func<Play, bool>)[]
        {
            ("too-little", "0.45 at 62", "mine2", p => p.Need.Push(p.Now) < 0), ("right", "0.8 at 62", "mine2", p => p.Need.Right(p.Now)), ("too-much", "1.35 at 62", "mine2", p => p.Need.Push(p.Now) > 0), ("too-slow", "0.7 at 89", "craft2", p => p.Need is { To: > 0 } n && n.Push(p.Now) == 0 && n.Turn(p.Now) < 0),
            ("too-fast", "0.8 at 100", "mine2", p => p.Need is { To: > 0 } n && n.Push(p.Now) == 0 && n.Turn(p.Now) > 0), ("nothing-asked", "0.6 at 85", "", p => !p.Need.Must), ("steer", "0.8 at 85", "!gate1", p => p.Need.Steer != 0 && p.Need.Left < 2), ("grabbed", "0.5 at 85", "!guard", p => p.Need is { Blow: true, Steer: 0, Low: > 0.1f }),
        })
        {
            var radio = new SimRadio(new SimTrainer(SimKind.Kickr, "sim:1", new SimRider(legs)) { Rolls = 75, Ratio = 2.27f }); var play = Start.Game([.. args, "-ftp", "200", "-grey"], null, null, null, null, radio); play.Bike.Pair(new("sim:1", "KICKR", [], -50)); play.Hero.Seals = 8; for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(45);
            var wants = Old.Asked.Wants(args); var view = new View(gpu, play, 0, null, null, wants); const float dt = 1 / 60f; double t = 0; bool there = false;
            void Step() { t += dt; radio.Step(t); play.Bike.Pump(t); play.Step(dt); if (t > 6 && play.Game.Doing == Doing.Riding && begins != "") { if (begins[0] == '!') { if (play.Game.Begin(Foes.Of(begins[1..]))) play.FoeAt = 8; } else { var job = Jobs.Of(begins); foreach (var (item, _) in job.In) Hero.Add(play.Hero.Bank, item, 500); play.Game.Begin(job); } } }
            while (t < 240 && !there) { Step(); there = t > 9 && when(play); }
            if (!there) { missing++; Console.WriteLine($"Never came: {name}. At last {play.Game.Doing}, {play.Need.Call}, effort {play.Now.Effort:0.00} of {play.Need.Low:0.00} to {play.Need.High:0.00}, {play.Now.Cadence:0} rpm of {play.Need.From} to {play.Need.To}"); continue; }
            // the marker on the bar runs after the legs, so it gets a moment
            for (int i = 0; i < 24; i++) { if (when(play)) Step(); if (i % 4 == 0) view.Frame(4 * dt, null); }
            Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name);
        }
        return missing;
    }
}
