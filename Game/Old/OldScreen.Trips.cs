using System.Numerics;
using Rider.Rules;

namespace Rider.Game.Old;

/// <summary>Races and times: who is where, how it ended, and the table of the rider's own best.</summary>
sealed partial class OldScreen
{
    const int Mine1 = 0xFFFF00, Before1 = 0xFF8060, After1 = 0x60FF60;
    static string Gap(float s) { s = MathF.Abs(s); return s >= 60 ? RouteRide.Time(s) : s < 10 ? $"{s:0.0}" : $"{s:0}"; }

    /// <summary>The places, on the left under the numbers: the first, and those around the rider with the seconds between.</summary>
    void RaceBoard(int y)
    {
        var race = P.Routes.Race!; var all = race.Order(); int me = all.FindIndex(r => r.Who == null), near = Math.Clamp(me - 2, 1, Math.Max(1, all.Count - 5)); const int w = 168, line = 14;
        List<int> rows = [0, .. Enumerable.Range(near, Math.Min(5, all.Count - near))]; bool calm = race.Shelter > 0.25f; int h = 24 + rows.Count * line + (near > 1 ? 4 : 0) + 18; Box(4, y, w, h);
        D.Text(D.Bold, $"{Race.Ordinal(me + 1)} of {all.Count}", 11, y + 5, me < 3 ? Tint.Yellow : Tint.Orange); C.Clip(5, y, w - 2, h); int ly = y + 22;
        foreach (int i in rows)
        {
            if (i == near && near > 1) { C.Fill(11, ly, w - 14, 1, 0x5F5342); ly += 4; } var (who, ahead) = all[i];
            if (who == null) C.Fill(6, ly - 1, w - 4, line, 0x5A4A20, 150); else if (D.Place(6, ly - 1, w - 4, line, new Option("Examine", who.Who.Name, () => P.Put($"{who.Who.Name} {Racer.How(who.Who.Temper)}."), Tint.Person))) D.Tip(Cap(Racer.How(who.Who.Temper)));
            D.Text(D.Plain, $"{i + 1}", 11, ly, 0xB8B0A0); D.Text(who == null ? D.Bold : D.Plain, who?.Who.Name ?? "You", 28, ly, who == null ? Mine1 : who.Done != null ? 0xB8B0A0 : Tint.White); if (who != null) D.Right(D.Plain, (ahead > 0 ? "+" : "-") + Gap(ahead), w, ly, ahead > 0 ? Before1 : After1); ly += line;
        }
        D.Text(D.Small, calm ? "In the slipstream" : P.Now.OnFoot ? "" : "In the wind", 11, ly + 3, calm ? Tint.Green : 0xB8B0A0); C.Whole();
    }
    /// <summary>Names over those who ride close by.</summary>
    void RaceNames()
    {
        if (P.Routes is not { Race: { } race, Track: { } t, Now: RouteRide.Stage.On } routes || G.Fight != null) return; int n = 0;
        foreach (var r in race.Field.Where(r => r.Done == null && r.Metres > routes.Metres - 2 && r.Metres < routes.Metres + 45).OrderBy(r => r.Metres)) if (n++ < 5 && On(t.At(r.Metres, r.Across).At + Vector3.UnitY * 1.95f, out int x, out int y, out _)) D.Middle(D.Small, r.Who.Name, x - 80, y - 10, 160, Tint.Yellow);
    }

    /// <summary>The paper after a race: everybody, in the order they came in.</summary>
    void RaceDone(Result l)
    {
        int n = l.Table.Count, rows = (n + 1) / 2, w = 460, h = 148 + rows * 14, x = WX + 14, y = Math.Max(4, Math.Min(WY + 20, Tall - h - 30)); Paper(x, y, w, h, () => P.Routes.LastUntil = 0);
        D.Middle(D.Large, l.Place == 1 ? "You won!" : $"{Race.Ordinal(l.Place)} of {n}", x, y + 10, w, Tint.Name, false); D.Middle(D.Bold, l.Track.Route.Name + (l.Clean ? $", {RouteRide.Time(l.Seconds)}" : ""), x, y + 36, w, 0x000080, false); if (l.Medal > 0) C.Mid(Art["medal_" + Low(s_medals[l.Medal])], x + 24, y + 14, 30, 30);
        double first = l.Table[0].Seconds; int top = y + 58;
        for (int i = 0; i < n; i++)
        {
            var (name, s, you) = l.Table[i]; int cx = x + 26 + i / rows * 210, ly = top + i % rows * 14; if (you) C.Fill(cx - 4, ly - 1, 202, 14, 0xE8C860, 130);
            D.Text(you ? D.Bold : D.Plain, $"{i + 1}  {(you ? "You" : name)}", cx, ly, you ? 0x7A1010 : 0, false); D.Right(D.Plain, i == 0 ? RouteRide.Time(s) : "+" + Gap((float)(s - first)), cx + 194, ly, 0x5A3A10, false);
        }
        int ty = top + rows * 14 + 8; void Say(string s) { if (s == "") return; D.Middle(D.Plain, s, x, ty, w, 0, false); ty += 15; }
        Say($"{l.Coins:N0} coins and {l.Lesson:N0} Agility XP{(l.First ? ", more for the first win" : "")}{(l.Today ? ", race of the day" : "")}"); Say(l.Won > 0 ? $"{l.Won:0.0} s faster than your best here" : l.Row > 0 ? $"Number {l.Row} of your own times here" : ""); Say(l.Place == 1 ? "They'll train for next time" : RoutePrizes.Next(H) is { } p ? $"{RoutePrizes.Medals(H)} of {p.Medals} medals to the {Name(p.Item)}" : "");
        D.Place(x, y + 34, w, h - 34, new Option("Close", "", () => P.Routes.LastUntil = 0));
    }

