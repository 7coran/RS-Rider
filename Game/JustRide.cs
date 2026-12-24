using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>A ride in numbers, told when it ends or changes. Points and levels are what riding taught meanwhile, without a word.</summary>
public sealed record Ridden(double Seconds, double Metres, double Climb, double Kilojoules, bool OnFoot, (Skill Skill, long Points)[] Learnt, (Skill Skill, int Level)[] Levels)
{
    public float Watts => Seconds < 1 ? 0 : (float)(Kilojoules * 1000 / Seconds);
}

/// <summary>
/// The door "Just ride": the same world, but nobody in it wants anything. One press and the bike rolls; a hand may steer, and need not. What was going on in the
/// adventure waits, down to the sentence somebody was in the middle of, and goes on when the rider changes over.
/// </summary>
public sealed partial class Play
{
    /// <summary>Only riding: no quests, no offers, nobody who starts anything.</summary>
    public bool JustRiding { get; private set; }
    /// <summary>Told when somebody goes through the other door, for whoever remembers it.</summary>
    public Action? Doors;
    Wander? _free; public Wander Free => _free ??= new(this, (ulong)Routes.Day * 31 + (ulong)Hero.Metres + 7);
    /// <summary>On no route while just riding: then the way and the hills are the ones made up on the way.</summary>
    public bool Loose => JustRiding && Routes.Now != RouteRide.Stage.On;

    /// <summary>Off for a ride, at once. A route that is being ridden goes on, everything else is let go.</summary>
    public void JustRide()
    {
        if (!JustRiding)
        {
            Tour.Hold(); Routes.Undetour(); Game.Calm(); Lead((Spot?)null); Menu.Close(); (Offer, Here, Bench, _again, _back, Sheet, Finished, Called) = (null, null, null, null, null, false, null, null);
            _talk = (Said, Choices, _after, [.. _lines], [.. _later], _picks); (Said, Choices, _after, _picks) = (null, [], [], null); _lines.Clear(); _later.Clear();
            (Goal, GoalName, GoalText) = (null, "", ""); JustRiding = Game.Quiet = true; _levels.Clear(); _points = [.. Hero.Points]; RidesSince = Time; _through = (_seconds, _metres, _up, _joules); Doors?.Invoke();
        }
        // a push to start with: nobody should have to look for the pedals to see that it goes
        if (Game.Doing == Doing.Riding) Speed = _earned = MathF.Max(Speed, Now.OnFoot ? 1.5f : 4);
    }
    /// <summary>Into the game with all it has. What was ridden is told, and what waited goes on.</summary>
    public void Adventure()
    {
        if (!JustRiding) return; if (Company != null) Routes.Leave();
        // what it taught and how far it went are both told since this door was opened, not since the first metre
        var (s0, m0, u0, j0) = _through; var sum = Sum() with { Seconds = _seconds - s0, Metres = _metres - m0, Climb = _up - u0, Kilojoules = (_joules - j0) / 1000 }; JustRiding = Game.Quiet = false; Menu.Close(); Riding.Drift = null; Lead((Spot?)null); Fresh(); Doors?.Invoke();
        // whatever was asked on the way and not answered yet has been answered with the first thing
        if (Choices.Length > 0 || _after.Length > 0) { var asked = Choices.Length > 0 ? Choices : _after; if (_picks == null) Game.Journal.Choose(asked[0]); (Choices, _after, _picks) = ([], [], null); }
        if (_talk is { } t) { (Said, Choices, _after, _picks) = (t.Said, t.Choices, t.After, t.Picks); foreach (var l in t.Lines) _lines.Enqueue(l); _later.AddRange(t.Later); _saidFor = 3; _chooseFor = 10; } _talk = null;
        _retold = true; foreach (var e in _heard.ToArray()) Hear(e); _retold = false; _heard.Clear();
        if (sum.Metres < 200) return; (Card, CardUntil) = (sum, Time + 14);
        Put($"You rode {Say(sum)}." + (sum.Learnt.Length > 0 ? $" It taught you {string.Join(", ", sum.Learnt.Select(l => $"{l.Points:N0} {l.Skill}"))} experience." : ""), Channel.Game, "", 0x0000B0);
        foreach (var (s, l) in sum.Levels.GroupBy(l => l.Skill).Select(g => g.Last())) Put($"Congratulations, your {s} level is now {l}.", Channel.Game, "", 0x0000B0);
    }
    /// <summary>The other door, in mid-ride and without a stop.</summary>
    public void Change() { if (JustRiding) Adventure(); else JustRide(); }

