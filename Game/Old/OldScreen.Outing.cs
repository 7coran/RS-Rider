using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>One outing on one sheet: the one going on, one of long ago, and the summary at the end. The ride stands on the left, what it brought in the game beside it.</summary>
sealed partial class OldScreen
{
    /// <summary>What stands under the adventure: nothing for a past ride, what is near while one goes on, and at its end the week's goal as well.</summary>
    enum After : byte { Nothing, Next, Goal }
    double _goalSeen = -9, _goalFrom;

    /// <summary>One outing straight away, for a picture of it.</summary>
    public void ShowOuting(Outing o) { AllStatistics(1); _ride = P.Training.Ledger.Outings.Whole(o); }

    void SummaryPage()
    {
        if (P.Training.Now is not { } o) { Shut(); return; }
        var (x, y, w, h) = Frame1(); Frame2(x, y, w, h); int by = y + h - 64, n = P.JustRiding ? 3 : 2, bw = (w - 32 - (n - 1) * 12) / n;
        Large(x + 16, by, bw, "Save and finish", () => Finished?.Invoke()); Large(x + 28 + bw, by, bw, o.Chief == Way.Bike ? "Ride on" : "Go on", Shut); if (n == 3) Large(x + 40 + 2 * bw, by, bw, "Adventure", () => { Shut(); P.Change(); });
        Sheet(o, o.Chief switch { Way.Bike => "Your ride", Way.Foot => "Your run", _ => "Your outing" }, x + 16, y + 16, w - 32, by - y - 28, null, After.Goal);
    }

    void NowPage(int x, int y, int wide, int high)
    {
        if (P.Training.Now is { } o) Sheet(o, o.Chief switch { Way.Bike => "This ride", Way.Foot => "This run", _ => "This outing" }, x, y, wide, high, null, After.Next);
        else if (Every.Count > 0) { var last = Known("last", () => P.Training.Ledger.Outings.Whole(Every[^1])); Sheet(last, "Last time: " + Day(Outings.Here(last.Start)), x, y, wide, high, null, After.Next); }
        else
        {
            int whole = high; high -= 170; D.Sunk(x, y, wide, whole); Giant(Art["icon_bike"], x + wide / 2, y + high / 2 - 74, whole < 500 ? 3 : 4); const string big = "Your first ride starts here"; int size = D.Large.Wide(big) * 2 < wide - 40 ? 2 : 1; D.Middle(D.Large, big, x, y + high / 2 - 20, wide, Tint.Yellow, true, size);
            Words("Pedal, jog or press W. From the first metre on you see here how far you came, what you learnt and what you found.", x + 60, y + high / 2 + 40, wide - 120, Tint.White);
            // what a first day can bring: a level, a quest and the first kilometres
            int rw = Math.Min(wide - 80, 620), rx = x + (wide - rw) / 2, ry = y + whole - 162; double have = H.Points[(int)Skill.Agility]; int level = Levels.Of(have); Nearly(new("skill_agility", $"Agility {level + 1}", $"{Math.Ceiling(Levels.Total(level + 1) - have):N0} XP", 0), rx, ry, rw);
            if (G.Journal.Next() is { } quest) { Nearly(new("tab_quests", quest.Name, "First quest", 0), rx, ry + 50, rw); ry += 50; } Nearly(new("map_flag", "10 km", "10.0 km left", 0), rx, ry + 50, rw);
        }
    }

    // ---- one outing

