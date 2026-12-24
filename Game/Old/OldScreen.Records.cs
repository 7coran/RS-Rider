using System.Numerics;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>The trophy cabinet: every best behind glass, those of the last days gleaming, and beside them what is easiest to beat now.</summary>
sealed partial class OldScreen
{
    /// <summary>One thing in the cabinet. Without a value it is a gap on the shelf, and <paramref name="Under"/> says how to fill it.</summary>
    /// <param name="Told">The headline when it is the one to talk about.</param><param name="Share">Of the bar at its foot, or less than 0 for none.</param>
    readonly record struct Mark(string Name, string Value, string Under, Sprite? Icon, DateTime Day = default, Outing? Ride = null, string Told = "", string Small = "", float Share = -1)
    {
        public bool Has => Value != ""; public bool New => Day != default && (DateTime.Today - Day.Date).Days is >= 0 and < 7;
    }
    const int Gold1 = 0xF0B828, Lately = 0xF4ECD8, Going = 0x40D8E8, Won1 = 0x22A52A;
    bool _shelved; string _route = "";

    void RecordsPage(int x, int y, int wide, int high)
    {
        bool low = high < 500; var watts = Known("watt marks", WattMarks); var rides = Known("ride marks", RideMarks); var routes = Known("route rows", RouteRows); var deeds = Known("deed marks", DeedMarks);
        // the adventure comes first, unless only the legs have done something yet
        if (!_shelved) _record = deeds.Take(5).Any(d => d.Has) && !P.JustRiding ? 3 : watts.Length > 0 ? 0 : rides.Any(r => r.Has) ? 1 : 3;
        string[] names = ["Power", "Rides", "Routes", "Adventure"]; bool[] news = [watts.Any(m => m.New), rides.Any(m => m.New), routes.Any(r => r.New), deeds.Any(m => m.New)]; int cw = Math.Min(172, (wide - 24) / 4);
        for (int k = 0; k < 4; k++) { int i = (k + 3) % 4, n = i, cx = x + k * (cw + 8); Choice(cx, y, cw, names[i], _record == i, () => (_record, _listAt, _shelved) = (n, 0, true)); if (news[i]) Twinkle(cx + cw - 14, y + 11, 2, i); }
        y += low ? 40 : 46; int end = y + high - (low ? 40 : 46);
        switch (_record)
        {
            case 0: if (watts.Length == 0) Bare("medal_gold", "Your watts belong here", "The most you hold for five seconds, one minute, five and twenty. Ride a few minutes with a trainer or a power meter, and the first medals hang here.", x, y, wide, end - y); else Watts1(watts, x, y, wide, end, low); break;
            case 1: if (!rides.Any(r => r.Has)) Bare("relic0", "The first ride takes them all", "Farthest, longest, highest: whatever you ride or run first is a record. Two minutes are enough.", x, y, wide, end - y); else Rides1(rides, x, y, wide, end, low); break;
            case 2: if (routes.Length == 0) Bare("flag_finish", "Finish your first route", "Every route you finish gets a medal and a time to beat. Choose one on the map: the first ones take only a few minutes.", x, y, wide, end - y); else Routes1(routes, x, y, wide, end, low); break;
            default: Deeds1(deeds, x, y, wide, end, low); break;
        }
    }

    // ---- the cabinet

