using Rider.Bike;
using Rider.Rules;
using Legs = Rider.Rules.Legs;

namespace Rider.Game.Old;

/// <summary>The bar that says how hard the rider pushes and how hard they need to: the one thing to look at while the legs work.</summary>
sealed partial class OldScreen
{
    int PushW => W < 1100 ? 430 : 460; const float Fullest = 1.6f;
    const int Low1 = 0x3E8BE0, Fits1 = 0x22A52A, Over1 = 0xE04020, Grey1 = 0x7C8088;
    float _shown; double _shownAt;

    /// <summary>Draws it from <paramref name="y"/> on and says where it ends.</summary>
    int PushBar(int mid, int y)
    {
        var n = P.Need; var now = P.Now; bool foot = now.OnFoot; float ftp = now.Ftp; int push = n.Push(now), turn = n.Turn(now); bool right = push == 0 && turn == 0;
        _shown += (now.Effort - _shown) * (1 - MathF.Exp(-12 * (float)Math.Clamp(P.Time - _shownAt, 0, 1))); _shownAt = P.Time; string you = foot ? $"{now.Effort * 100:0}%" : $"{now.Effort * ftp:0} W"; int ink = !n.Must ? Grey1 : push < 0 ? Low1 : push > 0 ? Over1 : Fits1;
        int w = Math.Min(PushW, W - 380), x = mid - w / 2, bx = x + 10, bw = w - 20; int At(float e) => bx + 1 + (int)((bw - 2) * Math.Clamp(e / Fullest, 0, 1));
        void Zone(int top, int h) { int a = At(n.Low), z = n.High >= Need.Open ? bx + bw - 1 : At(n.High); C.Fill(a, top + 1, z - a, h - 2, n.Must ? 0x1F7A26 : 0x34393A); }
        void You(int top, int h) { int e = At(_shown), a = At(n.Low), z = n.High >= Need.Open ? bx + bw - 1 : At(n.High); C.Fill(bx + 1, top + 1, Math.Max(0, e - bx - 1), h - 2, ink); C.Fill(bx + 1, top + 1, Math.Max(0, e - bx - 1), Math.Max(1, h / 5), Tint.White, 60); C.Edge(a - 1, top - 2, z - a + 2, h + 4, n.Must ? Tint.White : 0x9A9A90); C.Fill(e - 2, top - 4, 5, h + 8, 0); C.Fill(e - 1, top - 3, 3, h + 6, Tint.White); }

        if (!n.Must)
        {
            // nothing is asked: a slim one, and what a pace for all day would be
            Box(x, y, w, 36); C.Fill(bx, y + 7, bw, 10, 0); C.Fill(bx + 1, y + 8, bw - 2, 8, 0x23201B); Zone(y + 7, 10); You(y + 7, 10);
            D.Text(D.Plain, $"You {you}" + (now.Gear > 0 && !foot ? $", gear {now.Gear}" : ""), bx, y + 21, Tint.White); D.Middle(D.Plain, n.Verdict(now), x, y + 21, w, Tint.Yellow); D.Right(D.Plain, $"All day pace {n.Band(foot, ftp)}", bx + bw, y + 21, 0xB8B0A0); return y + 40;
        }

        bool spins = n.To > 0; string says = n.Verdict(now); int high = 114 + (spins ? 22 : 0) + (n.Done >= 0 ? 10 : 0); C.Fill(x, y, w, high, 0x2A241D, 215); C.Edge(x, y, w, high, n.Blow ? n.Soon ? 0xFF3020 : Tint.Yellow : 0x0E0C09); C.Edge(x + 1, y + 1, w - 2, high - 2, 0x5F5342);
        // what to do and for how long
        string left = n.Left > 0 && !n.Blow ? $"  {MathF.Ceiling(n.Left):0}" : ""; int call = n.Blow ? n.Soon ? 0xFF4030 : Tint.Yellow : Tint.Orange;
        D.Middle(D.Large, n.Call + left, x, y + 4, w, call); if (n.Share > 0) C.Fill(bx, y + 32, (int)(bw * Math.Clamp(n.Share, 0, 1)), 2, call);
        // you, and what is needed, in the same units, side by side
        int mine1 = n.Steer != 0 ? Tint.White : push < 0 ? 0x80C0FF : push > 0 ? 0xFF7050 : 0x60FF60; string need = n.Steer != 0 ? n.Steer < 0 ? "to the left" : "to the right" : n.Band(foot, ftp);
        D.Text(D.Small, "You", bx, y + 45, 0xC8C0B0); D.Text(D.Bold, you, bx + 26, y + 37, mine1, true, 2); D.Right(D.Bold, need, bx + bw, y + 37, Tint.White, true, 2); D.Right(D.Small, "Need", bx + bw - D.Bold.Wide(need) * 2 - 6, y + 45, 0xC8C0B0);
        int by = y + 65; C.Fill(bx, by, bw, 22, 0); C.Fill(bx + 1, by + 1, bw - 2, 20, 0x15120E); Zone(by, 22); You(by, 22);
        if (n.For == "") D.Middle(D.Bold, says, x, by + 30, w, mine1); else { D.Text(D.Bold, says, bx, by + 30, turn != 0 && push == 0 ? Tint.Yellow : mine1); D.Right(D.Plain, n.For, bx + bw, by + 30, Tint.Orange); }
        int ly = by + 47;
        if (spins)
        {
            // how fast the legs go, or on foot how high the knees come and how quick the feet are
            bool knees = foot && n.Legs == Legs.Heavy; float most = knees ? 1 : 130, mine = knees ? now.Knees : now.Cadence, from = knees ? Ride.HighKnees : foot ? Ride.QuickStrides : n.From, to = knees || foot ? most : MathF.Min(n.To, most); int rx = bx + 92, rw = bw - 184; int Rp(float r) => rx + 1 + (int)((rw - 2) * Math.Clamp(r / most, 0, 1));
            D.Text(D.Bold, knees ? "Knees" : foot ? $"{Feet?.Pace ?? mine * 2:0} steps" : $"{mine:0} rpm", bx, ly + 1, turn == 0 ? 0x60FF60 : Tint.Yellow); D.Right(D.Bold, knees ? "high" : foot ? $"{(Feet is { } f ? Rider.Body.Gait.Own.QuickFor(f.Who) : from * 2):0} or more" : to >= most ? $"{from:0} or more" : from <= 35 ? $"under {to:0}" : $"{from:0} to {to:0} rpm", bx + bw, ly + 1, Tint.White);
            C.Fill(rx, ly + 2, rw, 11, 0); C.Fill(rx + 1, ly + 3, rw - 2, 9, 0x23201B); C.Fill(Rp(from), ly + 3, Rp(to) - Rp(from), 9, 0x1C5A20); C.Edge(Rp(from) - 1, ly + 1, Rp(to) - Rp(from) + 2, 13, Tint.White); int r1 = Rp(mine); C.Fill(r1 - 2, ly, 5, 15, 0); C.Fill(r1 - 1, ly + 1, 3, 13, turn == 0 ? 0x60FF60 : Tint.Yellow); ly += 22;
        }
        if (n.Done >= 0) { D.Bar(bx, ly - 3, bw, 8, n.Done, n.Blow ? 0x22A52A : 0xE0A020, 0x23201B); ly += 10; }
        return y + high + 4;
    }
}
