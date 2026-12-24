using System.Numerics;
using Rider.Rules;

namespace Rider.Game.Old;

/// <summary>The minimap with its compass and orbs, and the experience beside it.</summary>
sealed partial class OldScreen
{
    const int Round1 = 74; int MX => W - 84; int MY => 82; float _zoom => _wants.MapZoom; bool _xp = true;
    /// <summary>The level from above, if there is one: a picture, the place of its corner, and pixels a metre.</summary>
    public (Sprite Picture, float X, float Z, float Scale)? Chart;
    (Vector2 A, Vector2 B, float Wide, bool Wild)[] _roads = [];
    void Roads2() => _roads = [.. P.Roads.All.SelectMany(r => Enumerable.Range(1, r.Points.Length - 1).Select(i => (new Vector2(r.Points[i - 1].X, r.Points[i - 1].Z), new Vector2(r.Points[i].X, r.Points[i].Z), r.Wide, P.Roads.Wild(r.Points[i]))))];

    /// <summary>The sign of a place on a map.</summary>
    static string? Sign(Spot s) => s.Kind switch
    {
        "bank" => "map_bank", "exchange" => "map_exchange", "home" => "map_house", "sawmill" => "map_saw", "patch" => "map_farm", "contract" => "map_slayer", "foe" => Foes.Of(s.What).Boss ? "map_boss" : null, "talk" => null,
        "job" => s.What switch { "mine" or "mine_essence" => "map_mine", "chop" => "map_wood", "smelt" => "map_furnace", var w when w.StartsWith("cook") => "map_cook", "runes" => "map_rune", "steal" => "map_mask", var w when w.StartsWith("craft") => "map_craft", "fish" => "map_fish", "fire" => "map_furnace", "fletch" => "map_bow", "brew" or "herbpick" => "map_herb", "hunt" => "map_hunt", var w when w.StartsWith("bury") => "map_altar", _ => null }, _ => null,
    };

    /// <summary>The ring of stone round the minimap, which never changes.</summary>
    static readonly Sprite s_frame = Frame();
    static Sprite Frame()
    {
        var all = new uint[173 * 173];
        for (int y = -86; y <= 86; y++) for (int x = -86; x <= 86; x++) { float d = MathF.Sqrt(x * x + y * y); if (d < Round1 || d > 83) continue; float light = (-x - y) / (d * 1.42f); int g = ((x * 7 + y * 13) & 3) * 2; float shade = d < Round1 + 1.2f || d > 82 ? 0.15f : d < Round1 + 2.6f ? 0.75f - light * 0.4f : d > 80.4f ? 1 + light * 0.55f : 1 + light * 0.12f; int R(int v) => Math.Clamp((int)((v + g) * shade), 0, 255); all[(y + 86) * 173 + x + 86] = Canvas.Ink(R(0x5C) << 16 | R(0x51) << 8 | R(0x40)); }
        return new(all, 173, 0, 0, 173, 173);
    }

