using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Tongues;

/// <summary>Buttons, shifters and paddles on the handlebar.</summary>
public static class HandTests
{
    static Gathering With(params IRadio[] things) { var g = new Gathering(new() { VirtualGears = false }, things); g.Go(4); g.Presses.Clear(); return g; }
    static void Expect(Gathering g, string what, params Press[] want) { Check.That(g.Presses.SequenceEqual(want), $"{what}: got {string.Join(' ', g.Presses)}, expected {string.Join(' ', want)}"); g.Presses.Clear(); }
    static readonly Press[] LeftHand = [Press.Up, Press.Left, Press.Right, Press.Down, Press.ShiftDown, Press.Map], RightHand = [Press.Action1, Press.Action2, Press.Ok, Press.Back, Press.ShiftUp, Press.Map];

    static void PlayPair(bool secretive)
    {
        var l = new SimPlay("sim:l", true, secretive); var r = new SimPlay("sim:r", false, secretive); var g = With(l, r);
        Check.That(g.Link.Devices.All(d => d.Stage == DeviceStage.Ready && d.Can.HasFlag(Parts.Buttons | Parts.Steering)), "both hands ready");
        Check.That(l.Agreed == (secretive ? 1 : 0) && r.Agreed == l.Agreed, $"keys agreed on {l.Agreed} times");
        Check.That(!secretive || l.Told[^1].Data.Length == 72, "our key was sent");
        for (var i = 2; i <= 7; i++)
        {
            l.Down.Add(i); g.Go(1); l.Down.Clear(); g.Go(.3); Expect(g, "left " + i, LeftHand[i - 2]);
            r.Down.Add(i); g.Go(1); r.Down.Clear(); g.Go(.3); Expect(g, "right " + i, RightHand[i - 2]);
        }
        l.Down.Add(2); g.Go(.2); l.Down.Add(6); g.Go(.2); l.Down.Clear(); g.Go(.2); Expect(g, "a second one while the first is held", Press.Up, Press.ShiftDown);
        l.Paddle = -100; g.Go(.2); Check.Near(g.Link.Now.Steer, -1, .01, "left paddle out"); l.Paddle = 60; g.Go(.2); Check.Near(g.Link.Now.Steer, 0, .01, "left paddle in"); Check.Near(g.Link.Now.Brake, .6, .01, "left paddle brakes"); l.Paddle = 0; g.Go(.2);
        r.Paddle = 50; g.Go(.2); Check.Near(g.Link.Now.Steer, .5, .01, "right paddle out"); r.Paddle = -100; g.Go(.2); Check.Near(g.Link.Now.Brake, 1, .01, "right paddle brakes"); Check.Near(g.Link.Now.Steer, 0, .01, "and doesn't steer"); r.Paddle = 5; g.Go(.2); Check.Near(g.Link.Now.Steer + g.Link.Now.Brake, 0, .001, "a resting hand");
        g.Go(20); Expect(g, "nothing by itself");
    }
    public static void PlayInTheClear() => PlayPair(false);
    public static void PlayBehindASecret() => PlayPair(true);

    public static void PlayDroppedWhileHeld()
    {
        foreach (var secretive in new[] { false, true })
        {
            var r = new SimPlay("sim:r", false, secretive); var g = With(r);
            r.Down.Add(6); r.Paddle = 100; g.Go(.3); Expect(g, "held", Press.ShiftUp); Check.Near(g.Link.Now.Steer, 1, .01, "steers");
            r.Gone = true; g.Go(.2); Check.Near(g.Link.Now.Steer, 0, .001, "lost: no steering"); g.Go(5); Expect(g, "nothing while it is gone");
            r.Down.Clear(); r.Paddle = 0; r.Gone = false; g.Go(14); Expect(g, "nothing on its return"); r.Down.Add(4); g.Go(.3); Expect(g, "works again", Press.Ok);
            Check.That(r.Agreed == (secretive ? 2 : 0), "a new secret for a new connection");
        }
    }
    public static void PlayWithRubbish()
    {
        foreach (var secretive in new[] { false, true })
        {
            var l = new SimPlay("sim:l", true, secretive); var g = With(l); l.RubbishEvery = 3;
            for (var i = 0; i < 150; i++) { l.Down.Add(2 + i % 6); g.Go(.5); l.Down.Clear(); g.Go(1.2); Expect(g, $"push {i} among rubbish", LeftHand[i % 6]); Check.Near(g.Link.Now.Steer, 0, .001, "nobody steers"); }
        }
        var late = new SimPlay("sim:l", true, true) { RubbishEvery = 2 }; var h = new Gathering(new(), late); h.Go(30); late.RubbishEvery = 0; h.Go(10); h.Presses.Clear();
        late.Down.Add(3); h.Go(.3); Expect(h, "agreed in the end", Press.Left);
    }

