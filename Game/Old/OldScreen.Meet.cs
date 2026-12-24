using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>What the first adventure asks on the way: who somebody is, and how hard it should be. Everything can be done with the mouse, with the keys, or from the bike.</summary>
sealed partial class OldScreen
{
    static readonly string[] s_steps = ["You", "How hard"];

    /// <summary>The frame both share: which of them this is, what it asks, and the way on and back.</summary>
    (int X, int Y) Sheet(Begin b, int x, int y, int w, int h, string asks, string next, bool may = true)
    {
        D.Framed(x, y, w, h); int n = s_steps.Length, each = (w - 24) / n, at = b.Page - Page.Who;
        if (b.Asks) for (int i = 0; i < n; i++) { bool on = i == at, done = i < at; D.Middle(D.Bold, s_steps[i], x + 12 + i * each, y + 12, each, on ? Tint.White : done ? Tint.Green : Tint.Grey); C.Fill(x + 16 + i * each, y + 30, each - 8, 3, on ? Tint.Orange : done ? 0x2F8A2F : 0x23201B); }
        D.Middle(D.Large, asks, x, y + 38, w, Tint.Yellow);
        D.Button(x + 16, y + h - 44, 100, 30, "Back", false, "Go", "back", () => b.Back(), D.Bold); D.Prefer();
        D.Button(x + w - 176, y + h - 44, 160, 30, next, false, "Go", "on", b.Next, D.Bold, may); return (x + 20, y + 76);
    }

    void WhoPage(Begin b)
    {
        int w = 400, h = 424, x = 36, y = Math.Min(Math.Max(b.At == Mode.Foot ? 180 : 150, (Tall - h) / 2), Tall - h - 8); var (lx, ly) = Sheet(b, x, y, w, h, b.Asks ? "Who are you?" : "Your look", b.Asks ? "Next" : "Done"); int row = 0; const int Left = 112;
        void Mark(int at) { if (b.Row == at && !b.Writing) C.Fill(x + 10, ly - 4, w - 20, 28, Tint.White, 26); }
        Mark(0); D.Text(D.Bold, "Name", lx, ly + 3, Tint.Orange); int nx = lx + Left, nw = w - 40 - Left; D.Sunk(nx, ly - 3, nw, 25);
        D.Text(D.Bold, H.Name + (b.Writing && _clock % 1 < 0.6 ? "|" : ""), nx + 8, ly + 4, Tint.White); if (H.Name == "" && !b.Writing) D.Text(D.Plain, "Rider", nx + 8, ly + 4, Tint.Grey); else if (H.Name == "") D.Text(D.Small, "type a name", nx + 20, ly + 5, Tint.Grey);
        D.Place(nx, ly - 3, nw, 25, new Option("Write", "your name", () => (b.Writing, b.Row) = (true, 0))); ly += 36;
        foreach (var (name, at, colours, names, to) in b.Rows())
        {
            row++; int mine = row, of = colours?.Length ?? names.Length; Mark(row); D.Text(D.Bold, name, lx, ly + 3, Tint.Orange); void Set(int i) { (b.Row, b.Writing) = (mine, false); to(i); Changed?.Invoke(); }
            if (colours != null)
                for (int i = 0; i < of; i++)
                {
                    int n = i, step = Math.Min(31, 251 / of), sx = lx + Left + i * step, sw = step - 3; bool over = D.Place(sx, ly - 3, sw, 24, new Option("Choose", $"{name.ToLowerInvariant()} {i + 1}", () => Set(n)));
                    C.Fill(sx, ly - 3, sw, 24, i == at ? Tint.White : over ? Tint.Orange : 0x0E0E0C); Eyes.Plainly = true; C.Fill(sx + 2, ly - 1, sw - 4, 20, (int)colours[i]); Eyes.Plainly = false; C.Fill(sx + 2, ly - 1, sw - 4, 2, Tint.White, 50);
                }
            else if (of == 2) for (int i = 0; i < 2; i++) { int n = i; D.Button(lx + Left + i * 124, ly - 4, 120, 26, names[i], i == at, "Choose", name.ToLowerInvariant(), () => Set(n), D.Bold); }
            else
            {
                D.Button(lx + Left, ly - 4, 30, 26, "<", false, "Before", name, () => Set((at + of - 1) % of), D.Bold); D.Middle(D.Bold, names[at], lx + Left + 30, ly + 3, 184, Tint.White); D.Button(lx + Left + 214, ly - 4, 30, 26, ">", false, "Next", name, () => Set((at + 1) % of), D.Bold);
            }
            ly += 33;
        }
        D.Button(x + 124, y + h - 44, 92, 30, "Surprise me", false, "Try", "somebody else", () => { b.Surprise(); Changed?.Invoke(); });
        if (!b.Ready) D.Middle(D.Plain, "You appear here in a moment" + Dots, x + w, Tall / 2, W - x - w, Tint.Yellow);
    }

    void LegsPage(Begin b)
    {
        var (x, y) = Middle(); bool wait = b.Waiting; var (lx, ly) = Sheet(b, x, y, PageW, PageH, "How hard should it be?", wait ? "One moment" + Dots : "Ride", !wait); const int In = PageW - 40, Each = (In - 24) / 4;
        for (int i = 0; i < 4; i++)
        {
            var g = Grade.All[i]; int bx = lx + i * (Each + 8); bool on = _wants.Level == g.Is; Knob(bx, ly, Each, 150, on); D.Place(bx, ly, Each, 150, new Option("Choose", g.Name, () => { b.Level(g.Is); Changed?.Invoke(); }));
            D.Middle(D.Large, g.Name, bx, ly + 5, Each, on ? Tint.White : Tint.Orange); int by = ly + 40; by += D.Wrapped(D.Plain, g.Says, bx + 10, by, Each - 20, Tint.White, middle: true, line: 15) + 8; D.Wrapped(D.Plain, Pays(g, true), bx + 10, by, Each - 20, on ? 0x90FF90 : Tint.Green, middle: true, line: 15);
        }
        D.Middle(D.Plain, "The game learns your strength as you ride and never asks for more than you have. All of this can be changed at any time.", lx, ly + 160, In, 0xD8D0B0);
        string go = b.At == Mode.Foot ? "Walk or jog and you move. Faster steps mine, chop and hit harder." : "Pedal and you move. Push harder and you mine, chop and hit harder.";
        (string Icon, string Says)[] all = [(b.At == Mode.Foot ? "icon_foot" : "icon_bike", go), ("map_route", "The way is found for you. Click a place, or press R for routes."), ("tick", "Signs tell what a place is for, and Enter does it. N, or Back on the bike, shows what to do next.")];
        for (int i = 0; i < all.Length; i++) { int py = ly + 184 + i * 42; D.Sunk(lx, py, In, 38); C.Mid(Art[all[i].Icon], lx + 6, py, 40, 38); D.Text(D.Bold, all[i].Says, lx + 56, py + 13, Tint.White); }
    }
}
