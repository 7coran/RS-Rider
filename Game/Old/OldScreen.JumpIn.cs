namespace Rider.Game.Old;

/// <summary>The quick menu (<see cref="Play.JumpIn"/>), where the short games are: big lines for somebody a metre and a half away, each with its number, and at the foot the two buttons that are enough. While it is shut, a small sign says how it opens.</summary>
sealed partial class OldScreen
{
    /// <summary>Where the ride's own things end at the bottom: above the chatbox while there is one.</summary>
    int Bottom1 => _rode ? Tall : Tall - (ChatH + 23) * (C.Half ? 2 : 1);

    void JumpPanel()
    {
        var j = P.Jump; if (Pane != Pane.None) return;
        // on a ride that just rides the games are painted with it
        if (!_rode && j.Plays) SideGame(); if (P.Side is { Shown: true }) return;
        C.Half = !Large2; if (j.Shown) JumpMenu(); else Sign(); C.Half = false;
    }

    void JumpMenu()
    {
        var j = P.Jump;
        bool fine = !C.Half && Tall > 900; int U(int v) => fine ? v * 3 / 2 : v; int B(int big) => fine ? big * 3 / 2 : big;
        // the small letters stay as they are at a desk, so they need a little more room there
        int Line = C.Half ? 34 : 28, gap = C.Half ? 26 : 18, foot = C.Half ? 56 : 46; int n = j.Rows.Length, away = Array.FindIndex(j.Rows, r => r.Away), w = U(376), h = U(40 + n * Line + (away > 0 ? gap : 0) + foot + 14), x = _away ? W - w - U(8) : U(8), y = Math.Max(U(4), Bottom1 - h - U(8)), in_ = U(10), iw = w - 2 * in_;
        D.Cover(x, y, w, h); D.Framed(x, y, w, h); D.Text(D.Bold, "Jump in", x + in_, y + U(10), Tint.Orange, true, B(2)); D.Bar(x + U(130), y + U(18), w - U(130) - in_, U(6), j.Left / Play.JumpIn.Stays, 0x6E6250, 0x23201B);
        int ry = y + U(38); for (int i = 0; i < n; i++)
        {
            var r = j.Rows[i]; int row = i; if (i == away && i > 0) { D.Text(C.Half ? D.Small : D.Plain, "On the way. Your ride waits for you.", x + in_ + U(4), ry + U(3), 0xB8AC94, true, fine ? 2 : 1); ry += U(gap); }
            bool on = i == j.At; if (on) { C.Fill(x + in_, ry, iw, U(Line - 2), Sea, 235); C.Edge(x + in_, ry, iw, U(Line - 2), Tint.Yellow); } else if (D.Over(x + in_, ry, iw, U(Line - 2))) C.Fill(x + in_, ry, iw, U(Line - 2), Tint.White, 28);
            int ty = ry + (U(Line - 2) - D.Bold.Up * B(2)) / 2 - B(1); D.Text(D.Bold, $"{i + 1}", x + in_ + U(6), ty, on ? Tint.White : 0x9C917C, true, B(2)); C.Mid(Art[r.Icon], x + in_ + U(24), ry, U(30), U(Line - 2));
            int room = iw - U(62); int big = D.Bold.Wide(r.Name) * B(2) > room ? B(1) : B(2); D.Text(D.Bold, r.Name, x + in_ + U(58), ry + (U(Line - 2) - D.Bold.Up * big) / 2 - big, on ? Tint.White : Tint.Yellow, true, big);
            D.Place(x + in_, ry, iw, U(Line - 2), new Option("Begin", r.Name, () => j.Take(row, Control.Mouse))); ry += U(Line);
        }
        // the two buttons, and what they are called on whatever was pressed last
        int fy = y + h - U(foot + 10), half = (iw - U(8)) / 2; Half(false, "Next", j.NextBy, 0x4A4238, () => { j.Hears(Control.Mouse); j.Press(Bike.Press.Left); }); Half(true, "Begin", j.TakeBy, Good1, () => j.Take(j.At, Control.Mouse));
        void Half(bool right, string says, string by, int ground, Action does)
        {
            int bx = x + in_ + (right ? half + U(8) : 0), bh = U(foot); D.Raised(bx, fy, half, bh, D.Over(bx, fy, half, bh)); C.Fill(bx + 3, fy + 3, half - 6, bh - 6, ground, 225);
            D.Middle(D.Bold, says, bx, fy + U(by == "" ? 11 : 1), half, Tint.White, true, B(2)); if (by != "") D.Middle(D.Plain, by, bx, fy + U(30), half, Tint.White, true, fine ? 2 : 1); D.Place(bx, fy, half, bh, new Option(says, "", does));
        }
    }

    /// <summary>"Jump in", or "Back to the ride" while something else is on: with the button that does it, and for the mouse.</summary>
    void Sign()
    {
        var j = P.Jump; if (P.Chess.Wanted || !(j.Away || j.Free && P.Said == null)) return; bool fine = !C.Half && Tall > 900; int U(int v) => fine ? v * 3 / 2 : v; int big = fine ? 3 : 2;
        string says = j.Away ? "Back to the ride" : "Jump in", by = j.Opener; int wide = D.Bold.Wide(says) * big, key = by == "" ? 0 : D.Plain.Wide(by) * (fine ? 2 : 1) + U(16), w = wide + key + U(28), h = U(34), x = _away ? W - w - U(8) : U(8), y = Bottom1 - h - U(8); bool over = D.Over(x, y, w, h);
        D.Cover(x, y, w, h); D.Raised(x, y, w, h, over); D.Text(D.Bold, says, x + U(10), y + (h - D.Bold.Up * big) / 2 - big, over ? Tint.White : Tint.Orange, true, big);
        if (key > 0) { int kx = x + w - key - U(8); C.Fill(kx, y + U(7), key, h - U(14), 0x23201B, 230); D.Middle(D.Plain, by, kx, y + (h - D.Plain.Up * (fine ? 2 : 1)) / 2 - 1, key, Tint.White, true, fine ? 2 : 1); }
        D.Place(x, y, w, h, new Option(says, "", () => { j.Hears(Control.Mouse); j.Button(); }));
    }
}