    public static void ClickerHalves()
    {
        var r = new SimClickHalf("sim:r", false); var g = With(r);
        foreach (var (bit, p) in new[] { (0x10u, Press.Ok), (0x20u, Press.Back), (0x40u, Press.Action1), (0x80u, Press.Action2), (0x1000u, Press.ShiftUp) }) { r.Down = bit; g.Go(.5); r.Down = 0; g.Go(.3); Expect(g, $"{bit:x}", p); }
        for (var i = 0; i < 3; i++) { g.Go(200); r.Down = 0x1000; g.Go(.5); r.Down = 0; g.Go(.3); Expect(g, "after minutes without a push", Press.ShiftUp); }
        Check.That(r.Restarts is >= 9 and <= 14, $"started anew {r.Restarts} times");
        var was = r.Restarts; for (var i = 0; i < 20; i++) { g.Go(20); r.Down = 0x10; g.Go(.2); r.Down = 0; } Check.That(r.Restarts == was, "not while it is used");
        g.Go(5); g.Presses.Clear(); r.Down = 0x10; g.Go(58); Check.That(r.Restarts == was, "not while a button is held"); r.Down = 0; Expect(g, "held for a minute", Press.Ok);

        var l = new SimClickHalf("sim:l", true); g = With(l); l.Down = 0x100; g.Go(.2); l.Down = 0; g.Go(.2); Expect(g, "minus", Press.ShiftDown);
        g.Go(120); Check.That(l.Restarts == 0, "the left half is left alone"); Check.That(g.Link.Devices[0].Words.Contains("Zwift app"), "says why it stopped: " + g.Link.Devices[0].Words);
    }
    /// <summary>What the right half feels reaches us from both.</summary>
    public static void BothHalvesPressOnce()
    {
        var l = new SimClickHalf("sim:l", true) { Permit = true }; var r = new SimClickHalf("sim:r", false); var g = With(l, r);
        for (var i = 0; i < 10; i++) { r.Down = 0x1000; g.Go(.04); l.Down = 0x1000; g.Go(.05); r.Down = 0; g.Go(.04); l.Down = 0; g.Go(.05); }
        Expect(g, "ten quick ones", [.. Enumerable.Repeat(Press.ShiftUp, 10)]);
        for (var i = 0; i < 10; i++) { l.Down = 0x1000; g.Go(.04); r.Down = 0x1000; g.Go(.05); l.Down = 0; g.Go(.04); r.Down = 0; g.Go(.05); }
        Expect(g, "and the other way round", [.. Enumerable.Repeat(Press.ShiftUp, 10)]);
    }
    public static void PaddlesInBothPlaces()
    {
        var b = new Buttons(); Action<Press> none = _ => Check.That(false, "no press");
        b.Clicker([0x23, 8, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F, 0x12, 6, 0x0A, 4, 8, 0, 16, 99], none); Check.Near(b.Steer, -.5, .001, "older firmware, left out");
        b.Clicker([0x23, 8, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F, 0x1A, 4, 8, 0, 16, 99, 0x1A, 5, 8, 1, 16, 0xC8, 1], none); Check.Near(b.Steer, .5, .001, "left a half, right all the way");
    }

