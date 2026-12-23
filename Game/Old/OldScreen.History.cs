using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Every outing there was: this week day by day, the months before it as dots, and the list with what each of them brought.</summary>
sealed partial class OldScreen
{
    // the three ways of moving, in colours that are none of the zones'
    const int BikeInk = 0xCDA868, FootInk = 0x62B5AA, KeysInk = 0x7C7468;
    /// <summary>The outing that was looked at last, and when: whoever comes back to the list goes on from there.</summary>
    DateTime _left; double _leftAt = -9; bool _turns;

    static int WayInk(Way w) => w switch { Way.Bike => BikeInk, Way.Foot => FootInk, _ => KeysInk };
    static int MovedBy(Outing o) => (o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0);
    void Look(Outing o) { (_ride, _brought) = (P.Training.Ledger.Outings.Whole(o), false); (_turns, _back) = (true, true); }

    void HistoryPage(int x, int y, int wide, int high)
    {
        if (_ride is { } o) { OneOfThem(o, x, y, wide, high); return; }
        var way = Known("mostly", () => Every.Count(e => e.Chief == Way.Foot) > Every.Count(e => e.Chief == Way.Bike) ? Way.Foot : Way.Bike); bool low = high < 500;
        var (big, small) = Known("week's words", () => WeekWords(way)); int from = y; Won(x + wide, y, wide - 40 - D.Large.Wide(big) * 2, wide - 40 - D.Plain.Wide(small) * 2); Headline(big, null, x + 2, y - 12, wide - 4); Short(D.Plain, small, x + 2, y + 45, wide - 4, Tint.White); y += 80; int strip = low ? 78 : 104; ThisWeek(way, x, y, wide, strip); y += strip + 10; high -= y - from;
        if (Every.Count == 0) { Inviting(x, y, wide, high); return; }
        const int calendar = 332; int list = wide - calendar - 10; var (seen, upper, lower) = TheList(x + calendar + 10, y, list, high); Calendar(way, x, y, calendar, high, seen, upper, lower);
    }

    /// <summary>The week in a few words: the goal when it is reached, being ahead of last week by the same day, or simply what was done.</summary>
    (string, string) WeekWords(Way way)
    {
        if (Every.Count == 0) return ("Your story starts here", "Every ride, run and adventure is kept on this page.");
        string Sum(Total b, Total f) => string.Join(" and ", new[] { b.Count > 0 ? $"{Many(b.Count, "ride")}, {Km(b.Metres)} in {Hours(b.Seconds)}" : "", f.Count > 0 ? $"{Many(f.Count, "run")}, {Km(f.Metres)}" : "" }.Where(s => s != ""));
        var (b, bw) = Statistics.SoFar(Every, Way.Bike, DateTime.Today, false); var (f, fw) = Statistics.SoFar(Every, Way.Foot, DateTime.Today, false); var (done, goal) = Week(way); var (now, was) = way == Way.Bike ? (b, bw) : (f, fw); string did = Sum(b, f), day = When(DateTime.Today, "dddd");
        // whoever played by keyboard this week hears of that, without a goal
        if (b.Count + f.Count == 0 && Statistics.SoFar(Every, Way.Keys, DateTime.Today, false).Now is { Count: > 0 } k) return ($"{Many(k.Count, "outing")} this week!", $"{Km(k.Metres)} by keyboard in {Hours(k.Seconds)}.");
        if (b.Count + f.Count == 0) { var last = (Statistics.Spans(Every, Way.Bike, DateTime.Today, false, 2)[0].Sum, Statistics.Spans(Every, Way.Foot, DateTime.Today, false, 2)[0].Sum); return ($"{Many(Every.Count, "outing")} so far!", Sum(last.Item1, last.Item2) is { Length: > 0 } s ? $"Last week: {s}." : $"The next one is this week's first."); }
        long more = now.Seconds - was.Seconds; string? ahead = was.Seconds > 0 && more >= 300 ? $"{Hours(more)} more than last week by {day}" : null;
        if (goal > 0 && done >= goal) return ("This week's goal is reached!", did + (ahead != null ? $", {ahead}." : "."));
        if (ahead != null) return ($"{Hours(more)} ahead of last week!", $"{did}. Last week by {day} it was {Hours(was.Seconds)}.");
        int left = 6 - (DateTime.Today - Statistics.Monday(DateTime.Today)).Days; return (Every.Count == 1 ? b.Count > 0 ? "Your first ride!" : "Your first run!" : string.Join(" and ", new[] { b.Count > 0 ? Many(b.Count, "ride") : "", f.Count > 0 ? Many(f.Count, "run") : "" }.Where(s => s != "")) + " this week!", $"{(b.Count > 0 ? $"{Km(b.Metres)} in {Hours(b.Seconds)}" : $"{Km(f.Metres)} in {Hours(f.Seconds)}")}{(left > 1 ? $", and {left} more days to come" : left == 1 ? ", and Sunday still to come" : "")}.");
    }

