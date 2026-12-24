using Rider.Bike;
using Rider.Bike.Pack;

namespace Rider.Game;

static class PackTrial
{
    [Verb("pack-roads")]
    static int Roads1(string[] args)
    {
        var (play, _) = RouteTrial.Game(args, new Somebody("ordinary", 200, 75, 0.72f, 0.9f), 99, 9);
        foreach (var r in play.Routes.All.Where(r => r.Of == null))
        {
            var t = play.Routes.Lay(r); var lane = PackRoad.Of(t, play.Roads); int n = 0; var most = new List<float>(); int corners = 0; bool slow = false; float room = 0;
            for (float m = 0; m < t.Length; m += 2, n++) { float v = lane.Most(m) * 3.6f; most.Add(v); if (v < 27 && !slow) corners++; slow = v < 27 || slow && v < 32; var (a, b) = lane.Room(m); room += a + b; }
            most.Sort(); Console.WriteLine($"{r.Id,-18} {t.Length,6:0} m  bends under 27 km/h: one every {t.Length / Math.Max(1, corners),5:0} m   slowest {most[0]:0}, a tenth below {most[n / 10]:0}, a quarter {most[n / 4]:0}, half {most[n / 2]:0} km/h   room {room / n + .8f:0.0} m | " + string.Join(" | ", new[] { 1f, 2, 3, 4, 6 }.Select(w => Cost(PackRoad.Of(t, play.Roads, w), 200))) + "");
        }
        return 0;
        // what the bends take from somebody who rides alone at even watts
        static string Cost(Lane lane, float watts)
        {
            var b = Build.Of(75); double Ride(bool bends, out double braked) { double m = 0, s = 0; float v = 6; braked = 0; while (m < lane.Length) { float free = Physics.Step(v, .1f, watts, b, lane.Under(m), 1), most = bends ? lane.Most(m) : 99, w = MathF.Min(free, MathF.Max(most, free - lane.Brakes(m) * .1f)); braked += (free - w) * b.Mass * free; v = w; m += v * .1; s += .1; } return s; }
            double with = Ride(true, out double lost), without = Ride(false, out _); return $"{watts} W: {lane.Length / without * 3.6:0.0} > {lane.Length / with * 3.6:0.0} {lost / with / watts:P0}";
        }
    }

