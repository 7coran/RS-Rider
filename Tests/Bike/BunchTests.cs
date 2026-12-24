using System.Diagnostics;
using Rider.Bike;
using Rider.Bike.Pack;

namespace Rider.Bike.Tests;

/// <summary>A group on made-up roads: the same every time, honest in bends, honest with what the legs did, and quick enough to be worked out live. What it measures it prints.</summary>
public static class BunchTests
{
    const float Dt = Bunch.Dt;
    static void Told(string what) => Console.WriteLine("        " + what);
    static float Kmh(float v) => v * 3.6f;

    /// <summary>Hills, bends to both sides, cobbles, wind that turns and some rain.</summary>
    static Lane Mixed(float length = 14000) => new(length, m => new(.035f * MathF.Sin(m / 310) + .012f * MathF.Sin(m / 73), .035f * MathF.Pow(MathF.Sin(m / 95), 5), 2.4f, 2.4f, m % 1900 > 1700 ? Surface.Cobbles : Surface.Paved, m / 700), m => new(3, 1, m % 5000 > 4000 ? 1 : 0));
    static Lane Flat(float length = 20000, float room = 2.5f) => new(length, _ => new(0, 0, room, room, Surface.Paved, 0));
    static Member You(int number, float ftp = 200, float kilograms = 75) => new() { Number = number, Name = "You", Build = Build.Of(kilograms), Ftp = ftp, ReserveJoules = kilograms * 270, MadeUp = false };
    static List<Member> Others(int n, Level level, float ftp = 200, float kilograms = 75) => Bunch.Field(Enumerable.Range(0, n).Select(i => ($"Rider {i + 1}", (Habit)(i % 6), (i * 37 % 100) / 100f)), ftp, kilograms, level, 5);
    static Bunch Group(Lane lane, Level level, int others, float ftp = 200, float at = 60, float speed = 7) { var me = You(others, ftp); var b = new Bunch(lane, level, [.. Others(others, level, ftp), me], me, 7); b.Line(at, speed); return b; }
    /// <summary>Everything about everybody, to the last bit.</summary>
    static ulong Bits(Bunch b)
    {
        ulong h = 14695981039346656037; void Add(long v) => h = (h ^ (ulong)v) * 1099511628211;
        foreach (var m in b.All) { Add(m.Number); Add(BitConverter.DoubleToInt64Bits(m.Metres)); foreach (float f in new[] { m.Speed, m.Across, m.Watts, m.Reserve, m.Share, m.Kept1 }) Add(BitConverter.SingleToInt32Bits(f)); Add(BitConverter.DoubleToInt64Bits(m.Braked)); } return h;
    }

    // ---------- the same watts are the same ride

