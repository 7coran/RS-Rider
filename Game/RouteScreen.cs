using Rider.Bike.Company;
using Rider.Rules;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>The hills of a route as a row of bars, coloured by how steep they feel.</summary>
sealed class ProfileBars
{
    public readonly Element Box; readonly Element[] _bars; readonly float _high; readonly List<Element> _marks = []; readonly Element _me, _mine, _pacer; string _shown = "";
    public ProfileBars(Element to, string classes, int bars, float high)
    {
        Box = Ui.Box(to, "route-hills " + classes); _high = high; _bars = new Element[bars];
        for (int i = 0; i < bars; i++) { _bars[i] = Ui.Box(Box, "route-bar"); _bars[i].LeftPart = i / (float)bars; _bars[i].WidthPart = 1.04f / bars; }
        for (int i = 0; i < 24; i++) _marks.Add(Ui.Box(Box, "route-mark gone"));
        _pacer = Ui.Box(Box, "route-dot route-pacer"); _mine = Ui.Box(Box, "route-dot route-mine"); _me = Ui.Box(Box, "route-dot route-me");
    }
    static int Steep(float s) => s < -0.015f ? 0 : s < 0.015f ? 1 : s < 0.035f ? 2 : s < 0.055f ? 3 : s < 0.075f ? 4 : 5;

    public void Show(Track t, float from, float to)
    {
        string now = $"{t.Route.Id} {t.Share} {from:0} {to:0}"; if (now == _shown) return; _shown = now;
        int n = _bars.Length; Span<float> up = stackalloc float[n], slope = stackalloc float[n]; float at = 0, lo = 0, hi = 0, step = (to - from) / n;
        for (int i = 0; i < n; i++)
        {
            float sum = 0; int k = Math.Clamp((int)(step / 8), 1, 12); for (int j = 0; j < k; j++) sum += t.Slope(from + (i + (j + 0.5f) / k) * step);
            slope[i] = sum / k; at += slope[i] * step; up[i] = at; lo = MathF.Min(lo, at); hi = MathF.Max(hi, at);
        }
        // a flat road stays flat to look at: the scale never makes less than so much of it fill the box
        float scale = _high * 0.86f / MathF.Max(hi - lo, MathF.Max(25, (to - from) * 0.012f));
        for (int i = 0; i < n; i++) { _bars[i].Height = _high * 0.12f + (up[i] - lo) * scale; for (int s = 0; s < 6; s++) Ui.On(_bars[i], Kinds[s], Steep(slope[i]) == s); }
        int m = 0;
        foreach (var (p, a, _) in t.Asks) if (a >= from && a <= to && m < _marks.Count) { var e = _marks[m++]; Ui.On(e, "gone", false); Ui.On(e, "foe-mark", p.What == Lies.Foe); e.LeftPart = (a - from) / (to - from); }
        for (; m < _marks.Count; m++) Ui.On(_marks[m], "gone", true);
    }
    static readonly string[] Kinds = ["down", "flat", "s2", "s3", "s4", "s5"];
    public void Riders(float from, float to, float me, float? mine, float? pacer)
    {
        Put(_me, me); Put(_mine, mine); Put(_pacer, pacer);
        void Put(Element e, float? at) { bool there = at is { } a && a >= from && a <= to; Ui.On(e, "gone", !there); if (there) e.LeftPart = (at!.Value - from) / (to - from); }
    }
}

/// <summary>Everything flat about routes: the strip while riding, the list to choose from, and what the finish says.</summary>
sealed class RouteScreen
{
    readonly Play _play; readonly Element _strip, _done; readonly Label _lap, _clock, _gapMine, _gapPace, _now, _slope, _word, _leave; readonly ProfileBars _near; readonly Element _ask; readonly Bar _askBar = new("bar-ask");
    readonly Screen _list; readonly Label _name, _says, _count, _before, _after, _does, _state; readonly ProfileBars _whole; readonly Label[] _asks = new Label[8], _gives = new Label[8], _yours = new Label[6];
    readonly Label _doneName, _doneTime, _doneMedal; readonly Label[] _doneLines = new Label[6];
    static readonly string[] Medals = ["", "Bronze", "Silver", "Gold"];

