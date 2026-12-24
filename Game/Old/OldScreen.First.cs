using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The first page, as RuneScape's: the name in gold, a fire on either side, a stone box in the middle. The city is loaded behind it.</summary>
sealed partial class OldScreen
{
    public Begin? First; float _dim = 1; readonly byte[][] _fires = [new byte[FireW * FireH], new byte[FireW * FireH]]; uint _spark = 7; bool _lit; const int FireW = 96, FireH = 200;

    public bool Behind => D.Behind; public bool Knows(string icon) => Art[icon] != null;
    double _dimmed; Page? _paged; Placard? _placard; int _shaken;
    /// <summary>The sign of those without a bike hits the logo.</summary>
    public Action? Slams;
    void FirstPage(Begin b)
    {
        // the rider themself stands behind the page where their look is chosen
        bool mirror = b.Page == Page.Who; if (_paged != b.Page) { _paged = b.Page; _walksFirst = true; D.Forget(); } D.Walks = _walksFirst && !mirror; D.Begin(_hand, _clock); _dim += ((!b.Ready ? 1 : mirror ? 0 : 0.5f) - _dim) * MathF.Min(1, (float)(_clock - _dimmed) * 2.4f); _dimmed = _clock; C.Fill(0, 0, W, Tall, 0x0A0704, (int)(_dim * 255));
        if (!mirror)
        {
            if (!_lit) { _lit = true; for (int i = 0; i < 160; i++) foreach (var f in _fires) Burn(f, W, 0); }
            Burn(_fires[0], 40, Tall - 150 - FireH + 8); Burn(_fires[1], W - 40 - FireW, Tall - 150 - FireH + 8); foreach (int bx in new[] { 40, W - 40 - FireW }) Bowl(bx, Tall - 150);
        }
        _shaken = _placard == null ? 0 : _placard.Shakes; Logo("RS Rider", W / 2, (Tight ? 8 : 22) + _shaken, Tight ? 3 : 5); if (mirror && !Tight && b.At == Mode.Bike) D.Middle(D.Plain, "Varrock only exists while you pedal. Its people have started to notice.", 0, 142, W, Tint.Yellow);

        switch (b.Page) { case Page.Who: WhoPage(b); break; case Page.Legs: LegsPage(b); break; default: HomePage(b); break; }
        // whoever comes without a bike is told so; a little to the left, or the last letter hangs over the name of the fourth page
        Eyes.Plainly = true; (_placard ??= new(D.Bold)).Paint(C, W / 2 - 38, Tight ? 60 : 98, _clock, b.At == Mode.Foot, !Tight, Slams); Eyes.Plainly = false;
        if (b.Page == Page.Home) Banner(Middle().Y + PageH);
        int low = Tight ? Tall - 29 : Tall - 38; const string Shapes = "The real Varrock is not on this computer. Grey shapes stand in for it."; if (b.Grey && _reported == null) { if (Tight) D.Text(D.Small, Shapes, 8, Tall - 30, Tint.Orange); else D.Middle(D.Plain, Shapes, 0, Tall - 36, W, Tint.Orange); }
        if (Tight) D.Text(D.Small, "A fan game. RuneScape and its names belong to Jagex.", 8, Tall - 16, 0x9A8A70); else D.Middle(D.Small, "A fan game. RuneScape and its names belong to Jagex.", 0, Tall - 18, W, 0x9A8A70);
        D.Button(W - 262, low, 110, 26, "Options", false, "Open", "everything that can be set", () => AllOptions(), D.Bold); if (Reports != null) { D.Button(W - 384, low, 114, 26, "Save a report", false, "Save", "a report to send when something is wrong", SaveReport, D.Small); if (_reported != null) D.Middle(D.Small, _reported, 0, Tall - 34, Tight ? W - 390 : W, Tint.Yellow); }
        if (Safe != null) D.Button(W - 146, low, 98, 26, "Your rider", false, "Open", "backups, and the way to another computer", () => YourRider(), D.Bold);
        // the sound, where it always was
        C.Mid(Art[_wants.Volume > 0 ? "sound_on" : "sound_off"], W - 40, low - 2, 30, 30); D.Place(W - 40, low - 2, 30, 30, new Option(_wants.Volume > 0 ? "Mute" : "Unmute", "Sound", () => { _wants.Volume = _wants.Volume > 0 ? 0 : 1; Changed?.Invoke(); }));
        D.End(); if (D.Clicked) { _painted = -1; if (b.Page == Page.Home) _safeSays = null; }
    }

