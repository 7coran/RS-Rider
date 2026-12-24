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
        if (P.Routes is not { Race: { } race, Track: { } t, Now: RouteRide.Stage.On } routes || G.Fight != null) return; List<(int X, int Y, int W)> taken = [];
        foreach (var r in race.Field.Where(r => r.Done == null && r.Metres > routes.Metres - 2 && r.Metres < routes.Metres + 45).OrderBy(r => r.Metres))
        {
            if (!On(t.At(r.Metres, r.Across).At + Vector3.UnitY * 1.95f, out int x, out int y, out _)) continue; int w = D.Small.Wide(r.Who.Name); if (Chooses(x, y - 6, w / 2 + 2) || taken.Any(o => Math.Abs(o.X - x) < (o.W + w) / 2 + 4 && Math.Abs(o.Y - y) < 12)) continue;
            taken.Add((x, y, w)); D.Middle(D.Small, r.Who.Name, x - 80, y - 10, 160, Tint.Yellow); if (taken.Count == 5) return;
        }
    }

    /// <summary>The paper after a race: everybody, in the order they came in.</summary>
    void RaceDone(Result l)
    {
        int n = l.Table.Count, rows = (n + 1) / 2, w = 460, h = 148 + rows * 14, x = WX + 14, y = Math.Max(4, Math.Min(WY + 20, Tall - h - 30)); Paper(x, y, w, h, () => P.Routes.LastUntil = 0);
        D.Middle(D.Large, l.Place == 1 ? "You won!" : $"{Race.Ordinal(l.Place)} of {n}", x, y + 10, w, Tint.Name, false); D.Middle(D.Bold, l.Track.Route.Name + (l.Clean ? $", {RouteRide.Time(l.Seconds)}" : ""), x, y + 36, w, 0x000080, false); if (l.Medal > 0) C.Mid(Art["medal_" + Low(s_medals[l.Medal])], x + 24, y + 14, 30, 30);
        // by keyboard the others race slower, on a clock of their own: here everybody has the time that the rider saw
        double mine = l.Table.Find(t => t.You).Seconds, real = l.Clean && mine > 0 ? l.Seconds / mine : 1, first = l.Table[0].Seconds; int top = y + 58;
        for (int i = 0; i < n; i++)
        {
            var (name, s, you) = l.Table[i]; int cx = x + 26 + i / rows * 210, ly = top + i % rows * 14; if (you) C.Fill(cx - 4, ly - 1, 202, 14, 0xE8C860, 130);
            D.Text(you ? D.Bold : D.Plain, $"{i + 1}  {(you ? "You" : name)}", cx, ly, you ? 0x7A1010 : 0, false); D.Right(D.Plain, i == 0 ? RouteRide.Time((float)(s * real)) : "+" + Gap((float)((s - first) * real)), cx + 194, ly, 0x5A3A10, false);
        }
        int ty = top + rows * 14 + 8; void Say(string s) { if (s == "") return; D.Middle(D.Plain, s, x, ty, w, 0, false); ty += 15; }
        Say($"{l.Coins:N0} coins and {l.Lesson:N0} Agility XP{(l.First ? ", more for the first win" : "")}{(l.Today ? ", race of the day" : "")}"); Say(l.Won > 0 ? $"{l.Won:0.0} s faster than your best here" : l.Row > 0 ? $"Number {l.Row} of your own times here" : ""); Say(l.Place == 1 ? "They'll train for next time" : RoutePrizes.Next(H) is { } p ? $"{RoutePrizes.Medals(H)} of {p.Medals} medals to the {Name(p.Item)}" : "");
        D.Place(x, y + 34, w, h - 34, new Option("Close", "", () => P.Routes.LastUntil = 0));
    }

    int _times;
    /// <summary>The rider's best over everything they ever finished, on wheels or on foot, whichever they are on.</summary>
    void Times(int x, int y)
    {
        var r = P.Routes; bool foot = P.Now.OnFoot; D.Window(x, y, PaneW, PaneH, P.Now.Walks ? "Your best times walking" : foot ? "Your best times on foot" : "Your best times", Shut); int top = y + 54, h = PaneH - 94;
        D.Text(D.Small, "Route", x + 18, y + 40, Tint.Orange); D.Right(D.Small, "Km", x + 214, y + 40, Tint.Orange); D.Right(D.Small, "Best", x + 270, y + 40, Tint.Orange); D.Right(D.Small, "2nd", x + 322, y + 40, Tint.Orange); D.Right(D.Small, "3rd", x + 374, y + 40, Tint.Orange); D.Right(D.Small, "Day", x + 446, y + 40, Tint.Orange);
        D.Sunk(x + 9, top, PaneW - 18, h); var all = r.All.Where(a => r.Finishes(a.Id) > 0).Select(a => (Route: a, Track: r.Lay(a))).Select(a => (a.Route, a.Track, Rows: r.Book.Table(a.Track, P.Now.Gait()))).OrderBy(a => a.Route.Riders > 0).ThenBy(a => a.Track.Length).ToArray(); if (all.Length == 0) { D.Middle(D.Plain, "Finish a route without stopping, and its time stands here.", x, top + 60, PaneW, Tint.White); D.Button(x + 144, y + PaneH - 34, 200, 26, "Choose a route", false, "Open", "Routes", P.Menu.Open); return; }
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

    // ---- the trip

    static readonly string[] s_adds = ["Ready", "Work", "Fights", "Quests", "People", "Routes"]; int _adds, _stopsAt, _addsAt;
    Option AddTo(Spot s) => new("Add to trip", Called(s), () => P.Tour.Add(s.Id), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object);
    /// <summary>The trip on the left, and on the right everything that can be a stop of it. Two clicks and it goes: a ready one, or a stop and Go.</summary>
    void Plan1(int x, int y)
    {
        var t = P.Tour; const int left = 236, line = 32; D.Window(x, y, PaneW, PaneH, t.Stops.Count == 0 ? "Plan a trip" : $"Your trip <ffffff>({t.Stops.Count} {(t.Stops.Count == 1 ? "stop" : "stops")}, {t.Metres() / 1000:0.0} km)</>", Shut);
        int top = y + 38, h = PaneH - 114; D.Sunk(x + 9, top, left, h); int from = D.Scroll("stops", ref _stopsAt, x + 11, top + 2, left - 4, h - 4, t.Stops.Count * line + 4); C.Clip(x + 11, top + 2, left - 22, h - 4);
        if (t.Stops.Count == 0) D.Wrapped(D.Plain, "Choose something on the right. You ride there, do it, and go on to the next, without a turn of your own. " + (P.Guided ? "" : $"Experience, coins and rare finds are {Play.Less} less meanwhile. ") + " Take a ready trip, or put your own together: a click adds a stop.", x + 20, top + 16, left - 42, Tint.White, true, true);
        for (int i = 0; i < t.Stops.Count; i++)
        {
            int ly = top + 3 + i * line - from, n = i; if (ly < top - line || ly > top + h) continue; var s = t.Stops[i]; bool now = t.On && t.At == i; int a = top + 2, b = top + h - 2; if (now) C.Fill(x + 11, ly, left - 22, line - 2, 0x5A4A20, 170);
            bool on = D.Row(x + 11, ly, left - 62, line - 2, a, b, new Option("Longer", t.Names(s), () => t.Longer(n, 1)), new Option("Shorter", t.Names(s), () => t.Longer(n, -1)), new Option("Begin here", t.Names(s), () => { t.Go(n); Shut(); }), new Option("Remove", t.Names(s), () => t.Take(n)));
            D.Text(D.Bold, $"{i + 1}", x + 16, ly + 8, now ? Tint.Green : Tint.Orange); D.Text(D.Plain, Cap(t.Names(s)), x + 34, ly + 3, on ? Tint.White : Tint.Yellow); D.Text(D.Small, now ? s.Until == Enough.Minutes ? $"{t.Time / 60:0} of {s.Many} minutes" : s.Until == Enough.Pieces ? $"{t.Did} of {s.Many}" : Cap(t.Long(s)) : Cap(t.Long(s)), x + 34, ly + 17, Tint.White);
            bool up = i > 0 && D.Row(x + left - 50, ly + 6, 16, 18, a, b, new Option("Move up", t.Names(s), () => t.Up(n))); if (i > 0) D.Middle(D.Bold, "^", x + left - 50, ly + 11, 16, up ? Tint.White : Tint.Orange); bool off = D.Row(x + left - 32, ly + 6, 16, 18, a, b, new Option("Remove", t.Names(s), () => t.Take(n))); D.Middle(D.Bold, "x", x + left - 32, ly + 8, 16, off ? Tint.White : 0xFF6040);
        }
        C.Whole(); int by = y + PaneH - 70; D.Button(x + 9, by, 116, 24, t.Round ? "Round and round" : "Once through", t.Round, "Change", "", () => { t.Round = !t.Round; t.Write(); }); D.Button(x + 129, by, 116, 24, "Clear", false, "Clear", "the trip", t.Clear, null, t.Stops.Count > 0);
        D.Button(x + 9, by + 28, 236, 30, t.Held ? "Go on" : t.On ? "Stop the trip" : "Go!", t.Goes, t.Held ? "Go on" : t.On ? "Stop" : "Go", "", () => { if (t.Held) t.GoOn(); else if (t.On) { t.Stop(); return; } else t.Go(); Shut(); }, D.Bold, t.Stops.Count > 0);

        if (!P.JustRiding) D.Button(x + PaneW - 128, y + 6, 80, 20, "Just ride", false, "Switch", "to just riding", () => { Shut(); P.Sheet = false; P.JustRide(); }, D.Small);
        int rx = x + left + 15, rw = PaneW - left - 24, tw = rw / 3; for (int i = 0; i < s_adds.Length; i++) { int n = i; D.Button(rx + i % 3 * tw, top + i / 3 * 22, tw - 2, 20, s_adds[i], _adds == i, "View", s_adds[i], () => (_adds, _addsAt) = (n, 0), D.Small); }
        if (P.Sheet) D.Middle(D.Small, "Bars left and right choose, OK takes, Back leaves", x, y + PaneH - 9, PaneW, 0xB8B0A0);
        int at = top + 48, ah = PaneH - 96; List<(string Name, string About, int Colour, Option Does)> all = []; string away(Spot s) => $"{Vector3.Distance(s.At, P.Riding.At):0} m away"; Option Adds(string name, string id) => new("Add", name, () => t.Add(id));
        switch (_adds)
        {
            case 0: foreach (var (name, about, stops, round) in t.Ready()) all.Add((name, about, Tint.Yellow, new("Ride", name, () => { t.Make(stops, round); Shut(); }))); break;
            // of every kind the nearest place, and all banks
            case 1: foreach (var s in P.Roads.Spots.Where(s => s.Kind is not ("talk" or "foe" or "look" or "place")).GroupBy(s => (s.Kind, s.What)).Select(g => g.MinBy(s => Vector3.DistanceSquared(s.At, P.Riding.At))!).OrderBy(s => s.Kind != "bank").ThenBy(s => s.Kind != "job").ThenBy(Called)) all.Add((Called(s), away(s), Tint.Yellow, Adds(Called(s), s.Id))); break;
            case 2: foreach (var s in P.Roads.Spots.Where(s => s.Kind == "foe").GroupBy(s => s.What).Select(g => g.MinBy(s => Vector3.DistanceSquared(s.At, P.Riding.At))!).OrderBy(s => Foes.Of(s.What).Combat)) { var f = Foes.Of(s.What); all.Add((f.Name + Level(f.Combat), G.MayFight(f) ? away(s) : $"Wants to see {f.Needs} seals", G.MayFight(f) ? Tint.Yellow : Tint.Red, Adds(f.Name, s.Id))); } break;
            case 3: all.Add(("Quests, as they come", "Whatever is next, for as long as you like", Tint.Yellow, Adds("quests", "goals"))); foreach (var q in G.Journal.Running.Select(r => r.Item1)) all.Add((q.Name, "Begun. To its end", Tint.Yellow, Adds(q.Name, "quest:" + q.Id))); foreach (var q in G.Journal.Offers) all.Add((q.Name, "From " + q.Giver, 0xFF6A40, Adds(q.Name, "quest:" + q.Id))); break;
            case 4: foreach (var s in P.Roads.Spots.Where(s => s.Kind == "talk").OrderBy(s => !_gives.Contains(s.What)).ThenBy(s => s.What)) all.Add((Cap(s.What), _gives.Contains(s.What) ? "Has something for you" : away(s), _gives.Contains(s.What) ? Tint.Yellow : Tint.White, Adds(s.What, s.Id))); break;
            default: foreach (var r in P.Routes.All.Where(P.Routes.Open)) all.Add((r.Name, $"{P.Routes.Lay(r).Length / 1000:0.0} km{(r.Riders > 0 ? $", a race against {r.Riders}" : "")}", r.Riders > 0 ? 0x80D0FF : Tint.Yellow, Adds(r.Name, "route:" + r.Id))); break;
        }
        D.Sunk(rx, at, rw - 2, ah); int down = D.Scroll("adds", ref _addsAt, rx + 2, at + 2, rw - 6, ah - 4, all.Count * 28 + 4); C.Clip(rx + 2, at + 2, rw - 24, ah - 4);
        for (int i = 0; i < all.Count; i++) { int ly = at + 3 + i * 28 - down; if (ly < at - 28 || ly > at + ah) continue; bool on = D.Row(rx + 2, ly, rw - 24, 27, at + 2, at + ah - 2, all[i].Does); D.Text(D.Plain, all[i].Name, rx + 7, ly + 1, on ? Tint.White : all[i].Colour); D.Text(D.Small, D.Small.Break(all[i].About, rw - 34)[0], rx + 7, ly + 14, 0xB8B0A0); }
        C.Whole();
    }
}
