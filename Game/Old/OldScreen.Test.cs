using Rider.Bike;
using Rider.Bike.Sim;

namespace Rider.Game.Old;

/// <summary>
/// The guided test of a trainer (<see cref="Guided"/>) over the whole picture, on the first page as in a ride: it is read from the saddle, two metres away, whatever size the interface has.
/// While it is open the game stands still behind it and asks nothing of the trainer.
/// </summary>
sealed partial class OldScreen
{
    Guided? _test; IPedals? _keysBefore; int _around; double _began, _walked; string _sent = "", _kept = ""; (Guided.Stage, bool, bool) _stood; const int Wrong1 = 0xFF6040, Quiet = 0xD8D0B0;
    /// <summary>For whoever films it.</summary>
    public Guided? Test1 => _test;
    /// <summary>What the test has found so far, after every step, for the report.</summary>
    public Action<string>? Tested;
    /// <summary>A key steers just now, told by whoever reads the keyboard.</summary>
    public bool SteersByKey;

    public void TestTrainer()
    {
        _test ??= new(P.Bike); if (_test.Now == Guided.Stage.Ready) _sent = ""; P.Check = null; Pane = Pane.Test; D.Forget(); _painted = -1; if (P.Testing) return;
        // the keys let go of the bike, or the trainer would stay light
        P.Testing = true; _keysBefore = P.Bike.Pretend; P.Bike.Pretend = null;
    }
    /// <summary>Esc, Back and the cross. The first one ends the test, and only the next one shuts the window.</summary>
    /// <returns>Whether the window stays.</returns>
    bool TestStays()
    {
        if (_test is { Now: Guided.Stage.Riding or Guided.Stage.Question }) { _test.Halt(); D.Forget(); _painted = -1; return true; }
        LeaveTest(); return false;
    }
    void LeaveTest()
    {
        if (!P.Testing) return; P.Testing = false; _test?.Halt(); if (_test is { Now: Guided.Stage.Done } t && t.Judge(Guided.Part.Hills).Is != Guided.Verdict.NotTried) { P.Bike.Settings.Checked = true; Changed?.Invoke(); }
        // on the first page nobody holds the keys, and whoever pedals keeps the bike
        if (First is not { Open: true } && First?.Keys != false && P.Bike.Pretend == null) P.Bike.Pretend = _keysBefore; _keysBefore = null;
    }

    /// <summary>Every frame while it is open: the test goes on, and it alone tells the trainer what to do.</summary>
    void StepTest(float dt)
    {
        if (!P.Testing) return; if (Pane != Pane.Test || _test is not { } t) { LeaveTest(); return; }
        t.Keys = SteersByKey; t.Step(dt); P.Bike.Ask(t.Ask); if (t.Now == Guided.Stage.Ready && t.Trainer is not { Stage: DeviceStage.Ready }) P.Bike.Looking();
        // in a ride keys and paddles go through the buttons as in every window
        if (First is not { Open: true } && !t.Steering && MathF.Abs(P.Bike.Now.Steer) > .6f) { if (_clock > _walked) { _walked = _clock + .35; _walksFirst = true; D.Step(P.Bike.Now.Steer < 0 ? -1 : 1, 0); _painted = -1; } } else _walked = 0;
        var stands = (t.Now, t.Lost, t.Trainer is { Stage: DeviceStage.Ready }); if (stands != _stood) { _stood = stands; D.Forget(); _painted = -1; } string now = $"{t.Now} {t.Step1} {t.News} {t.Lost}"; if (now != _kept && t.Now != Guided.Stage.Ready) { _kept = now; Tested?.Invoke(t.Text()); }
    }
    /// <summary>A button while the window is open. False when it goes through the window as everywhere.</summary>
    bool TestTakes(ref Bike.Press press)
    {
        if (_test!.Steering && _test.Pressed(press)) return true;
        if (press is Bike.Press.ShiftUp or Bike.Press.ShiftDown) { if (!P.Bike.Settings.LeversChoose) return true; press = press == Bike.Press.ShiftUp ? Bike.Press.Right : Bike.Press.Left; }
        // the press that started it, given twice, doesn't skip the first step
        return press == Bike.Press.Ok && _test.Now == Guided.Stage.Riding && _clock - _began < 1.5 || press is not (Bike.Press.Left or Bike.Press.Right or Bike.Press.Up or Bike.Press.Down or Bike.Press.UTurn or Bike.Press.Ok or Bike.Press.Back);
    }

    // ---- the pages. Everything is measured against a picture 540 lines high, so all three sizes of the interface show the same

