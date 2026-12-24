using System.Numerics;
using Rider.Bike;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

/// <summary>The stone panel at the bottom right.</summary>
sealed partial class OldScreen
{
    const int PanelW = 204, PanelH = 275, RowH = 36; int TabW => Math.Min(33, (W - ChatW) / s_row.Length); int PX => W - PanelW; int PY => Tall - RowH - PanelH; int IX => PX + 7; int IY => PY + 7; int RowX => W - s_row.Length * TabW;
    static readonly Tab[] s_row = [Tab.Combat, Tab.Skills, Tab.Quests, Tab.Inventory, Tab.Worn, Tab.Prayer, Tab.Magic, Tab.Company, Tab.People, Tab.Rider, Tab.Settings, Tab.Emotes, Tab.Workouts, Tab.Music];
    static readonly string[] s_tabs = ["Combat Options", "Skills", "Quest List", "Inventory", "Worn Equipment", "Prayer", "Magic", "Company", "People", "Rider", "Logout", "Settings", "Emotes", "Workouts", "Music Player"];
    static readonly string[] s_keys = ["F1", "F2", "F3", "Esc", "F4", "F5", "F6", "F7", "F8", "F9", "", "F10", "F11", "F12", "M"];
    int _scroll, _sub; string? _picked;

    void Side()
    {
        int ry = Tall - RowH; D.Cover(RowX, ry, W - RowX, RowH);
        for (int i = 0; i < s_row.Length; i++)
        {
            var t = s_row[i]; int k = (int)t, x = RowX + i * TabW; bool on = Tab == t && !_away;
            D.Raised(x, ry, TabW, RowH, D.Over(x, ry, TabW, RowH)); if (on) { C.Fill(x + 2, ry + 2, TabW - 4, RowH - 4, 0x8A2418, 215); C.Edge(x + 2, ry + 2, TabW - 4, RowH - 4, 0xB04A30, 150); C.Edge(x + 1, ry + 1, TabW - 2, RowH - 2, 0x2A0A06); }
            C.Mid(Art["tab_" + Low(t.ToString())], x, ry, TabW, RowH);
            if (D.Place(x, ry, TabW, RowH, new Option(s_tabs[k], "", () => Toggle(t)))) D.Tip($"{s_tabs[k]} ({s_keys[k]})");
            // a level, a new quest: the tab blinks until it is looked at
            if (!on && t == Tab.Skills && P.Time - P.Fireworks < 12 && (int)(_clock * 2) % 2 == 0) C.Fill(x + 2, ry + 2, TabW - 4, RowH - 4, 0xFFD040, 90);
        }
        if (_away) return;
        int px = PX, py = PY, ix = IX, iy = IY; D.Cover(px, py, PanelW, PanelH);
        // a frame of stone, and inside it the world, darkened
        D.Stone(px, py, PanelW, 6); D.Stone(px, py + PanelH - 6, PanelW, 6); D.Stone(px, py + 6, 6, PanelH - 12); D.Stone(px + PanelW - 6, py + 6, 6, PanelH - 12);
        C.Edge(px, py, PanelW, PanelH, 0x0E0E0C); C.Edge(px + 1, py + 1, PanelW - 2, PanelH - 2, 0x7D705C); C.Edge(px + 5, py + 5, PanelW - 10, PanelH - 10, 0x2E281F); C.Edge(px + 6, py + 6, PanelW - 12, PanelH - 12, 0x0E0E0C);
        if (_wants.SeePanel) C.Fill(ix, iy, 190, 261, 0x2A241B, Pane is Pane.Bank or Pane.Shop ? 235 : 165); else D.Dark(ix, iy, 190, 261);
        C.Clip(ix, iy, 190, 261);
        switch (Tab)
        {
            case Tab.Combat: Combat(ix, iy); break; case Tab.Skills: Skills(ix, iy); break; case Tab.Quests: Quests(ix, iy); break; case Tab.Inventory: Inventory(ix, iy); break; case Tab.Worn: Worn(ix, iy); break; case Tab.Prayer: Prays(ix, iy); break;
            case Tab.Magic: Magic(ix, iy); break; case Tab.Company: Company(ix, iy); break; case Tab.People: People(ix, iy); break; case Tab.Rider: Self(ix, iy); break; case Tab.Logout: Logout(ix, iy); break; case Tab.Settings: Settings(ix, iy); break;
            case Tab.Emotes: Emotes(ix, iy); break; case Tab.Music: MusicPlayer(ix, iy); break; default: Workouts(ix, iy); break;
        }
        C.Whole();
    }

    // ---- combat

    static readonly (Stance Stance, string[] Names, string Kind, string Icon)[] s_stances =
    [
        (Stance.Accurate, ["Chop", "Accurate", "Focus"], "Accurate", "small_attack"), (Stance.Aggressive, ["Slash", "Rapid", "Surge"], "Aggressive", "small_strength"),
        (Stance.Balanced, ["Lunge", "Steady", "Balance"], "Controlled", "small_hitpoints"), (Stance.Defensive, ["Block", "Longrange", "Ward"], "Defensive", "small_defence"),
    ];
    string Teaches(Stance s) => s switch
    {
        Stance.Balanced => "Whatever is furthest behind XP", Stance.Defensive => H.Style == Style.Melee ? "Defence XP" : $"{Hero.Of(H.Style)} and Defence XP", _ when H.Style != Style.Melee => $"{Hero.Of(H.Style)} XP", Stance.Accurate => "Attack XP", _ => "Strength XP",
    };
    void Combat(int x, int y)
    {
        var weapon = H.Worn[(int)H.Style, 0]; D.Middle(D.Bold, weapon?.Name ?? "Unarmed", x, y + 6, 190, Tint.Orange); D.Middle(D.Plain, $"Combat Lvl: {H.Combat}", x, y + 24, 190, Tint.Orange);
        for (int i = 0; i < 3; i++)
        {
            var s = (Style)i; int bx = x + 8 + i * 60; bool on = H.Style == s; Knob(bx, y + 42, 54, 38, on);
            if (H.Worn[i, 0] is { } w) Piece(w, bx + 9, y + 45);
            if (D.Place(bx, y + 42, 54, 38, new Option("Wield", H.Worn[i, 0]?.Name ?? s.ToString(), () => { if (G.Fight != null) P.Put("Not in the middle of a fight."); else H.Style = s; }))) D.Tip($"{s}: {Play.StyleHow(s)}");
        }
        for (int i = 0; i < 4; i++)
        {
            var (stance, names, kind, icon) = s_stances[i]; int bx = x + 8 + i % 2 * 90, by = y + 86 + i / 2 * 42; bool on = H.Stance == stance; Knob(bx, by, 84, 38, on);
            C.Mid(Art[icon], bx, by + 4, 84, 16); D.Middle(D.Small, names[(int)H.Style], bx, by + 22, 84, on ? Tint.White : Tint.Orange);
            if (D.Place(bx, by, 84, 38, new Option("Select", names[(int)H.Style], () => H.Stance = stance))) D.Tip($"({kind})\n({Teaches(stance)})");
        }
        Knob(x + 8, y + 172, 174, 32, _wants.EatsAlone); C.Mid(Art["food1"], x + 10, y + 172, 36, 32); D.Text(D.Plain, "Auto Eat", x + 54, y + 175, _wants.EatsAlone ? Tint.White : Tint.Orange); D.Text(D.Small, _wants.EatsAlone ? "(On)" : "(Off)", x + 54, y + 188, Tint.Orange);
        if (D.Place(x + 8, y + 172, 174, 32, new Option("Auto Eat", "", () => { _wants.EatsAlone = G.EatsAlone = !_wants.EatsAlone; Changed?.Invoke(); }))) D.Tip("Food is eaten by itself when it is needed.\nOff: F, or a click on the food.");
        float spirit = G.Fight?.Spirit ?? 0; D.Raised(x + 8, y + 212, 174, 40); D.Middle(D.Plain, "Special Attack: " + (int)(spirit * 100) + "%", x + 8, y + 216, 174, spirit >= 1 ? Tint.Yellow : Tint.Orange); D.Bar(x + 16, y + 233, 158, 13, spirit, 0x397D3B, 0x730606);
        if (D.Place(x + 8, y + 212, 174, 40, new Option("Use", "Special Attack", P.Special, Tint.Green))) D.Tip($"Blows met well fill it. Full: Up, or a click.\n{Fight.Special(H.Style)}");
    }
    /// <summary>A stone button that stays red while it is chosen.</summary>
    void Knob(int x, int y, int w, int h, bool on) { D.Raised(x, y, w, h, D.Over(x, y, w, h)); if (on) { C.Fill(x + 2, y + 2, w - 4, h - 4, 0x8A2418, 215); C.Edge(x + 1, y + 1, w - 2, h - 2, 0x2A0A06); } }

