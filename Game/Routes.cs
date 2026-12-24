using System.Globalization;
using System.Numerics;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What lies on a stretch of a route. Hill, Cart and Mud are felt; Sprint, Spin, Grind and Steady are asked for and paid; a Foe waits.</summary>
public enum Lies : byte { Hill, Cart, Mud, Sprint, Spin, Grind, Steady, Foe }
/// <param name="From">Shares of the whole route, 0 to 1, so that a route fits a map of any size.</param>
/// <param name="Much">A hill's slopes one after another (0.06 is six percent), a cart's kilograms, nothing for the others.</param>
/// <param name="Name">What riders are told, or the foe's id.</param>
public sealed record Part(Lies What, float From, float To, float[] Much, string Name);

/// <param name="Km">About how long: as many whole laps as come closest.</param>
/// <param name="Laps">Places to go through, a lap a line. They follow one another and begin again; a lap closes by itself.</param>
/// <param name="Wind">Metres a second, and where it blows from (0 north, 90 east).</param>
/// <param name="Finds">What lies on the road between the coins: ore, log, herb, fish, raw, rune, hide.</param>
/// <param name="Prize">What the first finish brings, besides its lesson.</param>
public sealed record Route(string Id, string Name, string Says, float Km, int Agility, int Seals, Hour Hour, string[][] Laps, Part[] Parts, (float Speed, float From) Wind, string[] Finds, (string Item, int Count)? Prize, bool Both, string? Of = null)
{
    /// <summary>The hours of the day one after another over the whole way, or empty for <see cref="Hour"/> alone.</summary>
    public Hour[] Hours = [];
    /// <summary>How many others ride it: 0 for a route, more for a race.</summary>
    public int Riders;
    public Hour HourAt(float share) => Chapters.Length > 0 ? Chapters[ChapterAt(share)].Hour : Hours.Length == 0 ? Hour : Hours[Math.Clamp((int)(share * Hours.Length), 0, Hours.Length - 1)];
    public int ChapterAt(float share) { for (int i = 0; i < Chapters.Length - 1; i++) if (share < Chapters[i].To) return i; return Chapters.Length - 1; }
    /// <summary>The same roads the other way round. The hills stay where they are on the way, the wind and every turn change.</summary>
    public Route Back => this with { Id = Id + "_back", Of = Id, Name = Name + ", backwards", Prize = null, Laps = [.. Laps.Select(l => l.Take(1).Concat(l.Skip(1).Reverse()).ToArray())] };
    public int Tier => Tiers.For(Agility);
    /// <summary>An outing: it lasts so many minutes, however far that is for whoever rides it, and is made of <see cref="Chapters"/>. 0 for a route, which has kilometres instead.</summary>
    public float Minutes;
    public Passage[] Chapters = [];
    /// <summary>An outing in company, for whoever rides a bike.</summary>
    public bool Company;
    public bool Is(Route? o) => o != null && o.Id == Id;
}
/// <summary>A stretch of an outing with roads, an hour and weather of its own.</summary>
/// <param name="From">Shares of the whole outing, 0 to 1.</param>
/// <param name="Through">Places to go through, one after another and again from the first, until the stretch is over.</param>
public sealed record Passage(string Name, float From, float To, Hour Hour, Happening Weather, string[] Through);
public enum Hour : byte { Day, Dawn, Dusk, Night }

/// <summary>What one lap has that the one before had not. It belongs to the route and the lap, so times stay comparable.</summary>
public enum Luck : byte { None, Wind, Rain, Market }
/// <param name="Wind">Metres a second, and where it blows from, for this lap.</param>
public readonly record struct Happening(Luck What, (float Speed, float From) Wind, string Says);

/// <summary>Reads Content/world/NAME.routes; how to write one stands at its top.</summary>
public static class RouteText
{
    public const int MostWords = 26;
    /// <summary>Slopes stay below what a trainer and tired legs can take.</summary>
    public const float Steepest = 0.12f;