    void Round()
    {
        int mx = MX, my = MY; var r = P.Riding; float yaw = P.Rambles ? P.EyeYaw : r.Yaw, c = MathF.Cos(yaw), s = MathF.Sin(yaw); Vector2 me = new(r.At.X, r.At.Z);
        bool on = (D.X - mx) * (D.X - mx) + (D.Y - my) * (D.Y - my) < Round1 * Round1; if (on) { D.Cover(mx - Round1, my - Round1, Round1 * 2, Round1 * 2); if (D.Hand.Wheel != 0) { _wants.MapZoom = Math.Clamp(_zoom * MathF.Pow(1.2f, D.Hand.Wheel), 0.6f, 5); Changed?.Invoke(); } }
        // ahead is up, and up is less on a screen
        Vector2 To(Vector2 at) { var d = at - me; return new(mx + (d.X * c - d.Y * s) * _zoom, my - (d.X * s + d.Y * c) * _zoom); }
        bool In(int x, int y) => (x - mx) * (x - mx) + (y - my) * (y - my) <= Round1 * Round1;
        // the land
        if (Chart is { } chart)
        {
            C.Disc(mx, my, Round1 + 0.5f, 0); float k = chart.Scale / _zoom;
            for (int y = -Round1; y <= Round1; y++)
            {
                int half = (int)MathF.Sqrt(Round1 * Round1 - y * y); var row = C.Row(mx - half, my + y, 2 * half + 1); float from = me.X - y * s / _zoom - chart.X, down = me.Y - y * c / _zoom - chart.Z;
                for (int i = 0; i < row.Length; i++) { float x = (i - half) / _zoom; int u = (int)((from + x * c) * chart.Scale), v = (int)((down - x * s) * chart.Scale); if (u >= 0 && v >= 0 && u < chart.Picture.W && v < chart.Picture.H) row[i] = chart.Picture[u, v] | 0xFF000000; }
            }
        }
        else
        {
            Eyes.Plainly = true; for (int y = -Round1; y <= Round1; y++) { int half = (int)MathF.Sqrt(Round1 * Round1 + 20 - y * y); for (int x = -half; x <= half; x++) { float wx = me.X + (x * c - y * s) / _zoom, wz = me.Y + (-x * s - y * c) / _zoom; int g = ((int)MathF.Floor(wx) * 73 ^ (int)MathF.Floor(wz) * 151) & 7; C.Dot(mx + x, my + y, wz > P.Roads.WildFrom ? 0x5A4C34 + g * 0x010101 : 0x4F6B2C + g * 0x010201); } }
            Eyes.Plainly = false;
            foreach (var (a, b, wide, wild) in _roads) { Vector2 p = To(a), q = To(b), mid = (p + q) / 2; if (Vector2.Distance(mid, new(mx, my)) > Round1 + Vector2.Distance(p, q) / 2 + 4) continue; C.Line(p, q, MathF.Max(3, wide * _zoom), wild ? 0x7A6748 : 0x9A8C70, In); }
        }
        // who only rides sees where the way goes, and nothing that wants something
        if (P.JustRiding) { Vector2? was = null; foreach (var at in WayOn()) { var p = To(new(at.X, at.Z)); if (was is { } w) C.Line(w, p, 3, 0xFFE060, In); was = p; } }
        else foreach (var spot in P.Roads.Spots)
        {
            var at = To(new(spot.At.X, spot.At.Z)); int x = (int)at.X, y = (int)at.Y; if (!In(x, y)) continue; bool gives = spot.Kind == "talk" && _gives.Contains(spot.What);
            if (gives) Icon("map_quest", x, y); else if (Sign(spot) is { } sign) Icon(sign, x, y); else if (spot.Kind is "talk" or "foe") { var dot = Art["dot_npc"]; C.Show(dot, x - 2, y - 2); }
        }
        void Icon(string sign, int x, int y) { if (Art[sign] is { } a && (x - mx) * (x - mx) + (y - my) * (y - my) < (Round1 - 6) * (Round1 - 6)) C.Show(a, x - a.W / 2, y - a.H / 2); }
        if (P.Goal is { } goal && (!P.Unguided || P.Wish != null))
        {
            var at = To(new(goal.At.X, goal.At.Z)); var d = at - new Vector2(mx, my); bool far = d.Length() > Round1 - 6; if (far) at = new Vector2(mx, my) + Vector2.Normalize(d) * (Round1 - 6);
            if (!far) { if (P.Wish != null) C.Show(Art["map_flag"], (int)at.X - 1, (int)at.Y - 13); else if ((int)(_clock * 2) % 4 != 0) C.Show(Art["hint_arrow"], (int)at.X - 7, (int)at.Y - 21); }
            else { var dir = Vector2.Normalize(d); for (int i = 0; i < 9; i++) for (int j = -i; j <= i; j++) { var p = at - dir * i * 0.9f + new Vector2(-dir.Y, dir.X) * j * 0.6f; C.Dot((int)p.X, (int)p.Y, i > 6 || Math.Abs(j) == i ? 0x5A4A00 : (int)(_clock * 2) % 4 == 0 ? 0xB0A000 : Tint.Yellow); } }
        }
        C.Fill(mx - 1, my - 1, 3, 3, Tint.White);
        // its frame of dressed stone
        C.Show(s_frame, mx - 86, my - 86);
        if (on)
        {
            float dx = (D.X - mx) / _zoom, dy = (D.Y - my) / _zoom; var to = new Vector3(me.X + dx * c - dy * s, r.At.Y, me.Y - dx * s - dy * c);
            D.Place(mx - Round1, my - Round1, Round1 * 2, Round1 * 2, new Option(P.Afoot ? "Walk here" : "Ride here", "", () => P.Lead(to))); if (P.Wish != null) D.Also(new("Forget", "the way", () => P.Lead((Spot?)null)));
            var near = P.Roads.Spots.MinBy(a => Vector2.DistanceSquared(To(new(a.At.X, a.At.Z)), new(D.X, D.Y))); if (near != null && Vector2.Distance(To(new(near.At.X, near.At.Z)), new(D.X, D.Y)) < 8) D.Tip(Called(near));
        }

        // the compass
        int cx = mx - 78, cy = 20; C.Disc(cx, cy, 19, 0x0E0E0C); C.Disc(cx, cy, 18, 0x6E6250); if (Art["compass"] is { } rose) C.Turned(rose, cx, cy, 16, rose.W / 2f, rose.H / 2f, s, c, rose.W / 35f, 0x3E3529);
        if (D.Over(cx - 18, cy - 18, 36, 36)) { D.Cover(cx - 18, cy - 18, 36, 36); D.Place(cx - 18, cy - 18, 36, 36, new Option("Turn round", "", P.Round)); }

        if (P.JustRiding) return;
        int ox = mx - 134; var f = G.Fight; int most = H[Skill.Hitpoints];
        if (Orb(ox + 0, 44, Health, most, 0xA01414, "orb_heart", "Hitpoints", null)) { }
        Orb(ox - 2, 78, (int)MathF.Ceiling(H.PrayerLeft), H[Skill.Prayer], 0x1E8A9E, "orb_prayer", H.Praying.Count > 0 ? "Deactivate" : "Prayer", () => { if (H.Praying.Count > 0) foreach (string p in H.Praying.ToArray()) P.Pray(p); else Open(Tab.Prayer); }, H.Praying.Count > 0 ? "prayers" : "");
        Orb(ox + 8, 110, (int)MathF.Round(P.Now.Effort * 100), 100, 0xB8892A, "orb_boot", "Rider", () => Open(Tab.Rider), "", $"Effort: {P.Now.Effort * 100:0}% of what you can hold for an hour");
        Orb(ox + 30, 138, (int)((f?.Spirit ?? 0) * 100), 100, f?.Spirit >= 1 ? 0x2FA0C8 : 0x2A6A80, "orb_sword", "Use", P.Special, "Special Attack", "Special Attack: " + (int)((f?.Spirit ?? 0) * 100) + "%");
        // the world map and the experience
        int gx = W - 22, gy = 152; C.Disc(gx, gy, 16, 0x0E0E0C); C.Disc(gx, gy, 15, D.Over(gx - 15, gy - 15, 30, 30) ? 0x8F826C : 0x6E6250); C.Disc(gx, gy, 12, 0x2A3A55); C.Show(Art["orb_globe"], gx - 8, gy - 8); if (D.Over(gx - 15, gy - 15, 30, 30)) { D.Cover(gx - 15, gy - 15, 30, 30); D.Place(gx - 15, gy - 15, 30, 30, new Option("World Map", "", () => Pane = Pane == Pane.Map ? Pane.None : Pane.Map)); }
        int xx = ox - 0, xy = 20; C.Disc(xx + 12, xy, 13, 0x0E0E0C); C.Disc(xx + 12, xy, 12, _xp ? 0x7A8A3A : 0x6E6250); C.Disc(xx + 12, xy, 9.5f, 0x3E3529); C.Show(Art["orb_xp"], xx + 4, xy - 5); if (D.Over(xx, xy - 12, 25, 25)) { D.Cover(xx, xy - 12, 25, 25); D.Place(xx, xy - 12, 25, 25, new Option(_xp ? "Hide" : "Show", "XP drops", () => _xp = !_xp)); }
        // the way out, small and in the corner
        bool cross = D.Over(W - 22, 2, 20, 20); D.Raised(W - 22, 2, 20, 20, cross); for (int i = 0; i < 9; i++) for (int k = 0; k < 2; k++) { C.Dot(W - 17 + i + k, 7 + i, 0xE8D8B0); C.Dot(W - 17 + i + k, 15 - i, 0xE8D8B0); }
        if (cross) { D.Cover(W - 22, 2, 20, 20); D.Place(W - 22, 2, 20, 20, new Option("Logout", "", () => Toggle(Tab.Logout))); D.Tip("Logout"); }
        Buffs(G.Depth > 0 ? 212 : 176);
        if (First is { Began: true, Open: false } begun) Movers(begun, W - 224, 172); if (D.Button(W - 160, 172, 72, 26, "Just ride", false, "Switch", "to just riding", P.Change, D.Small)) D.Tip("Only the ride: no quests, nobody\nwho starts anything (G)");
        if (First is { Began: true, Open: false } && D.Button(W - 160, 201, 72, 26, P.Travels ? $"Auto, -{Play.Less}" : "Auto-travel", P.Travels, "Switch", P.Travels ? "auto-travel off" : "auto-travel on", () => P.Travel(!P.Travels), D.Small)) D.Tip(P.Travels ? $"Every turn is taken for you. Experience, coins\nand rare finds are {Play.Less} less meanwhile (V)" : $"You take the turns. Switched on, the game takes\nthem, and pays {Play.Less} less meanwhile (V)");
        if (_xp) Drops(ox - 6);
        if (G.Depth > 0) { C.Show(Art["skull"], W - 62, 172); D.Middle(D.Plain, $"Level: {G.Depth}", W - 90, 190, 74, Tint.Yellow); }
    }
    /// <summary>Bike or feet: the one that moves the rider is lit, and a click takes the other. Under it, for as long as the keys do the moving, what that costs.</summary>
    void Movers(Begin b, int x, int y)
    {
        for (int i = 0; i < 2; i++)
        {
            var mode = (Mode)i; int bx = x + i * 30; bool bike = mode == Mode.Bike, on = b.At == mode, lit = P.ByKeys ? bike != P.Afoot : on, can = bike ? b.HasBike : b.HasFoot, over = D.Over(bx, y, 30, 26);
            D.Raised(bx, y, 30, 26, over); if (lit) { C.Fill(bx + 2, y + 2, 26, 22, 0x8A1E10, 170); C.Edge(bx, y, 30, 26, Tint.Yellow); } Mover(mode, bx + 5, y + 4, lit ? Tint.White : !can ? 0x9A8E78 : 0xE8D8B0); if (!over) continue;
            D.Cover(bx, y, 30, 26); if (bike && on && !can) D.Place(bx, y, 30, 26, new Option("Set up", "bike", () => AllOptions(0))); else if (!on && b.HasFoot) D.Place(bx, y, 30, 26, new Option("Go by", bike ? "bike" : "foot", () => b.To(mode)));
            D.Tip(P.ByKeys && lit ? bike ? "You ride by keyboard" : "You walk by keyboard, Shift runs" : bike ? can ? "By bike" : "No trainer is awake yet.\nTurn the pedals, or click to set it up" : can ? "On foot, before the camera (J)" : "No camera part here");
        }
        if (P.Now.OnFoot && !P.ByKeys && Camera is { } feet)
        {
            // walk or jog, in one press; the camera also notices by itself
            string way = feet.Walks ? "Walk" : "Jog"; bool over = D.Over(x, y + 29, 60, 18); D.Raised(x, y + 29, 60, 18, over); D.Middle(D.Small, way, x, y + 34, 60, over ? Tint.White : Tint.Yellow);
            if (over) { D.Cover(x, y + 29, 60, 18); D.Place(x, y + 29, 60, 18, new Option(feet.Walks ? "Jog" : "Walk", "", feet.Swap)); D.Tip(feet.Walks ? "Your easy walk counts like an easy jog,\nonly the way takes longer. Jog instead (K)" : "Jogging gets you about faster.\nWalk instead (K), all else stays as it is"); }
        }
        if (!P.ByKeys || P.JustRiding) return; string pace = $"Keyboard: {Play.Keyed * 100:0}% pay"; int w = D.Small.Wide(pace) + 10; x = W - 164 - w; Box(x, y + 28, w, 17); D.Text(D.Small, pace, x + 5, y + 32, Tint.Orange);
        if (D.Over(x, y + 28, w, 17)) { D.Cover(x, y + 28, w, 17); D.Tip("Walking pace, and Shift sprints.\nPedal, walk or jog yourself, and everything pays in full"); }
    }

