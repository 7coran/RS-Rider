using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Everything together: the road and the mountain on the left, the adventure on the right.</summary>
sealed partial class OldScreen
{
    void LifetimePage(int x, int y, int wide, int high)
    {
        var all = Every; var (bike, foot, keys) = Known("life", () => (Total.Of(all, Way.Bike), Total.Of(all, Way.Foot), Total.Of(all, Way.Keys)));
        // a metre by keyboard is no metre ridden
        bool low = high < 500, fresh = bike.Metres + foot.Metres < 50; int gap = 8, w = (wide - gap) / 2, rx = x + w + gap;
        var days = fresh ? default : Known("life days", () => { var b = Statistics.Eddington(all, Way.Bike); var f = Statistics.Eddington(all, Way.Foot); return f.Days > b.Days ? f : b; });
        int strip = days.Days >= 3 ? low ? 34 : 42 : 0, road = (high - (strip > 0 ? strip + gap : 0) - gap) * 53 / 100, my = y + road + gap, mh = high - road - gap - (strip > 0 ? strip + gap : 0);
        Travelled(x, y, w, road, bike, foot, fresh); int side = fresh ? w * 47 / 100 : low ? 160 : 204; Everest(x, my, w - side - gap, mh, bike.Climbed + foot.Climbed); int sx = x + w - side, ph = low ? (mh - gap) / 2 : (mh - 2 * gap) / 3;
        if (fresh) Fills(sx, my, side, mh);
        else
        {
            int outings = Known("life outings", () => all.Count(o => o.Bike != null || o.Foot != null)); Plate(sx, my, side, ph, "Time", Hours(bike.Seconds + foot.Seconds)); if (!low) Plate(sx, my + ph + gap, side, ph, outings == 1 ? "Outing" : "Outings", $"{outings:N0}");
            int ly = my + (low ? 1 : 2) * (ph + gap); if (bike.Kilojoules >= 1) Plate(sx, ly, side, my + mh - ly, "Calories", $"{bike.Kilojoules:N0}"); else Plate(sx, ly, side, my + mh - ly, "Climbed", $"{bike.Climbed + foot.Climbed:N0} m");
        }
        if (strip > 0)
        {
            int ty = y + high - strip; string so = $"{days.Days} days with {days.Days} km or more", more = $"{Many(days.Missing, "more day")} for {days.Days + 1}"; D.Sunk(x, ty, w, strip); int at = x + 12, room = w - 24; if (!low) { C.Mid(Art["star_gold"], x + 8, ty, 26, strip); at += 28; room -= 28; }
            bool both = (D.Plain.Wide(so) + D.Plain.Wide(more)) * 2 + 16 <= room; Short(D.Plain, both ? so : Whole1(room, $"{days.Days} days of {days.Days} km, {more}", so), at, ty + (strip - 26) / 2, room, Tint.White); if (both) D.Right(D.Plain, more, x + w - 12, ty + (strip - 26) / 2, Soft, true, 2);
        }
        Adventure1(rx, y, wide - w - gap, high, low, keys);
    }

    /// <summary>The first of these that fits whole, or the last one cut.</summary>
    string Whole1(int w, params ReadOnlySpan<string> says) { foreach (string s in says) if (D.Plain.Wide(s) * 2 <= w) return s; return says[^1]; }