    /// <summary>One outing on one sheet, the same everywhere: what was best about it in large letters, the ride on the left, the adventure on the right.</summary>
    void Sheet(Outing o, string head, int x, int y, int w, int h, Action? back = null, After after = After.Nothing)
    {
        if (h >= 500 && (back != null || after == After.Goal) && P.Training.HasFile(o)) { h -= 54; FileRow(o, x, y + h + 6, w); }
        bool low = h < 500; int end = y + h, top = low ? 108 : 116, hx = x, side = low ? 88 : 104; var praise = Praise(o); var (big, small, icon) = praise[0];
        if (back != null) { bool on = D.Place(x, y, 44, top - 12, new Option("Back", "to all", back)); D.Raised(x, y, 44, top - 12, on); C.Mid(Art["arrow_left"], x, y, 44, top - 12); hx += 54; }
        if (Art[icon] is { } s) Giant(s, hx + side / 2 - 4, y + top / 2 - 6, Math.Clamp((side - 8) / Math.Max(s.W, s.H), 1, 4)); hx += side + 6;
        // what else was good, as long as the headline keeps its size. The plain distance is on a plate already, so it comes only with something to say
        var more = praise.Skip(1).Where(p => p.Icon != WayIcon(o.Chief) || Fair(o) != null).Take(2).ToArray(); int room = x + w - hx, pw = Math.Min(low ? 300 : 370, room - Math.Max(D.Large.Wide(big), D.Plain.Wide(small)) * 2 - 20), ph = (top - 18) / 2; if (more.Length > 0 && pw >= 250) room -= pw + 14; else more = [];
        var others = new[] { Way.Bike, Way.Foot, Way.Keys }.Where(k => k != o.Chief && o[k] is { Metres: >= 50 }).Select(k => $"{Km(o[k]!.Metres)} {ByWay(k)}").ToArray(); string all = head + ", and " + string.Join(", ", others); if (others.Length > 0 && D.Plain.Wide(all) * 2 <= room) head = all;
        int hy = y + (low ? 18 : 22); Short(D.Plain, head, hx, y - 4, room, Tint.Orange); int size = D.Large.Wide(big) * 2 <= room ? 2 : 1; Short(D.Large, big, hx, hy + (size == 1 ? 14 : 0), room, Tint.Yellow, size); Short(D.Plain, small, hx, hy + 57, room, Tint.White);
        for (int i = 0; i < more.Length; i++) { int px = x + w - pw, py = y + i * (ph + 6); D.Sunk(px, py, pw, ph); C.Mid(Art[more[i].Icon], px + 4, py, 40, ph); Short(D.Plain, more[i].Big, px + 50, py + (ph - 28) / 2, pw - 58, Tint.Yellow); }
        y += top; bool story = !o.Earned.Nothing || after != After.Nothing; int rw = story ? Math.Clamp(w * 38 / 100, 330, 430) : 0;
        Moved(o, x, y, w - (story ? rw + 10 : 0), end - y, low); if (story) Story(o, x + w - rw, y, rw, end - y, low, after);
    }

    (long Of, string Said, string? Folder) _filed;
    /// <summary>The file other programs read: a button that writes it, what came of it, and then the way to its folder.</summary>
    void FileRow(Outing o, int x, int y, int w)
    {
        var (of, said, folder) = _filed; if (of != o.Start.Ticks) (said, folder) = ("Upload it to Strava, Garmin Connect or TrainingPeaks yourself.", null);
        Large(x, y, 260, folder != null ? "Open the folder" : "Save ride file", () => { if (folder != null) RideFiles.Show(folder); else { var (what, where) = P.Training.SaveFiles(o); _filed = (o.Start.Ticks, what, where); } }); Short(D.Plain, said, x + 274, y + 8, w - 280, Soft);
    }