    /// <summary>Before the game closes: whoever was asked something and never answered has said the first thing, as when they wait too long.</summary>
    public void Settle()
    {
        var (choices, picks) = _talk is { } t ? (t.Choices.Length > 0 ? t.Choices : t.After, t.Picks) : (Choices.Length > 0 ? Choices : _after, _picks); (_talk, Choices, _after, _picks) = (null, [], [], null);
        if (choices.Length == 0) return; if (picks != null) picks(0); else Game.Journal.Choose(choices[0]);
    }
    /// <summary>What was found and finished on the way, told when the ride is over.</summary>
    readonly List<Event> _heard = [];

    (Line? Said, Choice[] Choices, Choice[] After, Line[] Lines, Line[] Later, Action<int>? Picks)? _talk;
    double[] _points = []; readonly List<(Skill, int)> _levels = []; double _seconds, _metres, _up, _joules; (double Seconds, double Metres, double Up, double Joules) _through; float _lift;
    /// <summary>When the riding began, so that nobody is told what was said before.</summary>
    public double RidesSince { get; private set; }
    /// <summary>The ride so far, whichever door it went through: as long as the file of the ride.</summary>
    public Ridden Sum() => new(_seconds, _metres, _up, _joules / 1000, Now.OnFoot, JustRiding ? [.. Enum.GetValues<Skill>().Select(s => (s, (long)(Hero.Points[(int)s] - _points[(int)s]))).Where(l => l.Item2 > 0).OrderByDescending(l => l.Item2)] : [], JustRiding ? [.. _levels] : []);
    /// <summary>The same for the screen, worked out twice a second.</summary>
    public Ridden Outing { get { if (_outing is not { } o || Math.Abs(Time - _outingAt) > 0.4) (_outing, _outingAt) = (o = Sum(), Time); return o; } }
    Ridden? _outing; double _outingAt;
    /// <summary>The next metre is the first of a new ride.</summary>
    public void Anew() { (_seconds, _metres, _up, _joules, _outing) = (0, 0, 0, 0, null); _through = default; _levels.Clear(); if (JustRiding) _points = [.. Hero.Points]; RidesSince = Time; }
    public Ridden? Card; public double CardUntil;
    /// <summary>"12.4 km in 31 minutes, 85 m up".</summary>
    public static string Say(Ridden r) => $"{Far(r.Metres, r.OnFoot)} in {RouteWords.Minutes((float)r.Seconds)}" + (r.Climb >= 5 ? $", {r.Climb:0} m up" : "");
    /// <summary>On foot the road is told as the feet know it.</summary>
    public static string Far(double metres, bool foot) => $"{metres / (foot ? Rider.Body.RunModel.Reach : 1) / 1000:0.0} km";

    /// <summary>Counts, and goes on with the free way.</summary>
    /// <param name="up">What the road rose or fell. As in the ride's file, half a metre has to be climbed before it counts, so that both say the same.</param>
    void Rolls(float dt, float metres, float up)
    {
        // on foot good wheels stretch the city, not the legs' own metres; Far takes the rest out
        float roll = Now.OnFoot && !ByKeys ? 1 / (Hero.Roll * Swift) : 1; _lift = Math.Max(0, _lift + up * roll / (Now.OnFoot && !ByKeys ? Rider.Body.RunModel.Reach : 1)); if (_lift > 0.5f) { _up += _lift; _lift = 0; }
        if (metres > 0.001f) { _seconds += dt; _metres += metres * roll; _joules += Now.Watts * dt; }
        if (JustRiding) Free.Step(Loose ? metres : 0); else if (Shown && !Riding.Stray) Free.Step(metres); else Riding.Drift = null;
    }
    /// <summary>What the bars and buttons do for somebody who only rides.</summary>
    void Pressed(Press press)
    {
        switch (press)
        {
            case Press.Ok: (Card, Routes.LastUntil) = (null, 0); break;
            case Press.UTurn or Press.Down: if (Company == null) Riding.Around(); break;
            case Press.Action1: Change(); break;
            case Press.Back or Press.Action3 or Press.Map: Menu.Open(); break;
        }
    }

