using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Every outing before this one.</summary>
sealed partial class OldScreen
{
    void HistoryPage(int x, int y, int wide, int high)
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
}
