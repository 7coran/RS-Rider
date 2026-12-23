using Rider.Rules;
namespace Rider.Game.Old;

/// <summary>The four pages of a first start: who you are, how you ride, your legs, and how it all works. Everything can be done with the mouse, with the keys, or from the bike.</summary>
sealed partial class OldScreen
{
    static readonly string[] s_steps = ["You", "Your bike", "Your legs", "How it works"];
    static readonly string[][] s_words = [["Man", "Woman"], ["Short", "Two", "Three", "Four", "Five", "Six"]];

    /// <summary>The frame all four share: which page this is, what it asks, and the way on and back.</summary>
    (int X, int Y) Sheet(Begin b, int x, int y, int w, int h, string asks, string next, bool may = true)
    {
        D.Framed(x, y, w, h); int n = s_steps.Length, each = (w - 24) / n;
        if (b.New) for (int i = 0; i < n; i++) { bool on = i == (int)b.Page, done = i < (int)b.Page; D.Middle(D.Small, s_steps[i], x + 12 + i * each, y + 14, each, on ? Tint.White : done ? Tint.Green : Tint.Grey); C.Fill(x + 16 + i * each, y + 30, each - 8, 3, on ? Tint.Orange : done ? 0x2F8A2F : 0x23201B); }
        D.Middle(D.Large, asks, x, y + 42, w, Tint.Yellow);
        if (b.Page != Page.Who || !b.New) D.Button(x + 16, y + h - 44, 100, 30, "Back", false, "Go", "back", () => b.Back(), D.Bold);
        D.Button(x + w - 176, y + h - 44, 160, 30, next, false, "Go", "on", b.Next, D.Bold, may); return (x + 20, y + 76);
    }

    void WhoPage(Begin b)
    {
        int w = 400, h = 424, x = 36, y = Math.Max(150, (Tall - h) / 2); var (lx, ly) = Sheet(b, x, y, w, h, b.New ? "Who are you?" : "Your look", b.New ? "Next" : "Done"); int row = 0; const int Left = 112;
        void Mark(int at) { if (b.Row == at && !b.Writing) C.Fill(x + 10, ly - 4, w - 20, 28, Tint.White, 26); }
        Mark(0); D.Text(D.Bold, "Name", lx, ly + 3, Tint.Orange); int nx = lx + Left, nw = w - 40 - Left; D.Sunk(nx, ly - 3, nw, 25);
        D.Text(D.Bold, H.Name + (b.Writing && _clock % 1 < 0.6 ? "|" : ""), nx + 8, ly + 4, Tint.White); if (H.Name == "" && !b.Writing) D.Text(D.Plain, "Rider", nx + 8, ly + 4, Tint.Grey); else if (H.Name == "") D.Text(D.Small, "type a name", nx + 20, ly + 5, Tint.Grey);
        D.Place(nx, ly - 3, nw, 25, new Option("Write", "your name", () => (b.Writing, b.Row) = (true, 0))); ly += 36;
        foreach (var (name, at, of, colours, to) in b.Rows())
        {
            row++; int mine = row; Mark(row); D.Text(D.Bold, name, lx, ly + 3, Tint.Orange); void Set(int i) { (b.Row, b.Writing) = (mine, false); to(i); Changed?.Invoke(); }
            if (colours != null)
                for (int i = 0; i < of; i++)
                {
                    int n = i, sx = lx + Left + i * 31; bool over = D.Place(sx, ly - 3, 28, 24, new Option("Choose", $"{name.ToLowerInvariant()} {i + 1}", () => Set(n)));
                    C.Fill(sx, ly - 3, 28, 24, i == at ? Tint.White : over ? Tint.Orange : 0x0E0E0C); C.Fill(sx + 2, ly - 1, 24, 20, (int)colours[i]); C.Fill(sx + 2, ly - 1, 24, 2, Tint.White, 50);
                }
            else if (of == 2) for (int i = 0; i < 2; i++) { int n = i; D.Button(lx + Left + i * 124, ly - 4, 120, 26, name == "Beard" ? i == 0 ? "None" : "Beard" : s_words[0][i], i == at, "Choose", name.ToLowerInvariant(), () => Set(n), D.Bold); }
            else
            {
                D.Button(lx + Left, ly - 4, 30, 26, "<", false, "Before", name, () => Set((at + of - 1) % of), D.Bold); D.Middle(D.Bold, of > 1 ? $"Style {at + 1} of {of}" : "Short", lx + Left + 30, ly + 3, 184, Tint.White); D.Button(lx + Left + 214, ly - 4, 30, 26, ">", false, "Next", name, () => Set((at + 1) % of), D.Bold);
            }
            ly += 33;
        }
        D.Button(x + 124, y + h - 44, 92, 30, "Surprise me", false, "Try", "somebody else", () => { b.Surprise(); Changed?.Invoke(); });
        if (!b.Ready) D.Middle(D.Plain, "You appear here in a moment" + Dots, x + w, Tall / 2, W - x - w, Tint.Yellow);
    }
    string Dots => new('.', (int)(_clock * 2) % 4);

