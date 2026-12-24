using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>
/// The statistics: this outing, every one before it, whether it all leads somewhere, the bests, and everything together. As large and as calm as the options, because
/// they are read from the saddle too. Bike, feet and keyboard are never added up, and what no sensor told isn't there at all: no zeros, no guesses.
/// </summary>
sealed partial class OldScreen
{
    static readonly (string Name, string Icon)[] s_pages = [("Today", "icon_bike"), ("History", "sub_diaries"), ("Progress", "orb_xp"), ("Records", "medal_gold"), ("Lifetime", "orb_globe")];
    static readonly int[] s_zones = [0x8A8A8A, 0x3E7BD0, 0x35A045, 0xE0C020, 0xE07A20, 0xD02A20, 0xA848C8];
    static readonly string[] s_spans = ["5 seconds", "15 seconds", "30 seconds", "1 minute", "2 minutes", "5 minutes", "10 minutes", "20 minutes", "30 minutes", "1 hour"];
    const int StatW = AllW - 208, StatH = AllH - 70, Soft = 0xD8D0B0;
    int _stat, _span, _measure, _record, _listAt; bool _onFoot, _stands; Outing? _ride; double _read; readonly Dictionary<string, object?> _known = [];
    /// <summary>Every outing there was, with the one going on as the last: what somebody rides now counts now.</summary>
    IReadOnlyList<Outing> Every { get { if (!_known.TryGetValue("every", out object? e)) _known["every"] = e = P.Training.Now is { } o && o.Main.Metres >= 50 ? [.. P.Training.Ledger.Outings.All, o] : P.Training.Ledger.Outings.All.ToArray(); return (IReadOnlyList<Outing>)e!; } }

    /// <summary>Opens the statistics, over the first page as well: 0 now, 1 history, 2 progress, 3 records, 4 lifetime.</summary>
    public void AllStatistics(int page = -1) { if (page >= 0) _stat = page; (Pane, _fromAll, _ride) = (Pane.Statistics, false, null); D.Forget(); _stands = true; _known.Clear(); _painted = -1; }

    /// <summary>The key for them.</summary>
    public void ToggleStatistics() { if (Pane == Pane.Statistics) { _ride = null; Shut(); } else if (Pane != Pane.Summary) { P.Menu.Close(); AllStatistics(); } }

    /// <summary>What was ridden, shown before the first page comes back. False when there is too little to say, or when it is already there.</summary>
    public bool Sums()
    {
        if (Pane == Pane.Summary || P.Training.Now is not { } o || (o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0) + (o.Keys?.Seconds ?? 0) < Ledger.Least) return false;
        (Pane, P.Reading, _walksFirst) = (Pane.Summary, true, true); P.Menu.Close(); D.Forget(); _known.Clear(); _painted = -1; return true;
    }
    /// <summary>"Save and finish" on the summary.</summary>
    public Action? Finished;

    /// <summary>Something that takes adding up: worked out once a second, not in every picture.</summary>
    T Known<T>(string what, Func<T> tell) { if (Math.Abs(_clock - _read) > 1) { _known.Clear(); _read = _clock; } if (!_known.TryGetValue(what, out object? had)) _known[what] = had = tell(); return (T)had!; }

    // ---- how numbers are written

