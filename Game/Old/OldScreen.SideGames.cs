namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>Short games are offered on a ride now and then, and whether the gear buttons play them.</summary>
    public bool SideGames { get; set; } = true; public bool SideLevers { get; set; }
    /// <summary>The best score of each game, by its name. All that is ever kept of them.</summary>
    public Dictionary<string, int> SideBest { get; set; } = [];
}

/// <summary>The short games beside a ride: a panel low on one side, with letters for somebody a metre and a half away. Its left half is the left button, its right half the right one, for the mouse too.</summary>
sealed partial class OldScreen
{
    const int Sea = 0x2F6FB8, Rust = 0xB8621C, Good1 = 0x2E8B2E, Bad1 = 0xA02018;
    /// <summary>How often it was painted, for whoever takes pictures of it.</summary>
    public int SidePaints { get; private set; }

    void SideGame()
    {
        if (P.Side is not { Shown: true } g || Pane != Pane.None) return; SidePaints++; C.Half = !Large2; PaintSide(g); C.Half = false;
    }

    void PaintSide(SideGames g)
    {
        // the small interface has finer lines, not smaller games
        bool fine = !C.Half && Tall > 900; int U(int v) => fine ? v * 3 / 2 : v; int B(int big) => fine ? big * 3 / 2 : big;
        // where the tabs are not
        bool offer = g.Stage == PastimeStage.Offer; int w = U(400), h = U(offer ? 176 : 272), x = _away ? W - w - U(8) : U(8), y = Bottom1 - h - U(8), in_ = U(12), iw = w - 2 * in_, foot = U(48), fy = y + h - foot - U(10);
        D.Cover(x, y, w, h); D.Framed(x, y, w, h);
        void Mid2(string s, int ty, int ink, int big = 2) => D.Middle(D.Bold, s, x, ty, w, ink, true, B(big));
        int Lines(string s, int tx, int ty, int tw, int ink, int big = 2) { var all = D.Bold.Break(s, tw / B(big)); foreach (string l in all) { D.Middle(D.Bold, l, tx, ty, tw, ink, true, B(big)); ty += 13 * B(big); } return ty; }
        void Half(Bike.Press press, string says, int ground, string verb)
        {
            bool left = press == Bike.Press.Left; int half = (iw - U(8)) / 2, bx = left ? x + in_ : x + in_ + half + U(8); bool on = D.Over(bx, fy, half, foot); D.Raised(bx, fy, half, foot, on); C.Fill(bx + 3, fy + 3, half - 6, foot - 6, ground, on ? 255 : 215);
            int ax = left ? bx + U(16) : bx + half - U(16), ay = fy + foot / 2, a = U(9); for (int i = 0; i <= a; i++) C.Fill(left ? ax - a / 2 + i : ax + a / 2 - i, ay - i, 1, 2 * i + 1, Tint.White);
            int room = half - U(30), big = D.Bold.Wide(says) * B(2) > room ? B(1) : B(2); D.Middle(D.Bold, says, left ? bx + U(28) : bx + U(2), fy + (foot - D.Bold.Up * big) / 2 - big, room, Tint.White, true, big);
            D.Place(left ? x : x + w / 2, y, w - w / 2, h, new Option(verb, g.Name, () => g.Press(press)));
        }
        void Time(int ty, int ink) => D.Bar(x + in_, ty, iw, U(8), g.Left / g.Whole, ink, 0x23201B);

        if (offer)
        {
            Enlarged(Art[g.Icon], x + in_, y + U(16), U(72), U(64), B(2)); int tx = x + in_ + U(76), tw = iw - U(76); D.Middle(D.Bold, "A quick game?", tx, y + U(16), tw, Tint.White, true, B(2)); D.Middle(D.Bold, g.Name, tx, y + U(46), tw, Tint.Yellow, true, B(2));
            Time(y + U(92), Tint.Orange); Half(Bike.Press.Left, "No thanks", 0x4A4238, "Skip"); Half(Bike.Press.Right, "Play", Good1, "Play"); return;
        }
        // the head: the name, or what is running, and the score
        D.Text(D.Bold, g.Name, x + in_, y + U(12), Tint.Orange, true, B(2)); if (g.Stage != PastimeStage.Result) { string s = $"{g.Score}"; D.Right(D.Bold, s, x + w - in_, y + U(12), g.Doubles ? Tint.Yellow : Tint.White, true, B(2)); string by = g.Stage != PastimeStage.Playing ? "" : g.Answer != Bike.Press.None ? g.Gain == 0 ? "" : $"{g.Gain:+0;-0} " : g.Doubles ? "x2 " : ""; D.Right(D.Bold, by, x + w - in_ - D.Bold.Wide(s) * B(2), y + U(12), by.StartsWith('+') ? 0x60E060 : by.StartsWith('-') ? 0xFF6A50 : Tint.Orange, true, B(2)); }
        int top = y + U(58), room2 = fy - top - U(6);
        switch (g.Stage)
        {
            case PastimeStage.Ready:
                Time(y + U(44), Tint.Orange); int ly = Lines(SideGames.About[(int)g.Game].How, x + in_, top + U(8), iw, Tint.White); Mid2(g.Waits ? "Waiting" : $"{MathF.Ceiling(g.Left):0}", ly + U(10), Tint.Yellow, g.Waits ? 2 : 4); break;
            case PastimeStage.Result:
                Mid2(g.NewBest ? "New best!" : $"Best {g.Best}", top - U(4), g.NewBest ? Tint.Yellow : Tint.Grey); Mid2($"{g.Score}", top + U(24), Tint.White, 4); Lines(g.Verdict, x + in_, top + U(82), iw, 0xE8DCB8); Time(y + U(44), 0x6E6250);
                D.Place(x, y, w, h, new Option("Close", g.Name, () => g.Press(Bike.Press.Right))); Mid2("Any button: ride on", y + h - U(42), 0x8C8272); return;
            default:
                Time(y + U(44), g.Left < 10 ? Tint.Orange : 0x3E7BD0);
                if (g.Waits) { Mid2("The game waits", top + U(50), Tint.Yellow); break; }
                if (g.Game == Pastime.Wheel) { Wheel(); break; }
                if (g.Notice != "") { Mid2(g.Notice, top + U(44), Tint.Yellow); break; }
                Question(g.Ask!); break;
        }
        bool plays = g.Stage == PastimeStage.Playing && !g.Waits, told = plays && g.Answer != Bike.Press.None; var ask = g.Ask;
        if (g.Stage == PastimeStage.Ready || g.Waits) { Mid2("Back leaves. So does waiting.", fy + foot / 2 - U(12), 0x8C8272); return; }
        // both buttons do the same to the wheel, so they are one
        if (g.Game == Pastime.Wheel) { D.Raised(x + in_, fy, iw, foot, D.Over(x, y, w, h)); C.Fill(x + in_ + 3, fy + 3, iw - 6, foot - 6, told ? g.Right ? Good1 : Bad1 : Sea, 225); Mid2(told ? g.Right ? "On the green!" : "Missed" : "Any button: stop!", fy + (foot - D.Bold.Up * B(2)) / 2 - U(2), Tint.White); D.Place(x, y, w, h, new Option("Stop", "the wheel", () => g.Press(Bike.Press.Right))); return; }
        // the right side turns green once somebody has answered, and theirs red if it was the other one
        int Ground(Bike.Press p, int plain) => !told ? plain : p == ask!.Right ? Good1 : p == g.Answer ? Bad1 : 0x3A342B;
        string Says(SideCard c, string way) => c.Icon != "" ? way : c.Name; Half(Bike.Press.Left, Says(ask!.A, "This one"), Ground(Bike.Press.Left, Sea), "Choose"); Half(Bike.Press.Right, Says(ask.B, "This one"), Ground(Bike.Press.Right, Rust), "Choose");

        void Question(SideAsk q)
        {
            bool done = g.Answer != Bike.Press.None;
            if (q.Middle != "") { Enlarged(Art[q.Middle], x + in_, top, iw, room2, B(3)); if (done) Mid2(g.Right ? "" : "Oops", top, 0xFF6A50); return; }
            if (q.A.Icon == "")
            {
                int n = D.Bold.Break(q.Text, iw / B(2)).Count, ty = top + (room2 - (n + 1) * 13 * B(2) - U(6)) / 2; ty = Lines(q.Text, x + in_, ty, iw, Tint.White); if (done) Mid2(q.After, ty + U(6), g.Right ? 0x60E060 : 0xFF7A60, D.Bold.Wide(q.After) * B(2) > iw ? 1 : 2); return;
            }
            Mid2(q.Text, top - U(2), Tint.White, D.Bold.Wide(q.Text) * B(2) > iw ? 1 : 2); C.Fill(x + w / 2, top + U(26), 1, room2 - U(28), 0x6E6250);
            foreach (var (c, left) in new[] { (q.A, true), (q.B, false) })
            {
                int cw = iw / 2 - U(6), cx = left ? x + in_ : x + w - in_ - cw; Enlarged(Art[c.Icon], cx, top + U(24), cw, U(66), B(2)); var name = D.Bold.Break(c.Name, cw / B(2)); bool large = name.Count <= 2 && name.All(l => D.Bold.Wide(l) * B(2) <= cw);
                if (done) D.Middle(D.Bold, c.After, cx, top + U(94), cw, (q.Right == Bike.Press.Left) == left ? 0x60E060 : 0xD8CDB0, true, D.Bold.Wide(c.After) * B(2) > cw ? B(1) : B(2)); else Lines(c.Name, cx, top + U(name.Count == 2 ? 90 : 94), cw, Tint.Yellow, large ? 2 : 1);
            }
        }
        void Wheel()
        {
            int r = room2 / 2 + U(2), mx = x + w / 2, my = top + room2 / 2; bool done = g.Answer != Bike.Press.None; float half = g.Wide / 2;
            for (int v = -r; v <= r; v++) for (int u = -r; u <= r; u++)
            {
                float d = MathF.Sqrt(u * u + v * v) / r; if (d > 1 || d < 0.66f) continue; float turn = MathF.Atan2(u, -v) / MathF.Tau, off = MathF.Abs(turn - g.Green); off -= MathF.Floor(off); off = MathF.Min(off, 1 - off); bool green = off <= half;
                C.Dot(mx + u, my + v, d > 0.96f ? 0x0E0E0C : green ? d > 0.74f ? 0x2FC22F : 0x1C7A1C : d > 0.74f ? 0x3C3833 : 0x9C978C);
            }
            System.Numerics.Vector2 On(float turn, float far) { var (s, c) = MathF.SinCos(turn * MathF.Tau); return new(mx + s * r * far, my - c * r * far); }
            for (int i = 0; i < 12; i++) C.Line(On(g.Valve + i / 12f, 0.08f), On(g.Valve + i / 12f, 0.66f), U(1), 0x8C8880); C.Disc(mx, my, U(6), 0xB8B2A6);
            C.Line(On(g.Valve, 0.5f), On(g.Valve, 0.98f), U(8), 0x0E0E0C); C.Line(On(g.Valve, 0.52f), On(g.Valve, 0.96f), U(5), done ? g.Right ? 0x80FF80 : 0xFF5030 : Tint.Yellow);
        }
    }