    int U(float v) => (int)MathF.Round(v * Tall / 540f); int Body => Tall < 700 ? 2 : Tall < 1000 ? 3 : 4; int Fine => Tall < 1000 ? 2 : 3;
    /// <summary>Broken into lines at any size. How far down it went.</summary>
    int Told1(string s, int x, int y, int w, int ink, int big, Face? f = null, bool middle = false) { f ??= D.Plain; foreach (string line in f.Break(s, w / big)) { if (middle) D.Middle(f, line, x, y, w, ink, true, big); else D.Text(f, line, x, y, ink, true, big); y += 14 * big; } return y; }
    void Key1(int x, int y, int w, string text, Action does, bool may = true) { int h = U(46), big = Body; while (big > 1 && D.Bold.Wide(text) * big > w - U(12)) big--; bool on = may && D.Place(x, y, w, h, new Option(text, "", () => { does(); _painted = -1; })); D.Raised(x, y, w, h, on); D.Middle(D.Bold, text, x, y + (h - 15 * big) / 2, w, !may ? Tint.Grey : on ? Tint.White : Tint.Orange, true, big); }
    void Keys1(params (string Text, Action Does, bool May)[] all) { int x = U(24), w = W - 2 * x, gap = U(10), each = (w - gap * (all.Length - 1)) / all.Length, y = Tall - U(66); for (int i = 0; i < all.Length; i++) Key1(x + i * (each + gap), y, each, all[i].Text, all[i].Does, all[i].May); }

    void TestPage()
    {
        var t = _test!; int m = U(10); D.Only(); D.Cover(0, 0, W, Tall); D.Framed(m, m, W - 2 * m, Tall - 2 * m); D.Rule(m + 6, U(52), W - 2 * m - 12); int x = U(24), w = W - 2 * x, y = U(20);
        bool rides = t.Now == Guided.Stage.Riding; D.Text(D.Bold, rides ? $"Step {t.Step1} of {Guided.Steps.Length}: {Guided.Steps[t.Step1 - 1]}" : "Trainer test", x, y, Tint.Orange, true, Body); if (rides) D.Right(D.Plain, t.Remaining < 50 ? "nearly done" : $"{MathF.Ceiling(t.Remaining / 60):0} min left", x + w, y, Quiet, true, Body);
        switch (t.Now) { case Guided.Stage.Ready: if (t.Trainer is { Stage: DeviceStage.Ready }) TestReady(t, x, w); else TestLooks(t, x, w); break; case Guided.Stage.Riding: TestRides(t, x, w); break; case Guided.Stage.Question: TestAsks(t, x, w); break; default: TestDone(t, x, w); break; }
    }

    void TestReady(Guided t, int x, int w)
    {
        var it = t.Trainer!.Value; bool hills = (it.Can & (Parts.Slope | Parts.FixedPower)) != 0; int y = Told1($"{it.Name} is there" + (it.Firmware != "" ? $", firmware {it.Firmware}" : ""), x, U(64), w, hills ? Tint.Green : Tint.Yellow, Body, D.Bold);
        if (P.Now.OnFoot || P.Bike.Now.OnFoot) y = Told1("You are on foot just now. Turn the camera off first, with J or on the first page.", x, y, w, Wrong1, Body); else if (P.Bike.Calibration.Running) y = Told1("It is being calibrated. Wait for the end of that.", x, y, w, Wrong1, Body); else if (!hills) y = Told1("It takes no orders from here. Ride the test all the same: the file says why.", x, y, w, Wrong1, Body);
        foreach (string s in new[] { "Four minutes on the bike. This page says what to do now and what comes next: easy pedalling, two short hills, a low power, one stop, slow legs.", "First choose an easy gear: small ring in front, a middle one at the back. Stay in it.", "Esc or Back ends it at once, and the pedals go light." }) y = Told1(s, x, y + U(7), w, Tint.White, Body);
        Told1("The file at the end holds watts and cadence, and your one-hour power can be worked out from it. It holds no name and no weight.", x, Tall - U(74) - 28 * Fine, w, Quiet, Fine);
        Keys1(("Start", () => { _began = _clock; _sent = ""; t.Start(); }, t.May), ("Close", Shut, true));
    }