    /// <summary>The legs' side of it: three large numbers, a few small ones, and the line of the ride with its zones. Without a line, the outings before it stand there.</summary>
    void Moved(Outing o, int x, int y, int w, int h, bool low)
    {
        int end = y + h, big = low ? 62 : 84; var m = o.Main; var p = o.Power is { Watts: > 0 } && o.Chief == Way.Bike ? o.Power : null; string about = p is { Estimated: true } ? "about " : "", speed = m.Seconds > 0 ? $"{m.Metres / m.Seconds * 3.6:0.0} km/h" : ""; bool drawn = p != null && o.Lines is { Watts.Length: > 1 };
        (string Name, string Value)[] main = [("Time", Clock(m.Seconds)), ("Distance", Km(m.Metres)), p != null ? ("Average", $"{about}{p.Watts:0} W") : ("Speed", speed)];
        for (int i = 0; i < 3; i++) { int a = x + i * (w + 6) / 3, b = x + (i + 1) * (w + 6) / 3 - 6; Plate(a, y, b - a, big, main[i].Name, main[i].Value); } y += big + 6;
        List<(string Name, string Value)> all = []; if (m.Climbed >= 1) all.Add(("Climbed", $"{m.Climbed:N0} m")); if (m.Heart > 0) all.Add(("Heart", $"{m.Heart:0} bpm")); if (m.Cadence > 0) all.Add(o.Chief == Way.Foot ? ("Steps", $"{m.Cadence * 2:0}/min") : ("Cadence", $"{m.Cadence:0} rpm"));
        // a kilojoule at the pedals takes about one kilocalorie of food: legs are a quarter good
        if (p is { Kilojoules: >= 1 }) all.Add(("Calories", $"{p.Kilojoules:N0}")); if (p is { Top: > 0 }) all.Add(("Highest", $"{p.Top} W"));
        // on a low screen the line of the ride is worth more than these
        if (all.Count > 0 && !(low && drawn)) { for (int i = 0; i < all.Count; i++) { int a = x + i * (w + 6) / all.Count, b = x + (i + 1) * (w + 6) / all.Count - 6; D.Sunk(a, y, b - a, 58); D.Middle(D.Plain, all[i].Name, a, y + 2, b - a, Tint.Orange, true, 2); D.Middle(D.Bold, all[i].Value, a, y + 28, b - a, Tint.White, true, 2); } y += 64; }
        if (o.Group is { } g) { string part = g.Seconds < (o.Bike?.Seconds ?? 0) * 9 / 10 ? $" for {Hours(g.Seconds)}" : ""; Short(D.Plain, $"With a group{part}: {g.Saved * 100:0}% less wind. Riding rules {o.Physics}", x + 4, y - 2, w - 8, Tint.White); y += 30; }
        if (!drawn) { Row1(o, x, y, w, end - y); return; }
        var (zone, seconds) = Known("zoned" + o.Start.Ticks + o.Lines!.Watts.Length, () => Statistics.Settled(Statistics.Zoned(o.Lines, p!.Ftp).Zone, o.Lines.Every)); if (p!.Zones.Sum() > 0) seconds = p.Zones; if (seconds.Sum() > 0) end = ZoneBar(seconds, x, end, w) - 6;
        WattsLine(o, p!, zone, x, y, w, end - y);
    }