    /// <summary>What there is to ride today besides a free ride, the best first, at most four. Every one begins at once, at its start.</summary>
    public Quick[] QuickRides()
    {
        // the page asks for every picture; the times on it are worked out once
        var key = (Routes.Legs, Routes.Book.Waits?.Route, Routes.Book.Waits?.Share ?? 0, Routes.Book.TodayDone + 7 * Routes.Outings.IndexOf(Routes.Ready!) + 77 * (Routes.Ready is { } ready ? Routes.Book.Halves.GetValueOrDefault(ready.Id)?.Clock.GetHashCode() ?? 0 : 0), Quick, Hero[Skill.Agility], Hero.Seals, Hero.Counts.GetValueOrDefault("race form"));
        if (_quick is { } had && had.Key.Equals(key)) return had.All;
        List<Quick> all = []; HashSet<string> told = [];
        var open = Routes.All.Where(r => Routes.Open(r) && r.Of == null).ToArray(); (Route Route, float Minutes)[] roads = [.. open.Where(r => r.Riders == 0).Select(r => (r, Minutes(r)))];
        if (Routes.Book.Waits is { } w && open.FirstOrDefault(r => r.Id == w.Route) is { } left) { float share = 1 - w.Share; Add(left, "Go on", true, share); }
        if (Outing1() is { } two) all.Add(two with { Go = () => { JustRide(); two.Go(); JustRide(); } });
        if (!Now.OnFoot) { told.Add(Tour1); all.Add(new("Automatic ride", Outing1() != null ? $"The same with {Race.Others} others" : $"With {Race.Others} others. You only pedal", "icon_bike", () => Automatic(Group))); }
        // one that fits before the shower and one that doesn't, those ridden least first
        if (roads.Where(r => r.Minutes is > 8 and < 26 && !told.Contains(r.Route.Id)).OrderBy(r => Routes.Finishes(r.Route.Id)).ThenBy(r => Math.Abs(r.Minutes - 18)).Select(r => r.Route).FirstOrDefault() is { } quick) Add(quick, "Short");
        if (Routes.Today is { } today && !told.Contains(today.Id)) Add(today, today.Riders > 0 ? "Today's race" : "Today's");
        if (open.Where(r => r.Riders > 0 && !told.Contains(r.Id)).OrderBy(r => Routes.Won(r.Id) > 0).ThenBy(Minutes).FirstOrDefault() is { } race) Add(race, $"Race of {race.Riders + 1}");
        if (roads.Where(r => r.Minutes > 35 && !told.Contains(r.Route.Id)).OrderBy(r => Routes.Finishes(r.Route.Id)).ThenBy(r => r.Minutes).Select(r => r.Route).FirstOrDefault() is { } far) Add(far, "Long");
        foreach (var (r, _) in roads.OrderBy(r => r.Minutes)) if (all.Count < 3 && !told.Contains(r.Id)) Add(r, "Route");
        QuickRace = all.FirstOrDefault(q => q.Line.Contains("race", StringComparison.OrdinalIgnoreCase)); Quick[] four = [.. all.Take(4)]; _quick = (key, four); return four;

        float Minutes(Route r) => Routes.Tell(r).Easy / 60 / Quick;
        void Add(Route r, string kind, bool again = false, float share = 1)
        {
            told.Add(r.Id); var t = Routes.Lay(r); float m = Minutes(r) * share; float up = t.Climb * share; string Line(bool climbs) => $"{kind}: {Far(t.Length * share, Now.OnFoot)}{(climbs && up >= 5 ? $", {up:0} m up" : "")}, {(m < 90 ? $"{MathF.Max(1, MathF.Round(m)):0} minutes" : $"{m / 60:0.0} hours")}";
            string line = Line(true); all.Add(new(r.Name, line.Length <= 48 ? line : Line(false), "map_route", () => { JustRide(); if (Routes.Begin(r, again)) JustRide(); }));
        }
    }
    /// <summary>The race that comes first, also when the four are full without it. QuickRides finds it.</summary>
    public Quick? QuickRace { get; private set; }
    ((Mover, string?, float, int, float, int, int, int) Key, Quick[] All)? _quick;
}