    int _times;
    /// <summary>The rider's best over everything they ever finished, on wheels or on foot, whichever they are on.</summary>
    void Times(int x, int y)
    {
        var r = P.Routes; bool foot = P.Now.OnFoot; D.Window(x, y, PaneW, PaneH, foot ? "Your best times on foot" : "Your best times", Shut); int top = y + 54, h = PaneH - 94;
        D.Text(D.Small, "Route", x + 18, y + 40, Tint.Orange); D.Right(D.Small, "Km", x + 214, y + 40, Tint.Orange); D.Right(D.Small, "Best", x + 270, y + 40, Tint.Orange); D.Right(D.Small, "2nd", x + 322, y + 40, Tint.Orange); D.Right(D.Small, "3rd", x + 374, y + 40, Tint.Orange); D.Right(D.Small, "Day", x + 446, y + 40, Tint.Orange);
        D.Sunk(x + 9, top, PaneW - 18, h); var all = r.All.Where(a => r.Finishes(a.Id) > 0).Select(a => (Route: a, Track: r.Lay(a))).Select(a => (a.Route, a.Track, Rows: r.Book.Table(a.Track, foot))).OrderBy(a => a.Route.Riders > 0).ThenBy(a => a.Track.Length).ToArray(); if (all.Length == 0) { D.Middle(D.Plain, "Finish a route without stopping, and its time stands here.", x, top + 60, PaneW, Tint.White); D.Button(x + 144, y + PaneH - 34, 200, 26, "Choose a route", false, "Open", "Routes", P.Menu.Open); return; }
        const int line = 17; int from = D.Scroll("times", ref _times, x + 11, top + 2, PaneW - 22, h - 4, all.Length * line + 4); C.Clip(x + 11, top + 2, PaneW - 40, h - 4);
        for (int i = 0; i < all.Length; i++)
        {
            var (route, t, rows) = all[i]; int ly = top + 5 + i * line - from; if (ly < top - line || ly > top + h) continue; int medal = r.Medal(route.Id), won = r.Won(route.Id);
            bool on = D.Row(x + 11, ly - 1, PaneW - 42, line, top + 1, top + h - 1, new Option("Ride", route.Name, () => { if (r.Open(route) && r.Begin(route)) Shut(); }), new Option("View", route.Name, () => { Shut(); P.Menu.Find(route); })); if (medal > 0) C.Mid(Art["medal_" + Low(s_medals[medal])], x + 13, ly - 2, 14, 16);
            D.Text(D.Plain, route.Name + (won > 0 ? $"  won {won}" : ""), x + 30, ly, on ? Tint.White : route.Riders > 0 ? 0x80D0FF : Tint.Yellow); D.Right(D.Small, $"{t.Length / 1000:0.0}", x + 214, ly + 2, Tint.White);
            for (int k = 0; k < Math.Min(3, rows.Count); k++) D.Right(k == 0 ? D.Bold : D.Plain, RouteRide.Time(rows[k].Seconds), x + 270 + k * 52, ly, k == 0 ? Tint.Green : 0xB8B0A0); if (rows.Count > 0) D.Right(D.Small, rows[0].Day.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture), x + 446, ly + 2, 0xB8B0A0); else D.Right(D.Small, "no time yet", x + 446, ly + 2, 0xB8B0A0);
        }
        C.Whole(); D.Button(x + 144, y + PaneH - 34, 200, 26, "Choose a route", false, "Open", "Routes", () => { Shut(); P.Menu.Open(); });
    }
}
