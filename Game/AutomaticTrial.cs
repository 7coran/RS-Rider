using System.Diagnostics;
using Rider.Bike;
using Rider.Rules;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>`Rider auto [-tell]`: the automatic ride in the whole game, with made-up riders on a make-believe trainer who only pedal. Nobody real has ridden it.</summary>
static class AutomaticTrial
{
    [Verb("auto")]
    static int Run(string[] args)
    {
        // name, one-hour power, weight, group, what they do, minutes
        (string Who, float Ftp, float Kilograms, Pace1 Group, string Does, int Minutes)[] all =
        [
            ("ordinary", 200, 75, Pace1.Steady, "keeps", 40), ("weak", 110, 62, Pace1.Easy, "keeps", 25), ("strong", 330, 72, Pace1.Hard, "keeps", 25), ("ordinary", 200, 75, Pace1.Race, "keeps", 20), ("weak", 110, 62, Pace1.Steady, "even", 25), ("ordinary", 200, 75, Pace1.Steady, "stops", 20),
            ("strong", 330, 72, Pace1.Easy, "pushes", 20), ("ordinary", 200, 75, Pace1.Steady, "half", 20), ("ordinary", 200, 75, Pace1.Hard, "steers", 20), ("ordinary", 200, 75, Pace1.Easy, "changes", 24), ("ordinary", 200, 75, Pace1.Steady, "keys", 20), ("ordinary", 200, 75, Pace1.Steady, "feet", 6),
        ];
        if (Start.Option(args, "-only") is { } only) all = [.. all.Where(a => $"{a.Who} {a.Group} {a.Does}".Contains(only))]; var told = new string[all.Length]; bool good = true; var clock = Stopwatch.StartNew();
        // measured before the others begin: beside them it would count their work as well
        { var (p, _) = RouteTrial.Game(args, new("ordinary", 200, 75, .7f, 1), 0, 0); p.Bike.Pump(0); p.Step(1 / 60f); double from = clock.Elapsed.TotalSeconds; p.Automatic(Pace1.Steady); double took = clock.Elapsed.TotalSeconds - from; if (took > 2.5) good = false; Console.WriteLine($"{(took > 2.5 ? "WRONG " : "ok    ")} the road is laid in {took:0.00} s"); }
        Parallel.For(0, all.Length, i => { var lines = new List<string>(); void Good(string what, bool ok) { if (!ok) good = false; lines.Add((ok ? "ok     " : "WRONG  ") + what); } try { One(args, all[i], i, Good, lines); } catch (Exception e) { Good(all[i] + ": " + e.ToString()[..Math.Min(500, e.ToString().Length)], false); } told[i] = string.Join("\n", lines); });
        foreach (string t in told) Console.WriteLine(t); Console.WriteLine((good ? "ok" : "WRONG") + $" in {clock.Elapsed.TotalSeconds:0.0} s"); return good ? 0 : 1;
    }

