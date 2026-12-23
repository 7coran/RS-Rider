using System.Globalization;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Whether it all leads somewhere.</summary>
sealed partial class OldScreen
{
    void ProgressPage(int x, int y, int wide, int high)
    {
        bool bike = Known("bike", () => Every.Any(o => o.Bike != null)), foot = Known("foot", () => Every.Any(o => o.Foot != null)); if (!bike && !foot) { D.Sunk(x, y, StatW, StatH); Words("Ride or jog a few times, and this shows whether you are getting fitter.", x + 60, y + 150, StatW - 120, Soft); return; }
        var way = !bike || foot && _onFoot ? Way.Foot : Way.Bike; if (way == Way.Foot && _measure == 3) _measure = 0;
        string[] names = way == Way.Bike ? ["Distance", "Time", "Climb", "One hour"] : ["Distance", "Time", "Climb"]; int kx = x; Choice(kx, y, 92, "Weeks", _span == 0, () => _span = 0); Choice(kx + 96, y, 96, "Months", _span == 1, () => _span = 1); kx += 208;
        for (int i = 0; i < names.Length; i++) { int n = i; Choice(kx, y, i == 0 || i == 3 ? 112 : 80, names[i], _measure == i, () => _measure = n); kx += (i == 0 || i == 3 ? 112 : 80) + 4; }
        if (bike && foot) { D.Raised(x + StatW - 44, y, 44, 32, D.Over(x + StatW - 44, y, 44, 32)); C.Mid(Art[WayIcon(way)], x + StatW - 44, y, 44, 32); if (D.Place(x + StatW - 44, y, 44, 32, new Option("Show", way == Way.Bike ? "on foot" : "by bike", () => { _onFoot = !_onFoot; _known.Clear(); }))) D.Tip(way == Way.Bike ? "By bike. Click for on foot." : "On foot. Click for the bike."); }
        y += 40; bool months = _span == 1; var spans = Known("spans", () => Statistics.Spans(Every, way, DateTime.Today, months, 12)); double Of(Span s) => _measure switch { 0 => s.Sum.Metres / 1000, 1 => s.Sum.Seconds / 3600.0, 2 => s.Sum.Climbed, _ => s.Ftp }; string unit = _measure switch { 0 => "km", 1 => "hours", 2 => "metres up", _ => "watts for an hour" };
        const int tall = 206; D.Sunk(x, y, StatW, tall); double most = spans.Max(Of); int slot = (StatW - 12) / 12, bottom = y + tall - 28, room = tall - 28 - 58; var pick = spans[^1];
        for (int i = 0; i < 12; i++)
        {
            int bx = x + 6 + i * slot; double v = Of(spans[i]); bool on = D.Over(bx, y, slot, tall) && !D.Walks; if (on) { pick = spans[i]; C.Fill(bx, y + 30, slot, tall - 32, Tint.White, 16); } int up = most > 0 ? (int)Math.Ceiling(v / most * room) : 0;
            C.Fill(bx + 7, bottom - up, slot - 14, up, i == 11 ? 0xE08A20 : 0x9A6A2A); if (up > 1) C.Fill(bx + 7, bottom - up, slot - 14, 2, i == 11 ? 0xFFC060 : 0xC89048); if (v > 0) D.Middle(D.Plain, v < 9.95 && _measure < 2 ? $"{v:0.0}" : $"{v:0}", bx, bottom - up - 27, slot, i == 11 || on ? Tint.White : Soft, true, D.Plain.Wide($"{v:0}") * 2 < slot ? 2 : 1);
            if (months) D.Middle(D.Plain, When(spans[i].From, "MMM"), bx, bottom + 1, slot, i == 11 ? Tint.Yellow : Tint.Grey, true, 2); else if (i % 2 == 1) D.Middle(D.Plain, When(spans[i].From, "d MMM"), bx - 20, bottom + 1, slot + 40, i == 11 ? Tint.Yellow : Tint.Grey, true, 2);
        }
        C.Fill(x + 6, bottom, StatW - 12, 1, 0x7D705C); string span = months ? When(pick.From, "MMMM yyyy") : pick.From == spans[^1].From ? "This week" : $"Week of {When(pick.From, "d MMM")}";
        Short(D.Plain, _measure == 3 ? $"{span}: {(pick.Ftp > 0 ? $"{pick.Ftp:0} watts for one hour" : "one-hour power not known yet")}" : $"{span}: {(pick.Sum.Count == 0 ? "nothing" : $"{Many(pick.Sum.Count, way == Way.Bike ? "ride" : "run")}, {Km(pick.Sum.Metres)}, {Hours(pick.Sum.Seconds)}, {pick.Sum.Climbed:N0} m up")}", x + 10, y + 3, StatW - 20, Tint.Yellow);

        y += tall + 8; int left = y + StatH - 40 - tall - 8; void Fact(string name, string text, int ink) { if (y + 27 > left) return; D.Text(D.Plain, name, x + 4, y, Tint.Orange, true, 2); foreach (string l in D.Plain.Break(text, (StatW - 136) / 2)) { if (y + 27 > left) break; D.Text(D.Plain, l, x + 130, y, ink, true, 2); y += 27; } y += 3; }
        var (now, was) = Known("sofar", () => Statistics.SoFar(Every, way, DateTime.Today, months)); double by = now.Metres - was.Metres; string it = months ? "month" : "week";
        Fact("So far", now.Metres < 1 ? $"Nothing yet." + (was.Metres < 1 ? "" : $" Last {it} by today: {Km(was.Metres)}.") : was.Metres < 1 ? $"{Km(now.Metres)} this {it}." : $"{Km(now.Metres)}. Last {it} by today: {Km(was.Metres)}.", by >= 0 ? Tint.Green : Tint.White);
        if (way == Way.Foot) { Fact("Form", "Without watts nobody can say how fit running makes you.", Soft); return; }
        float? fit = Known("fit", () => Statistics.Fitter(Every, DateTime.Today)); Fact("Fitter?", fit is not { } f ? "Needs rides with watts over twelve weeks." : MathF.Abs(f) < 0.015f ? "About the same as six weeks before." : f > 0 ? $"Yes, {f * 100:0}% up on the six weeks before." : $"Not yet: {-f * 100:0}% below the six weeks before.", fit > 0.015f ? Tint.Green : Tint.White);
        var (form, so) = Known("form", () => Statistics.Words(P.Training.Records.FormOn(DateTime.Today), Every.Count(o => o.Power != null))); Fact("Form", $"{form}. {so}", Tint.White);
        int row = Known("row", () => P.Training.Records.WeeksInARow(DateTime.Today)); if (row > 0) Fact("In a row", $"{Many(row, "week")} with a ride.", Tint.White);
    }
}