    /// <summary>What the adventure brought this week, large at the right of the headline: a skill once, with its highest level.</summary>
    void Won(int right, int y, int room, int below)
    {
        var all = Known("week won", () => Every.Where(o => o.Day >= Statistics.Monday(DateTime.Today)).SelectMany(o => Story(o).Icons).GroupBy(i => i.Icon).Select(g => (Icon: g.Key, Number: g.First().Number == "" ? g.Count() > 1 ? $"x{g.Count()}" : "" : $"{g.Max(i => int.Parse(i.Number))}")).OrderBy(i => i.Number != "" && i.Number[0] != 'x').ToArray());
        if (all.Length == 0) return; int at = right, most = right - Math.Min(room, 620); bool any = false;
        foreach (var (icon, number) in all) { if (Art[icon] is not { } s) continue; int n = number == "" ? 0 : D.Bold.Wide(number) * 2 + 6, w = s.W * 2 + n + 18; if (at - w < most) break; at -= w; any = true; Giant(s, at + 14 + s.W, y + 22, 2); if (n > 0) D.Text(D.Bold, number, at + 18 + s.W * 2, y + 12, number[0] == 'x' ? Tint.White : Tint.Green, true, 2); }
        const string said = "Won this week"; if (any && D.Plain.Wide(said) * 2 < below) D.Right(D.Plain, said, right - 4, y + 45, Tint.Orange, true, 2);
    }

    /// <summary>Seven days from Monday, a mark in them for each outing, and how far it is to the week's goal.</summary>
    void ThisWeek(Way way, int x, int y, int w, int h)
    {
        int gw = w > 1000 ? 214 : 200, dw = (w - gw - 6) / 7; var monday = Statistics.Monday(DateTime.Today); var days = Known("days", () => Every.Where(o => o.Day >= monday).ToLookup(o => o.Day)); bool tall = h > 90; D.Aside = true;
        for (int i = 0; i < 7; i++)
        {
            var day = monday.AddDays(i); int dx = x + i * dw, mx = dx + dw / 2 - 3, my = tall ? y + 50 : y + h - 25; bool now = day == DateTime.Today, later = day > DateTime.Today; var all = days[day].ToArray(); D.Sunk(dx, y, dw - 6, h); if (later) C.Fill(dx + 1, y + 1, dw - 8, h - 2, 0, 60); if (now) { C.Edge(dx, y, dw - 6, h, Tint.Yellow); C.Edge(dx + 1, y + 1, dw - 8, h - 2, Tint.Yellow, 110); }
            D.Middle(D.Plain, now ? "Today" : When(day, "ddd"), dx, y + 1, dw - 6, now ? Tint.Yellow : later ? 0xA87038 : Tint.Orange, true, 2);
            if (all.Length == 0) { if (now) { for (int k = 0; k < 16; k += 2) C.Disc(mx + (int)(17 * MathF.Cos(k * MathF.PI / 8)), my + (int)(17 * MathF.Sin(k * MathF.PI / 8)), 1.5f, Soft); } else C.Disc(mx, my, 3, 0x6A5F4E); continue; }
            var shown = all.OrderByDescending(o => o.Chief != Way.Keys).ThenByDescending(o => o.Main.Seconds).Take(dw > 110 ? 3 : 2).OrderBy(o => o.Start).ToArray(); int step = shown.Length > 1 ? Math.Min(48, (dw - 46) / (shown.Length - 1)) : 0, at = mx - step * (shown.Length - 1) / 2;
            foreach (var o in shown) { int r = (int)Math.Clamp(13 + o.Main.Seconds / 420f, 15, tall ? 25 : 21); C.Disc(at + 1, my + 2, r, 0, 130); C.Disc(at, my, r, WayInk(o.Chief)); C.Disc(at, my, r, Tint.White, 70, r - 1.5f); C.Mid(Art[WayIcon(o.Chief)], at - 15, my - 15, 30, 30); at += step; }
            if (tall) D.Middle(D.Plain, all.Sum(MovedBy) is > 0 and var s ? Hours(s) : Hours(all.Sum(o => o.Main.Seconds)), dx, y + h - 30, dw - 6, all.Any(o => o.Chief != Way.Keys) ? Tint.White : Tint.Grey, true, 2);
            if (D.Place(dx, y, dw - 6, h, new Option("Open", now ? "Today" : When(day, "dddd"), () => Look(shown.MaxBy(o => o.Main.Seconds)!)))) C.Fill(dx + 1, y + 1, dw - 8, h - 2, Tint.White, 20);
        }
        D.Aside = false; int gx = x + 7 * dw, gr = w - 7 * dw; var (done, goal) = Week(way); bool full = done >= goal; D.Sunk(gx, y, gr, h); D.Middle(D.Plain, full ? "Goal reached" : tall ? "This week's goal" : "Week's goal", gx, y + 1, gr, full ? Tint.Green : Tint.Orange, true, 2);
        string have = Hours(done < 60 ? goal : done), of = done < 60 ? "" : $" of {Hours(goal)}"; int size = tall && D.Bold.Wide(have) * 3 + D.Plain.Wide(of) * 2 < gr - 12 ? 3 : 2, both = D.Bold.Wide(have) * size + D.Plain.Wide(of) * 2, tx = gx + (gr - both) / 2, ty = tall ? y + 32 : y + 26; D.Text(D.Bold, have, tx, ty, Tint.White, true, size); D.Text(D.Plain, of, tx + D.Bold.Wide(have) * size, ty + (size == 3 ? 12 : 0), Soft, true, 2); D.Bar(gx + 12, y + h - (tall ? 24 : 20), gr - 24, tall ? 14 : 11, goal > 0 ? done / (float)goal : 1, 0x22A52A, 0x23201B);
    }