    public static List<Route> Read(string text)
    {
        List<Route> all = []; int at = 0; Route? r = null; List<string[]> laps = []; Dictionary<string, string[]> loops = [];
        IEnumerable<string> Places(IEnumerable<string> words) => words.SelectMany(w => w[0] != '@' ? [w] : w.StartsWith("@-") && loops.TryGetValue(w[2..], out var back) ? back.Take(1).Concat(back.Skip(1).Reverse()) : loops.TryGetValue(w[1..], out var l) ? l : throw Bad("no such loop: " + w)); List<Part> parts = []; List<Passage> chapters = []; List<string>? goes = null;
        Exception Bad(string why) => new InvalidDataException($"Routes, line {at}{(r == null ? "" : " (" + r.Id + ")")}: {why}");
        float Number(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : throw Bad("not a number: " + s);
        void End()
        {
            if (r == null) return;
            if (r.Minutes > 0)
            {
                Stretch(); if (chapters.Count < 2 || chapters[^1].To is < 0.999f or > 1.001f) throw Bad("the chapters of an outing are 100 percent together");
                r = r with { Km = r.Minutes / 60 * 25, Chapters = [.. chapters] }; laps.Add([chapters[0].Through[0], .. chapters.SelectMany(c => c.Through).Where(n => n != chapters[0].Through[0]).Distinct()]);
            }
            if (laps.Count == 0 || r.Km <= 0 || r.Says == "") throw Bad("needs says, km and a lap");
            r = r with { Laps = [.. laps], Parts = [.. parts.OrderBy(p => p.From)] };
            foreach (var kind in parts.GroupBy(p => p.What == Lies.Foe ? 9 : p.What is Lies.Hill or Lies.Mud or Lies.Cart ? (int)p.What : 8))
            {
                Part? last = null;
                foreach (var p in kind.OrderBy(p => p.From)) { if (last != null && p.From < last.To - 1e-4f && kind.Key != 9) throw Bad($"{last.Name} and {p.Name} lie on each other"); last = p; }
            }
            all.Add(r); laps.Clear(); parts.Clear(); r = null;
        }
        void Stretch() { if (goes == null) return; if (goes.Count < 3) throw Bad(chapters[^1].Name + " goes nowhere"); chapters[^1] = chapters[^1] with { Through = [.. goes] }; goes = null; }
        foreach (string raw in text.Split('\n'))
        {
            at++;
            string s = raw.Trim(); if (s.Length == 0 || s[0] == '#') continue;
            var w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (w[0] == "route")
            {
                End();
                if (w.Count != 2 || all.Any(o => o.Id == w[1])) throw Bad("route needs an id of its own");
                r = new(w[1], w[1], "", 0, 1, 0, Hour.Day, [], [], default, [], null, false); chapters.Clear(); goes = null; continue;
            }
            if (w[0] == "loop") { if (r != null || w.Count < 4 || !loops.TryAdd(w[1], [.. Places(w.Skip(2))])) throw Bad("loops stand before the first route, with a name of their own and places"); continue; }
            if (r == null) throw Bad("nothing goes before the first route");
            int times = 1;
            if (w[0][^1] == 'x' && int.TryParse(w[0][..^1], out int n) && n > 1) { times = n; w.RemoveAt(0); }
            if (w.Count == 0) throw Bad("nothing to repeat");
            if (w.Count < 2 && w[0] != "both") throw Bad("half a line");
            switch (w[0])
            {
                case "name": r = r with { Name = s[5..].Trim() }; continue;
                case "says": if (w.Count - 1 > MostWords) throw Bad($"more than {MostWords} words"); r = r with { Says = s[5..].Trim() }; continue;
                case "km": r = r with { Km = Number(w[1]) }; continue;
                case "agility": r = r with { Agility = (int)Number(w[1]) }; continue;
                case "seals": r = r with { Seals = (int)Number(w[1]) }; continue;
                case "hour": r = r with { Hour = Enum.TryParse(w[1], true, out Hour h) ? h : throw Bad("no such hour: " + w[1]) }; continue;
                case "race": r = r with { Riders = (int)Number(w[1]) }; if (r.Riders is < 5 or > 19) throw Bad("a race has 5 to 19 others"); continue;
                case "hours": r = r with { Hours = [.. w.Skip(1).Select(h => Enum.TryParse(h, true, out Hour one) ? one : throw Bad("no such hour: " + h))] }; continue;
                case "wind": if (w.Count < 3) throw Bad("wind needs metres a second and where from"); r = r with { Wind = (Number(w[1]), w[2] switch { "north" => 0, "east" => 90, "south" => 180, "west" => 270, _ => Number(w[2]) }) }; continue;
                case "finds": foreach (string f in w.Skip(1)) if (!Items.All.ContainsKey(f + "0")) throw Bad("nobody finds " + f); r = r with { Finds = [.. w.Skip(1)] }; continue;
                case "first": if (!Items.All.ContainsKey(w[1])) throw Bad("no such item: " + w[1]); r = r with { Prize = (w[1], w.Count > 2 ? (int)Number(w[2]) : 1) }; continue;
                case "both": r = r with { Both = true }; continue;
                case "minutes": r = r with { Minutes = Number(w[1]) }; continue;
                case "company": r = r with { Company = w[1] == "yes" }; continue;
                case "chapter":
                {
                    Stretch(); if (r.Minutes <= 0) throw Bad("only outings have chapters, and minutes come first"); float before = chapters.Count > 0 ? chapters[^1].To : 0; int k = 3;
                    if (w.Count < 4 || !Enum.TryParse(w[2], true, out Hour hour)) throw Bad("chapter PERCENT HOUR [rain|market|wind SPEED FROM] NAME"); Happening air = new(Luck.None, default, "");
                    if (w[3] == "rain") (air, k) = (new(Luck.Rain, default, "Rain: the road is slow"), 4); else if (w[3] == "market") (air, k) = (new(Luck.Market, default, "Market day: twice the bags"), 4);
                    else if (w[3] == "wind") { float from1 = Array.IndexOf(["north", "north_east", "east", "south_east", "south", "south_west", "west", "north_west"], w[5]) * 45; if (from1 < 0) throw Bad("no such wind: " + w[5]); (air, k) = (new(Luck.Wind, (Number(w[4]), from1), $"Wind from the {Track.From(from1)}"), 6); }
                    chapters.Add(new(string.Join(' ', w.Skip(k)), before, before + Number(w[1]) / 100, hour, air, [])); goes = []; continue;
                }
                case "go": if (goes == null) throw Bad("go belongs to a chapter"); goes.AddRange(Places(w.Skip(1))); continue;
                case "lap": laps.Add([.. Places(w.Skip(1))]); continue;
            }
            if (!Enum.TryParse(w[0], true, out Lies what)) throw Bad("no such thing on a route: " + w[0]);
            List<float> numbers = []; int i = 1;
            while (i < w.Count && float.TryParse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) { numbers.Add(v); i++; }
            string name = string.Join(' ', w.Skip(i));
            if (name == "") throw Bad(w[0] + " needs a name");
            if (what == Lies.Foe && !Foes.Knows(name)) throw Bad("no such foe: " + name);
            int needs = what is Lies.Foe or Lies.Sprint ? 1 : what is Lies.Hill or Lies.Cart ? 3 : 2;
            if (numbers.Count < needs) throw Bad($"{w[0]} needs {needs} numbers");
            float from = numbers[0] / 100, to = needs == 1 ? from : numbers[1] / 100;
            float[] much = [.. numbers.Skip(2).Select(x => what == Lies.Hill ? x / 100 : x)];
            if (from < 0 || to > 1 || to < from || needs > 1 && to == from) throw Bad("places are percent of the way, the smaller first");
            if (what == Lies.Hill && much.Any(x => MathF.Abs(x) > Steepest)) throw Bad($"steeper than {Steepest:P0}");
            var (c0, c1) = chapters.Count > 0 ? (chapters[^1].From, chapters[^1].To) : (0, 1); for (int k = 0; k < times; k++) parts.Add(new(what, c0 + (c1 - c0) * (k + from) / times, c0 + (c1 - c0) * (k + to) / times, much, name));
        }
        End();
        return all;
    }

    /// <summary>The routes that can be ridden on these roads. One that names a place this map does not have is left out, so one file may serve several maps.</summary>
    public static List<Route> For(Roads roads, string file)
    {
        if (!File.Exists(file)) return [];
        var fit = Read(File.ReadAllText(file)).Where(r => r.Laps.All(l => l.All(n => Array.IndexOf(roads.Nodes, n) >= 0)));
        return [.. fit.SelectMany(r => r.Both ? new[] { r, r.Back } : [r]).OrderBy(r => r.Agility)];
    }
}

/// <summary>One road of the way, ridden in one direction. Metres are ridden ones, counted from the start of the route.</summary>
public readonly record struct Leg(int Road, bool Forward, float Start, float End, int Lap);

/// <summary>
/// A route laid on the roads of a map: which turn follows which, and what the legs feel where. Everything the screen promises about a route is worked out here,
/// with the same speed model the ride uses.
/// </summary>
public sealed class Track
{
    public readonly Route Route; public readonly Leg[] Legs; public readonly float[] LapEnds; public readonly float Climb;
    /// <summary>Every lap asks the same, so their times can stand beside each other.</summary>
    public readonly bool SameLaps; readonly Roads _roads;
    public float Length => Legs[^1].End;
    /// <summary>What happens on each lap. Long routes have something else on every lap but the first and the last.</summary>
    public readonly Happening[] Happens;
    public Happening Now(float metres) => Happens[LapAt(metres)];
    static Happening[] Lucks(Route r, int laps)
    {
        var all = new Happening[laps]; uint d = 17; foreach (char c in r.Id) d = d * 31 + c;
        for (int i = 0; i < laps; i++)
        {
            all[i] = new(Luck.None, r.Wind, ""); if (r.Km < 6 || i == 0 || i == laps - 1) continue;
            d = d * 1664525 + 1013904223; var last = all[i - 1].What; var what = (Luck)(1 + (d >> 9) % 3); if (what == last) what = (Luck)(1 + ((int)what + (int)(d >> 20) % 2) % 3);
            // a route about wind keeps its own
            if (what == Luck.Wind && r.Wind.Speed > 0) what = last == Luck.Rain ? Luck.Market : Luck.Rain;
            int from = (int)((d >> 13) % 8) * 45; float speed = 3 + (d >> 17) % 3;
            all[i] = what switch { Luck.Wind => new(what, (speed, from), $"Wind now from the {From(from)}"), Luck.Rain => new(what, r.Wind, "Rain: the road is slow"), _ => new(what, r.Wind, "Market day: twice the bags") };
        }
        return all;
    }
    public static string From(float d) => new[] { "north", "north east", "east", "south east", "south", "south west", "west", "north west" }[(int)MathF.Round(d / 45) % 8];
    /// <summary>What is asked for or waits, in the order it comes, in metres.</summary>
    public readonly (Part Part, float From, float To)[] Asks;
    /// <summary>A sprint is this long wherever it lies: about twenty seconds. Anything longer would break the rule that nobody is asked to go all out for more than forty.</summary>
    public const float SprintLong = 190;