    /// <summary>The back of the cabinet: dark boards standing side by side, with a shelf below that catches the light.</summary>
    void Niche(int x, int y, int w, int h, bool lit, int shelf = -1)
    {
        for (int i = 0; i < w; i++) { int board = i / 46, grain = (i * 7919 + board * 131) % 17; int d = i % 46 == 0 ? -14 : i % 46 == 1 ? 7 : grain < 4 ? -3 : grain > 13 ? 3 : 0; C.Fill(x + i, y, 1, h, (0x35 + d) << 16 | (0x26 + d) << 8 | 0x18 + d * 2 / 3); }
        C.Fade(x + 1, y + 1, w - 2, 22, 0, 130, 0); if (lit) C.Fill(x, y, w, h, 0xFFE0A0, 26);
        int sy = shelf < 0 ? y + h - 9 : shelf; C.Fill(x, sy, w, 9, 0x6E4C28); C.Fill(x, sy, w, 2, 0x9C7040); C.Fill(x, sy + 7, w, 2, 0x3C2814); if (shelf >= 0) { C.Fill(x, sy + 9, w, y + h - sy - 9, 0x140E08, 110); C.Fade(x, sy + 9, w, 10, 0, 120, 0); } C.Edge(x, y, w, h, 0x0E0E0C);
    }
    readonly Dictionary<Sprite, (int Top, int Foot)> _solid = [];
    /// <summary>Where a picture really begins and ends: most have empty rows above and below, and a cup has to stand on its shelf.</summary>
    (int Top, int Foot) Solid(Sprite s)
    {
        if (_solid.TryGetValue(s, out var had)) return had; bool Any(int v) { for (int u = 0; u < s.W; u++) if (s[u, v] >> 24 >= 128) return true; return false; } int top = 0, foot = s.H - 1; while (top < foot && !Any(top)) top++; while (foot > top && !Any(foot)) foot--; return _solid[s] = (top, foot + 1);
    }
    /// <summary>One trophy on its shelf: beside its words in a wide place, over them in a high one. OK on it opens the ride it comes from.</summary>
    void Trophy(Mark m, int x, int y, int w, int h, int turn)
    {
        if (m.Icon is not { } s) return; Action? open = m.Ride == null ? null : () => { (_stat, _ride) = (1, P.Training.Ledger.Outings.Whole(m.Ride)); _stands = true; };
        bool on = open != null && D.Place(x, y, w, h, new Option("Open", m.Name, open)), beside = w > h * 1.85f; var (above, foot) = Solid(s); int tall = foot - above, big, px, tx, tw, ty, shelf; string name = m.Name;
        if (beside) { shelf = y + h - 9; big = Math.Clamp(Math.Min(118, h - 24) / tall, 1, Math.Max(2, w * 36 / 100 / s.W)); int pw = Math.Max(s.W * big, w * 26 / 100); (px, tx, tw) = (x + 10 + pw / 2, x + 16 + pw, w - pw - 24); ty = y + Math.Max(2, (h - 9 - 96 - (m.Share >= 0 ? 20 : 0)) / 2); }
        else { shelf = y + h - (h < 200 ? 108 : 113); big = Math.Clamp((shelf - y + 1) / tall, 1, tall < 20 ? 6 : 4); (px, tx, tw, ty) = (x + w / 2, x + 6, w - 12, shelf + 9); }
        Niche(x, y, w, h, on, beside ? -1 : shelf); if (m.New) { int glow = 130 + (int)(60 * Math.Sin(_clock * 3)); C.Edge(x + 1, y + 1, w - 2, h - 2, Gold1, glow); C.Edge(x + 2, y + 2, w - 4, h - 4, Gold1, glow / 2); }
        int py = shelf - foot * big + s.H * big / 2; C.Fill(px - s.W * big / 2 + 4, shelf, s.W * big - 4, 3, 0, 110); Giant(s, px, py, big, m.Has ? 255 : 60); if (m.New) Glint(s, px, py, big, turn);
        if (D.Plain.Wide(name) * 2 > tw) name = name.Replace(" at once", ""); D.Middle(D.Plain, name, tx, ty, tw, Tint.Orange, true, 2);
        if (!m.Has) { var lines = D.Plain.Break(m.Under, tw / 2); for (int i = 0; i < Math.Min(3, lines.Count); i++) D.Middle(D.Plain, lines[i], tx, ty + 30 + i * 25, tw, Soft, true, 2); return; }
        void Fits(Face f, string t, int ly, int ink, int size = 2) { if (f.Wide(t) * size <= tw) D.Middle(f, t, tx, ly, tw, ink, true, size); else Short(f, t, tx, ly, tw, ink); }
        bool huge = D.Bold.Wide(m.Value) * 3 <= tw; Fits(D.Bold, m.Value, ty + (huge ? 26 : 30), Tint.White, huge ? 3 : 2); Fits(D.Plain, m.New ? Whole1(tw, Fresh(m.Day), Fresh(m.Day).Replace("New ", "").Replace("New! ", "") is var brief ? char.ToUpper(brief[0]) + brief[1..] : "") : m.Under, ty + (beside || h >= 200 ? 64 : 61), m.New ? Tint.Green : Soft); if (m.Share >= 0) D.Bar(tx + 6, beside ? ty + 98 : y + h - 11, tw - 12, 8, m.Share, Won1, 0x23201B);
    }
    /// <summary>Light that wanders over a trophy from corner to corner, and a spark where it leaves.</summary>
    void Glint(Sprite s, int mx, int my, int big, int turn)
    {
        int x = mx - s.W * big / 2, y = my - s.H * big / 2; double t = (_clock + turn * 0.45) % 3.2; int at = (int)(t * 34) - 6;
        for (int v = 0; v < s.H; v++) for (int u = 0; u < s.W; u++) { int d = Math.Abs(u + v - at); if (d < 3 && s[u, v] >> 24 >= 128) C.Fill(x + u * big, y + v * big, big, big, 0xFFFFE8, d == 0 ? 190 : d == 1 ? 130 : 60); }
        Twinkle(x + s.W * big * 3 / 4, y + s.H * big / 3, big > 2 ? 3 : 2, turn); Twinkle(x + s.W * big / 5, y + s.H * big * 3 / 4, 2, turn + 2);
    }
    void Twinkle(int x, int y, int big, int turn) { int r = (int)(Math.Sin(_clock * 2.6 + turn * 1.7) * 3.4); if (r < 0) r = 1; for (int i = -r; i <= r; i++) { int a = 255 - Math.Abs(i) * 45; C.Fill(x + i * big, y, big, big, 0xFFFFE0, a); C.Fill(x, y + i * big, big, big, 0xFFFFE0, a); } }
    /// <summary>An empty shelf that asks for its first trophy.</summary>
    void Bare(string icon, string big, string small, int x, int y, int w, int h)
    {
        Niche(x, y, w, h, false); var s = Art[icon]; int size = s!.H > 20 ? 4 : 8, top = y + Math.Max(10, (h - s.H * size - 150) / 2); Giant(s, x + w / 2, top + s.H * size / 2, size, 70); top += s.H * size + 10;
        D.Middle(D.Large, big, x, top, w, Tint.Yellow, true, D.Large.Wide(big) * 2 < w - 20 ? 2 : 1); Words(small, x + w / 2 - Math.Min(w - 60, 760) / 2, top + 64, Math.Min(w - 60, 760), Tint.White);
    }
    /// <summary>What a view says first: the newest of the last days, else the one given.</summary>
    int Boast(IEnumerable<Mark> all, Mark other, int x, int y, int w, bool low, string more = "")
    {
        var news = all.Where(m => m.New).OrderByDescending(m => m.Day).ToArray(); var m = news.FirstOrDefault(n => n.Name != "Best week", other); string small = m.Small + (news.Length > 1 ? $" {Many(news.Length, "record")} in seven days!" : more);
        return Boast(m.Told, low ? null : small, x, y, w);
    }
    /// <summary>The tall letters have air above and hooks below: moved up a little, and the plain line kept clear of the hooks.</summary>
    int Boast(string big, string? small, int x, int y, int w) { y = Headline(big, null, x + 4, y - 12, w - 8); if (small == null) return y + 8; Short(D.Plain, small, x + 4, y + 8, w - 8, Tint.White); return y + 42; }
    /// <summary>The day of something no older than a week.</summary>
    static string Fresh(DateTime d) => (DateTime.Today - d.Date).Days switch { 0 => "New today!", 1 => "New yesterday!", _ => "New! " + When(d, "d MMM") };
    static string On(DateTime d) => (DateTime.Today - d.Date).Days switch { 0 => "today", 1 => "yesterday", _ => "on " + When(d, d > DateTime.Today.AddDays(-300) ? "d MMMM" : "d MMMM yyyy") };