    /// <summary>Watts over the ride as legs feel them, coloured by zone, with a scale, the minutes, the pulse, and the hour's power across. The mouse reads a moment off it.</summary>
    void WattsLine(Outing o, Power p, int[] zone, int x, int y, int w, int h)
    {
        var l = o.Lines!; int n = l.Watts.Length; D.Sunk(x, y, w, h); if (h < 100 || zone.Length != n) return;
        var (watts, pulse) = Known("calm" + o.Start.Ticks + n, () => (Statistics.Calm(l.Watts, l.Every), Statistics.Calm(l.Heart, l.Every, true))); float most = Math.Max(watts.Max() * 1.05f, p.Known ? p.Ftp * 1.08f : 20); int step = new[] { 10, 20, 50, 100, 200, 500, 1000 }.First(s => s == 1000 || most / s <= (h < 200 ? 3 : 5)), full = (int)MathF.Ceiling(most / step) * step;
        int left = x + 16 + D.Plain.Wide($"{full}") * 2, wide = x + w - 14 - left, top = y + 48, high = h - 48 - 34, floor = top + high; for (int v = 0; v <= full; v += step) { int gy = floor - v * high / full; C.Fill(left, gy, wide, 1, 0x6E6250, v == 0 ? 255 : 130); D.Right(D.Plain, $"{v}", left - 8, gy - 15, Soft, true, 2); }
        int at = D.Over(left, y, wide, h) && !D.Walks ? Math.Clamp((D.X - left) * n / wide, 0, n - 1) : -1;
        for (int i = 0; i < wide; i++)
        {
            float f = Math.Clamp((i + 0.5f) * n / wide - 0.5f, 0, n - 1); int a = (int)f, b = Math.Min(a + 1, n - 1), k = (int)MathF.Round(f), up = (int)((watts[a] + (watts[b] - watts[a]) * (f - a)) / full * high); if (up < 1) continue;
            int ink = zone[k] > 0 ? s_zones[zone[k] - 1] : p.Ftp > 0 ? 0x5A5245 : s_zones[1]; C.Fill(left + i, floor - up, 1, up, ink, at < 0 || k == at ? 205 : 130); C.Fill(left + i, floor - up, 1, 2, ink);
        }
        if (p.Known && p.Ftp > 0) { int fy = floor - (int)(p.Ftp / full * high); for (int i = 0; i < wide; i += 12) C.Fill(left + i, fy, Math.Min(7, wide - i), 2, Tint.White, 210); }
        // the pulse has a scale of its own, under the hour's line so that the two are never one; its lowest and highest are told above, and a line that has no room for its name isn't drawn
        int lo = 0, hi = 0; string hour = $"Estimated hour power {p.Ftp:0} W", name = p.Estimated ? "Watts, worked out from speed" : "Watts"; bool own = p.Known && p.Ftp > 0; int r = x + w - 10 - (own ? D.Plain.Wide(hour) * 2 + 44 : 0); if (D.Plain.Wide(name) * 2 > r - x - 10) name = "Watts"; int hx = x + 24 + D.Plain.Wide(name) * 2, beat = r - hx - 34;
        if (beat >= D.Plain.Wide("Heart") * 2 && pulse.Any(v => v > 0)) { (lo, hi) = ((int)pulse.Where(v => v > 0).Min(), (int)MathF.Round(pulse.Max())); int was = -1, tall = high * 78 / 100; if (p.Known && p.Ftp / full is > 0.4f and var at1) tall = Math.Min(tall, (int)(at1 * high) - high / 10); for (int i = 0; i < wide; i++) { float v = pulse[Math.Min(n - 1, i * n / wide)]; if (v <= 0) { was = -1; continue; } int py = floor - high / 12 - (int)((v - lo) / Math.Max(10, hi - lo) * (tall - high / 12)), a = was < 0 ? py : Math.Min(was, py), b = was < 0 ? py : Math.Max(was, py); C.Fill(left + i, a + 2, 1, b - a + 2, 0, 150); C.Fill(left + i, a, 1, b - a + 2, Beat); was = py; } }
        int span = n * l.Every, gap = new[] { 1, 2, 5, 10, 15, 20, 30, 60, 120 }.First(g => g == 120 || (long)wide * g * 60 / span >= 100); for (int t = 0; t * 60 <= span; t += gap) { int tx = left + (int)((long)wide * t * 60 / span); C.Fill(tx, floor, 1, 5, 0x8F826C); string said = t == 0 ? "0" : $"{t} min"; int half = D.Plain.Wide(said); if (tx + half <= x + w - 4) D.Text(D.Plain, said, tx - half, floor + 5, Soft, true, 2); }
        if (at >= 0) { Short(D.Plain, $"At {Clock(at * l.Every)}   {watts[at]:0} W" + (l.Cadence[at] > 0 ? $"   {l.Cadence[at]} rpm" : "") + (pulse[at] > 0 ? $"   {pulse[at]:0} bpm" : ""), x + 10, y + 4, w - 20, Tint.Yellow); return; }
        // what the lines are stands above the picture, never on it
        if (own) { D.Right(D.Plain, hour, x + w - 10, y + 4, Tint.White, true, 2); for (int i = 0; i < 3; i++) C.Fill(r + 6 + i * 11, y + 18, 7, 2, Tint.White, 210); }
        D.Text(D.Plain, name, x + 10, y + 4, Tint.Orange, true, 2); if (hi <= 0) return; string heart = $"Heart {lo} to {hi}"; if (D.Plain.Wide(heart) * 2 > beat) heart = "Heart"; C.Fill(hx, y + 19, 20, 2, 0, 150); C.Fill(hx, y + 17, 20, 2, Beat); D.Text(D.Plain, heart, hx + 26, y + 4, Beat, true, 2);
    }
    const int Beat = 0xFFB4B4;