    public static void Di2Channels()
    {
        var s = new SimDi2("sim:di2"); s.Do(1, 1); var g = With(s); Expect(g, "a push from before we came is no news");
        Press[] want = [Press.ShiftDown, Press.ShiftUp, Press.ShiftUp, Press.ShiftDown];
        for (var c = 1; c <= 4; c++)
        {
            s.Do(c, 1); s.Again(); g.Go(.3); Expect(g, "short", want[c - 1]); s.Do(c, 1); g.Go(.1); s.Do(c, 4); g.Go(.3); Expect(g, "twice", want[c - 1], want[c - 1]);
            for (var i = 0; i < 12; i++) { s.Do(c, 2); g.Go(.1); } s.Do(c, 0); g.Go(.1); Expect(g, "held", want[c - 1]); s.Do(c, 1); g.Go(.1); Expect(g, "after a long one", want[c - 1]);
        }
        s.Do(2, 2); g.Go(.1); g.Presses.Clear(); s.Drop(); g.Go(5); Expect(g, "still held when it comes back"); s.Do(2, 0); s.Do(2, 1); g.Go(.1); Expect(g, "again", Press.ShiftUp);
        s.RubbishEvery = 3; for (var i = 0; i < 500; i++) { s.Do(1 + i % 4, i % 5 % 3); g.Go(.04); } Check.That(g.Link.Devices[0].Stage == DeviceStage.Ready, "bears rubbish");
    }

    public static void Bc2Buttons()
    {
        var s = new SimBc2("sim:bc2"); var g = With(s);
        s.Up(1); g.Go(.1); s.Up(4); g.Go(1); s.Up(3); g.Go(.1); Expect(g, "up, held", Press.ShiftUp); s.Under(1); g.Go(.1); s.Up(1); g.Go(.1); s.Under(3); s.Up(3); g.Go(.1); Expect(g, "both", Press.ShiftDown, Press.ShiftUp);
        s.Chat(); g.Go(.1); Expect(g, "somebody else's words");
        s.Up(1); g.Go(.1); g.Presses.Clear(); s.Drop(); g.Go(5); s.Up(3); g.Go(.1); s.Up(1); g.Go(.1); Expect(g, "after a drop", Press.ShiftUp); s.Up(3);
        s.RubbishEvery = 3; int up = 0, down = 0; for (var i = 0; i < 400; i++) { s.Up(1); g.Go(.06); s.Up(3); g.Go(.06); up++; if (i % 3 == 0) { s.Under(1); g.Go(.06); s.Under(3); g.Go(.06); down++; } }
        int gotUp = g.Presses.Count(p => p == Press.ShiftUp), gotDown = g.Presses.Count(p => p == Press.ShiftDown); Check.That(gotUp + gotDown == g.Presses.Count && gotUp <= up && gotDown <= down && gotUp > up / 3, $"nothing invented: {gotUp} of {up}, {gotDown} of {down}");
        // messages of a real one, as published
        var b = new Buttons(); var t = new Bc2(); var got = new List<Press>(); Said said = new();
        foreach (var x in new[] { "FEEFFFEE0206010397565E000155", "FEEFFFEE0206030398565E000158", "FEEFFFEE0206030198575E000157", "FEEFFFEE0206030398585E00015A" }) Check.That(t.Hear(new(Bc2.Line, Convert.FromHexString(x), 0), 0, ref said, b, got.Add), "ours");
        Check.That(got.SequenceEqual([Press.ShiftUp, Press.ShiftDown]), "published messages: " + string.Join(' ', got));
    }

