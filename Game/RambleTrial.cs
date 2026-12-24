using System.Diagnostics;
using System.Numerics;
using Rider.Rules;

namespace Rider.Game;

/// <summary>`Rider ramble`: somebody with W, A, S and D goes everywhere, into every wall and corner, and nothing of the ride may break by it: they never stand in a wall or jump, talks, work and fights begin where they are, and a click, a route or a spell brings them back to the roads.</summary>
static class RambleTrial
{
    [Verb("ramble")]
    public static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        string save = Path.Combine(Path.GetTempPath(), $"ramble-{Environment.ProcessId}.save"); var legs = new KeyLegs(); var p = Start.Game(args, legs, save); var walk = Walk.Of("gielinor")!; var dice = new Random(5);
        p.Guided = false; p.KeysFree = true; Vector2 keys = default; float turns = 0, most = 0, least = 9, quickest = 0; double slow = 0, all = 0; int n = 0; const float dt = 1 / 60f; Vector3 was = p.Riding.At; bool jumps = false;
        void Step()
        {
            p.ByKeys = true; p.RambleKeys(keys, turns * dt, 0, dt); (legs.Alone, legs.From, legs.To) = p.Unmoved(); legs.Effort = 0; p.Bike.Pump(p.Time); bool free = p.Rambles; long t = Stopwatch.GetTimestamp(); p.Step(dt); double took = Stopwatch.GetElapsedTime(t).TotalSeconds; if (n++ > 200) { slow = Math.Max(slow, took); all += took; }
            var at = p.Riding.At; float far = Vector3.Distance(at with { Y = 0 }, was with { Y = 0 }); if (free && p.Rambles) { most = MathF.Max(most, far); least = MathF.Min(least, walk.Room(at.X, at.Z)); quickest = MathF.Max(quickest, far / dt); } jumps |= free && p.Rambles && far > 0.2f; was = at;
        }
        void Go(double s) { for (double end = p.Time + s; p.Time < end;) Step(); }
        bool Until(Func<bool> done, double s) { for (double end = p.Time + s; !done() && p.Time < end;) Step(); return done(); }
        // straight to a place through whatever lies between: along a wall it feels its way to one side
        bool To(Vector3 to, float near, double s)
        {
            float aside = 0; double stuck = 0; var from = p.Riding.At; for (double end = p.Time + s; p.Time < end && Vector3.Distance(p.Riding.At with { Y = 0 }, to with { Y = 0 }) > near;) { var way = to - p.Riding.At; p.EyeYaw = MathF.Atan2(way.X, way.Z) + aside; keys = new(0, 1); Step(); if ((stuck += dt) > 1) { if (Vector3.Distance(from, p.Riding.At) < 2) aside = (float)(dice.NextDouble() * 5 - 2.5); else if (dice.Next(3) == 0) aside = 0; from = p.Riding.At; stuck = 0; } }
            keys = default; Go(0.5); return Vector3.Distance(p.Riding.At with { Y = 0 }, to with { Y = 0 }) <= near + 0.1f;
        }

        Go(1); Good("nobody walks before a key is held", !p.Rambles); keys = new(0, 1); Step(); Good("W walks freely at once", p.Rambles); Go(3); float v = p.Speed * p.Swift; Good($"about as fast as a ride ({v:0.0} m/s)", v is > 5 and < 9);
        var before = p.Riding.At; float yaw = p.EyeYaw; keys = new(1, 0); Go(0.4); var went = p.Riding.At - before; Good("D goes to the right of the picture", Vector3.Dot(Vector3.Normalize(went), new(MathF.Cos(yaw), 0, -MathF.Sin(yaw))) > 0.6f); keys = default; Go(0.6); Good("and letting go stands still", p.Speed < 0.05f); before = p.Riding.At; Go(6); Good("for as long as nothing is held", Vector3.Distance(before, p.Riding.At) < 0.01f && p.Rambles);
        p.Runs = true; keys = new(0, 1); Go(2); Good($"Shift runs ({p.Speed * p.Swift:0.0} m/s)", p.Speed * p.Swift > v * 1.2f || p.Speed < 1); p.Runs = false;

        // a quarter of an hour into everything
        var seen = new HashSet<(int, int)>(); double away = 0; (most, least) = (0, 9); jumps = false;
        for (int i = 0; i < 450; i++) { if (dice.Next(4) == 0) keys = Vector2.Normalize(new(dice.Next(-1, 2) + 0.01f, dice.Next(-1, 2) + 0.02f)); else keys = new(0, 1); turns = dice.Next(3) == 0 ? (float)(dice.NextDouble() * 4 - 2) : 0; p.Runs = dice.Next(3) == 0; Go(2); seen.Add(((int)p.Riding.At.X / 5, (int)p.Riding.At.Z / 5)); var (on, metres) = (p.Riding.Road, p.Riding.Along); away = Math.Max(away, Vector3.Distance(p.Roads.All[on].Where(metres).At, p.Riding.At)); if (p.Choices.Length > 0) p.Choose(0); if (!p.Rambles) { if (p.Game.Doing == Doing.Hunted) p.Game.Calm(); } }
        turns = 0; keys = default; p.Runs = false; Good($"never in a wall ({least:0.00} m of room at the least), in {seen.Count} places, up to {away:0} m off the roads", least > 0 && seen.Count > 60 && away > 8); Good($"and never a jump ({most * 100:0.0} cm in a frame at the most)", !jumps); Console.WriteLine($"       a step takes {all / n * 1e6:0} microseconds, {slow * 1000:0.0} ms the longest");