    // ---- power

    static readonly int[] s_medalled = [0, 3, 5, 7];
    Mark[] WattMarks()
    {
        List<Mark> all = [];
        foreach (int i in s_medalled)
        {
            var (watts, day) = Statistics.Best(Every, i); if (watts <= 0) continue; float before = Statistics.Best(Every.Where(o => o.Day < day), i).Watts; var ride = Every.First(o => o.Day == day && o.Power is { Estimated: false } p && p.Bests[i] == watts); float more = MathF.Round(watts) - MathF.Round(before); bool now = ride == P.Training.Now;
            all.Add(new(s_spans[i], $"{watts:0} W", Day(day), Art["medal_gold"], day, now ? null : ride, $"Best {s_spans[i]} ever: {watts:0} W, {On(day)}", before > 0 && more > 0 ? $"{more:0} watts more than ever before." : "The mark to beat from now on."));
        }
        return [.. all];
    }
    void Watts1(Mark[] marks, int x, int y, int wide, int end, bool low)
    {
        y = Boast(marks, marks[0], x, y, wide, low); int gap = 8, w = (wide - (marks.Length - 1) * gap) / marks.Length, h = low ? 112 : 134; for (int i = 0; i < marks.Length; i++) Trophy(marks[i], x + i * (w + gap), y, w, h, i);
        y += h + 8; var (ever, late) = Known("curves", () => { var since = DateTime.Today.AddDays(-41); var six = Every.Where(o => o.Day >= since).ToArray(); return (Records.Spans.Select((_, i) => Statistics.Best(Every, i).Watts).ToArray(), Records.Spans.Select((_, i) => Statistics.Best(six, i).Watts).ToArray()); });
        Curve(ever, late, P.Training.Now?.Power is { Estimated: false } p ? p.Bests : null, x, y, wide, end - y);
    }
    /// <summary>The most watts over every length of time, ever, lately and in this ride. Between the first two lies what there is to win back.</summary>
    void Curve(float[] ever, float[] late, float[]? now, int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); var spans = Records.Spans; int last = Array.FindLastIndex(ever, v => v > 0); if (last < 1 || h < 90) return;
        int left = x + 112, right = x + w - 40, top = y + 50, bottom = y + h - 38, easy = Statistics.Easiest(ever, late);
        float least = ever.Concat(late).Where(v => v > 0).Min(), most = ever.Max(); if (now != null) for (int i = 0; i <= last; i++) if (now[i] > 0) least = Math.Min(least, now[i]); int step = new[] { 10, 20, 25, 50, 100, 200, 500 }.First(s => (most - least) / s <= (h > 230 ? 4.5f : 3) || s == 500); float lo = MathF.Floor(least / step) * step, hi = MathF.Max(most + step * 0.12f, lo + step);
        int X(int i) => left + (int)((right - left) * Math.Log(spans[i] / (double)spans[0]) / Math.Log(spans[last] / (double)spans[0])); int Y(float v) => bottom - (int)((bottom - top) * (v - lo) / (hi - lo));
        for (float v = lo; v <= hi; v += step) { C.Fill(left - 10, Y(v), right - left + 20, 1, 0x5A5245); D.Right(D.Plain, v == lo ? $"{v:0} W" : $"{v:0}", left - 18, Y(v) - 13, Soft, true, 2); }
        int till = -99; foreach (int i in new[] { 0, 3, 5, 7, 9, 1, 2, 4, 6, 8 }.Where(i => i <= last && (i is 0 or 3 or 5 or 7 or 9 || i == last)).Order()) { string s = spans[i] < 60 ? $"{spans[i]} s" : spans[i] < 3600 ? $"{spans[i] / 60} min" : "1 h"; int tw = D.Plain.Wide(s) * 2, at = Math.Min(X(i) - tw / 2, x + w - tw - 10); if (at < till + 14) continue; D.Text(D.Plain, s, at, bottom + 8, Soft, true, 2); C.Fill(X(i), bottom, 1, 6, 0x8A7F6C); till = at + tw; }
        // what lies between the two, softly
        for (int i = 0; i < last; i++) if (late[i] > 0 && late[i + 1] > 0) { int a = X(i), b = X(i + 1); for (int u = a; u < b; u++) { float k = (u - a) / (float)(b - a); int up = Y(ever[i] + (ever[i + 1] - ever[i]) * k), down = Y(late[i] + (late[i + 1] - late[i]) * k); if (down > up) C.Fill(u, up, 1, down - up, Gold1, 56); } }
        void Way1(float[] v, int ink, int thick) { for (int pass = 0; pass < 2; pass++) for (int i = 0; i <= last; i++) { if (v[i] <= 0) continue; int d = pass == 0 ? 2 : 0; if (i < last && v[i + 1] > 0) C.Line(new(X(i) + d, Y(v[i]) + d), new(X(i + 1) + d, Y(v[i + 1]) + d), thick, pass == 0 ? 0x14100A : ink); C.Disc(X(i) + d, Y(v[i]) + d, thick + 1, pass == 0 ? 0x14100A : ink); } }
        if (now != null) Way1(now, Going, 3); Way1(late, Lately, 3); Way1(ever, Gold1, 4);
        // said by name, up in the corner that the falling line leaves free
        int lx = x + w - 14, ly = y + 36; foreach (var (name, ink) in new[] { ("Best ever", Gold1), ("Last six weeks", Lately), ("This ride", Going) }) { if (ink == Going && (now?.Any(v => v > 0) != true || now.SequenceEqual(ever)) || ink == Lately && (late.All(v => v <= 0) || late.SequenceEqual(ever))) continue; D.Right(D.Plain, name, lx, ly, ink, true, 2); int tw = D.Plain.Wide(name) * 2; C.Fill(lx - tw - 40, ly + 11, 30, 5, 0); C.Fill(lx - tw - 40, ly + 10, 30, 4, ink); ly += 26; }
        int at1 = D.Over(x, y, w, h) && !D.Walks ? Enumerable.Range(0, last + 1).MinBy(i => Math.Abs(X(i) - D.X)) : -1; string say = late.All(v => v <= 0) ? "Your next ride draws the line of these weeks." : now?.SequenceEqual(ever) == true ? "This ride draws the first line. The next one has something to beat." : easy < 0 ? "Your last six weeks are your strongest ever." : $"Easiest to beat now: your {s_spans[easy]}, {MathF.Round(ever[easy]) - MathF.Round(late[easy]):0} W from {(easy is 3 or 9 ? "its" : "their")} best";
        if (at1 >= 0) { C.Fill(X(at1), top, 1, bottom - top, Tint.White, 90); say = $"{Cap(s_spans[at1])}: {ever[at1]:0} W ever" + (late[at1] > 0 ? $", {late[at1]:0} W lately" : "") + (now?[at1] > 0 ? $", {now[at1]:0} W in this ride" : ""); }
        else if (easy >= 0 && (X(easy) < lx - 220 || Y(ever[easy]) - 40 > ly)) { int ex = X(easy), ey = Y(ever[easy]) - 12 - (int)(3 + 3 * Math.Sin(_clock * 4)); C.Show(Art["hint_arrow"], ex - (Art["hint_arrow"]?.W ?? 0) / 2, ey - (Art["hint_arrow"]?.H ?? 0)); D.Text(D.Bold, $"{MathF.Round(ever[easy]) - MathF.Round(late[easy]):0} W", ex + 16, Y(ever[easy]) - 40, Tint.Yellow, true, 2); }
        Short(D.Plain, say, x + 14, y + 6, w - 28, Tint.White);
    }

    // ---- rides

    /// <summary>Four by bike, then four on foot.</summary>
    Mark[] RideMarks()
    {
        List<Mark> all = [];
        foreach (var way in new[] { Way.Bike, Way.Foot })
        {
            string what = way == Way.Bike ? "ride" : "run"; void One(string name, string told, string icon, Func<Went, double> by, Func<Went, string> say, Func<Outing, bool>? only = null, string more = "")
            {
                var every = only == null ? Every : [.. Every.Where(only)]; if (Statistics.Longest(every, way, by) is not { } o) { all.Add(new(name, "", told == "Highest" ? "Any hill will do" : way == Way.Bike ? "Ride for two minutes" : "Jog for two minutes", Art[icon])); return; } var l = o[way]!; double best = every.Where(b => b.Start < o.Start && b[way] != null).Select(b => by(b[way]!)).DefaultIfEmpty().Max(); var was = every.Where(b => b.Start < o.Start && b[way] != null && by(b[way]!) == best).Select(b => b[way]!).FirstOrDefault();
                all.Add(new(name, say(l), Day(o.Day), Art[icon], o.Day, o == P.Training.Now ? null : o, $"{told} {what} ever: {say(l)}, {On(o.Day)}", (was != null ? $"The best before that was {say(was)}." : "The first mark of its kind.") + more));
            }
            // a kilometre behind others is an easier one, so the trophy is for riding alone and the group's stands beside it. Whoever only ever rode in a group has that one
            var group = way == Way.Bike ? Statistics.Longest(Every.Where(o => o.Grouped), way, l => l.Metres) : null; bool alone = way == Way.Bike && Every.Any(o => o.Bike != null && !o.Grouped);
            One("Farthest", "Farthest", "flag_finish", l => l.Metres, l => Km(l.Metres), alone ? o => !o.Grouped : null, group == null ? "" : alone ? $" In a group: {Km(group.Bike!.Metres)}." : " Ridden in a group."); One("Longest", "Longest", "tab_workouts", l => l.Seconds, l => Clock(l.Seconds)); One("Most climbing", "Highest", "", l => Math.Floor(l.Climbed), l => $"{l.Climbed:N0} m"); all[^1] = all[^1] with { Icon = s_mountain };
            var (week, much) = Statistics.BestWeek(Every, way, l => l.Metres); double now = Statistics.Spans(Every, way, DateTime.Today, false, 1)[0].Sum.Metres; bool this1 = week == Statistics.Monday(DateTime.Today);
            all.Add(much <= 0 ? new("Best week", "", "Every day adds to it", Art["relic0"]) : new("Best week", Km(much), this1 ? "This week!" : now >= 50 ? $"Now {Km(now)}" : $"From {When(week, "d MMM")}", Art["relic0"], this1 ? DateTime.Today : week, null, $"Your {(way == Way.Bike ? "farthest week" : "farthest week on foot")}: {Km(much)}", this1 ? "And it isn't over yet." : $"It began {On(week)}.", this1 || now < 50 ? -1 : (float)(now / much)));
        }
        return [.. all];
    }
    void Rides1(Mark[] all, int x, int y, int wide, int end, bool low)
    {
        var first = all.Where(m => m.Has).MaxBy(m => m.Name == "Farthest" ? 1 : 0); y = Boast(all, first, x, y, wide, low, all.Any(m => m.Ride != null) ? " OK on a trophy opens its ride." : ""); const int side = 62; int w = (wide - side - 24) / 4, h = (end - y - 8) / 2;
        for (int row = 0; row < 2; row++)
        {
            int ry = y + row * (h + 8); bool any = all.Skip(row * 4).Take(4).Any(m => m.Has); D.Sunk(x, ry, side - 8, h); Giant(Art[row == 0 ? "icon_bike" : "icon_foot"], x + side / 2 - 4, ry + h / 2, 2, any ? 255 : 90);
            for (int i = 0; i < 4; i++) Trophy(all[row * 4 + i], x + side + i * (w + 8), ry, w, h, row * 4 + i);
        }
    }
    /// <summary>A mountain with snow on it: there is none among the pictures.</summary>
    static readonly Sprite s_mountain = Drawn(".........k..........|........kwk.........|.......kwwwk........|......kwwwsk........|......kwwssk...k....|.....kwwwsssk.kwk...|....kwgwwsgsskwwsk..|....kggwgsddskgwsk..|...kgggggddddkggdsk.|..kggggggdddddkgddk.|..kgggggddddddkggddk|.kggggggdddddddkgddk|kgggggggddddddddkddk|kllllllllllllllllllk|kkkkkkkkkkkkkkkkkkkk");
    static Sprite Drawn(string rows)
    {
        var all = rows.Split('|'); int w = all.Max(r => r.Length); var p = new uint[w * all.Length];
        for (int v = 0; v < all.Length; v++) for (int u = 0; u < all[v].Length; u++) if (all[v][u] switch { 'k' => 0x17130E, 'w' => 0xF4F6FA, 's' => 0xB4C0D2, 'g' => 0x8D8372, 'd' => 0x5E574B, 'l' => 0x3F7A34, _ => -1 } is >= 0 and var c) p[v * w + u] = Canvas.Ink(c); return new(p, w, 0, 0, w, all.Length);
    }

    // ---- routes

    /// <summary>A route the way it was ridden or run. <paramref name="Tries"/> are the clean finishes that are still known, the oldest first.</summary>
    sealed record RouteRow(Route Route, Gait Gait, string Name, int Times, int Medal, Try? Best, Try[] Tries) { public bool New => Best != null && (DateTime.Today - Best.Day.Date).Days is >= 0 and < 7; public string Key => Route.Id + Gait; }
    RouteRow[] RouteRows()
    {
        var r = P.Routes; List<RouteRow> all = []; var done = Every.SelectMany(o => o.Earned.Routes.Select(d => (o.Day, Done: d))).ToLookup(d => d.Done.Id);
        foreach (var a in r.All.Where(a => r.Finishes(a.Id) > 0))
        {
            var t = r.Lay(a); var rows = new[] { Gait.Wheels, Gait.Jog, Gait.Walk }.Select(g => (Gait: g, Rows: r.Book.Table(t, g))).ToArray(); bool walks = rows[2].Rows.Count > 0; int feet = done[a.Id].Count(d => d.Done.OnFoot);
            foreach (var (gait, table) in rows)
            {
                bool foot = gait != Gait.Wheels; if (table.Count == 0 && (foot || rows.Any(o => o.Rows.Count > 0))) continue; var best = table.Count > 0 ? table[0] : null; var tries = table.ToList();
                // the book keeps the five best, the outings know the others; an outing doesn't say whether somebody jogged or walked, nor over how many of the hills
                if (best != null && !(foot && walks)) foreach (var (day, d) in done[a.Id]) if (d.Clean && d.OnFoot == foot && d.Seconds >= best.Seconds && !tries.Any(b => Math.Abs(b.Seconds - d.Seconds) < 0.05f)) tries.Add(new(d.Seconds, day, d.Place));
                all.Add(new(a, gait, a.Name + (gait == Gait.Walk ? ", walking" : foot ? ", on foot" : ""), Math.Max(tries.Count, foot ? walks ? 0 : feet : r.Finishes(a.Id) - feet), r.Medal(a.Id), best, [.. tries.OrderBy(b => b.Day)]));
            }
        }
        return [.. all.OrderByDescending(a => a.Best != null).ThenByDescending(a => a.Best?.Day).ThenBy(a => a.Route.Km)];
    }
    readonly Dictionary<(string, Mover), (float Silver, float Gold)> _asks = [];
    /// <summary>The seconds that silver and gold ask of these legs, or zeros when the rider now moves another way. One is worked out in every picture at most, because it takes a while.</summary>
    (float Silver, float Gold) Asks(RouteRow r, ref bool may)
    {
        if (r.Route.Riders > 0 || r.Gait != P.Now.Gait()) return default; var key = (r.Route.Id, P.Routes.Legs); if (_asks.TryGetValue(key, out var a)) return a; if (!may) return default; may = false; if (_asks.Count > 200) _asks.Clear(); var (_, _, silver, gold) = P.Routes.Tell(r.Route); return _asks[key] = (silver, gold);
    }
    /// <summary>What the next medal wants, in few words.</summary>
    static (string Text, int Ink) Wanted(RouteRow r, (float Silver, float Gold) asks)
    {
        if (r.Medal >= 3) return ("Gold", Gold1); if (r.Route.Riders > 0) return (r.Medal == 2 ? "Win it for gold" : "Come 2nd for silver", Tint.Yellow); if (r.Best == null) return ("Ride it in one go", Tint.Yellow); if (asks.Gold <= 0) return ("", 0);
        float want = r.Medal == 2 ? asks.Gold : asks.Silver; string to = r.Medal == 2 ? "gold" : "silver"; double left = Math.Ceiling(r.Best.Seconds - want); return left > 0 ? ((left < 60 ? $"{left:0} s" : Clock(left)) + " to " + to, Tint.Yellow) : ($"{Clock(Math.Floor(want))} for {to}", Tint.Yellow);
    }
    void Routes1(RouteRow[] all, int x, int y, int wide, int end, bool low)
    {
        var fresh = all.Where(r => r.New).MaxBy(r => r.Best!.Day); int golds = all.Select(r => r.Route).Distinct().Count(r => P.Routes.Medal(r.Id) == 3), medals = all.Select(r => r.Route).Distinct().Count(); string prize = RoutePrizes.Next(H) is { } p ? $"Win or better {Many(Math.Max(1, p.Medals - RoutePrizes.Medals(H)), "medal")}, and you get: {Name(p.Item)}." : "Every prize for medals is yours.";
        string big = fresh != null ? $"{fresh.Name}: {Clock(fresh.Best!.Seconds)}, your best!" : golds > 0 ? $"{Many(golds, "gold medal")} on {Many(medals, "route")}" : $"{Many(medals, "route")} finished, {Many(medals, "medal")} won"; y = Boast(big, low ? null : prize, x, y, wide);
        var chosen = all.FirstOrDefault(r => r.Key == _route) ?? fresh ?? all[0]; int lw = wide * 46 / 100, h = end - y; const int line = 58; bool may = true; var target = Asks(chosen, ref may);
        D.Sunk(x, y, lw, h); bool longer = all.Length * line + 4 > h - 4; int from = longer ? D.Scroll("records", ref _listAt, x + 2, y + 2, lw - 4, h - 4, all.Length * line + 4) : 0, rw = lw - (longer ? 24 : 4);
        for (int i = 0; i < all.Length; i++)
        {
            var r = all[i]; int ry = y + 4 + i * line - from; if (ry < y - line || ry > y + h) continue; C.Clip(x + 2, y + 2, rw, h - 4); var (text, ink) = Wanted(r, Asks(r, ref may)); bool on = D.Row(x + 4, ry, rw - 4, line - 4, y + 2, y + h - 2, new Option("Show", r.Name, () => _route = r.Key));
            if (r == chosen) { C.Fill(x + 4, ry, rw - 4, line - 4, 0x8A1E10, 110); C.Edge(x + 4, ry, rw - 4, line - 4, 0xB04030, 160); } else C.Fill(x + 4, ry, rw - 4, line - 4, on ? 0xFFFFFF : 0, on ? 24 : 40);
            if (r.Medal > 0) Giant(Art["medal_" + Low(s_medals[r.Medal])], x + 28, ry + line / 2 - 2, 3); string best = r.Best != null ? Clock(r.Best.Seconds) : ""; int bw = D.Bold.Wide(best) * 2; Short(D.Plain, r.Name, x + 56, ry + 1, rw - 72 - bw, r == chosen ? Tint.White : Tint.Orange); D.Right(D.Bold, best, x + rw - 8, ry + 1, r.New ? Tint.Green : Tint.White, true, 2);
            D.Text(D.Plain, r.Times == 1 ? "once" : r.Times == 2 ? "twice" : r.Times > 0 ? $"{r.Times} times" : "", x + 56, ry + 26, Soft, true, 2); D.Right(D.Plain, text, x + rw - 8, ry + 26, ink, true, 2);
        }
        C.Whole(); Chosen(chosen, target, x + lw + 8, y, wide - lw - 8, h);
    }
    /// <summary>One route by itself: its medal, its best time, and every clean finish as a dot, the faster the higher.</summary>
    void Chosen(RouteRow r, (float Silver, float Gold) asks, int x, int y, int w, int h)
    {
        Niche(x, y, w, h, false); int by = y + h - 9; var medal = r.Medal > 0 ? Art["medal_" + Low(s_medals[r.Medal])] : null; Giant(medal, x + 54, y + 62, 6); if (medal != null && r.New) Glint(medal, x + 54, y + 62, 6, 0);
        int tx = x + 108; Short(D.Plain, r.Name, tx, y + 4, w - 112, Tint.Orange); D.Text(D.Large, r.Best != null ? Clock(r.Best.Seconds) : "No time yet", tx, y + 28, Tint.White, true, 2); if (r.Best != null) D.Text(D.Plain, r.New ? Fresh(r.Best.Day) : When(r.Best.Day, "d MMM"), tx + D.Large.Wide(Clock(r.Best.Seconds)) * 2 + 16, y + 46, r.New ? Tint.Green : Soft, true, 2);
        var (want, ink) = Wanted(r, asks); string next = r.Medal >= 3 ? "Gold is won. Now beat yourself" : want == "" ? $"{(r.Gait == Gait.Wheels ? "By bike" : r.Gait == Gait.Jog ? "Jogging" : "Walking")}, your best time" : want; Short(D.Plain, next, tx, y + 84, w - 116, r.Medal >= 3 ? Gold1 : want == "" ? Soft : ink);
        int top = y + 120, bottom = by - 32; if (r.Best == null || r.Tries.Length == 0) { Words("Ride it from start to finish without stopping, and its time stands here.", x + 20, top + 20, w - 40, Soft); return; } if (bottom - top < 60) return;
        var tries = r.Tries.TakeLast(20).ToArray(); if (!tries.Contains(r.Best)) tries = [r.Best, .. tries.Skip(1)]; float best = r.Best.Seconds, worst = Math.Min(tries.Max(t => t.Seconds), best * 1.4f), goal = r.Medal == 1 ? asks.Silver : r.Medal == 2 ? asks.Gold : 0; float fast = goal > 0 ? Math.Min(best, goal) : best, slow = Math.Max(Math.Max(worst, goal), fast * 1.04f + 3), air = (slow - fast) * 0.1f; fast -= air; slow += air;
        int left = x + 104, right = x + w - 30; int Y(float s) => top + (int)((bottom - top) * (Math.Min(s, slow) - fast) / (slow - fast)); int X(int i) => tries.Length == 1 ? (left + right) / 2 : left + 14 + (right - left - 14) * i / (tries.Length - 1); C.Fill(x + 10, top - 4, w - 20, bottom - top + 8, 0, 90);
        // the time that wins the next medal, and one's own best, each said at its own height
        int gy = -99; if (goal > 0) { gy = Y(goal); int g = r.Medal == 1 ? 0xD0D4DC : Gold1; for (int u = left; u < right; u += 10) C.Fill(u, gy, 6, 2, g); D.Right(D.Plain, Clock(Math.Floor(goal)), left - 8, gy - 13, g, true, 2); if (goal < best) D.Text(D.Plain, r.Medal == 1 ? "Silver" : "Gold", left + 4, gy + 2, g, true, 2); }
        void Side(float s, int c) { int sy = Y(s); if (Math.Abs(sy - gy) < 25) return; D.Right(D.Plain, Clock(s), left - 8, sy - 13, c, true, 2); gy = sy; } int was = gy; Side(best, Tint.White); if (tries.Length > 1 && Math.Abs(Y(worst) - was) >= 25) Side(worst, Soft);
        for (int i = 1; i < tries.Length; i++) C.Line(new(X(i - 1), Y(tries[i - 1].Seconds)), new(X(i), Y(tries[i].Seconds)), 2, 0x6E6250);
        for (int i = 0; i < tries.Length; i++) { bool top1 = tries[i] == r.Best; int cx = X(i), cy = Y(tries[i].Seconds); C.Disc(cx + 1, cy + 2, top1 ? 9 : 6, 0); C.Disc(cx, cy, top1 ? 9 : 6, top1 ? Gold1 : Lately); if (top1) { C.Disc(cx, cy, 6, 0xFFE070); Twinkle(cx, cy, 2, 1); } if (D.Over(cx - 9, cy - 9, 18, 18) && !D.Walks) D.Tip($"{Clock(tries[i].Seconds)}, {Day(tries[i].Day)}"); }
        if (tries.Length == 1) D.Middle(D.Plain, "One finish so far", x, bottom + 5, w, Soft, true, 2); else { D.Text(D.Plain, When(tries[0].Day, "d MMM"), left, bottom + 5, Soft, true, 2); D.Right(D.Plain, When(tries[^1].Day, "d MMM"), right + 10, bottom + 5, Soft, true, 2); }
    }

    // ---- adventure

    /// <summary>What can be found and how seldom it comes: a name, its picture, and kills for one.</summary>
    static readonly Dictionary<string, (string Name, string Icon, int OneIn)> s_rare = Rules.Drops.List.Select(d => d.Wear is { } g ? (g.Name, Picture(g), d.OneIn) : (Items.Of(d.Rare!).Name, d.Rare!, d.OneIn)).Concat(Finds.List.Select(f => (Items.Of(f.Look).Name, f.Look, Finds.LookIn))).GroupBy(d => d.Item1).ToDictionary(g => g.Key, g => g.MaxBy(d => d.Item3));
    Mark[] DeedMarks()
    {
        // everybody is born with ten hitpoints: nothing to boast of
        List<Mark> all = []; var skill = Enum.GetValues<Skill>().Where(s => (int)s < Levels.Count && !(s == Skill.Hitpoints && Levels.Of(H.Points[(int)s]) <= 10)).MaxBy(s => H.Points[(int)s]); double have = H.Points[(int)skill]; int level = Levels.Of(have);
        if (level <= 1) all.Add(new("Highest skill", "", "Everything you do trains one", Art["skill_total"])); else { double from = Levels.Total(level), to = level < Levels.Most ? Levels.Total(level + 1) : 0; all.Add(new($"{skill}", $"Level {level}", to > 0 ? $"{Math.Ceiling(to - have):N0} XP to {level + 1}" : "Nothing left to learn", Art[Big1(skill)], default, null, $"{skill} level {level}, your best skill", to > 0 ? $"Only {Math.Ceiling(to - have):N0} XP to level {level + 1}." : "There is no higher one.", to > 0 ? (float)((have - from) / (to - from)) : -1)); }
        void Most(string name, string told, Sprite? icon, Func<Earned, double> by, Func<double, string> say, string none)
        {
            var o = Every.Where(e => by(e.Earned) > 0).MaxBy(e => by(e.Earned)); if (o == null) { all.Add(new(name, "", none, icon)); return; } double much = by(o.Earned), before = Every.Where(b => b.Start < o.Start).Select(b => by(b.Earned)).DefaultIfEmpty().Max();
            all.Add(new(name, say(much), Day(o.Day), icon, o.Day, o == P.Training.Now ? null : o, $"{told}: {say(much)}, {On(o.Day)}", before > 0 ? $"The best outing before that brought {say(before)}." : "The first of its kind."));
        }
        Most("Most XP at once", "Most XP in one outing", Art["skill_total"], e => e.Points.Values.Sum(), v => $"{v:N0} XP", "Work, fight or finish a route"); Most("Most wins at once", "Your best day in battle", Art["tab_combat"], e => e.Beaten.Values.Sum(), v => Many((long)v, "win"), "Ride up to a rat and win"); Most("Most coins at once", "Your richest outing", D.Coins(10000), e => e.Coins, v => $"{v:N0}", "Sell something, or win it");
        var finds = Every.SelectMany(o => o.Earned.Finds.Select(f => (Name: f, Ride: o))).Where(f => s_rare.ContainsKey(f.Name)).OrderByDescending(f => s_rare[f.Name].OneIn).ThenByDescending(f => f.Ride.Start).FirstOrDefault();
        if (finds.Name != null) { var (name, icon, one) = s_rare[finds.Name]; all.Add(new("Rarest find", name, $"One in {one}", Art[icon], finds.Ride.Day, finds.Ride == P.Training.Now ? null : finds.Ride, $"Rarest find: {name}, one in {one}", $"Found {On(finds.Ride.Day)}.")); } else all.Add(new("Rarest find", "", "Foes drop odd things. Win some", Art["flag_ghost"]));
        var (got, of) = Log.Done(H); int rank = Log.RankOf(H); all.Add(got == 0 ? new("Collection", "", "Keep one of everything", Art["tab_magic"]) : new("Collection", $"{got} of {of}", rank < Log.Ranks.Length ? $"{Log.Ranks[rank].Count - H.Got.Count:N0} to the next rank" : "Nobody has more", Art["tab_magic"], default, null, "", "", rank < Log.Ranks.Length && (rank > 0 ? Log.Ranks[rank - 1].Count : 0) is var had ? (H.Got.Count - had) / (float)(Log.Ranks[rank].Count - had) : 1)); return [.. all];
    }
    void Deeds1(Mark[] all, int x, int y, int wide, int end, bool low)
    {
        if (!all.Take(5).Any(m => m.Has)) { Bare("tab_combat", "Every hero starts small", "Your highest skill, your best haul and your rarest find get a place here. Follow the first quest, or fight a rat.", x, y, wide, end - y); return; }
        y = Boast(all, all.First(m => m.Has), x, y, wide, low); int w = (wide - 16) / 3, h = (end - y - 8) / 2; for (int i = 0; i < 6; i++) Trophy(all[i], x + i % 3 * (w + 8), y + i / 3 * (h + 8), w, h, i);
    }
}