    /// <summary>How long in which zone: the bar, and under it every colour with its name. The same seconds that coloured the line.</summary>
    /// <returns>Where it begins.</returns>
    int ZoneBar(int[] seconds, int x, int end, int w)
    {
        int sum = seconds.Sum(); var there = Enumerable.Range(0, 7).Where(z => seconds[z] > 0).ToArray(); string Time(int z) => seconds[z] < 60 ? $"{seconds[z]} s" : $"{seconds[z] / 60.0:0} min"; int[] Rows(Func<int, string> say) { int r = 0, a = 0; return [.. there.Select(z => { int need = D.Plain.Wide(say(z)) * 2 + 20; if (a > 0 && a + need > w - 8) (r, a) = (r + 1, 0); a += need + 18; return r; })]; }
        Func<int, string> say = z => $"{Zones.Names[z + 1]} {Time(z)}"; var rows = Rows(say); if (rows[^1] > 1) { say = z => Zones.Names[z + 1]; rows = Rows(say); } int y = end - 20 - (rows[^1] + 1) * 28, at = x + 1, tx = x + 6; long done = 0; C.Fill(x, y, w, 18, 0); string? told = null;
        for (int i = 0; i < there.Length; i++)
        {
            int z = there[i]; done += seconds[z]; int to = x + 1 + (int)((w - 2) * done / sum); if (to > at) { C.Fill(at, y + 1, to - at, 16, s_zones[z], 225); C.Fill(at, y + 1, to - at, 2, Tint.White, 60); if (to < x + w - 1) C.Fill(to - 1, y + 1, 1, 16, 0); if (D.Over(at, y, to - at, 18)) told = $"{Zones.Names[z + 1]}: {Clock(seconds[z])}, {100.0 * seconds[z] / sum:0}% of the pedalling"; } at = to;
            if (i > 0 && rows[i] != rows[i - 1]) tx = x + 6; int ty = y + 20 + rows[i] * 28; C.Fill(tx, ty + 8, 14, 14, 0); C.Fill(tx + 1, ty + 9, 12, 12, s_zones[z]); D.Text(D.Plain, say(z), tx + 20, ty, Tint.White, true, 2); tx += D.Plain.Wide(say(z)) * 2 + 38;
        }
        if (told != null && !D.Walks) D.Tip(told); return y;
    }

    /// <summary>For an outing without a line of watts: how far the ones before it went, and this one lit among them.</summary>
    void Row1(Outing o, int x, int y, int w, int h)
    {
        if (h < 70) return; D.Sunk(x, y, w, h); string kind = o.Chief switch { Way.Bike => "ride", Way.Foot => "run", _ => "outing by keyboard" }, many = o.Chief == Way.Keys ? "outings by keyboard" : kind + "s"; var all = Known("row" + o.Start.Ticks, () => Every.Where(b => b.Start < o.Start && b.Chief == o.Chief).TakeLast(9).Append(o).ToArray());
        if (all.Length < 3 || h < 150) { Words(all.Length == 1 ? $"Your first {kind}. The next ones will stand beside it here." : $"{Km(all.Sum(a => a.Main.Metres))} in your last {all.Length} {many}.", x + 30, y + h / 2 - 28, w - 60, Soft); return; }
        D.Text(D.Plain, $"Your last {all.Length} {many}, in km", x + 12, y + 5, Tint.Orange, true, 2); int slot = (w - 24) / all.Length, floor = y + h - 38, high = h - 38 - 68; double most = Math.Max(1, all.Max(a => a.Main.Metres)); C.Fill(x + 12, floor, w - 24, 1, 0x8F826C);
        for (int i = 0; i < all.Length; i++)
        {
            bool me = i == all.Length - 1; int bw = Math.Min(56, slot - 12), bx = x + 12 + i * slot + (slot - bw) / 2, up = Math.Max(3, (int)(all[i].Main.Metres / most * high)); C.Fill(bx, floor - up, bw, up, 0x0E0E0C); C.Fill(bx + 1, floor - up + 1, bw - 2, up - 1, me ? Tint.Orange : 0x7D705C); C.Fill(bx + 1, floor - up + 1, bw - 2, 2, Tint.White, 70);
            D.Middle(me ? D.Bold : D.Plain, $"{all[i].Main.Metres / 1000:0.0}", bx - 20, floor - up - 29, bw + 40, me ? Tint.White : Soft, true, 2);
        }
        D.Text(D.Plain, When(all[0].Day, "d MMM"), x + 14, floor + 5, Soft, true, 2); D.Right(D.Plain, "this one", x + w - 14, floor + 5, Tint.White, true, 2);
    }