    /// <summary>A bike or somebody running, in thin strokes of 19 by 18 with a shadow.</summary>
    void Mover(Mode mode, int x, int y, int ink)
    {
        for (int pass = 1; pass >= 0; pass--)
        {
            int c = pass == 1 ? 0x0E0E0C : ink; void L(float ax, float ay, float bx, float by, float thick = 1.3f) => C.Line(new(x + ax + pass, y + ay + pass), new(x + bx + pass, y + by + pass), thick, c);
            void Wheel(float mx, float my, float r) { for (int i = 0; i < 12; i++) { var (s, k) = MathF.SinCos(i * MathF.Tau / 12); var (s2, k2) = MathF.SinCos((i + 1) * MathF.Tau / 12); L(mx + k * r, my + s * r, mx + k2 * r, my + s2 * r); } }
            if (mode == Mode.Bike) { Wheel(4, 12, 3.6f); Wheel(14.5f, 12, 3.6f); L(4, 12, 7, 6); L(7, 6, 12.5f, 6); L(12.5f, 6, 9, 12); L(9, 12, 4, 12); L(9, 12, 6.4f, 4.2f); L(14.5f, 12, 12.2f, 3.6f); L(12.2f, 3.6f, 14.6f, 3.6f); L(4.8f, 4, 8.2f, 4); }
            else { C.Disc(x + 11 + pass, y + 2 + pass, 2.3f, c); L(10, 5, 8.5f, 10.5f, 2.6f); L(9.8f, 6, 13, 8.5f, 1.5f); L(13, 8.5f, 15.5f, 7, 1.5f); L(9.5f, 6, 5.5f, 6.5f, 1.5f); L(5.5f, 6.5f, 4, 9.5f, 1.5f); L(8.5f, 10.5f, 12.5f, 12, 1.7f); L(12.5f, 12, 12, 16.5f, 1.7f); L(8.5f, 10.5f, 7, 14, 1.7f); L(7, 14, 3, 14.5f, 1.7f); }
        }
    }

