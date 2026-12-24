using System.Numerics;
using Rider.Bike.Training;
using Rider.Rules;
using Aim = Rider.Rules.Aim;

namespace Rider.Game.Old;

/// <summary>The windows in the middle: bank, Exchange, skill guides, journals, routes, the world map.</summary>
sealed partial class OldScreen
{
    const int PaneW = 488, PaneH = 330; int WX => Math.Max(W < 880 ? 4 : 142, (W - PaneW) / 2 > ChatW - PaneW / 2 && W >= 1200 ? (W - PaneW) / 2 : (W - PanelW - PaneW) / 2); 
    /// <summary>Below the bar that says how hard to push: a window never hides it.</summary>
    int WY => Math.Min(Tall - PaneH - 24, !P.Need.Must ? 48 : G.Fight != null ? 208 : 160);
    void Panes()
    {
        int x = WX, y = WY;
        switch (Pane)
        {
            case Pane.Bank: Bank(x, y); break; case Pane.Shop: Shop(x, y); break; case Pane.Guide: Guide(x, y); break; case Pane.Journal: Journal1(x, y); break; case Pane.Diary: DiaryPage(x, y); break; case Pane.Log: Collection(x, y); break;
            case Pane.Stats: Stats(x, y); break; case Pane.Death: Kept(x, y); break; case Pane.Prices: Worth(x, y); break; case Pane.Routes: Routes1(x, y); break; case Pane.Bounties: Deals(x, y); break; case Pane.Map: Map(); break; case Pane.Times: Times(x, y); break; case Pane.Trip: Plan1(x, y); break; case Pane.Workout: Plan(x, y); break; case Pane.Lamp: Wish(x, y); break;
            case Pane.Trainer: Trainer((W - AllW) / 2, Math.Clamp(y, 0, Tall - AllH - 8)); break; case Pane.Options: All((W - AllW) / 2, Math.Clamp(y, 0, Tall - AllH - 8)); break; case Pane.Loot: Loot(x, y); break; case Pane.Next: Next1((W - AllW) / 2, Math.Clamp(y, 0, Tall - AllH - 8)); break;
            case Pane.Own: PaintSheet((W - AllW) / 2, Math.Clamp(y, 0, Tall - AllH - 8)); break;
            case Pane.Try: TryPage((W - AllW) / 2, Math.Clamp(y, 0, Tall - AllH - 8)); break;
            case Pane.Statistics: StatisticsPage(); break; case Pane.Summary: SummaryPage(); break;
        }
        C.Whole();
    }
    /// <summary>Shuts the window. Whatever was opened from the options goes back to them.</summary>
    void Shut() { if (Pane == Pane.Test && TestStays()) return; if (Pane == Pane.Statistics && _ride != null) { _ride = null; _stands = true; return; } if (Pane == Pane.Next) P.Sheet = false; (Pane, _fromAll) = (_fromAll && Pane is Pane.Trainer or Pane.Try or Pane.Test or Pane.Own ? Pane.Options : Pane.None, false); D.Forget(); }
    /// <summary>A paper to read: parchment with rolled edges.</summary>
    void Paper(int x, int y, int w, int h, Action shut)
    {
        D.Only(); D.Cover(x, y, w, h); D.PaperGround(x + 8, y, w - 16, h); C.Edge(x + 8, y, w - 16, h, 0x3A2C16);
        for (int i = 0; i < 10; i++) { int c = 0x7A6238 + (i < 5 ? i : 9 - i) * 0x141210; C.Fill(x + i, y + 4, 1, h - 8, c); C.Fill(x + w - 10 + i, y + 4, 1, h - 8, c); } C.Edge(x, y + 3, 10, h - 6, 0x3A2C16); C.Edge(x + w - 10, y + 3, 10, h - 6, 0x3A2C16);
        bool on = D.Place(x + w - 36, y + 8, 21, 21, new Option("Close", "", shut)); C.Show(Art[on ? "close_lit" : "close"], x + w - 36, y + 8);
    }

    // ---- bank and Exchange