    /// <summary>No trainer: how to get one, and what is around. The report can be saved here too, since this may be the very thing that doesn't work.</summary>
    void TestLooks(Guided t, int x, int w)
    {
        var b = P.Bike; int y = Told1("No trainer is connected yet", x, U(64), w, Tint.Yellow, Body, D.Bold);
        foreach (string s in new[] { "1. Plug it in and turn the pedals once, to wake it.", "2. Close Zwift, the Wahoo app and others that hold on to it, on the phone too.", "3. Wait until its name shows here, then choose Mine." }) y = Told1(s, x, y + U(4), w, Tint.White, Body);
        y += U(10); int high = U(44); if (b.Trouble is { } wrong) y = Told1(wrong, x, y, w, Wrong1, Body);
        foreach (var d in b.Devices.Where(d => d.Stage != DeviceStage.Ready).Take(1)) y = Told1($"{d.Name}: {d.Words}", x, y, w, Tint.Yellow, Fine) + U(4);
        var around = b.Around.Where(f => f.Name != "").Take(3).ToArray(); if (around.Length != _around) { _around = around.Length; D.Forget(); _painted = -1; } if (around.Length == 0 && b.Trouble == null) Told1("Looking" + Dots, x, y, w, Quiet, Body);
        foreach (var f in around) { if (y + high > Tall - U(74) - 14 * Fine) break; D.Sunk(x, y, w, high - U(4)); D.Text(D.Plain, D.Plain.Break(f.Name, (w - U(200)) / Body)[0], x + U(10), y + (high - 15 * Body) / 2, Tint.White, true, Body); int bw = U(130), bx = x + w - bw - U(3), by = y + U(3), bh = high - U(10); bool on = D.Place(bx, by, bw, bh, new Option("Mine", f.Name, () => { b.Pair(f); Changed?.Invoke(); _painted = -1; })); D.Raised(bx, by, bw, bh, on); D.Middle(D.Bold, "Mine", bx, by + (bh - 15 * Body) / 2, bw, on ? Tint.White : Tint.Orange, true, Body); y += high; }
        if (_sent != "") Told1(_sent, x, Tall - U(72) - 14 * Fine, w, Tint.Green, Fine);
        Keys1(("Save a report", SendTest, Reports != null), ("Close", Shut, true));
    }

    void TestRides(Guided t, int x, int w)
    {
        var b = P.Bike.Now; bool stop = t.Do == "STOP", bad = t.Lost; int large = Tall < 700 ? 4 : Tall < 1000 ? 5 : 8, side = U(130), y = U(62);
        if (stop) C.Fill(x, y - U(2), w, U(130), 0xB01010, 170); else if (t.Warns) C.Fill(x, y - U(2), w, U(130), 0x806000, 110);
        D.Text(D.Bold, t.Do, x + U(8), y + U(4), bad || stop ? Tint.White : t.Idle ? Tint.Yellow : Tint.Green, true, stop ? large + 1 : large); Told1(t.Say, x + U(8), y + U(70), w - (bad || t.Idle ? 0 : side) - U(16), Tint.White, Body);
        if (!bad && !t.Idle && !stop) D.Middle(D.Bold, $"{MathF.Ceiling(MathF.Max(0, t.Left)):0}", x + w - side, y + U(20), side, t.Warns ? Tint.Yellow : Tint.White, true, large + 2);
        // how much of this is over, or in the slow step one turn of the legs
        y = U(198); if (t.Turn is { } turn) { D.Bar(x, y, w, U(20), turn, 0xE0A020, 0x23201B); } else D.Bar(x, y, w, U(12), t.Idle || bad || stop ? 0 : t.Share, 0x35A045, 0x23201B);
        y = U(226); int gap = U(8), each = (w - 3 * gap) / 4, high = U(92); int n = 0;
        void Tile(string value, string name, int ink = Tint.White) { int tx = x + n++ * (each + gap); D.Sunk(tx, y, each, high); int big = large; while (big > 2 && D.Bold.Wide(value) * big > each - U(10)) big--; D.Middle(D.Bold, value, tx, y + U(33) - 7 * big, each, ink, true, big); D.Middle(D.Plain, name, tx, y + high - 15 * Body, each, Tint.Orange, true, Body); }
        bool here = b.Connected; Tile(here ? $"{b.Watts:0}" : "-", "watts"); Tile(here && (b.Live & Parts.Cadence) != 0 ? $"{b.Cadence:0}" : "-", "turns a min"); Tile(b.FixedWatts > 0 ? $"{b.FixedWatts:0} W" : b.FeltSlope > .002f ? $"{b.FeltSlope * 100:0.0}%" : "flat", b.FixedWatts > 0 ? "it holds" : "the hill", b.FixedWatts > 0 || b.FeltSlope > .002f ? 0xFFB060 : Tint.White); Tile(b.WheelSpeed > 0 ? $"{b.WheelSpeed * 3.6f:0}" : "-", "km/h");
        y = U(328); D.Sunk(x, y, w, U(42)); D.Text(D.Bold, t.Next, x + U(10), y + (U(42) - 15 * Body) / 2, t.Warns ? Tint.Yellow : Tint.White, true, Body);
        if (t.News != "") Told1(t.News, x + U(4), U(382), w - U(8), t.News.Contains(": works") ? Tint.Green : t.News.Contains(": not right") ? Wrong1 : Quiet, Body);
        Keys1(("Skip this", t.Skip, !bad), ("Again: " + t.Again1, t.Again, !bad), ("Stop the test", Shut, true));
    }