    /// <summary>A small picture made larger, pixel for pixel, in the middle of a box.</summary>
    void Enlarged(Sprite? s, int x, int y, int w, int h, int big)
    {
        if (s == null) return; if (C.Half) big = Math.Max(2, big & ~1); while (big > (C.Half ? 2 : 1) && (s.W * big > w || s.H * big > h)) big--; x += (w - s.W * big) / 2; y += (h - s.H * big) / 2;
        for (int v = 0; v < s.H; v++) for (int u = 0; u < s.W; u++) { uint p = s[u, v]; if (p >> 24 > 100) C.Square(x + u * big, y + v * big, big, (int)((p & 255) << 16 | p & 0xFF00 | p >> 16 & 255)); }
    }

    [Section("Game", 52, "Games")]
    void SideOptions(int x)
    {
        Tick(x, "Offer short games", "A minute with two buttons, every six minutes at most. Whoever doesn't answer is left alone.", _wants.SideGames, () => _wants.SideGames = !_wants.SideGames);
        Tick(x, "Gear buttons play too", "For a clicker that only knows harder and easier. They still change gear.", _wants.SideLevers, () => _wants.SideLevers = !_wants.SideLevers);
        if (P.Side is not { } g) return; bool may = P.JustRiding || P.SideRides?.Invoke() == true;
        for (int i = 0; i < SideGames.About.Length; i++) { var kind = (Pastime)i; var about = SideGames.About[i]; int best = _wants.SideBest.GetValueOrDefault(about.Name); Go(x, about.Name, may ? about.How : "Start a ride first.", best > 0 ? $"best {best}" : "", Tint.Yellow, "Play", () => { Shut(); g.Begin(kind); }, may); }
    }
}
