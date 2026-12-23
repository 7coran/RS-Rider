using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The first page, as RuneScape's: the name in gold, a fire on either side, a stone box in the middle. The city is loaded behind it.</summary>
sealed partial class OldScreen
{
    public Begin? First; float _dim = 1; readonly byte[][] _fires = [new byte[FireW * FireH], new byte[FireW * FireH]]; uint _spark = 7; bool _lit; const int FireW = 96, FireH = 200;
    static readonly (string Name, string Icon, string About)[] s_modes = [("Bike", "slot_wheels", "A smart trainer over Bluetooth, the network or an ANT+ stick."), ("On foot", "foot", "Run on the spot in front of a camera. Its picture stays on this computer and is never stored."), ("Keyboard", "keys", "To look around: W is more, S less, Space a sprint, A and D steer.")];

    double _dimmed;
    void FirstPage(Begin b)
    {
        // the rider themself stands behind the page where their look is chosen
        bool mirror = b.Page == Page.Who; D.Walks = false; D.Begin(_hand, _clock); _dim += ((!b.Ready ? 1 : mirror ? 0 : 0.5f) - _dim) * MathF.Min(1, (float)(_clock - _dimmed) * 2.4f); _dimmed = _clock; C.Fill(0, 0, W, Tall, 0x0A0704, (int)(_dim * 255));
        if (!mirror)
        {
            if (!_lit) { _lit = true; for (int i = 0; i < 160; i++) foreach (var f in _fires) Burn(f, W, 0); }
            Burn(_fires[0], 40, Tall - 150 - FireH + 8); Burn(_fires[1], W - 40 - FireW, Tall - 150 - FireH + 8); foreach (int bx in new[] { 40, W - 40 - FireW }) Bowl(bx, Tall - 150);
        }
        Logo("RS Rider", W / 2, 22); D.Middle(D.Plain, "Varrock only exists while you pedal. Its people have started to notice.", 0, 142, W, Tint.Yellow);

        switch (b.Page) { case Page.Who: WhoPage(b); break; case Page.How: HowPage(b); break; case Page.Legs: LegsPage(b); break; case Page.Plays: PlaysPage(b); break; default: HomePage(b); break; }
        if (b.Grey) D.Middle(D.Plain, "The real Varrock is not on this computer. Grey shapes stand in for it.", 0, Tall - 64, W, Tint.Orange);
        D.Middle(D.Small, "A private fan game for one rider. RuneScape and its names belong to Jagex.", 0, Tall - 18, W, 0x9A8A70);
        D.Button(W - 160, Tall - 38, 110, 26, "Options", false, "Open", "everything that can be set", () => AllOptions(), D.Bold); if (Reports != null) { D.Button(W - 280, Tall - 38, 114, 26, "Save a report", false, "Save", "a report to send when something is wrong", SaveReport, D.Small); if (_reported != null) D.Middle(D.Small, _reported, 0, Tall - 34, W, Tint.Yellow); }
        // the sound, where it always was
        C.Mid(Art[_wants.Volume > 0 ? "sound_on" : "sound_off"], W - 40, Tall - 40, 30, 30); D.Place(W - 40, Tall - 40, 30, 30, new Option(_wants.Volume > 0 ? "Mute" : "Unmute", "Sound", () => { _wants.Volume = _wants.Volume > 0 ? 0 : 1; Changed?.Invoke(); }));
        D.End(); if (D.Clicked) _painted = -1;
    }

