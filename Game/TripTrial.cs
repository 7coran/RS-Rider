using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider trips [-foot] [-tell]`: trips of several stops are put together and ridden without a hand, and everything that may come between is made to.</summary>
public static class TripTrial
{
    public static int Run(string[] args)
    {
        bool good = true; Action<Say>[] all = [Stops, Bags, Hands, Story, Gone, Deeds, Early, Grown, Late, Aside, Passing]; var told = new string[all.Length];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i =>
        {
            var say = new Say(args); try { all[i](say); } catch (Exception e) when (!System.Diagnostics.Debugger.IsAttached) { say.Good(all[i].Method.Name + ": " + e, false); } told[i] = string.Join("\n", say.Lines); if (!say.Well) good = false;
        });
        foreach (string t in told) Console.WriteLine(t); Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }

    sealed class Say(string[] args)
    {
        public readonly List<string> Lines = []; public bool Well = true; public readonly string[] Args = args; KeyLegs _legs = new(); RobotFeet? _feet; public float Steer; Note? _seen;
        public void Good(string what, bool ok) { Well &= ok; Lines.Add((ok ? "ok     " : "WRONG  ") + what); }
        public Play Game(string? save = null) { _legs = new(); var p = Start.Game([.. Args, "-ftp", "200"], _legs, save); _feet = Args.Contains("-foot") ? new(p.Bike) : null; return p; }
        /// <summary>Legs that do what is asked and hands that do nothing.</summary>
        public bool Until(Play p, Func<bool> done, double minutes)
        {
            double end = p.Time + minutes * 60;
            while (!done() && p.Time < end)
            {
                var (e, from, to) = p.Unmoved(); (_legs.Effort, _legs.From, _legs.To) = (e, from, to); if (_feet == null) p.Bike.Steer(Steer); else _feet.Step(p.Time, _legs, Steer);
                p.Bike.Pump(p.Time); p.Step(1 / 60f);
                if (Args.Contains("-tell")) { if (p.Notes.LastOrDefault() is { } n && n != _seen) { _seen = n; Lines.Add($"   {(int)p.Time / 60,3}:{(int)p.Time % 60:00} {n.Text}"); } }
            }
            return done();
        }
        /// <summary>One moment with the legs and the brake on.</summary>
        public void Rest(Play p) { (_legs.Effort, _legs.From, _legs.To) = (0, 0, 0); p.Speed = 0; p.Bike.Pump(p.Time); p.Step(1 / 60f); }
    }
    static string Id(Play p, string kind, string what) => p.Roads.Spots.First(s => s.Kind == kind && s.What == what).Id;
    static string At(Play p) => $"at {p.Time / 60:0} min, stop {p.Tour.At + 1}, {p.Tour.Sign()}, {p.Game.Doing}";

    /// <summary>One of every kind, in order.</summary>
    static void Stops(Say s)
    {
        var p = s.Game(); var t = p.Tour; string route = p.Routes.All.Where(r => p.Routes.Open(r) && r.Riders == 0).MinBy(r => p.Routes.Lay(r).Length)!.Id;
        Stop[] all = [new(Id(p, "job", "mine"), Enough.Pieces, 4), new(Id(p, "foe", "rat"), Enough.Pieces, 2), new("node:" + p.Roads.Nodes[p.Roads.Start]), new(p.Roads.Spots.First(o => o.Kind == "talk").Id), new("route:" + route), new(Id(p, "job", "mine"), Enough.Minutes, 2), new(Id(p, "bank", ""))];
        t.Make(all, false); s.Good($"the way of the trip is known: {t.Metres():0} m", t.Metres() > 1000);
        for (int i = 0; i < all.Length; i++) { int at = i; double from = p.Time; var stop = all[i]; bool ok = s.Until(p, () => t.At > at || !t.On, 40); s.Good($"{t.Names(stop)}, {t.Long(stop)}: {(p.Time - from) / 60:0.0} min{(ok ? "" : ", " + At(p))}", ok); if (!ok) return; }
        s.Good("four pieces and two rats", p.Hero.Has("ore0") >= 4 && p.Hero.Killed.GetValueOrDefault("rat") >= 2); s.Good("the route was finished", p.Routes.Finishes(route) == 1); s.Good("what was dug lies in the bank", p.Hero.Bank.GetValueOrDefault("ore0") >= 4); s.Good("and it is over", !t.On);
    }

    /// <summary>Full bags go to the bank and the work goes on; round and round.</summary>
    static void Bags(Say s)
    {
        var p = s.Game(); var t = p.Tour; t.Make([new(Id(p, "job", "mine"), Enough.Pieces, 6), new(Id(p, "job", "smelt"), Enough.Full), new(Id(p, "bank", ""))], true);
        s.Until(p, () => t.Did >= 2, 30); while (p.Hero.Load + 3 < p.Hero.Room) Hero.Add(p.Hero.Bag, "log0", 1);
        s.Good("full bags are banked on the way", s.Until(p, () => p.Hero.Bank.GetValueOrDefault("log0") > 5, 30)); s.Good("and the same work goes on", s.Until(p, () => p.Game.Doing == Doing.Working && t.At == 0, 30));
        s.Good("smelting ends when nothing is left", s.Until(p, () => t.At == 2, 60)); s.Good("after the bank it begins again", s.Until(p, () => t.At == 0 && p.Game.Doing == Doing.Working, 30) && t.On); t.Stop(); s.Good("until somebody stops it", !t.On && p.Game.Doing == Doing.Riding);
    }

    /// <summary>A hand takes another way, clicks on something else, ends the work: each time the trip waits, and goes on.</summary>
    static void Hands(Say s)
    {
        var p = s.Game(); var t = p.Tour; var far = p.Roads.Spots.Where(o => o.Kind == "job" && o.What is "mine" or "chop").MaxBy(o => p.Far(o)[p.Riding.Node])!; string end = p.Roads.Nodes[Enumerable.Range(0, p.Roads.At.Length).MaxBy(n => p.Far(n)[p.Riding.Node] is < 1e6f and var d ? d : 0)]; t.Make([new("node:" + end), new(far.Id, Enough.Pieces, 5)], false);
        s.Until(p, () => false, 0.2); bool off = false; for (int i = 0; i < 24 && !off; i++) { s.Steer = i % 2 * 2 - 1; off = s.Until(p, () => t.Held, 0.35); } s.Steer = 0; s.Good("a hand to one side leaves the way, and it waits", off); if (!off) return;
        double from = p.Time; s.Good("after a quiet while it goes on", s.Until(p, () => !t.Held, 3)); s.Good($"not before {Trip():0} s", p.Time - from >= Trip() - 1); s.Good("and gets there", s.Until(p, () => p.Game.Doing == Doing.Working, 40));
        p.Bike.Press(Bike.Press.Back); s.Good("work ended by hand: it waits", s.Until(p, () => t.Held, 0.2)); p.Bike.Press(Bike.Press.Ok); if (!s.Until(p, () => !t.Held, 0.1)) t.GoOn(); s.Good("OK, and it is worked again", s.Until(p, () => p.Game.Doing == Doing.Working, 20));
        var rat = p.Roads.Spots.First(o => o.What == "rat"); p.Do(rat); s.Good("a click on a rat comes first", t.Held && s.Until(p, () => p.Hero.Killed.GetValueOrDefault("rat") > 0, 40)); s.Good("then the trip is ended as it was meant", s.Until(p, () => !t.On, 60));
        static float Trip() => Play.Trip.Calm;
    }

    /// <summary>A quest to its end, then what comes next, without a hand.</summary>
    static void Story(Say s)
    {
        var p = s.Game(); var q = p.Game.Journal.Offers.First(); p.Tour.Make([new("quest:" + q.Id), new("goals", Enough.Minutes, 20)], false);
        s.Good($"\"{q.Name}\" from the first word to the last" + (s.Until(p, () => p.Tour.At == 1, 60) ? $": {p.Time / 60:0} min" : ", " + At(p)), p.Game.Journal.Finished(q.Id)); int done = p.Hero.Quests.Count, points = p.Hero.Total;
        s.Good("twenty minutes of what comes next" + (s.Until(p, () => !p.Tour.On, 40) ? "" : ", " + At(p)), !p.Tour.On); s.Good($"levels {points} to {p.Hero.Total}, quests begun {done} to {p.Hero.Quests.Count}", p.Hero.Total > points || p.Hero.Quests.Count > done);
    }

    /// <summary>The game is shut in the middle, and the trip is still there. Trips that are ready are really possible.</summary>
    static void Gone(Say s)
    {
        string save = Path.Combine(Path.GetTempPath(), $"rider-trips-{Environment.ProcessId}.save");
        try
        {
            var p = s.Game(save); foreach (var r in p.Tour.Ready().ToArray()) s.Good($"ready: {r.Name}: {string.Join(", ", r.Stops.Select(a => $"{p.Tour.Names(a)} ({p.Tour.Long(a)})"))}", r.Stops.Length > 0);
            p.Tour.Make([new(Id(p, "job", "mine"), Enough.Pieces, 5), new(Id(p, "bank", ""))], true); s.Until(p, () => p.Tour.Did >= 2, 40); p.Keep();
            var again = s.Game(save); var t = again.Tour; s.Good($"it waits after a new start, {t.Did} of 5 done", t is { On: true, Held: true, Did: >= 2, Round: true } && t.Stops.Count == 2); s.Good("and goes on by itself", s.Until(again, () => t.At == 1, 40));
            for (int i = 0; i < 3; i++) t.Longer(0, 1); t.Up(1); t.Take(0); s.Good("stops can be moved, changed and taken out", t.Stops.Count == 1); t.Clear(); s.Good("and all of them", !t.On && t.Stops.Count == 0);
        }
        finally { foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f); }
    }

    /// <summary>What a new rider is offered: each is begun, and what it promised happens.</summary>
    static void Deeds(Say s) => Every(s, "new", _ => { });
    /// <summary>After the first evening.</summary>
    static void Early(Say s) => Every(s, "early", p => { var h = p.Hero; foreach (var skill in Enum.GetValues<Skill>()) h.Points[(int)skill] = Levels.Total(Math.Max(14, h[skill])); h.Seals = 1; foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) h.Wear(new(slot, 1, Style.Melee)); h.Bank["raw0"] = 30; h.Bank["seed0"] = 2; });
    /// <summary>The same for somebody halfway, with ripe beds, ore in the bank and a contract.</summary>
    static void Grown(Say s) => Every(s, "halfway", p =>
    {
        var h = p.Hero; foreach (var skill in Enum.GetValues<Skill>()) h.Points[(int)skill] = Levels.Total(skill is Skill.Mining or Skill.Attack or Skill.Strength or Skill.Defence or Skill.Hitpoints ? 34 : 24); h.Seals = 2; h.WearBest();
        h.Bank["ore0"] = 60; h.Bank["seed0"] = 5; foreach (var bed in p.Roads.Spots.Where(o => o.Kind == "patch").Take(2)) h.Patches[bed.What] = new(0, Farm.Needs(0) + 1); var c = Bounty.Fit(h).First(f => p.Roads.Spots.Any(o => o.Kind == "foe" && o.What == f.Id)); (h.Contract, h.ContractLeft) = (c.Id, 2); p.Fresh();
    });
    /// <summary>And for somebody far on, without a contract.</summary>
    static void Late(Say s) => Every(s, "far on", p => { var h = p.Hero; foreach (var skill in Enum.GetValues<Skill>()) h.Points[(int)skill] = Levels.Total(62); h.Seals = 5; foreach (var slot in Enum.GetValues<Slot>()) h.Wear(new(slot, 5, Style.Melee)); });
    static void Every(Say s, string who, Action<Play> with)
    {
        Play One() { var p = s.Game(); with(p); s.Until(p, () => false, 0.05); return p; }
        var first = One(); var all = first.QuickDeeds(); foreach (var d in all) s.Lines.Add($"   {who}: {d.Name} | {d.Line} | {d.Icon} | {d.More} | {d.Worth}: {d.Why}"); s.Good($"{who}: {all.Length} things to do", all.Length is >= 4 and <= 6); s.Good("each with a name of its own, in short lines", all.Select(d => d.Name).Distinct().Count() == all.Length && all.All(d => d.Line.Length <= 48 && d.Name != "" && d.Line.Contains(" min") | d.Line.EndsWith(" h")));
        var look = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "look", "osrs", "icons.txt")) + File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "look", "osrs", "items.txt")); s.Good("and a picture that there is", all.All(d => System.Text.RegularExpressions.Regex.IsMatch(look, $@"(^|\s){d.Icon}\s")));
        for (int i = 0; i < all.Length; i++)
        {
            var p = One(); var d = p.QuickDeeds()[i]; bool tale = d.Stops is [{ Quest: not "" }]; string id = tale ? d.Stops[0].Quest : ""; d.Go(); s.Good($"\"{d.Name}\" is under way", p.Tour.Goes);
            double from = p.Time; bool done = s.Until(p, () => !p.Tour.On, tale ? 90 : 60); string sorry = string.Join("; ", p.Notes.TakeLast(3).Select(n => n.Text));
            s.Good($"and done after {(p.Time - from) / 60:0.0} min ({d.Line}){(done ? "" : $", {At(p)}: {sorry}")}", done && (!tale || p.Game.Journal.Finished(id)) && (d.Stops is not [.., { At: Play.Trip.Contract }] || p.Hero.Contract == null) && d.Stops.All(o => o.Until != Enough.Level || p.Hero.Total > first.Hero.Total)); s.Good("without a word that it can't be", !p.Chat.Any(t => t.Text.Contains("You need a") || t.Text.Contains("something is missing") || t.Text.Contains("Nothing interesting")));
        }
        int n = 0; foreach (var stops in first.Surprises()) { var p = One(); p.Tour.Errand(stops); n++; string name = p.Tour.Names(stops[0]); s.Good($"surprise {n}, {name}: {(s.Until(p, () => !p.Tour.On, 60) ? "done" : At(p))}", !p.Tour.On); }
    }

    /// <summary>A quick thing in the middle of the rider's own trip: that comes back and goes on where it was, also after the game was shut.</summary>
    static void Aside(Say s)
    {
        string save = Path.Combine(Path.GetTempPath(), $"rider-aside-{Environment.ProcessId}.save");
        try
        {
            var p = s.Game(save); var t = p.Tour; t.Make([new(Id(p, "job", "mine"), Enough.Pieces, 4), new(Id(p, "bank", ""))], true); s.Until(p, () => t.Did >= 2, 40); int did = t.Did;
            t.Errand([new(Id(p, "foe", "rat"), Enough.Pieces, 1)]); s.Good("a quick thing comes first", t is { Quick: true, Goes: true, Stops.Count: 1 }); t.Errand([new(Id(p, "foe", "rat"), Enough.Pieces, 2)]); p.Keep();
            var again = s.Game(save); t = again.Tour; s.Good("it is still there after a new start", t is { Quick: true, Held: true, Stops.Count: 1 }); s.Good("and is done", s.Until(again, () => !t.Quick, 40) && again.Hero.Killed.GetValueOrDefault("rat") >= 1);
            s.Good("then the own trip lies there again", t is { Held: true, Round: true, Stops.Count: 2 } && t.Did == did); s.Good("and goes on by itself", s.Until(again, () => t.At == 1, 40)); t.Errand([new(Id(again, "foe", "rat"))]); t.Stop(); s.Good("stopping the quick thing doesn't stop the trip", t is { Quick: false, On: true, Stops.Count: 2 });
        }
        finally { foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f); }
    }

    /// <summary>Whoever is led somewhere presses OK at every place on the way, and still gets there.</summary>
    static void Passing(Say s)
    {
        foreach (string how in new[] { "a click", "a trip", "a route" })
        {
            var p = s.Game(); var to = p.Roads.Spots.Where(o => o.Kind == "job" && o.What == "chop").MaxBy(o => p.Far(o)[p.Riding.Node])!; if (how == "a click") p.Do(to); else if (how == "a trip") p.Tour.Make([new(to.Id, Enough.Pieces, 2)], false); else p.Routes.Begin(p.Routes.All.First(r => p.Routes.Open(r) && r.Riders == 0));
            string wrong = ""; int passed = 0; Spot? last = null; double pressed = 0;
            s.Until(p, () =>
            {
                if (p.Here is { } h && h != last) { last = h; if (h != to && h.Kind != "bank") passed++; } if (p.Speed > 2 && p.Time - pressed > 0.5) { pressed = p.Time; if (p.Routes.Now == RouteRide.Stage.None || p.Offer?.StartsWith("Detour") != true) p.Bike.Press(Bike.Press.Ok); }
                if (p.Bench is { } b && b != to) wrong = b.Say; return wrong != "" || p.Game.Doing == Doing.Working && p.Here == to || how == "a route" && p.Routes.Last != null;
            }, 40);
            s.Good($"led by {how}, OK all the way past {passed} places: {(wrong == "" ? "nothing in between" : "began " + wrong)}", wrong == "" && passed > 1);
        }
        var q = s.Game(); var far = q.Roads.Spots.Where(o => o.Kind == "job" && o.What == "chop").MaxBy(o => q.Far(o)[q.Riding.Node])!; q.Do(far); s.Until(q, () => q.Speed > 3, 1);
        // whoever stops at something on the way means it
        bool near = s.Until(q, () => q.Roads.Spots.Any(o => o.Kind is "talk" or "job" && o != far && System.Numerics.Vector3.Distance(o.At, q.Riding.At) < o.Reach * 0.4f), 5); double end = q.Time + 12; while (near && q.Time < end && q.Offer == null) { q.Bike.Steer(0); s.Rest(q); } s.Good("standing still for a moment is asking for it: " + q.Offer, near && q.Offer != null);
    }
}