    /// <summary>How much of every slope this rider gets, 1 for all of it.</summary>
    public readonly float Share;
    /// <summary>
    /// Hills are cut to the rider: whoever holds two and a half watts a kilogram for an hour gets them whole, weaker legs a share, so that a hill is a hill for everybody and a wall for nobody.
    /// Rounded, so that a new guess about somebody's power does not make a new route every week.
    /// </summary>
    public static float ShareFor(in Mover m) => m.OnFoot ? 1 : MathF.Round(Math.Clamp(MathF.Pow(m.Ftp / m.Mass / 2.5f, 1.4f), 0.3f, 1) * 10) / 10;

    /// <param name="until">For an outing the metres where its chapters end; left out they are its shares of <see cref="Route.Km"/>. <param name="start">The place it sets off from, or -1 for its own.</param></param>
    public Track(Roads roads, Route route, float share = 1, float[]? until = null, int start = -1)
    {
        (_roads, Route, Share) = (roads, route, share);
        var legs = new List<Leg>(); var ends = new List<float>(); float at = 0;
        int Node(string n) => Array.IndexOf(roads.Nodes, n);
        int here = start >= 0 ? start : Node(route.Laps[0][0]);
        // where a road ends one looks once and turns round, and between places the way is the one that wasn't ridden just now
        var dead = new HashSet<int>(); float[]? last = route.Chapters.Length == 0 ? null : new float[roads.All.Length * 2]; if (last != null) Array.Fill(last, -1e6f);
        for (int i = 0; i < route.Chapters.Length; i++)
        {
            // from the second round on only every third place is asked for, and what lies between is up to the roads that have rested longest
            // until it has gone far enough, wherever that is: a stretch is no lap, and the next one goes on from there
            int[] through = [.. route.Chapters[i].Through.Select(Node)]; float to = until?[i] ?? route.Chapters[i].To * route.Km * 1000; for (int k = 0; k < 5000 && (at < to || i == 0 && k == 0); k++) { int goal = through[k % through.Length], round = k / through.Length; if (round > 0 && (k + round) % 3 > 0) continue; if (Array.FindAll(roads.All, r => r.From == goal || r.To == goal).Length < 2 && !dead.Add(goal)) continue; Lead(goal, i); } ends.Add(at);
        }
        if (route.Chapters.Length > 0)
        {
            // what lies on a stretch, and its hour, stay where they are on it, however long it has become
            var were = route.Chapters; var now = were.Select((c, i) => c with { From = i == 0 ? 0 : ends[i - 1] / at, To = ends[i] / at }).ToArray(); Route = route = route with { Km = at / 1000, Chapters = now, Parts = [.. route.Parts.Select(p => { int c = Of(p); return p with { From = Put(c, p.From), To = Put(c, p.To) }; })] };
            int Of(Part p) { float mid = (p.From + p.To) / 2; for (int i = 0; i < were.Length; i++) if (mid < were[i].To || i == were.Length - 1) return i; return 0; } float Put(int c, float s) => Math.Clamp(now[c].From + (s - were[c].From) / (were[c].To - were[c].From) * (now[c].To - now[c].From), 0, 1);
        }
        else for (int lap = 0; lap < 1000; lap++)
        {
            var through = route.Laps[lap % route.Laps.Length]; float before = at;
            foreach (int to in through.Skip(lap == 0 ? 1 : 0).Append(route.Laps[(lap + 1) % route.Laps.Length][0]).Select(n => n is string s ? Node(s) : 0)) Lead(to, lap);
            if (at == before) throw new InvalidDataException(route.Id + ": a lap that leads nowhere");
            ends.Add(at);
            // whole laps, as close to the wished length as they come
            if (at + (at - before) / 2 >= route.Km * 1000) break;
        }
        if (route.Chapters.Length == 0 && here != Node(route.Laps[0][0])) { Lead(Node(route.Laps[0][0]), ends.Count - 1); ends[^1] = at; }
        (Legs, LapEnds) = ([.. legs], [.. ends]); Happens = route.Chapters.Length > 0 ? [.. route.Chapters.Select(c => c.Weather)] : Lucks(route, LapEnds.Length);
        Asks = [.. route.Parts.Where(p => p.What is not (Lies.Hill or Lies.Cart or Lies.Mud)).Select(p => p.What == Lies.Sprint ? (p, MathF.Max(0, MathF.Min(p.From * at, at - SprintLong)), MathF.Min(at, MathF.Max(p.From * at + SprintLong, 0))) : (p, p.From * at, p.To * at))];
        for (float m = 0; m < at; m += 5) Climb += MathF.Max(0, Slope(m) * 5);

        float LapSlope(int i) { float from = i == 0 ? 0 : LapEnds[i - 1], sum = 0; for (int k = 0; k < 20; k++) sum += Hill(from + (LapEnds[i] - from) * (k + 0.5f) / 20); return sum / 20; }
        SameLaps = route.Chapters.Length == 0 && route.Laps.Length == 1 && Happens.All(h => h.What == Luck.None) && Enumerable.Range(0, LapEnds.Length).All(i => MathF.Abs(LapSlope(i) - LapSlope(0)) < 0.004f);

        void Lead(int to, int lap)
        {
            if (here == to) return;
            foreach (var (road, forward) in Way(roads, here, to, legs.Count > 0 ? (legs[^1].Road, legs[^1].Forward) : null, last == null ? null : s => 1 + 1.6f * MathF.Exp((last[s] - at) / 5000) + 0.8f * MathF.Exp((last[s ^ 1] - at) / 5000))) { if (last != null) last[road * 2 + (forward ? 0 : 1)] = at; float far = roads.All[road].Length / Play.Pace; legs.Add(new(road, forward, at, at + far, lap)); at += far; }
            here = to;
        }
    }