    // ---- what it brought

    /// <summary>The adventure's side: what was learnt, then quests, fights, finds and routes, then what is near.</summary>
    void Story(Outing o, int x, int y, int w, int h, bool low, After after)
    {
        var e = o.Earned; int end = y + h, big = low ? 62 : 84, line = low ? 32 : 36; const int row = 46; var skills = e.Points.OrderByDescending(k => e.Levels.ContainsKey(k.Key)).ThenByDescending(k => k.Value).ToArray(); var brought = Known("brought" + o.Start.Ticks, () => Lines1(e, false)); if (brought.Length > 5) brought = Known("few" + o.Start.Ticks, () => Lines1(e, true));
        // how far a level is today is no part of a day long ago
        bool past = after == After.Nothing, goal = after == After.Goal && o.Chief != Way.Keys && Week(o.Chief).Goal > 0; var near = after == After.Nothing ? [] : Nexts(4).Where(n => !goal || n.What != "This week's goal").ToArray();
        if (!e.Nothing)
        {
            int up = e.Levels.Values.Sum(l => l[1] - l[0]), half = up > 0 ? w * 38 / 100 : 0; if (skills.Length > 0) { Plate(x, y, w - (half > 0 ? half + 6 : 0), big, "Earned", $"{skills.Sum(k => k.Value):N0} XP"); if (half > 0) Plate(x + w - half, y, half, big, up == 1 ? "Level up" : "Levels up", $"+{up}", null, Tint.Green); y += big + 6; }
        }
        // one or two skills are shown large and say themselves how much is left, so that isn't said again below
        if (skills.Length is 1 or 2 && !low) near = [.. near.Where(n => !e.Points.Keys.Any(k => n.What.StartsWith(k + " ")))];
        // the list has the room it needs, and what is near takes the rest
        int need = skills.Length * row + brought.Length * line + 12, foot = goal ? 64 : 0, rows = near.Length == 0 ? 0 : Math.Clamp((end - y - foot - 34 - (e.Nothing ? 120 : need)) / 50, 1, Math.Min(3, near.Length)); if (low && goal) rows = 0; int lower = foot + (rows > 0 ? 32 + rows * 50 : 0), high = end - y - lower - (foot + rows > 0 ? 6 : 0);
        D.Sunk(x, y, w, high); if (e.Nothing) Words("This one is all for the legs so far. Mine, fish or fight on the way, and it stands here.", x + 16, y + high / 2 - 44, w - 32, Soft);
        else
        {
            // the skills that raised a level always, then the rest of what happened; skills without a place of their own share one line
            int room = high - 12, least = Math.Min(skills.Length, low ? 2 : 3), says = Math.Min(brought.Length, Math.Max(0, (room - least * row) / line)), learnt = Math.Min(skills.Length, (room - says * line) / row); bool rest = learnt < skills.Length; if (rest) { if (says * line + (learnt + 1) * line > room - learnt * (row - line)) { if (says > 0) says--; else learnt--; } }
            int lines = says + (rest ? 1 : 0), each = learnt == 0 ? row : Math.Clamp((room - lines * line) / learnt, row, learnt <= 2 ? 132 : 60), free1 = room - lines * line - learnt * each, ly = y + 6 + (learnt <= 2 ? Math.Max(0, free1 / 2) : 0); bool card = each >= 84;
            // a single skill with the panel to itself stands in its middle
            if (learnt == 1 && lines == 0 && room >= 240) { var (name, points) = skills[0]; int at = Enum.TryParse(name, out Skill s) ? Levels.Of(H.Points[(int)s]) : 1; double from = Levels.Total(at), to = Levels.Total(Math.Min(Levels.Most, at + 1)), have = H.Points[(int)s]; int my = y + (high - 226) / 2; Giant(Art["skill_" + Low(name)], x + w / 2, my + 66, 5); D.Middle(D.Bold, e.Levels.TryGetValue(name, out var l) ? $"{name} level {l[1]}!" : name, x, my + 140, w, l != null ? Tint.Green : Tint.Orange, true, 2); if (past) D.Middle(D.Plain, $"{points:N0} XP earned", x, my + 172, w, Tint.White, true, 2); else { D.Bar(x + 40, my + 176, w - 80, 14, at >= Levels.Most ? 1 : (float)((have - from) / Math.Max(1, to - from)), 0x22A52A, 0x23201B); D.Middle(D.Plain, at >= Levels.Most ? "The highest level there is" : $"{Math.Ceiling(to - have):N0} XP to level {at + 1}", x, my + 196, w, Tint.White, true, 2); } learnt = 0; }
            for (int i = 0; i < learnt; i++, ly += each)
            {
                var (name, points) = skills[i]; string xp = $"{points:N0} XP"; double have = Enum.TryParse(name, out Skill s) && (int)s < H.Points.Length ? H.Points[(int)s] : 0; int at = Levels.Of(have); double from = Levels.Total(at), to = Levels.Total(Math.Min(Levels.Most, at + 1)); float part = at >= Levels.Most ? 1 : (float)((have - from) / Math.Max(1, to - from));
                int tx = x + (card ? 92 : 52), ty = card ? ly + (each - (past ? 32 : 84)) / 2 : past ? ly + 8 : ly - 2; if (card) Giant(Art["skill_" + Low(name)], x + 46, ty + (past ? 14 : 40), 3); else C.Mid(Art["skill_" + Low(name)], x + 6, ly, 38, 40); D.Text(D.Plain, name, tx, ty, Tint.Orange, true, 2); D.Right(D.Plain, xp, x + w - 12, ty, Tint.White, true, 2);
                if (e.Levels.TryGetValue(name, out var l)) { int lx = tx + 8 + D.Plain.Wide(name) * 2, free = x + w - 20 - D.Plain.Wide(xp) * 2 - lx; string now = $"level {l[1]}!"; if (D.Bold.Wide(now) * 2 > free) now = $"{l[1]}!"; if (D.Bold.Wide(now) * 2 <= free) D.Text(D.Bold, now, lx, ty, Tint.Green, true, 2); }
                if (past) continue; D.Bar(tx, ty + 32, x + w - 12 - tx, card ? 14 : 9, part, 0x22A52A, 0x23201B); if (card) Short(D.Plain, at >= Levels.Most ? "The highest level there is" : $"{Math.Ceiling(to - have):N0} XP to level {at + 1}", tx, ty + 50, x + w - 12 - tx, Tint.White);
            }
            if (learnt > 0 && lines > 0 && !card) { D.Thin(x + 8, ly - 2, w - 16); ly += 1; }
            void Say(Sprite? icon, string what, string value, bool won) { C.Mid(icon, x + 6, ly, 38, line); Short(D.Plain, what, x + 52, ly + line / 2 - 14, w - 72 - D.Plain.Wide(value) * 2, won ? Tint.Green : Tint.Orange); D.Right(D.Plain, value, x + w - 12, ly + line / 2 - 14, won ? Tint.Green : Tint.White, true, 2); ly += line; }
            if (rest) Say(Art["skill_total"], skills.Length - learnt == 1 ? skills[^1].Key : $"{skills.Length - learnt} more skills", $"{skills.Skip(learnt).Sum(k => k.Value):N0} XP", false); for (int i = 0; i < says; i++) Say(brought[i].Icon, brought[i].What, brought[i].Value, brought[i].Won);
        }
        y = end - lower; if (goal) { Goal(o, x, y, w, 58); y += 64; } if (rows == 0) return;
        D.Text(D.Bold, "Next", x + 4, y, Tint.Yellow, true, 2); y += 32; for (int i = 0; i < rows; i++) Nearly(near[i], x, y + i * 50, w);
    }