    /// <summary>What helps right now, each with the time it has left.</summary>
    void Buffs(int y)
    {
        int x = W - 38;
        void One(string icon, double left, string says) { if (left <= 0) return; C.Fill(x, y, 32, 32, 0x3E3529, 190); C.Edge(x, y, 32, 32, 0x0E0E0C); C.Edge(x + 1, y + 1, 30, 30, 0x6E6250, 170); C.Mid(Art[icon], x, y - 3, 32, 30); D.Middle(D.Small, left >= 60 ? $"{(int)Math.Ceiling(left / 60)}m" : $"{(int)left}", x, y + 21, 32, left < 20 ? 0xFF5030 : Tint.White); if (D.Over(x, y, 32, 32)) { D.Cover(x, y, 32, 32); D.Tip(says); } x -= 35; }
        One("small_agility", H.Fresh, $"Fresh legs: {H.FreshBy * 100:0}% faster"); One("small_herblore", H.BoostLeft, $"Potion: {H.Boost * 100:0}% stronger"); One("small_firemaking", H.Warm, $"Warm: {(H.Warmth - H.Perk(Does.Health)) * 100:0}% more health"); One("map_house", G.RestLeft, $"Rested: {Home.Rested * 100:0}% more XP");
    }
    /// <summary>How a place is called when it is pointed at.</summary>
    static string Called(Spot s) => s.Kind switch { "talk" or "contract" => Cap(s.What), "bank" => "Bank", "foe" => Foes.Of(s.What).Name, "exchange" => "Grand Exchange", "home" => "Your home", "sawmill" => "Sawmill", _ => Cap(s.Say) };