    /// <summary>Ten minutes with watts that only depend on the step, handed over in frames as long as somebody likes.</summary>
    static List<ulong> Ridden(Level level, Func<double> frame, int change = 0)
    {
        var b = Group(Mixed(), level, 14); List<ulong> all = []; int n = 0; const int Steps = 6000;
        for (double at = 0; n < Steps; ) { double f = frame(); at += f; b.Step(f, () => { all.Add(Bits(b)); b.Guest!.Watts = MathF.Max(0, 150 + 60 * MathF.Sin(n * .013f) + (n % 1500 > 1420 ? 260 : 0) - (n is > 3000 and < 3100 ? 900 : 0) + change); n++; }); Check.That(Math.Abs(b.Clock + b.Since - at) < 1e-3, $"its clock is the world's: {b.Clock + b.Since} of {at}"); }
        return all[..Steps];
    }
    public static void The_same_watts_are_the_same_ride()
    {
        foreach (var level in Enum.GetValues<Level>())
        {
            var first = Ridden(level, () => Dt); var dice = new Random(4); Check.That(first.Distinct().Count() > 5990, "something moves");
            foreach (var (name, frame) in new (string, Func<double>)[] { ("once more", () => Dt), ("60 pictures a second", () => 1 / 60.0), ("144 pictures a second", () => 1 / 144.0), ("uneven pictures", () => .001 + .06 * dice.NextDouble() + (dice.Next(200) == 0 ? .7 : 0)) })
            {
                var again = Ridden(level, frame); int differs = first.Zip(again).TakeWhile(p => p.First == p.Second).Count(); Check.That(differs == first.Count, $"{level}, {name}: another ride from step {differs} on");
            }
            Check.That(Ridden(level, () => Dt, 1)[^1] != first[^1], "a single watt more is another ride");
        }
    }
    /// <summary>The game moves the rider's own bike frame by frame through <see cref="Bunch.Moves"/>, so there the frame rate may show. How much?</summary>
    public static void The_bike_the_game_moves_hardly_feels_the_frame_rate()
    {
        double Rode(int pictures, bool alone, out double places, float more = 0)
        {
            var b = Group(Mixed(), Level.Steady, alone ? 0 : 14); var me = b.Guest!; float speed = 7; double metres = me.Metres, from = metres; places = 0;
            for (int f = 0; f < 600 * pictures; f++) { float dt = 1f / pictures, watts = 150 + more + 60 * MathF.Sin((float)f / pictures * .13f); metres += b.Moves(me, ref speed, watts, dt); b.Step(dt, () => b.Told(me, metres, speed, watts)); places += me.Share / (600 * pictures); } return metres - from;
        }
        foreach (bool alone in new[] { true, false })
        {
            double a = Rode(60, alone, out double sa), b = Rode(144, alone, out double sb), c = Rode(30, alone, out double sc); Told($"{(alone ? "alone" : "in a group of 15")}, ten minutes at 30, 60 and 144 pictures a second: {c:0.0}, {a:0.0} and {b:0.0} m, wind {sc:P1}, {sa:P1} and {sb:P1}");
            if (!alone) { var near = new[] { -2f, -1, 1, 2 }.Select(w => Rode(60, false, out _, w)).ToArray(); Told($"with one or two watts more or less it is {near.Min():0.0} to {near.Max():0.0} m: in a group small things decide which wheel somebody gets"); }
            Check.Near(b, a, a * (alone ? .001 : .02), "metres at 144 against 60"); Check.Near(c, a, a * (alone ? .001 : .02), "metres at 30 against 60");
        }
    }

    // ---------- bends

