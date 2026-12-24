using System.Numerics;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider just [-foot] [-tell]`: the door "Just ride". An hour without a hand at the bars, hands that go their own way, changing over in the middle of everything, and the suggestions of the first page.</summary>
public static class JustTrial
{
    public static int Run(string[] args)
    {
        bool good = true; Action<Say>[] all = [Free, Free, Free, Hands, Doors, Rides, Keys, Raced, Waits, Busy]; var told = new string[all.Length];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i =>
        {
            var say = new Say(args, i); try { all[i](say); } catch (Exception e) when (!System.Diagnostics.Debugger.IsAttached) { say.Good(all[i].Method.Name + ": " + e, false); } told[i] = string.Join("\n", say.Lines); if (!say.Well) good = false;
        });
        foreach (string t in told) Console.WriteLine(t); Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }

    sealed class Say(string[] args, int seed)
    {
        public readonly List<string> Lines = []; public bool Well = true; public readonly int Seed = seed; public bool Tells => args.Contains("-tell"); KeyLegs _legs = new(); RobotFeet? _feet; public float Steer, Effort = 0.7f; public bool ByKeys;
        public void Good(string what, bool ok) { Well &= ok; Lines.Add((ok ? "ok     " : "WRONG  ") + what); }
        public Play Game(int agility = 0, int seals = 0) { var (p, legs) = RouteTrial.Game(args, new("just", 200, 75, 0.7f, 1), agility, seals); _legs = legs; p.Hero.Metres = Seed * 1000; _feet = args.Contains("-foot") && !ByKeys ? new(p.Bike) : null; p.ByKeys = ByKeys; return p; }
        public void Step(Play p)
        {
            var (e, from, to) = ByKeys ? p.Unmoved() : (Effort, 0, 0); (_legs.Effort, _legs.From, _legs.To) = (e, from, to); if (_feet == null) p.Bike.Steer(Steer); else _feet.Step(p.Time, _legs, Steer); p.Bike.Pump(p.Time); p.Step(1 / 60f);
        }
        public bool Until(Play p, Func<bool> done, double seconds) { double end = p.Time + seconds; while (!done() && p.Time < end) Step(p); return done(); }
        public void Go(Play p, double seconds) => Until(p, () => false, seconds);
    }
    static bool Still(Play p) => p.Game.Doing == Doing.Riding && p.Offer == null && p.Said == null && p.Choices.Length == 0 && p.Grown == null && p.Goal == null && p.GoalName == "" && p.Called == null && p.Finished == null;

    /// <summary>An hour of nothing but riding.</summary>
    static void Free(Say s)
    {
        var p = s.Game(); s.Go(p, 1); p.JustRide(); int lines = p.Chat.Count; double began = p.Time; bool rolled = s.Until(p, () => p.Sum().Metres > 30, 12); s.Good($"thirty metres after {p.Time - began:0.0} s without a hand", rolled);
        double[] last = new double[p.Roads.All.Length]; Array.Fill(last, -1e9); double me = 0, soon = 0, wild = 0, steep = 0, down = 0, stood = 0, was = p.Sum().Metres, from = p.Hero.Points[(int)Skill.Agility]; int[] knew = [.. Enum.GetValues<Skill>().Select(k => p.Hero[k])]; int road = p.Riding.Road; bool ahead = p.Riding.Forward, quiet = true; string loud = ""; int back = 0; float most = 0; var ways = new HashSet<(int, int)>();
        while (p.Time < began + 3600)
        {
            // as people ride: up a hill with a push, now and then a tempo that is held, and a sprint
            double t = p.Time - began; s.Effort = t % 420 is > 380 and < 396 ? 1.35f : t % 1500 is > 700 and < 1200 ? 0.86f : p.Routes.Slope > 0.015f ? 0.78f : 0.66f;
            s.Step(p); double m = p.Sum().Metres, d = m - was; was = m; me += d; if (p.Speed < 0.5f) stood += 1 / 60.0;
            if (p.Riding.Road != road) { if (s.Tells) s.Lines.Add($"   {me,6:0} {p.Riding.Sign(new(road, ahead, 0))}"); last[road] = me; ways.Add((road, p.Riding.Road)); (road, ahead) = (p.Riding.Road, p.Riding.Forward); if (me - last[road] < 800) soon += p.Roads.All[road].Length / Play.Pace; }
            else if (p.Riding.Forward != ahead) { back++; ahead = p.Riding.Forward; }
            if (p.Roads.Wild(p.Riding.At)) wild += d; float slope = p.Routes.Slope; most = MathF.Max(most, slope); if (slope > 0.015f) steep += d; else if (slope < -0.015f) down += d; if (!Still(p) && quiet) (quiet, loud) = (false, $"{p.Game.Doing} {p.Offer} {p.Said} {p.Grown} {p.GoalName} at {p.Time:0}");
        }
        double used = p.Roads.All.Where((_, i) => last[i] > -1).Sum(r => r.Length) / p.Roads.All.Sum(r => r.Length); var sum = p.Sum();
        s.Good($"an hour is {me / 1000:0.0} km, {sum.Climb:0} m up, {sum.Watts:0} W; never stood still", me > (p.Now.OnFoot ? 5000 : 15000) && stood < 1); s.Good($"{used:P0} of all roads used, {ways.Count} different corners", used > 0.75);
        s.Good($"{soon / me:P1} on a road ridden less than 800 m ago", soon / me < (p.Roads.All.Length < 60 ? 0.07 : 0.04)); s.Good($"{wild / me:P0} in the Wilderness", wild / me is > 0.2 and < 0.6); s.Good($"{steep / me:P0} uphill, {down / me:P0} downhill, never steeper than {most:P0}", steep / me is > 0.12 and < 0.52 && most < 0.1f);
        s.Good($"turned round in the road {back} times", back == 0); s.Good("nobody wanted anything " + loud, quiet); s.Good($"no word in the chat{string.Join("; ", p.Chat.Skip(lines).Select(l => " " + l.Text))}", p.Chat.Count == lines);
        double got = p.Hero.Points[(int)Skill.Agility] - from; s.Good($"{got:N0} Agility experience came in quietly, {sum.Levels.Length} levels", got > 100 && sum.Levels.Length > 0); Skill[] taught = [Skill.Strength, Skill.Hitpoints, Skill.Defence, Skill.Attack];
        s.Good($"how it was ridden taught {string.Join(", ", taught.Select(k => $"{k} {knew[(int)k]} to {p.Hero[k]}"))}", taught.All(k => p.Hero[k] > knew[(int)k] && p.Hero[k] < knew[(int)k] + 12) && taught.Count(k => p.Hero[k] > knew[(int)k] + 1) >= 3); s.Good("every level is there to be shown, and every skill on the card", taught.Append(Skill.Agility).All(k => sum.Learnt.Any(l => l.Skill == k) && sum.Levels.Count(l => l.Skill == k) == p.Hero[k] - knew[(int)k] && sum.Levels.Last(l => l.Skill == k).Level == p.Hero[k])); s.Effort = 0.7f; p.Adventure(); s.Good("and is told at the end: " + p.Chat[^1].Text, p.Card != null && p.Chat.Count > lines && taught.All(k => p.Chat.Skip(lines).Any(l => l.Text.Contains($"{k} experience") || l.Text.Contains($" {k}"))));
    }

    /// <summary>Races by keyboard: the clock and the table tell the same time, a walk doesn't win, and Shift held to the end has company at the finish.</summary>
    static void Raced(Say s)
    {
        s.ByKeys = true; var races = s.Game(60, 3) is var first ? first.Routes.All.Where(r => first.Routes.Open(r) && r.Riders > 0).OrderBy(r => r.Km).Take(3).Select(r => r.Id).ToArray() : []; int won = 0; s.Good($"{races.Length} races to try", races.Length > 0);
        foreach (string id in races) foreach (bool runs in new[] { false, true })
        {
            var p = s.Game(60, 3); s.Go(p, 1); p.JustRide(); p.Runs = runs; p.Routes.Begin(p.Routes.All.First(r => r.Id == id)); bool there = s.Until(p, () => p.Routes.Last != null, 5400); if (!there) { s.Good($"{id} {(runs ? "running" : "walking")}: the finish", false); continue; }
            var l = p.Routes.Last!; double mine = l.Table.First(t => t.You).Seconds, best = l.Table.First(t => !t.You).Seconds; if (l.Place == 1) won++;
            s.Good($"{id} {(runs ? "with Shift" : "at a walk")}: place {l.Place} of {l.Table.Count}, {RouteRide.Time(mine)}, the best of the others {RouteRide.Time(best)}, the clock {RouteRide.Time(l.Seconds)}", Math.Abs(mine - l.Seconds) < 1 && (runs ? mine / best is > 0.9 and < 1.06 : l.Place == l.Table.Count));
        }
        s.Good($"won {won} of {races.Length * 2}", won is > 0 && won < races.Length); s.ByKeys = false;
    }

    /// <summary>Hands that take another way every now and then: the bike goes where they want and finds on from there.</summary>
    static void Hands(Say s)
    {
        var p = s.Game(); p.JustRide(); int took = 0, wanted = 0; bool on = true; var dice = new Random(4);
        for (int i = 0; i < 60; i++)
        {
            s.Steer = 0; s.Until(p, () => p.Riding.ToNext is < 30 and > 8 && p.Riding.Ways().Length > 1, 60); int side = dice.Next(2) * 2 - 1; var ways = p.Riding.Ways(); var to = side < 0 ? ways[0] : ways[^1]; int road = p.Riding.Road; wanted++;
            s.Steer = side; s.Until(p, () => p.Riding.Road != road, 20); if ((p.Riding.Road, p.Riding.Forward) == (to.Road, to.Forward)) took++; s.Steer = 0; s.Go(p, 1); on &= p.Free.Way.Count > 1 && p.Free.Way[0] == p.Riding.Road * 2 + (p.Riding.Forward ? 0 : 1) && p.Speed > 1;
        }
        s.Good($"{took} of {wanted} turns by hand taken", took >= wanted * 0.85f); s.Good("and each time the ride went on from there", on);
        p.Bike.Press(Press.Down); s.Go(p, 2); s.Good("turned round, and on", p.Speed > 1 && p.Free.Way.Count > 1); var far = p.Roads.At[Enumerable.Range(0, p.Roads.At.Length).MaxBy(n => Vector3.Distance(p.Roads.At[n], p.Riding.At))];
        p.Lead(far); s.Good("a click on the map leads there", s.Until(p, () => p.Wish == null, 600) && Vector3.Distance(p.Riding.At, far) < 25); s.Go(p, 20); s.Good("and then it goes on by itself", p.Speed > 1 && p.JustRiding && Still(p));
    }

    /// <summary>Through the doors in the middle of everything.</summary>
    static void Doors(Say s)
    {
        var p = s.Game(60, 3); int told = 0; p.Doors = () => told++;
        void Both(string what)
        {
            float speed = p.Speed; p.Change(); s.Go(p, 0.5); bool quiet = p.JustRiding && Still(p), goes = p.Speed >= MathF.Min(speed, 1) - 0.5f && p.Speed > 1; s.Go(p, 25); quiet &= Still(p); goes &= p.Speed > 1; float before = p.Speed; p.Change(); s.Go(p, 0.3); s.Good($"{what}: over to the ride and back, from {speed:0.0} m/s to {before:0.0} and {p.Speed:0.0}", quiet && goes && !p.JustRiding && p.Speed > before - 1.5f);
        }
        s.Go(p, 8); Both("on the way"); p.Game.Begin(Foes.List.First(f => f.Boss)); s.Go(p, 1); s.Good("in a fight", p.Game.Doing == Doing.Fighting); Both("out of a fight"); p.Game.Begin(Jobs.List.First(j => j.Id.StartsWith("mine"))); s.Go(p, 3); s.Good("at work", p.Game.Doing == Doing.Working); Both("away from work");
        // somebody in the middle of a sentence
        var who = p.Roads.Spots.First(o => o.Kind == "talk" && p.Game.Journal.Offers.Any(q => q.Giver == o.What)); p.Do(who); s.Until(p, () => p.Said != null, 900); var line = p.Said; p.Change(); s.Go(p, 60); s.Good("a talk waits", p.Said == null && Still(p)); p.Change(); s.Good($"and goes on at the same word: {line?.Says}", line != null && p.Said == line);
        while (p.Said != null || p.Choices.Length > 0) { p.Bike.Press(Press.Ok); s.Go(p, 0.1); }
        // a route stays the same route, with its clock
        var r = p.Routes.All.Where(r => p.Routes.Open(r) && r.Riders == 0).MaxBy(r => r.Parts.Count(q => q.What == Lies.Foe) * 100 - r.Km)!; p.JustRide(); p.Routes.Begin(r); s.Go(p, 3); s.Good($"{r.Name} begins at once", p.Routes.Now == RouteRide.Stage.On && p.Routes.Metres < 60);
        bool calm = true; double end = p.Time + 4000; int doors = 0; p.Routes.Last = null; while (p.Routes.Last == null && p.Time < end) { s.Step(p); calm &= p.Game.Doing == Doing.Riding; if (doors == 0 && p.Routes.Metres > 300) { doors++; p.Change(); s.Go(p, 2); p.Change(); } }
        s.Good($"its {r.Parts.Count(q => q.What == Lies.Foe)} foes leave the rider alone", calm); s.Good($"finished, with its time, {p.Routes.Last?.Seconds:0} s", p.Routes.Last is { Clean: true }); s.Go(p, 20); s.Good("and the ride goes on without it", p.JustRiding && p.Speed > 1 && p.Routes.Now == RouteRide.Stage.None);
        s.Good($"every door was told: {told}", told == 11); s.Until(p, () => p.Game.Depth > 10, 900); p.Change(); s.Good("the Wilderness bites again in the adventure", s.Until(p, () => { if (p.Wish == null) p.Lead(p.Roads.At.Where(a => p.Roads.Wild(a)).MaxBy(a => Vector3.Distance(a, p.Riding.At))); return p.Game.Doing == Doing.Hunted; }, 3000));
    }

    /// <summary>What the first page suggests, and that each of it begins at once.</summary>
    static void Rides(Say s)
    {
        foreach (var (agility, seals) in new[] { (0, 0), (90, 8) })
        {
            var p = s.Game(agility, seals); s.Go(p, 1); var all = p.QuickRides(); s.Good($"{all.Length} suggestions: {string.Join(" | ", all.Select(q => $"{q.Name}, {q.Line}"))}", all.Length is >= 3 and <= 4 && all.All(q => q.Name.Length <= 38) && all.All(q => q.Line.Length <= 48) && all.Select(q => q.Name).Distinct().Count() == all.Length);
            foreach (var q in all) { q.Go(); bool on = s.Until(p, () => p.Routes.Now == RouteRide.Stage.On, 4); s.Good($"{q.Name} begins within {4} s", on && p.JustRiding && p.Speed > 1); s.Go(p, 25); }
            var r = p.Routes.All.First(r => p.Routes.Open(r) && r.Riders == 0 && r.Km > 1); p.Routes.Begin(r); s.Until(p, () => p.Routes.Metres > 400, 400); float at = p.Routes.Metres; p.Routes.Leave(); s.Go(p, 30); var left = p.QuickRides()[0]; s.Good($"the one left at {at:0} m comes first: {left.Name}, {left.Line}", left.Name == r.Name && left.Line.StartsWith("Go on")); left.Go(); s.Go(p, 3); s.Good($"and goes on at {p.Routes.Metres:0} m", p.Routes.Now == RouteRide.Stage.On && p.Routes.Metres >= at && p.Routes.Metres < at + 60);
        }
    }

    /// <summary>Without legs it goes by itself just the same, only slowly.</summary>
    static void Keys(Say s)
    {
        s.ByKeys = true; var p = s.Game(); p.JustRide(); s.Go(p, 120); double m = p.Sum().Metres; s.Good($"by keyboard {m:0} m in two minutes, untouched", m > 60 && Still(p)); s.Go(p, 1200); s.Good($"and learns, slowly: {string.Join(", ", p.Sum().Learnt.Select(l => $"{l.Points} {l.Skill}"))}", p.Sum().Learnt is { Length: >= 3 } l && l.Any(k => k.Skill == Skill.Defence)); foreach (var q in p.QuickRides()) s.Lines.Add($"       {q.Name}, {q.Line}");
    }

    /// <summary>What was going on is neither done twice nor forgotten.</summary>
    static void Waits(Say s)
    {
        var p = s.Game(60, 3); s.Go(p, 1); var r = p.Routes.All.Where(r => p.Routes.Open(r) && r.Riders == 0 && r.Km > 1).MinBy(r => r.Km)!; int before = p.Routes.Finishes(r.Id);
        p.Tour.Make([new("route:" + r.Id), new(p.Roads.Spots.First(o => o.Kind == "bank").Id)], false); s.Until(p, () => p.Routes.Now == RouteRide.Stage.On && p.Routes.Metres > 200, 600); p.Change(); s.Go(p, 5); p.Change(); s.Go(p, 1); s.Good("a trip whose route went on goes on with it", p.Tour.Goes && p.Routes.Metres > 200);
        p.Change(); s.Until(p, () => p.Routes.Now == RouteRide.Stage.None, 2000); s.Go(p, 5); p.Change(); s.Go(p, 3); s.Good($"finished while just riding, it counts, and the trip is at stop {p.Tour.At + 1}", p.Tour.On && p.Tour.At == 1 && p.Routes.Finishes(r.Id) == before + 1 && p.Routes.Now == RouteRide.Stage.None);
        p.Tour.Clear(); p.JustRide(); p.Tour.Make([new(p.Roads.Spots.First(o => o.Kind == "bank").Id)], false); s.Good("a trip that is started leaves the quiet ride", !p.JustRiding && p.Tour.Goes); p.Tour.Clear();
        // the day's route stays it when others open, and nothing stands twice on the first page
        var (b, _) = RouteTrial.Game([], new("just", 200, 75, 0.7f, 1), 1, 0); bool same = true, twice = false; for (int day = 0; day < 20; day++) { b.Routes.Book.Day = -1; b.Hero.Points[(int)Skill.Agility] = 0; b.Hero.Seals = 0; string? now = b.Routes.Today?.Id; for (int level = 5; level <= 99; level += 10) { b.Hero.Points[(int)Skill.Agility] = Levels.Total(level); same &= b.Routes.Today?.Id == now; } if (now != null) b.Routes.Book.Waits = new(now, 0.5f, 0, 60, 0, false); twice |= b.QuickRides().GroupBy(q => q.Name).Any(g => g.Count() > 1); }
        s.Good("today's route stays the same when others open", same); s.Good("and stands only once on the first page, also when it waits", !twice);
        p.JustRide(); p.Menu.Open(); p.Change(); s.Good("the list of routes closes with the door", !p.Menu.Shown);
        p.Anew(); s.Go(p, 60); float even = p.Sum().Watts; p.Game.Begin(Jobs.List.First(j => j.Id.StartsWith("mine"))); s.Go(p, 120); p.Game.Leave(); s.Go(p, 30); s.Good($"{even:0} W on the road, {p.Sum().Watts:0} W with work in between", MathF.Abs(p.Sum().Watts - even) < even * 0.15f);
    }

    /// <summary>A hand that is busy with something else chooses no road.</summary>
    static void Busy(Say s)
    {
        var p = s.Game(60, 3); int wrong = 0, tried = 0; s.Go(p, 5);
        for (int i = 0; i < 12; i++)
        {
            s.Steer = 0; s.Until(p, () => p.Riding.ToNext is < 25 and > 15 && p.Riding.Ways().Length > 1 && p.Game.Doing == Doing.Riding, 120); p.Menu.Open(); s.Steer = i % 2 * 2 - 1; s.Go(p, 0.3); p.Menu.Close(); int road = p.Riding.Road; tried++; s.Until(p, () => p.Riding.Road != road || p.Riding.Picked, 10); if (p.Riding.Picked) wrong++; s.Steer = 0; s.Go(p, 2);
        }
        s.Good($"a lean in a window took {wrong} of {tried} roads", wrong == 0); wrong = tried = 0; bool sure = true;
        foreach (var r in p.Routes.All.Where(r => p.Routes.Open(r) && r.Riders == 0 && r.Km > 2).Take(4))
        {
            p.JustRide(); p.Routes.Begin(r); for (int i = 0; i < 4; i++)
            {
                s.Steer = 0; s.Until(p, () => p.Riding.ToNext is < 30 and > 20 && p.Riding.Ways().Length > 1, 60); var ways = p.Riding.Ways(); if (p.Riding.Next.Road == ways[0].Road) { p.Riding.Pick(ways[^1]); } else p.Riding.Pick(ways[0]); var to = p.Riding.Next; s.Step(p); to = p.Riding.Next; int road = p.Riding.Road; s.Until(p, () => p.Riding.Road != road, 30); sure &= p.Riding.Road == to.Road; break;
            }
            p.Routes.Leave();
        }
        s.Good("a sign clicked early on a route is taken", sure); p.Adventure(); s.Go(p, 5);
        s.Until(p, () => p.Riding.ToNext is < 40 and > 15 && p.Riding.Ways().Length > 1 && p.Game.Doing == Doing.Riding, 200); p.Game.Begin(Foes.List.First(f => f.Boss)); bool chose = false; for (int i = 0; i < 20 && p.Game.Fight != null; i++) { s.Steer = i % 2 * 2 - 1; s.Go(p, 1); chose |= p.Riding.Picked; } s.Good("getting out of the way of a blow chooses no road", !chose);
    }
}