    bool Orb(int x, int y, int now, int most, int colour, string icon, string verb, Action? does, string what = "", string? tip = null)
    {
        bool over = D.Over(x, y, 57, 28); D.Raised(x, y + 3, 34, 22, over); C.Fill(x + 3, y + 6, 26, 16, 0x23201B); C.Edge(x + 3, y + 6, 26, 16, 0x0E0E0C);
        int cx = x + 42, cy = y + 14; C.Disc(cx, cy, 15, 0x0E0E0C); C.Disc(cx, cy, 14, over ? 0x8F826C : 0x6E6250); C.Disc(cx, cy, 11.6f, 0x14120E); float part = most == 0 ? 0 : Math.Clamp(now / (float)most, 0, 1);
        C.Disc(cx, cy, 11, colour, 255, 0, cy + 11 - (int)(22 * part)); C.Show(Art[icon], cx - 8, cy - 8);
        // green when full, through yellow to red
        int ink = part >= 0.5f ? (int)(255 * (2 - 2 * part)) << 16 | 0xFF00 : 0xFF0000 | (int)(510 * part) << 8; D.Middle(D.Small, now.ToString(), x + 3, y + 9, 26, ink);
        if (!over) return false; D.Cover(x, y, 57, 28); if (does != null) D.Place(x, y, 57, 28, new Option(verb, what, does, Tint.Green)); if (tip != null) D.Tip(tip); return true;
    }