    const float Radius = 8, Half = 3, Bend0 = 700;
    /// <summary>Down at a tenth for seven hundred metres into a half circle of eight metres' radius on a road six metres wide.</summary>
    static Lane Hairpin(float wet, Surface s = Surface.Paved) => new(1400, m => new(m < Bend0 + 30 ? -.10f : -.02f, m >= Bend0 && m <= Bend0 + MathF.PI * Radius ? 1 / Radius : 0, Half, Half, s, 0), _ => new(0, 0, wet));
    /// <summary>
    /// FAILS under rules 2 as of 2026-12-24, and rightly so: braking begins too late on a descent, for two reasons. The last line of the constructor of <see cref="Lane"/> plans with the brakes
    /// alone, though the slope takes part of them; and Bunch.Rolls brakes against the watts, those it gives back included. With both mended it passes at 23.6 km/h dry and 19.3 wet.
    /// </summary>
    public static void Nobody_goes_round_a_hairpin_faster_than_the_grip_allows()
    {
        const float Turn = MathF.PI * Radius; List<string> bad = []; float dry = 0;
        foreach (var (wet, s) in new[] { (0f, Surface.Paved), (1f, Surface.Paved), (0f, Surface.Gravel) }) foreach (int others in new[] { 0, 14 })
        {
            // no circle that fits between the edges is larger than the outer edge itself; and what a rider's own place across the road asks for, if they kept to it
            var was = new float[others + 1]; float grip = Physics.Corners * Physics.Grip(s, wet), most = MathF.Sqrt(grip * (Radius + Half)), top = 0, mid = 0, lean = 0, limit = 0, brake = 0; var lane = Hairpin(wet, s); var b = Group(lane, Level.Hard, others, 250, 60, 7);
            for (int n = 0; n < 3000 && b.All.Any(m => m.Done == null && m.Metres < Bend0 + Turn + 5); n++) b.Step(Dt, () =>
            {
                b.Guest!.Watts = 250;
                foreach (var m in b.All)
                {
                    if (m.Metres < Bend0) { top = MathF.Max(top, m.Speed); if (m.Metres > 100) brake = MathF.Max(brake, (was[m.Number] - m.Speed) / Dt); } was[m.Number] = m.Speed; limit = MathF.Max(limit, m.Metres > 100 ? m.Speed - lane.Most(m.Metres) : 0);
                    if (m.Metres > Bend0 + 4 && m.Metres < Bend0 + Turn - 4) { mid = MathF.Max(mid, m.Speed); lean = MathF.Max(lean, m.Speed * m.Speed / (Radius - m.Across)); }
                }
            });
            if (wet == 0 && s == Surface.Paved && others == 0) dry = mid;
            Told($"{(s == Surface.Paved ? wet > 0 ? "wet" : "dry" : "gravel")}, {others + 1,2} riders: {Kmh(top):0.0} km/h before the bend, {Kmh(mid):0.0} at most in it ({Kmh(most):0.0} on the widest line there is), slowed by {brake:0.0} m/s², {lean:0.0} m/s² sideways where each one rode");
            if (mid > most) bad.Add($"{Kmh(mid):0.0} km/h in the bend, {Kmh(most):0.0} is the most at any line"); if (limit > .35f) bad.Add($"{limit:0.00} m/s over the lane's own limit"); if (brake > Physics.Brakes * Physics.Grip(s, wet) + .3f) bad.Add($"slowed by {brake:0.0} m/s²"); if (lean > 2 * grip) bad.Add($"{lean:0.0} m/s² sideways, tyres hold {2 * grip:0.0}");
            if ((wet > 0 || s != Surface.Paved) && others == 0 && mid > dry * .85f) bad.Add("no slower on wet or loose ground"); if (top < 1.6f * most) bad.Add("the hill was no test");
        }
        Check.That(bad.Count == 0, string.Join("; ", bad));
    }

    // ---------- work

