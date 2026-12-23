using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The four pages of a first start: how you ride, who you are, your legs, and how it all works. Everything can be done with the mouse, with the keys, or from the bike.</summary>
sealed partial class OldScreen
{
    static readonly string[] s_steps = ["How you ride", "You", "Your legs", "How it works"];

    /// <summary>The frame all four share: which page this is, what it asks, and the way on and back. From the second page on everything is twice as large: it is read from the saddle.</summary>
    (int X, int Y) Sheet(Begin b, int x, int y, int w, int h, string asks, string next, bool may = true)
    {
        D.Framed(x, y, w, h); int n = s_steps.Length, each = (w - 24) / n, big = w > 600 ? 2 : 1, foot = 44 + (big - 1) * 20;
        if (b.New) for (int i = 0; i < n; i++) { bool on = i == (int)b.Page, done = i < (int)b.Page; D.Middle(big > 1 ? D.Bold : D.Small, s_steps[i], x + 12 + i * each, y + 13, each, on ? Tint.White : done ? Tint.Green : Tint.Grey); C.Fill(x + 16 + i * each, y + 30, each - 8, 3, on ? Tint.Orange : done ? 0x2F8A2F : 0x23201B); }
        D.Middle(D.Large, asks, x, y + 42, w, Tint.Yellow);
        if (big > 1) { if (b.Page != Page.How) Large(x + 20, y + h - foot, 200, "Back", () => b.Back()); Large(x + w - 340, y + h - foot, 320, next, b.Next, may); return (x + 20, y + 82); }
        D.Button(x + 16, y + h - foot, 100, 30, "Back", false, "Go", "back", () => b.Back(), D.Bold);
        D.Button(x + w - 176, y + h - foot, 160, 30, next, false, "Go", "on", b.Next, D.Bold, may); return (x + 20, y + 76);
    }