    // the first page is this large, the other one that it leads to as well
    const int PageW = 760, PageH = 446;
    /// <summary>The largest interface leaves the pages hardly any room around them.</summary>
    bool Tight => Tall < PageH + 150;
    (int X, int Y) Middle() => ((W - PageW) / 2, Tight ? Math.Max(4, Tall - PageH - 36) : Math.Max((Tall - PageH) / 2, Math.Min(First!.At == Mode.Foot ? 176 : 150, Tall - PageH - 42)));
    string Dots => new('.', (int)(_clock * 2) % 4);

    /// <summary>
    /// The page everybody starts at: on the bike or on foot, how it stands with that, and below it two doors of the same size. Under each the best three things to do right now,
    /// one press away. The keyboard is no way of its own: it always works, beside either.
    /// </summary>
    void HomePage(Begin b)
    {
        var (x, y) = Middle(); int lx = x + 20; const int In = PageW - 40, Half = (In - 10) / 2; D.Framed(x, y, PageW, PageH); D.Middle(D.Large, b.New ? "How are you playing?" : $"Welcome back, {H.Name}", x, y + 11, PageW, Tint.Yellow);
        Mode(0, Rider.Game.Mode.Bike, "Bike", "icon_bike", "Your bike on a smart trainer. Hills get heavy."); Mode(1, Rider.Game.Mode.Foot, "On foot", "icon_foot", "Walk or jog on the spot, seen by a camera.");
        void Mode(int i, Mode mode, string name, string icon, string about)
        {
            int bx = lx + i * (Half + 10), by = y + 46; bool on = b.At == mode; Knob(bx, by, Half, 54, on); C.Mid(Art[icon], bx + 8, by, 44, 54); D.Text(D.Large, name, bx + 60, by + 2, on ? Tint.White : Tint.Orange); D.Text(D.Plain, about, bx + 60, by + 33, on ? Tint.White : 0xD8D0B0);
            D.Place(bx, by, Half, 54, new Option("Play", name.ToLowerInvariant(), () => b.Choose(mode)));
        }

        // how it stands with the trainer or the camera, and what the rider weighs, for the hills
        int sy = y + 108; D.Sunk(lx, sy, In, 38); var there = b.Paired.FirstOrDefault(); var offered = b.Offered; int more = b.Around.Length - 1, room = In - 210;
        var (said, ink) = b.At == Rider.Game.Mode.Foot ? ("The camera asks first, and its picture never leaves this computer.", 0xD8D0B0)
            : b.HasBike ? ($"{there.Name} is ready. {(b.Now.Watts > 0 ? $"You push {b.Now.Watts:0} watts." : "Turn the pedals to see it work.")}", Tint.Green)
            : there.Name != null ? ($"{there.Name}: {there.Words}", Tint.Yellow) : offered != null ? ($"{offered.Name}. Is that yours?", Tint.Yellow) : (b.Trouble ?? (b.Lost ? "Nothing found yet. Is the trainer plugged in and near? A phone or another program may be holding it: close Zwift and the Wahoo app there." : $"Looking for your trainer{Dots}\nTurn the pedals once to wake it. It connects by itself."), Tint.Yellow);
        if (b.At == Rider.Game.Mode.Bike && !b.HasBike && there.Name == null && offered != null) { room -= more > 0 ? 170 : 70; D.Button(lx + room + 8, sy + 6, 62, 26, "Yes", false, "Yes,", "that's my bike", () => b.Mine(true), D.Bold); if (more > 0) D.Button(lx + room + 74, sy + 6, 96, 26, $"Not mine ({more})", false, "Show", "the next one", () => b.Mine(false)); }
        // connected without a question, so there has to be a way out
        if (b.At == Rider.Game.Mode.Bike && b.Guessed != null && there.Address == b.Guessed) { room -= 104; D.Button(lx + room + 8, sy + 6, 96, 26, "Not mine", false, "Not", "my trainer", () => b.Mine(false)); }
        if (room >= 400) { room -= 104; D.Button(lx + room + 8, sy + 6, 96, 26, "Try it out", false, "Try", "how it feels, and set it", () => TryOut()); }
        var lines = said.Split('\n').SelectMany(l => D.Plain.Break(l, room - 20)).Take(2).ToArray(); for (int i = 0; i < lines.Length; i++) D.Text(D.Plain, lines[i], lx + 12, sy + (lines.Length == 1 ? 13 : 6) + i * 14, ink);
        Weight(b, lx + In - 196, sy + 6);
        D.Middle(D.Plain, $"The keyboard always works as well: W rides at walking pace, Shift sprints. It earns {Play.Keyed * 100:0}% of what legs do.", x, y + 153, PageW, 0xB8AE96);

        // Adventure is the game, so it has the room. Just ride stands beside it, as near as ever: one press
        const int Wide = 448, Slim = In - 10 - Wide; int dy = y + 174; bool wait = b.Waiting || !b.Ready;
        Door(lx, Wide, true, "Adventure", ""); Door(lx + Wide + 10, Slim, false, "Just ride", "Nobody wants anything from you.");
        void Door(int bx, int w, bool deeds, string name, string about)
        {
            bool last = b.Adventures == deeds; D.Sunk(bx, dy, w, 204); if (last) D.Prefer(); bool on = D.Place(bx, dy, w, 44, new Option(deeds ? "Go on an" : "Just", deeds ? "adventure" : "ride", () => b.Go(deeds)));
            Knob(bx, dy, w, 44, last && b.Waiting); if (last && b.Opening > 0) C.Fill(bx + 2, dy + 2, (int)((w - 4) * b.Opening), 40, 0x2F8A2F, 170);
            D.Middle(D.Large, last && b.Waiting ? "One moment" + Dots : last && b.Opening > 0 ? "Keep pedalling" : name, bx, dy + 7, w, on || last && b.Waiting ? Tint.White : Tint.Orange); if (!deeds) D.Middle(D.Plain, about, bx, dy + 48, w, 0xD8D0B0);
            if (deeds)
            {
                // the two kinds of it, the one of last time lit: free-roam starts at once, preset shows what there is
                int half = (w - 16) / 2; bool free = _wants.Roams; Kind(bx + 6, "Free-roam", free, "Start", () => b.Go(true, null, true)); Kind(bx + 10 + half, "Preset adventures", !free, "Show", () => { _wants.Roams = false; Changed?.Invoke(); });
                void Kind(int kx, string kind, bool chosen, string verb, Action does) { bool over = D.Place(kx, dy + 47, half, 22, new Option(verb, kind.ToLowerInvariant(), does)); Knob(kx, dy + 47, half, 22, chosen); D.Middle(D.Bold, kind, kx, dy + 52, half, over || chosen ? Tint.White : Tint.Orange); }
                if (free)
                {
                    string[] says = ["No goal, and nobody who sends you anywhere.", "Ride where you like. Quests, work, foes and treasure", "are all there when you stop for them, and everything", "you do counts as always."];
                    for (int i = 0; i < says.Length; i++) D.Middle(i == 0 ? D.Bold : D.Plain, says[i], bx, dy + 92 + i * 18 + (i > 0 ? 6 : 0), w, i == 0 ? Tint.White : 0xD8D0B0); return;
                }
            }
            var all = deeds ? b.Deeds : b.Rides; if (all.Length == 0) D.Middle(D.Plain, b.Ready ? "Nothing in particular today." : "The city is being built" + Dots, bx, dy + 118, w, 0x9A8A70);
            // the best next thing is the tallest, and says why; the other two are what else is worth it now
            for (int row = 0, by = dy + (deeds ? 73 : 66); row < Math.Min(3, all.Length); row++)
            {
                var it = all[row]; bool best = deeds && row == 0; int tall = best ? 50 : deeds ? 36 : 42; on = D.Place(bx + 6, by, w - 12, tall, new Option("Start", it.Name, () => b.Go(deeds, it)));
                D.Raised(bx + 6, by, w - 12, tall, on); if (best) C.Edge(bx + 7, by + 1, w - 14, tall - 2, 0xC8A030); C.Mid(Art[it.Icon], bx + 10, by, 36, tall); if (it.Other != null) { int ox = bx + w - (deeds ? 86 : 32); D.Button(ox, by + tall - 21, deeds ? 76 : 22, 18, deeds ? "Another" : ">", false, "Show", "another outing of two hours", () => b.Other(it), D.Small); } int tx = bx + 52, up = best ? 3 : deeds ? 4 : 7;
                D.Text(D.Bold, it.Name, tx, by + up, on ? Tint.White : Tint.Orange); if (deeds) D.Right(D.Bold, (best ? "Best next" : "") + (it.Minutes > 0 ? (best ? ", " : "") + (P is { } now ? now.Mine(it.Minutes) : Play.Mins(it.Minutes)) : ""), bx + w - 14, by + up, 0xF0C850);
                if (deeds) D.Text(D.Plain, it.Line, tx, by + up + 15, 0xD8D0B0); else Short(D.Plain, it.Line.Replace(" minutes", " min"), tx, by + up + 16, w - 64, 0xD8D0B0, 1); if (best) Short(D.Plain, it.Why.Length > 0 ? it.Why : it.More, tx, by + up + 30, w - (it.Other != null ? 146 : 64), 0xA8C890, 1);
                by += tall + 3;
            }
        }

        int ly = y + PageH - 60; D.Button(lx, ly, 96, 30, "Your look", false, "Change", "your look", b.Mirror, D.Bold); D.Button(lx + 104, ly, 96, 30, "Statistics", false, "Open", "every ride so far", () => AllStatistics(), D.Bold);
        D.Right(D.Plain, "How hard", lx + In - 4 * 92 - 6, ly + 9, 0xD8D0B0); for (int i = 0; i < 4; i++) { var g = Grade.All[i]; D.Button(lx + In - (4 - i) * 92 + 4, ly, 88, 30, g.Name, _wants.Level == g.Is, "Choose", g.Name, () => { b.Level(g.Is); Changed?.Invoke(); }, D.Bold); }
        D.Right(D.Plain, Pays(Grade.Of(_wants.Level), true), lx + In, ly + 35, 0xB8AE96);
    }
    /// <summary>What the rider weighs, with a button for less and one for more.</summary>
    void Weight(Begin b, int x, int y)
    {
        D.Text(D.Plain, "You weigh", x, y + 7, 0xD8D0B0); D.Button(x + 64, y, 28, 26, "-", false, "Less", "", () => b.Weigh(-1), D.Bold); D.Middle(D.Bold, $"{b.Kilograms:0} kg", x + 92, y + 7, 68, Tint.White); D.Button(x + 160, y, 28, 26, "+", false, "More", "", () => b.Weigh(1), D.Bold);
    }