    /// <summary>The shortest way that never turns round in the road, unless the road ends there.</summary>
    static List<(int Road, bool Forward)> Way(Roads roads, int from, int to, (int Road, bool Forward)? came, Func<int, float>? tired = null)
    {
        int n = roads.All.Length * 2; var far = new float[n]; Array.Fill(far, float.MaxValue); var before = new int[n]; Array.Fill(before, -1); var line = new PriorityQueue<int, float>();
        int Leaves(int s) => s % 2 == 0 ? roads.All[s / 2].From : roads.All[s / 2].To; int Enters(int s) => s % 2 == 0 ? roads.All[s / 2].To : roads.All[s / 2].From;
        int Roads(int node) => roads.All.Count(r => r.From == node || r.To == node);
        float Long(int s) => roads.All[s / 2].Length * (tired?.Invoke(s) ?? 1);
        // the end of a road is a legal place to turn, but nobody rides there for that alone
        float Back(int s, int t) => tired != null && t == (s ^ 1) ? 700 : 0;
        bool Turns(int last, int s) => last / 2 == s / 2 && last != s && Roads(Leaves(s)) > 1;
        int first = came is { } c ? c.Road * 2 + (c.Forward ? 0 : 1) : -1;
        for (int s = 0; s < n; s++) if (Leaves(s) == from && (first < 0 || !Turns(first, s))) { far[s] = Long(s); line.Enqueue(s, far[s]); }
        while (line.TryDequeue(out int s, out float d))
        {
            if (d > far[s]) continue;
            if (Enters(s) == to) { var way = new List<(int, bool)>(); for (int k = s; k >= 0; k = before[k]) way.Insert(0, (k / 2, k % 2 == 0)); return way; }
            for (int t = 0; t < n; t++) if (Leaves(t) == Enters(s) && !Turns(s, t) && d + Long(t) + Back(s, t) < far[t]) { far[t] = d + Long(t) + Back(s, t); before[t] = s; line.Enqueue(t, far[t]); }
        }
        throw new InvalidDataException($"No way from {roads.Nodes[from]} to {roads.Nodes[to]}");
    }