    static void One(string[] args, (string Who, float Ftp, float Kilograms, Pace1 Group, string Does, int Minutes) who, int seed, Action<string, bool> good, List<string> lines)
    {
        var (p, legs) = RouteTrial.Game(args, new(who.Who, who.Ftp, who.Kilograms, .7f, 1), 0, 0); const float dt = 1 / 60f; bool tell = args.Contains("-tell"), keys = who.Does == "keys"; p.ByKeys = keys; p.Hero.Metres = seed * 1700; var dice = new Random(seed); string name = $"{who.Who} {who.Group} {who.Does}";
        void Step(float effort) { if (keys) { var (e, from, to) = p.Unmoved(); (legs.Effort, legs.From, legs.To) = (e, from, to); } else (legs.Effort, legs.From, legs.To) = (effort, 0, 0); p.Bike.Steer(who.Does == "steers" ? MathF.Sin((float)p.Time * .7f) : 0); p.Bike.Pump(p.Time); p.Step(dt); }
        for (int i = 0; i < 120; i++) Step(.5f); bool on = p.Automatic(who.Group); for (int i = 0; i < 240 && p.Company == null; i++) Step(.5f);
        good($"{name}: on the way", on && p.Company != null && p.JustRiding); if (p.Company == null) return;
        var track = p.Routes.Track!; if (seed == 0) { int hills = track.Route.Parts.Length; lines.Add($"       {track.Length / 1000:0} km in {track.LapEnds.Length} stretches, {hills} hills, {track.Climb:0} m up; {string.Join(", ", track.Happens.GroupBy(h => h.What).Select(g => $"{g.Key} {g.Count()}"))}"); }
        float effort = .55f, noise = 0, wasSpeed = p.Speed, wasAcross = p.Riding.Across, jump = 0, side = 0; double m0 = p.Sum().Metres, r0 = p.Routes.Metres, places = 0, share = 0, close = 0, watts = 0, felt = 0, saw = 0; int n = 0, frames = (int)(who.Minutes * 3600), lonely = 0, longest = 0; bool changed = false; string said = ""; float wasX = 0, hardest = 0, corner = 0; int offers = 0; bool offered = false; var words = new Dictionary<string, int>();
        p.Side = new SideGames(5, _ => 0, (_, _) => { }); double before = p.Hero.Points.Sum();
        for (int f = 0; f < frames; f++)
        {
            if (p.Company is not { } with) { good($"{name}: lost the ride after {f / 3600.0:0.0} minutes, {p.Routes.Now} {p.Routes.Why}", false); return; }
            var need = p.Need; double min = f / 3600.0; noise += (dice.NextSingle() - .5f) * .02f - noise * .01f; bool rest = who.Does == "stops" && min is > 8 and < 11;
            float want = who.Does switch { "even" => .62f, "half" => .42f, "pushes" => 1.0f, _ => (need.Low + MathF.Min(need.High, 2)) / 2 }; effort += (Math.Clamp(want, .1f, 1.5f) - effort) * dt / 1.5f; Step(rest ? 0 : MathF.Max(0, effort * (1 + noise)));
            if (who.Does == "changes" && f % (3600 * 6) == 3600 * 6 - 1) p.Automatic((Pace1)((int)p.Group + 1 & 3)); if (who.Does == "feet" && f == 3600 * 3) { var feet = new RobotFeet(p.Bike); legs.Effort = .6f; for (int k = 0; k < 600; k++) { feet.Step(p.Time, legs, 0); p.Bike.Pump(p.Time); p.Step(dt); } good($"{name}: on foot the group lets go, {p.Routes.Now}", p.Company == null && p.JustRiding); return; }
            p.SideStep(dt, true); if (p.Side.Shown && !offered) offers++; offered = p.Side.Shown;
            with = p.Company!; if (with == null) continue; var me = with.You; var others = with.Pack!.All; n++;
            bool some = others.Any(m => m != me && m.Done == null && m.Metres > me.Metres - 5 && m.Metres < me.Metres + 14); if (f > 3600) { if (some) { close++; lonely = 0; } else longest = Math.Max(longest, ++lonely); }
            places += with.PlaceNow; share += me.Share; watts += p.Now.Watts; if (!rest) jump = MathF.Max(jump, (p.Speed - wasSpeed) / dt); hardest = MathF.Max(hardest, (wasSpeed - p.Speed) / dt); side = MathF.Max(side, MathF.Abs(p.Riding.Across - wasAcross) / dt); wasSpeed = p.Speed; wasAcross = p.Riding.Across; saw += Math.Abs(p.Riding.Across - me.Across);
            if (tell && f > 60 && MathF.Abs(p.Riding.Across - wasX) > 2.2f * dt) lines.Add($"       aside {wasX:0.00} to {p.Riding.Across:0.00}, seat {me.Across:0.00}, room {with.Pack.Lane.Room(me.Metres)}, road {p.Riding.Road} at {p.Riding.Along:0.0}, {me.Metres:0} m"); wasX = p.Riding.Across; if (tell && p.Speed - with.Pack.Lane.Most(me.Metres) > corner + .2f) lines.Add($"       fast {p.Speed:0.0} where {with.Pack.Lane.Most(me.Metres):0.0} at {me.Metres:0} m, minute {min:0.00}");
            corner = MathF.Max(corner, p.Speed - with.Pack.Lane.Most(me.Metres)); if (need.Says is { Length: > 0 } w) words[w] = words.GetValueOrDefault(w) + 1; said = need.For;
            if (args.Contains("-close") && min is > 9 and < 13 && f % 300 == 0) lines.Add($"       {f / 60.0,5:0} s at {me.Metres,5:0}: {me.Speed:0.0} m/s, front {with.Pack.Pace:0.0} means {with.Pack.Ahead - me.Metres,4:0} on, tail {with.Pack.Tail - me.Metres,4:0.0}, slope {p.Routes.Slope,4:P0}, {me.Watts:0} W of {with.Pack.Holds(me):0}, even {with.Pack.Even:0}, kept {me.Kept1:0} J, brake {me.Brake:0.0}, bend {with.Pack.Lane.Most(me.Metres):0.0}, wind {me.Share:P0}, behind {me.Behind?.Name}, order {string.Join(" ", others.Select(m => m == me ? "ME" : $"{m.Metres - me.Metres:0}"))}");
            if (tell && f % 3600 == 0) lines.Add($"       {min,3:0} min  {p.Speed * 3.6f,4:0} km/h {p.Now.Watts,4:0} W, asked {need.Low * who.Ftp:0} to {need.High * who.Ftp:0}, wind {me.Share:P0}, slope {p.Routes.Slope:P0}, pack {others.Min(m => m.Metres) - me.Metres:0} to {others.Max(m => m.Metres) - me.Metres:0}, {need.Call}: {need.For}. {need.Says}");
        }
        double rode = p.Sum().Metres - m0, route = p.Routes.Metres - r0; int c = frames - 3600;
        lines.Add($"       {name}: {rode / 1000:0.0} km, {rode / frames * 60 * 3.6:0.0} km/h at {watts / n / who.Ftp:P0}, wind {share / n:P0}, company {close / c:P0}, {places / n:0.0} of 15, alone at most {longest / 60.0:0} s, {offers} games offered; {string.Join(", ", words.OrderByDescending(w => w.Value).Take(4).Select(w => $"{w.Key} {w.Value / (double)n:P0}"))}");
        good($"{name}: metres of the ride and of the road agree to {Math.Abs(rode - route):0.0} m", Math.Abs(rode - route) < 3); good($"{name}: no jump in speed (+{jump:0.0} -{hardest:0.0} m/s²), {side:0.0} m/s aside, never {corner:0.0} m/s too fast into a bend", jump < 3.5f && hardest < 5 && side < 2.2f && corner < .6f);
        // half the effort is less than the group ever rides: it waits after every hill, and for that long there is a gap
        if (who.Does != "stops") good($"{name}: somebody near {close / c:P0} of the time", close / c > (who.Group == Pace1.Race ? .6 : who.Does is "pushes" ? .5 : who.Does is "half" ? .85 : .93)); else good($"{name}: they waited, and all were together again ({close / c:P0})", close / c > .85 && longest < 60 * 60);
        good($"{name}: nobody had to do anything (people talk beside the ride), and riding taught", p.Game.Doing == Doing.Riding && p.Offer == null && p.Hero.Points.Sum() > before); if (who.Group != Pace1.Race && who.Does != "changes") good($"{name}: {offers} games offered", offers >= 2);
        p.Adventure(); for (int i = 0; i < 60; i++) Step(.6f); good($"{name}: into the adventure without a stop", p.Company == null && !p.JustRiding && p.Speed > 1);
    }
}