    public static void SquareButtons()
    {
        var s = new SimSquare("sim:square"); var g = With(s);
        foreach (var (bit, p) in new[] { (0x200u, Press.Up), (0x100u, Press.Left), (0x800u, Press.Down), (0x400u, Press.Right), (2u, Press.ShiftDown), (1u, Press.ShiftDown), (0x20000u, Press.ShiftUp), (0x10000u, Press.ShiftUp), (0x1000000u, Press.Ok), (0x8000000u, Press.Back), (0x2000000u, Press.Action1), (0x4000000u, Press.Action2), (0x10000000u, Press.Action3), (0x20000000u, Press.Action4), (0x1000u, Press.UTurn), (0x2000u, Press.Map) })
        { s.Down = bit; g.Go(.1); s.Down = bit; g.Go(.1); s.Down = 0; g.Go(.1); Expect(g, $"{bit:x}", p); }
        s.Down = 0x8000; g.Go(.1); Check.Near(g.Link.Now.Steer, -1, .001, "left thumb"); s.Down = 0x80000000; g.Go(.1); Check.Near(g.Link.Now.Steer, 1, .001, "right thumb"); s.Down = 0x40004000; g.Go(.1); Check.Near(g.Link.Now.Brake, 1, .001, "both brakes"); Check.Near(g.Link.Now.Steer, 0, .001, "straight");
        s.Drop(); g.Go(.1); Check.Near(g.Link.Now.Brake, 0, .001, "lost: brakes off"); g.Go(5); Expect(g, "none of these is a press");
        s.RubbishEvery = 3; for (var i = 0; i < 600; i++) { s.Down = i % 2 == 0 ? 0x200u : 0; g.Go(.04); } Check.That(g.Presses.All(p => p == Press.Up) && g.Presses.Count is > 60 and <= 300, "nothing invented");
    }

    public static void SmallShifters()
    {
        var t = new SimThinkRider("sim:vs"); var k = new SimOnelapKey("sim:key"); var g = With(t, k);
        t.Push(true); g.Go(.1); t.Push(true); g.Go(.1); t.Push(false); g.Go(.1); Expect(g, "each push counts", Press.ShiftUp, Press.ShiftUp, Press.ShiftDown); g.Go(1);
        foreach (var (bit, p) in new[] { ((byte)1, Press.Ok), ((byte)2, Press.Left), ((byte)4, Press.ShiftUp), ((byte)8, Press.Right), ((byte)16, Press.ShiftDown) })
        { k.Click(bit); g.Go(.1); k.Click(bit); g.Go(.1); Expect(g, "two clicks", p, p); k.Hold(bit); g.Go(.1); k.Hold(bit); g.Go(1); k.Let(bit); g.Go(.1); Expect(g, "a long one", p); }
        t.RubbishEvery = k.RubbishEvery = 3; for (var i = 0; i < 300; i++) { t.Push(true); g.Go(.06); } Check.That(g.Presses.Count == 200 && g.Presses.All(p => p == Press.ShiftUp), $"nothing invented, {g.Presses.Count}"); g.Presses.Clear();
        for (var i = 0; i < 300; i++) { k.Click(8); g.Go(.06); } Check.That(g.Presses.Count == 200 && g.Presses.All(p => p == Press.Right), $"nor here, {g.Presses.Count}");
    }

    public static void FoundByName()
    {
        foreach (var n in new[] { "CYCPLUS BC2 1A2B", "SQUARE", "THINK VS01-0000285", "Onelap Key_12224", "EWWU111", "RDR8150" }) Check.That((AllTongues.Kind(n) != null), n);
        Check.That(!(AllTongues.Kind("") != null) && !(AllTongues.Kind("Living room") != null), "not everybody"); Check.That(AllTongues.List.All(t => Ids.Wanted.Contains(t.Service)), "all are looked into");
    }
    public static void AnyBytesAreSafeInAnyHand()
    {
        var random = new Random(11); Said said = new();
        foreach (var (service, make) in AllTongues.List)
        {
            var t = make(); var b = new Buttons(); Around around = default;
            for (var i = 0; i < 100000; i++)
            {
                var d = new byte[random.Next(80)]; random.NextBytes(d); if (d.Length > 2 && i % 3 > 0) { var k = new byte[] { 7, 0x23, 0x37, 0x20, 0xF3, 0xFE, 0xFF }; d[0] = k[i % k.Length]; if (i % 3 == 1) { d[1] = 0xF5; d[2] = 0x10; } }
                t.Hear(new(t.Sign, d, i), i, ref said, b, _ => { }); if (i % 100 == 0) t.Follow(around, i); Check.That(MathF.Abs(b.Steer) <= 1 && b.Brake is >= 0 and <= 1, "within bounds");
            }
        }
    }
}