    void HowPage(Begin b)
    {
        int w = 560, h = 360, x = (W - w) / 2, y = 168; bool bike = b.At == Mode.Bike, has = b.HasBike; var there = b.Paired.FirstOrDefault(); var offered = b.Offered;
        var (lx, ly) = Sheet(b, x, y, w, h, "How do you want to ride?", !bike || has ? "Next" : offered != null ? "That's my bike" : "Next", !bike || has || offered != null);
        string[] about = ["On a smart trainer. Hills get heavy, fights are sprints.", "You jog on the spot and a camera watches your steps.", "To look round. Slow going until you're strong."];
        for (int i = 0; i < 3; i++)
        {
            int n = i, bx = lx + i * 176; bool on = i == (int)b.At, over = D.Place(bx, ly, 168, 96, new Option("Choose", s_modes[i].Name, () => b.Choose((Mode)n))); D.Raised(bx, ly, 168, 96, over); if (on) C.Fill(bx + 2, ly + 2, 164, 92, 0x8A1E10, 130);
            D.Middle(D.Large, s_modes[i].Name, bx, ly + 10, 168, on ? Tint.White : Tint.Orange); D.Wrapped(D.Plain, about[i], bx + 8, ly + 50, 152, Tint.White, true, true);
        }
        ly += 110; D.Sunk(lx, ly, w - 40, 112);
        if (!bike) { D.Wrapped(D.Plain, b.At == Mode.Foot ? "It asks before the camera goes on. The picture stays on this computer and is never stored. Stand two metres away, seen from head to feet." : "W more, S less, Space a sprint, A and D steer. Or click where you want to go and the rider goes there by themself.", lx + 16, ly + 34, w - 72, Tint.White, true, true, 16); return; }
        string head = has ? $"{there.Name} is ready" : there.Name != null ? $"{there.Name}: {there.Words}" : offered != null ? $"{offered.Name}: is this yours?" : b.Trouble ?? "Looking for your trainer" + Dots;
        D.Wrapped(D.Bold, head, lx + 12, ly + 10, w - 64, has ? Tint.Green : Tint.Yellow, true, true, 15); if (has) { D.Middle(D.Plain, b.Now.Watts > 0 ? $"You push {b.Now.Watts:0} watts. It works." : "Turn the pedals to see it move.", lx, ly + 46, w - 40, Tint.White); return; }
        string[] helps = ["1. Plug the trainer in and turn the pedals once: that wakes it.", "2. Close Zwift, the Wahoo app and anything else that talks to it, on the phone too.", "3. Switch Bluetooth on in Windows. No need to pair it there."];
        if (offered != null && there.Name == null) D.Middle(D.Plain, "Say yes below, then turn the pedals to see that it is yours.", lx, ly + 54, w - 40, Tint.White);
        else for (int i = 0; i < helps.Length; i++) D.Text(D.Plain, helps[i], lx + 14, ly + 46 + i * 18, Tint.White);
        if (offered != null && b.Around.Length > 1) D.Button(lx + w - 150, ly + 8, 100, 22, $"{b.Around.Length - 1} more", false, "Show", "another", () => b.Press(Bike.Press.Map), D.Small);
    }

    void LegsPage(Begin b)
    {
        int w = 560, h = 360, x = (W - w) / 2, y = 168; var (lx, ly) = Sheet(b, x, y, w, h, "How strong are you?", "Next"); var g = Grade.Of(_wants.Level);
        D.Text(D.Bold, "You weigh", lx + 100, ly + 8, Tint.Orange); D.Button(lx + 200, ly, 34, 28, "-", false, "Lighter", "", () => b.Press(Bike.Press.Down), D.Bold); D.Middle(D.Large, $"{b.Kilograms:0} kg", lx + 238, ly - 1, 80, Tint.White); D.Button(lx + 322, ly, 34, 28, "+", false, "Heavier", "", () => b.Press(Bike.Press.Up), D.Bold);
        D.Middle(D.Plain, "It decides how hills feel. Nobody else sees it.", x, ly + 36, w, 0xD8D0B0); ly += 66;
        D.Middle(D.Bold, "Difficulty", x, ly, w, Tint.Orange); ly += 20;
        for (int i = 0; i < 4; i++) { var o = Grade.All[i]; int bx = lx + i * 131; D.Button(bx, ly, 126, 34, o.Name, _wants.Level == o.Is, "Choose", o.Name, () => { _wants.Level = o.Is; Changed?.Invoke(); }, D.Bold); }
        ly += 46; D.Sunk(lx, ly, w - 40, 78); D.Middle(D.Bold, g.Says, x, ly + 10, w, Tint.White); D.Middle(D.Plain, Pays(g, true), x, ly + 30, w, Tint.Green);
        D.Middle(D.Plain, "The game learns how strong you are as you ride and asks for that, never for more.", x, ly + 52, w, 0xD8D0B0);
    }

    void PlaysPage(Begin b)
    {
        int w = 560, h = 360, x = (W - w) / 2, y = 168; bool wait = b.Waiting || !b.Ready; var (lx, ly) = Sheet(b, x, y, w, h, $"That's all, {H.Name}", wait ? "One moment" + Dots : "Ride", !wait);
        string go = b.At switch { Mode.Bike => "Pedal and you move. Push harder and you mine, chop and hit harder.", Mode.Foot => "Jog and you move. Faster steps mine, chop and hit harder.", _ => "Hold W to move, Space to sprint. Mining and fighting go by themselves." };
        string turn = b.At == Mode.Keys ? "A and D choose a road. Click anything on the map or in a list and you are led there." : "The way is found for you. Click a place, or press R for routes, and just ride.";
        (string Name, string Says)[] all = [("Go", go), ("Follow", turn), ("Do", "Signs tell what a place is for. Enter does it, Backspace leaves it."), ("Help", "F1 to F12 open everything. The wrench has the options, and Esc brings you out.")];
        for (int i = 0; i < all.Length; i++) { int py = ly + i * 50; D.Sunk(lx, py, w - 40, 44); D.Text(D.Large, all[i].Name, lx + 14, py + 6, Tint.Orange); D.Wrapped(D.Plain, all[i].Says, lx + 100, py + (D.Plain.Wide(all[i].Says) > w - 156 ? 8 : 16), w - 156, Tint.White, true, false, 15); }
    }
}
