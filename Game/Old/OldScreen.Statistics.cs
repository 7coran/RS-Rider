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
    static readonly (string Name, string Icon)[] s_pages = [("Now", "icon_bike"), ("History", "sub_diaries"), ("Progress", "orb_xp"), ("Records", "medal_gold"), ("Lifetime", "orb_globe")];
    static readonly int[] s_zones = [0x8A8A8A, 0x3E7BD0, 0x35A045, 0xE0C020, 0xE07A20, 0xD02A20, 0xA848C8];
    static readonly string[] s_spans = ["5 seconds", "15 seconds", "30 seconds", "1 minute", "2 minutes", "5 minutes", "10 minutes", "20 minutes", "30 minutes", "1 hour"];
    const int StatW = AllW - 208, StatH = AllH - 70, Soft = 0xD8D0B0;
    int _stat, _span, _measure, _record, _listAt, _broughtAt; bool _onFoot, _brought, _stands; Outing? _ride; double _read; readonly Dictionary<string, object?> _known = [];
    IReadOnlyList<Outing> Every => P.Training.Ledger.Outings.All;

    /// <summary>Opens the statistics, over the first page as well: 0 now, 1 history, 2 progress, 3 records, 4 lifetime.</summary>
    public void AllStatistics(int page = -1) { if (page >= 0) _stat = page; (Pane, _fromAll, _ride, _brought) = (Pane.Statistics, false, null, false); D.Forget(); _stands = true; _known.Clear(); _painted = -1; }

    /// <summary>The key for them.</summary>
    public void ToggleStatistics() { if (Pane == Pane.Statistics) { _ride = null; Shut(); } else if (Pane != Pane.Summary) { P.Menu.Close(); AllStatistics(); } }

    /// <summary>What was ridden, shown before the first page comes back. False when there is too little to say, or when it is already there.</summary>
    public bool Sums()
    {
        if (Pane == Pane.Summary || P.Training.Now is not { } o || (o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0) + (o.Keys?.Seconds ?? 0) < Ledger.Least) return false;
        (Pane, _brought, P.Reading, _walksFirst) = (Pane.Summary, false, true, true); P.Menu.Close(); D.Forget(); _known.Clear(); _painted = -1; return true;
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
    void Short(Face f, string s, int x, int y, int w, int ink)
    {
        if (f.Wide(s) * 2 > w) { while (s.Contains(' ') && f.Wide(s + s_dots) * 2 > w) s = s[..s.LastIndexOf(' ')].TrimEnd(',', '.', ':'); s += s_dots; } D.Text(f, s, x, y, ink, true, 2);
    }
    void Said(string s, int x, ref int y, int w, int ink, Face? f = null) { foreach (string l in (f ?? D.Plain).Break(s, w / 2)) { D.Text(f ?? D.Plain, l, x, y, ink, true, 2); y += 27; } }
    void Choice(int x, int y, int w, string name, bool on, Action does) { Knob(x, y, w, 32, on); D.Middle(D.Plain, name, x, y + 2, w, on ? Tint.White : Tint.Orange, true, 2); D.Place(x, y, w, 32, new Option("Show", name, () => { does(); _known.Clear(); })); }

    // ---- the window

    void StatisticsPage(int x, int y)
    {
        Sheet2(x, y, "Statistics"); if (_stands) { _stands = false; D.Stand(x + 98, y + 81 + _stat * 56); }
        for (int i = 0; i < s_pages.Length; i++)
        {
            int n = i, by = y + 56 + i * 56; Knob(x + 14, by, 168, 50, i == _stat); C.Mid(Art[s_pages[i].Icon], x + 18, by, 32, 50); D.Text(D.Bold, s_pages[i].Name, x + 52, by + 11, i == _stat ? Tint.White : Tint.Orange, true, 2);
            D.Place(x + 14, by, 168, 50, new Option("Open", s_pages[i].Name, () => { (_stat, _ride, _brought, _listAt) = (n, null, false, 0); _known.Clear(); }));
        }
        x += 194; int top = y + 56;
        switch (_stat) { case 0: NowPage(x, top); break; case 1: HistoryPage(x, top); break; case 2: ProgressPage(x, top); break; case 3: RecordsPage(x, top); break; default: LifetimePage(x, top); break; }
        x -= 194; bool on = D.Place(x + AllW - 34, y + 13, 21, 21, new Option("Close", "", () => { _ride = null; Shut(); })); C.Mid(Art[on ? "close_lit" : "close"], x + AllW - 34, y + 13, 21, 21);
    }
    void SummaryPage(int x, int y)
    {
        if (P.Training.Now is not { } o) { Shut(); return; }
        Sheet2(x, y, o.Chief switch { Way.Bike => "Your ride", Way.Foot => "Your run", _ => "Your outing" }); int by = y + AllH - 62;
        int n = P.JustRiding ? 3 : 2, bw = (AllW - 28 - (n - 1) * 12) / n;
        Large(x + 14, by, bw, "Save and finish", () => Finished?.Invoke()); Large(x + 26 + bw, by, bw, o.Chief == Way.Bike ? "Ride on" : "Go on", Shut); if (n == 3) Large(x + 38 + 2 * bw, by, bw, "Adventure", () => { Shut(); P.Change(); });
        Sheet(o, Day(Outings.Here(o.Start)) + When(Outings.Here(o.Start), ", H:mm"), Than(o, false), x + 14, y + 54, AllW - 28, AllH - 124);
    }

    void NowPage(int x, int y)
    {
        if (P.Training.Now is { } o) Sheet(o, o.Chief switch { Way.Bike => "This ride", Way.Foot => "This run", _ => "This outing" }, Than(o, true), x, y, StatW, StatH);
        else if (Every.Count > 0) { var last = Known("last", () => P.Training.Ledger.Outings.Whole(Every[^1])); Sheet(last, "Last time: " + Day(Outings.Here(last.Start)), Than(last, false), x, y, StatW, StatH); }
        else { D.Sunk(x, y, StatW, StatH); Words("Nothing yet. Pedal, jog or press W, and it is counted here from the first metre.", x + 60, y + 150, StatW - 120, Soft); }
    }

    /// <summary>The same again last time: better or not, in one line.</summary>
    string? Than(Outing o, bool going) => Known("than" + o.Start.Ticks, () =>
    {
        if (Statistics.Before(Every, o) is not { } b) return null; var (m, n) = (o.Main, b.Main); float w = o.Power is { Estimated: false, Watts: > 0 } p && b.Power is { Estimated: false, Watts: > 0 } q ? MathF.Round(p.Watts) - MathF.Round(q.Watts) : float.NaN;
        if (going) return $"Last time {Km(n.Metres)} in {Clock(n.Seconds)}" + (b.Power is { Watts: > 0 } l ? $" at {l.Watts:0} watts" : "");
        double far = m.Metres - n.Metres; string d = Math.Abs(far) < 50 ? "as far" : $"{Km(Math.Abs(far))} {(far > 0 ? "farther" : "shorter")}";
        return (float.IsNaN(w) ? "" : w == 0 ? "The same watts and " : $"{Math.Abs(w):0} watts {(w > 0 ? "more" : "less")} and ") + d + " than last time";
    });

    // ---- one outing

    /// <summary>One outing on one sheet, the same on every page: how it was, and on its other side what it brought.</summary>
    void Sheet(Outing o, string head, string? than, int x, int y, int w, int h, Action? back = null)
    {
        int end = y + h, hx = x; if (back != null) { D.Raised(x, y, 40, 32, D.Over(x, y, 40, 32)); C.Mid(Art["arrow_left"], x, y, 40, 32); D.Place(x, y, 40, 32, new Option("Back", "to all", back)); hx += 50; }
        // without watts there is no line to draw, and what it earned has the room
        bool any = !o.Earned.Nothing, earned = any && o.Power is { Watts: > 0 }; if (earned) { Choice(x + w - 230, y, 92, "Ride", !_brought, () => _brought = false); Choice(x + w - 134, y, 134, "Earned", _brought, () => _brought = true); }
        Short(D.Bold, head, hx, y + 2, x + w - hx - (earned ? 240 : 0), Tint.Yellow); y += 38;
        if (_brought && earned) { Brought(o.Earned, x, y, w, end - y); return; }

        var m = o.Main; var p = o.Power; List<(string Name, string Value)> all = [("Time", Clock(m.Seconds)), ("Distance", Km(m.Metres))]; string about = p is { Estimated: true } ? "about " : "";
        if (m.Climbed >= 1) all.Add(("Climbed", $"{m.Climbed:N0} m"));
        // a kilojoule at the pedals takes about one kilocalorie of food: legs are a quarter good
        if (o.Chief == Way.Bike && p is { Kilojoules: >= 1 }) all.Add(("Calories", $"{about}{p.Kilojoules:N0}")); if (o.Chief == Way.Bike && p is { Watts: > 0 }) { all.Add(("Average", $"{about}{p.Watts:0} W")); if (p.Weighted > 0) all.Add(("Normalised", $"{about}{p.Weighted:0} W")); }
        if (m.Cadence > 0) all.Add((o.Chief == Way.Foot ? "Steps" : "Cadence", o.Chief == Way.Foot ? $"{m.Cadence:0}/min" : $"{m.Cadence:0} rpm")); if (m.Heart > 0) all.Add(("Heart", $"{m.Heart:0} bpm"));
        if (all.Count == 7 && p is { Top: > 0 }) all.Insert(6, ("Highest", $"{about}{p.Top} W"));
        if (o.Chief != Way.Bike && m.Seconds > 0) all.Add(("Speed", $"{m.Metres / m.Seconds * 3.6:0.0} km/h"));
        int across = all.Count is 5 or 6 ? 3 : 4, tw = (w - (across - 1) * 6) / across;
        for (int i = 0; i < all.Count; i++) { int tx = x + i % across * (tw + 6), ty = y + i / across * 62; D.Sunk(tx, ty, tw, 58); D.Middle(D.Plain, all[i].Name, tx, ty + 2, tw, Tint.Orange, true, 2); D.Middle(D.Bold, all[i].Value, tx, ty + 28, tw, Tint.White, true, 2); }
        y += (all.Count + across - 1) / across * 62 + 2;

        var others = new[] { Way.Bike, Way.Foot, Way.Keys }.Where(k => k != o.Chief && o[k] is { Metres: >= 50 }).Select(k => $"{Km(o[k]!.Metres)} {ByWay(k)}").ToArray();
        if (than != null) { Short(D.Plain, than + ".", x + 4, y, w - 8, Soft); y += 29; } if (others.Length > 0) { Short(D.Plain, $"Also {string.Join(" and ", others)}, counted apart.", x + 4, y, w - 8, Soft); y += 29; }
        if (p is { Watts: > 0 } && p.Zones.Sum() > 0 && end - y > 110) { ZoneBar(p, x, end - 32, w); end -= 38; }
        if (!earned && any && end - y > 60) { Brought(o.Earned, x, y, w, end - y); return; }
        if (o.Lines is { } l && p is { Watts: > 0 } && end - y > 70) WattsLine(l, p, x, y, w, end - y);
        else if (o.Chief == Way.Bike && o.Lines == null && end - y > 70) { D.Sunk(x, y, w, end - y); Words(o.File == "" ? "This ride has no file, so there is no line to draw." : "The file of this ride is gone, so there is no line to draw.", x + 30, y + (end - y) / 2 - 30, w - 60, Tint.Grey); }
    }

    /// <summary>Watts over the ride, coloured by zone, with the hour's line across. The mouse reads a moment off it.</summary>
    void WattsLine(Lines l, Power p, int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); int left = x + 6, wide = w - 12, top = y + 32, high = h - 38, n = l.Watts.Length; float most = MathF.Max(l.Watts.Max(), p.Ftp * 1.15f); if (most <= 0) return;
        int at = D.Over(x, y, w, h) && !D.Walks ? Math.Clamp((D.X - left) * n / wide, 0, n - 1) : -1;
        // the colour follows half a minute, as legs do, not every single push
        var calm = Known("calm" + p.Kilojoules, () => { int near = Math.Max(1, 15 / l.Every); return l.Watts.Select((_, i) => { int a = Math.Max(0, i - near), b = Math.Min(n, i + near + 1); return (float)l.Watts[a..b].Average(); }).ToArray(); }); if (calm.Length != n) { _known.Clear(); return; }
        for (int i = 0; i < wide; i++)
        {
            int k = i * n / wide, v = l.Watts[k]; int up = (int)(v / most * high); if (up < 1) continue; int ink = s_zones[p.Ftp > 0 ? Zones.Of(calm[k] / p.Ftp) - 1 : 1]; C.Fill(left + i, top + high - up, 1, up, ink, at < 0 || k == at ? 200 : 120); C.Fill(left + i, top + high - up, 1, 2, ink);
        }
        string told = at < 0 ? "" : $"{Clock(at * l.Every)}   {l.Watts[at]} W" + (l.Cadence[at] > 0 ? $"   {l.Cadence[at]} rpm" : "") + (l.Heart[at] > 0 ? $"   {l.Heart[at]} bpm" : "");
        if (at < 0) { float B(int seconds) => p.Bests[Array.IndexOf(Records.Spans, seconds)]; told = string.Join(", ", new[] { (5, "5 s"), (60, "1 min"), (300, "5 min"), (1200, "20 min") }.Where(s => B(s.Item1) > 0).Select(s => $"{s.Item2} {B(s.Item1):0}")); told = told == "" ? "Watts" : $"Best watts: {told}"; }
        if (p.Ftp > 0) { int fy = top + high - (int)(p.Ftp / most * high); for (int i = 0; i < wide; i += 8) C.Fill(left + i, fy, 4, 2, Tint.White, 170); if (p.Known) { D.Right(D.Plain, $"your hour {p.Ftp:0} W", x + w - 10, fy - 27 > y ? fy - 27 : fy + 3, Tint.White, true, 2); } }
        Short(D.Plain, told, x + 8, y + 2, w - 16, at < 0 ? Soft : Tint.Yellow);
    }
    void ZoneBar(Power p, int x, int y, int w)
    {
        int sum = p.Zones.Sum(), at = x + 1; C.Fill(x, y, w, 32, 0); long done = 0; string? told = null; int over = 0;
        for (int z = 0; z < 7; z++)
        {
            if (p.Zones[z] == 0) continue; done += p.Zones[z]; int to = x + 1 + (int)((w - 2) * done / sum), zw = to - at; if (zw < 1) continue; C.Fill(at, y + 1, zw, 30, s_zones[z], 215); C.Fill(at, y + 1, zw, 1, Tint.White, 60); if (to < x + w - 1) C.Fill(to - 1, y + 1, 1, 30, 0);
            string name = Zones.Names[z + 1], time = p.Zones[z] < 60 ? $"{p.Zones[z]} s" : $"{p.Zones[z] / 60.0:0} min"; string both = $"{name} {time}", fits = D.Plain.Wide(both) * 2 < zw - 8 ? both : D.Plain.Wide(time) * 2 < zw - 6 ? time : ""; if (fits != "") D.Middle(D.Plain, fits, at, y + 3, zw, Tint.White, true, 2);
            if (D.Over(at, y, zw, 32)) (told, over) = ($"{name}: {Clock(p.Zones[z])}, {100.0 * p.Zones[z] / sum:0}% of the pedalling", z); at = to;
        }
        if (told != null && !D.Walks) D.Tip(told);
    }

    void Brought(Earned e, int x, int y, int w, int h)
    {
        var skills = e.Points.OrderByDescending(k => k.Value).ToArray(); const int line = 34; List<(string Text, int Ink)> say = [];
        foreach (string q in e.Quests) say.Add(($"Quest finished: {q}", Tint.Green)); foreach (var r in e.Routes) say.Add(($"{r.Name}{(r.OnFoot ? " on foot" : "")}: {Clock(r.Seconds)}{(r.Place > 0 ? $", place {r.Place}" : "")}{(r.Best ? ", your best" : !r.Clean ? ", with stops" : "")}", r.Best ? Tint.Green : Tint.White));
        if (e.Finds.Count > 0) say.Add(("Found: " + string.Join(", ", e.Finds.GroupBy(f => f).Select(g => g.Count() > 1 ? $"{g.Count()} {g.Key}" : g.Key)), Tint.Yellow));
        if (e.Beaten.Count > 0) say.Add(($"{Many(e.Beaten.Values.Sum(), "fight")} won: " + string.Join(", ", e.Beaten.OrderByDescending(b => b.Value).Select(b => $"{b.Value} {FoeName(b.Key)}")), Tint.White));
        if (e.Coins > 0) say.Add(($"{Many(e.Coins, "coin")} taken in", Tint.White)); if (e.Made > 0) say.Add(($"{Many(e.Made, "thing")} made or gathered", Tint.White));
        var broken = say.SelectMany(s => D.Plain.Break(s.Text, (w - 44) / 2).Select((t, i) => (Text: t, s.Ink, First: i == 0))).ToArray(); int rows = skills.Length, high = rows * line + broken.Length * 27 + 24;
        D.Sunk(x, y, w, h); int from = high > h - 4 ? D.Scroll("brought", ref _broughtAt, x + 2, y + 2, w - 4, h - 4, high) : 0; C.Clip(x + 2, y + 2, w - 4, h - 4);
        for (int i = 0; i < skills.Length; i++)
        {
            int sx = x + 8, sy = y + 8 + i * line - from; C.Mid(Art["skill_" + Low(skills[i].Key)], sx, sy, 34, 30); D.Text(D.Plain, skills[i].Key, sx + 42, sy + 1, Tint.Orange, true, 2); D.Right(D.Plain, $"{skills[i].Value:N0} XP", sx + 350, sy + 1, Tint.White, true, 2);
            if (e.Levels.TryGetValue(skills[i].Key, out var l)) D.Text(D.Bold, $"now level {l[1]}", sx + 390, sy + 1, Tint.Green, true, 2);
        }
        int ly = y + 14 + rows * line - from; foreach (var (text, ink, _) in broken) { D.Text(D.Plain, text, x + 12, ly, ink, true, 2); ly += 27; } C.Whole();
    }

    // ---- history

    void HistoryPage(int x, int y)
    {
        if (_ride is { } o) { Sheet(o, Day(Outings.Here(o.Start)) + When(Outings.Here(o.Start), ", H:mm"), Than(o, false), x, y, StatW, StatH, () => _ride = null); return; }
        string Sum(Total b, Total f) => b.Count == 0 && f.Count == 0 ? "nothing" : string.Join(" and ", new[] { b.Count > 0 ? $"{Many(b.Count, "ride")}, {Km(b.Metres)}, {Hours(b.Seconds)}" : "", f.Count > 0 ? $"{Many(f.Count, "run")}, {Km(f.Metres)}" : "" }.Where(s => s != ""));
        var (week, before) = Known("sums", () => { var (b, f) = (Statistics.Spans(Every, Way.Bike, DateTime.Today, false, 2), Statistics.Spans(Every, Way.Foot, DateTime.Today, false, 2)); return (Sum(b[1].Sum, f[1].Sum), Sum(b[0].Sum, f[0].Sum)); });
        D.Text(D.Plain, "This week", x + 4, y, Tint.Orange, true, 2); Short(D.Plain, week, x + 140, y, StatW - 144, Tint.White); D.Text(D.Plain, "Last week", x + 4, y + 28, Tint.Orange, true, 2); Short(D.Plain, before, x + 140, y + 28, StatW - 144, Tint.White);
        y += 62; int h = StatH - 62; D.Sunk(x, y, StatW, h); if (Every.Count == 0) { Words("Every ride of two minutes or more is kept here, with its watts and what it earned.", x + 60, y + 110, StatW - 120, Soft); return; }
        // months with their sums, and under each its rides, newest first
        var rows = Known("rows", () => Every.Reverse().GroupBy(e => Statistics.First(e.Day)).SelectMany(g => { var (b, f) = (Total.Of(g, Way.Bike), Total.Of(g, Way.Foot)); return g.Select(e => (Head: "", Sum: "", One: (Outing?)e)).Prepend((When(g.Key, g.Key.Year == DateTime.Today.Year ? "MMMM" : "MMMM yyyy"), b.Count + f.Count == 0 ? "" : Sum(b, b.Count == 0 ? f : default), null)); }).ToArray());
        const int line = 36; int from = D.Scroll("history", ref _listAt, x + 2, y + 2, StatW - 4, h - 4, rows.Length * line + 4), r = x + StatW - 26; C.Clip(x + 2, y + 2, StatW - 20, h - 4);
        for (int i = 0; i < rows.Length; i++)
        {
            int ly = y + 4 + i * line - from; if (ly < y - line || ly > y + h) continue; var (head, sum, one) = rows[i];
            if (one == null) { D.Text(D.Bold, head, x + 10, ly + 4, Tint.Yellow, true, 2); D.Right(D.Plain, sum, r, ly + 4, Soft, true, 2); C.Fill(x + 8, ly + line - 3, StatW - 32, 1, 0x5A5245); continue; }
            bool on = D.Row(x + 4, ly, StatW - 26, line - 2, y + 2, y + h - 2, new Option("Open", Day(one.Day), () => { (_ride, _brought) = (P.Training.Ledger.Outings.Whole(one), false); _stands = true; })); if (on) C.Fill(x + 4, ly, StatW - 26, line - 2, Tint.White, 24); var m = one.Main; int ink = on ? Tint.White : one.Chief == Way.Keys ? Tint.Grey : Tint.Orange;
            C.Mid(Art[WayIcon(one.Chief)], x + 6, ly, 34, line - 2); D.Text(D.Plain, Day(one.Day), x + 46, ly + 4, ink, true, 2); D.Right(D.Plain, Clock(m.Seconds), x + 316, ly + 4, Tint.White, true, 2); D.Right(D.Plain, Km(m.Metres), x + 456, ly + 4, Tint.White, true, 2);
            D.Right(D.Plain, one.Chief == Way.Bike && one.Power is { Watts: > 0 } p ? (p.Estimated ? "about " : "") + $"{p.Watts:0} W" : ByWay(one.Chief), r, ly + 4, one.Chief == Way.Bike ? Tint.White : Tint.Grey, true, 2);
        }
        C.Whole();
    }

    // ---- progress

    void ProgressPage(int x, int y)
    {
        bool bike = Known("bike", () => Every.Any(o => o.Bike != null)), foot = Known("foot", () => Every.Any(o => o.Foot != null)); if (!bike && !foot) { D.Sunk(x, y, StatW, StatH); Words("Ride or jog a few times, and this shows whether you are getting fitter.", x + 60, y + 150, StatW - 120, Soft); return; }
        var way = !bike || foot && _onFoot ? Way.Foot : Way.Bike; if (way == Way.Foot && _measure == 3) _measure = 0;
        string[] names = way == Way.Bike ? ["Distance", "Time", "Climb", "One hour"] : ["Distance", "Time", "Climb"]; int kx = x; Choice(kx, y, 92, "Weeks", _span == 0, () => _span = 0); Choice(kx + 96, y, 96, "Months", _span == 1, () => _span = 1); kx += 208;
        for (int i = 0; i < names.Length; i++) { int n = i; Choice(kx, y, i == 0 || i == 3 ? 112 : 80, names[i], _measure == i, () => _measure = n); kx += (i == 0 || i == 3 ? 112 : 80) + 4; }
        if (bike && foot) { D.Raised(x + StatW - 44, y, 44, 32, D.Over(x + StatW - 44, y, 44, 32)); C.Mid(Art[WayIcon(way)], x + StatW - 44, y, 44, 32); if (D.Place(x + StatW - 44, y, 44, 32, new Option("Show", way == Way.Bike ? "on foot" : "by bike", () => { _onFoot = !_onFoot; _known.Clear(); }))) D.Tip(way == Way.Bike ? "By bike. Click for on foot." : "On foot. Click for the bike."); }
        y += 40; bool months = _span == 1; var spans = Known("spans", () => Statistics.Spans(Every, way, DateTime.Today, months, 12)); double Of(Span s) => _measure switch { 0 => s.Sum.Metres / 1000, 1 => s.Sum.Seconds / 3600.0, 2 => s.Sum.Climbed, _ => s.Ftp }; string unit = _measure switch { 0 => "km", 1 => "hours", 2 => "metres up", _ => "watts for an hour" };
        const int high = 206; D.Sunk(x, y, StatW, high); double most = spans.Max(Of); int slot = (StatW - 12) / 12, bottom = y + high - 28, room = high - 28 - 58; var pick = spans[^1];
        for (int i = 0; i < 12; i++)
        {
            int bx = x + 6 + i * slot; double v = Of(spans[i]); bool on = D.Over(bx, y, slot, high) && !D.Walks; if (on) { pick = spans[i]; C.Fill(bx, y + 30, slot, high - 32, Tint.White, 16); } int up = most > 0 ? (int)Math.Ceiling(v / most * room) : 0;
            C.Fill(bx + 7, bottom - up, slot - 14, up, i == 11 ? 0xE08A20 : 0x9A6A2A); if (up > 1) C.Fill(bx + 7, bottom - up, slot - 14, 2, i == 11 ? 0xFFC060 : 0xC89048); if (v > 0) D.Middle(D.Plain, v < 9.95 && _measure < 2 ? $"{v:0.0}" : $"{v:0}", bx, bottom - up - 27, slot, i == 11 || on ? Tint.White : Soft, true, D.Plain.Wide($"{v:0}") * 2 < slot ? 2 : 1);
            if (months) D.Middle(D.Plain, When(spans[i].From, "MMM"), bx, bottom + 1, slot, i == 11 ? Tint.Yellow : Tint.Grey, true, 2); else if (i % 2 == 1) D.Middle(D.Plain, When(spans[i].From, "d MMM"), bx - 20, bottom + 1, slot + 40, i == 11 ? Tint.Yellow : Tint.Grey, true, 2);
        }
        C.Fill(x + 6, bottom, StatW - 12, 1, 0x7D705C); string span = months ? When(pick.From, "MMMM yyyy") : pick.From == spans[^1].From ? "This week" : $"Week of {When(pick.From, "d MMM")}";
        Short(D.Plain, _measure == 3 ? $"{span}: {(pick.Ftp > 0 ? $"{pick.Ftp:0} watts for one hour" : "one-hour power not known yet")}" : $"{span}: {(pick.Sum.Count == 0 ? "nothing" : $"{Many(pick.Sum.Count, way == Way.Bike ? "ride" : "run")}, {Km(pick.Sum.Metres)}, {Hours(pick.Sum.Seconds)}, {pick.Sum.Climbed:N0} m up")}", x + 10, y + 3, StatW - 20, Tint.Yellow);

        y += high + 8; int left = y + StatH - 40 - high - 8; void Fact(string name, string text, int ink) { if (y + 27 > left) return; D.Text(D.Plain, name, x + 4, y, Tint.Orange, true, 2); foreach (string l in D.Plain.Break(text, (StatW - 136) / 2)) { if (y + 27 > left) break; D.Text(D.Plain, l, x + 130, y, ink, true, 2); y += 27; } y += 3; }
        var (now, was) = Known("sofar", () => Statistics.SoFar(Every, way, DateTime.Today, months)); double by = now.Metres - was.Metres; string it = months ? "month" : "week";
        Fact("So far", now.Metres < 1 ? $"Nothing yet." + (was.Metres < 1 ? "" : $" Last {it} by today: {Km(was.Metres)}.") : was.Metres < 1 ? $"{Km(now.Metres)} this {it}." : $"{Km(now.Metres)}. Last {it} by today: {Km(was.Metres)}.", by >= 0 ? Tint.Green : Tint.White);
        if (way == Way.Foot) { Fact("Form", "Without watts nobody can say how fit running makes you.", Soft); return; }
        float? fit = Known("fit", () => Statistics.Fitter(Every, DateTime.Today)); Fact("Fitter?", fit is not { } f ? "Needs rides with watts over twelve weeks." : MathF.Abs(f) < 0.015f ? "About the same as six weeks before." : f > 0 ? $"Yes, {f * 100:0}% up on the six weeks before." : $"Not yet: {-f * 100:0}% below the six weeks before.", fit > 0.015f ? Tint.Green : Tint.White);
        var (form, so) = Known("form", () => Statistics.Words(P.Training.Records.FormOn(DateTime.Today), Every.Count(o => o.Power != null))); Fact("Form", $"{form}. {so}", Tint.White);
        int row = Known("row", () => P.Training.Records.WeeksInARow(DateTime.Today)); if (row > 0) Fact("In a row", $"{Many(row, "week")} with a ride.", Tint.White);
    }

    // ---- records

    void RecordsPage(int x, int y)
    {
        string[] names = ["Watts", "Rides", "Routes"]; for (int i = 0; i < 3; i++) { int n = i; Choice(x + i * 124, y, 120, names[i], _record == i, () => (_record, _listAt) = (n, 0)); }
        y += 40; int h = StatH - 40; D.Sunk(x, y, StatW, h); int ly = y + 8;
        void Head(string a, string b, string c, string d) { D.Text(D.Plain, a, x + 12, ly, Tint.Yellow, true, 2); D.Right(D.Plain, b, x + 330, ly, Tint.Yellow, true, 2); D.Right(D.Plain, c, x + 490, ly, Tint.Yellow, true, 2); D.Right(D.Plain, d, x + StatW - 12, ly, Tint.Yellow, true, 2); ly += 32; C.Fill(x + 8, ly - 3, StatW - 16, 1, 0x5A5245); }
        if (_record == 0)
        {
            var bests = Known("bests", () => { var since = DateTime.Today.AddDays(-41); var late = Every.Where(o => o.Day >= since).ToArray(); return Records.Spans.Select((_, i) => (Ever: Statistics.Best(Every, i), Now: Statistics.Best(late, i).Watts)).ToArray(); });
            if (bests[0].Ever.Watts <= 0) { Words("The most watts you held for five seconds, a minute, an hour. Needs a trainer or a power meter.", x + 60, y + 130, StatW - 120, Soft); return; }
            Head("Held for", "Best", "Day", "Six weeks"); for (int i = 0; i < bests.Length; i++) { var (ever, now) = bests[i]; if (ever.Watts <= 0) continue; D.Text(D.Plain, s_spans[i], x + 12, ly, Tint.Orange, true, 2); D.Right(D.Bold, $"{ever.Watts:0} W", x + 330, ly, Tint.White, true, 2); D.Right(D.Plain, When(ever.Day, ever.Day.Year == DateTime.Today.Year ? "d MMM" : "MMM yyyy"), x + 490, ly, Tint.Grey, true, 2); D.Right(D.Plain, now <= 0 ? "-" : $"{now:0} W", x + StatW - 12, ly, now >= ever.Watts ? Tint.Green : Soft, true, 2); ly += 33; }
            return;
        }
        if (_record == 1)
        {
            bool any = false; void One(string name, Way way, Func<Went, double> by, Func<Went, string> say) { if (Known("r" + name, () => Statistics.Longest(Every, way, by)) is not { } o) return; any = true; bool on = D.Place(x + 4, ly - 3, StatW - 8, 33, new Option("Open", name, () => { (_stat, _ride, _brought) = (1, P.Training.Ledger.Outings.Whole(o), false); _stands = true; })); if (on) C.Fill(x + 4, ly - 3, StatW - 8, 33, Tint.White, 24); Fact(name, say(o[way]!), Day(o.Day)); }
            void Fact(string name, string value, string day) { D.Text(D.Plain, name, x + 12, ly, Tint.Orange, true, 2); D.Right(D.Bold, value, x + 440, ly, Tint.White, true, 2); D.Right(D.Plain, day, x + StatW - 12, ly, Tint.Grey, true, 2); ly += 34; }
            One("Farthest ride", Way.Bike, l => l.Metres, l => Km(l.Metres)); One("Longest ride", Way.Bike, l => l.Seconds, l => Clock(l.Seconds)); One("Most climbing", Way.Bike, l => Math.Floor(l.Climbed), l => $"{l.Climbed:N0} m");
            var week = Known("week", () => Statistics.BestWeek(Every, Way.Bike, l => l.Metres)); if (week.Much > 0) Fact("Farthest week", Km(week.Much), When(week.Week, "d MMM yyyy")); var hours = Known("hours", () => Statistics.BestWeek(Every, Way.Bike, l => l.Seconds)); if (hours.Much > 0) Fact("Longest week", Hours(hours.Much), When(hours.Week, "d MMM yyyy"));
            One("Farthest run", Way.Foot, l => l.Metres, l => Km(l.Metres)); One("Longest run", Way.Foot, l => l.Seconds, l => Clock(l.Seconds)); One("Highest run", Way.Foot, l => Math.Floor(l.Climbed), l => $"{l.Climbed:N0} m");
            if (!any) Words("After the first ride or run its marks stand here, waiting to be beaten.", x + 60, y + 130, StatW - 120, Soft); return;
        }
        var routes = Known("routes", () => { var r = P.Routes; return r.All.Where(a => r.Finishes(a.Id) > 0).SelectMany(a => { var t = r.Lay(a); return Enum.GetValues<Gait>().Select(gait => (Route: a, Gait: gait, Rows: r.Book.Table(t, gait))); }).Where(a => a.Rows.Count > 0 || a.Gait == Gait.Wheels).OrderBy(a => a.Gait).ThenBy(a => a.Route.Km).ToArray(); });
        if (routes.Length == 0) { Words("Finish a route, and it stands here with how often and how fast.", x + 60, y + 130, StatW - 120, Soft); return; }
        Head("Route", "Times", "Best", "Day"); int from = D.Scroll("records", ref _listAt, x + 2, ly, StatW - 4, y + h - ly - 2, routes.Length * 34 + 4), top = ly; C.Clip(x + 2, top, StatW - 20, y + h - top - 2);
        for (int i = 0; i < routes.Length; i++)
        {
            var (route, gait, rows) = routes[i]; bool foot = gait != Gait.Wheels; int ry = top + 4 + i * 34 - from, medal = P.Routes.Medal(route.Id); if (ry < top - 34 || ry > y + h) continue; if (medal > 0 && !foot) C.Mid(Art["medal_" + Low(s_medals[medal])], x + 6, ry - 2, 28, 30); if (foot) C.Mid(Art["icon_foot"], x + 6, ry - 2, 28, 30);
            Short(D.Plain, route.Name, x + 38, ry, gait == Gait.Walk ? 270 : foot ? 370 : 226, Tint.Orange); if (gait == Gait.Walk) D.Right(D.Plain, "walked", x + 400, ry, Tint.Grey, true, 2); if (!foot) D.Right(D.Plain, $"{P.Routes.Finishes(route.Id)}", x + 330, ry, Tint.White, true, 2); D.Right(rows.Count > 0 ? D.Bold : D.Plain, rows.Count > 0 ? Clock(rows[0].Seconds) : "with stops", x + 490, ry, rows.Count > 0 ? Tint.Green : Tint.Grey, true, 2); if (rows.Count > 0) D.Right(D.Plain, When(rows[0].Day, rows[0].Day.Year == DateTime.Today.Year ? "d MMM" : "MMM yyyy"), x + StatW - 26, ry, Tint.Grey, true, 2);
        }
        C.Whole();
    }

    // ---- everything together

    void LifetimePage(int x, int y)
    {
        var all = Known("whole", () => P.Training.Now is { } o ? [.. Every, o] : Every); var (bike, foot, keys) = Known("life", () => (Total.Of(all, Way.Bike), Total.Of(all, Way.Foot), Total.Of(all, Way.Keys)));
        int w = (StatW - 8) / 2, h = StatH - 40, ly = y; void Head(string name, string icon, int cx) { C.Mid(Art[icon], cx + 4, ly, 30, 30); D.Text(D.Bold, name, cx + 40, ly + 2, Tint.Yellow, true, 2); ly += 34; } void Fact(int cx, string name, string value) { D.Text(D.Plain, name, cx + 10, ly, Tint.Orange, true, 2); D.Right(D.Plain, value, cx + w - 10, ly, Tint.White, true, 2); ly += 30; }
        D.Sunk(x, y, w, h); D.Sunk(x + w + 8, y, w, h); ly = y + 6; Head("Riding", "icon_bike", x);
        if (bike.Count == 0) { Said("Not on a bike yet.", x + 10, ref ly, w - 20, Soft); ly += 8; }
        else { Fact(x, "Rides", $"{bike.Count:N0}"); Fact(x, "Time", Hours(bike.Seconds)); Fact(x, "Distance", Km(bike.Metres)); Fact(x, "Climbed", $"{bike.Climbed:N0} m"); if (bike.Kilojoules >= 1) Fact(x, "Calories", $"{bike.Kilojoules:N0}"); int row = Known("best row", MostWeeks); if (row > 1) Fact(x, "Weeks in a row", $"{row}"); }
        if (foot.Count > 0) { ly += 10; Head("On foot", "icon_foot", x); Fact(x, "Runs", $"{foot.Count:N0}"); Fact(x, "Time", Hours(foot.Seconds)); Fact(x, "Distance", Km(foot.Metres)); }
        int rx = x + w + 8; ly = y + 6; Head("Adventure", "orb_sword", rx); var (have, of) = Log.Done(H);
        Fact(rx, "Total level", $"{H.Total:N0}"); Fact(rx, "Quests", $"{H.Quests.Count(q => q.Value < 0)} of {G.Journal.All.Count}"); Fact(rx, "Fights won", $"{H.Killed.Values.Sum():N0}"); Fact(rx, "Seals", $"{H.Seals} of 8"); Fact(rx, "Route medals", $"{RoutePrizes.Medals(H)}"); Fact(rx, "Collection", $"{have} of {of}"); Fact(rx, "Coins", N(H.Has("coins")));
        ly += 10; C.Fill(rx + 8, ly - 5, w - 16, 1, 0x5A5245); Fact(rx, "Time played", Hours(H.Seconds)); Fact(rx, "Travelled", Km(H.Metres)); if (keys.Metres >= 50) Fact(rx, "By keyboard", Km(keys.Metres));
        double up = bike.Climbed + foot.Climbed, peak = up / 8849; string much = up < 10 ? "Every metre up counts towards Mount Everest." : peak < 1 ? $"{Math.Max(1, peak * 100):0}% of the way up Mount Everest." : $"That is up Mount Everest {peak:0.0} times."; Short(D.Plain, much, x + 4, y + h + 8, StatW - 8, Soft);
    }
    /// <summary>The most weeks one after another with a ride in each.</summary>
    int MostWeeks() { int most = 0, row = 0; DateTime last = default; foreach (var w in Every.Where(o => o.Bike != null).Select(o => Statistics.Monday(o.Day)).Distinct().Order()) { row = (w - last).Days == 7 ? row + 1 : 1; most = Math.Max(most, row); last = w; } return most; }
}