    // ---- skills

    public static readonly Skill[] Order =
    [
        Skill.Attack, Skill.Hitpoints, Skill.Mining, Skill.Strength, Skill.Agility, Skill.Smithing, Skill.Defence, Skill.Herblore, Skill.Fishing, Skill.Ranged, Skill.Thieving, Skill.Cooking,
        Skill.Prayer, Skill.Crafting, Skill.Firemaking, Skill.Magic, Skill.Fletching, Skill.Woodcutting, Skill.Runecraft, Skill.Slayer, Skill.Farming, Skill.Construction, Skill.Hunter,
    ];
    void Skills(int x, int y)
    {
        for (int i = 0; i < 24; i++)
        {
            int cx = x + 1 + i % 3 * 63, cy = y + 1 + i / 3 * 32; bool over = D.Over(cx, cy, 62, 31);
            D.Raised(cx, cy, 62, 31, over);
            if (i == 23)
            {
                D.Middle(D.Small, "Total level:", cx, cy + 4, 62, Tint.Yellow); D.Middle(D.Small, H.Total.ToString(), cx, cy + 16, 62, Tint.Yellow);
                if (D.Place(cx, cy, 62, 31, new Option("View", "Collection Log", () => Pane = Pane.Log))) D.Tip($"Total XP: {N(H.Points.Sum())}"); continue;
            }
            var s = Order[i]; int level = H[s], now = s == Skill.Prayer ? (int)MathF.Ceiling(H.PrayerLeft) : s == Skill.Hitpoints ? Health : s is Skill.Attack or Skill.Strength or Skill.Defence or Skill.Ranged or Skill.Magic && H.BoostLeft > 0 ? (int)(level * (1 + H.Boost)) : level;
            C.Mid(Art[Big1(s)], cx + 2, cy, 27, 31);
            int ink = now > level ? Tint.Green : now < level ? 0xFF3030 : Tint.Yellow; D.Middle(D.Small, now.ToString(), cx + 30, cy + 4, 16, ink); for (int k = 0; k < 9; k++) C.Dot(cx + 48 - k, cy + 11 + k, 0x8A7D68); D.Middle(D.Small, level.ToString(), cx + 44, cy + 16, 16, Tint.Yellow);
            if (!D.Place(cx, cy, 62, 31, new Option("View", $"<ff981f>{s}</> guide", () => { (_skill, Pane, _scroll) = (s, Pane.Guide, 0); }, Tint.White))) continue;
            double p = H.Points[(int)s]; string perk = Perks.Next(H, s) is { } next ? $"\n<ff981f>{next.Name}</> at {next.Level}: {next.Says}" : ""; D.Tip((level >= Levels.Most ? $"{s} XP: {N(p)}" : $"{s} XP: {N(p)}\nNext level at: {N(Levels.Total(level + 1))}\nRemaining XP: {N(Levels.Total(level + 1) - p)}") + perk);
        }
    }
    Skill _skill = Skill.Attack;
    /// <summary>Health as RuneScape counts it: as many points as Hitpoints levels.</summary>
    int Health => G.Fight is { } f ? (int)MathF.Ceiling(Math.Clamp(f.Health / f.MaxHealth, 0, 1) * H[Skill.Hitpoints]) : H[Skill.Hitpoints];

    // ---- quests, diaries, routes, log

