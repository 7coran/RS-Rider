using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The first page, as RuneScape's: the name in gold, a fire on either side, a stone box in the middle. The city is loaded behind it.</summary>
sealed partial class OldScreen
{
    public Begin? First; float _dim = 1; readonly byte[][] _fires = [new byte[FireW * FireH], new byte[FireW * FireH]]; uint _spark = 7; bool _lit; const int FireW = 96, FireH = 200;
    static readonly (string Name, string Icon, string About)[] s_modes = [("Bike", "slot_wheels", "A smart trainer over Bluetooth, the network or an ANT+ stick."), ("On foot", "foot", "Jog or walk on the spot in front of a camera. Its picture stays on this computer and is never stored."), ("Keyboard", "keys", "The slow way: W is more, S less, Space a sprint, A and D steer.")];

    double _dimmed; Placard? _placard; int _shaken;
    /// <summary>The sign of those without a bike hits the logo.</summary>
    public Action? Slams;
    void FirstPage(Begin b)
    {
        // the rider themself stands behind the page where their look is chosen
        bool mirror = b.Page == Page.Who; D.Walks = false; D.Begin(_hand, _clock); _dim += ((!b.Ready ? 1 : mirror ? 0 : 0.5f) - _dim) * MathF.Min(1, (float)(_clock - _dimmed) * 2.4f); _dimmed = _clock; C.Fill(0, 0, W, Tall, 0x0A0704, (int)(_dim * 255));
        if (!mirror)
        {
            if (!_lit) { _lit = true; for (int i = 0; i < 160; i++) foreach (var f in _fires) Burn(f, W, 0); }
            Burn(_fires[0], 40, Tall - 150 - FireH + 8); Burn(_fires[1], W - 40 - FireW, Tall - 150 - FireH + 8); foreach (int bx in new[] { 40, W - 40 - FireW }) Bowl(bx, Tall - 150);
        }
        _shaken = _placard == null ? 0 : _placard.Shakes; Logo("RS Rider", W / 2, 22 + _shaken); if (mirror && !Tight && b.At == Mode.Bike) D.Middle(D.Plain, "Varrock only exists while you pedal. Its people have started to notice.", 0, 142, W, Tint.Yellow);

        switch (b.Page) { case Page.Who: WhoPage(b); break; case Page.How: HowPage(b); break; case Page.Legs: LegsPage(b); break; case Page.Plays: PlaysPage(b); break; default: HomePage(b); break; }
        // whoever comes without a bike is told so; a little to the left, or the last letter hangs over the name of the fourth page
        (_placard ??= new(D.Bold)).Paint(C, W / 2 - 38, Tight ? 60 : 98, _clock, b.At != Mode.Bike, !Tight, Slams);
        int low = Tight ? Tall - 29 : Tall - 38; const string Shapes = "The real Varrock is not on this computer. Grey shapes stand in for it."; if (b.Grey && _reported == null) { if (Tight) D.Text(D.Small, Shapes, 8, Tall - 30, Tint.Orange); else D.Middle(D.Plain, Shapes, 0, Tall - 36, W, Tint.Orange); }
        if (Tight) D.Text(D.Small, "A fan game. RuneScape and its names belong to Jagex.", 8, Tall - 16, 0x9A8A70); else D.Middle(D.Small, "A fan game. RuneScape and its names belong to Jagex.", 0, Tall - 18, W, 0x9A8A70);
        D.Button(W - 262, low, 110, 26, "Options", false, "Open", "everything that can be set", () => AllOptions(), D.Bold); if (Reports != null) { D.Button(W - 384, low, 114, 26, "Save a report", false, "Save", "a report to send when something is wrong", SaveReport, D.Small); if (_reported != null) D.Middle(D.Small, _reported, 0, Tall - 34, Tight ? W - 390 : W, Tint.Yellow); }
        // the sound, where it always was
        C.Mid(Art[_wants.Volume > 0 ? "sound_on" : "sound_off"], W - 40, low - 2, 30, 30); D.Place(W - 40, low - 2, 30, 30, new Option(_wants.Volume > 0 ? "Mute" : "Unmute", "Sound", () => { _wants.Volume = _wants.Volume > 0 ? 0 : 1; Changed?.Invoke(); }));
        D.End(); if (D.Clicked) _painted = -1;
    }