    public int LegAt(float metres) { int lo = 0, hi = Legs.Length - 1; while (lo < hi) { int m = (lo + hi) / 2; if (Legs[m].End <= metres) lo = m + 1; else hi = m; } return lo; }
    /// <summary>The place in the world, the way ahead there, level, and to the right of it.</summary>
    public (Vector3 At, Vector3 Ahead) At(float metres, float across = 0)
    {
        metres = Math.Clamp(metres, 0, Length); var l = Legs[LegAt(metres)]; var road = _roads.All[l.Road]; float along = (metres - l.Start) * Play.Pace;
        var (at, ahead) = road.Where(l.Forward ? along : road.Length - along); if (!l.Forward) ahead = -ahead;
        var flat = Vector3.Normalize(new(ahead.X, 0, ahead.Z));
        return (at + new Vector3(flat.Z, 0, -flat.X) * across, ahead);
    }
    public int LapAt(float metres) => Legs[LegAt(metres)].Lap;

    static float Inside(Part p, float share, out float along) { along = p.To > p.From ? (share - p.From) / (p.To - p.From) : 0; return along; }
    public Part? On(Lies what, float metres) { float s = metres / Length; foreach (var p in Route.Parts) if (p.What == what && s >= p.From && s < p.To) return p; return null; }
    /// <summary>The hill that is only in the legs.</summary>
    public float Hill(float metres)
    {
        if (On(Lies.Hill, metres) is not { } p) return 0;
        Inside(p, metres / Length, out float along);
        // one slope leads into the next, and both ends come gently
        float x = along * p.Much.Length - 0.5f; int i = (int)MathF.Floor(x); float a = i < 0 ? p.Much[0] : p.Much[Math.Min(i, p.Much.Length - 1)], b = i + 1 >= p.Much.Length ? p.Much[^1] : p.Much[i + 1];
        float edge = MathF.Min(1, MathF.Min(along, 1 - along) * (p.To - p.From) * Length / 25);
        return (a + (b - a) * (x - i)) * edge * Share;
    }
    /// <summary>What the legs feel: on a hill of the route just what it says, whatever the land does there; elsewhere the land.</summary>
    float Felt(float metres, float ground)
    {
        ground = Math.Clamp(ground, -Most, Most);
        if (On(Lies.Hill, metres) is null) return ground * Share; float h = Hill(metres), edge = MathF.Min(1, MathF.Abs(h) / 0.02f); return h + ground * Share * (1 - edge);
    }
    /// <summary>The land, a cart and the wind together never feel steeper than this. Only a route's own hill may.</summary>
    public const float Most = 0.09f;
    /// <summary>The land's own slope in the direction ridden.</summary>
    public float Ground(float metres) { metres = Math.Clamp(metres, 0, Length); var l = Legs[LegAt(metres)]; var road = _roads.All[l.Road]; float along = (metres - l.Start) * Play.Pace; return l.Forward ? road.Slope(along) : -road.Slope(road.Length - along); }
    /// <summary>The same as wheels feel it: on from one road to the next without a step.</summary>
    public float Level(float metres) { const float Even = Road.Few / Play.Pace; float from = MathF.Max(0, metres - Even), to = MathF.Min(Length, metres + Even); return Road.Rise(At(to).At.Y - At(from).At.Y, (to - from) * Play.Pace); }
    /// <summary>Metres to the left and right of the middle in which one can ride there.</summary>
    public (float Left, float Right) Room(float metres) { metres = Math.Clamp(metres, 0, Length); var l = Legs[LegAt(metres)]; var road = _roads.All[l.Road]; float along = (metres - l.Start) * Play.Pace; if (l.Forward) return road.Room(along); var (a, b) = road.Room(road.Length - along); return (b, a); }
    public float Slope(float metres) => Felt(metres, Ground(metres));
    public float Cart(float metres) => On(Lies.Cart, metres)?.Much[0] ?? 0;
    /// <summary>Metres a second in the face, below 0 from behind.</summary>
    public float Wind(float metres, Vector3 ahead) { var wind = Now(metres).Wind; float from = wind.From * MathF.PI / 180; return wind.Speed * (ahead.X * MathF.Sin(from) + ahead.Z * MathF.Cos(from)) / MathF.Max(0.2f, MathF.Sqrt(ahead.X * ahead.X + ahead.Z * ahead.Z)); }