    /// <summary>Riders with a mind of their own in a bunch, on paper: `Rider pack [-route ID] [-minutes 20] [-tell]`.</summary>
    [Verb("pack")]
    static int Rides1(string[] args)
    {
        string? only = Start.Option(args, "-who"); string id = Start.Option(args, "-route") ?? "race_town"; float minutes = float.Parse(Start.Option(args, "-minutes") ?? "15"); bool tell = args.Contains("-tell"), close = args.Contains("-close"); int bad = 0; void Wrong(bool ok, string what) { if (!ok) { bad++; Console.WriteLine("WRONG  " + what); } }
        Somebody[] people = [new("weak", 110, 62, .6f, 1), new("ordinary", 200, 75, .7f, 1), new("strong", 330, 72, .8f, 1)]; var lines = new System.Collections.Concurrent.ConcurrentDictionary<int, string>(); var jobs = new List<(Somebody, Level, string, int)>(); var kept = new System.Collections.Concurrent.ConcurrentBag<(string Who, Level Level, double In, double Company, double Touch)>();
        foreach (var w in people.Where(p => only == null || p.Name == only)) foreach (var l in Enum.GetValues<Level>()) foreach (string how in new[] { "keeps", "half", "more", "less", "rests" }) for (int more = 0; more < (how == "keeps" && l < Level.Race ? 5 : 1); more++) jobs.Add((w, l, how, more)); // one ride says little: a second's difference makes another ride of it
        Parallel.For(0, jobs.Count, j =>
        {
            var (who, level, how, more) = jobs[j]; var (play, _) = RouteTrial.Game(args, who, 99, 9); var t = play.Routes.Lay(play.Routes.All.First(r => r.Id == id)); var lane = PackRoad.Of(t, play.Roads);
            var dice = new Random(3 + more); var me = new Member { Number = 99, Name = "You", Build = Build.Of(who.Kilograms), Ftp = who.Ftp, MadeUp = false, ReserveJoules = who.Kilograms * 270 };
            var bunch = new Bunch(lane, level, [.. Bunch.Field(Racer.All.Take(14).Select(r => (r.Name, (Habit)(int)r.Temper, r.Strength)), who.Ftp, who.Kilograms, level, 5 + (ulong)more), me], me, 7 + (ulong)more); bunch.Line(40, 6);
            float w = .5f * who.Ftp, noise = 0, was = me.Across, wasV = me.Speed; int n = 0, with = 0, company = 0, touch = 0, moves = 0, from = 0, to = 0; double watts = 0, share = 0, aside = 0, speed = 0, jerk = 0, front = 0, length = 0; string trace = ""; int most = (int)(minutes * 600), side = 0; double pace = 0; var places = new List<int>(); double flat = 0, flats = 0;
            for (; n < most && me.Done == null; n++)
            {
                bunch.Step(Bunch.Dt, () =>
                {
                    noise += (dice.NextSingle() - .5f) * .05f - noise * .06f; float hold = bunch.Holds(me), cap = me.Tired1 ? .92f : 1.7f, want = how switch { "half" => .55f * who.Ftp, "more" => hold * 1.3f, "less" => hold * .8f, "rests" => n is > 3000 and < 3250 ? 0 : hold * 1.03f, _ => hold * 1.03f };
                    w += (Math.Clamp(want, .15f * who.Ftp, cap * who.Ftp) * (how == "rests" && n is > 3000 and < 3250 ? 0 : 1) - w) * .08f; me.Watts = MathF.Max(0, w * (1 + noise));
                });
                if (n < 600) { was = me.Across; wasV = me.Speed; continue; }
                watts += me.Watts; share += me.Share; speed += me.Speed; pace += bunch.Pace; if (bunch.Together(me)) with++; if (bunch.All.Any(m => m != me && m.Done == null && m.Metres > me.Metres - 4 && m.Metres < me.Metres + 11)) company++; aside += Math.Abs(me.Across - was); int s1 = Math.Abs(me.Across - was) > .02f ? Math.Sign(me.Across - was) : 0; if (s1 != 0 && s1 != side) moves++; if (s1 != 0) side = s1; was = me.Across; jerk += Math.Abs(me.Speed - wasV) / Bunch.Dt; wasV = me.Speed; if (me.Seat == Seat.Front) front++;
                var a = bunch.All; int at = 0; for (int i = 0; i < a.Count; i++) { if (a[i] == me) at = i; for (int k = Math.Max(0, i - 5); k < i; k++) if (a[k].Done == null && a[i].Done == null && a[k].Metres - a[i].Metres < 1.5 && Math.Abs(a[k].Across - a[i].Across) < .34f) touch++; } places.Add(at + 1); length += a[bunch.Main.From].Metres - a[bunch.Main.To].Metres; if (Math.Abs(lane.Slope(me.Metres)) < .01f) { flat++; flats += me.Watts; }
                if (close && n is > 2400 and < 3600 && n % 15 == 0 && level == Level.Steady && how == "keeps") { var f = a[bunch.Main.From]; var e = a[bunch.Main.To == at ? Math.Max(0, at - 1) : bunch.Main.To]; trace += $"\n   {n / 10.0,6:0.0} pace {bunch.Pace:0.0} even {bunch.Even:0} | first {f.Name,-10} {f.Speed:0.0} {f.Watts:0} W cap {f.Cap1:0.0} | tail {e.Speed:0.0} {e.Watts:0} W | me {me.Speed:0.0} {me.Watts:0} W hold {bunch.Holds(me):0} cap {me.Cap1:0.0} kept {me.Kept1:0} wind {me.Share:0.00} behind the first {f.Metres - me.Metres:0.0} the one ahead {(at > 0 ? a[at - 1].Metres - me.Metres : 0):0.0}, {(at > 0 ? a[at - 1].Across - me.Across : 0):0.0} aside, bend {lane.Most(me.Metres):0.0} slope {lane.Under(me.Metres).Slope*100:0.0}/{lane.Under(bunch.Ahead).Slope*100:0.0} roll {lane.Under(me.Metres).Rolling:0.000}/{lane.Under(bunch.Ahead).Rolling:0.000} ghost {bunch.Ahead-f.Metres:0.0} again {Air.Share(a.Select(m => new Wheel(m.Metres, m.Across)).ToArray(), at):0.00} side {lane.Under(me.Metres).Side:0.00}"; }
                if (tell && n % 600 == 0) trace += $"\n        {n / 600,2} min, {at + 1,2} of {a.Count}, wind {me.Share:P0}, {me.Speed * 3.6:0} km/h, {me.Watts:0} W, slope {lane.Slope(me.Metres):P0}, bunch {bunch.Main.To - bunch.Main.From + 1} over {a[bunch.Main.From].Metres - a[bunch.Main.To].Metres:0} m at {bunch.Pace * 3.6:0} km/h, {me.Seat}, legs left of the others {a.Where(m => m.MadeUp).Average(m => m.Reserve):P0}";
            }
            int c = n - 600; places.Sort();
            lines[j] = $"{who.Name,-9} {level,-7}{how,-6} effort {watts / c / who.Ftp:0.00} (flat {flats / Math.Max(1, flat) / who.Ftp:0.00})  wind {share / c:P0}  {speed / c * 3.6:0.0} km/h ({pace / c * 3.6:0.0})  in it {with / (double)c:P0}, company {company / (double)c:P0}  in front {front / c:P0}  place {places[c / 10]}-{places[c / 2]}-{places[c * 9 / 10]}  bunch {length / c:0} m  sideways {moves / (c / 600.0):0} a minute  crossed {touch / (double)c / 15:P2}  brakes {me.Braked / (watts * .1):P0}  others' legs {bunch.All.Where(m => m.MadeUp).Average(m => m.Reserve):P0}{trace}";
            if (how == "keeps" && level < Level.Race) kept.Add((who.Name, level, with / (double)c, company / (double)c, touch / (double)c / 15)); if (more > 0) lines.TryRemove(j, out _);
        });
        foreach (var g in kept.GroupBy(k => (k.Who, k.Level)).OrderBy(g => g.Key.Who).ThenBy(g => g.Key.Level))
        {
            double With = g.Average(k => k.In), company = g.Average(k => k.Company), touch = g.Average(k => k.Touch); Console.WriteLine($"{g.Key.Who,-9} {g.Key.Level,-7}over {g.Count()} rides: in it {With:P0} (worst {g.Min(k => k.In):P0}), company {company:P0} (worst {g.Min(k => k.Company):P0}), through each other {touch:P2}");
            bool easy = g.Key.Level == Level.Easy; /* nobody is asked to go hard there to close a gap, so it may stay open a little longer */ Wrong(company > .96 && With > (easy ? .75 : .85), $"{g.Key.Who} keeps up with {g.Key.Level} and is in it only {With:P0}, in company {company:P0}"); Wrong(touch < .01, "riders go through each other");
        }
        foreach (var l in lines.OrderBy(l => l.Key)) Console.WriteLine(l.Value); Console.WriteLine(bad == 0 ? "ok" : bad + " wrong"); return bad == 0 ? 0 : 1;
    }
}
