using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Somebody who rides one route after another and sees only what the screen says. Not perfect on purpose: legs follow late and waver.</summary>
/// <param name="Usual">Effort when nothing is asked. <param name="Care">Share of what is asked that they do.</param></param>
public sealed record Somebody(string Name, float Ftp, float Kilograms, float Usual, float Care, bool Feet = false);

public sealed class RouteRobot : IBody
{
    readonly Play _play; readonly KeyLegs _legs; readonly Somebody _who; readonly Robot _fights; readonly Random _dice; float _wobble, _effort, _strides, _knees, _steer; int _asked = -2; bool _heeds; double _around = -10;
    /// <summary>For tests: what they do with an offered detour, and the seconds at which they turn round for no reason.</summary>
    public bool Detours; public readonly Queue<double> Turns = []; public readonly Queue<double> Strays = []; double _strayUntil;
    public RouteRobot(Play play, KeyLegs legs, Somebody who, int seed) { (_play, _legs, _who, _dice, _effort) = (play, legs, who, new(seed), who.Usual); _fights = new(play, legs); if (who.Feet) play.Bike.Body = this; }

    public BodyNow Step(float dt) => new() { Seen = true, Effort = _effort, Cadence = _strides, Knees = _knees, Steer = _steer, Delay = 0.15f, Walks = _who.Feet && _who.Usual < 0.4f };

    public void Step()
    {
        const float dt = 1 / 60f; var p = _play; var g = p.Game; var r = p.Routes;
        // nobody rides three hours the way they ride ten minutes
        float usual = _who.Usual * (r.Now == RouteRide.Stage.None ? 1 : MathF.Min(1, Forecast.Easy(r.Pay.Minutes * 60) / 0.72f));
        bool busy = g.Doing != Doing.Riding || p.Routes.Now == RouteRide.Stage.None || r.Detour != null;
        float want = usual, knees = 0.25f, strides = 80; _steer = 0; (_legs.From, _legs.To) = (0, 0);
        if (busy) { _fights.Step(); want = g.Doing == Doing.Riding ? usual : _legs.Effort; _steer = g.Fight is { Until: < 0.8f } f ? f.Next == Blow.SweepLeft ? 1 : f.Next == Blow.SweepRight ? -1 : 0 : 0; }
        else
        {
            // people push a little more uphill and rest going down
            want *= 1 + Math.Clamp(r.Slope * 2.5f, -0.3f, 0.2f);
            if (r.Asking != _asked) { _asked = r.Asking; _heeds = _dice.NextDouble() < _who.Care; }
            if (r.Asking >= 0 && _heeds)
                switch (r.Track!.Asks[r.Asking].Part.What)
                {
                    case Lies.Sprint: want = 1.35f; break;
                    case Lies.Spin: (_legs.From, _legs.To, strides) = (94, 102, 90); break;
                    case Lies.Grind: (_legs.From, _legs.To, knees) = (58, 68, 0.7f); want = MathF.Max(want, 0.76f); break;
                    case Lies.Steady: want = Math.Clamp(want, 0.68f, 0.75f); break;
                }
            foreach (var b in r.Ahead(28)) if (b.Across < 0 && _who.Care > 0.5f) { _steer = p.Riding.Across > b.Across + 0.2f ? -0.8f : 0; break; }
            if (p.Offer?.StartsWith("Detour") == true && Detours) p.Bike.Press(Press.Ok);
            if (Turns.TryPeek(out double t) && r.Now == RouteRide.Stage.On && r.Clock > t) { Turns.Dequeue(); p.Bike.Press(Press.UTurn); _around = p.Time; }
            if (Strays.TryPeek(out double s) && r.Now == RouteRide.Stage.On && r.Clock > s) { Strays.Dequeue(); _strayUntil = p.Time + 30; }
            if (p.Time < _strayUntil && r.Now == RouteRide.Stage.On) _steer = 1;
        }
        if (g.Doing == Doing.Riding && r.Now is RouteRide.Stage.ToStart or RouteRide.Stage.Waits && p.Riding.GoalBehind && p.Time - _around > 6) { _around = p.Time; p.Bike.Press(Press.UTurn); }
        _wobble += (-_wobble * 0.5f + ((float)_dice.NextDouble() - 0.5f) * 0.35f) * dt * 2;
        want *= 1 + _wobble; _legs.Effort = want;
        _effort += (want - _effort) * dt / 0.45f; _strides += (strides * (_effort < 0.05f ? 0 : 1) - _strides) * dt / 1.2f; _knees += (knees - _knees) * dt / 0.6f;
        p.Bike.Steer(_steer);
    }
}