    static string Clock(double seconds) => RouteRide.Time(seconds);
    static string Hours(double seconds) => seconds < 3600 ? $"{seconds / 60:0} min" : $"{(int)(seconds / 3600)} h {(int)(seconds / 60) % 60:00}";
    static string Km(double metres) => metres < 999.5e3 ? $"{metres / 1000:0.0} km" : $"{metres / 1000:N0} km";
    static string When(DateTime d, string how) => d.ToString(how, CultureInfo.InvariantCulture);
    static string Day(DateTime d) => (DateTime.Today - d.Date).Days switch { 0 => "Today", 1 => "Yesterday", var n and < 300 when n > 0 => When(d, "ddd d MMM"), _ => When(d, "d MMM yyyy") };
    static string Many(long n, string one, string? more = null) => $"{n:N0} {(n == 1 ? one : more ?? one + "s")}";
    static string ByWay(Way w) => w switch { Way.Bike => "by bike", Way.Foot => "on foot", _ => "by keyboard" };
    static string WayIcon(Way w) => w switch { Way.Bike => "icon_bike", Way.Foot => "icon_foot", _ => "icon_keys" };
    static string FoeName(string id) { var f = Foes.List.FirstOrDefault(f => f.Id == id); return f == null ? id : f.Name; }
    static readonly string s_dots = "...";
    /// <summary>One line, cut at a word when it is too long.</summary>
    void Short(Face f, string s, int x, int y, int w, int ink, int big = 2)
    {
        if (f.Wide(s) * big > w) { while (s.Contains(' ') && f.Wide(s + s_dots) * big > w) s = s[..s.LastIndexOf(' ')].TrimEnd(',', '.', ':'); s += s_dots; } D.Text(f, s, x, y, ink, true, big);
    }
    void Said(string s, int x, ref int y, int w, int ink, Face? f = null) { foreach (string l in (f ?? D.Plain).Break(s, w / 2)) { D.Text(f ?? D.Plain, l, x, y, ink, true, 2); y += 27; } }
    void Choice(int x, int y, int w, string name, bool on, Action does) { Knob(x, y, w, 32, on); D.Middle(D.Plain, name, x, y + 2, w, on ? Tint.White : Tint.Orange, true, 2); D.Place(x, y, w, 32, new Option("Show", name, () => { does(); _known.Clear(); })); }

    // ---- the window

    /// <summary>The window of the statistics: nearly the whole screen, whatever size the interface has.</summary>
    (int X, int Y, int W, int H) Frame1() { int w = Math.Min(1160, W - 16), h = Math.Min(668, Tall - 12); return ((W - w) / 2, (Tall - h) / 2, w, h); }
    /// <summary>The rest of the screen steps back, so that nothing small competes with it.</summary>
    void Frame2(int x, int y, int w, int h) { C.Fill(0, 0, W, Tall, 0x0A0704, 150); D.Only(); D.TipSize = 2; D.Cover(0, 0, W, Tall); D.Framed(x, y, w, h); }

    void StatisticsPage()
    {
        var (x, y, w, h) = Frame1(); Frame2(x, y, w, h); int tw = (w - 28 - 40) / s_pages.Length; if (_stands) { _stands = false; D.Stand(x + 14 + _stat * tw + tw / 2, y + 30); }
        for (int i = 0; i < s_pages.Length; i++)
        {
            int n = i, tx = x + 14 + i * tw; Knob(tx, y + 12, tw - 6, 42, i == _stat); string name = s_pages[i].Name; int room = D.Bold.Wide(name) * 2 + 40, at = tx + (tw - 6 - room) / 2; C.Mid(Art[s_pages[i].Icon], at, y + 12, 32, 42); D.Text(D.Bold, name, at + 40, y + 19, i == _stat ? Tint.White : Tint.Orange, true, 2);
            D.Place(tx, y + 12, tw - 6, 42, new Option("Open", name, () => { (_stat, _ride, _listAt) = (n, null, 0); _known.Clear(); }));
        }
        bool on = D.Place(x + w - 46, y + 18, 30, 30, new Option("Close", "", () => { _ride = null; Shut(); })); C.Mid(Art[on ? "close_lit" : "close"], x + w - 46, y + 18, 30, 30); D.Rule(x + 7, y + 60, w - 14);
        int px = x + 16, py = y + 74, pw = w - 32, ph = h - 90;
        switch (_stat) { case 0: NowPage(px, py, pw, ph); break; case 1: HistoryPage(px, py, pw, ph); break; case 2: ProgressPage(px, py, pw, ph); break; case 3: RecordsPage(px, py, pw, ph); break; default: LifetimePage(px, py, pw, ph); break; }
    }

    // ---- what all pages are built from. Orange names a thing, white is its value, yellow a headline, green something won or beaten; the zones' colours stand only where watts are drawn

