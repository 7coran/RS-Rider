using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>The bests, waiting to be beaten.</summary>
sealed partial class OldScreen
{
    void RecordsPage(int x, int y, int wide, int high)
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
        var routes = Known("routes", () => { var r = P.Routes; return r.All.Where(a => r.Finishes(a.Id) > 0).SelectMany(a => { var t = r.Lay(a); return new[] { Gait.Wheels, Gait.Jog, Gait.Walk }.Select(gait => (Route: a, Foot: gait != Gait.Wheels, Rows: r.Book.Table(t, gait), Name: a.Name + (gait == Gait.Walk ? ", walking" : ""))); }).Where(a => a.Rows.Count > 0 || !a.Foot).OrderBy(a => a.Foot).ThenBy(a => a.Route.Km).ToArray(); });
        if (routes.Length == 0) { Words("Finish a route, and it stands here with how often and how fast.", x + 60, y + 130, StatW - 120, Soft); return; }
        Head("Route", "Times", "Best", "Day"); int from = D.Scroll("records", ref _listAt, x + 2, ly, StatW - 4, y + h - ly - 2, routes.Length * 34 + 4), top = ly; C.Clip(x + 2, top, StatW - 20, y + h - top - 2);
        for (int i = 0; i < routes.Length; i++)
        {
            var (route, foot, rows, name) = routes[i]; int ry = top + 4 + i * 34 - from, medal = P.Routes.Medal(route.Id); if (ry < top - 34 || ry > y + h) continue; if (medal > 0 && !foot) C.Mid(Art["medal_" + Low(s_medals[medal])], x + 6, ry - 2, 28, 30); if (foot) C.Mid(Art["icon_foot"], x + 6, ry - 2, 28, 30);
            Short(D.Plain, name, x + 38, ry, 226, Tint.Orange); if (!foot) D.Right(D.Plain, $"{P.Routes.Finishes(route.Id)}", x + 330, ry, Tint.White, true, 2); D.Right(rows.Count > 0 ? D.Bold : D.Plain, rows.Count > 0 ? Clock(rows[0].Seconds) : "with stops", x + 490, ry, rows.Count > 0 ? Tint.Green : Tint.Grey, true, 2); if (rows.Count > 0) D.Right(D.Plain, When(rows[0].Day, rows[0].Day.Year == DateTime.Today.Year ? "d MMM" : "MMM yyyy"), x + StatW - 26, ry, Tint.Grey, true, 2);
        }
        C.Whole();
    }
}