    /// <summary>The one page of everybody who has been here before: how they ride today, how it stands with the bike, and off.</summary>
    void HomePage(Begin b)
    {
        var (x, y) = Wide(); const int w = AllW; int lx = x + 20, ly = y + 56; D.Framed(x, y, w, AllH); D.Middle(D.Large, $"Welcome back, {H.Name}", x, y + 12, w, Tint.Yellow);
        for (int i = 0; i < 3; i++) { int n = i, bx = lx + i * 283; bool on = i == (int)b.At; Knob(bx, ly, 274, 52, on); D.Middle(D.Bold, s_modes[i].Name, bx, ly + 12, 274, on ? Tint.White : Tint.Orange, true, 2); D.Place(bx, ly, 274, 52, new Option("Play", s_modes[i].Name, () => b.Choose((Mode)n))); }

        // how it stands with the bike, or with what else was chosen
        var there = b.Paired.FirstOrDefault(); var offered = b.Offered; int more = b.Around.Length - 1; bool pair = b.At == Mode.Bike && !b.HasBike, may = !b.Waiting && b.Ready && !(pair && offered == null);
        string state = b.At != Mode.Bike ? b.At == Mode.Foot ? "It asks before the camera goes on. Two minutes to learn your steps." : $"Only {Play.Slowly(H.Total) * 100:0}% of the pace until you're stronger. Pedal, and the bike takes over."
            : b.HasBike ? $"{there.Name} is ready{(b.Now.Watts > 0 ? $", {b.Now.Watts:0} watts." : ". Pedal and we go.")}" : there.Name != null ? $"{there.Name}: {there.Words}" : offered != null ? $"{offered.Name}. Is this yours?" : b.Trouble ?? "Looking for it. Turn the pedals once to wake it.";
        ly += 62; D.Sunk(lx, ly, w - 40, 142); Words(s_modes[(int)b.At].About, lx + 12, ly + 8, w - 64, Tint.White); Words(state, lx + 12, ly + 74, w - 64, b.HasBike && b.At == Mode.Bike ? Tint.Green : Tint.Yellow);

        // how hard it all is: what is chosen says what it gives
        ly += 152; for (int i = 0; i < 4; i++) { var g = Grade.All[i]; int bx = lx + i * 211; bool on = _wants.Level == g.Is; Knob(bx, ly, 206, 46, on); D.Middle(D.Bold, g.Name, bx, ly + 9, 206, on ? Tint.White : Tint.Orange, true, 2); D.Place(bx, ly, 206, 46, new Option("Select", g.Name, () => { _wants.Level = g.Is; Changed?.Invoke(); })); }
        Words(Pays(Grade.Of(_wants.Level), true), x, ly + 54, w, 0xD8D0B0);

        int by = y + AllH - 64; Large(lx, by, 200, "Your look", b.Mirror); if (pair && offered != null && more > 0) Large(lx + 210, by, 240, $"Not mine ({more})", () => b.Press(Bike.Press.Map));
        Large(x + w - 400, by, 380, b.Waiting || !b.Ready ? "One moment" + Dots : pair ? offered != null ? "That's my bike" : "Looking" + Dots : "Ride", () => b.Press(Bike.Press.Ok), may);
    }