    void WhoPage(Begin b)
    {
        int w = 400, h = 424, x = 36, y = Math.Min(Math.Max(b.At == Mode.Bike ? 150 : 180, (Tall - h) / 2), Tall - h - 8); var (lx, ly) = Sheet(b, x, y, w, h, b.New ? "Who are you?" : "Your look", b.New ? "Next" : "Done"); int row = 0; const int Left = 112;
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
                    C.Fill(sx, ly - 3, sw, 24, i == at ? Tint.White : over ? Tint.Orange : 0x0E0E0C); C.Fill(sx + 2, ly - 1, sw - 4, 20, (int)colours[i]); C.Fill(sx + 2, ly - 1, sw - 4, 2, Tint.White, 50);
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
    string Dots => new('.', (int)(_clock * 2) % 4);
    /// <summary>The largest interface leaves the pages hardly any room around them.</summary>
    bool Tight => Tall < AllH + 100;
    (int X, int Y) Wide() => ((W - AllW) / 2, Tight ? 4 : Math.Max((Tall - AllH) / 2, Math.Min(First!.At == Mode.Bike ? 150 : 176, Tall - AllH - 42)));

    void HowPage(Begin b)
    {
        var (x, y) = Wide(); const int w = AllW; bool bike = b.At == Mode.Bike, has = b.HasBike; var there = b.Paired.FirstOrDefault(); var offered = b.Offered;
        var (lx, ly) = Sheet(b, x, y, w, AllH, "How are you playing?", bike && !has && offered != null ? "That's my bike" : "Next", !bike || has || offered != null);
        string[] about = ["A smart trainer: hills get heavy, fights are sprints.", "Jog or walk on the spot. A camera watches your steps.", $"The slow way: {Play.Slowly(H.Total) * 100:0}% of the pace until you're strong."];
        for (int i = 0; i < 3; i++)
        {
            int n = i, bx = lx + i * 283; bool on = i == (int)b.At, over = D.Place(bx, ly, 274, 142, new Option("Choose", s_modes[i].Name, () => b.Choose((Mode)n))); D.Raised(bx, ly, 274, 142, over); if (on) C.Fill(bx + 2, ly + 2, 270, 138, 0x8A1E10, 130);
            D.Middle(D.Large, s_modes[i].Name, bx, ly + 6, 274, on ? Tint.White : Tint.Orange); Words(about[i], bx + 8, ly + 46, 258, Tint.White);
        }
        ly += 152; D.Sunk(lx, ly, w - 40, 192);
        if (!bike) { Words(b.At == Mode.Foot ? "It asks before the camera goes on. The picture stays on this computer and is never stored. Stand two metres away, seen from head to feet." : "W more, S less, Space a sprint, A and D steer. Or click where you want to go and the rider goes there by themself.", lx + 16, ly + 40, w - 72, Tint.White); return; }
        string head = has ? $"{there.Name} is ready" : there.Name != null ? $"{there.Name}: {there.Words}" : offered != null ? $"{offered.Name}: is this yours?" : b.Trouble ?? "Looking for your trainer" + Dots;
        Words(head, lx + 12, ly + (has ? 40 : 12), w - 64, has ? Tint.Green : Tint.Yellow, D.Bold); if (has) { Words(b.Now.Watts > 0 ? $"You push {b.Now.Watts:0} watts. It works." : "Turn the pedals to see it move.", lx, ly + 92, w - 40, Tint.White); return; }
        if (there.Name == null && offered != null) { Words("Say yes below, then turn the pedals to see that it is yours.", lx + 12, ly + 72, w - 64, Tint.White); if (b.Around.Length > 1) Large(lx + (w - 40 - 260) / 2, ly + 136, 260, $"Not mine ({b.Around.Length - 1} more)", () => b.Press(Bike.Press.Map)); return; }
        if (b.Trouble != null && there.Name == null) return;
        string[] helps = ["1. Plug the trainer in and turn the pedals once: that wakes it.", "2. Close Zwift and the Wahoo app, on the phone too.", "3. Switch Bluetooth on in Windows. No need to pair it there."];
        for (int i = 0; i < helps.Length; i++) D.Text(D.Plain, helps[i], lx + 24, ly + 66 + i * 36, Tint.White, true, 2);
    }

    void LegsPage(Begin b)
    {
        var (x, y) = Wide(); const int w = AllW; var (lx, ly) = Sheet(b, x, y, w, AllH, "How hard should it be?", "Next"); var g = Grade.Of(_wants.Level);
        D.Text(D.Bold, "You weigh", lx + 170, ly + 10, Tint.Orange, true, 2); Large(lx + 350, ly, 60, "-", () => b.Press(Bike.Press.Down)); D.Middle(D.Bold, $"{b.Kilograms:0} kg", lx + 414, ly + 10, 130, Tint.White, true, 2); Large(lx + 548, ly, 60, "+", () => b.Press(Bike.Press.Up));
        Words("It decides how hills feel. Nobody else sees it.", x, ly + 54, w, 0xD8D0B0); ly += 100;
        for (int i = 0; i < 4; i++) { var o = Grade.All[i]; int bx = lx + i * 211; bool on = _wants.Level == o.Is; Knob(bx, ly, 206, 50, on); D.Middle(D.Bold, o.Name, bx, ly + 11, 206, on ? Tint.White : Tint.Orange, true, 2); D.Place(bx, ly, 206, 50, new Option("Choose", o.Name, () => { _wants.Level = o.Is; Changed?.Invoke(); })); }
        ly += 60; D.Sunk(lx, ly, w - 40, 182); Words(g.Says, lx + 12, ly + 12, w - 64, Tint.White); Words(Pays(g, true), lx, ly + 76, w - 40, Tint.Green);
        Words("The game learns your strength as you ride and never asks for more.", lx + 12, ly + 112, w - 64, 0xD8D0B0);
    }

    void PlaysPage(Begin b)
    {
        var (x, y) = Wide(); const int w = AllW; bool wait = b.Waiting || !b.Ready; var (lx, ly) = Sheet(b, x, y, w, AllH, $"That's all, {H.Name}", wait ? "One moment" + Dots : "Ride", !wait);
        string go = b.At switch { Mode.Bike => "Pedal and you move. Push harder and you mine, chop and hit harder.", Mode.Foot => "Jog or walk and you move. Faster steps mine, chop and hit harder.", _ => "Hold W to move, Space to sprint. Work and fights go by themselves, but dodge the big blows." };
        string turn = b.At == Mode.Keys ? "A and D choose a road. Click anything on the map or in a list and you are led there." : "The way is found for you. Click a place, or press R for routes, and just ride.";
        (string Name, string Says)[] all = [("Go", go), ("Follow", turn), ("Do", "Signs tell what a place is for. Enter does it, Backspace leaves it."), ("Help", "N, or Back while you ride, shows what to do next. The wrench has the options, Esc brings you out.")];
        for (int i = 0; i < all.Length; i++) { int py = ly + i * 86; D.Sunk(lx, py, w - 40, 80); D.Text(D.Large, all[i].Name, lx + 16, py + 22, Tint.Orange); var lines = D.Plain.Break(all[i].Says, (w - 190) / 2); for (int l = 0; l < lines.Count; l++) D.Text(D.Plain, lines[l], lx + 130, py + (lines.Count > 1 ? 8 : 23) + l * 32, Tint.White, true, 2); }
    }
}