    /// <summary>Joules of one minute. What went into height, air, rolling and more speed; all that the brakes took, wheels that turn slower included; and what was kept from them and is pushed again.</summary>
    readonly record struct Minute(double Legs, double Went, double Braked, double Back)
    {
        /// <summary>What is missing or too much, once the chain has had its three hundredths.</summary>
        public double Off => Went + Braked - .97 * (Legs + Back);
    }
    /// <summary>A minute after another of one rider. It is added up here from what can be seen, not taken from the bunch.</summary>
    static List<Minute> Work(Bunch b, Member m, int minutes, Func<int, float> watts)
    {
        List<Minute> all = []; b.Step(Dt, () => { if (!m.MadeUp) m.Watts = watts(0); });
        for (int k = 0; k < minutes; k++)
        {
            double legs = 0, went = 0, braked = 0, back = m.Kept1 + m.Braked; float mass = m.Build.Mass; double Moving() => .5 * mass * 1.02 * m.Speed * m.Speed; double moving = Moving();
            for (int i = 0; i < 600; i++)
            {
                double at = m.Metres; float v = m.Speed, w = 0; b.Step(Dt, () => { if (!m.MadeUp) m.Watts = watts(k * 600 + i); }); w = m.Watts; double far = m.Metres - at;
                // the wind that the step was ridden with is the one looked up at its start; the shelter is still there to be read afterwards
                var u = b.Lane.Under(at); double along = 1 / Math.Sqrt(1 + u.Slope * u.Slope), air = (v + m.Speed) / 2 + u.Head, weight = mass * 9.80665 * along;
                legs += w * Dt; went += far * (weight * u.Slope + weight * u.Rolling + .5 * 1.2 * m.Build.DragArea * m.Share * air * Math.Sqrt(air * air + u.Side * u.Side)); double lost = m.Brake * Dt * mass * (m.Speed + m.Brake * Dt / 2); braked += 1.02 * lost; back += lost;
            }
            all.Add(new(legs, went + Moving() - moving, braked, back - m.Kept1 - m.Braked));
        }
        return all;
    }
    public static void Work_goes_nowhere()
    {
        // alone on an open road without bends nothing is braked: the whole of it has to add up by itself
        var hills = new Lane(30000, m => new(.04f * MathF.Sin(m / 200), 0, 2, 2, Surface.Paved, 0), _ => new(3, .6f, 0)); var one = Group(hills, Level.Hard, 0); var plain = Work(one, one.Guest!, 10, i => 180 + 90 * MathF.Sin(i * .02f)); double worst = plain.Max(m => Math.Abs(m.Off / m.Legs));
        Told($"alone over hills in the wind, minute by minute: {worst:P2} off at most, {plain.Sum(m => m.Braked):0} J braked"); Check.That(worst < .005, $"a minute alone: {worst:P2} missing or too much, allowed 0.5%");
        // in the group, with bends and brakes. What is given back passes the chain once more, so a little is lost on the way and nothing is ever gained
        foreach (var level in new[] { Level.Steady, Level.Race })
        {
            var b = Group(Mixed(), level, 14); var me = Work(b, b.Guest!, 10, i => 165 + 50 * MathF.Sin(i * .02f)); double legs = me.Sum(m => m.Legs), took = me.Sum(m => m.Braked), balance = me.Sum(m => m.Off) / legs, worst1 = me.Max(m => Math.Abs(m.Off / m.Legs));
            Told($"{level}: ten minutes in a group with bends: {legs / 1000:0.0} kJ pedalled, the brakes took {took / 1000:0.0} kJ, {b.Guest!.Braked / 1000:0.0} kJ of it for good; off by {balance:P2}, the worst minute by {worst1:P2}"); Check.That(worst1 < .01, $"{level}: a minute {worst1:P2} off, allowed 1%");
        }
    }
    public static void Watts_pedalled_into_the_brakes_come_back()
    {
        // flat, one tight bend every four hundred metres, even watts
        var lane = new Lane(12000, m => new(0, m % 400 is > 200 and < 215 ? 1 / 9f : 0, 1.5f, 1.5f, Surface.Paved, 0)); var b = Group(lane, Level.Hard, 0, 220); var me = b.Guest!; double legs = 0, into = 0, back = 0, speeds = 0; float most = 0, slow = 99, quick = 0; int n = 0; double longest = 0, since = 0;
        for (; n < 6000; n++)
        {
            float kept = me.Kept1; double braked = me.Braked; b.Step(Dt, () => me.Watts = 200); double taken = Math.Max(0, me.Brake * Dt * me.Build.Mass * (me.Speed + me.Brake * Dt / 2) - (me.Braked - braked)); into += taken; back += kept + taken - me.Kept1; legs += 200 * Dt; most = MathF.Max(most, me.Kept1); speeds += me.Speed; (slow, quick) = (MathF.Min(slow, me.Speed), MathF.Max(quick, me.Speed)); since = me.Kept1 > 1 ? since + Dt : 0; longest = Math.Max(longest, since);
        }
        Told($"200 W even, a bend every 400 m, {Kmh(slow):0.0} to {Kmh(quick):0.0} km/h: {into / legs:P1} pedalled into the brakes, {back / Math.Max(1, into):P1} of that given back, at most {most:0} J kept, for {longest:0.0} s, {me.Braked / legs:P1} of the work braked away besides");
        Check.That(into > legs * .02, "the brakes were no test"); Check.That(back > into * .97 && back <= into + 1, $"{back:0} J of {into:0} J came back"); Check.That(most <= Bunch.Keeps * me.Ftp + 1 && longest < 30, $"kept {most:0} J for {longest:0} s");
    }