    /// <summary>The weeks one under the other, the newest on top, a dot for each day as large as its time. The list beside it says where it stands with a lighter ground.</summary>
    void Calendar(Way way, int x, int y, int w, int h, DateTime seen, DateTime upper, DateTime lower)
    {
        const int line = 26, day = 28, head = 30; int left = x + 52, rows = (h - head - 6) / line; D.Sunk(x, y, w, h); var monday = Statistics.Monday(DateTime.Today); int weeks = (monday - Statistics.Monday(Every[0].Day)).Days / 7 + 1, skip = Math.Clamp((monday - Statistics.Monday(upper)).Days / 7 - 2, 0, Math.Max(0, weeks - rows));
        var days = Known("all days", () => Every.GroupBy(o => o.Day).ToDictionary(g => g.Key, g => { var o = g.MaxBy(o => MovedBy(o) * 100L + o.Main.Seconds)!; return (Most: o, Seconds: g.Sum(MovedBy) is > 0 and var s ? s : o.Main.Seconds, Medal: g.SelectMany(o => Feats.GetValueOrDefault(o.Start) ?? []).ToArray() is { Length: > 0 } f ? f.Any(f => f.Stands) ? "medal_gold" : "medal_silver" : ""); })); var sums = Known("all weeks", () => Every.GroupBy(o => Statistics.Monday(o.Day)).ToDictionary(g => g.Key, g => (Sum: Total.Of(g, way).Seconds, Else: Total.Of(g, way == Way.Bike ? Way.Foot : Way.Bike).Seconds))); long most = sums.Values.Max(s => s.Sum);
        for (int d = 0; d < 7; d++) D.Middle(D.Plain, "MTWTFSS"[d].ToString(), left + d * day, y + 3, day, Tint.Orange, true, 2); C.Mid(Art[WayIcon(way)], left + 7 * day + 6, y + 4, w - 58 - 7 * day, 24); D.Aside = true; string month = "";
        for (int i = 0; i < rows && i + skip < weeks; i++)
        {
            var week = monday.AddDays(-7 * (i + skip)); int ly = y + head + i * line; if (week.AddDays(6) >= lower && week <= upper) C.Fill(x + 2, ly, w - 4, line, Tint.White, 16);
            string m = When(week.AddDays(6) > DateTime.Today ? DateTime.Today : week.AddDays(6), "MMM"); if (m != month) { if (i > 0) C.Fill(x + 8, ly, w - 16, 1, 0x6A5F4E); D.Text(D.Plain, month = m, x + 8, ly, Tint.Yellow, true, 2); }
            for (int d = 0; d < 7; d++)
            {
                var date = week.AddDays(d); int mx = left + d * day + day / 2, my = ly + line / 2; if (date > DateTime.Today) continue; bool now = date == DateTime.Today;
                if (!days.TryGetValue(date, out var one)) { if (now) C.Disc(mx, my, 8, Tint.Yellow, 255, 6.6f); else C.Fill(mx - 1, my - 1, 2, 2, 0x7A6E5B); continue; }
                float r = Math.Clamp(MathF.Sqrt(one.Seconds / 3600f) * 9, 3.5f, 12); C.Disc(mx, my, r, WayInk(one.Most.Chief), one.Most.Chief == Way.Keys ? 170 : 255); if (one.Medal != "") C.Mid(Art[one.Medal], mx - 8, my - 8, 16, 16);
                bool on = D.Place(left + d * day, ly, day, line, new Option("Open", Day(date), () => Look(one.Most))); if (on || date == seen) C.Disc(mx, my, 13, Tint.White, 255, 11.4f); else if (now) C.Disc(mx, my, 13, Tint.Yellow, 255, 11.6f); if (on) D.Tip($"{Day(date)}: {Hours(one.Seconds)} {ByWay(one.Most.Chief)}");
            }
            // a week without the usual way says the other one's time, in its own colour
            var (sum, other) = sums.GetValueOrDefault(week); if (sum + other > 0) D.Right(D.Plain, Hours(sum > 0 ? sum : other), x + w - 8, ly, sum == 0 ? WayInk(way == Way.Bike ? Way.Foot : Way.Bike) : sum == most && weeks > 3 ? Tint.Yellow : Tint.White, true, 2);
        }
        D.Aside = false; int end = y + head + (weeks - skip) * line; if (end < y + h - 60) { D.Middle(D.Plain, "It all began on", x, end + 8, w, Soft, true, 2); D.Middle(D.Plain, When(Every[0].Day, "d MMMM yyyy"), x, end + 34, w, Tint.White, true, 2); }
    }

