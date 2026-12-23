using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Rules;
using Tables = Rider.Rules.Drops;

namespace Rider.Game.Old;

/// <summary>Two windows for people who want to know: the trainer with everything it can do and be told, and what every foe leaves and how often.</summary>
sealed partial class OldScreen
{
    void Trainer(int x, int y)
    {
        var b = P.Bike; var now = P.Now; var set = b.Settings; var it = b.Devices.OrderByDescending(d => d.Stage == DeviceStage.Ready).ThenByDescending(d => (d.Can & Parts.Slope) != 0).FirstOrDefault(); bool there = it.Name != null && it.Stage == DeviceStage.Ready;
        D.Window(x, y, PaneW, PaneH, there ? it.Name! : "Your trainer", Shut); const int Half = 228; int lx = x + 9, rx = x + 18 + Half, top = y + 36;
        if (_others) { Others(x, y); return; }
        // what it says
        D.Sunk(lx, top, Half, 150); int ly = top + 6; void Fact(string name, string value, int ink = Tint.White) { D.Text(D.Plain, name, lx + 8, ly, Tint.Orange); D.Right(D.Plain, value, lx + Half - 8, ly, ink); ly += 16; }
        Fact("Connection", there ? "ready" : it.Name != null ? it.Words : now.OnFoot ? "you're on foot" : "none", there ? Tint.Green : Tint.Yellow); Fact("Software", there && it.Firmware != "" ? it.Firmware : "-"); Fact("You push", $"{now.Watts:0} watts"); Fact("Legs", (now.Live & Parts.Cadence) != 0 ? $"{now.Cadence:0} rpm" : "not told");
        Fact("Your gear", now.RealGear > 0 ? $"{now.RealGear:0.0} turns a pedal turn" : "pedal, and it shows"); Fact("It makes", now.FixedWatts > 0 ? $"{now.FixedWatts:0} watts, whatever you do" : now.FeltSlope > 0.002f ? $"a hill of {now.FeltSlope * 100:0.0}%" : now.FeltSlope < -0.002f ? $"a drop of {-now.FeltSlope * 100:0.0}%" : "a flat road"); Fact("Answers after", now.Delay > 0 ? $"{now.Delay:0.0} seconds" : "-"); Fact("Heart", now.Heart > 0 ? $"{now.Heart:0}" : "no strap");
        D.Middle(D.Small, now.Shift < 0 ? "Shift to an easier gear" : now.Shift > 0 ? "Shift to a harder gear" : now.Easing == Easing.None ? "" : "Light, because " + now.Easing switch { Easing.RiderStopped or Easing.NotRiding => "you stopped", Easing.HeartHigh => "your pulse is high", Easing.LegsBogged => "your legs slowed down", Easing.LegsEmpty => "your legs are empty", Easing.NoSignal => "there is no signal", Easing.Calibrating => "it is being calibrated", _ => "nothing is asked" }, lx, ly, Half, Tint.Yellow);

        // what it is told
        int ry = top; void Number(string name, string value, string tip, Action<int> by)
        {
            D.Raised(rx, ry, Half - 4, 28); D.Text(D.Plain, name, rx + 8, ry + 8, Tint.Orange); D.Right(D.Plain, value, rx + Half - 54, ry + 8, Tint.White); if (D.Over(rx, ry, Half - 50, 28)) D.Tip(tip); Step(rx + Half - 48, "button_minus", "Less", -1); Step(rx + Half - 26, "button_plus", "More", 1); ry += 30;
            void Step(int bx, string icon, string verb, int d) { C.Show(Art[icon], bx, ry + 6); D.Place(bx - 2, ry + 4, 20, 20, new Option(verb, name, () => { by(d); b.Felt(); Changed?.Invoke(); })); }
        }
        Number("Hills you feel", $"{set.HillFeel * 100:0}%", "How much of a hill reaches your legs.\nYour speed always follows the whole hill.", d => set.HillFeel = Math.Clamp(MathF.Round(set.HillFeel * 10 + d) / 10, 0, 1));
        Number("Steepest", $"{set.SteepestFelt * 100:0}%", "Never steeper than this, whatever the game asks for.", d => set.SteepestFelt = Math.Clamp(set.SteepestFelt + d * 0.01f, 0.03f, 0.20f));
        Number("Never more than", $"{set.MostWatts:0} watts", "When the trainer holds a power by itself.", d => set.MostWatts = Math.Clamp(set.MostWatts + d * 25, 100, 1000));
        void Tick(string name, bool on, string tip, Action does) { D.Raised(rx, ry, Half - 4, 26, D.Over(rx, ry, Half - 4, 26)); D.Sunk(rx + 4, ry + 5, 16, 16); if (on) C.Mid(Art["tick"], rx + 4, ry + 5, 16, 16); D.Text(D.Plain, name, rx + 25, ry + 7, Tint.Orange); if (D.Place(rx, ry, Half - 4, 26, new Option("Toggle", name, () => { does(); Changed?.Invoke(); }))) D.Tip(tip); ry += 29; }
        Tick("It holds the power at work", set.Holds, "You only turn the pedals, in any gear: good for a film.\nThe groove gets three quarters as deep, so it pays a little less.", () => set.Holds = !set.Holds);
        Tick("Gear levers choose in windows", set.LeversChoose, "Harder gear is right, easier is left: no hand leaves the bars.", () => set.LeversChoose = !set.LeversChoose);

        // does it do as it is told?
        int ty = y + 192; D.Sunk(lx, ty, PaneW - 18, 92); var c = b.Calibration;
        if (c.Stage != CalibrationStage.None && P.Check == null) { D.Middle(D.Bold, "Calibration", lx, ty + 10, PaneW - 18, Tint.Orange); D.Wrapped(D.Plain, c.Words, lx + 30, ty + 34, PaneW - 78, c.Stage == CalibrationStage.Done ? Tint.Green : c.Stage == CalibrationStage.Failed ? 0xFF6040 : Tint.White, true, true); }
        else if (P.Check is { } check)
        {
            int cy = ty + 6; foreach (var (name, verdict, found) in check.Lines) { D.Text(D.Plain, name, lx + 10, cy, verdict == Tryout.Verdict.Now ? Tint.Yellow : verdict == Tryout.Verdict.Waiting ? Tint.Grey : Tint.White); D.Right(D.Plain, verdict switch { Tryout.Verdict.Good => "Works. " + found, Tryout.Verdict.Bad => "Not right. " + found, Tryout.Verdict.Now => check.Idle ? "" : $"{MathF.Ceiling(check.Left):0} s", _ => "" }, lx + PaneW - 28, cy, verdict == Tryout.Verdict.Good ? Tint.Green : verdict == Tryout.Verdict.Bad ? 0xFF6040 : Tint.Yellow); cy += 16; }
            D.Middle(D.Bold, check.Say, lx, ty + 74, PaneW - 18, check.Done ? check.AllGood ? Tint.Green : 0xFF6040 : Tint.Yellow);
        }
        else D.Wrapped(D.Plain, !there ? "The first page looks for trainers. Turn the pedals once to wake yours, and close other apps that hold on to it." : set.Calibrated is { } on ? $"Last calibrated {(DateTime.Now - on).Days switch { 0 => "today", 1 => "yesterday", var n => $"{n} days ago" }}. Every two weeks is plenty, after ten minutes of riding. The check takes a minute and shows whether it really does what the game asks." : "New here? The check takes a minute and shows whether the trainer really does what the game asks. Calibrate it once after ten minutes of riding, then every two weeks.", lx + 20, ty + 16, PaneW - 58, Tint.White, true, true);
        bool may = there && G.Doing == Doing.Riding; D.Button(x + 334, y + 292, 142, 26, "Other devices", false, "Open", "other devices", () => _others = true, D.Bold);
        D.Button(x + 12, y + 292, 154, 26, P.Check is { Done: false } ? "Stop the check" : "One-minute check", false, "Start", "the check", () => P.Check = P.Check is { Done: false } ? null : new(), D.Bold, may);
        D.Button(x + 172, y + 292, 156, 26, c.Running ? "Calibrating" : "Calibrate", false, "Calibrate", it.Name ?? "", () => { P.Check = null; if (!b.Calibrate()) P.Put("It can't be calibrated from here. The Wahoo app can do it: Sensors, KICKR, Spindown."); }, D.Bold, may && !c.Running);
    }