        // a click leads back to the road and there
        p.Game.Calm(); p.Lead(p.Roads.At[p.Roads.Start]); Step(); Good("a click ends it", !p.Rambles); Good("and leads back to a road", Until(() => !p.Riding.Stray, 60)); Good("and all the way", Until(() => p.Wish == null, 600));
        var cook = p.Roads.Spots.First(s => s.Kind == "talk" && p.Game.Journal.Offers.Any(q => q.Giver == s.What)); p.Lead(cook.At); Until(() => Vector3.Distance(p.Riding.At, cook.At) < 40, 900); keys = new(0, 1); Step(); Good("W takes over on the way", p.Rambles && p.Wish == null);
        Good($"on foot up to {cook.What}", To(cook.At, 3, 180)); p.Bike.Press(Bike.Press.Ok); int quests = p.Hero.Quests.Count; Good("Enter talks, and a quest begins", Until(() => p.Hero.Quests.Count > quests, 3) && p.Said != null); before = p.Riding.At; for (int i = 0; i < 60; i++) { if (p.Said != null) p.Next(); if (p.Choices.Length > 0) p.Choose(0); Go(0.3); } Good("standing where they are all the while", Vector3.Distance(before, p.Riding.At) < 0.1f && p.Rambles);
        // a fight and some work
        void Near(Spot s) { p.Game.Calm(); p.Lead(s.At); Until(() => Vector3.Distance(p.Riding.At, s.At) < 25 || p.Wish == null, 900); keys = new(0, 1); Step(); keys = default; To(s.At, 5, 180); }
        var rat = p.Roads.Spots.First(s => s.What == "rat"); Near(rat); Good($"a rat offers itself: {p.Offer}", p.Offer != null); before = p.Riding.At; p.Go(); Good("the fight begins", Until(() => p.Game.Fight != null, 3)); Good("and is won on the spot", Until(() => p.Hero.Killed.GetValueOrDefault("rat") > 0, 400) && Vector3.Distance(before, p.Riding.At) < 0.2f); Good("still off on their own", Until(() => p.Rambles && p.Game.Doing == Doing.Riding, 5));
        var tree = p.Roads.Spots.First(s => s.Kind == "job" && s.What == "chop"); Near(tree); Good($"a tree offers itself: {p.Offer}", p.Offer != null); keys = new(0, 1); p.Go(); Go(1); Good("a key still held from the way there doesn't end it", p.Game.Doing == Doing.Working); keys = default; Good("wood is cut", Until(() => p.Game.Work?.Made >= 2, 300)); keys = new(1, 0); Go(1); Good("and W, A, S and D walk away from it", p.Rambles && p.Game.Doing == Doing.Riding && p.Speed > 0); keys = default;
        // routes
        var route = p.Routes.All.First(r => r.Riders == 0 && p.Routes.Open(r)); p.Routes.Begin(route); Step(); Good("a route leads back to the road", !p.Rambles && Until(() => !p.Riding.Stray, 90)); Good("and is begun", Until(() => p.Routes.Now == RouteRide.Stage.On, 900)); keys = new(0, 1); Go(2); Good("on it nobody walks off by a key", !p.Rambles && p.Routes.Now == RouteRide.Stage.On && !p.Riding.Stray); keys = default; p.Routes.Leave();
        // an outing from the first page: turned off, it waits until it is asked for
        p.Routes.Begin(p.Routes.Outings[0], true); keys = new(0, 1); Good("an outing begins", Until(() => p.Routes.Now == RouteRide.Stage.On, 900) && !p.Rambles); for (int i = 0; i < 900 && p.Routes.Now == RouteRide.Stage.On; i++) { p.Bike.Steer(i / 20 % 2 == 0 ? 1 : -1, 0); Go(0.5); } p.Bike.Steer(0, 0); Good("turning off it is free again", Until(() => p.Rambles, 5) && p.Routes.Now == RouteRide.Stage.Waits); for (int i = 0; i < 40; i++) { p.EyeYaw += 1; Go(2); } Good("however they walk about, it waits", p.Rambles && p.Routes.Now == RouteRide.Stage.Waits);
        p.Routes.GoOn(); Good("and goes on when asked, by W along the road", Until(() => p.Routes.Now == RouteRide.Stage.On, 900) && !p.Rambles); p.Routes.Leave(); keys = default;
        keys = new(0, 1); Go(3); Good("afterwards they do", p.Rambles); p.KeysFree = false; Good("following the roads again puts them back", Until(() => !p.Riding.Stray, 60) && !p.Rambles); p.KeysFree = true;
        keys = new(0, 1); Go(5); keys = default; p.ByKeys = false; p.Step(dt); Good("whoever pedals again is no rambler", !p.Rambles); Until(() => !p.Riding.Stray, 60);
        keys = new(0, 1); Go(5); keys = default; p.Riding.Put(p.Roads.Start); p.Jumped(); Go(0.5); Good("a spell puts them somewhere else, still on foot", p.Rambles && Vector3.Distance(p.Riding.At, p.Roads.At[p.Roads.Start]) < 3);
        p.Keep(); var again = Start.Game(args, new KeyLegs(), save); Good("what was done is saved", again.Hero.Killed.GetValueOrDefault("rat") > 0 && again.Hero.Quests.Count == p.Hero.Quests.Count);
        foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(save) + "*")) File.Delete(f);
        return good ? 0 : 1;
    }
}