    /// <summary>Which outings were better than any before: found out by walking through them all.</summary>
    Dictionary<DateTime, List<Feat>> Feats => Known("feats", () => Statistics.Feats(Every));
    static string FeatWords(Feat f) { string then = f.Stands ? "" : " until then"; return f.Span switch { -1 => $"Farthest{(f.Stands ? " of all" : then)}: {Km(f.Much)}", -2 => $"Best time{then}: {f.Route}, {Clock(f.Much)}", -3 => $"Race won: {f.Route}", var s => $"Best {s_spans[s]}{then}: {f.Much:0} watts" }; }

    /// <summary>What a row shows at its end: a medal, a quest, levels with their number, finds; and the same in words.</summary>
    ((string Icon, string Number)[] Icons, string Words) Story(Outing o) => Known("story" + o.Start.Ticks, () =>
    {
        List<(string, string)> all = []; List<string> say = []; if (Feats.TryGetValue(o.Start, out var feats)) { all.Add((feats.Any(f => f.Stands) ? "medal_gold" : "medal_silver", "")); say.AddRange(feats.Select(FeatWords)); }
        foreach (string q in o.Earned.Quests) { all.Add(("tab_quests", "")); say.Add("Quest complete: " + q); } foreach (var (s, l) in o.Earned.Levels.OrderByDescending(l => l.Value[1])) { all.Add(("skill_" + Low(s), $"{l[1]}")); say.Add($"{s} level {l[1]}"); }
        foreach (string f in o.Earned.Finds.Distinct()) { all.Add((Items.All.Values.FirstOrDefault(i => i.Name == f) is { } i && Art[i.Id] != null ? i.Id : "map_flag", "")); say.Add("Found: " + f); } return (all.ToArray(), string.Join('\n', say));
    });