    /// <summary>The one page of everybody who has been here before.</summary>
    void HomePage(Begin b)
    {
        int w = 400, h = 300, x = (W - w) / 2, y = 176; D.Framed(x, y, w, h); D.Middle(D.Bold, $"Welcome back, {H.Name}", x, y + 16, w, Tint.Yellow); D.Button(x + w + 12, y, 110, 26, "Your look", false, "Change", "how you look", b.Mirror);
        for (int i = 0; i < 3; i++) { int n = i, bx = x + 20 + i * 122; bool on = i == (int)b.At, over = D.Place(bx, y + 38, 116, 36, new Option("Play", s_modes[i].Name, () => b.Choose((Mode)n))); D.Raised(bx, y + 38, 116, 36, over); if (on) C.Fill(bx + 2, y + 40, 112, 32, 0x8A1E10, 150); D.Middle(D.Bold, s_modes[i].Name, bx, y + 50, 116, on ? Tint.White : Tint.Orange); }
        D.Wrapped(D.Plain, s_modes[(int)b.At].About, x + 24, y + 84, w - 48, Tint.White, true, true);

        // how it stands with the bike, or with what else was chosen
        var there = b.Paired.FirstOrDefault(); var offered = b.Offered; int more = b.Around.Length - 1; bool pair = b.At == Mode.Bike && !b.HasBike;
        string state = b.At != Mode.Bike ? b.At == Mode.Foot ? "It asks before the camera goes on. Two minutes to learn your steps." : "Nothing to set up."
            : b.HasBike ? $"{there.Name} is ready{(b.Now.Watts > 0 ? $", {b.Now.Watts:0} watts." : ". Pedal and we go.")}" : there.Name != null ? $"{there.Name}: {there.Words}" : offered != null ? $"{offered.Name}. Is this yours?" : b.Trouble ?? "Looking for it. Turn the pedals once to wake it.";
        D.Wrapped(D.Plain, state, x + 24, y + 116, w - 48, Tint.Yellow, true, true); if (pair && offered != null && more > 0) D.Button(x + w - 108, y + 134, 88, 18, $"{more} more", false, "Show", "another", () => b.Press(Bike.Press.Map), D.Small);
        int ly = y + 160; D.Text(D.Bold, "You weigh", x + 92, ly + 4, Tint.Orange); D.Button(x + 168, ly, 22, 20, "-", false, "Lighter", "", () => b.Press(Bike.Press.Down), D.Bold); D.Middle(D.Bold, $"{b.Kilograms:0} kg", x + 192, ly + 4, 60, Tint.White); D.Button(x + 254, ly, 22, 20, "+", false, "Heavier", "", () => b.Press(Bike.Press.Up), D.Bold); D.Middle(D.Small, "It decides how hills feel.", x, ly + 24, w, 0xB8A888);
        // how hard it all is: what is chosen says what it gives
        int dy = y + 202; D.Middle(D.Bold, "Difficulty", x, dy, w, Tint.Orange); for (int i = 0; i < 4; i++) { var g = Grade.All[i]; int bx = x + 20 + i * 91; bool on = _wants.Level == g.Is, over = D.Place(bx, dy + 16, 87, 22, new Option("Select", g.Name, () => { _wants.Level = g.Is; Changed?.Invoke(); })); D.Raised(bx, dy + 16, 87, 22, over); if (on) C.Fill(bx + 2, dy + 18, 83, 18, 0x8A1E10, 150); D.Middle(D.Bold, g.Name, bx, dy + 21, 87, on ? Tint.White : Tint.Orange); if (over) D.Tip(Pays(g)); }
        D.Middle(D.Small, Pays(Grade.Of(_wants.Level), true) + ". " + (_wants.Level == Difficulty.Elite ? "For anybody healthy." : "Change it whenever you like."), x, dy + 41, w, 0xD8D0B0);
        bool wait = b.Waiting || pair && offered == null;
        if (wait) { string dots = new('.', (int)(_clock * 2) % 4); D.Middle(D.Bold, b.Waiting || !b.Ready ? "Putting Varrock back where it was" + dots : "Or choose another way to ride", x, y + h - 30, w, Tint.Yellow); }
        else D.Button(x + 120, y + h - 40, 160, 28, pair ? "That's my bike" : "Click here to play", false, "Play", "", () => b.Press(Bike.Press.Ok), D.Bold);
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