    /// <summary>The counter with the skill at hand, and every gain rising up to it.</summary>
    void Drops(int right)
    {
        int w = 118, x = right - w; double p = H.Points[(int)_last]; int level = H[_last];
        bool shows = _clock - _lastAt < 30;
        if (shows)
        {
            C.Fill(x, 6, w, 30, 0x463D32, 190); C.Edge(x, 6, w, 30, 0x38302a); C.Edge(x + 1, 7, w - 2, 28, 0x5A5245); C.Mid(Art[Small1(_last)], x + 5, 9, 16, 16); D.Right(D.Plain, N(p), x + w - 6, 10, Tint.White);
            D.Bar(x + 4, 26, w - 8, 7, (float)Levels.Part(p), 0x2F9A2F, 0x5A1A14); if (D.Over(x, 6, w, 30)) { D.Cover(x, 6, w, 30); D.Place(x, 6, w, 30, new Option("View", $"<ff981f>{_last}</> guide", () => { (_skill, Pane, _scroll) = (_last, Pane.Guide, 0); }, Tint.White)); D.Tip(level >= Levels.Most ? $"{_last}: as good as it gets" : $"{_last} level {level}\n{N(Levels.Total(level + 1) - p)} XP to level {level + 1}"); }
        }
        foreach (var (at, what) in _drops)
        {
            float t = (float)(_clock - at) / 2.4f; if (t is < 0 or > 1) continue; int y = 160 - (int)(120 * t), cover = t > 0.85f ? (int)(255 * (1 - t) / 0.15f) : 255; if (cover < 40) continue;
            for (int i = 0; i < what.Length && y + i * 17 < (_away ? Tall : PY) - 14; i++) { var (s, n) = what[i]; string text = n.ToString("N0"); int iw = D.Plain.Wide(text); D.Text(D.Plain, text, right - 6 - iw, y + i * 17, Tint.White); C.Mid(Art[Small1(s)], right - 26 - iw, y + i * 17 - 2, 16, 16, cover); }
        }
    }
}