    public RouteScreen(Stage stage, Element on, Play play)
    {
        _play = play;
        _strip = Ui.Box(on, "route");
        var top = Ui.Box(_strip, "route-top"); _lap = Ui.Text(top, "route-lap"); _gapPace = Ui.Text(top, "route-gap"); _gapMine = Ui.Text(top, "route-gap"); _clock = Ui.Text(top, "route-clock");
        _near = new(_strip, "route-near", 96, 74);
        var low = Ui.Box(_strip, "route-low"); _slope = Ui.Text(low, "route-slope"); _now = Ui.Text(low, "route-now");
        _ask = Ui.Box(_strip, "route-ask"); _ask.Add(_askBar);
        _word = Ui.Text(on, "route-word"); _leave = Ui.Text(on, "route-leave");

        _done = Ui.Box(on, "route-done"); var d = Ui.Window(_done, "route-done-box", null, out _); _doneName = Ui.Text(d, "route-done-name"); _doneTime = Ui.Text(d, "route-done-time"); _doneMedal = Ui.Text(d, "route-done-medal"); for (int i = 0; i < _doneLines.Length; i++) _doneLines[i] = Ui.Text(d, "route-line");

        _list = stage.Screen(21, "Hud", "Rider"); _list.Shown = false;
        var w = Ui.Window(_list, "routes", null, out _);
        var head = Ui.Box(w, "routes-head"); _before = Ui.Text(head, "routes-side"); _count = Ui.Text(head, "routes-count"); _after = Ui.Text(head, "routes-side routes-right");
        _name = Ui.Text(w, "routes-name"); _says = Ui.Text(w, "routes-says"); _state = Ui.Text(w, "routes-state");
        _whole = new(w, "route-whole", 150, 130);
        var row = Ui.Box(w, "routes-row");
        void Part(string name, Label[] to) { var p = Ui.Box(row, "routes-part"); Ui.Text(p, "page-head", name); for (int i = 0; i < to.Length; i++) to[i] = Ui.Text(p, "route-line"); }
        Part("It asks", _asks); Part("It gives", _gives); Part("Yours so far", _yours);
        var foot = Ui.Box(w, "routes-foot"); Ui.Text(foot, "routes-hint", "Lean or press left and right"); var ok = Ui.Box(foot, "routes-ok"); Ui.Key(ok, "Enter"); _does = Ui.Text(ok, "offer-text"); Ui.Text(foot, "routes-hint routes-right", "Back closes");
    }

    static string Km(float metres, bool foot) => foot ? $"{metres / Body.RunModel.Reach / 1000:0.0} km on foot" : $"{metres / 1000:0.0} km";
    static string Gap(string who, float s) => $"{who} {(s >= 0 ? "+" : "-")}{(MathF.Abs(s) >= 60 ? RouteRide.Time(MathF.Abs(s)) : $"{MathF.Abs(s):0}")}";
    static void Lines(Label[] to, IEnumerable<string> what) { int i = 0; foreach (string s in what.Take(to.Length)) { to[i].Text = s; Ui.On(to[i++], "gone", false); } for (; i < to.Length; i++) Ui.On(to[i], "gone", true); }

    public void Frame()
    {
        var p = _play; var r = p.Routes; bool on = r.Now == RouteRide.Stage.On && p.Game.Doing == Doing.Riding && !p.Menu.Shown;
        Ui.On(_strip, "gone", !on);
        if (on) Strip(r);
        bool word = p.Time < r.WordUntil && !p.Menu.Shown && p.Game.Fight == null; Ui.On(_word, "shown", word); if (word) _word.Text = r.Word;
        Ui.On(_leave, "gone", !(p.Riding.Leaving > 0.35f)); _leave.Text = "Keep holding to turn off. The route waits";
        Ui.On(_done, "gone", r.Last == null || p.Time > r.LastUntil || p.Menu.Shown || p.Game.Fight != null || p.Said != null);
        if (r.Last is { } l && p.Time <= r.LastUntil) Done(l);
        _list.Shown = p.Menu.Shown;
        if (p.Menu.Shown) List();
    }