    /// <summary>What it brought besides experience, the greatest first, each with its picture. <paramref name="few"/>: finds in one line instead of one each.</summary>
    (Sprite? Icon, string What, string Value, bool Won)[] Lines1(Earned e, bool few)
    {
        List<(Sprite? Icon, string What, string Value, bool Won)> all = []; Sprite? Look(string name) => Items.All.FirstOrDefault(i => i.Value.Name == name).Key is { } id ? Art[id] : Art[name.StartsWith("Seal") ? "star_gold" : "map_flag"];
        foreach (string q in e.Quests) all.Add((Art["tab_quests"], q, "done", true));
        foreach (var r in e.Routes.OrderByDescending(r => r.Best)) all.Add((Art[r.Place switch { 1 => "medal_gold", 2 => "medal_silver", 3 => "medal_bronze", _ => "sub_routes" }], r.Name, Clock(r.Seconds) + (r.Best ? ", best" : ""), r.Best));
        var finds = e.Finds.GroupBy(f => f).ToArray(); if (few && finds.Length > 1) all.Add((Look(finds[0].Key), string.Join(", ", finds.Select(f => f.Key)), $"{e.Finds.Count} found", false)); else foreach (var f in finds) all.Add((Look(f.Key), f.Key, f.Count() > 1 ? $"{f.Count()} found" : "found", false));
        string[] foes = [.. e.Beaten.OrderByDescending(b => b.Value).Select(b => FoeName(b.Key))]; if (foes.Length > 0) all.Add((Art["skull"], foes.Length > 2 ? $"{foes[0]} and more" : string.Join(", ", foes), $"{e.Beaten.Values.Sum()} won", false));
        if (e.Coins > 0) all.Add((D.Coins((int)Math.Min(int.MaxValue, e.Coins)), "Coins", $"{e.Coins:N0}", false)); if (e.Made > 0) all.Add((Art["tab_inventory"], "Made and gathered", $"{e.Made:N0}", false)); return [.. all];
    }