    /// <summary>What the wind at this speed is worth as a slope: that is the only way a trainer can say it.</summary>
    public static float AsSlope(float wind, float speed, float mass)
    {
        float air = speed + wind, more = 0.5f * RideModel.Air * RideModel.DragArea * (air * MathF.Abs(air) - speed * speed);
        return Math.Clamp(more / (mass * RideModel.Gravity), -0.03f, 0.05f);
    }

    /// <summary>What lies under the wheels here, for the pedals and for the speed alike.</summary>
    /// <param name="ground">The slope of the land under the rider.</param>
    public BikeAsk Feels(float metres, float ground, Vector3 ahead, Surface surface, float speed, float mass, float draft)
    {
        bool mud = On(Lies.Mud, metres) != null; float cart = Cart(metres), slope = Felt(metres, ground);
        // a cart weighs on every slope, and its small wheels roll badly
        float extra = AsSlope(Wind(metres, ahead), speed, mass) + (cart > 0 ? cart / mass * (MathF.Max(0, slope) + 0.02f) : 0) + (mud ? 0.018f * Share : Now(metres).What == Luck.Rain ? 0.005f * Share : 0);
        // carts, mud and wind never turn a hill into a wall
        extra = MathF.Min(extra, MathF.Max(0, Most * Share - slope));
        return BikeAsk.Road(slope, mud ? Surface.Gravel : surface, draft, extra);
    }
    public static Surface Under(Roads roads, Vector3 at) => roads.Wild(at) ? Surface.Dirt : Surface.Cobbles;
}

/// <summary>Who rides it, for telling times before the start.</summary>
public readonly record struct Mover(float Ftp, float Mass, float Roll, bool OnFoot, bool Walks = false)
{
    public float Step(float speed, float dt, float effort, in BikeAsk road, float brake = 0) => OnFoot
        ? Body.RunModel.Step(speed, dt, effort, road.Slope + road.ExtraSlope, Walks)
        : RideModel.Step(speed, dt, effort * Ftp, Mass, road, brake);
}

/// <summary>A route ridden on paper by somebody with these legs at one effort.</summary>
public sealed class Forecast
{
    public readonly float Effort, Seconds; readonly List<(float Time, float Metres)> _way = [(0, 0)];
    public IReadOnlyList<(float Time, float Metres)> Way => _way;
    /// <summary>For a ride that nobody times.</summary>
    public static readonly Forecast None = new(); Forecast() { (Effort, Seconds) = (0.7f, 60); _way.Add((60, 300)); }
    /// <param name="draft">How much of the wind others keep off.</param><param name="dt">Seconds in one step; longer ones will do where only the whole is wanted.</param>
    public Forecast(Track t, Roads roads, in Mover legs, float effort, float draft = 0, float dt = 0.5f)
    {
        Effort = effort; float v = 5, m = 0, s = 0; int n = 0;
        while (m < t.Length && s < 86400)
        {
            var (at, ahead) = t.At(m);
            v = legs.Step(v, dt, effort, t.Feels(m, t.Ground(m), ahead, Track.Under(roads, at), v, legs.Mass, draft)); s += dt; m += v * dt * legs.Roll;
            v = MathF.Max(v, 0.5f);      // whoever can't ride it gets off and pushes
            if (++n % 4 == 0) _way.Add((s, MathF.Min(m, t.Length)));
        }
        Seconds = s - (v > 0 ? (m - t.Length) / (v * legs.Roll) : 0); _way.Add((Seconds, t.Length));
    }