    const float Window = 2600, Behind = 350;
    void Strip(RouteRide r)
    {
        var t = r.Track!; float me = r.Metres, from = t.Length <= Window ? 0 : Math.Clamp(MathF.Floor((me - Behind) / 25) * 25, 0, t.Length - Window), to = MathF.Min(t.Length, from + Window);
        _near.Show(t, from, to); _near.Riders(from, to, me, r.Clean && r.Mine != null ? r.Mine.At((float)r.Clock) : null, r.Clean && r.Pacer != null ? r.Pacer.At((float)r.Clock) : null);
        int laps = t.LapEnds.Length; float left = t.Length - me; bool foot = _play.Now.OnFoot;
        _lap.Text = (laps > 1 ? $"Lap {t.LapAt(me) + 1} of {laps}   " : "") + (left > 1000 ? Km(left, foot) + " to go" : $"{(int)(left / 10) * 10} m to go");
        _clock.Text = r.Clean ? RouteRide.Time(Math.Floor(r.Clock)) : "no time";
        Gaps(_gapMine, "Your best", r.Lead(r.Mine)); Gaps(_gapPace, r.PacerName, r.Lead(r.Pacer));
        void Gaps(Label to, string who, float? s) { Ui.On(to, "gone", s == null); if (s is not { } x) return; to.Text = Gap(who, x); Ui.On(to, "ahead", x >= 0); }

        float slope = r.Slope; _slope.Text = $"{(int)MathF.Round(slope * 100)}%"; Ui.On(_slope, "steep", slope > 0.045f);
        bool asks = r.Asking >= 0; Ui.On(_ask, "gone", !asks);
        if (asks)
        {
            var (part, _, end) = t.Asks[r.Asking]; bool good = RouteRide.Good(part.What, _play.Now); _askBar.Set(r.AskGoes); Ui.On(_ask, "good", good);
            _now.Text = $"{part.Name}: {RouteRide.How(part.What, foot)}  {(int)MathF.Max(0, end - me)} m"; return;
        }
        if (t.On(Lies.Hill, me) is { } hill) { _now.Text = $"{hill.Name}  {(int)((hill.To * t.Length - me) / 10) * 10} m left"; return; }
        if (t.On(Lies.Mud, me) is { } mud) { _now.Text = $"{mud.Name}: heavy going, {(int)((mud.To * t.Length - me) / 10) * 10} m left"; return; }
        // what comes next, if it comes soon
        float next = float.MaxValue; string says = "";
        void Soon(float at, string what) { if (at > me && at < next && at < me + 400) (next, says) = (at, what); }
        foreach (var q in t.Route.Parts) if (q.What is Lies.Hill or Lies.Mud) Soon(q.From * t.Length, q.Name);
        foreach (var (q, a, _) in t.Asks) Soon(a, q.What == Lies.Foe ? Foes.Of(q.Name).Name : q.Name);
        if (says != "") { _now.Text = $"In {(int)((next - me) / 10) * 10} m: {says}"; return; }
        float wind = t.Wind(_play.Riding.Ahead) * 3.6f;
        _now.Text = MathF.Abs(wind) > 7 ? $"Wind {MathF.Abs(wind):0} km/h {(wind > 0 ? "in your face" : "at your back")}" : t.On(Lies.Cart, me) is { } cart ? $"{cart.Name}: {cart.Much[0]:0} kg behind you" : "";
    }

    void Done(Result l)
    {
        _doneName.Text = l.Track.Route.Name; _doneTime.Text = l.Clean ? RouteRide.Time(l.Seconds) : "Finished";
        _doneMedal.Text = Medals[l.Medal] + (l.Medal > l.MedalBefore && l.MedalBefore > 0 ? ", new" : ""); for (int i = 1; i < 4; i++) Ui.On(_doneMedal, "medal" + i, l.Medal == i);
        var h = _play.Hero; int have = RoutePrizes.Medals(h);
        Lines(_doneLines, new[]
        {
            !l.Clean ? "It waited for you on the way, so there is no time" : l.Won > 0 ? $"{l.Won:0.0} s faster than your best" : l.Record ? "Your first time here: this is your ghost now" : "",
            l.Asked > 0 ? $"{l.Met} of {l.Asked} tasks met, {l.Found} bags found" : $"{l.Found} bags found",
            $"{l.Coins:N0} coins and {l.Lesson:N0} Agility experience",
            l.First ? "First time: the lesson counted extra" : "", l.Today ? "Route of the day: half as much again" : "",
            RoutePrizes.Next(h) is { } n ? $"{have} of {n.Medals} medals to the {Items.Of(n.Item).Name}{(l.Medal > 1 ? $" ({Medals[l.Medal].ToLower()} counts {l.Medal})" : "")}" : "",
        }.Where(s => s != ""));
    }