/// <summary>`Rider routes [part of an id]`: says what every route asks and gives, then has made-up people ride them all. Fails when one can't be ridden as promised. `-table` only says.</summary>
public static class RouteTrial
{
    static readonly Somebody[] People = [new("weak", 110, 62, 0.62f, 0.7f), new("ordinary", 200, 75, 0.72f, 0.9f), new("strong", 330, 72, 0.9f, 1), new("on foot", 200, 75, 0.72f, 0.9f, true)];

    public static (Play, KeyLegs) Game(string[] args, Somebody who, int agility, int seals, string? save = null)
    {
        var legs = new KeyLegs();
        var play = Start.Game([.. args, "-ftp", who.Ftp.ToString(), "-kilograms", who.Kilograms.ToString()], legs, save);
        if (agility > 0) { play.Hero.Points[(int)Skill.Agility] = Levels.Total(agility); foreach (var s in new[] { Skill.Attack, Skill.Strength, Skill.Defence, Skill.Hitpoints }) play.Hero.Points[(int)s] = Math.Max(play.Hero.Points[(int)s], Levels.Total(agility)); play.Hero.Seals = seals;
            for (int t = 1; t <= Tiers.For(agility) && Tiers.Seals(t) <= seals; t++) foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) play.Hero.Give(new(slot, t)); Hero.Add(play.Hero.Bag, "food" + Tiers.For(agility), 12); }
        return (play, legs);
    }

    static bool Ride(Play play, RouteRobot robot, double most, Action? each = null)
    {
        const float dt = 1 / 60f; double until = play.Time + most; play.Routes.Last = null;
        while (play.Time < until && play.Routes.Last == null) { robot.Step(); play.Bike.Pump(play.Time); play.Step(dt); each?.Invoke(); }
        return play.Routes.Last != null;
    }

    public static int Run(string[] args)
    {
        string? only = args.Length > 1 && args[1][0] != '-' ? args[1] : null; var lines = new List<string>(); int bad = 0;
        void Wrong(string s) { lock (lines) { bad++; lines.Add("WRONG  " + s); } }
        var (first, _) = Game(args, People[1], 0, 0); var all = first.Routes.All.Where(r => only == null || r.Id.Contains(only)).ToList();
        foreach (var (what, free, takes) in Placed.Clear(first.Roads)) { Console.WriteLine($"{what.Model} at {what.At.X:0.0}, {what.At.Z:0.0}: {free:0.00} m beside where one rides"); if (free < takes) Wrong($"{what.Model} at {what.At.X:0.0}, {what.At.Z:0.0} stands in the way"); }
        Console.WriteLine($"{"route",-20} {"opens",9} {"km",5} {"laps",4} {"up m",5} {"steep",5} {"asks",4} {"foes",4} | {"easy",8} {"silver",8} {"gold",8} | {"Agility",8} {"coins",7}  first time");
        foreach (var r in all.Where(r => r.Of == null))
        {
            var t = first.Routes.Lay(r); first.Hero.Points[(int)Skill.Agility] = Levels.Total(r.Agility); var told = first.Routes.Tell(r); float steep = 0; for (float m = 0; m < t.Length; m += 10) steep = MathF.Max(steep, t.Slope(m));
            Console.WriteLine($"{r.Id,-20} {(r.Seals > 0 ? $"{r.Agility} + {r.Seals}s" : r.Agility),9} {t.Length / 1000,5:0.0} {t.LapEnds.Length,4} {t.Climb,5:0} {steep * 100,4:0}% {t.Asks.Count(a => a.Part.What != Lies.Foe),4} {t.Asks.Count(a => a.Part.What == Lies.Foe),4} | {RouteRide.Time(told.Easy),8} {RouteRide.Time(told.Silver),8} {RouteRide.Time(told.Gold),8} | {told.Pay.Lesson / Levels.Rate(r.Agility),4:0.0} min {told.Pay.Coins,7}  {told.Pay.First / Levels.Rate(r.Agility):0} min{(r.Prize is { } p ? $", {p.Count} {Items.Of(p.Item).Name}" : "")}");
            if (t.Asks.Length > 31) Wrong(r.Id + " asks for more than 31 things"); if (MathF.Abs(t.Length / 1000 - r.Km) > MathF.Max(0.6f, r.Km * 0.15f)) Wrong($"{r.Id} is {t.Length / 1000:0.0} km, not {r.Km}");
            if (!(told.Gold < told.Silver && told.Silver < told.Easy)) Wrong(r.Id + ": medals out of order");
            for (int lap = 1; lap < t.LapEnds.Length && r.Km >= 3 && r.Riders == 0 && first.Routes.All.Any(o => o.Hours.Length > 0); lap++)
            {
                var (was, now) = (t.Legs.Where(l => l.Lap == lap - 1).Select(l => (l.Road, l.Forward)).ToHashSet(), t.Legs.Where(l => l.Lap == lap).ToArray()); float same = now.Where(l => was.Contains((l.Road, l.Forward))).Sum(l => l.End - l.Start) / now.Sum(l => l.End - l.Start);
                if (same > 0.7f) Wrong($"{r.Id}: lap {lap + 1} is {same:P0} the lap before");
            }
            for (int i = 1; i < t.Legs.Length; i++) { var (a, b) = (t.Legs[i - 1], t.Legs[i]); var (x, y) = (first.Roads.All[a.Road], first.Roads.All[b.Road]); if ((a.Forward ? x.To : x.From) != (b.Forward ? y.From : y.To)) Wrong(r.Id + ": a gap in the road"); }
        }
        if (args.Contains("-table")) { lines.ForEach(Console.WriteLine); return bad; }

        Fields(first, all, Wrong, args.Contains("-field")); if (args.Contains("-field")) { lines.ForEach(Console.WriteLine); return bad; }

        // longest first, so that nobody waits for the last one
        var rides = all.SelectMany(r => People.Select(w => (r, w))).OrderByDescending(x => x.r.Km / x.w.Ftp).ToArray(); var said = new System.Collections.Concurrent.ConcurrentDictionary<(string, string), string>();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(rides, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), ride =>
        {
            var (r, who) = ride; var (play, legs) = Game(args, who, r.Agility, r.Seals); if (r.Of != null) play.Hero.Counts["route " + r.Of] = 1;
            foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
            var robot = new RouteRobot(play, legs, who, 3); for (int i = 0; i < 30; i++) { robot.Step(); play.Bike.Pump(play.Time); play.Step(1 / 60f); }
            double before = play.Hero.Points[(int)Skill.Agility];
            if (!play.Routes.Begin(r)) { Wrong($"{r.Id}: {who.Name} may not start"); return; }
            float gold = play.Routes.Gold, silver = play.Routes.Silver, easy = play.Routes.Pay.Minutes * 60; double hard = 0, off = 0; int down = 0; var was = Doing.Riding;
            if (!Ride(play, robot, easy * 2.5 + 400, () => { if (play.Now.Effort > 1) hard += 1 / 60.0; if (play.Routes.Now == RouteRide.Stage.Waits) off += 1 / 60.0; if (play.Game.Doing == Doing.Down && was != Doing.Down) down++; was = play.Game.Doing; })) { Wrong($"{r.Id}: {who.Name} never got there, {play.Routes.Now} at {play.Routes.Metres:0} of {play.Routes.Track?.Length:0} m"); return; }
            var l = play.Routes.Last!;
            if (!l.Clean || off > 0) Wrong($"{r.Id}: {who.Name} lost the way for {off:0} s: {play.Routes.Why}");
            if (l.Coins <= 0 || l.Lesson <= 0 || play.Hero.Counts["route " + r.Id] != 1) Wrong($"{r.Id}: {who.Name} got no pay");
            // somebody at the easy pace has to come in about when the screen said they would; a lost fight costs its time, and being chased wins some
            if (who.Usual == 0.72f && Math.Abs(l.Seconds - easy) > easy * 0.16 + 20 + 45 * down + hard) Wrong($"{r.Id}: {who.Name} took {RouteRide.Time(l.Seconds)}, promised was {RouteRide.Time(easy)}");
            said[(r.Id, who.Name)] = $"{RouteRide.Time(l.Seconds),8} {" BSG"[l.Medal]} {l.Met}/{l.Asked} {l.Found,3}/{play.Routes.Finds.Length,-3} {down}x down {(play.Hero.Points[(int)Skill.Agility] - before) / Levels.Rate(r.Agility) / (l.Seconds / 60),4:0.00}";
        });
        Console.WriteLine($"\n{"ridden by",-20} time, medal, asks met, bags found, falls, Agility against other work" ); Console.WriteLine($"{"",-20} " + string.Join(" | ", People.Select(p => $"{p.Name,-38}")));
        foreach (var r in all) Console.WriteLine($"{r.Id,-20} " + string.Join(" | ", People.Select(p => $"{said.GetValueOrDefault((r.Id, p.Name), "-"),-38}")));

        if (only == null) Mishaps(args, Wrong);
        lines.ForEach(Console.WriteLine); Console.WriteLine(bad == 0 ? "ok" : $"{bad} wrong"); return bad == 0 ? 0 : 1;
    }

    /// <summary>Races on paper, many of each: riding easily must not win them, riding for gold must win some and not all, and nobody may be left alone on the road.</summary>
    static void Fields(Play play, List<Route> all, Action<string> wrong, bool alone)
    {
        var races = all.Where(r => r.Riders > 0).ToArray(); if (races.Length == 0) return; const int Times = 24;
        Console.WriteLine($"\n{"races on paper",-20} riders | place when riding easily, for silver, for gold, and wins of {Times} | first to last, seconds | in a slipstream | metres to the nearest wheel");
        double eased = 0, golden = 0, wins = 0;
        var rows = races.Select(r => { var t = play.Routes.Lay(r); var (_, easy, silver, gold) = play.Routes.Tell(r); return (r, t, Efforts: new[] { Forecast.Easy(easy), Forecast.Silver(silver), Forecast.Gold(gold) }); }).ToArray(); var legs = play.Routes.Legs; var said = new string[rows.Length];
        Parallel.For(0, rows.Length, k =>
        {
            var (r, t, efforts) = rows[k]; var places = new float[3]; var won = new int[3]; double spread = 0, near = 0, shade = 0, steps = 0;
            for (int e = 0; e < 3; e++) for (int n = 0; n < Times; n++)
            {
                var race = new Race(t, play.Roads, legs, r.Riders, efforts[2], 0, (ulong)(n * 7919 + k * 31 + 5)); race.Go(6); float m = 0, v = 6, across = 1.1f;
                while (m < t.Length)
                {
                    var (at, ahead) = t.At(m); v = legs.Step(v, Race.Dt, efforts[e] * (t.Length - m < 190 ? 1.15f : 1), t.Feels(m, t.Ground(m), ahead, Track.Under(play.Roads, at), v, legs.Mass, race.Shelter)); m = MathF.Min(t.Length, m + v * Race.Dt * legs.Roll); race.Step(Race.Dt, m, v, across);
                    if (e == 2) { steps++; near += Math.Min(200, race.Field.Min(o => MathF.Abs(o.Metres - m))); if (race.Shelter > 0.2f) shade++; }
                }
                race.Finish(); places[e] += race.Place / (float)Times; if (race.Place == 1) won[e]++; if (e == 2) { var all = race.Field.Select(o => o.Done ?? 0).ToArray(); spread += (all.Max() - all.Min()) / Times; }
            }
            lock (said) { said[k] = $"{r.Id,-20} {r.Riders + 1,6} | {places[0],5:0.0} {places[1],5:0.0} {places[2],5:0.0}   {won[0],2} {won[1],2} {won[2],2} | {spread,4:0} | {shade / steps,4:P0} | {near / steps,4:0}"; eased += places[0] / (r.Riders + 1) / rows.Length; golden += places[2] / (r.Riders + 1) / rows.Length; wins += won[2] / (double)Times / rows.Length; if (won[0] > Times / 8) wrong(r.Id + " is won by riding easily"); if (won[2] < Times / 8) wrong(r.Id + " can't be won"); }
        });
        foreach (string s in said) Console.WriteLine(s); Console.WriteLine($"{"on average",-20} easy at {eased:P0} of the field, gold at {golden:P0}, wins {wins:P0} of races ridden for gold");
    }

    /// <summary>What people do on a route besides riding it.</summary>
    static void Mishaps(string[] args, Action<string> wrong)
    {
        void Good(string what, bool ok) { if (ok) Console.WriteLine("ok     " + what); else wrong(what); }
        string save = Path.Combine(Path.GetTempPath(), $"rider-routes-{Environment.ProcessId}.save");
        try
        {
            var who = People[1];
            var (play, legs) = Game(args, who, 10, 0); var robot = new RouteRobot(play, legs, who, 5); foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1;
            var rat = play.Routes.All.First(r => r.Id == "rat_run"); play.Routes.Begin(rat); robot.Turns.Enqueue(60); robot.Strays.Enqueue(120); double waits = 0; float most = 0; bool back = false;
            bool there = Ride(play, robot, 2000, () => { if (play.Routes.Now == RouteRide.Stage.Waits) waits += 1 / 60.0; if (play.Routes.Metres < most - 1) back = true; most = play.Routes.Metres; });
            Good($"turning round and turning off: it waited {waits:0} s, then went on to the finish", there && waits > 5 && !back && play.Routes.Last is { Clean: false, Medal: 1 } && play.Routes.Book.Bests.Count == 0);

            // with quests open, so that somebody nearby wants something
            (play, legs) = Game(args, who, 10, 0); robot = new(play, legs, who, 6) { Detours = true }; play.Routes.Begin(play.Routes.All.First(r => r.Id == "long_nothing")); int detours = 0, steps = 0; bool on = false;
            there = Ride(play, robot, 7200, () => { bool now = play.Routes.Detour != null; if (now && !on) detours++; on = now; }); steps = play.Hero.Quests.Count; if (!there) Console.WriteLine($"stuck: {play.Routes.Now} {play.Routes.Metres:0} m, detour to {play.Routes.Detour?.Id}, wants {play.Goal?.Id} ({play.GoalText}), {play.Game.Doing}, says {play.Said}, {play.Choices.Length} choices, road {play.Roads.All[play.Riding.Road].From}-{play.Roads.All[play.Riding.Road].To}, {play.Speed:0.0} m/s");
            Good($"{detours} detours taken, {steps} quests begun on the way, and the route was finished", there && detours > 0 && steps > 0);

            (play, legs) = Game(args, who, 10, 0, save); robot = new(play, legs, who, 7); foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; var stairs = play.Routes.All.First(r => r.Id == "tax_stairs"); play.Routes.Begin(stairs);
            for (int i = 0; i < 60 * 300; i++) { robot.Step(); play.Bike.Pump(play.Time); play.Step(1 / 60f); } float left = play.Routes.Metres; play.Keep();
            (play, legs) = Game(args, who, 0, 0, save); robot = new(play, legs, who, 8);
            Good($"closed at {left:0} m, the game still knows", play.Routes.Book.Waits is { Route: "tax_stairs" });
            play.Routes.Begin(stairs, true); Good("and goes on there", MathF.Abs(play.Routes.Metres - left) < 2 && Ride(play, robot, 2500) && play.Routes.Last!.Medal == 1);

            // twice the same: the second time there is a ghost, and a better time is one
            (play, legs) = Game(args, who, 10, 0, null); foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; robot = new(play, legs, who, 9); var once = play.Routes.All.First(r => r.Id == "once_round");
            play.Routes.Begin(once); Ride(play, robot, 900); double was = play.Routes.Last!.Seconds; bool none = play.Routes.Last.Won == 0; robot = new(play, legs, who with { Usual = 1 }, 9); play.Routes.Begin(once); bool ghost = play.Routes.Mine != null; Ride(play, robot, 900);
            Good($"a ghost of {RouteRide.Time(was)}, beaten by {play.Routes.Last!.Won:0.0} s", none && ghost && play.Routes.Last is { Record: true, Won: > 0, Medal: >= 2 } && play.Routes.Book.Bests.Count == 1);

            // the list
            var m = play.Menu; m.Open(); int at = m.At; m.Lean(0); m.Lean(1); m.Lean(1); m.Lean(0); Good("one lean turns one page", m.At == (at + 1) % m.List.Count); m.Press(Press.Back);
            Good("a locked route says why", play.Routes.Shut(play.Routes.All.First(r => r.Id == "grand_tour")).Length > 0 && !play.Routes.Begin(play.Routes.All.First(r => r.Id == "grand_tour")));
        }
        finally { foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f); }
    }
}
