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
        if (_others) { Others(x, y); return; }
        Sheet2(x, y, there ? it.Name! : "Your trainer"); int lx = x + 14, w = AllW - 28, top = y + 54;
        // what it says, read from the saddle like all of the options
        D.Sunk(lx, top, w, 146); int n = 0; void Fact(string name, string value, int ink = Tint.White) { int fx = lx + 12 + n % 2 * (w / 2), fy = top + 5 + n / 2 * 28; D.Text(D.Plain, name, fx, fy, Tint.Orange, true, 2); D.Right(D.Plain, value, fx + w / 2 - 26, fy, ink, true, 2); n++; }
        Fact("Connection", there ? "ready" : it.Name != null ? it.Words : now.OnFoot ? "you're on foot" : "none", there ? Tint.Green : Tint.Yellow); Fact("Software", there && it.Firmware != "" ? it.Firmware : "-"); Fact("You push", $"{now.Watts:0} watts"); Fact("Legs", (now.Live & Parts.Cadence) != 0 ? $"{now.Cadence:0} rpm" : "not told");
        Fact("It makes", now.FixedWatts > 0 ? $"{now.FixedWatts:0} watts, always" : now.FeltSlope > 0.002f ? $"a hill of {now.FeltSlope * 100:0.0}%" : now.FeltSlope < -0.002f ? $"a drop of {-now.FeltSlope * 100:0.0}%" : "a flat road"); Fact("Your gear", now.RealGear > 0 ? $"{now.RealGear:0.0} turns a pedal turn" : "pedal, and it shows"); Fact("Answers after", now.Delay > 0 ? $"{now.Delay:0.0} seconds" : "-"); Fact("Heart", now.Heart > 0 ? $"{now.Heart:0}" : "no strap");
        D.Middle(D.Plain, now.Shift < 0 ? "Shift to an easier gear" : now.Shift > 0 ? "Shift to a harder gear" : now.Easing == Easing.None ? "" : "Light, because " + now.Easing switch { Easing.RiderStopped or Easing.NotRiding => "you stopped", Easing.HeartHigh => "your pulse is high", Easing.LegsBogged => "your legs slowed down", Easing.LegsEmpty => "your legs are empty", Easing.NoSignal => "there is no signal", Easing.Calibrating => "it is being calibrated", _ => "nothing is asked" }, lx, top + 117, w, Tint.Yellow, true, 2);

        // does it do as it is told?
        int ty = top + 154, high = 222; D.Sunk(lx, ty, w, high); var c = b.Calibration;
        if (c.Stage != CalibrationStage.None && P.Check == null) { D.Middle(D.Bold, "Calibration", lx, ty + 14, w, Tint.Orange, true, 2); Words(c.Words, lx + 40, ty + 60, w - 80, c.Stage == CalibrationStage.Done ? Tint.Green : c.Stage == CalibrationStage.Failed ? 0xFF6040 : Tint.White); }
        else if (P.Check is { } check)
        {
            int cy = ty + 10; foreach (var (name, verdict, found) in check.Lines) { D.Text(D.Plain, name, lx + 12, cy, verdict == Tryout.Verdict.Now ? Tint.Yellow : verdict == Tryout.Verdict.Waiting ? Tint.Grey : Tint.White, true, 2); D.Right(D.Plain, verdict switch { Tryout.Verdict.Good => "Works. " + found, Tryout.Verdict.Bad => "Not right. " + found, Tryout.Verdict.Now => check.Idle ? "" : $"{MathF.Ceiling(check.Left):0} s", _ => "" }, lx + w - 14, cy, verdict == Tryout.Verdict.Good ? Tint.Green : verdict == Tryout.Verdict.Bad ? 0xFF6040 : Tint.Yellow, true, 2); cy += 31; }
            Words(check.Say, lx + 12, ty + high - 74, w - 24, check.Done ? check.AllGood ? Tint.Green : 0xFF6040 : Tint.Yellow, D.Bold);
        }
        else Words(!there ? "The first page looks for trainers. Turn the pedals once to wake yours, and close other apps that hold on to it." : set.Calibrated is { } on ? $"Last calibrated {(DateTime.Now - on).Days switch { 0 => "today", 1 => "yesterday", var d => $"{d} days ago" }}. Every two weeks is plenty, after ten minutes of riding. The check takes a minute and shows whether it really does what the game asks." : "New here? The check takes a minute and shows whether the trainer really does what the game asks. Calibrate it once after ten minutes of riding, then every two weeks.", lx + 40, ty + 50, w - 80, Tint.White);
        bool may = there && Rides; int by = y + AllH - 62, wide = (w - 24) / 4;
        Large(lx, by, wide, P.Check is { Done: false } ? "Stop the check" : "Quick check", () => P.Check = P.Check is { Done: false } ? null : new(), may); Large(lx + wide + 8, by, wide, c.Running ? "Calibrating" : "Calibrate", () => Calibrate(it.Name), may && !c.Running); Large(lx + 2 * wide + 16, by, wide, "Guided test", TestTrainer); Large(lx + 3 * wide + 24, by, wide, _fromAll ? "Back" : "All options", () => { if (_fromAll) Shut(); else AllOptions(0); });
        Cross(x, y);
    }
    void Large(int x, int y, int w, string text, Action does, bool may = true) { bool on = may && D.Place(x, y, w, 48, new Option(text, "", does)); D.Raised(x, y, w, 48, on); D.Middle(D.Bold, text, x, y + 10, w, !may ? Tint.Grey : on ? Tint.White : Tint.Orange, true, 2); }
    /// <summary>Words twice as large, in the middle.</summary>
    void Words(string s, int x, int y, int w, int ink, Face? f = null) { f ??= D.Plain; foreach (string line in f.Break(s, w / 2)) { D.Middle(f, line, x, y, w, ink, true, 2); y += 30; } }

    float _easy; bool _tried, _along, _idle; int _part; Tryout? _told;
    /// <summary>The first ride on a trainer starts with the one-minute check by itself, once the rider has rolled for a quarter of a minute and nobody is talking. It rides along: a line in the middle says what comes, and no window lies over the road. What any check finds goes into the bike's diary.</summary>
    void Meet(float dt)
    {
        if (P.Check is { Done: true } c && c != _told)
        {
            _told = c; foreach (var (name, verdict, found) in c.Lines) P.Bike.Note($"check\t{name}\t{verdict}\t{found}"); P.Bike.Settings.Checked = true; Changed?.Invoke();
            if (_along && Pane != Pane.Trainer) { if (c.AllGood) { P.Loud("Your trainer does it all", 4); P.Put("Your trainer does everything the game asks of it."); } else P.Put("Your trainer didn't do everything it was asked. Options, Help, Test your trainer shows what.", Channel.Game, "", 0xA00000); }
            _along = false;
        }
        if (_along) { if (P.Check is { Done: false } now) { if (now.Part != _part || now.Idle != _idle) { (_part, _idle) = (now.Part, now.Idle); P.Loud(now.Say, 6); } } else _along = false; }
        if (_tried || P.Bike.Settings.Checked || P.Now.OnFoot) return;
        bool may = P.Now.Pedalling && P.Now.Easing == Easing.None && G.Doing == Doing.Riding && P.Said == null && Pane == Pane.None && P.Training.Run == null && P.Bike.Pretend == null && P.Bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & Parts.Slope) != 0);
        _easy = may ? _easy + dt : 0; if (_easy < 15) return;
        _tried = _along = true; _part = -1; P.Check = new(); P.Put("New bike! Just keep riding: for one minute the pedals get heavier and lighter, to see whether it does what the game asks.");
    }

    /// <summary>Heart straps, power meters, clickers and controllers: what is paired and what is around. The looking goes on for as long as this is open.</summary>
    bool _others; public void Others() { _others = true; Pane = Pane.Trainer; }
    void Others(int x, int y)
    {
        var b = P.Bike; b.Looking(); var paired = b.Devices; var around = b.Around.Where(f => f.Name != "" && paired.All(d => d.Address != f.Address)).ToArray(); Sheet2(x, y, "Your devices"); int lx = x + 14, w = AllW - 28, ly = y + 50;
        void Row(string name, string about, int ink, string verb, Action does)
        {
            D.Raised(lx, ly, w, 34); D.Text(D.Plain, D.Plain.Break(name, 150)[0], lx + 12, ly + 3, Tint.White, true, 2); D.Text(D.Plain, D.Plain.Break(about, 195)[0], lx + 330, ly + 3, ink, true, 2); int bx = lx + w - 114; bool on = D.Place(bx, ly + 3, 108, 28, new Option(verb, name, () => { does(); Changed?.Invoke(); })); D.Raised(bx, ly + 3, 108, 28, on); D.Middle(D.Plain, verb, bx, ly + 3, 108, on ? Tint.White : Tint.Orange, true, 2); ly += 37;
        }
        void Head(string s) { D.Text(D.Bold, s, lx + 4, ly, Tint.Orange, true, 2); ly += 32; }
        Head("Yours"); if (paired.Length == 0) D.Text(D.Plain, "Nothing yet.", lx + 12, ly + 3, Tint.White, true, 2);
        int mine = Math.Clamp(paired.Length, 4, 6); foreach (var d in paired.Take(mine)) Row(d.Name, d.Stage == DeviceStage.Ready ? Does(d.Can) + (d.Battery >= 0 ? $", battery {d.Battery}%" : "") : d.Words, d.Stage == DeviceStage.Ready ? Tint.Green : Tint.Yellow, "Forget", () => b.Forget(d.Address));
        ly = y + 50 + 32 + mine * 37 + 4; Head("Around you");
        if (around.Length == 0) Words(b.Trouble ?? "Looking. Put the strap on, or press a button on the controller, to wake it.", lx + 12, ly + 3, w - 24, b.Trouble != null ? 0xFF6040 : Tint.White);
        foreach (var f in around.Take(7 - mine)) Row(f.Name, Kind(f), 0xD8D0B0, "Add", () => b.Pair(f));
        Large(lx + w / 2 - 140, y + AllH - 62, 280, _fromAll ? "Back" : "The trainer", () => { if (_fromAll) Shut(); else _others = false; }); Cross(x, y);

        static string Does(Parts can) => string.Join(", ", new[] { (Parts.Slope, "hills"), (Parts.Power, "power"), (Parts.Cadence, "legs"), (Parts.Heart, "heart"), (Parts.Steering, "steering"), (Parts.Buttons, "buttons"), (Parts.Fan, "wind"), (Parts.Tilt, "tilts") }.Where(p => (can & p.Item1) != 0).Select(p => p.Item2));
        static string Kind(Found f) => Rider.Bike.Tongues.AllTongues.Kind(f.Name) is { } special ? special : f.Services.Contains(Ids.FitnessMachine) || Rider.Bike.Tongues.AllTongues.Brakes(f) ? "a trainer" : f.Services.Contains(Ids.CyclingPower) ? "tells power" : f.Services.Contains(Ids.HeartRate) ? "a heart strap or watch" : f.Services.Contains(Ids.SpeedCadence) ? "tells speed or legs" : "a controller with buttons";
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