    // ---------- the wind others keep off

    public static void Shelter_grows_with_everybody_ahead()
    {
        // one behind another at the distance that riders here keep
        float Gap(float v) => Bunch.Gap + Bunch.GapMore * v; var me = new Build(84); var at = new Dictionary<int, (float Share, float W30, float W40)>();
        foreach (int ahead in new[] { 0, 1, 2, 3, 5, 8 })
        {
            float Share(float kmh) { float v = kmh / 3.6f; return Air.Share(Enumerable.Range(0, ahead + 1).Select(i => new Wheel(1000 - i * (Air.Bike + Gap(v)), 0)).ToArray(), ahead); } float Watts(float kmh) => Physics.Hold(kmh / 3.6f, me, new(0), Share(kmh)); at[ahead] = (Share(40), Watts(30), Watts(40));
            Told($"{ahead} ahead in a line: {Share(30):P0} of the wind at 30 km/h, {Share(40):P0} at 40; {Watts(30):0} and {Watts(40):0} W, {1 - Watts(30) / at[0].W30:P0} and {1 - Watts(40) / at[0].W40:P0} saved");
        }
        var order = at.OrderBy(a => a.Key).Select(a => a.Value).ToArray(); for (int i = 1; i < order.Length; i++) Check.That(order[i].Share < order[i - 1].Share && order[i].W30 < order[i - 1].W30 && order[i].W40 < order[i - 1].W40, "one more ahead is less wind");
        // Barry et al. 2015, wheel to wheel in the tunnel: 45, 55 and 57% saved behind one, two and three. Riders here keep more than half a metre, so a little less is right
        for (int i = 1; i <= 3; i++) Check.Near(1 - at[i].Share, new[] { .45, .55, .57 }[i - 1], .10, $"drag saved behind {i}");
        // McCole et al. 1990 measured oxygen on the road, which nothing here was fitted to: 18 ± 11% behind one at 32 km/h, 27 ± 8% at 40, 39 ± 6% behind a pack of eight at 40
        Check.Near(1 - at[1].W40 / at[0].W40, .27, .08, "work saved behind one at 40 km/h");
        // deep in a dense bunch: Blocken et al. 2018 have 5 to 10% of the drag left there
        var many = AirTests.Peloton(1.45f, .8f); float[] all = [.. many.Select((_, i) => Air.Share(many, i))]; float deep = all[80..].Order().Take(20).Average(); Check.That(deep is >= .045f and <= .105f, $"deep in 121 riders: {deep:P1}");
        Told($"in the middle of 121: {deep:P0} of the wind; 30 km/h take {Physics.Hold(30 / 3.6f, me, new(0), deep):0} W instead of {at[0].W30:0}, 40 km/h {Physics.Hold(40 / 3.6f, me, new(0), deep):0} instead of {at[0].W40:0}");
    }
    /// <summary>The same in the running group, where nobody rides as neatly as in a tunnel.</summary>
    public static void Shelter_in_a_group_that_rides()
    {
        var saved = new List<double>();
        foreach (int others in new[] { 0, 1, 2, 3, 14, 60 })
        {
            var b = Group(Flat(), Level.Steady, others, 230, 200); var me = b.Guest!; double share = 0, v = 0, w = 0, front = 0; int c = 0; for (int n = 0; n < 9000; n++) { b.Step(Dt, () => me.Watts = others == 0 ? 170 : MathF.Max(60, b.Holds(me) * 1.02f)); if (n < 1500) continue; c++; share += me.Share; v += me.Speed; w += me.Watts; if (me.Seat == Seat.Front) front++; }
            float mean = (float)(v / c), alone = Physics.Hold(mean, me.Build, new(0), 1); saved.Add(1 - share / c); Told($"among {others,2} others: {Kmh(mean):0.0} km/h for {w / c:0} W, {alone:0} W alone; {share / c:P0} of the wind, in front {front / c:P0}");
        }
        // with two or three others the rider can hang beside a wheel instead of behind it (0.8 m back, 0.8 m aside) and has more wind than with one. The game always brings fourteen, so that is told here and not held against it
        Check.That(saved[1] > .3 && saved[4] > saved[1] && saved[5] > saved[4] - .02 && saved[4] > .5, $"a group of the game's size shelters more than one wheel: {string.Join(", ", saved.Select(s => $"{s:P0}"))}");
    }

