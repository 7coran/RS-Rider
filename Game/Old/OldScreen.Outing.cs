using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>One outing on one sheet: the one going on, one of long ago, and the summary at the end.</summary>
sealed partial class OldScreen
{
    void SummaryPage()
    {
        int x = (W - AllW) / 2, y = (Tall - AllH) / 2;
        if (P.Training.Now is not { } o) { Shut(); return; }
        Sheet2(x, y, o.Chief switch { Way.Bike => "Your ride", Way.Foot => "Your run", _ => "Your outing" }); int by = y + AllH - 62;
        int n = P.JustRiding ? 3 : 2, bw = (AllW - 28 - (n - 1) * 12) / n;
        Large(x + 14, by, bw, "Save and finish", () => Finished?.Invoke()); Large(x + 26 + bw, by, bw, o.Chief == Way.Bike ? "Ride on" : "Go on", Shut); if (n == 3) Large(x + 38 + 2 * bw, by, bw, "Adventure", () => { Shut(); P.Change(); });
        Sheet(o, Day(Outings.Here(o.Start)) + When(Outings.Here(o.Start), ", H:mm"), Than(o, false), x + 14, y + 54, AllW - 28, AllH - 124);
    }

    void NowPage(int x, int y, int wide, int high)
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
}
