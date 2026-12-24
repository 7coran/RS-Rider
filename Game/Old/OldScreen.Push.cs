using Rider.Bike;
using Rider.Rules;
using Legs = Rider.Rules.Legs;

namespace Rider.Game.Old;

/// <summary>The bar that says how hard the rider pushes and how hard they need to: the one thing to look at while the legs work.</summary>
sealed partial class OldScreen
{
    int PushW => ChessUp ? ChessFree : C.Half ? 620 : _wants.LargePush ? Math.Min(640, W - 527) : W < 1100 ? 430 : 460; const float Fullest = 1.6f;
    const int Low1 = 0x3E8BE0, Fits1 = 0x22A52A, Over1 = 0xE04020, Grey1 = 0x7C8088;
    float _shown; double _shownAt;

    /// <summary>Draws it from <paramref name="y"/> on and says where it ends. What it says stands in it three times: in words, in shapes (arrows from the rider towards
    /// what is needed, a tick when they are there) and in colours, so it reads without any one of them.</summary>
    int PushBar(int mid, int y)
    {
        var n = P.Need; var now = P.Now; if (n.Must && !C.Half && !Large2 && !_wants.LargePush && !ChessUp) { C.Half = true; int to = PushBar(mid * 2, y * 2); C.Half = false; return to >> 1; }
        // at a desk it is the large one, halved: the same shapes with the usual letters
        bool foot = now.OnFoot, big = _wants.LargePush || C.Half; float ftp = now.Ftp; int push = n.Push(now), turn = n.Turn(now);
        _shown += (now.Effort - _shown) * (1 - MathF.Exp(-12 * (float)Math.Clamp(P.Time - _shownAt, 0, 1))); _shownAt = P.Time; string you = foot ? $"{now.Effort * 100:0}%" : $"{now.Effort * ftp:0} W"; int ink = !n.Must ? Grey1 : push < 0 ? Low1 : push > 0 ? Over1 : Fits1;
        int w = ChessUp ? PushW : Math.Min(PushW, W - 380), x = mid - w / 2, bx = x + 10, bw = w - 20; int At(float e) => bx + 1 + (int)((bw - 2) * Math.Clamp(e / Fullest, 0, 1));
        int from1 = At(n.Low), to1 = n.High >= Need.Open ? bx + bw - 1 : At(n.High);
        void Zone(int top, int h) => C.Fill(from1, top + 1, to1 - from1, h - 2, n.Must ? 0x1F7A26 : 0x34393A);
        void You(int top, int h)
        {
            int e = At(_shown); C.Fill(bx + 1, top + 1, Math.Max(0, e - bx - 1), h - 2, ink); C.Fill(bx + 1, top + 1, Math.Max(0, e - bx - 1), Math.Max(1, h / 5), Tint.White, 60); C.Edge(from1 - 1, top - 2, to1 - from1 + 2, h + 4, n.Must ? Tint.White : 0x9A9A90);
            // arrows run from where the rider is to where they are needed; there are none when all is well
            if (n.Must && n.Steer == 0 && push != 0) Running(push < 0 ? e + 5 : to1 + 3, push < 0 ? from1 - 3 : e - 5, top + 1, h - 2, push < 0, Tint.White);
            C.Fill(e - 2, top - 4, 5, h + 8, 0); C.Fill(e - 1, top - 3, 3, h + 6, Tint.White);
        }

        if (!n.Must)
        {
            // nothing is asked: a slim one, and what a pace for all day would be
            string all = $"All day pace {n.Band(foot, ftp)}"; int f = big ? 2 : 1, bh = big ? 18 : 10, ty = y + 11 + bh, high0 = big ? 78 : 36; Box(x, y, w, high0); C.Fill(bx, y + 7, bw, bh, 0); C.Fill(bx + 1, y + 8, bw - 2, bh - 2, 0x23201B); Zone(y + 7, bh); You(y + 7, bh);
            D.Text(D.Plain, $"You {you}", bx, ty, Tint.White, true, f);
            if (big) { D.Right(D.Plain, n.Verdict(now), bx + bw, ty, Tint.Yellow, true, 2); D.Text(D.Plain, all, bx, ty + 28, 0xB8B0A0); } else { D.Middle(D.Plain, n.Verdict(now), x, ty, w, Tint.Yellow); D.Right(D.Plain, all, bx + bw, ty, 0xB8B0A0); }
            return y + high0 + 4;
        }

        // laid out for the usual size and for the large one, which has larger letters and a higher bar
        bool spins = n.To > 0; string says = n.Verdict(now); var (lineAt, manyAt, barAt, barH, saysAt, turnAt, turnH, bottom) = big ? (62, 69, 126, 40, 175, 214, 20, 212) : (32, 37, 65, 22, 95, 112, 11, 114); int high = bottom + (spins ? big ? 36 : 22 : 0) + (n.Done >= 0 ? 10 : 0);
        // a blow has a second rim when it is near, not only a redder one
        int rim = n.Blow ? n.Soon ? 0xFF3020 : Tint.Yellow : 0x0E0C09; C.Fill(x, y, w, high, 0x2A241D, 215); C.Edge(x, y, w, high, rim); C.Edge(x + 1, y + 1, w - 2, high - 2, n.Blow && n.Soon ? rim : 0x5F5342); if (n.Blow && n.Soon) C.Edge(x + 2, y + 2, w - 4, high - 4, rim);
        // what to do and for how long
        string left = n.Left > 0 && !n.Blow ? $"  {MathF.Ceiling(n.Left):0}" : ""; int call = n.Blow ? n.Soon ? 0xFF4030 : Tint.Yellow : Tint.Orange, cf = big && D.Large.Wide(n.Call + left) * 2 < bw - (n.Steer != 0 ? 170 : 0) ? 2 : 1;
        D.Middle(D.Large, n.Call + left, x, y + (big && cf == 1 ? 16 : 4), w, call, true, cf); if (n.Share > 0) C.Fill(bx, y + lineAt, (int)(bw * Math.Clamp(n.Share, 0, 1)), big ? 4 : 2, call);
        // which way to go, on both sides of it
        if (n.Steer != 0) { int s = big ? 18 : 10, wide = s * 4, top = y + (big ? 28 : 17) - s; Running(bx, bx + wide, top, s * 2, n.Steer > 0, call); Running(bx + bw - wide, bx + bw, top, s * 2, n.Steer > 0, call); }
        // you, and what is needed, in the same units, side by side
        int mine1 = n.Steer != 0 ? Tint.White : push < 0 ? 0x80C0FF : push > 0 ? 0xFF7050 : 0x60FF60; string need = n.Steer != 0 ? n.Steer < 0 ? "to the left" : "to the right" : n.Band(foot, ftp);
        int nf = big && !C.Half ? 4 : 2; while (nf > 2 && (D.Bold.Wide(you) + D.Bold.Wide(need)) * nf + 90 > bw) nf--; int many = y + manyAt + (big ? (4 - nf) * 6 : 0), small = C.Half ? many + 2 : many + nf * 11 - 14;
        D.Text(D.Small, "You", bx, small, 0xC8C0B0); D.Text(D.Bold, you, bx + (C.Half ? 48 : 26), many, mine1, true, nf); D.Right(D.Bold, need, bx + bw, many, Tint.White, true, nf); D.Right(D.Small, "Need", bx + bw - D.Bold.Wide(need) * nf - (C.Half ? 12 : 6), small, 0xC8C0B0);
        int by = y + barAt; C.Fill(bx, by, bw, barH, 0); C.Fill(bx + 1, by + 1, bw - 2, barH - 2, 0x15120E); Zone(by, barH); You(by, barH);
        // the one thing to change, with its sign before it
        int vf = big ? 2 : 1, sign = big ? 10 : 6, sx = says == "" ? 0 : sign * 2 + 6, vw = D.Bold.Wide(says) * vf + sx, vx = n.For == "" ? x + (w - vw) / 2 : bx, vy = y + saysAt, my = vy + 7 * vf, vink = turn != 0 && push == 0 && n.For != "" ? Tint.Yellow : mine1;
        if (says != "") { if (n.Steer != 0) Chevron(vx + 2, my, sign, n.Steer > 0, vink); else if (push != 0) Arrow(vx + sign, my, sign, push < 0, vink); else if (turn != 0) Chevron(vx + 2, my, sign, turn < 0, vink); else Hook(vx + 1, my, sign, vink); D.Text(D.Bold, says, vx + sx, vy, vink, true, vf); }
        int ff = big && vw + D.Plain.Wide(n.For) * 2 + 16 < bw ? 2 : 1; if (n.For != "" && vw + D.Plain.Wide(n.For) + 8 < bw) D.Right(D.Plain, n.For, bx + bw, vy + (vf - ff) * 8, Tint.Orange, true, ff);
        int ly = y + turnAt;
        if (spins)
        {
            // how fast the legs go, or on foot how high the knees come and how quick the feet are
            bool knees = foot && n.Legs == Legs.Heavy; float most = knees ? 1 : 130, mine = knees ? now.Knees : now.Cadence, from = knees ? Ride.HighKnees : foot ? Ride.QuickStrides : n.From, to = knees || foot ? most : MathF.Min(n.To, most); int side = big ? 150 : 92, rx = bx + side, rw = bw - side * 2; int Rp(float r) => rx + 1 + (int)((rw - 2) * Math.Clamp(r / most, 0, 1));
            D.Text(D.Bold, knees ? "Knees" : foot ? $"{Feet?.Pace ?? mine * 2:0} steps" : $"{mine:0} rpm", bx, ly + 1, turn == 0 ? 0x60FF60 : Tint.Yellow, true, vf); D.Right(D.Bold, knees ? "high" : foot ? $"{(Feet is { } f ? Rider.Body.Gait.Own.QuickFor(f.Who) : from * 2):0} or more" : to >= most ? $"{from:0} or more" : from <= 35 ? $"under {to:0}" : $"{from:0} to {to:0}{(big ? "" : " rpm")}", bx + bw, ly + 1, Tint.White, true, vf);
            C.Fill(rx, ly + 2, rw, turnH, 0); C.Fill(rx + 1, ly + 3, rw - 2, turnH - 2, 0x23201B); C.Fill(Rp(from), ly + 3, Rp(to) - Rp(from), turnH - 2, 0x1C5A20); C.Edge(Rp(from) - 1, ly + 1, Rp(to) - Rp(from) + 2, turnH + 2, Tint.White); int r1 = Rp(mine);
            if (turn != 0) Running(turn < 0 ? r1 + 4 : Rp(to) + 2, turn < 0 ? Rp(from) - 2 : r1 - 4, ly + 2, turnH, turn < 0, Tint.Yellow);
            C.Fill(r1 - 2, ly, 5, turnH + 4, 0); C.Fill(r1 - 1, ly + 1, 3, turnH + 2, turn == 0 ? 0x60FF60 : Tint.Yellow); ly += big ? 36 : 22;
        }
        if (n.Done >= 0) D.Bar(bx, ly - 3, bw, 8, n.Done, n.Blow ? 0x22A52A : 0xE0A020, 0x23201B);
        return y + high + 4;
    }