    static readonly string[] s_subs = ["summary", "quests", "diaries", "routes", "log"]; static readonly string[] s_subNames = ["Character Summary", "Quest List", "Achievement Diaries", "Routes", "Collection Log"];
    readonly int[] _lists = new int[24];
    void Quests(int x, int y)
    {
        for (int i = 0; i < 5; i++)
        {
            int n = i, bx = x + i * 38; bool on = _sub == i; D.Raised(bx, y, 38, 22); if (on) C.Fill(bx + 2, y + 2, 34, 18, 0x8A2418, 200); C.Mid(Art["sub_" + s_subs[i]], bx, y, 38, 22);
            if (D.Place(bx, y, 38, 22, new Option(s_subNames[i], "", () => _sub = n))) D.Tip(s_subNames[i]);
        }
        D.Middle(D.Bold, s_subNames[_sub], x, y + 27, 190, Tint.Orange);
        switch (_sub) { case 0: Summary(x, y + 44); break; case 1: QuestList(x, y + 44); break; case 2: Diaries1(x, y + 44); break; case 3: RouteList(x, y + 44); break; default: LogList(x, y + 44); break; }
    }
    int QuestPoints => G.Journal.All.Values.Where(q => G.Journal.Finished(q.Id)).Sum(q => q.Points);
    void Summary(int x, int y)
    {
        void Cell(int i, string icon, string name, string value, string verb, Action does)
        {
            int cx = x + 4 + i % 2 * 92, cy = y + i / 2 * 43; D.Raised(cx, cy, 90, 41, D.Over(cx, cy, 90, 41)); D.Middle(D.Small, name, cx, cy + 5, 90, Tint.Orange); C.Mid(Art[icon], cx + 6, cy + 17, 16, 20); D.Middle(D.Small, value, cx + 14, cy + 22, 74, Tint.Yellow); D.Place(cx, cy, 90, 41, new Option(verb, name, does));
        }
        var (have, all) = Log.Done(H); int done = H.Quests.Count(q => q.Value < 0);
        Cell(0, "small_attack", "Combat Level", H.Combat.ToString(), "View", () => Open(Tab.Combat)); Cell(1, "skill_total", "Total Level", H.Total.ToString(), "View", () => Open(Tab.Skills));
        Cell(2, "sub_quests", "Quests", $"{done}/{G.Journal.All.Count}", "View", () => _sub = 1); Cell(3, "map_quest", "Quest Points", QuestPoints.ToString(), "View", () => _sub = 1);
        Cell(4, "sub_diaries", "Diaries", $"{G.Diaries!.All.Count(c => Diaries.Done(H, c))}/{G.Diaries.All.Count}", "View", () => _sub = 2); Cell(5, "sub_log", "Collection", $"{have}/{all}", "View", () => _sub = 4);
        Cell(6, "sub_routes", "Medals", RoutePrizes.Medals(H).ToString(), "View", () => _sub = 3); Cell(7, "skull", "Seals", $"{H.Seals}/8", "View", () => { Pane = Pane.Bounties; });
        int ty = y + 178; D.Raised(x + 4, ty - 6, 182, 38, D.Over(x + 4, ty - 6, 182, 38)); if (D.Place(x + 4, ty - 6, 182, 38, new Option("Open", "Statistics", () => AllStatistics()))) D.Tip("All statistics (T)");
        D.Text(D.Small, "Distance:", x + 8, ty, Tint.Orange); D.Right(D.Small, $"{Travelled1().Metres / 1000:0.0} km, {Travelled1().Climbed:0} m up", x + 182, ty, Tint.Green); D.Text(D.Small, "Time played:", x + 8, ty + 14, Tint.Orange); D.Right(D.Small, H.Seconds < 5400 ? $"{H.Seconds / 60:0} minutes" : $"{H.Seconds / 3600:0.0} hours", x + 182, ty + 14, Tint.Green);
        if (H.Title != "") D.Middle(D.Small, H.Title, x, ty + 28, 190, Tint.Yellow);
    }
    /// <summary>The same sum as in the statistics, the keyboard's part with it.</summary>
    (double Metres, double Climbed) Travelled1()
    {
        double metres = 0, climbed = 0; var now = P.Training.Now; foreach (var o in P.Training.Ledger.Outings.All) if (o.Start != now?.Start) Add(o); if (now != null) Add(now); return (metres, climbed);
        void Add(Outing o) { foreach (var w in new[] { o.Bike, o.Foot, o.Keys }) if (w != null) { metres += w.Metres; climbed += w.Climbed; } }
    }
    /// <summary>A list in the lower part of the panel. The line is told what it is and whether the mouse is on it.</summary>
    void Names(int which, int x, int y, int h, IReadOnlyList<(string Text, int Colour, Option[] Does, string? Right)> all, int line = 15)
    {
        D.Sunk(x + 2, y, 186, h); int high = all.Count * line + 4, from = D.Scroll("list" + which, ref _lists[which], x + 3, y + 1, 184, h - 2, high);
        C.Clip(x + 3, y + 1, 168, h - 2);
        for (int i = Math.Max(0, from / line - 1); i < all.Count && i * line - from < h; i++)
        {
            var (text, colour, does, right) = all[i]; int ly = y + 3 + i * line - from; if (ly < y - line) continue; bool on = does.Length > 0 && D.Row(x + 3, ly, 167, line, y + 1, y + h - 1, does);
            D.Text(D.Plain, text, x + 6, ly + 1, on ? Tint.White : colour); if (right != null) D.Right(D.Small, right, x + 168, ly + 3, on ? Tint.White : Tint.Yellow);
        }
        C.Clip(IX, IY, 190, 261);
    }
    string _quest = "";
    void QuestList(int x, int y)
    {
        var j = G.Journal; D.Middle(D.Small, $"Quest Points: {QuestPoints}      Completed: {H.Quests.Count(q => q.Value < 0)}/{j.All.Count}", x, y, 190, Tint.Yellow);
        List<(string, int, Option[], string?)> all = [];
        void Part(string name, Sort sort)
        {
            all.Add((name, Tint.Orange, [], null));
            foreach (var q in j.All.Values.Where(q => q.Sort == sort).OrderBy(q => q.Tier).ThenBy(q => q.Name))
            {
                int c = j.Finished(q.Id) ? Tint.Done : H.Quests.ContainsKey(q.Id) ? Tint.Yellow : j.Open(q) ? 0xFF6A40 : Tint.Red; string id = q.Id; var board = j.Board.Where(r => r.Quest == q).Select(r => r.Step).FirstOrDefault();
                all.Add(("  " + q.Name, c, [new("Read journal:", q.Name, () => { (_quest, Pane, _scroll) = (id, Pane.Journal, 0); }), .. board != null ? [new Option("Open", "the chessboard", () => P.ToBoard(board))] : P.Roads.Spots.FirstOrDefault(s => s.Kind == "talk" && s.What == q.Giver) is { } who && c != Tint.Done ? [new Option("Lead me to", q.Giver, () => P.Lead(who), Tint.Person), new Option("Add to trip", q.Name, () => P.Tour.Add("quest:" + id))] : Array.Empty<Option>()], null));
            }
        }
        Part("The story", Sort.Story); Part("Quests of the city", Sort.City); Part("Jobs", Sort.Job); Names(1, x, y + 14, 200, all);
    }
    string _chapter = "";
    void Diaries1(int x, int y)
    {
        List<(string, int, Option[], string?)> all = []; int quests = H.Quests.Count(q => q.Value < 0);
        foreach (var area in G.Diaries!.All.GroupBy(c => c.Area))
        {
            all.Add((Cap(area.Key), Tint.Orange, [], null));
            foreach (var c in area) { int have = c.Errands.Count(e => Diaries.State(H, c, e, quests).Done); string id = c.Id; bool done = Diaries.Done(H, c); all.Add(("  " + Cap(Chapter.Kinds[c.Kind]), done ? Tint.Done : have > 0 ? Tint.Yellow : Tint.Red, [new("Open", $"{Cap(c.Area)} {Chapter.Kinds[c.Kind]} diary", () => { (_chapter, Pane, _scroll) = (id, Pane.Diary, 0); })], $"{have}/{c.Errands.Length}")); }
        }
        Names(2, x, y, 214, all);
    }
    void RouteList(int x, int y)
    {
        var r = P.Routes; List<(string, int, Option[], string?)> all = [];
        all.Add(("What next?", Tint.Orange, [new("Open", "What next?", Next)], "N")); all.Add(("Plan a trip", Tint.Orange, [new("Open", "Trip", () => Pane = Pane.Trip)], P.Tour.On ? "on" : null)); all.Add(("Your best times", Tint.Orange, [new("Open", "Best times", () => Pane = Pane.Times)], null));
        foreach (var route in r.Outings.Concat(r.All.Where(a => a.Of == null || r.Finishes(a.Of) > 0)))
        {
            int medal = r.Medal(route.Id); bool open = r.Open(route), now = r.Now != RouteRide.Stage.None && route.Is(r.Track!.Route);
            all.Add((route.Name, now ? Tint.White : !open ? Tint.Red : medal >= 3 ? Tint.Done : r.Finishes(route.Id) > 0 ? Tint.Yellow : 0xFF6A40, [new("View", route.Name, () => { P.Menu.Open(); while (P.Menu.List[P.Menu.At] != route) P.Menu.Press(Bike.Press.Right); }), new("Ride", route.Name, () => { if (open && route.Minutes > 0) P.SetOut(route); else if (open) r.Begin(route); else P.Put(r.Shut(route) + "."); })], $"{r.Lay(route).Length / 1000:0.0}"));
        }
        Names(3, x, y, 190, all); if (r.Now == RouteRide.Stage.None) D.Button(x + 2, y + 193, 186, 20, "Choose a route (R)", false, "Open", "Routes", P.Menu.Open); else D.Button(x + 2, y + 193, 186, 20, "Leave this route", false, "Leave", r.Track!.Route.Name, r.Leave);
    }
    void LogList(int x, int y)
    {
        var (have, of) = Log.Done(H); D.Middle(D.Small, $"Collected: {have}/{of}", x, y, 190, Tint.Yellow);
        Names(4, x, y + 14, 200, [.. Log.Pages.Select((p, i) => { var (n, all) = Log.Done(H, p); return (p.Name, n == all ? Tint.Done : n > 0 ? Tint.Yellow : Tint.Orange, new Option[] { new("Open", p.Name, () => { (_page, Pane, _scroll) = (i, Pane.Log, 0); }) }, (string?)$"{n}/{all}"); })]);
    }
    int _page;

