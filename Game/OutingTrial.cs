using System.Collections.Concurrent;
using System.Diagnostics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider outings [part of an id] [-quick]`: made-up people of all kinds ride every outing to its end. Each has to last about two hours for each of them, never go round the same block, and wait when it is left.</summary>
static class OutingTrial
{
    static readonly Somebody[] People = [new("weak", 110, 62, 0.62f, 0.5f), new("ordinary", 200, 75, 0.72f, 0.9f), new("strong", 330, 72, 0.9f, 1), new("lazy", 200, 75, 0.45f, 0.1f), new("jogging", 200, 75, 0.72f, 0.9f, true), new("walking", 200, 75, 0.32f, 0.3f, true)];
    static bool s_failed;

    [Verb("outings")]
    static int Run(string[] args)
    {
        string? only = args.FirstOrDefault(a => a[0] != '-' && a != "outings" && a != "gielinor" && !a.Contains('/')); var watch = Stopwatch.StartNew(); s_failed = false; args = args.Contains("-world") ? args : [.. args, "-world", "gielinor"];
        var (first, _) = RouteTrial.Game(args, People[1], 0, 0); var all = first.Routes.Outings.Where(o => only == null || o.Id.Contains(only)).ToArray(); Good($"{all.Length} outings, all open to a beginner", all.Length > 0 && all.All(first.Routes.Open));
        foreach (var o in all) Look(first, o); if (args.Contains("-paper")) return s_failed ? 1 : 0;
        // each kind of person rides every outing the first time round; when it has to be quick, each outing gets another two of them
        var jobs = all.SelectMany((o, i) => People.Select((w, k) => (o, w, k, i))).Where(j => !args.Contains("-quick") || (j.k + j.i) % 3 == 0).ToArray(); var said = new ConcurrentDictionary<int, (bool, string)>();
        List<Action> work = [.. jobs.Select((j, n) => (Action)(() => said[n] = Rides(args, j.o, j.w))), () => said[900] = Later(args, all[0]), () => said[901] = Later(args, all[^1], true), () => said[902] = Company(args, all.FirstOrDefault(o => o.Company) ?? all[0]), () => said[903] = Door(args)];
        Parallel.Invoke(new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount) }, [.. work]);
        foreach (var (_, (good, text)) in said.OrderBy(s => s.Key)) Good(text, good);
        Console.WriteLine($"{(s_failed ? "NOT ALL FINE" : "all fine")}, {watch.Elapsed.TotalSeconds:0} s"); return s_failed ? 1 : 0;
    }
    static void Good(string what, bool good) { s_failed |= !good; Console.WriteLine($"{(good ? "ok  " : "FAIL")} {what}"); }

    /// <summary>What it looks like on paper: how many roads, how often the same one, and no dull half hour.</summary>
    static void Look(Play p, Route o)
    {
        var w = Stopwatch.StartNew(); var t = p.Routes.Lay(o); double took = w.Elapsed.TotalMilliseconds; int roads = t.Legs.Select(l => l.Road).Distinct().Count(), ways = t.Legs.Select(l => (l.Road, l.Forward)).Distinct().Count(), same = 0;
        // the same eight roads one after another, some five hundred metres, as less than six kilometres before: that feels like laps
        var seen = new Dictionary<string, float>(); for (int i = 0; i + 8 < t.Legs.Length; i++) { string way = string.Join(",", t.Legs.Skip(i).Take(8).Select(l => l.Road * 2 + (l.Forward ? 1 : 0))); if (seen.TryGetValue(way, out float at) && t.Legs[i].Start - at < 6000) same++; seen[way] = t.Legs[i].Start; }
        int back = 0; for (int i = 1; i < t.Legs.Length; i++) if (t.Legs[i].Road == t.Legs[i - 1].Road && t.Legs[i].Forward != t.Legs[i - 1].Forward) back++;
        float steep = 0; for (float m = 0; m < t.Length; m += 20) steep = MathF.Max(steep, t.Slope(m));
        Good($"{o.Name}: {t.Length / 1000:0.0} km, {t.Climb:0} m up, {steep * 100:0}% at most, {t.LapEnds.Length} stretches, {roads} roads in {ways} directions, {same * 100 / t.Legs.Length}% like laps, {t.Asks.Length} tasks, turns round {back} times, {took:0} ms", roads >= 40 && t.Asks.Length <= 31 && back <= 14 && same < t.Legs.Length * 0.35f);
    }

    static (Play, KeyLegs, RouteRobot) New(string[] args, Somebody who, string? save = null, int seed = 3)
    {
        var (p, legs) = RouteTrial.Game(args, who, 12, 0, save); foreach (var q in p.Game.Journal.All.Keys) p.Hero.Quests[q] = -1; var robot = new RouteRobot(p, legs, who, seed); Until(p, robot, () => false, 2); return (p, legs, robot);
    }
    static bool Until(Play p, RouteRobot robot, Func<bool> when, double most) { for (double end = p.Time + most; p.Time < end;) { if (when()) return true; robot.Step(); p.Bike.Pump(p.Time); p.Step(1 / 60f); } return when(); }

    static (bool, string) Rides(string[] args, Route o, Somebody who)
    {
        var (p, _, robot) = New(args, who); p.Routes.Begin(p.Routes.Outings.First(r => r.Id == o.Id)); float first = p.Routes.Track!.Length; double at = p.Time; List<string> hours = []; string way = "";
        bool there = Until(p, robot, () => { if (p.Routes.Now == RouteRide.Stage.On && Daytime.Now(p).ToString() is var h && (hours.Count == 0 || hours[^1] != h)) hours.Add(h); if (p.Routes.Outing != null) way = $"{p.Routes.Metres / 1000:0.0} of {p.Routes.Track!.Length / 1000:0.0} km, {p.Routes.Now}, {p.Routes.Why}"; return p.Routes.Last != null; }, 4 * 3600);
        if (!there) return (false, $"{o.Name}, {who.Name}: never came home, {way}");
        var l = p.Routes.Last!; float minutes = (float)l.Seconds / 60; double all = (p.Time - at) / 60;
        return (minutes is > 112 and < 128 && l.Track.LapEnds.Length == o.Chapters.Length, $"{o.Name}, {who.Name}: {minutes:0} minutes ({all:0} with everything), {l.Track.Length / 1000:0.0} km, thought {first / 1000:0.0}, {l.Met} of {l.Asked} tasks, {string.Join(" to ", hours)}");
    }

    /// <summary>Left after half an hour, the game shut, and gone on with on another day; by somebody who has got onto the other machine meanwhile.</summary>
    static (bool, string) Later(string[] args, Route o, bool swaps = false)
    {
        string save = Path.Combine(Path.GetTempPath(), $"outing-{Environment.ProcessId}-{o.Id}{swaps}.json"); try
        {
            var (p, _, robot) = New(args, People[1], save); p.Routes.Begin(p.Routes.Outings.First(r => r.Id == o.Id)); if (!Until(p, robot, () => p.Routes.Clock > 1900, 4000)) return (false, $"{o.Name}: half an hour never passed"); p.Keep(); float share = p.Routes.Metres / p.Routes.Track!.Length; string stretch = p.Routes.Stretch;
            // a short route in between takes nothing away
            var (q, _, other) = New(args, swaps ? People[4] : People[1], save, 5); if (q.Routes.All.Where(r => r.Riders == 0 && q.Routes.Open(r)).MinBy(r => q.Routes.Lay(r).Length) is { } little) { q.Routes.Begin(little); if (!Until(q, other, () => q.Routes.Last != null, 1500)) return (false, "the little one between never ended"); q.Routes.Last = null; }
            bool stands = q.Routes.Ready?.Id == o.Id && q.Presets()[0].Line.StartsWith("Go on"); q.SetOut(q.Routes.Ready!); string there = q.Routes.Stretch; float at = q.Routes.Metres / q.Routes.Track!.Length; bool home = Until(q, other, () => q.Routes.Last != null, 4 * 3600);
            return (stands && there == stretch && home && q.Routes.Last!.Seconds / 60 is > 110 and < 130 && !q.Routes.Book.Halves.ContainsKey(o.Id), $"{o.Name}, left at {share * 100:0}% in \"{stretch}\"{(swaps ? ", gone on jogging" : "")}: stood first {stands}, went on at {at * 100:0}% in \"{there}\", {(home ? $"home after {q.Routes.Last!.Seconds / 60:0} minutes in all" : "never home")}");
        }
        finally { foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileNameWithoutExtension(save) + "*")) File.Delete(f); }
    }

    /// <summary>With the others: it ends, they ride on, and whoever leaves it comes back to where it was.</summary>
    static (bool, string) Company(string[] args, Route o)
    {
        var (p, _, robot) = New(args, People[1]); p.SetOut(p.Routes.Outings.First(r => r.Id == o.Id)); if (!Until(p, robot, () => p.Company != null && p.Routes.Clock > 1200, 3000)) return (false, $"{o.Name} in company never began: {p.Routes.Now} {p.Routes.Clock:0}"); string stretch = p.Routes.Stretch; double clock = p.Routes.Clock;
        p.Routes.Leave(); Until(p, robot, () => false, 60); p.Automatic(p.Group); bool on = Until(p, robot, () => p.Company != null, 200) && p.Routes.Stretch == stretch && p.Routes.Clock >= clock - 1; float worst = 0; double away = 0;
        bool home = Until(p, robot, () => { if (p.Company is { } with && p.Routes.Outing != null) { away += with.You.Seat == Rider.Bike.Pack.Seat.Alone ? 1 / 60.0 : 0; worst = MathF.Max(worst, MathF.Abs((float)with.You.Metres - p.Routes.Metres)); } return p.Routes.Last != null; }, 4 * 3600);
        float minutes = home ? (float)p.Routes.Last!.Seconds / 60 : 0; bool after = home && Until(p, robot, () => p.Company != null && p.Routes.Metres > 200, 200) && p.Routes.Outing == null;
        return (on && home && minutes is > 110 and < 130 && after, $"{o.Name} in company: gone on with {on}, {minutes:0} minutes, {(home ? p.Routes.Last!.Track.Length / 1000 : 0):0.0} km, alone for {away:0} s, they ride on afterwards {after}");
    }

    /// <summary>Two hours stands first behind both doors, and one press puts another one there.</summary>
    static (bool, string) Door(string[] args)
    {
        var (p, _, robot) = New(args, People[1]); Until(p, robot, () => false, 1); var deeds = p.Presets(); var rides = p.QuickRides(); string a = deeds[0].Name; deeds[0].Other!(); var next = p.Presets(); HashSet<string> all = [a]; for (int i = 0; i < p.Routes.Outings.Count; i++) { all.Add(p.Presets()[0].Name); p.Routes.Another(); }
        p.Presets()[0].Go(); Until(p, robot, () => p.Routes.Now == RouteRide.Stage.On, 200); bool adventure = p.Routes.Outing != null && !p.JustRiding;
        return (deeds[0].Minutes == 120 && rides[0].Name == a && next[0].Name != a && all.Count == p.Routes.Outings.Count && adventure && deeds.Concat(rides).All(q => q.Line.Length <= 48), $"the first page: {string.Join(" | ", deeds.Select(d => $"{d.Name}, {d.Line}"))} || {string.Join(" | ", rides.Select(d => $"{d.Name}, {d.Line}"))}; begins from the adventure {adventure}");
    }
}