    /// <summary>The one thing a page says first: a line in letters that are read from across the room, and one plain line under it.</summary>
    /// <returns>Where the page goes on.</returns>
    int Headline(string big, string? small, int x, int y, int w, int ink = Tint.Yellow)
    {
        int size = D.Large.Wide(big) * 2 <= w ? 2 : 1; Short(D.Large, big, x, y, w, ink, size); y += size == 2 ? small != null ? 58 : 50 : 30; if (small != null) { Short(D.Plain, small, x, y, w, Tint.White); y += 30; } return y + 4;
    }
    /// <summary>A stone plate with one value. The name is small, the value large, and there is air between them.</summary>
    void Plate(int x, int y, int w, int h, string name, string value, string? under = null, int ink = Tint.White, string? icon = null)
    {
        D.Sunk(x, y, w, h); int left = x; if (icon != null && w > 170) { C.Mid(Art[icon], x + 8, y, 36, h); left += 40; } int room = w - (left - x), all = 24 + 32 + (under != null ? 26 : 0), ty = y + Math.Max(3, (h - all) / 2);
        D.Middle(D.Plain, name, left, ty, room, Tint.Orange, true, 2); int big = D.Bold.Wide(value) * 3 <= room - 12 && h >= Math.Max(74, all + 8) ? 3 : 2; D.Middle(D.Bold, value, left, ty + (big == 3 ? 26 : 29), room, ink, true, big); if (under != null) D.Middle(D.Plain, under, left, ty + (big == 3 ? 66 : 58), room, Soft, true, D.Plain.Wide(under) * 2 <= room ? 2 : 1);
    }
    /// <summary>What is within reach: its picture, its name, how much is left, and a bar that is nearly full.</summary>
    void Nearly(Near n, int x, int y, int w, int h = 46)
    {
        D.Sunk(x, y, w, h); C.Mid(Art[n.Icon], x + 4, y, 38, h); Short(D.Plain, n.What, x + 48, y + 2, w - 60 - D.Plain.Wide(n.Left) * 2 - 10, Tint.White); D.Right(D.Plain, n.Left, x + w - 10, y + 2, Tint.Yellow, true, 2); D.Bar(x + 48, y + h - 12, w - 58, 8, n.Share, 0x22A52A, 0x23201B);
    }
    /// <summary>A picture several times its size, for trophies.</summary>
    void Giant(Sprite? s, int mx, int my, int big, int shade = 255)
    {
        if (s == null) return; int x = mx - s.W * big / 2, y = my - s.H * big / 2;
        for (int v = 0; v < s.H; v++) for (int u = 0; u < s.W; u++) { uint p = s[u, v]; if (p >> 24 < 128) continue; int c = (int)(p & 255) * shade / 255 << 16 | (int)(p >> 8 & 255) * shade / 255 << 8 | (int)(p >> 16 & 255) * shade / 255; C.Fill(x + u * big, y + v * big, big, big, c); }
    }

    /// <summary>Something that isn't far away.</summary>
    readonly record struct Near(string Icon, string What, string Left, float Share);
    /// <summary>What the rider could reach next, the nearest first: a level, the week's hours, a best time in watts, a round number of kilometres.</summary>
    Near[] Nexts(int most = 3) => [.. Known("nexts", () =>
    {
        List<Near> all = [];
        // the skills this outing trained, or else those that lack the least
        var trained = P.Training.Now?.Earned.Points; var skills = Enum.GetValues<Skill>().Where(s => (int)s < Levels.Count && H.Points[(int)s] > 0 && Levels.Of(H.Points[(int)s]) < Levels.Most && (trained is not { Count: > 0 } || trained.ContainsKey(s.ToString())));
        foreach (var s in skills) { double p = H.Points[(int)s]; int l = Levels.Of(p); double from = Levels.Total(l), to = Levels.Total(l + 1); all.Add(new("skill_" + Low(s.ToString()), $"{s} {l + 1}", $"{Math.Ceiling(to - p):N0} XP", (float)((p - from) / (to - from)))); }
        all = [.. all.OrderByDescending(n => n.Share).Take(2)];
        var way = P.Training.Now?.Chief == Way.Foot ? Way.Foot : Way.Bike; var (done, goal) = Week(way); if (goal > 0 && done < goal) all.Add(new(WayIcon(way), "This week's goal", Hours(goal - done) + " left", done / (float)goal));
        if (Statistics.Milestone(Total.Of(Every, Way.Bike).Metres + Total.Of(Every, Way.Foot).Metres) is var (last, next, have) && have > 0) all.Add(new("map_flag", $"{next / 1000:N0} km", Km(next - have) + " left", (float)((have - last) / (next - last))));
        return all.OrderByDescending(n => n.Share).ToArray();
    }).Take(most)];
    /// <summary>Seconds moved this week, and how many the rider wants: what they set, or what is usual for them.</summary>
    (int Done, int Goal) Week(Way way) => Known("week" + way, () => (Statistics.Spans(Every, way, DateTime.Today, false, 1)[0].Sum.Seconds is var s ? (int)s : 0, _wants.WeekGoal > 0 ? _wants.WeekGoal * 60 : Statistics.Usual(Every, way, DateTime.Today)));