    /// <summary>The week's goal at the end of a ride: what there was before it, and the bright piece that this ride adds, growing while one looks.</summary>
    void Goal(Outing o, int x, int y, int w, int h)
    {
        if (_clock - _goalSeen > 1) _goalFrom = _clock; _goalSeen = _clock; var (done, goal) = Week(o.Chief); int mine = Math.Min(done, o.Main.Seconds); float t = (float)Math.Clamp((_clock - _goalFrom - 0.3) / 1.2, 0, 1); t = t * t * (3 - 2 * t); D.Sunk(x, y, w, h);
        string right = done >= goal ? "Goal reached!" : $"{Hours(done)} of {Hours(goal)}", more = $"+{Hours(mine)}"; D.Text(D.Plain, "This week", x + 12, y + 3, Tint.Orange, true, 2); D.Right(D.Plain, right, x + w - 12, y + 3, done >= goal ? Tint.Green : Tint.White, true, 2); int mx = x + 24 + D.Plain.Wide("This week") * 2; if (mx + D.Plain.Wide(more) * 2 < x + w - 24 - D.Plain.Wide(right) * 2) D.Text(D.Plain, more, mx, y + 3, Tint.Green, true, 2);
        int bx = x + 12, bw = w - 24, before = (int)(Math.Min(1f, (done - mine) / (float)goal) * (bw - 2)), all = (int)(Math.Min(1f, done / (float)goal) * (bw - 2)); D.Bar(bx, y + h - 22, bw, 14, before / (float)(bw - 2), 0x1C7A22, 0x23201B); int grown = (int)((all - before) * t); C.Fill(bx + 1 + before, y + h - 21, grown, 12, 0x4CE04C); C.Fill(bx + 1 + before, y + h - 21, grown, 2, Tint.White, 90);
    }
}