    /// <summary>Seconds after which so many metres are done.</summary>
    public float When(float metres) { int lo = 0, hi = _way.Count - 1; if (hi <= 0) return 0; while (lo < hi - 1) { int m = (lo + hi) / 2; if (_way[m].Metres <= metres) lo = m; else hi = m; } var (a, b) = (_way[lo], _way[hi]); return b.Metres <= a.Metres ? b.Time : a.Time + (b.Time - a.Time) * Math.Clamp((metres - a.Metres) / (b.Metres - a.Metres), 0, 1); }
    /// <summary>Easy enough to talk, and easier the longer it lasts: what the pay is reckoned by.</summary>
    public static float Easy(float seconds) => MathF.Min(0.72f, Gold(seconds) * 0.8f);
    /// <summary>
    /// The effort that gold asks for, by how long it has to be held: 1.05 for two minutes, 0.95 for ten, 0.85 for an hour, 0.81 for two. Always something this rider
    /// could do on a good day, whatever their watts are, and never above what the game's own rules allow.
    /// </summary>
    public static float Gold(float seconds) => Math.Clamp(1.05f - 0.0588f * MathF.Log(MathF.Max(seconds, 60) / 120), 0.70f, 1.08f);
    public static float Silver(float seconds) => Gold(seconds) * 0.9f;
}

/// <summary>What a route pays, all of it from how long it takes this rider, so that a short one is never the clever one.</summary>
public readonly record struct Pay(float Minutes, double Lesson, int Coins, double First)
{
    /// <summary>Riding teaches Agility at seven tenths of what other work teaches its skill. The finish brings the rest.</summary>
    public const float Rest = 0.3f, AllGoals = 0.5f, SilverMore = 0.1f, GoldMore = 0.2f, TodayMore = 0.5f, MostFirst = 30;
    public static Pay Of(Route r, float seconds, int agility)
    {
        float minutes = seconds / 60; double rate = Levels.Pays(r.Agility, agility);
        // stealing makes about 42 coins a minute at the first tier; a route makes half of that, half of it on the road
        return new(minutes, minutes * Rest * rate, (int)(minutes * 21 * Math.Pow(2, r.Tier)), Math.Min(minutes, MostFirst) * rate);
    }
}