    /// <summary>All the distance by one's own legs, and the road to the next round number.</summary>
    void Travelled(int x, int y, int w, int h, Total bike, Total foot, bool fresh)
    {
        double metres = bike.Metres + foot.Metres; var (last, next, _) = Statistics.Milestone(metres); D.Sunk(x, y, w, h); int top, ground = y + h - 34;
        if (fresh) { top = Headline("Your road starts here", null, x + 14, y, w - 28) + 6; }
        else
        {
            string much = Km(metres); bool both = bike.Metres >= 50 && foot.Metres >= 50; int size = h < 240 ? 3 : 4; while (size > 2 && D.Large.Wide(much) * size > w - 28 - (both ? Math.Max(D.Plain.Wide(Km(bike.Metres)), D.Plain.Wide(Km(foot.Metres))) * 2 + 42 : 48)) size--;
            // the letters of this face stand nine dots under its top
            D.Text(D.Large, much, x + 14, y + 12 - 8 * size, Tint.Yellow, true, size); int tall = 18 * size, ex = x + w - 14; top = y + 12 + tall + (h < 240 ? 8 : 4);
            void Part(string icon, double m, int py) { D.Right(D.Plain, Km(m), ex, py, Tint.White, true, 2); C.Mid(Art[icon], ex - D.Plain.Wide(Km(m)) * 2 - 34, py, 28, 26); }
            if (both) { Part("icon_bike", bike.Metres, y + 10 + tall / 2 - 27); Part("icon_foot", foot.Metres, y + 10 + tall / 2 + 1); } else C.Mid(Art[bike.Metres >= 50 ? "icon_bike" : "icon_foot"], ex - 40, y + 10, 40, tall);
            if (h >= 240) { D.Text(D.Plain, "by your own legs", x + 16, top, Tint.White, true, 2); top += 32; }
        }
        Road(x + 4, top, w - 8, ground - top, (float)((metres - last) / Math.Max(1, next - last)), last > 0 ? $"{last / 1000:N0} km" : "Start", $"{next / 1000:N0} km", fresh ? "" : next - metres >= 20000 ? $"{Math.Ceiling((next - metres) / 1000):N0} km to go" : $"{Km(next - metres)} to go", !fresh && bike.Metres < 50 ? "icon_foot" : "icon_bike");
        double km = metres / 1000; var (past, to) = Statistics.Far(km); int room = w - 28; string more = $"{Math.Ceiling(to.Km - km):N0} km more"; static string Bare(string? place) => (place ?? "").Replace(" by air", "");
        Short(D.Plain, fresh ? Whole1(room, "By bike or on foot: the first 10 km are yours", "Ride or run your first 10 km") : to.Km > 0 && km > to.Km * 0.85 || past.Km == 0 ? Whole1(room, $"{more} and it's {to.Name}", $"{more} and it's {Bare(to.Name)}", $"{more}: {Bare(to.Name)}")
            : Whole1(room, $"Farther than {past.Name}, {past.Km:N0} km", $"Farther than {past.Name}", $"Farther than {Bare(past.Name)}"), x + 14, ground + 4, room, Tint.White);
    }

    /// <summary>A small country in large dots: hills, a road, a flag at each end and a bike on its way.</summary>
    void Road(int x, int y, int w, int h, float share, string from, string to, string left, string icon)
    {
        const int P = 3; int cols = w / P, rows = h / P; x += (w - cols * P) / 2; void Dots(int u, int v, int a, int b, int ink) { if (u < 0) { a += u; u = 0; } a = Math.Min(a, cols - u); if (v < 0) { b += v; v = 0; } b = Math.Min(b, rows - v); if (a > 0 && b > 0) C.Fill(x + u * P, y + v * P, a * P, b * P, ink); }
        int road = rows - 9, sky = road - 2; for (int v = 0; v < rows; v++) { int s = v * 5 / Math.Max(1, sky); Dots(0, v, cols, 1, v < sky ? s switch { 0 => 0x3F6E9E, 1 => 0x4F80AE, 2 => 0x6394BC, 3 => 0x7DA9C6, _ => 0x9CBFCC } : 0x4C7A2C); }
        for (int u = 0; u < cols; u++)
        {
            int far = (int)(rows * 0.30f + rows * 0.09f * (MathF.Sin(u * 0.071f + 1) + MathF.Sin(u * 0.163f))), near = (int)(rows * 0.17f + rows * 0.06f * (MathF.Sin(u * 0.047f + 4) + MathF.Sin(u * 0.118f + 2)));
            Dots(u, sky - far, 1, far, 0x5E8A78); Dots(u, sky - far, 1, 1, 0x77A28A); Dots(u, sky - near, 1, near, 0x55852F); Dots(u, sky - near, 1, 1, 0x71A03E);
            if ((u * 37 + 11) % 29 == 0 && u > 12 && u < cols - 12 && sky - near - 8 > 28 / P) { int t = sky - near - 5; Dots(u, t + 3, 1, 4, 0x4A3218); Dots(u - 1, t - 3, 3, 1, 0x3F7A2A); Dots(u - 2, t - 2, 5, 2, 0x35702A); Dots(u - 3, t, 7, 2, 0x2A5C1E); Dots(u - 2, t + 2, 5, 1, 0x234E18); Dots(u - 1, t - 2, 2, 1, 0x57963A); }
            if ((u * 53) % 17 == 0) Dots(u, road + 6 + u % 2, 1, 1, 0x76A544);
        }
        // the ridden part has a golden line, the rest is still to come
        int a = 12, b = cols - 13, at = a + (int)MathF.Round((b - a) * Math.Clamp(share, 0, 1)); Dots(0, road, cols, 6, 0x57534C); Dots(0, road, cols, 1, 0x3A3733); Dots(0, road + 5, cols, 1, 0x3A3733); for (int u = 1; u < cols; u += 6) Dots(u, road + 2, 4, 1, u < at ? 0xF0C030 : 0x9A958A);
        void Flag(int u, int ink, int dark, bool chequered) { int t = road - 13; Dots(u, t, 1, 16, 0x2B2119); Dots(u + 1, t, 9, 6, ink); if (chequered) for (int i = 0; i < 9; i++) for (int j = 0; j < 6; j++) { if ((i / 2 + j / 2) % 2 == 1) Dots(u + 1 + i, t + j, 1, 1, dark); } else Dots(u + 1, t + 5, 9, 1, dark); }
        Flag(2, 0xD8A020, 0x9A6A10, false); Flag(cols - 13, 0xF4F0E4, 0x1C1814, true);
        D.Text(D.Bold, from, x + 6, y + 3, Tint.White, true, 2); D.Right(D.Bold, to, x + cols * P - 6, y + 3, Tint.White, true, 2); if (left != "" && (D.Bold.Wide(from) + D.Bold.Wide(to) + D.Bold.Wide(left)) * 2 + 40 < w) D.Middle(D.Bold, left, x, y + 3, cols * P, Tint.Yellow, true, 2);
        if (Art[icon] is { } bike) Giant(bike, x + Math.Clamp(at, 9, cols - 10) * P, y + (road + 4) * P - bike.H, 2);
    }