    int _at = -1; double _next;
    void List()
    {
        var m = _play.Menu; var r = m.List[m.At]; if (m.At == _at && _play.Time < _next && _play.Time > _next - 1) return; (_at, _next) = (m.At, _play.Time + 0.5);
        var routes = _play.Routes; var t = routes.Lay(r); var (pay, easy, silver, gold) = m.Told(r); bool foot = _play.Now.OnFoot, open = routes.Open(r); var h = _play.Hero;
        _before.Text = m.List[(m.At + m.List.Count - 1) % m.List.Count].Name; _after.Text = m.List[(m.At + 1) % m.List.Count].Name; _count.Text = $"{m.At + 1} of {m.List.Count}";
        _name.Text = r.Name; _says.Text = r.Says; bool today = r == routes.Today && routes.TodayPays;
        _state.Text = routes.Book.Waits is { } w && w.Route == r.Id ? $"Waits for you at {w.Share * 100:0}%" : today ? "Route of the day: pays half as much again" : open ? $"{Hard(easy, t.Climb)}, about {Minutes(easy)} at an easy pace" : "Not yet: " + routes.Shut(r); Ui.On(_state, "shut", !open);
        _whole.Show(t, 0, t.Length); bool here = routes.Now == RouteRide.Stage.On && routes.Track == t; _whole.Riders(0, t.Length, here ? routes.Metres : -1, null, null);
        float steep = 0; for (float x = 0; x < t.Length; x += t.Length / 200) steep = MathF.Max(steep, t.Slope(x));
        string Count(Lies what, string one, string many) { int n = t.Asks.Count(a => a.Part.What == what); return n == 0 ? "" : n == 1 ? one : $"{n} {many}"; }
        string foes = string.Join(", ", t.Asks.Where(a => a.Part.What == Lies.Foe).Select(a => Foes.Of(a.Part.Name).Name).GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key));
        string asked = string.Join(", ", new[] { Count(Lies.Sprint, "a sprint", "sprints"), Count(Lies.Spin, "quick legs once", "times quick legs"), Count(Lies.Grind, "heavy legs once", "times heavy legs"), Count(Lies.Steady, "an even stretch", "even stretches") }.Where(s => s != ""));
        float cart = r.Parts.Where(p => p.What == Lies.Cart).Select(p => p.Much[0]).DefaultIfEmpty().Max();
        Lines(_asks, new[]
        {
            Km(t.Length, foot) + (t.LapEnds.Length > 1 ? $" in {t.LapEnds.Length} laps" : ""), t.Climb < 15 ? "Flat" : $"{t.Climb:0} m up, steepest {steep * 100:0}%",
            r.Parts.Any(p => p.What == Lies.Hill) && t.Share < 1 ? $"Hills cut to your legs: {t.Share * 100:0}%" : "", asked == "" ? "" : "Tasks: " + asked, foes == "" ? "" : "In the way: " + foes,
            r.Wind.Speed > 0 ? $"Wind {r.Wind.Speed * 3.6f:0} km/h from the {From(r.Wind.From)}" : "", cart > 0 ? $"A cart of {cart:0} kg" : "", r.Hour == Hour.Day ? "" : r.Hour == Hour.Dawn ? "At first light" : r.Hour == Hour.Dusk ? "At dusk" : "In the dark",
        }.Where(s => s != ""));
        Lines(_gives, new[]
        {
            $"{pay.Coins:N0} coins, half of them on the road", $"{pay.Lesson:N0} Agility experience at the finish", asked == "" ? "" : "All tasks: half as much again",
            $"Silver under {RouteRide.Time(silver)}: a tenth more", $"Gold under {RouteRide.Time(gold)}: a fifth more", routes.Finishes(r.Id) > 0 ? "" : $"First time: {pay.First:N0} more Agility{(r.Prize is { } z ? $", {(z.Count > 1 ? z.Count + " " : "")}{Items.Of(z.Item).Name}" : "")}",
            r.Finds.Length > 0 ? "To find: " + string.Join(", ", r.Finds.Select(f => Items.Of(f + r.Tier).Name.ToLowerInvariant())) : "",
        }.Where(s => s != ""));
        var best = routes.Book.Of(t, foot); int medal = routes.Medal(r.Id);
        Lines(_yours, new[]
        {
            routes.Finishes(r.Id) is > 0 and var n ? $"Finished {n} {(n == 1 ? "time" : "times")}{(medal > 0 ? ", " + Medals[medal].ToLowerInvariant() : "")}" : "Never finished", best != null ? $"Best time {RouteRide.Time(best.Seconds)}" : "", best is { Lap: < 1e6f } && t.LapEnds.Length > 1 ? $"Best lap {RouteRide.Time(best.Lap)}" : "",
            RoutePrizes.Next(h) is { } next ? $"All routes: {RoutePrizes.Medals(h)} of {next.Medals} medals to the {Items.Of(next.Item).Name}" : $"All routes: {RoutePrizes.Medals(h)} medals", r.Both && routes.Finishes(r.Id) == 0 ? "Finish it to ride it backwards" : "",
        }.Where(s => s != ""));
        _does.Text = m.Does;
    }
    static string From(float d) => new[] { "north", "north east", "east", "south east", "south", "south west", "west", "north west" }[(int)MathF.Round(d / 45) % 8];
    static string Minutes(float s) => s < 5400 ? $"{MathF.Max(1, MathF.Round(s / 60)):0} minutes" : $"{s / 3600:0.0} hours";
    /// <summary>One word for time and hills together.</summary>
    public static string Hard(float seconds, float climb) => (seconds / 600 + climb / 70) switch { < 1.5f => "Easy", < 4 => "Fair", < 8 => "Hard", < 15 => "Very hard", _ => "Brutal" };
}