    /// <summary>The name in letters of gold three times their size, lit from above and with a dark edge.</summary>
    void Logo(string name, int mx, int y, int big)
    {
        var f = D.Quill; int wide = f.Wide(name) * big, round = big * big * 17 / 25, x = mx - wide / 2; for (int a = -3; a <= 3; a++) for (int b = -3; b <= 4; b++) if (a * a + b * b <= round) f.Draw(C, name, x + a, y + b, 0x1A0E04, false, big);
        f.Draw(C, name, x, y + 2, 0x7A4A08, false, big); if (_gold?.W != wide + 5) _gold = Gold(name, wide, big); var (mask, gw, gh) = _gold!.Value;
        for (int v = 0; v < gh; v++) { float k = v / (float)gh, s = k < 0.45f ? 1 - k * 0.5f : 0.62f + (k - 0.45f) * 0.6f; int ink = (int)(255 * Math.Min(1, s * 1.02f)) << 16 | (int)(214 * s) << 8 | (int)(74 * s * s); for (int u = 0; u < gw; u++) if (mask[v * gw + u]) C.Dot(x + u, y + v, ink); }
    }
    (bool[] Mask, int W, int H)? _gold;
    (bool[], int, int) Gold(string name, int wide, int big) { var c = new Canvas(wide + 5, 130); D.Quill.Draw(c, name, 0, 0, 0xFFFFFF, false, big); return ([.. c.Pixels.Select(p => p != 0)], c.W, c.H); }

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