    // ---- signs that need no colour, each with a dark rim

    /// <summary>A row of arrows that run from one end of a stretch to the other.</summary>
    void Running(int from, int to, int top, int high, bool right, int ink)
    {
        if (to - from < 4) return; int s = Math.Max(3, high / 2 - 1), step = s * 2 + 4, run = (int)(P.Time * 14) % step; C.Clip(from, top, to - from, high);
        for (int x = from - step + (right ? run : step - run); x < to; x += step) Chevron(x, top + high / 2, s, right, ink); C.Whole();
    }
    /// <summary>One arrow head, from <paramref name="x"/> on, with its point at the height of <paramref name="my"/>.</summary>
    void Chevron(int x, int my, int s, bool right, int ink)
    {
        int thick = Math.Max(2, s / 2);
        for (int pass = 0; pass < 2; pass++) for (int v = 1 - s; v < s; v++) { int u = x + (right ? s - 1 - Math.Abs(v) : Math.Abs(v)); if (pass == 0) C.Fill(u - 1, my + v - 1, thick + 2, 3, 0); else C.Fill(u, my + v, thick, 1, ink); }
    }
    /// <summary>A full arrow, up for more and down for less.</summary>
    void Arrow(int mx, int my, int s, bool up, int ink)
    {
        int stem = Math.Max(1, s / 3);
        for (int pass = 0; pass < 2; pass++) for (int i = 0; i < s * 2 - 1; i++) { int v = up ? my - s + 1 + i : my + s - 1 - i, half = i < s ? i : stem; if (pass == 0) C.Fill(mx - half - 1, v - 1, half * 2 + 3, 3, 0); else C.Fill(mx - half, v, half * 2 + 1, 1, ink); }
    }
    /// <summary>A tick: all is well.</summary>
    void Hook(int x, int my, int s, int ink)
    {
        int thick = Math.Max(2, s / 2), turn = s * 2 / 3;
        for (int pass = 0; pass < 2; pass++) for (int i = 0; i < s * 2 - 1; i++) { int v = my + (i < turn ? i : turn * 2 - i) - thick / 2; if (pass == 0) C.Fill(x + i - 1, v - 1, 3, thick + 2, 0); else C.Fill(x + i, v, 1, thick, ink); }
    }
}