    /// <summary>The months with their sums and under each its outings, newest first.</summary>
    /// <returns>The day under the mouse, and the newest and oldest that can be seen.</returns>
    (DateTime Seen, DateTime Upper, DateTime Lower) TheList(int x, int y, int w, int h)
    {
        var rows = Known("rows", () => Every.Reverse().GroupBy(e => Statistics.First(e.Day)).SelectMany(g =>
        {
            var (b, f) = (Total.Of(g, Way.Bike), Total.Of(g, Way.Foot)); string sum = b.Count > 0 ? $"{Many(b.Count, "ride")}, {Km(b.Metres)}, {Hours(b.Seconds)}" : f.Count > 0 ? $"{Many(f.Count, "run")}, {Km(f.Metres)}" : "", also = b.Count > 0 && f.Count > 0 ? $"{sum}, {Many(f.Count, "run")}" : sum;
            return g.Select(e => (Head: "", Sum: "", Also: "", One: (Outing?)e)).Prepend((When(g.Key, g.Key.Year == DateTime.Today.Year ? "MMMM" : "MMMM yyyy"), sum, also, null));
        }).ToArray());
        const int line = 38; int inner = w - 24, r = x + inner; bool broad = w > 700; D.Sunk(x, y, w, h);
        if (_clock - _leftAt < 0.5 && Array.FindIndex(rows, a => a.One?.Start == _left) is >= 0 and var was) { _listAt = Math.Clamp(_listAt, Math.Max(0, (was + 2) * line - h), was * line - line / 2); D.Stand(x + w / 2, y + 4 + was * line - _listAt + line / 2); } _leftAt = -9;
        // whoever walks always sees the row before and the one after, so that there is somewhere to go
        if (D.Walks && D.Over(x, y, w - 20, h)) { int i = Math.Clamp((D.Y - y - 4 + _listAt) / line, 0, rows.Length - 1), to = Math.Clamp(Math.Clamp(_listAt, Math.Max(0, (i + 2) * line + 8 - h), Math.Max(0, (i - 1) * line)), 0, Math.Max(0, rows.Length * line + 10 - h)); if (to != _listAt) { _listAt = to; D.Y = y + 4 + i * line - to + line / 2; D.Stand(D.X, D.Y); } }
        int from = D.Scroll("history", ref _listAt, x + 2, y + 2, w - 4, h - 4, rows.Length * line + 6); C.Clip(x + 2, y + 2, w - 20, h - 4); DateTime seen = default, upper = default, lower = default; long longest = Known("longest", () => Math.Max(1800, Every.Max(e => (long)e.Main.Seconds)));
        for (int i = 0; i < rows.Length; i++)
        {
            int ly = y + 4 + i * line - from; if (ly < y - line || ly > y + h) continue; var (head, sum, also, one) = rows[i];
            if (one == null) { D.Text(D.Bold, head, x + 10, ly + 6, Tint.Yellow, true, 2); int room = inner - 30 - D.Bold.Wide(head) * 2; D.Right(D.Plain, D.Plain.Wide(also) * 2 <= room ? also : sum, r - 4, ly + 6, Soft, true, 2); D.Thin(x + 8, ly + line - 3, inner - 8); continue; }
            if (ly + line / 2 > y && ly + line / 2 < y + h) { if (upper == default) upper = one.Day; lower = one.Day; }
            bool quiet = one.Chief == Way.Keys, on = D.Row(x + 4, ly, inner, line - 2, y + 2, y + h - 2, new Option("Open", Day(one.Day), () => Look(one))); if (on) { C.Fill(x + 4, ly, inner, line - 2, Tint.White, 24); seen = one.Day; } else if (i % 2 == 0) C.Fill(x + 4, ly, inner, line - 2, 0, 30);
            var m = one.Main; int ink = quiet ? Tint.Grey : Tint.White, ty = ly + 5, at = x + 178; C.Mid(Art[WayIcon(one.Chief)], x + 6, ly, 34, line - 2, quiet ? 150 : 255); D.Text(D.Plain, Day(one.Day), x + 46, ty, on ? Tint.White : quiet ? Tint.Grey : Tint.Orange, true, 2);
            D.Right(D.Plain, Hours(m.Seconds), at + 78, ty, ink, true, 2); D.Right(D.Plain, Km(m.Metres), at + 178, ty, ink, true, 2); at += 178;
            if (broad)
            {
                if (one.Chief == Way.Bike && one.Power is { Watts: > 0 } p) D.Right(D.Plain, (p.Estimated ? "~" : "") + $"{p.Watts:0} W", at + 84, ty, ink, true, 2);
                Stretch(one, at + 100, ly + 11, Math.Max(6, (int)(124 * m.Seconds / longest)), 14); at += 232;
            }
            else at += 14;
            var (icons, words) = Story(one); if (on && words != "") D.Tip(words); int ix = at; for (int k = 0; k < icons.Length; k++)
            {
                var s = Art[icons[k].Icon]; string n = icons[k].Number; int iw = (s?.W ?? 0) + (n == "" ? 0 : D.Plain.Wide(n) * 2 + 3) + 7; if (ix + iw > r - (k < icons.Length - 1 ? 26 : 2)) { D.Text(D.Plain, $"+{icons.Length - k}", ix, ty, Tint.Yellow, true, 2); break; }
                C.Mid(s, ix, ly, s?.W ?? 0, line - 2); if (n != "") D.Text(D.Plain, n, ix + s!.W + 3, ty, Tint.Green, true, 2); ix += iw;
            }
        }
        C.Whole(); if (h - rows.Length * line is >= 250 and var rest && broad) Explained(x, y + h - rest + (rest - 186) / 2, w, 62); return (seen, upper, lower);
    }
    /// <summary>As long as the outing was, and coloured by how hard it was where watts tell it.</summary>
    void Stretch(Outing o, int x, int y, int w, int h)
    {
        C.Fill(x - 1, y - 1, w + 2, h + 2, 0); int sum = o.Chief == Way.Bike ? o.Power?.Zones.Sum() ?? 0 : 0; if (sum == 0) C.Fill(x, y, w, h, WayInk(o.Chief), o.Chief == Way.Keys ? 140 : 230);
        else { long done = 0; int at = x; for (int z = 0; z < 7; z++) { done += o.Power!.Zones[z]; int to = x + (int)(w * done / sum); if (to > at) C.Fill(at, y, to - at, h, s_zones[z], 225); at = Math.Max(at, to); } } C.Fill(x, y, w, 2, Tint.White, 60);
    }