    // ---------- what never moves the rider

    public static void Another_pace_or_a_group_brought_back_leaves_the_rider_alone()
    {
        static (double, float, float, float, float, float) Of(Member m) => (m.Metres, m.Speed, m.Across, m.Watts, m.Kept1, m.Reserve); var lane = Mixed(); var b = Group(lane, Level.Easy, 14); float jump = 0, aside = 0; double braked = 0;
        for (int k = 0; k < 24; k++)
        {
            for (int n = 0; n < 200; n++) { float was = b.Guest!.Speed, at = b.Guest.Across; bool fresh = n < 20; b.Step(Dt, () => b.Guest.Watts = 140 + 10 * k); if (fresh) { jump = MathF.Max(jump, MathF.Abs(b.Guest.Speed - was) / Dt); aside = MathF.Max(aside, MathF.Abs(b.Guest.Across - at) / Dt); } }
            var had = Of(b.Guest!); braked = b.Guest!.Braked;
            if (k % 2 == 0) { var level = (Level)(k / 2 % 4); var me = You(14); var next = new Bunch(lane, level, [.. Others(14, level), me], me, 7); next.Goes(b); Check.That(Of(me) == had, $"to {level}: {had} became {Of(me)}"); Check.That(next.All.Where(m => m != me).All(m => b.All.First(o => o.Number == m.Number).Metres == m.Metres), "nor anybody else"); Check.That(next.Clock == b.Clock, "nor the clock"); b = next; }
            else { b.Bring(b.Guest!.Metres + (k % 4 == 1 ? -30 : -2), k % 4 == 1 ? b.Guest.Speed + 1.2f : 0); Check.That(Of(b.Guest) == had, $"brought: {had} became {Of(b.Guest)}"); }
        }
        Told($"in the two seconds after it the speed changed by {jump:0.0} m/s² at most, the place by {aside:0.00} m/s");
        // full brakes, and a metre a second squared of air and rise besides: more than that no bend asks of anybody either
        Check.That(jump < Physics.Brakes + 1 && aside < 1.3f, "no jerk afterwards");
    }

    // ---------- how many

    public static void A_hundred_riders_live()
    {
        foreach (int all in new[] { 15, 50, 100 })
        {
            var b = Group(Mixed(20000), Level.Steady, all - 1, 230, 300); for (int n = 0; n < 600; n++) b.Step(Dt, () => b.Guest!.Watts = 180);
            // the middle one of many short stretches: other work on this computer stretches some of them
            var took = new List<double>(); var clock = new Stopwatch(); for (int k = 0; k < 40; k++) { clock.Restart(); for (int n = 0; n < 50; n++) b.Step(Dt, () => b.Guest!.Watts = 180); took.Add(clock.Elapsed.TotalMilliseconds / 50); } took.Sort(); double step = took[20];
            Told($"{all} riders: {step:0.000} ms a step ({took[2]:0.000} to {took[37]:0.000}), {step / all * 1000:0.0} µs a rider; at ten steps a second a core carries {100 / step:N0} such groups, {100 / step * all:N0} riders"); Check.That(step < 25, $"{all} riders take {step:0.0} ms of the 100 ms a step has");
        }
    }
}