    float _easy; bool _tried; Tryout? _told;
    /// <summary>The first ride on a trainer starts with the one-minute check by itself, once the rider has rolled for a quarter of a minute and nobody is talking. What any check finds goes into the bike's diary.</summary>
    void Meet(float dt)
    {
        if (P.Check is { Done: true } c && c != _told)
        {
            _told = c; foreach (var (name, verdict, found) in c.Lines) P.Bike.Note($"check\t{name}\t{verdict}\t{found}"); P.Bike.Settings.Checked = true; Changed?.Invoke();
        }
        if (_tried || P.Bike.Settings.Checked || P.Now.OnFoot) return;
        bool may = P.Now.Pedalling && P.Now.Easing == Easing.None && G.Doing == Doing.Riding && P.Said == null && Pane == Pane.None && P.Training.Run == null && P.Bike.Pretend == null && P.Bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & Parts.Slope) != 0);
        _easy = may ? _easy + dt : 0; if (_easy < 15) return;
        _tried = true; _others = false; Pane = Pane.Trainer; P.Check = new(); P.Put("New bike! Keep pedalling: one minute shows whether it does what the game asks. Esc closes the window.");
    }

    /// <summary>Heart straps, power meters, clickers and controllers: what is paired and what is around. The looking goes on for as long as this is open.</summary>
    bool _others; public void Others() { _others = true; Pane = Pane.Trainer; }
    void Others(int x, int y)
    {
        var b = P.Bike; b.Looking(); var paired = b.Devices; var around = b.Around.Where(f => f.Name != "" && paired.All(d => d.Address != f.Address)).ToArray(); const int Rows = 4, High = 27; int lx = x + 9, w = PaneW - 18, ly = y + 38;
        void Row(string name, string about, int ink, string verb, Action does)
        {
            D.Raised(lx, ly, w, High - 2); D.Text(D.Plain, D.Plain.Break(name, 170)[0], lx + 8, ly + 6, Tint.White); D.Text(D.Small, D.Small.Break(about, 210)[0], lx + 184, ly + 7, ink); D.Button(lx + w - 74, ly + 3, 68, 19, verb, false, verb, name, () => { does(); Changed?.Invoke(); }, D.Small); ly += High;
        }
        D.Text(D.Bold, "Yours", lx + 4, ly, Tint.Orange); ly += 17; if (paired.Length == 0) D.Text(D.Plain, "Nothing yet.", lx + 8, ly + 4, Tint.White);
        foreach (var d in paired.Take(Rows)) Row(d.Name, d.Stage == DeviceStage.Ready ? $"ready: {Does(d.Can)}{(d.Battery >= 0 ? $", battery {d.Battery}%" : "")}" : d.Words, d.Stage == DeviceStage.Ready ? Tint.Green : Tint.Yellow, "Forget", () => b.Forget(d.Address));
        ly = y + 38 + 17 + Rows * High + 6; D.Text(D.Bold, "Around you", lx + 4, ly, Tint.Orange); ly += 17;
        if (around.Length == 0) D.Text(D.Plain, b.Trouble ?? "Looking. Put the strap on, or press a button on the controller, to wake it.", lx + 8, ly + 4, b.Trouble != null ? 0xFF6040 : Tint.White);
        foreach (var f in around.Take(3)) Row(f.Name, Kind(f), 0xD8D0B0, "Add", () => b.Pair(f));
        D.Button(x + 172, y + 292, 156, 26, "Back to the trainer", false, "Back", "", () => _others = false, D.Bold);

        static string Does(Parts can) => string.Join(", ", new[] { (Parts.Slope, "hills"), (Parts.Power, "power"), (Parts.Cadence, "legs"), (Parts.Heart, "heart"), (Parts.Steering, "steering"), (Parts.Buttons, "buttons") }.Where(p => (can & p.Item1) != 0).Select(p => p.Item2));
        static string Kind(Found f) => f.Services.Contains(Ids.FitnessMachine) ? "a trainer" : f.Services.Contains(Ids.CyclingPower) ? "tells power" : f.Services.Contains(Ids.HeartRate) ? "a heart strap or watch" : f.Services.Contains(Ids.SpeedCadence) ? "tells speed or legs" : "a controller with buttons";
    }

    // ---- what they leave

    string _foe = "rat";
    void Loot(int x, int y)
    {
        var g = G.Grade; D.Window(x, y, PaneW, PaneH, $"What they leave <ffffff>({g.Name})</>", Shut); int top = y + 36, h = PaneH - 46; D.Sunk(x + 9, top, 166, h); var list = Foes.List; D.Scroll("foes", ref _lists[8], x + 11, top + 2, 162, h - 4, list.Length * 17 + 4); C.Clip(x + 11, top + 2, 146, h - 4);
        for (int i = 0; i < list.Length; i++) { var o = list[i]; int fy = top + 5 + i * 17 - _lists[8]; if (fy < top - 17 || fy > top + h) continue; bool on = D.Row(x + 11, fy - 2, 144, 17, top + 2, top + h - 2, new Option("View", o.Name, () => (_foe, _scroll) = (o.Id, 0))); D.Text(D.Small, D.Small.Break(o.Name, 140)[0], x + 15, fy + 1, o.Id == _foe ? Tint.White : on ? Tint.Yellow : !G.MayFight(o) ? 0x7C7468 : o.Boss ? 0xFF7050 : Tint.Orange); }
        C.Whole(); var f = Foes.Of(_foe); var t = Tables.Of(_foe); int px = x + 180, pw = PaneW - 189; D.Sunk(px, top, pw, h);
        List<(string Left, string Right, int Ink, string? Item)> rows = []; void Head(string s) => rows.Add((s, "", Tint.Orange, null)); void Add(string item, int n, string odds, int ink = Tint.White) => rows.Add(((n > 1 ? $"{n} x " : "") + Name(item), odds, ink, item)); static string One(float n) => n <= 1.02f ? "always" : n < 10 ? $"1 in {n:0.#}" : $"1 in {n:0}";
        rows.Add(($"Level {f.Combat}, weak to {Low(f.Weak.ToString())}. Beaten {H.Killed.GetValueOrDefault(f.Id)} times", "", 0xD8D0B0, null)); if (f.Own is { } own) rows.Add(($"Its own blow: \"{Fight.Call(own, P.Now.OnFoot)}\"", "", 0xD8D0B0, null));
        Head("Every time"); int purse = (int)(10 * Math.Pow(1.055, f.Level) * t.Purse * g.Pays); rows.Add(("Coins", $"{N(purse * 0.6)} to {N(purse * 1.6)}", Tint.Yellow, "coins")); foreach (var d in t.Often) Add(d.Item, d.Count, d.Chance >= 1 ? "always" : $"{d.Chance * 100:0}%");
        float luck = H.Luck * g.Luck, all = t.Seldom.Sum(d => d.Chance); Head("Now and then"); foreach (var d in t.Seldom) Add(d.Item, d.Count, One(Tables.Now / g.Luck * all / d.Chance));
        Head("Rare"); if (t.Wear is { } worn) rows.Add((worn.Name, One(t.OneIn / luck), 0xFF6060, null)); else Add(t.Rare!, 1, One(t.OneIn / luck), 0xFF6060); if (Clues.Kind(f.Level) is var kind) Add("scroll" + kind, 1, f.Boss ? "1 in 5" : "1 in 25"); if (f.Boss) rows.Add(("A cursed piece of its tier", One(5 / g.Luck), 0xFF6060, null));
        if (f.Boss || Foes.HasBetter(f.Id))
        {
            Head(f.Boss ? "Hard and Elite, on top" : $"Superior: {Foes.Better(f).Name}"); if (!g.Better) rows.Add(("Only on Hard and Elite", "", Tint.Grey, null)); else if (f.Boss) rows.Add(("One of these", One(1 / (0.35f * g.Luck)), 0xD8D0B0, null)); else { rows.Add(("Turns up", $"1 fight in {1 / g.Superior:0}", 0xD8D0B0, null)); rows.Add(("Four times the coins, two from now and then,", "", 0xD8D0B0, null)); rows.Add(("six times the luck, a better scroll, and one of", "", 0xD8D0B0, null)); }
            foreach (var d in Tables.Better(f)) Add(d.Item, d.Count, "", g.Better ? 0x80C0FF : Tint.Grey);
        }
        D.Text(D.Bold, f.Name, px + 8, top + 7, Tint.Yellow); int from = D.Scroll("loot", ref _scroll, px + 2, top + 24, pw - 4, h - 26, rows.Count * 18 + 6); C.Clip(px + 2, top + 24, pw - 22, h - 26);
        for (int i = 0; i < rows.Count; i++) { var (left, right, ink, item) = rows[i]; int ry = top + 26 + i * 18 - _scroll; if (ry < top || ry > top + h) continue; D.Text(item == null && ink == Tint.Orange ? D.Bold : D.Plain, left, px + (item != null ? 16 : 8), ry + 2, ink); if (right != "") D.Right(D.Plain, right, px + pw - 28, ry + 2, Tint.White); }
        C.Whole();
    }
}