    int _bankTab; static readonly (string Name, string Icon, Func<Item, bool> Holds)[] s_bank =
    [
        ("everything", "", _ => true), ("materials", "ore1", i => i.Kind == Kind.Raw), ("made things", "bar1", i => i.Kind is Kind.Made or Kind.Load or Kind.Ammo), ("food and drink", "food1", i => i.Kind is Kind.Food or Kind.Potion), ("runes and seeds", "rune0", i => i.Kind is Kind.Rune or Kind.Seed or Kind.Token or Kind.Find), ("looks", "hat_crown", i => i.Kind == Kind.Look),
    ];
    void Bank(int x, int y)
    {
        var all = H.Bank.Where(b => s_bank[_bankTab].Holds(Items.Of(b.Key))).OrderByDescending(b => b.Key == "coins").ThenBy(b => Items.Of(b.Key).Kind).ThenBy(b => b.Key.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7')).ThenBy(b => b.Key).ToArray(); double worth = H.Bank.Sum(b => b.Key == "coins" ? b.Value : (double)Exchange.Bid(b.Key) * b.Value);
        D.Window(x, y, PaneW, PaneH, $"The Bank of Varrock <ffffff>({N(worth)} gp)</>", Shut);
        for (int i = 0; i < s_bank.Length; i++) { int n = i, tx = x + 46 + i * 44; bool on = i == _bankTab; D.Raised(tx, y + 36, 41, 38, D.Over(tx, y + 36, 41, 38)); if (on) C.Fill(tx + 2, y + 38, 37, 36, 0x6A5C48); if (i == 0) D.Middle(D.Bold, "All", tx, y + 48, 41, Tint.Orange); else C.Mid(Art[s_bank[i].Icon], tx, y + 36, 41, 38); D.Place(tx, y + 36, 41, 38, new Option("View", s_bank[i].Name, () => (_bankTab, _scroll) = (n, 0))); }
        int top = y + 78, h = 200; D.Sunk(x + 9, top, PaneW - 18, h); int rows = (all.Length + 7) / 8; D.Scroll("bank", ref _scroll, x + 11, top + 2, PaneW - 22, h - 4, rows * 38 + 6); C.Clip(x + 11, top + 2, PaneW - 40, h - 4);
        for (int i = 0; i < all.Length; i++)
        {
            int ix = x + 38 + i % 8 * 50, iy = top + 6 + i / 8 * 38 - _scroll; if (iy < top - 34 || iy > top + h) continue; var (id, n) = (all[i].Key, all[i].Value); D.Thing(id, n, ix, iy, Stacks(id) || n > 1);
            Option Take(string verb, int m) => new(verb, Name(id), () => Withdraw(id, m)); List<Option> does = [Take("Withdraw-1", 1)]; if (n >= 5) does.Add(Take("Withdraw-5", 5)); if (n >= 10) does.Add(Take("Withdraw-10", 10)); does.Add(Take("Withdraw-All", n)); if (n > 1) does.Add(Take("Withdraw-All-but-1", n - 1)); if (Items.Of(id).Kind == Kind.Look) does.Insert(0, new("Wear", Name(id), () => H.Show(id))); does.Add(new("Examine", Name(id), () => P.Put(Examine(id))));
            D.Row(ix, iy, 36, 32, top + 2, top + h - 2, [.. does]);
        }
        C.Whole(); D.Text(D.Plain, $"{all.Length} kinds", x + 14, y + 290, Tint.Orange); D.Text(D.Plain, $"Bags: {H.Load:0.0} of {H.Room:0} kg", x + 14, y + 304, Tint.Orange);
        D.Button(x + 214, y + 286, 126, 32, "Deposit inventory", false, "Deposit", "inventory", () => { foreach (var (id, n) in H.Bag.ToArray()) Deposit(id, n); }); D.Button(x + 346, y + 286, 126, 32, "Pack food", false, "Withdraw", "food", () => G.Pack());
    }

    int _shopTab; static readonly string[] s_shops = ["Goods", "Gear", "Looks"];
    void Shop(int x, int y)
    {
        D.Window(x, y, PaneW, PaneH, "Grand Exchange", Shut); for (int i = 0; i < 3; i++) { int n = i; D.Button(x + 14 + i * 92, y + 36, 88, 22, s_shops[i], _shopTab == i, "View", s_shops[i], () => (_shopTab, _scroll) = (n, 0)); }
        D.Right(D.Bold, $"{N(H.Has("coins"))} coins", x + PaneW - 16, y + 42, Tint.Yellow); int top = y + 64, h = 224; D.Sunk(x + 9, top, PaneW - 18, h);
        if (_shopTab == 1)
        {
            var gear = Enumerable.Range(0, 3).SelectMany(s => new[] { Slot.Weapon, Slot.Body, Slot.Helm }.SelectMany(slot => Enumerable.Range(0, Tiers.All.Length).Select(t => new Gear(slot, t, (Style)s)))).Concat(new[] { Slot.Frame, Slot.Wheels, Slot.Drivetrain }.SelectMany(slot => Enumerable.Range(0, Tiers.All.Length).Select(t => new Gear(slot, t)))).Where(g => Exchange.Offers(H, g)).OrderByDescending(g => g.Power).ToArray();
            D.Scroll("shop", ref _scroll, x + 11, top + 2, PaneW - 22, h - 4, gear.Length * 36 + 6); C.Clip(x + 11, top + 2, PaneW - 40, h - 4); if (gear.Length == 0) D.Middle(D.Plain, "Nothing here that you could wear and don't have.", x, top + 90, PaneW - 20, Tint.Orange);
            for (int i = 0; i < gear.Length; i++) { int ly = top + 4 + i * 36 - _scroll; if (ly < top - 36 || ly > top + h) continue; var g = gear[i]; int ask = Exchange.Ask(H, g); bool may = Exchange.Left(H, g), on = D.Row(x + 12, ly, PaneW - 42, 34, top + 2, top + h - 2, new Option("Buy", g.Name, () => { if (Exchange.Buy(H, g)) { P.Put($"You buy a {Low(g.Name)}.", Channel.Trade); P.Keep(); } else P.Put(H.Has("coins") < Exchange.Ask(H, g) ? "You don't have enough coins." : "One piece of gear in four hours of riding. House rules.", Channel.Trade); })); if (on) C.Fill(x + 12, ly, PaneW - 42, 34, 0x6A5C48, 120); Piece(g, x + 20, ly + 1); D.Text(D.Plain, g.Name, x + 66, ly + 4, Tint.Orange); D.Text(D.Small, $"Power {g.Power:0}, you have {H.Worn[g.Slot >= Slot.Frame ? 0 : (int)g.Style, (int)g.Slot]?.Power ?? 0:0}", x + 66, ly + 18, Tint.White); D.Right(D.Plain, N(ask) + " coins", x + PaneW - 40, ly + 11, may ? Tint.Green : Tint.Red); }
        }
        else
        {
            var goods = Items.All.Keys.Where(i => Exchange.Offers(H, i) && Items.Of(i).Kind == Kind.Look == (_shopTab == 2)).OrderBy(i => Items.Of(i).Kind).ThenBy(i => i).ToArray(); D.Scroll("shop", ref _scroll, x + 11, top + 2, PaneW - 22, h - 4, (goods.Length + 7) / 8 * 47 + 6); C.Clip(x + 11, top + 2, PaneW - 40, h - 4); if (goods.Length == 0) D.Middle(D.Plain, "You own everything they have. Congratulations?", x, top + 90, PaneW - 20, Tint.Orange);
            for (int i = 0; i < goods.Length; i++)
            {
                int ix = x + 38 + i % 8 * 50, iy = top + 6 + i / 8 * 47 - _scroll; if (iy < top - 44 || iy > top + h) continue; string id = goods[i]; int left = Exchange.Left(H, id), ask = Exchange.Ask(id); D.Thing(id, 1, ix, iy, false, 255, left > 0 ? 255 : 110); D.Middle(D.Small, D_Pile(ask), ix - 6, iy + 32, 48, left > 0 ? Tint.Yellow : Tint.Red);
                Option Buy(int m) => new("Buy-" + m, Name(id), () => { int n = Math.Min(m, Exchange.Left(H, id)); if (n > 0 && Exchange.Buy(H, id, n)) P.Put($"Bought {N(n)} x {Name(id)} for {N((double)ask * n)} coins. It waits in your bank.", Channel.Trade); else P.Put(H.Has("coins") < ask ? "You don't have enough coins." : "That was all they'd sell you for now.", Channel.Trade); });
                if (D.Row(ix, iy, 36, 44, top + 2, top + h - 2, new Option("Value", Name(id), () => P.Put($"{Name(id)}: {N(ask)} coins. {left} left for you.", Channel.Trade)), Buy(1), Buy(5), Buy(10), Buy(50), new Option("Examine", Name(id), () => P.Put(Examine(id))))) D.Tip($"{Name(id)}\n{N(ask)} coins, {left} left");
            }
        }
        C.Whole(); D.Middle(D.Small, "Bought things go to your bank. Open the bags to sell: right-click a thing there.", x, y + 298, PaneW, Tint.Orange);
        static string D_Pile(int n) => n >= 100_000 ? n / 1000 + "K" : n.ToString("N0");
    }

    // ---- skill guide

    void Guide(int x, int y)
    {
        var s = _skill; int level = H[s]; D.Window(x, y, PaneW, PaneH, $"{s}", Shut); C.Show(Art[Big1(s)], x + 12, y + 5); D.Text(D.Plain, $"Level {level}", x + 44, y + 11, Tint.Yellow);
        int bx = x + PaneW - 128, by = y + 36; D.Text(D.Bold, "Skills", bx, by, Tint.Orange); for (int i = 0; i < Order.Length; i++) { var k = Order[i]; int px = bx + i % 4 * 28, py = by + 18 + i / 4 * 28; D.Raised(px, py, 27, 27, D.Over(px, py, 27, 27)); if (k == s) C.Fill(px + 2, py + 2, 23, 23, 0x8A2418, 200); C.Mid(Art[Small1(k)], px, py, 27, 27); D.Place(px, py, 27, 27, new Option("View", $"{k}", () => (_skill, _scroll) = (k, 0))); }
        // the numbers a level moves, now and at the next one
        var rows = Unlocks.Numbers(H, s); int ny = by + 194; D.Text(D.Small, "Effect", bx, ny, Tint.Orange); D.Right(D.Small, "now, next", x + PaneW - 14, ny, Tint.Orange); foreach (var (named, now, next) in rows.Take(5)) { ny += 14; string name = named.StartsWith("Points a minute") ? "XP a minute" : named.StartsWith("Hours of it") ? "Hours to pet" : named; string v = next == "" || next == now ? now : $"{now}, {next}"; D.Right(D.Small, v, x + PaneW - 14, ny, Tint.White); string cut = name; while (D.Small.Wide(cut) > 108 - D.Small.Wide(v) && cut.Length > 3) cut = cut[..^1]; D.Text(D.Small, cut == name ? name : cut.TrimEnd() + ".", bx, ny, 0xC8B898); }
        int top = y + 36, h = PaneH - 46, w = PaneW - 148; D.Sunk(x + 9, top, w, h); List<(int Level, string Text)> all = []; for (int l = 1; l <= Levels.Most; l++) foreach (string t in Unlocks.At(s, l)) all.Add((l, t));
        D.Button(x + 11, top, (w - 4) / 2, 22, "Perks", _perks, "View", "perks", () => (_perks, _scroll) = (true, 0)); D.Button(x + 11 + (w - 4) / 2, top, (w - 4) / 2, 22, "Every level", !_perks, "View", "every level", () => (_perks, _scroll, _guide) = (false, 0, null)); top += 24; h -= 24;
        if (_perks) { Ladder(s, level, x + 11, top, w - 4, h); return; }
        List<(int Level, string[] Lines)> lines = [.. all.Select(a => (a.Level, D.Plain.Break(a.Text, w - 66).ToArray()))]; int high = lines.Sum(l => l.Lines.Length * 14 + 8) + 4;
        if (_scroll == 0 && _guide != s) { int at = 0; foreach (var l in lines) { if (l.Level > level) break; at += l.Lines.Length * 14 + 8; } _scroll = Math.Max(0, at - 80); } _guide = s;
        D.Scroll("guide", ref _scroll, x + 11, top + 2, w - 4, h - 4, high); C.Clip(x + 11, top + 2, w - 22, h - 4); int ly = top + 4 - _scroll;
        foreach (var (l, t) in lines) { int lh = t.Length * 14 + 8; if (ly > top - lh && ly < top + h) { bool has = level >= l; D.Middle(D.Bold, l.ToString(), x + 12, ly + (lh - 14) / 2, 30, has ? Tint.Yellow : 0x8A7A60); for (int i = 0; i < t.Length; i++) D.Text(D.Plain, t[i], x + 48, ly + 3 + i * 14, has ? Tint.Orange : 0x8A7A60); D.Thin(x + 12, ly + lh - 2, w - 26); } ly += lh; }
        if (D.Walks) D.Place(x + 11, top + h - 20, w - 22, 18, new Option("Scroll", "", () => _scroll += 120));
    }
    Skill? _guide; bool _perks = true;
    /// <summary>The six perks of a skill, one above the other: what is had, what comes next and how far it is.</summary>
    void Ladder(Skill s, int level, int x, int y, int w, int h)
    {
        var next = Perks.Next(H, s); int each = (h - 4) / 6;
        for (int i = 0; i < Perks.Of(s).Count; i++)
        {
            var p = Perks.Of(s)[i]; int ly = y + 1 + i * each; bool has = level >= p.Level, now = p == next; C.Fill(x + 1, ly, w - 2, each - 2, has ? 0x5A4A28 : now ? 0x4A4030 : 0x2E2820, 170); if (now) C.Edge(x + 1, ly, w - 2, each - 2, 0x9A8250);
            D.Middle(D.Bold, p.Level.ToString(), x + 2, ly + 6, 28, has ? Tint.Yellow : 0x9A8A70); D.Text(D.Bold, p.Name, x + 34, ly + 3, has ? Tint.Orange : now ? Tint.White : 0x9A8A70);
            var lines = D.Plain.Break(p.Says, w - 42).ToArray(); for (int k = 0; k < Math.Min(2, lines.Length); k++) D.Text(D.Plain, lines[k], x + 34, ly + 17 + k * 12, has ? Tint.White : now ? Tint.Yellow : 0x8A7A60);
            if (now) { double from = Levels.Total(i == 0 ? 1 : Perks.At[i - 1]), to = Levels.Total(p.Level); D.Bar(x + 30, ly + each - 6, w - 36, 3, (float)Math.Clamp((H.Points[(int)s] - from) / (to - from), 0, 1), 0x2F9A2F, 0x3A1A14); }
        }
    }

    int _lamp; Skill? _lampFor;
    /// <summary>What a lamp asks of whoever rubs it.</summary>
    void Wish(int x, int y)
    {
        if (H.Lamps[_lamp] == 0) { Shut(); return; } D.Window(x, y, PaneW, PaneH, Lamps.Names[_lamp], Shut); D.Middle(D.Bold, "Choose the skill you wish to be advanced!", x, y + 40, PaneW, Tint.Orange);
        for (int i = 0; i < Order.Length; i++) { var s = Order[i]; int bx = x + 22 + i % 6 * 75, by = y + 62 + i / 6 * 50; bool may = H[s] < Levels.Most, on = D.Place(bx, by, 69, 44, new Option("Advance", $"{s}", () => { if (may) _lampFor = s; })); D.Raised(bx, by, 69, 44, on); if (_lampFor == s) C.Fill(bx + 2, by + 2, 65, 40, 0x8A1E10, 170); C.Mid(Art[Big1(s)], bx + 4, by, 28, 44, 255, may ? 255 : 90); D.Text(D.Plain, H[s].ToString(), bx + 40, by + 15, Tint.Yellow); if (on) D.Tip($"{s}\n{N(Lamps.Points(H, _lamp, s))} XP"); }
        D.Button(x + 114, y + 288, 260, 30, _lampFor is { } f ? $"Confirm: {f}, {N(Lamps.Points(H, _lamp, f))} XP" : "Confirm", false, "Confirm", "", () => { if (_lampFor is { } s && P.Rub(_lamp, s)) { _lampFor = null; Shut(); } }, D.Bold, _lampFor != null);
    }

    // ---- journals

    void Read(int x, int y, string title, List<(string Text, int Colour, bool Struck)> lines, int less = 0)
    {
        Paper(x, y, PaneW, PaneH, Shut); D.Middle(D.Large, title, x + 30, y + 14, PaneW - 60, Tint.Name, false); int top = y + 44, h = PaneH - 58 - less; List<(string, int, bool)> all = []; foreach (var (t, c, s) in lines) foreach (string l in D.Plain.Break(t, PaneW - 90)) all.Add((l, c, s));
        D.Scroll("paper", ref _scroll, x + 14, top, PaneW - 32, h, all.Count * 16 + 4); C.Clip(x + 14, top, PaneW - 50, h); for (int i = 0; i < all.Count; i++) { int ly = top + 2 + i * 16 - _scroll; if (ly < top - 16 || ly > top + h) continue; var (t, c, s) = all[i]; D.Middle(D.Plain, t, x + 14, ly, PaneW - 50, c, false); if (s && t != "") C.Fill(x + 14 + (PaneW - 50 - D.Plain.Wide(t)) / 2, ly + 6, D.Plain.Wide(t), 1, 0x000000); } C.Whole();
    }
    void Journal1(int x, int y)
    {
        if (!G.Journal.All.TryGetValue(_quest, out var q)) { Shut(); return; } const int Blue = 0x000080, Red = 0x800000; List<(string, int, bool)> all = []; void Say(string t, int c = 0, bool s = false) => all.Add((t, c, s)); bool done = G.Journal.Finished(q.Id);
        if (!done && !H.Quests.ContainsKey(q.Id))
        {
            Say($"I can start this quest by speaking to <800000>{Cap(q.Giver)}</>.", Blue); Say("");
            if (q.Needs.Length + q.After.Length + q.Seals + q.Total > 0) { Say("I need:", Blue); foreach (var (s, l) in q.Needs) Say($"Level {l} {s}", H[s] >= l ? 0 : Red, H[s] >= l); if (q.Total > 0) Say($"Total level {q.Total}", H.Total >= q.Total ? 0 : Red, H.Total >= q.Total); foreach (string a in q.After) Say($"To have completed {G.Journal.All[a].Name}", G.Journal.Finished(a) ? 0 : Red, G.Journal.Finished(a)); if (q.Seals > 0) Say($"{q.Seals} seals", H.Seals >= q.Seals ? 0 : Red, H.Seals >= q.Seals); if (!G.Journal.Open(q)) Say("and to fight a little better, perhaps.", Blue); }
        }
        else
        {
            int at = done ? q.Steps.Length : H.Quests[q.Id]; var running = G.Journal.Running.FirstOrDefault(r => r.Item1.Id == q.Id); for (int i = 0; i < at; i++) Say(q.Steps[i].Short, 0, true);
            if (!done) { var s = q.Steps[at]; string much = s.Aim == Aim.Bring ? $" ({H.Has(s.What)}/{s.Count})" : s.Count > 1 ? $" ({running.Item3}/{s.Count}{(s.Aim == Aim.Hold ? " seconds" : "")})" : ""; Say(s.Short + much, Blue); if (s.AtBoard) Say(Play.BoardHow, 0x6A5A40); foreach (var l in s.Lines.Where(l => l.When == "").Take(4)) Say($"<5a3a10>{(l.Who == "You" ? H.Name : Cap(l.Who))}:</> {l.Says}", 0x6A5A40); } else { Say(""); Say("QUEST COMPLETE!", 0xFF0000); Rewards(q, t => Say(t)); }
        }
        Read(x, y, q.Name, all, Answers1(q) * 23); ShowAnswers(q, x, y + PaneH - 14 - Answers1(q) * 23);
    }
    void Rewards(Quest q, Action<string> say) { say($"{q.Points} Quest Point{(q.Points == 1 ? "" : "s")}"); foreach (var (s, m) in q.Teaches) say($"{m} minutes' worth of {s} XP"); foreach (var (i, n) in q.Gives) say(n > 1 ? $"{N(n)} x {Name(i)}" : Name(i)); }
    void DiaryPage(int x, int y)
    {
        var c = G.Diaries!.All.FirstOrDefault(a => a.Id == _chapter); if (c == null) { Shut(); return; } int quests = H.Quests.Count(q => q.Value < 0); List<(string, int, bool)> all = [($"All of it gives: {c.Does}", 0x800000, false), ("", 0, false)];
        foreach (var e in c.Errands) { var (have, of, done) = Diaries.State(H, c, e, quests); all.Add((e.Says + (!done && of > 1 ? $"  ({have}/{of})" : ""), done ? 0 : 0x000080, done)); all.Add(("", 0, false)); } Read(x, y, $"{Cap(c.Area)} Diary: {Cap(Chapter.Kinds[c.Kind])}", all);
    }
    /// <summary>The scroll when a quest is done.</summary>
    void Done()
    {
        if (P.Finished is not { } q || G.Fight != null || Pane != Pane.None) { if (P.Routes.Last is { } l && P.Time <= P.Routes.LastUntil && !P.Menu.Shown && G.Fight == null && P.Said == null && Pane == Pane.None) Arrived(l); return; }
        int w = 420, h = 250, x = WX + 34, y = 60; Paper(x, y, w, h, () => P.Finished = null); D.Middle(D.Large, "Congratulations!", x, y + 14, w, Tint.Name, false); D.Middle(D.Bold, $"You have completed {q.Name}!", x, y + 44, w, 0x000080, false);
        string sign = q.Gives.Length > 0 && Art[q.Gives[0].Item] != null ? q.Gives[0].Item : "map_quest"; C.Mid(Art[sign], x + 40, y + 90, 60, 60); D.Middle(D.Plain, "You are awarded:", x + 60, y + 72, w - 80, 0, false); int ly = y + 92; Rewards(q, t => { D.Middle(D.Plain, t, x + 60, ly, w - 80, 0x5A3A10, false); ly += 16; }); D.Middle(D.Bold, $"Quest points: {QuestPoints}", x, y + h - 30, w, Tint.Name, false);
        D.Place(x, y + 30, w, h - 30, new Option("Close", "", () => P.Finished = null));
    }
    static readonly string[] s_medals = ["", "Bronze", "Silver", "Gold"];
    void Arrived(Result l)
    {
        if (l.Place > 0) { RaceDone(l); return; }
        var moved = l.Moved.SelectMany(m => D.Plain.Break(m, 390)).ToArray(); int w = 420, h = moved.Length > 0 ? 208 + moved.Length * 16 : 236, x = WX + 34, y = 70; Paper(x, y, w, h, () => P.Routes.LastUntil = 0); D.Middle(D.Large, l.Track.Route.Name, x, y + 14, w, Tint.Name, false); D.Middle(D.Bold, l.Clean ? $"You finished in {RouteRide.Time(l.Seconds)}" : l.Track.Route.Minutes > 0 ? $"Home again after {RouteRide.Time(l.Seconds)}" : "You finished", x, y + 44, w, 0x000080, false);
        if (l.Medal > 0) { C.Mid(Art["medal_" + Low(s_medals[l.Medal])], x, y + 64, w, 18); D.Middle(D.Plain, s_medals[l.Medal] + (l.Medal > l.MedalBefore && l.MedalBefore > 0 ? ", new" : ""), x, y + 84, w, 0x5A3A10, false); } int ly = y + (moved.Length > 0 ? 70 : 104);
        void Say(string s) { if (s == "") return; D.Middle(D.Plain, s, x, ly, w, 0, false); ly += 16; }
        Say(l.Track.Route.Minutes > 0 ? $"{Play.Far(l.Track.Length, P.Now.OnFoot)}, {l.Track.Climb:0} m up, {l.Track.LapEnds.Length} stretches" : !l.Clean ? "It waited for you on the way, so there is no time" : l.Won > 0 ? $"{l.Won:0.0} s faster than your best" : l.Record ? "Your first time here: this is your ghost now" : ""); Say(l.Asked > 0 ? $"{l.Met} of {l.Asked} tasks met, {l.Found} bags found" : $"{l.Found} bags found"); Say($"{l.Coins:N0} coins and {l.Lesson:N0} Agility XP{(l.First ? ", more for the first time" : "")}"); Say(l.Today ? "Route of the day: half as much again" : "");
        if (l.Track.Route.Minutes <= 0 && RoutePrizes.Next(H) is { } n) Say($"{RoutePrizes.Medals(H)} of {n.Medals} medals to the {Name(n.Item)}"); if (moved.Length > 0) { ly += 8; D.Middle(D.Bold, "Meanwhile", x, ly, w, 0x000080, false); ly += 18; foreach (string m in moved) Say(m); } D.Place(x, y + 30, w, h - 30, new Option("Close", "", () => P.Routes.LastUntil = 0));
    }

    void Collection(int x, int y)
    {
        var (have, of) = Log.Done(H); int rank = Log.RankOf(H); D.Window(x, y, PaneW, PaneH, $"Collection Log <ffffff>({have}/{of}){(rank > 0 ? " " + Log.Ranks[rank - 1].Title : "")}</>", Shut); int top = y + 36, h = PaneH - 46; D.Sunk(x + 9, top, 170, h); D.Scroll("pages", ref _pages, x + 11, top + 2, 166, h - 4, Log.Pages.Length * 16 + 4); C.Clip(x + 11, top + 2, 150, h - 4);
        for (int i = 0; i < Log.Pages.Length; i++) { int n = i, ly = top + 4 + i * 16 - _pages; if (ly < top - 16 || ly > top + h) continue; var (g, all) = Log.Done(H, Log.Pages[i]); bool on = D.Row(x + 11, ly, 150, 16, top + 2, top + h - 2, new Option("Open", Log.Pages[i].Name, () => (_page, _scroll) = (n, 0))); if (i == _page) C.Fill(x + 11, ly, 150, 16, 0x6A5C48, 160); D.Text(D.Plain, Log.Pages[i].Name, x + 15, ly + 2, on ? Tint.White : g == all ? Tint.Done : Tint.Orange); } C.Whole();
        var page = Log.Pages[Math.Min(_page, Log.Pages.Length - 1)]; var (got, whole) = Log.Done(H, page); int px = x + 184; D.Sunk(px, top, PaneW - 193, h); D.Text(D.Bold, page.Name, px + 8, top + 8, Tint.Orange); D.Text(D.Plain, "Obtained:", px + 8, top + 24, Tint.Orange); D.Text(D.Plain, $"{got}/{whole}", px + 66, top + 24, got == whole ? Tint.Green : got == 0 ? Tint.Red : Tint.Yellow); D.Thin(px + 2, top + 40, PaneW - 197);
        int rows = (page.Entries.Length + 5) / 6; D.Scroll("log", ref _scroll, px + 2, top + 43, PaneW - 197, h - 45, rows * 40 + 6); C.Clip(px + 2, top + 43, PaneW - 214, h - 45); string? told = null;
        for (int i = 0; i < page.Entries.Length; i++)
        {
            var e = page.Entries[i]; int ix = px + 10 + i % 6 * 44, iy = top + 47 + i / 6 * 40 - _scroll; if (iy < top || iy > top + h) continue; bool has = H.Got.Contains(e.Id); string pic = EntryPicture(e.Id); C.Mid(Art[pic] ?? Art["map_quest"], ix, iy, 36, 32, has ? 255 : 90); if (D.Row(ix, iy, 40, 36, top + 43, top + h - 2, new Option("Check", e.Name, () => P.Put($"{e.Name}: {(has ? "yours." : e.How)}")))) told = $"{e.Name}\n{(has ? "Yours" : string.Join("\n", D.Plain.Break(e.How, 190)))}";
        }
        if (page.Aside) D.Button(px + PaneW - 193 - 108, top + 6, 100, 30, "Show it all", false, "Open", "your chess", ChessShelf);
        if (told != null) D.Tip(told);
    }
    int _pages;
    static string EntryPicture(string id)
    {
        if (Items.All.ContainsKey(id) || id.StartsWith("trophy_")) return id; if (id.StartsWith("chess ")) return KindPicture(id[6..]); string[] p = id.Split(' '); if (p[0] is "gear" or "cursed") return p.Length > 3 ? $"gear_{Low(p[1])}_{Low(p[3])}_{p[2]}" : $"gear_{Low(p[1])}_{p[2]}"; return p[0] switch { "kill" => Foes.Of(p[1]).Boss ? "map_boss" : "skull", "home" => "map_house", _ => "map_quest" };
    }

    // ---- gear

    static readonly Slot[] s_slots = [Slot.Weapon, Slot.Helm, Slot.Body, Slot.Frame, Slot.Wheels, Slot.Drivetrain];
    void Stats(int x, int y)
    {
        D.Window(x, y, PaneW, PaneH, "Equip Your Rider...", Shut); int top = y + 36, h = PaneH - 46; D.Sunk(x + 9, top, 230, h); D.Sunk(x + 244, top, PaneW - 253, h); int ly = top + 6;
        for (int i = 0; i < s_slots.Length; i++) { var s = s_slots[i]; var g = H.Worn[s >= Slot.Frame ? 0 : (int)H.Style, (int)s]; int gx = x + 16 + i % 3 * 74, gy = top + 6 + i / 3 * 46; D.Raised(gx, gy, 66, 42, D.Over(gx, gy, 66, 42)); if (_slot == s) C.Fill(gx + 2, gy + 2, 62, 38, 0x8A2418, 170); if (g is { } p) Piece(p, gx + 15, gy + 5); else C.Mid(Art["slot_" + (s == Slot.Helm ? "head" : Low(s.ToString()))], gx, gy, 66, 42); D.Place(gx, gy, 66, 42, new Option("View", s.ToString(), () => _slot = s)); }
        ly = top + 104; void Fact(string a, string b) { D.Text(D.Plain, a, x + 18, ly, Tint.Orange); D.Right(D.Plain, b, x + 230, ly, Tint.White); ly += 15; }
        D.Text(D.Bold, "Bonuses", x + 18, ly, Tint.Orange); ly += 17; Fact("Attack", $"{H.Attack:0}"); Fact("Defence", $"{H.Defence:0}"); Fact("Fights like level", $"{H.Fights(H.Style):0}"); Fact("Bags hold", $"{H.Room:0} kg"); Fact("Wheels roll", $"{(H.Roll - 1) * 100:0}% faster"); Fact("Patterns sit", $"{(H.Smooth - 1) * 100:0}% sooner"); if (H.BoostLeft > 0) Fact("Drink", $"+{H.Boost * 100:0}%, {H.BoostLeft / 60:0} min"); if (H.Warm > 0) Fact("Warm legs", $"+{H.Warmth * 100:0}% health, {H.Warm / 60:0} min");
        var boss = Foes.List.FirstOrDefault(f => f.Seal == H.Seals + 1); if (boss != null) { ly += 4; D.Wrapped(D.Small, $"Seal {boss.Seal} of 8: {boss.Name}, level {boss.Level}. {boss.Weak} hurts most.", x + 18, ly, 212, Tint.Yellow, true, false, 13); }

        var style = _slot >= Slot.Frame ? Style.Melee : H.Style; var now = H.Worn[(int)style, (int)_slot]; int tier = now is { } n ? n.Tier + 1 : 0, rx = x + 254, ry = top + 8, rw = PaneW - 274; D.Text(D.Bold, "Next best", rx, ry, Tint.Orange); ry += 18;
        if (tier >= Tiers.All.Length) { D.Wrapped(D.Plain, $"{now!.Value.Name}. There is nothing better than this.", rx, ry, rw, Tint.White); return; }
        var to = new Gear(_slot, tier, style); var (parts, skill) = Jobs.Recipe(to); var gate = _slot switch { Slot.Weapon => Hero.Gate(style), Slot.Body or Slot.Helm => Skill.Defence, _ => Skill.Agility }; Piece(to, rx, ry); D.Wrapped(D.Plain, to.Name, rx + 44, ry + 2, rw - 44, Tint.Yellow); D.Text(D.Small, $"Power {to.Power:0}{(now is { } old ? $", {to.Power - old.Power:0} more" : "")}", rx + 44, ry + 18 + (D.Plain.Wide(to.Name) > rw - 44 ? 10 : 0), Tint.White); ry += 44;
        void Need(string icon, string what, bool ok) { C.Mid(Art[icon], rx, ry - 2, 18, 16); D.Text(D.Plain, what, rx + 22, ry, ok ? Tint.Green : 0xFF5030); ry += 17; }
        Need(Small1(gate), $"{gate} {Tiers.All[tier].Level} to wear it", H[gate] >= Tiers.All[tier].Level); Need(Small1(skill), $"{skill} {Jobs.Makes(to)} to make it", H[skill] >= Jobs.Makes(to)); if (Tiers.Seals(tier) > 0) Need("skull", $"{Tiers.Seals(tier)} seal{(Tiers.Seals(tier) == 1 ? "" : "s")}", H.Seals >= Tiers.Seals(tier));
        ry += 4; int kx = rx; foreach (var (item, m) in parts) { C.Show(Art[item], kx, ry); D.Text(D.Small, $"{Math.Min(9999, H.Has(item))}/{m}", kx, ry + 33, H.Has(item) >= m ? Tint.Green : 0xFF5030); if (D.Place(kx, ry, 44, 46, new Option("Find", Name(item), () => { if (Jobs.Making(item) is { } j && Where(j) is { } at) { P.Lead(at); P.Put($"{Name(item)}: {j.Skill}. The way is on your map."); } else P.Put($"{Name(item)}: somebody carries it. Ask them firmly."); }))) D.Tip(Name(item)); kx += 56; } ry += 54;
        bool may = H.CanMake(to); D.Wrapped(D.Small, may ? "Ride to the smithy: it is ready to be made." : $"The Exchange would want {N(Exchange.Ask(H, to))} coins for one.", rx, ry, rw, Tint.Grey, true, false, 13);
    }
    void Kept(int x, int y)
    {
        D.Window(x, y, PaneW, PaneH, "Items Kept on Death", Shut); int left = H.Keeps, ix = 0; D.Text(D.Plain, $"Items you will keep in the Wilderness ({left}):", x + 16, y + 38, Tint.Orange); D.Sunk(x + 12, y + 54, PaneW - 24, 44); List<(string, int)> gone = [];
        foreach (var (id, n) in H.Bag.OrderByDescending(b => Items.Of(b.Key).Value)) { int k = Math.Min(left, n); left -= k; for (int i = 0; i < k; i++) D.Thing(id, 1, x + 22 + ix++ * 44, y + 60); if (n > k) gone.Add((id, n - k)); }
        D.Text(D.Plain, "Items you will lose:", x + 16, y + 106, Tint.Orange); D.Sunk(x + 12, y + 122, PaneW - 24, 128); C.Clip(x + 12, y + 122, PaneW - 24, 128); for (int i = 0; i < gone.Count; i++) D.Thing(gone[i].Item1, gone[i].Item2, x + 22 + i % 10 * 44, y + 126 + i / 10 * 36, Stacks(gone[i].Item1)); C.Whole();
        D.Middle(D.Plain, $"Carried wealth at risk: {N(gone.Sum(g => (double)Items.Of(g.Item1).Value * g.Item2))} coins", x, y + 260, PaneW, Tint.Yellow); D.Wrapped(D.Small, "Gear, levels and the bank are always yours. South of the Wilderness nothing is lost at all: you catch your breath and go on.", x + 40, y + 282, PaneW - 80, Tint.Grey, true, true, 13);
    }
    void Worth(int x, int y)
    {
        var all = H.Bag.ToArray(); double sum = all.Sum(b => Value(b.Key) * (double)b.Value); D.Window(x, y, PaneW, PaneH, "Guide Prices", Shut); D.Sunk(x + 9, y + 36, PaneW - 18, 240); C.Clip(x + 11, y + 38, PaneW - 22, 236);
        for (int i = 0; i < all.Length; i++) { int ix = x + 24 + i % 6 * 76, iy = y + 44 + i / 6 * 58; D.Thing(all[i].Key, all[i].Value, ix + 14, iy, Stacks(all[i].Key)); D.Middle(D.Small, $"{N(Value(all[i].Key))} x {all[i].Value}", ix - 6, iy + 33, 76, Tint.White); D.Middle(D.Small, "= " + N(Value(all[i].Key) * (double)all[i].Value), ix - 6, iy + 44, 76, Tint.Yellow); } C.Whole(); D.Middle(D.Bold, $"Total guide price: {N(sum)}", x, y + 294, PaneW, Tint.Orange);
        static int Value(string id) => id == "coins" ? 1 : Exchange.Bid(id) is > 0 and var b ? b : Items.Of(id).Value;
    }

    // ---- bounties, workouts, routes

    void Deals(int x, int y)
    {
        int points = Bounty.Points(H), next = Bounty.Contracts(H) + 1; string? hired = H.Contract; D.Window(x, y, PaneW, PaneH, $"Slayer Rewards <ffffff>Points: {points}</>", Shut); D.Sunk(x + 9, y + 36, PaneW - 18, 46);
        D.Text(D.Plain, hired != null ? $"Your assignment: {H.ContractLeft} more of {Foes.Of(hired).Name}. It pays {Bounty.Pays(Foes.Of(hired), next, Bounty.Has(H, "long"))} points." : "You have no assignment. The bounty clerk has one for you.", x + 18, y + 44, Tint.Yellow); D.Text(D.Small, $"Finished: {next - 1}. Every fifth pays three times, every tenth five times.", x + 18, y + 62, Tint.White);
        int top = y + 88, h = PaneH - 98; D.Sunk(x + 9, top, PaneW - 18, h); var list = Bounty.List; var never = Bounty.Blocked(H).ToArray(); int row = 38; D.Scroll("deals", ref _scroll, x + 11, top + 2, PaneW - 22, h - 4, (list.Length + never.Length) * row + 4); C.Clip(x + 11, top + 2, PaneW - 40, h - 4);
        for (int i = 0; i < list.Length + never.Length; i++)
        {
            int ly = top + 3 + i * row - _scroll; if (ly < top - row || ly > top + h) continue; bool offer = i < list.Length; var o = offer ? list[i] : null; string? foe = offer ? null : never[i - list.Length]; bool has = o != null && !o.Again && Bounty.Has(H, o.Id), may = o != null && Bounty.May(H, o.Id, hired);
            bool on = D.Row(x + 11, ly, PaneW - 40, row - 2, top + 2, top + h - 2, new Option(offer ? has ? "View" : "Buy" : "Take off the list", offer ? o!.Name : Foes.Of(foe!).Name, () => { if (foe != null) Bounty.Unblock(H, foe); else if (!has && Bounty.Buy(H, o!.Id, o.OnFoe ? hired : null)) { P.Put($"{o.Name}: yours."); P.Keep(); } else if (!has) P.Put(points < o!.Price ? "You do not have enough points." : "That needs an assignment first."); })); if (on) C.Fill(x + 11, ly, PaneW - 40, row - 2, 0x6A5C48, 120);
            D.Text(D.Bold, offer ? o!.Name : $"Never: {Foes.Of(foe!).Name}", x + 18, ly + 3, has ? Tint.Done : may || !offer ? Tint.Orange : 0x9A8A70); D.Text(D.Small, offer ? o!.Does : "Never named in an assignment. A click takes it off for nothing.", x + 18, ly + 19, Tint.White); D.Right(D.Plain, has ? "Yours" : offer ? $"{o!.Price} points" : "", x + PaneW - 36, ly + 3, has ? Tint.Done : may ? Tint.Green : Tint.Red); D.Thin(x + 12, ly + row - 3, PaneW - 42);
        }
    }
    void Plan(int x, int y)
    {
        var t = P.Training; var w = t.All[Math.Clamp(_workout, 0, t.All.Count - 1)]; float ftp = P.Bike.Rider.FtpInUse; D.Window(x, y, PaneW, PaneH, w.Name, Shut); D.Sunk(x + 9, y + 36, PaneW - 18, 90); float whole = w.Seconds, most = 1.3f; int gx = x + 16, gw = PaneW - 32, gy = y + 120; float at = 0;
        // the workout as a picture: how long, how hard
        foreach (var b in w.Blocks) { int a = gx + (int)(at / whole * gw), z = gx + (int)((at + b.Seconds) / whole * gw); for (int px = a; px < z; px++) { float e = b.Free ? 1.1f : b.At((px - a + 0.5f) / Math.Max(1, z - a) * b.Seconds); int bh = (int)(Math.Min(e, most) / most * 76), ink = b.Free ? 0xB040B0 : e < 0.55f ? 0x8A8A8A : e < 0.76f ? 0x3E7BD0 : e < 0.91f ? 0x35A045 : e < 1.06f ? 0xE0C020 : e < 1.21f ? 0xE07A20 : 0xD02A20; C.Fill(px, gy - bh, px == z - 1 && z - a > 3 ? 0 : 1, bh, ink); } at += b.Seconds; }
        int ly = y + 134 + D.Wrapped(D.Plain, w.About + (w == t.Today ? " Today's idea for you." : ""), x + 16, y + 134, PaneW - 32, Tint.White) + 6; var told = Training.Told(w, ftp, P.Now.OnFoot); bool two = told.Count > 9 && told.All(t => D.Plain.Wide(t) < 226); for (int i = 0; i < told.Count; i++) { int ty = ly + (two ? i / 2 : i) * 14; if (ty < y + 268) D.Text(D.Plain, told[i], x + 16 + (two ? i % 2 * 234 : 0), ty, Tint.Orange); }
        D.Middle(D.Small, $"{whole / 60:0} minutes. Ridden as asked it is worth {whole / 60 * Training.Pays:0} minutes of lessons in {string.Join(" and ", Training.Lessons)}, on top.", x, y + 278, PaneW, Tint.Yellow); D.Button(x + 164, y + 294, 160, 26, t.Run != null ? "Stop the workout" : "Ride it", false, t.Run != null ? "Stop" : "Start", w.Name, () => { if (t.Run != null) t.Leave(); else t.Begin(w); Shut(); P.Sheet = false; });
    }
    void Routes1(int x, int y)
    {
        var m = P.Menu; if (m.List.Count == 0) { m.Close(); return; } var routes = P.Routes; var r = m.List[m.At]; var t = routes.Lay(r); var (pay, easy, silver, gold) = m.Told(r); bool foot = P.Now.OnFoot, open = routes.Open(r);
        D.Window(x, y, PaneW, PaneH, r.Name, m.Close); void Turn(int bx, string icon, Bike.Press press) { D.Raised(bx, y + 6, 24, 20, D.Over(bx, y + 6, 24, 20)); C.Mid(Art[icon], bx, y + 6, 24, 20); D.Place(bx, y + 6, 24, 20, new Option(press == Bike.Press.Left ? "Previous" : "Next", "route", () => m.Press(press))); } Turn(x + 12, "arrow_left", Bike.Press.Left); Turn(x + 38, "arrow_right", Bike.Press.Right); D.Text(D.Small, $"{m.At + 1} of {m.List.Count}", x + 68, y + 12, Tint.Yellow);
        int ly = y + 38; ly += D.Wrapped(D.Plain, r.Says, x + 16, ly, PaneW - 32, Tint.White, true, true) + 4; bool today = r == routes.Today && routes.TodayPays; string state = routes.Book.Left(r.Id) is { } w ? $"Waits for you at {w.Share * 100:0}%" : today ? "Route of the day: pays half as much again" : open ? $"{RouteWords.Hard(easy, t.Climb)}, about {RouteWords.Minutes(easy)} at an easy pace" : "Not yet: " + routes.Shut(r); D.Middle(D.Bold, state, x, ly, PaneW, open ? Tint.Green : Tint.Red); ly += 18;
        bool here = routes.Now == RouteRide.Stage.On && routes.Track == t; Hills(t, x + 12, ly, PaneW - 24, 58, 0, t.Length, here ? routes.Metres : -1, null, null); ly += 64; int top = ly, cw = (PaneW - 32) / 3;
        void Column(int i, string head, IEnumerable<string> what) { int cx = x + 16 + i * cw, cy = top; D.Text(D.Bold, head, cx, cy, Tint.Orange); cy += 16; foreach (string s in what.Where(s => s != "")) foreach (string l in D.Small.Break(s, cw - 10)) { if (cy > y + 278) return; D.Text(D.Small, l, cx, cy, Tint.White); cy += 12; } }
        Column(0, "What it asks", RouteWords.Asks(t, foot)); Column(1, "What it gives", RouteWords.Gives(routes, r, t, pay, silver, gold)); Column(2, "You and it", RouteWords.Yours(routes, H, r, t, P.Now.Gait()));
        D.Button(x + 16, y + 296, 106, 26, "Add to trip", false, "Add", r.Name, () => P.Tour.Add("route:" + r.Id), null, open && r.Minutes <= 0); D.Button(x + 366, y + 296, 106, 26, "Your times", false, "Open", "Best times", () => { m.Close(); Pane = Pane.Times; }); D.Button(x + 144, y + 296, 200, 26, m.Does, false, "Take", m.Does, () => m.Press(Bike.Press.Ok), D.Bold, open);
    }

    // ---- the world map

    Vector2 _mapAt; float _mapZoom = 2.4f; bool _mapOpen; (int X, int Y)? _pullFrom; Vector2 _pullAt;
    void Map()
    {
        int x = 4, y = 24, w = Math.Min(PX - 8, W - 224), h = Tall - RowH - 28; D.Window(x, y, w, h, P.Roads.Name == "gielinor" ? "World Map: Varrock and the Wilderness" : "World Map", Shut); int mx = x + 9, my = y + 36, mw = w - 18, mh = h - 46; C.Fill(mx, my, mw, mh, 0x3E4F24); C.Clip(mx, my, mw, mh);
        if (!_mapOpen) { _mapAt = new(P.Riding.At.X, P.Riding.At.Z); _mapOpen = true; } bool over = D.Over(mx, my, mw, mh); if (over && D.Hand.Wheel != 0) _mapZoom = Math.Clamp(_mapZoom * MathF.Pow(1.2f, D.Hand.Wheel), 1, 7);
        if (over && D.Hand.Pressed) (_pullFrom, _pullAt) = ((D.X, D.Y), _mapAt); if (!D.Hand.Down && !D.Hand.Pressed) _pullFrom = null; if (_pullFrom is { } pf && D.Hand.Down) _mapAt = _pullAt - new Vector2(D.X - pf.X, -(D.Y - pf.Y)) / _mapZoom;
        float cx = mx + mw / 2f, cy = my + mh / 2f; Vector2 To(Vector2 a) => new(cx + (a.X - _mapAt.X) * _mapZoom, cy - (a.Y - _mapAt.Y) * _mapZoom); bool In(int px, int py) => px >= mx && py >= my && px < mx + mw && py < my + mh;
        int wild = (int)To(new(0, P.Roads.WildFrom)).Y;
        if (Chart is { } chart) for (int py = 0; py < mh; py++) for (int px = 0; px < mw; px++) { float wx = _mapAt.X + (mx + px - cx) / _mapZoom, wz = _mapAt.Y - (my + py - cy) / _mapZoom; int u = (int)((wx - chart.X) * chart.Scale), v = (int)((wz - chart.Z) * chart.Scale); if (u >= 0 && v >= 0 && u < chart.Picture.W && v < chart.Picture.H) { uint p = chart.Picture[u, v]; C.Dot(mx + px, my + py, (int)(p & 255) << 16 | (int)(p & 0xFF00) | (int)(p >> 16 & 255)); } else C.Dot(mx + px, my + py, 0x14120E); }
        else { C.Fill(mx, my, mw, Math.Max(0, wild - my), 0x55472F); foreach (var (a, b, wide, w1) in _roads) C.Line(To(a), To(b), MathF.Max(2, wide * _mapZoom), w1 ? 0x7A6748 : 0x9A8C70, In); }
        for (int px = 0; px < mw; px += 8) C.Fill(mx + px, wild, 4, 1, 0xD02A20); if (wild > my + 14 && wild < my + mh) D.Middle(D.Large, "Wilderness", mx, wild - 24, mw, 0xD02A20);
        foreach (var s in P.Roads.Spots.OrderBy(s => _gives.Contains(s.What)))
        {
            var at = To(new(s.At.X, s.At.Z)); int px = (int)at.X, py = (int)at.Y; if (!In(px, py)) continue; string? sign = s.Kind == "talk" ? _gives.Contains(s.What) ? "map_quest" : null : Sign(s) ?? "map_foe"; if (sign != null) C.Mid(Art[sign], px - 8, py - 8, 16, 16); else C.Show(Art["dot_npc"], px - 2, py - 2); var spot = s;
            if (D.Place(px - 7, py - 7, 14, 14, new Option("Lead me to", Called(s), () => P.Lead(spot), s.Kind is "talk" or "foe" ? Tint.Person : Tint.Object), AddTo(spot))) D.Tip(s.Kind == "foe" ? $"{Called(s)} (level-{Foes.Of(s.What).Combat})" : _gives.Contains(s.What) ? $"{Called(s)}\nhas something for you" : Called(s)); else if (_mapZoom > 3.4f && s.Kind != "talk") D.Middle(D.Small, Called(s), px - 60, py + 9, 120, Tint.White);
        }
        if (_mapZoom > 1.8f) for (int i = 0; i < P.Roads.At.Length; i++) { var at = To(new(P.Roads.At[i].X, P.Roads.At[i].Z)); string sign = P.Roads.Signs[i]; if (sign != "Fork" && In((int)at.X, (int)at.Y) && (i % 3 == 0 || _mapZoom > 3)) D.Middle(D.Small, sign, (int)at.X - 60, (int)at.Y - 16, 120, 0xF0E0B0); }
        if (P.Goal is { } g && (!P.Unguided || P.Wish != null)) { var at = To(new(g.At.X, g.At.Z)); C.Show(Art[P.Wish != null ? "map_flag" : "hint_arrow"], (int)at.X - (P.Wish != null ? 1 : 7), (int)at.Y - (P.Wish != null ? 13 : 26)); }
        { var at = To(new(P.Riding.At.X, P.Riding.At.Z)); var d = new Vector2(MathF.Sin(P.Riding.Yaw), -MathF.Cos(P.Riding.Yaw)); C.Disc((int)at.X, (int)at.Y, 5, 0); C.Disc((int)at.X, (int)at.Y, 4, Tint.White); C.Line(at, at + d * 10, 2, Tint.White); }
        C.Whole(); C.Edge(mx - 1, my - 1, mw + 2, mh + 2, 0x0E0E0C); { const string how = "Drag to look about, wheel to come closer, click a place to be led there"; int hw = D.Small.Wide(how) + 12; C.Fill(mx + (mw - hw) / 2, my + mh - 18, hw, 15, 0, 150); D.Middle(D.Small, how, mx, my + mh - 16, mw, Tint.White); }
        D.Button(x + 32, y + 6, 90, 20, "Plan a trip", P.Tour.On, "Open", "Trip", () => Pane = Pane.Trip, D.Small);
        if (P.Wish != null) D.Button(x + w - 122, y + 6, 90, 20, "Forget the way", false, "Forget", "the way", () => P.Lead((Spot?)null), D.Small);
    }
}