    void TestAsks(Guided t, int x, int w)
    {
        int y = Told1("That was all of the riding. One question:", x, U(64), w, Tint.Green, Body, D.Bold);
        y = Told1("Was another app for the bike open during the test, on this computer or on a phone? The Wahoo app or Zwift, for example.", x, y + U(12), w, Tint.White, Body); if (t.News != "") Told1(t.News, x, U(382), w, t.News.Contains(": works") ? Tint.Green : t.News.Contains(": not right") ? Wrong1 : Quiet, Body);
        Keys1(("No", () => t.Answer("no"), true), ("Yes", () => t.Answer("yes"), true), ("I don't know", () => t.Answer("not known"), true));
    }

    void TestDone(Guided t, int x, int w)
    {
        // the largest letters with which all of it fits
        int big = Body + 1, y = U(58), line, name, word; bool saved = _sent != ""; string head = t.Halted ? "Stopped. The pedals are light again." : t.AllGood ? "Done. All of it works." : "Done. Thank you!", file = saved ? _sent : "Now save a report. It puts one file on your desktop.", then = saved ? "Send this file to whoever gave you the game. Then you are done." : "To ride one part again, choose its line above.";
        do { big--; line = 14 * big + U(1); name = Guided.Parts1.Max(p => D.Plain.Wide(Guided.Title(p))) * big + U(14); word = D.Bold.Wide("Not right") * big + U(12); } while (big > 2 && y + U(12) + line * (1 + Lower() + Guided.Parts1.Sum(p => D.Plain.Break(t.Judge(p).Say, (w - name - word) / big).Count)) > Tall - U(70));
        int Lower() => D.Bold.Break(file, w / big).Count + D.Plain.Break(then, w / big).Count;
        Told1(head, x, y, w, t.AllGood ? Tint.Green : Tint.White, big, D.Bold); y += line + U(2);
        foreach (var part in Guided.Parts1)
        {
            var (is_, say) = t.Judge(part); int ink = is_ == Guided.Verdict.Works ? Tint.Green : is_ == Guided.Verdict.NotRight ? Wrong1 : Tint.Grey, left = x + name + word, room = x + w - left; var lines = D.Plain.Break(say, room / big); int step = Guided.StepOf(part), h = lines.Count * line;
            bool on = part != Guided.Part.Connection && D.Place(x - U(6), y, w + U(12), h, new Option("Ride it again", Guided.Steps[step], () => { _sent = ""; _began = _clock; t.Only(step); _painted = -1; })); if (on) C.Fill(x - U(6), y, w + U(12), h, 0x7A6A54, 90);
            D.Text(D.Plain, Guided.Title(part), x, y, on ? Tint.White : Tint.Orange, true, big); D.Text(D.Bold, Guided.Word(is_), x + name, y, ink, true, big); for (int i = 0; i < lines.Count; i++) D.Text(D.Plain, lines[i], left, y + i * line, Tint.White, true, big); y += h;
        }
        y = Math.Max(y + U(5), Tall - U(76) - Lower() * line); C.Fill(x - U(6), y - U(3), w + U(12), Tall - U(70) - y, saved ? 0x205020 : 0x5A4010, 110);
        y = Told1(file, x, y, w, saved ? Tint.White : Tint.Yellow, big, D.Bold);
        Told1(then, x, y, w, saved ? Tint.Yellow : Quiet, big);
        D.Prefer(); Keys1((saved ? "Save it again" : "Save a report", SendTest, Reports != null), ("Whole test again", () => { _sent = ""; _began = _clock; t.Start(); }, t.May), ("Close", Shut, true));
    }
    void SendTest() { if (_test is not { } t) return; Tested?.Invoke(t.Text()); SaveReport(); _sent = (_reported ?? "").Replace("Saved on", "On").Replace("Saved in", "In"); }

    /// <summary>In a ride: the world stands dark behind it.</summary>
    void PaintTest() { D.Walks = _walksFirst; D.Begin(_hand, _clock); C.Fill(0, 0, W, Tall, 0x0A0704, 160); TestPage(); C.Whole(); D.End(); if (D.Clicked) _painted = -1; }
}