    /// <summary>What was climbed, on Mount Everest: a path up its ridge to where the rider is.</summary>
    void Everest(int x, int y, int w, int h, double climbed)
    {
        const int P = 3; D.Sunk(x, y, w, h); var (times, share) = Statistics.Everests(climbed); int px = x + 4, py = y + 4, cols = (w - 8) / P, rows = (h - 38) / P; px += (w - 8 - cols * P) / 2; int peak = cols * 66 / 100, top = Math.Max(9, rows * 22 / 100), tall = rows - top;
        void Dot(int u, int v, int ink) { if (u >= 0 && v >= 0 && u < cols && v < rows) C.Fill(px + u * P, py + v * P, P, P, ink); }
        static int Rough(int u, int v) { uint k = (uint)(u * 374761393 + v * 668265263); k = (k ^ k >> 13) * 1274126177; return (int)((k ^ k >> 16) & 255); }
        for (int v = 0; v < rows; v++) C.Fill(px, py + v * P, cols * P, P, (v * 6 / rows) switch { 0 => 0x1E3357, 1 => 0x274470, 2 => 0x345787, 3 => 0x466D9B, 4 => 0x5E86AC, _ => 0x7BA0BC });
        // never downwards on the way to the top, so that a height has one place
        int Ridge(int u) { float t = u < peak ? u / (float)peak : (cols - u) / (float)(cols - peak) * 0.8f + 0.2f, s = t * t * 0.45f + t * 0.55f; return (int)(tall * Math.Clamp(s + 0.022f * MathF.Sin(t * 21), 0, 1)); }
        int Back(int u) => (int)(tall * (0.34f + 0.10f * MathF.Sin(u * 0.11f + 2) + 0.05f * MathF.Sin(u * 0.31f)));
        for (int u = 0; u < cols; u++)
        {
            int m = Ridge(u), b = Back(u); for (int v = 0; v < b; v++) Dot(u, rows - 1 - v, v > b - 3 ? 0x9FB4C4 : 0x4A6480);
            for (int v = 0; v < m; v++)
            {
                // the edge between light and shadow runs down from the top in steps, the snow ends raggedly
                bool lit = u < peak + (tall - v) / 5 + (int)(3 * MathF.Sin(v * 0.35f)); float up = v / (float)tall; int r = Rough(u / 2, v / 2); bool snow = up > 0.60f + 0.10f * MathF.Sin(u * 0.7f) + (lit ? 0 : 0.05f) || up > 0.38f && r > 236;
                Dot(u, rows - 1 - v, snow ? lit ? r > 200 ? 0xDCE6EE : 0xF6FAFC : r > 200 ? 0x8FA5BC : 0xA6BACC : up < 0.10f + 0.03f * MathF.Sin(u * 0.4f) ? lit ? 0x55752F : 0x3D5722 : lit ? r > 190 ? 0x8A7C6A : 0x766A5A : r > 190 ? 0x564C40 : 0x463E35);
            }
        }
        int high = (int)(tall * share), here = 0; while (here < peak && Ridge(here) < high) here++;
        for (int u = 1; u <= here; u++) for (int v = u == 0 ? 0 : Math.Min(Ridge(u - 1), Ridge(u)); v <= Ridge(u); v++) { Dot(u, rows - 1 - v, 0xFFC820); Dot(u + 1, rows - 1 - v, 0xB07A08); }
        void Flag(int u, int v, int ink) { int pole = rows < 70 ? 7 : 9; for (int i = 0; i < pole; i++) Dot(u, v - i, 0x1C1410); for (int i = 1; i < 7; i++) for (int j = 0; j < 4; j++) if (i + j < 8) Dot(u + i, v - pole + 1 + j, ink); }
        // a golden flag stands on the top for whoever has been there
        if (times > 0) Flag(peak, rows - tall, 0xF0C030); int hx = Math.Max(1, here), hv = rows - 1 - Ridge(here); if (climbed >= 1) Flag(hx, hv, 0xD02A20);
        D.Text(D.Plain, "Climbed", px + 8, py + 4, Tint.Orange, true, 2); string much = $"{climbed:N0} m"; D.Text(D.Bold, much, px + 8, py + 28, Tint.White, true, D.Bold.Wide(much) * 3 < (peak - 14) * P ? 3 : 2);
        string often = times switch { 1 => "Everest once", 2 => "Everest twice", _ => $"Everest {times} times" }, now = $"{Math.Floor(share * 100):0}%";
        Short(D.Plain, climbed < 1 ? Whole1(w - 24, "8,849 m make an Everest", "Everest: 8,849 m") : times == 0 ? Whole1(w - 24, $"{now} of the way up Everest", $"{now} up Everest") : Whole1(w - 24, $"{often}, now at {now}", $"{often} and {now}", often), x + 12, y + h - 31, w - 24, Tint.White);
    }