    // ---- the bags

    /// <summary>Which thing lies in which of the 28 places. New things take the first free one, as ever.</summary>
    readonly string?[] _slots = new string?[28]; readonly HashSet<string> _piled = [];
    void Sort1()
    {
        // kept in order by itself: what is eaten first, then what is used, then what goes to the bank
        int kinds = 17; foreach (var (i, n) in H.Bag) kinds = kinds * 31 + HashCode.Combine(i, n); if (_wants.Sorts && kinds != _sorted) { _sorted = kinds; Array.Clear(_slots); }
        _piled.Clear(); int need = 0; foreach (var (i, n) in H.Bag) { if (Stacks(i)) { _piled.Add(i); need++; } else need += n; }
        // more than fits: the biggest heaps are tied together
        foreach (var (i, n) in H.Bag.OrderByDescending(b => b.Value)) { if (need <= 28) break; if (_piled.Add(i)) need -= n - 1; }
        var want = H.Bag.ToDictionary(b => b.Key, b => _piled.Contains(b.Key) ? 1 : b.Value);
        for (int k = 0; k < 28; k++) if (_slots[k] is { } i) { if (want.GetValueOrDefault(i) > 0) want[i]--; else _slots[k] = null; }
        foreach (var (i, n) in _wants.Sorts ? want.OrderBy(w => Order1(Items.Of(w.Key))).ThenByDescending(w => w.Key[^1]).ThenBy(w => w.Key).AsEnumerable() : want) for (int k = 0, left = n; k < 28 && left > 0; k++) if (_slots[k] == null) { _slots[k] = i; left--; }
    }
    int _sorted;
    static int Order1(Item i) => i.Kind switch { Kind.Coin => -1, Kind.Food => 0, Kind.Potion => 1, Kind.Ammo => 2, Kind.Rune => 3, Kind.Token => 4, Kind.Find => 5, Kind.Seed => 6, Kind.Made => 7, Kind.Load => 8, Kind.Raw => 9, Kind.Loot => 10, _ => 11 };
    void Inventory(int x, int y)
    {
        Sort1(); string? carried = null; int cx = 0, cy = 0, count = 0;
        for (int k = 0; k < 28; k++)
        {
            int sx = x + 15 + k % 4 * 42, sy = y + 8 + k / 4 * 36; var item = _slots[k]; int at = k;
            var options = item == null ? [] : Uses(item);
            bool over = D.Carry(k, sx, sy, 36, 32, (from, to) => (_slots[from], _slots[to]) = (_slots[to], _slots[from]), options);
            if (item == null) continue; int n = _piled.Contains(item) ? H.Bag.GetValueOrDefault(item) : 1; bool pile = _piled.Contains(item) && (n > 1 || Stacks(item));
            if (D.Carried(at) is { } by) { (carried, cx, cy, count) = (item, sx + by.X, sy + by.Y, n); D.Thing(item, n, sx, sy, false, 100); continue; }
            D.Thing(item, n, sx, sy, pile && item != "coins" && !item.StartsWith("scroll"), 255); if (_picked == item) C.Edge(sx, sy, 36, 32, Tint.White, 160);
            if (over && P.Sheet) D.Tip(Name(item));
        }
        // lamps from diaries and seals lie in the last free places until somebody rubs them
        for (int k = 27, l = 0; k >= 0 && l < H.Lamps.Length; k--) { while (l < H.Lamps.Length && H.Lamps[l] == 0) l++; if (l == H.Lamps.Length) break; if (_slots[k] != null) continue; int sx = x + 15 + k % 4 * 42, sy = y + 8 + k / 4 * 36, n = l++; C.Mid(Art["lamp" + n], sx, sy, 36, 32); if (H.Lamps[n] > 1) D.Text(D.Small, H.Lamps[n].ToString(), sx + 1, sy, Tint.Yellow); D.Place(sx, sy, 36, 32, new Option("Rub", Lamps.Names[n], () => (_lamp, _lampFor, Pane) = (n, null, Pane.Lamp)), new Option("Examine", Lamps.Names[n], () => P.Put($"I wonder what happens if I rub it. {Lamps.Minutes(n):0} minutes of lessons, probably."))); }
        if (H.Load > H.Room * 0.8f) D.Right(D.Small, $"{H.Load:0.0}/{H.Room:0} kg", x + 186, y + 249, H.Load > H.Room * 0.95f ? 0xFF4040 : Tint.Yellow);
        if (carried != null) { C.Whole(); D.Thing(carried, count, cx, cy, false, 160); }
    }
    /// <summary>What can be done with a thing in the bag, the likeliest first.</summary>
    Option[] Uses(string id)
    {
        var i = Items.Of(id); List<Option> all = []; void Can(string verb, Action does) => all.Add(new(verb, i.Name, does)); int n = H.Bag.GetValueOrDefault(id);
        if (_spell is { } s) return [new("Cast", $"<00ff00>{s.Name}</> -> <ff9040>{i.Name}</>", () => { P.Cast(s, id); if (s.Kind != Casts.Alchemy) _spell = null; }, Tint.White)];
        if (Pane == Pane.Bank) { foreach (int m in new[] { 1, 5, 10 }) if (m == 1 || n >= m) Can("Deposit-" + m, () => Deposit(id, m)); Can("Deposit-All", () => Deposit(id, n)); Can("Examine", () => P.Put(Examine(id))); return [.. all]; }
        if (Pane == Pane.Shop && Exchange.Bid(id) > 0) { Can("Value", () => P.Put($"{i.Name}: the Exchange pays {N(Exchange.Bid(id))} coins.", Channel.Trade)); foreach (int m in new[] { 1, 5, 10, 50 }) if (m == 1 || n >= m) Can("Sell-" + m, () => Sell(id, m)); Can("Sell-All", () => Sell(id, n)); Can("Examine", () => P.Put(Examine(id))); return [.. all]; }
        switch (i.Kind)
        {
            case Kind.Food: Can("Eat", () => P.Eat(id)); break; case Kind.Potion: Can("Drink", P.Drink); break; case Kind.Token: Can("Read", () => P.Open(id)); break; case Kind.Find: Can("Open", () => P.Open(id)); break; case Kind.Look: Can("Wear", () => { H.Show(id); }); break;
        }
        if (id.Contains("bones")) Can("Bury", () => P.Bury(id));
        if (id == "coins") Can("Count", () => P.Put($"You have {N(H.Bag.GetValueOrDefault("coins"))} coins here and {N(H.Bank.GetValueOrDefault("coins"))} in the bank."));
        Can("Use", () => { if (Jobs.List.FirstOrDefault(j => j.In.Any(p => p.Item == id)) is { } job && Where(job) is { } at) { P.Lead(at); P.Put($"{i.Name}: good for {job.Skill}. The way there is on your map."); } else P.Put("Nothing interesting happens."); });
        if (n > 1) Can("Drop-All", () => P.Drop(id, n)); Can("Drop", () => P.Drop(id, 1)); Can("Examine", () => P.Put(Examine(id) + (Exchange.Bid(id) > 0 ? $" Worth {N(Exchange.Bid(id))}." : "")));
        return [.. all];
    }
    Spot? Where(Job j) { string id = j.Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7'); return P.Roads.Spots.Where(s => s.Kind == "job" && id.StartsWith(s.What)).MinBy(s => Vector3.DistanceSquared(s.At, P.Riding.At)); }

    // ---- worn

    static readonly (int X, int Y, string Icon, string Name)[] s_worn =
    [
        (77, 4, "head", "Head"), (36, 43, "cape", "Cape"), (77, 43, "neck", "Bell"), (118, 43, "ammo", "Quiver"), (21, 82, "weapon", "Weapon"), (77, 82, "body", "Body"), (133, 82, "flag", "Flag"), (77, 122, "frame", "Frame"), (21, 162, "wheels", "Wheels"), (77, 162, "drivetrain", "Drivetrain"), (133, 162, "pet", "Pet"),
    ];
    void Worn(int x, int y)
    {
        void Line(int a, int b, int w, int h) { C.Fill(x + a, y + b, w, h, 0x2A241B); C.Fill(x + a + (w > h ? 0 : 1), y + b + (w > h ? 1 : 0), w > h ? w : 1, w > h ? 1 : h, 0x5A4F40); }
        Line(94, 38, 3, 150); Line(54, 60, 80, 3); Line(38, 99, 110, 3); Line(38, 116, 3, 50); Line(150, 116, 3, 50); 
        int style = (int)H.Style;
        for (int i = 0; i < s_worn.Length; i++)
        {
            var (sx, sy, icon, name) = s_worn[i]; sx += x; sy += y; D.Raised(sx, sy, 36, 36, D.Over(sx, sy, 36, 36)); C.Fill(sx + 2, sy + 2, 32, 32, 0x3E3529, 110);
            Gear? g = i switch { 0 => H.Worn[style, (int)Slot.Helm], 4 => H.Worn[style, 0], 5 => H.Worn[style, (int)Slot.Body], 7 => H.Worn[0, (int)Slot.Frame], 8 => H.Worn[0, (int)Slot.Wheels], 9 => H.Worn[0, (int)Slot.Drivetrain], _ => null };
            string? look = i switch { 0 => H.Shown.GetValueOrDefault("hat"), 1 => H.Shown.GetValueOrDefault("cape"), 2 => H.Shown.GetValueOrDefault("bell"), 6 => H.Shown.GetValueOrDefault("flag"), 10 => H.Shown.GetValueOrDefault("pet"), _ => null };
            if (i == 3)
            {
                string? ammo = H.Style == Style.Melee ? null : Enumerable.Range(0, 8).Reverse().Select(t => (H.Style == Style.Ranged ? "arrow" : "rune") + t).FirstOrDefault(a => H.Has(a) > 0);
                if (ammo == null) { C.Mid(Art["slot_ammo"], sx, sy, 36, 36); D.Place(sx, sy, 36, 36, new Option(name)); } else { D.Thing(ammo, H.Has(ammo), sx, sy + 2, true); D.Place(sx, sy, 36, 36, new Option("Examine", Name(ammo), () => P.Put(Examine(ammo)))); }
                continue;
            }
            if (look != null && Art[look] != null) { C.Mid(Art[look], sx, sy, 36, 36); D.Place(sx, sy, 36, 36, new Option("Remove", Name(look), () => H.Show(look)), new Option("Examine", Name(look), () => P.Put(Examine(look)))); }
            else if (g is { } piece) { Piece(piece, sx, sy + 2); if (D.Place(sx, sy, 36, 36, new Option("Examine", piece.Name, () => P.Put($"{piece.Name}. Power {piece.Power:0}.")), new Option("Next best", "", () => { (_slot, Pane) = (piece.Slot, Pane.Stats); }))) D.Tip($"{piece.Name}\nPower {piece.Power:0}"); }
            else { C.Mid(Art["slot_" + icon], sx, sy, 36, 36); var slot = i switch { 0 => Slot.Helm, 5 => Slot.Body, 7 => Slot.Frame, 8 => Slot.Wheels, 9 => Slot.Drivetrain, _ => Slot.Weapon }; D.Place(sx, sy, 36, 36, new Option(name, "", () => { if (icon is "head" or "body" or "frame" or "wheels" or "drivetrain" or "weapon") (_slot, Pane) = (slot, Pane.Stats); })); }
        }
        (string Icon, string Name, Action Does)[] four = [("small_defence", "View equipment stats", () => Pane = Pane.Stats), ("map_shop", "View guide prices", () => Pane = Pane.Prices), ("skull", "View items kept on death", () => Pane = Pane.Death), ("slot_pet", "Call follower", () => P.Put(H.Shown.TryGetValue("pet", out var pet) ? $"{Name(pet)} comes running." : "You do not have a follower."))];
        for (int i = 0; i < 4; i++) { var (icon, name, does) = four[i]; int bx = x + 6 + i * 46; D.Raised(bx, y + 212, 40, 40, D.Over(bx, y + 212, 40, 40)); C.Mid(Art[icon], bx, y + 212, 40, 40); if (D.Place(bx, y + 212, 40, 40, new Option(name, "", does))) D.Tip(name); }
    }
    Slot _slot;

    // ---- prayer and magic

    void Prays(int x, int y)
    {
        int level = H[Skill.Prayer];
        for (int i = 0; i < Prayers.List.Length; i++)
        {
            var p = Prayers.List[i]; int px = x + 4 + i % 5 * 37, py = y + 6 + i / 5 * 38; bool may = level >= p.Level, on = H.Praying.Contains(p.Id); if (on) { C.Disc(px + 17, py + 17, 17, 0xC8B878, 150); C.Disc(px + 17, py + 17, 17, 0xF0E4A8, 200, 15.6f); }
            C.Mid(Art["prayer_" + p.Id + (may ? "" : "_off")], px, py, 34, 34); string id = p.Id;
            if (D.Place(px, py, 34, 34, new Option(on ? "Deactivate" : "Activate", p.Name, () => P.Pray(id)))) D.Tip($"Level {p.Level}\n{p.Name}\n{string.Join("\n", D.Plain.Break(p.Says, 170))}");
        }
        string left = $"{(int)MathF.Ceiling(H.PrayerLeft)} / {level}"; int w = D.Plain.Wide(left) + 20; C.Show(Art["small_prayer"], x + (190 - w) / 2, y + 240); D.Text(D.Plain, left, x + (190 - w) / 2 + 20, y + 241, Tint.Orange);
    }
    Spell? _spell;
    void Magic(int x, int y)
    {
        Spell? over = null;
        for (int i = 0; i < Spells.List.Length; i++)
        {
            var s = Spells.List[i]; int sx = x + 10 + i % 6 * 29, sy = y + 10 + i / 6 * 29; bool can = s.Kind == Casts.Strike ? H[Skill.Magic] >= s.Level : Spells.Lacks(H, s) == null;
            C.Mid(Art["spell_" + s.Id + (can ? "" : "_off")], sx, sy, 24, 24); bool chosen = _spell == s || s.Kind == Casts.Strike && H.Style == Style.Magic && H.Worn[2, 0]?.Tier == (int)s.Much; if (chosen) C.Edge(sx - 1, sy - 1, 26, 26, Tint.White);
            if (D.Place(sx, sy, 24, 24, new Option(s.Kind == Casts.Strike ? "Autocast" : "Cast", s.Name, () => { if (s.Kind is Casts.Alchemy or Casts.Superheat) { if (Spells.Lacks(H, s) is { } why) P.Put(why); else { Open(Tab.Inventory); _spell = s; } } else P.Cast(s); }, Tint.Green))) over = s;
        }
        if (over == null) { D.Middle(D.Small, "Spells: point at one.", x, y + 240, 190, Tint.Grey); return; }
        int ty = y + 128; D.Raised(x + 4, ty, 182, 128); D.Middle(D.Bold, $"Level {over.Level}: {over.Name}", x + 4, ty + 6, 182, Tint.Orange); D.Wrapped(D.Small, over.Says, x + 10, ty + 24, 170, 0xAF6A1A, true, true, 12);
        if (over.Costs.Length > 0) for (int i = 0, wide = 182 / over.Costs.Length; i < over.Costs.Length; i++) { var (rune, n) = over.Costs[i]; int rx = x + 4 + i * wide + (wide - 36) / 2, have = H.Has(rune); C.Show(Art[rune], rx, ty + 76); D.Middle(D.Small, $"{(have > 9999 ? "*" : have)}/{n}", x + 4 + i * wide, ty + 110, wide, have >= n ? Tint.Green : Tint.Red); }
    }

    // ---- the bottom row

    void Title(string s, int x, int y) => D.Middle(D.Bold, s, x, y + 7, 190, Tint.Orange);
    void Company(int x, int y)
    {
        Title("Company", x, y); var r = P.Routes; D.Sunk(x + 2, y + 26, 186, 178); int ly = y + 31;
        void Say(string who, string far, bool there) { D.Text(D.Plain, who, x + 7, ly, Tint.White); D.Right(D.Small, far, x + 183, ly + 2, there ? Tint.Green : Tint.Red); ly += 16; }
        if (r.Now == RouteRide.Stage.On && r.Clean)
        {
            void Gap(string who, float? s) { if (s is { } g) Say(who, g >= 0 ? $"{g:0} s behind you" : $"{-g:0} s ahead", g >= 0); }
            Gap(r.PacerName, r.Lead(r.Pacer)); Gap("Your best", r.Lead(r.Mine));
            ly += 6; D.Wrapped(D.Small, "Colin rides as fast as you should. Your best is you, on a better day.", x + 8, ly, 172, Tint.Grey, true, false, 13);
        }
        else
        {
            if (H.Shown.TryGetValue("pet", out var pet)) Say(Name(pet), "World 1", true);
            foreach (var route in r.All.Where(a => r.Book.Of(r.Lay(a), P.Now.Gait()) != null).Take(5)) Say($"You, {route.Name}", RouteRide.Time(r.Book.Of(r.Lay(route), P.Now.Gait())!.Seconds), false);
            ly += 4; D.Wrapped(D.Small, "On a route you are never alone: somebody rides at the pace that suits you, and so does your own ghost, once you have finished one.", x + 8, ly, 172, Tint.Grey, true, false, 13);
        }
        D.Button(x + 2, y + 210, 186, 22, "Find a route to ride", false, "Open", "Routes", P.Menu.Open); if (r.Now != RouteRide.Stage.None) D.Button(x + 2, y + 235, 186, 22, "Leave this route", false, "Leave", r.Track!.Route.Name, r.Leave);
    }
    void People(int x, int y)
    {
        Title("People", x, y); var at = P.Riding.At; HashSet<string> asks = [.. G.Journal.Offers.Select(q => q.Giver), .. G.Journal.Leading.Select(r => r.Item2.What)];
        Names(5, x, y + 26, 208, [.. P.Roads.Spots.Where(s => s.Kind is "talk" or "contract").GroupBy(s => s.What).Select(g => g.MinBy(s => Vector3.DistanceSquared(s.At, at))!).OrderByDescending(s => asks.Contains(s.What)).ThenBy(s => Vector3.DistanceSquared(s.At, at))
            .Select(s => (Cap(s.What), asks.Contains(s.What) ? Tint.Yellow : Tint.White, new Option[] { new("Lead me to", Cap(s.What), () => P.Lead(s), Tint.Person) }, (string?)$"{Vector3.Distance(s.At, at):0} m"))]);
        D.Middle(D.Small, P.Wish != null ? "Riding to: " + Cap(P.Wish.What == "" ? P.Wish.Say : P.Wish.What) : "Yellow: has something for you", x, y + 238, 190, Tint.Orange); if (P.Wish != null) D.Place(x, y + 236, 190, 18, new Option("Forget", "the way", () => P.Lead((Spot?)null)));
    }
    void Self(int x, int y)
    {
        Title(H.Name, x, y); var b = P.Bike; int ly = y + 28;
        void Number(string name, string value, Action<int> by) { D.Raised(x + 4, ly, 182, 28); D.Text(D.Plain, name, x + 10, ly + 8, Tint.Orange); D.Right(D.Plain, value, x + 138, ly + 8, Tint.White); Step(x + 144, "button_minus", "Less", -1); Step(x + 164, "button_plus", "More", 1); ly += 31; void Step(int bx, string icon, string verb, int d) { C.Show(Art[icon], bx, ly + 6); D.Place(bx, ly + 6, 16, 16, new Option(verb, name, () => { by(d); Changed?.Invoke(); })); } }
        Number("Weight", $"{b.Rider.Kilograms:0} kg", d => b.Rider = b.Rider with { Kilograms = Math.Clamp(MathF.Round(b.Rider.Kilograms) + d, 30, 200) });
        Number("One hour", $"{b.Rider.FtpInUse:0} watts", d => b.Rider = b.Rider with { Ftp = Math.Clamp(MathF.Round(b.Rider.FtpInUse / 5) * 5 + d * 5, 50, 500) });
        int me = Array.IndexOf(Guise.All, _wants.Who); void Be(int by) { _wants.Be(Guise.All[(me + by + Guise.All.Length) % Guise.All.Length]); Changed?.Invoke(); }
        if (Guise.All.Length > 1) { D.Raised(x + 4, ly, 182, 20); D.Middle(D.Small, _wants.Who.Name, x + 24, ly + 5, 142, Tint.White); C.Show(Art["button_minus"], x + 6, ly + 2); D.Place(x + 6, ly + 2, 16, 16, new Option("Before", "who you are", () => Be(-1))); C.Show(Art["button_plus"], x + 167, ly + 2); D.Place(x + 167, ly + 2, 16, 16, new Option("Next", "who you are", () => Be(1))); }
        ly += 23; D.Sunk(x + 4, ly, 182, 62); D.Text(D.Small, P.Now.OnFoot ? "Camera" : "Devices (click for more)", x + 10, ly + 4, Tint.Orange); var there = b.Devices;
        if (there.Length == 0) D.Wrapped(D.Small, P.Now.OnFoot ? "You run on your own two feet." : "None. You ride with the keyboard. The first page finds trainers.", x + 10, ly + 18, 170, Tint.White, true, false, 13);
        for (int i = 0; i < Math.Min(3, there.Length); i++) { D.Text(D.Small, there[i].Name, x + 10, ly + 18 + i * 14, there[i].Stage == DeviceStage.Ready ? Tint.Green : Tint.Yellow); D.Right(D.Small, there[i].Stage == DeviceStage.Ready ? "ready" : there[i].Words, x + 182, ly + 18 + i * 14, Tint.Grey); }
        if (!P.Now.OnFoot && D.Place(x + 4, ly, 182, 62, new Option("Open", "Trainer", () => { Pane = Pane.Trainer; }))) { C.Edge(x + 4, ly, 182, 62, Tint.Orange); D.Tip("How it feels, calibration, and a check\nthat it does what the game asks."); }
        ly += 68; var form = P.Training.Records.FormOn(DateTime.Today); int weeks = P.Training.Records.WeeksInARow(DateTime.Today); var best = P.Training.Records.Best();
        if (D.Place(x + 4, ly - 3, 182, y + 246 - ly, new Option("Open", "Statistics", () => AllStatistics(2)))) D.Tip("All statistics (T)");
        void Fact(string name, string value) { D.Text(D.Small, name, x + 8, ly, Tint.Orange); D.Right(D.Small, value, x + 183, ly, Tint.Green); ly += 14; }
        if (P.ByKeys) Fact("Keyboard pays", $"{Play.Keyed * 100:0}%"); Fact("Today", $"{G.Session.Seconds / 60:0} min"); Fact("Form", P.Training.Records.Rides.Count == 0 ? "first ride" : form.Freshness < -20 ? "tired" : form.Freshness > 8 ? "fresh" : "in training"); if (weeks > 1) Fact("In a row", $"{weeks} weeks");
        foreach (var (s, n) in new[] { (5, "5 seconds"), (300, "5 minutes"), (1200, "20 minutes") }) if (best[Array.IndexOf(Records.Spans, s)] is > 0 and var w && ly < y + 246) Fact("Best " + n, $"{w:0} watts");
    }
    void Logout(int x, int y)
    {
        Title("RS Rider", x, y); D.Wrapped(D.Plain, "Your ride and your things are kept all by themselves. When you leave, the city stops until you are back. They hate that.", x + 14, y + 40, 162, Tint.White, true, true);
        D.Raised(x + 23, y + 190, 144, 36, D.Over(x + 23, y + 190, 144, 36)); C.Fill(x + 25, y + 192, 140, 32, 0x8A1E10, 130); D.Middle(D.Plain, "Click here to logout", x + 23, y + 201, 144, D.Over(x + 23, y + 190, 144, 36) ? Tint.White : Tint.Yellow); D.Place(x + 23, y + 190, 144, 36, new Option("Logout", "", () => Leaves?.Invoke()));
    }
    void Settings(int x, int y)
    {
        Title("Settings", x, y); D.Raised(x + 6, y + 28, 178, 36); C.Mid(Art[_wants.Volume > 0 ? "sound_on" : "sound_off"], x + 8, y + 28, 30, 36); D.Place(x + 8, y + 28, 30, 36, new Option(_wants.Volume > 0 ? "Mute" : "Unmute", "Sound", () => { _wants.Volume = _wants.Volume > 0 ? 0 : 1; Changed?.Invoke(); }));
        C.Fill(x + 46, y + 45, 128, 3, 0x23201B); int at = (int)(_wants.Volume * 5 + 0.5f); for (int i = 0; i <= 5; i++) { int n = i, bx = x + 42 + i * 24; D.Raised(bx, y + 38, 10, 16, i == at); if (i == at) C.Fill(bx + 2, y + 40, 6, 12, Tint.Orange); D.Place(bx - 6, y + 32, 22, 28, new Option("Volume", $"{i * 20}%", () => { _wants.Volume = n / 5f; Changed?.Invoke(); })); }
        D.Text(D.Plain, "Difficulty of everything", x + 8, y + 69, Tint.Orange);
        for (int i = 0; i < 4; i++) { var g = Grade.All[i]; bool on = _wants.Level == g.Is; Knob(x + 5 + i * 45, y + 84, 44, 22, on); D.Middle(D.Small, g.Name, x + 5 + i * 45, y + 89, 44, on ? Tint.White : Tint.Orange); if (D.Place(x + 5 + i * 45, y + 84, 44, 22, new Option("Select", g.Name, () => Choose(g)))) D.Tip(Pays(g)); }
        D.Middle(D.Small, Pays(G.Grade, true), x, y + 108, 190, 0xD8D0B0);
        D.Text(D.Plain, "Size of all this", x + 8, y + 122, Tint.Orange); string[] sizes = ["Small", "Normal", "Large"];
        for (int i = 0; i < 3; i++) { int n = i; bool on = _wants.Size == i; Knob(x + 6 + i * 60, y + 138, 58, 22, on); D.Middle(D.Small, sizes[i], x + 6 + i * 60, y + 143, 58, on ? Tint.White : Tint.Orange); D.Place(x + 6 + i * 60, y + 138, 58, 22, new Option("Select", sizes[n], () => { _wants.Size = n; Changed?.Invoke(); })); }
        bool all = D.Place(x + 6, y + 174, 178, 44, new Option("Open", "all options", () => AllOptions())); D.Raised(x + 6, y + 174, 178, 44, all); C.Mid(Art["tab_settings"], x + 8, y + 174, 36, 44); D.Text(D.Bold, "All options", x + 52, y + 190, all ? Tint.White : Tint.Orange);
        D.Middle(D.Small, "Bike, game, picture, sound, help", x, y + 224, 190, 0xD8D0B0);
    }
    void Choose(Grade g) { _wants.Level = g.Is; G.Grade = g; Changed?.Invoke(); P.Put($"Difficulty: {g.Name}. {Pays(g, true)}."); }
    /// <summary>What a difficulty asks and gives, against Easy.</summary>
    static string Pays(Grade g, bool brief = false) => (brief ? "" : $"{g.Says}\nAsks for {g.Asks * 100:0}% of the full power.\n") + (g.More == 0 ? "Normal experience and drops" : $"+{g.More * 100:0}% XP and coins, rare drops x{g.Finds:0.##}") + (brief || g.Superior == 0 ? "" : $"\nOne foe in {1 / g.Superior:0} is a superior one with\nbetter drops, and bosses leave more.");
    static readonly string[] s_emotes = ["yes", "no", "bow", "angry", "think", "wave", "shrug", "cheer", "beckon", "laugh", "jump", "yawn", "dance", "clap", "cry", "salute", "bell", "wheelie"];
    void Emotes(int x, int y)
    {
        int rows = (s_emotes.Length + 3) / 4, from = D.Scroll("emotes", ref _lists[6], x + 2, y + 4, 186, 252, rows * 50 + 6); C.Clip(x + 2, y + 4, 170, 252);
        for (int i = 0; i < s_emotes.Length; i++) { string e = s_emotes[i]; int ex = x + 6 + i % 4 * 42, ey = y + 8 + i / 4 * 50 - from; C.Mid(Art["emote_" + e], ex, ey, 40, 46); if (D.Row(ex, ey, 40, 46, y + 4, y + 256, new Option(Cap(e), "", () => { Emote?.Invoke(e); P.Put($"*{H.Name} {(e is "yes" or "no" ? $"says {e} to the road" : e is "bell" ? "rings the bell" : e is "angry" ? "shakes a fist" : e.EndsWith('y') ? e[..^1] + "ies" : e.EndsWith("ch") ? e + "es" : e + "s")}*", Channel.Public); }))) C.Edge(ex, ey, 40, 46, 0x7D705C); }
        C.Clip(IX, IY, 190, 261);
    }
    void Workouts(int x, int y)
    {
        Title("Workouts", x, y); var t = P.Training; var today = t.Today;
        Names(7, x, y + 26, 204, [.. t.All.Select((w, i) => (w.Name, w == t.Run?.Workout ? Tint.White : w == today ? Tint.Yellow : Tint.Orange, new Option[] { new("View", w.Name, () => { (_workout, Pane, _scroll) = (i, Pane.Workout, 0); }), new("Start", w.Name, () => t.Begin(w)) }, (string?)$"{w.Seconds / 60:0} min"))]);
        if (t.Run != null) D.Button(x + 2, y + 234, 186, 22, "Stop " + t.Run.Workout.Name, false, "Stop", t.Run.Workout.Name, t.Leave); else D.Middle(D.Small, "Yellow: today's idea for you", x, y + 240, 190, Tint.Yellow);
    }
    int _workout;

    /// <summary>All the music, green once it was heard where it belongs and red until then; yellow is what the player brought.</summary>
    public Jukebox? Music;
    void MusicPlayer(int x, int y)
    {
        Title("Music Player", x, y); var m = Music; var all = m?.All ?? [];
        if (all.Count == 0) { int ty = y + 40; foreach (string l in D.Plain.Break("There is no music here yet. Put .ogg or .mp3 files into " + Jukebox.Folder.Replace("\\", "\\ ").Replace("/", "/ ") + " and start the game again.", 176)) { D.Text(D.Plain, l, x + 8, ty, Tint.Orange); ty += 15; } return; }
        D.Middle(D.Small, "PLAYING", x, y + 25, 190, Tint.Yellow); D.Middle(D.Plain, D.Plain.Break(m!.Now?.Name ?? "Nothing", 180)[0], x, y + 36, 190, Tint.Green);
        Names(8, x, y + 54, 158, [.. all.Select(t => (t.Name, t == m.Now ? Tint.White : !m.Unlocked(t) ? 0xE03020 : t.Own ? Tint.Yellow : Tint.Green, m.Unlocked(t) ? new Option[] { new("Play", t.Name, () => m.Pick(t)) } : [new("Unlock hint", t.Name, () => P.Put($"{t.Name}: {(t.Hint == "" ? "heard somewhere out there." : t.Hint)}"))], (string?)null))]);
        var ways = Enum.GetValues<Jukebox.Way>(); for (int i = 0; i < ways.Length; i++) { var w = ways[i]; D.Button(x + 2 + i * 63, y + 216, 60, 20, w.ToString(), m.How == w, "Select", w.ToString(), () => m.How = w); }
        D.Middle(D.Small, $"{all.Count(m.Unlocked)} / {all.Count} unlocked", x, y + 243, 190, Tint.Yellow);
    }

    void Deposit(string id, int n) { n = Math.Min(n, H.Bag.GetValueOrDefault(id)); if (n <= 0) return; if (Items.Of(id).Kind == Kind.Load) { P.Put("No bank takes planks. They have been asked."); return; } Hero.Add(H.Bag, id, -n); if (Items.Of(id).Kind == Kind.Loot) { int coins = Items.Of(id).Value * n; Hero.Add(H.Bank, "coins", coins); P.Put($"The bank sells it on for you: {N(coins)} coins.", Channel.Trade); } else Hero.Add(H.Bank, id, n); }
    void Withdraw(string id, int n)
    {
        n = Math.Min(n, H.Bank.GetValueOrDefault(id)); float each = Items.Of(id).Weight; if (each > 0) n = Math.Min(n, (int)((H.Room - H.Load) / each + 0.001f)); if (n <= 0) { P.Put("You can't carry any more. The bike has opinions about weight."); return; }
        Hero.Add(H.Bank, id, -n); Hero.Add(H.Bag, id, n);
    }
    void Sell(string id, int n) { n = Math.Min(n, H.Has(id)); if (n > 0 && Exchange.Sell(H, id, n)) P.Put($"Sold {N(n)} x {Name(id)} for {N((double)Exchange.Bid(id) * n)} coins.", Channel.Trade); }
}