    /// <summary>The name in letters of gold three times their size, lit from above and with a dark edge.</summary>
    void Logo(string name, int mx, int y)
    {
        const int Big = 5; var f = D.Quill; int wide = f.Wide(name) * Big, x = mx - wide / 2; for (int a = -3; a <= 3; a++) for (int b = -3; b <= 4; b++) if (a * a + b * b <= 17) f.Draw(C, name, x + a, y + b, 0x1A0E04, false, Big);
        f.Draw(C, name, x, y + 2, 0x7A4A08, false, Big); _gold ??= Gold(name, wide); var (mask, gw, gh) = _gold.Value;
        for (int v = 0; v < gh; v++) { float k = v / (float)gh, s = k < 0.45f ? 1 - k * 0.5f : 0.62f + (k - 0.45f) * 0.6f; int ink = (int)(255 * Math.Min(1, s * 1.02f)) << 16 | (int)(214 * s) << 8 | (int)(74 * s * s); for (int u = 0; u < gw; u++) if (mask[v * gw + u]) C.Dot(x + u, y + v, ink); }
    }
    (bool[] Mask, int W, int H)? _gold;
    (bool[], int, int) Gold(string name, int wide) { var c = new Canvas(wide + 5, 130); D.Quill.Draw(c, name, 0, 0, 0xFFFFFF, false, 5); return ([.. c.Pixels.Select(p => p != 0)], c.W, c.H); }

    /// <summary>One step of an old kind of fire: every spot takes the warmth from below, a little of it is lost on the way.</summary>
    void Burn(byte[] heat, int x, int y)
    {
        uint Next() { _spark ^= _spark << 13; _spark ^= _spark >> 17; return _spark ^= _spark << 5; }
        for (int u = 0; u < FireW; u++) { float m = 1 - MathF.Abs(u - FireW / 2f) / (FireW / 2f); heat[(FireH - 1) * FireW + u] = (byte)(m > 0.12f && Next() % 100 < 74 ? 170 + Next() % 86 : 0); }
        for (int v = 0; v < FireH - 1; v++) for (int u = 1; u < FireW - 1; u++)
        {
            // taken from beside where it goes, never put there: what is written twice would lean to one side
            int from = Math.Clamp(u + (int)(Next() % 3) - 1, 1, FireW - 2), b = (v + 1) * FireW + from, b2 = Math.Min(FireH - 1, v + 2) * FireW + from; float up = 1 - v / (float)FireH, mid = FireW / 2f + MathF.Sin((float)_clock * 5 + v * 0.05f + x) * 16 * up, side = MathF.Abs(u - mid) / (FireW / 2f) - (1 - up * 1.05f) * (0.82f + 0.18f * MathF.Sin((float)_clock * 9 + v * 0.11f + u * 0.16f)); int edge = side > 0 ? (int)(side * 11) + 1 : 0; int sum = heat[b - 1] + heat[b] * 2 + heat[b + 1] + heat[b2]; int t = sum / 5 - (int)(Next() % 100 < 58 ? 1 + Next() % 3 : 0) - edge; heat[v * FireW + u] = (byte)Math.Clamp(t, 0, 255);
        }
        for (int v = 0; v < FireH; v++) for (int u = 0; u < FireW; u++) { int t = heat[v * FireW + u]; if (t < 14) continue; int r = Math.Min(255, 60 + t * 3), g = Math.Clamp((t - 60) * 2, 0, 235), b = Math.Clamp((t - 170) * 3, 0, 170); C.Blend(x + u, y + v, r << 16 | g << 8 | b, Math.Min(255, t * 5)); }
    }
    /// <summary>The iron bowl on its leg that a fire burns in.</summary>
    void Bowl(int x, int y)
    {
        void Slab(int sx, int sy, int sw, int sh) { for (int u = 0; u < sw; u++) { float k = u / (float)sw; int s = (int)(28 + 60 * MathF.Exp(-MathF.Pow((k - 0.3f) * 4, 2))); C.Fill(sx + u, sy, 1, sh, s << 16 | s - 3 << 8 | s - 8); } C.Fill(sx, sy, sw, 1, 0x8A8070); C.Edge(sx, sy, sw, sh, 0x0A0A08); }
        Slab(x - 4, y, FireW + 8, 9); for (int i = 0; i < 22; i++) { int inset = (int)(i * i * 0.09f); Slab(x + 2 + inset, y + 9 + i, FireW - 4 - 2 * inset, 1); } Slab(x + FireW / 2 - 7, y + 30, 14, 96); Slab(x + FireW / 2 - 12, y + 62, 24, 7); Slab(x + 14, y + 126, FireW - 28, 10); Slab(x + 4, y + 136, FireW - 8, 14);
    }
}