    /// <summary>For somebody new: what makes this page grow.</summary>
    void Fills(int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); int line = (h - 40) / 4, ly = y + 36; D.Text(D.Bold, D.Bold.Wide("What fills this page") * 2 <= w - 24 ? "What fills this page" : "What fills it", x + 12, y + 8, Tint.Orange, true, 2);
        foreach (var (icon, says) in new[] { ("icon_bike", "Ride or run"), ("skill_agility", "Climb hills"), ("tab_combat", "Win fights"), ("tab_quests", "Do quests") }) { C.Mid(Art[icon], x + 8, ly, 36, line); Short(D.Plain, says, x + 52, ly + (line - 26) / 2, w - 60, Tint.White); ly += line; }
    }

    /// <summary>What became of the character: levels, quests, finds, fights.</summary>
    void Adventure1(int x, int y, int w, int h, bool low, Total keys)
    {
        const int Gap = 6; int head = low ? 64 : 92, rows = 4, foot = 30, plates = low ? 62 : 74, goals = low ? 48 : 56, cell = (h - head - foot - plates - 2 * goals - 5 * Gap) / rows, ly = y;
        // the head: the total as large as it goes, and the level that lacks the least
        D.Sunk(x, ly, w, head); Giant(Art["skill_total"], x + (low ? 34 : 48), ly + head / 2, low ? 2 : 3); int tx = x + (low ? 68 : 96); D.Text(D.Plain, "Total level", tx, ly + (low ? 4 : 10), Tint.Orange, true, 2); D.Text(D.Bold, $"{H.Total:N0}", tx, ly + (low ? 28 : 36), Tint.Yellow, true, low ? 2 : 3);
        int nx = tx + D.Plain.Wide("Total level") * 2 + 22, nw = x + w - 12 - nx; var near = Nexts(99).FirstOrDefault(n => n.Icon.StartsWith("skill_"));
        if (near.What != null && nw > 120) { C.Mid(Art[near.Icon], nx, ly + (low ? 4 : 10), 30, 26); Short(D.Plain, "To " + near.What, nx + 36, ly + (low ? 4 : 10), nw - 36, Tint.White); D.Bar(nx, ly + (low ? 38 : 42), nw, 10, near.Share, 0x22A52A, 0x23201B); if (!low) Short(D.Plain, near.Left + " to go", nx, ly + 56, nw, Soft); }
        ly += head + Gap;
        for (int i = 0; i < 24; i++)
        {
            int cx = x + i % 6 * w / 6, cy = ly + i / 6 * cell, cw = x + (i % 6 + 1) * w / 6 - cx; D.Raised(cx, cy, i % 6 == 5 ? cw : cw - 2, cell - 2);
            // the last place is the fighter as a whole; a skill nobody has touched is only a shadow
            bool last = i == 23; int level = last ? H.Combat : H[Order[i]]; bool begun = last || H.Points[(int)Order[i]] > 0; if (last) Giant(Art["small_attack"], cx + (low ? 20 : 24), cy + cell / 2 - 1, 2); else C.Mid(Art[Big1(Order[i])], cx + (low ? 3 : 6), cy, 36, cell - 2, begun ? 255 : 110, begun ? 255 : 70);
            if (begun) D.Middle(D.Bold, $"{level}", cx + (low ? 36 : 42), cy + (cell - 28) / 2, cw - (low ? 40 : 46), last ? Tint.White : level >= Levels.Most ? Tint.Green : Tint.Yellow, true, 2);
        }
        ly += rows * cell + Gap - 2; var (have, of) = Known("life log", () => Log.Done(H)); int quests = H.Quests.Count(q => q.Value < 0), there = G.Journal.All.Count, medals = RoutePrizes.Medals(H), half = (w - Gap) / 2, hx = x + half + Gap, most = P.Routes.All.Count * 3;
        Goal(x, ly, half, goals, "tab_quests", "Quests", quests > 0 ? $"{quests} of {there}" : $"{there} waiting|to do", quests / (float)Math.Max(1, there));
        Goal(hx, ly, w - half - Gap, goals, "sub_log", "Collection", have > 0 ? $"{have} of {of}" : "all to find|to find", have / (float)Math.Max(1, of)); ly += goals + Gap;
        Goal(x, ly, half, goals, "medal_gold", "Medals", medals > 0 ? $"{medals} of {most}" : "race a route|to win", medals / (float)Math.Max(1, most));
        Goal(hx, ly, w - half - Gap, goals, "skull", "Seals", H.Seals > 0 ? $"{H.Seals} of 8" : "beat a boss|to win", H.Seals / 8f, 8); ly += goals + Gap;
        int won = H.Killed.Values.Sum(), coins = H.Has("coins"); void Two(int cx, int cw, string icon, string name, string value, bool any)
        {
            D.Sunk(cx, ly, cw, plates); if (icon == "coins") C.Mid(D.Coins(Math.Max(5, coins)), cx + 8, ly, 40, plates); else Giant(Art[icon], cx + 30, ly + plates / 2, low ? 1 : 2);
            D.Text(D.Plain, name, cx + 62, ly + (plates - 54) / 2, Tint.Orange, true, 2); if (any) D.Text(D.Bold, value, cx + 62, ly + (plates - 54) / 2 + 28, Tint.White, true, 2); else Short(D.Plain, value.Split('|') is [var full, var brief] ? Whole1(cw - 68, full, brief) : value, cx + 62, ly + (plates - 54) / 2 + 28, cw - 68, Tint.White);
        }
        Two(x, half, "tab_combat", won == 1 ? "Fight won" : "Fights won", won > 0 ? $"{won:N0}" : "the first awaits|win one", won > 0); Two(hx, w - half - Gap, "coins", "Coins", coins > 0 ? $"{coins:N0}" : "work pays some|earn some", coins > 0); ly += plates;
        string quiet = H.Seconds >= 60 ? $"Played {Hours(H.Seconds)}" : ""; if (keys.Metres >= 50) quiet += (quiet == "" ? "" : ", ") + $"{Km(keys.Metres)} by keyboard"; if (quiet == "") quiet = "Every ride and every fight counts"; Short(D.Plain, quiet, x + 4, y + h - 26, w - 8, Soft);
    }
    /// <summary>Something with an end: its picture, how far it is (after a | in fewer words), and a bar, in as many <paramref name="parts"/> as there are when those are few.</summary>
    void Goal(int x, int y, int w, int h, string icon, string name, string says, float share, int parts = 0)
    {
        D.Sunk(x, y, w, h); C.Mid(Art[icon], x + 5, y, 34, h); if (says.Split('|') is [var full, var brief]) says = (D.Plain.Wide(name) + D.Plain.Wide(full)) * 2 + 8 <= w - 49 ? full : brief; int left = x + 41, right = x + w - 8, ty = y + (h - 44) / 2; bool fits = (D.Plain.Wide(name) + D.Plain.Wide(says)) * 2 + 8 <= right - left; if (fits || says == "") D.Text(D.Plain, name, left, ty, Tint.Orange, true, 2);
        if (!fits && says.Contains(" of ")) { says = says[..says.IndexOf(' ')]; fits = true; D.Text(D.Plain, name, left, ty, Tint.Orange, true, 2); }
        if (says != "") if (fits) D.Right(D.Plain, says, right, ty, Tint.White, true, 2); else Short(D.Plain, name, left, ty, right - left, Tint.Orange);
        int by = ty + 30; D.Bar(left, by, right - left, 11, share, share >= 1 ? 0x22A52A : 0xD8A020, 0x23201B); for (int i = 1; i < parts; i++) C.Fill(left + (right - left) * i / parts, by, 2, 11, 0);
    }
}