    /// <summary>One outing opened, and under it the ways to the ones before and after it.</summary>
    void OneOfThem(Outing o, int x, int y, int wide, int high)
    {
        (_left, _leftAt) = (o.Start, _clock); int at = Known("at" + o.Start.Ticks, () => { for (int i = 0; i < Every.Count; i++) if (Every[i].Start == o.Start) return i; return -1; }); int foot = y + high - 38, half = (wide - 10) / 2;
        Sheet(o, Day(Outings.Here(o.Start)) + When(Outings.Here(o.Start), ", H:mm"), Than(o, false), x, y, wide, high - 46, () => _ride = null);
        void To(int n, int bx, bool back)
        {
            if (at < 0 || n < 0 || n >= Every.Count) return; var one = Every[n]; bool on = D.Place(bx, foot, half, 38, new Option("Open", Day(one.Day), () => { bool was = _brought; Look(one); _brought = was; _back = back; })); D.Raised(bx, foot, half, 38, on); string say = $"{Day(one.Day)}, {Km(one.Main.Metres)}"; if (half > 480) say += $" in {Hours(one.Main.Seconds)}"; int ink = on ? Tint.White : Tint.Orange;
            C.Mid(Art[back ? "arrow_left" : "arrow_right"], back ? bx + 8 : bx + half - 32, foot, 24, 38); C.Mid(Art[WayIcon(one.Chief)], back ? bx + 38 : bx + half - 72, foot, 34, 38); if (back) D.Text(D.Plain, say, bx + 80, foot + 6, ink, true, 2); else D.Right(D.Plain, say, bx + half - 80, foot + 6, ink, true, 2);
        }
        To(at - 1, x, true); To(at + 1, x + wide - half, false); if (_turns) { _turns = false; D.Stand(_back ? x + half / 2 : x + wide - half / 2, foot + 19); }
    }
    bool _back = true;

    /// <summary>For whoever has nothing yet: what will stand here.</summary>
    void Inviting(int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); int line = Math.Min(62, (h - 80) / 3), top = y + (h - 3 * line - 40) / 2; D.Middle(D.Plain, "Pedal, jog or press W for two minutes and today gets its first mark.", x, top, w, Tint.White, true, 2); Explained(x, top + 46, w, line);
    }
    /// <summary>What the marks mean, for as long as there are few of them.</summary>
    void Explained(int x, int top, int w, int line)
    {
        int left = x + Math.Max(20, (w - 660) / 2);
        void One(int i, Action<int, int> paint, string say) { int ly = top + i * line; paint(left + 40, ly + line / 2); D.Text(D.Plain, say, left + 92, ly + line / 2 - 13, Soft, true, 2); }
        One(0, (mx, my) => { C.Disc(mx, my, 20, BikeInk); C.Mid(Art["icon_bike"], mx - 15, my - 15, 30, 30); }, "A mark for every outing, larger the longer it was"); One(1, (mx, my) => Giant(Art["medal_gold"], mx, my, 2), "A medal where you were better than ever before"); One(2, (mx, my) => { C.Mid(Art["tab_quests"], mx - 34, my - 15, 30, 30); C.Mid(Art["skill_strength"], mx + 4, my - 15, 30, 30); }, "The quests, levels and finds of that day");
    }
}