    /// <summary>What was best about an outing, the greatest first: each a headline and the line under it. Never empty, and never a reproach.</summary>
    (string Big, string Small, string Icon)[] Praise(Outing o) => Known("praise" + o.Start.Ticks, () =>
    {
        List<(int Weight, string Big, string Small, string Icon)> all = []; var m = o.Main; var before = Every.Where(b => b.Start < o.Start).ToArray();
        foreach (string q in o.Earned.Quests) all.Add((100, "Quest complete!", q, "tab_quests"));
        foreach (var (s, l) in o.Earned.Levels.OrderByDescending(l => l.Value[1])) all.Add((60 + l[1] / 4, $"{s} level {l[1]}!", l[1] - l[0] > 1 ? $"{l[1] - l[0]} {s} levels in one outing" : $"{o.Earned.Points.GetValueOrDefault(s):N0} XP earned", "skill_" + Low(s)));
        foreach (var r in o.Earned.Routes) if (r.Place == 1) all.Add((92, "You won!", $"{r.Name} in {Clock(r.Seconds)}", "medal_gold")); else if (r.Best) all.Add((84, "Best time!", $"{r.Name} in {Clock(r.Seconds)}", "sub_routes"));
        // a best is one only for somebody who has ridden a few times
        if (o.Power is { Estimated: false } p && before.Count(b => b.Power is { Estimated: false }) >= 3)
        {
            var late = before.Where(b => b.Day >= o.Day.AddDays(-42)).ToArray();
            foreach (var (i, w) in new[] { (7, 9), (5, 8), (3, 6), (0, 4) }) if (p.Bests[i] > 0) { float ever = Statistics.Best(before, i).Watts, six = Statistics.Best(late, i).Watts; if (ever > 0 && p.Bests[i] >= ever + 1) { all.Add((80 + w, $"Best {s_spans[i]} ever!", $"{p.Bests[i]:0} watts, {p.Bests[i] - ever:0} more than before", "medal_gold")); break; } if (six > 0 && p.Bests[i] >= six + 1) { all.Add((50 + w, $"Best {s_spans[i]} in six weeks", $"{p.Bests[i]:0} watts", "medal_silver")); break; } }
        }
        if (m.Seconds >= 600 && before.Where(b => b[o.Chief] != null && b.Grouped == o.Grouped).ToArray() is { Length: >= 3 } same && same.Max(b => b[o.Chief]!.Metres) is var far && m.Metres > far) all.Add((78, $"Farthest {(o.Chief == Way.Foot ? "run" : o.Grouped ? "group ride" : "ride")} ever!", $"{Km(m.Metres)}, {Km(m.Metres - far)} more than before", "medal_gold"));
        if (o.Earned.Finds.Count > 0) all.Add((40, "Found: " + o.Earned.Finds[0], o.Earned.Finds.Distinct().Count() is > 1 and var n ? $"and {Many(n - 1, "other thing")}" : "It is yours now", "map_flag"));
        string far1 = Km(m.Metres); all.Add((10, o.Chief switch { Way.Bike => $"{far1} ridden", Way.Foot => $"{far1} on foot", _ => $"{far1} by keyboard" }, Fair(o) ?? $"In {Hours(m.Seconds)}", WayIcon(o.Chief)));
        return all.OrderByDescending(a => a.Weight).Select(a => (a.Big, a.Small, a.Icon)).ToArray();
    });
    /// <summary>Held against outings about as long as this one, and only when that says something good or neutral.</summary>
    string? Fair(Outing o)
    {
        if (o.Chief == Way.Keys || Statistics.Similar(Every, o) is not { Count: >= 2 } s) return null; var m = o.Main;
        if (o.Power is { Estimated: false, Watts: > 0 } p && s.Watts > 0 && MathF.Round(p.Watts - s.Watts) is var w && w >= 1) return $"{w:0} watts more than your usual ride of this length";
        double faster = s.Speed > 0 ? m.Metres / Math.Max(1, m.Seconds) / s.Speed - 1 : 0; return faster >= 0.02 ? $"{faster * 100:0}% faster than your usual {(o.Chief == Way.Foot ? "run" : o.Grouped ? "group ride" : "ride")} of this length" : null;
    }
}
