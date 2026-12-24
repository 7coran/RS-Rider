using System.Numerics;
using Rider.Rules;

namespace Rider.Game.Old;

/// <summary>The chatbox at the bottom left: what was said and what happened, and in its place whoever speaks, a level gained or something to choose.</summary>
sealed partial class OldScreen
{
    const int ChatW = 519, ChatH = 142; int _chat; bool _folded; int _chatUp;
    static readonly string[] s_chats = ["All", "Game", "Public", "Private", "Channel", "Clan", "Trade"];
    /// <summary>A person's head for the chatbox, or nothing when nobody has painted one.</summary>
    public Func<string, Sprite?>? Head;

    void Chat()
    {
        int y0 = Tall - ChatH - 23, by = Tall - 23; bool speaks = P.Said != null || P.Choices.Length > 0 || P.Grown != null;
        D.Cover(0, by, ChatW, 23); D.Stone(0, by, ChatW, 23); C.Fill(0, by, ChatW, 1, 0x0E0E0C);
        for (int i = 0; i < 8; i++)
        {
            int n = i, x = i < 7 ? 3 + i * 62 : 3 + 7 * 62, w = i < 7 ? 59 : 79; bool on = _chat == i && !_folded && i < 7, over = D.Over(x, by + 1, w, 21);
            D.Raised(x, by + 1, w, 21, over); if (on) C.Fill(x + 2, by + 3, w - 4, 17, 0x9A8C74, 120);
            if (i == 7) { D.Middle(D.Small, "Report", x, by + 6, w, Tint.White); D.Place(x, by + 1, w, 21, new Option("Report", "abuse", () => P.Put("Your complaint has been taken by the Clerk. It is number 4,017. Please keep pedalling.", Channel.Game, "", 0x7F0000))); continue; }
            // something new in a tab that isn't looked at makes it blink
            bool fresh = !on && !_folded && i > 1 && P.Chat.Count > 0 && P.Chat[^1] is var l && (int)l.In == i - 1 && P.Time - l.At < 4 && (int)(_clock * 2) % 2 == 0; if (fresh) C.Fill(x + 2, by + 3, w - 4, 17, 0xC05A20, 150);
            if (i == 0) D.Middle(D.Small, "All", x, by + 6, w, Tint.White); else { D.Middle(D.Small, s_chats[i], x, by + 2, w, Tint.White); D.Middle(D.Small, i == 1 ? "Filtered" : "On", x, by + 11, w, i == 1 ? Tint.Yellow : Tint.Green); }
            D.Place(x, by + 1, w, 21, new Option("Switch tab", s_chats[i], () => { if (_chat == n && !_folded) _folded = true; else (_chat, _folded, _chatUp) = (n, false, 0); }, Tint.White));
        }
        if (speaks) { Speaks(0, y0); return; }
        if (_folded) return;
        bool clear = _wants.SeeChat;
        if (clear) C.Fill(0, y0, ChatW, ChatH, 0x1C1812, 110); else { D.Cover(0, y0, ChatW, ChatH); Parchment(0, y0); }
        // newest at the bottom, just over the line one would type on
        int left = 8, right = ChatW - 26, bottom = y0 + ChatH - 22, top = y0 + 6, high = 0; List<(string Text, int Colour)> lines = [];
        foreach (var l in P.Chat)
        {
            if (_chat == 0 ? l.In == Channel.Private : (int)l.In != _chat - 1) continue;
            int ink = l.Colour >= 0 && !clear ? l.Colour : l.In switch { Channel.Public => clear ? 0x9090FF : 0x0000FF, Channel.Private => clear ? 0x00FFFF : 0x7F0000, Channel.Route => clear ? 0xFF7070 : 0x7F0000, Channel.Clan => clear ? 0xFF7070 : 0x7F0000, Channel.Trade => clear ? 0xFF90FF : 0x7E007E, _ => clear ? l.Colour is 0xEF1020 ? 0xEF1020 : Tint.White : 0 };
            string before = l.In switch { Channel.Public => $"<{(clear ? "ffffff" : "000000")}>{Cap(l.Who)}:</> ", Channel.Private => $"From {Cap(l.Who)}: ", Channel.Route => $"[<{(clear ? "ffff00" : "0000ff")}>Routes</>] ", Channel.Clan => $"[<{(clear ? "ffff00" : "0000ff")}>Varrock</>] ", _ => "" };
            if (l.In == Channel.Public && l.Who == "") before = "";
            foreach (string part in D.Plain.Break(before + l.Text, right - left)) lines.Add((part, ink));
        }
        high = lines.Count * 14; int up = Math.Max(0, high - (bottom - top)); int from = up - Math.Clamp(_chatUp, 0, up);
        D.Scroll("chat", ref from, 4, top - 2, ChatW - 8, bottom - top + 4, Math.Max(high, bottom - top) + 4); _chatUp = Math.Max(0, up - from);
        C.Clip(4, bottom - (bottom - top) / 14 * 14, ChatW - 26, (bottom - top) / 14 * 14 + 2);
        for (int i = 0; i < lines.Count; i++) { int ly = high < bottom - top ? bottom - (lines.Count - i) * 14 : top + i * 14 - from; if (ly >= bottom - (bottom - top) / 14 * 14 - 1 && ly < bottom - 8) D.Text(D.Plain, lines[i].Text, left, ly + 1, lines[i].Colour, clear); }
        C.Whole(); C.Fill(6, bottom + 2, ChatW - 14, 1, clear ? 0x808080 : 0x807660);
        string hint = P.Now.OnFoot && !P.ByKeys ? "jog or walk to move, step aside to steer, raise a hand for yes" : P.KeysFree && P.ByKeys ? "W, A, S and D walk, the arrows turn the view, Enter says yes, N: what next?" : P.Bike.Pretend != null ? "W and S move, A and D steer, Enter says yes, N: what next?" : $"pedal to move, {(P.Bike.Lean != null ? "lean" : "A and D")} to steer, Enter says yes, Back: what next?";
        D.Text(D.Plain, $"{H.Name}: <{(clear ? "9090ff" : "0000ff")}>{(P.Time < 180 ? hint : "")}*</>", left, bottom + 6, clear ? Tint.White : 0, clear);
        D.Place(4, bottom + 3, ChatW - 10, 18); D.Place(4, top, ChatW - 30, bottom - top);
    }
    void Parchment(int x, int y) { D.PaperGround(x, y, ChatW, ChatH); C.Edge(x, y, ChatW, ChatH, 0x0E0E0C); C.Edge(x + 1, y + 1, ChatW - 2, ChatH - 2, 0x5A4F40); C.Edge(x + 2, y + 2, ChatW - 4, ChatH - 4, 0x2E281F); C.Edge(x + 3, y + 3, ChatW - 6, ChatH - 6, 0x7D705C, 150); }

    void Speaks(int x, int y)
    {
        D.Cover(x, y, ChatW, ChatH); Parchment(x, y); string go = P.ByKeys ? "Click here or press Space to continue" : "Click here to continue";
        void Go(int gx, int gw) { bool on = D.Place(x + 4, y + 4, ChatW - 8, ChatH - 8, new Option("Continue", "", P.Next)); D.Middle(D.Plain, go, gx, y + 108, gw, on ? Tint.White : Tint.Blue, false); }
        if (P.Choices.Length > 0)
        {
            D.Middle(D.Bold, "Select an Option", x, y + 16, ChatW, Tint.Name, false); int half = D.Bold.Wide("Select an Option") / 2; Sword(x + ChatW / 2 - half - 48, y + 23, false); Sword(x + ChatW / 2 + half + 8, y + 23, true);
            int n = P.Choices.Length, gap = n > 3 ? 20 : 26, ly = y + 42 + (3 - Math.Min(n, 3)) * 10;
            for (int i = 0; i < n; i++) { int k = i, py = ly + i * gap; bool marked = P.ByKeys && k == P.Marked; if (marked) C.Fill(x + 24, py - 3, ChatW - 48, gap - 4, 0x9A8C74, 90); bool on = D.Place(x + 20, py - 4, ChatW - 40, gap - 2, new Option("Continue", "", () => P.Choose(k))); string way = P.ByKeys ? "" : i == 0 ? "   (left)" : i == n - 1 ? "   (right)" : ""; D.Middle(D.Plain, (P.ByKeys || Voice is { On: true } ? $"{i + 1}. " : "") + P.Choices[i].Says + $"<8a7a58>{way}</>", x, py, ChatW, on ? Tint.White : 0, false); }
            return;
        }
        if (P.Said is { } l)
        {
            bool me = l.Who == "You"; var head = Head?.Invoke(me ? "You" : l.Who); int tx = x + (head == null ? 40 : me ? 20 : 118), tw = head == null ? ChatW - 80 : ChatW - 138;
            if (head != null) C.Mid(head, x + (me ? ChatW - 108 : 12), y + 18, 96, 108);
            D.Middle(D.Bold, me ? H.Name : Cap(l.Who), tx, y + 16, tw, Tint.Name, false); var lines = D.Plain.Break(l.Says, tw - 10); int ly = y + 66 - lines.Count * 8;
            for (int i = 0; i < lines.Count; i++) D.Middle(D.Plain, lines[i], tx, ly + i * 16, tw, 0, false); Go(tx, tw); return;
        }
        if (P.Grown is { } g)
        {
            var icon = Art[Big1(g.Skill)]; if (icon != null) for (int v = 0; v < icon.H; v++) for (int u = 0; u < icon.W; u++) if (icon[u, v] is var p && p >> 24 > 0) C.Fill(x + 34 + u * 2, y + 40 + v * 2, 2, 2, (int)(p & 255) << 16 | (int)(p & 0xFF00) | (int)(p >> 16 & 255));
            string an = g.Skill.ToString()[0] is 'A' ? "an" : "a"; int tx = x + 92, tw = ChatW - 112;
            D.Middle(D.Plain, $"Congratulations, you just advanced {an} {g.Skill} level!", tx, y + 24, tw, 0x000080, false); D.Middle(D.Plain, $"Your {g.Skill} level is now {g.Level}.", tx, y + 46, tw, 0, false);
            if (g.Brings != "") D.Wrapped(D.Plain, g.Brings, tx + 10, y + 68, tw - 20, 0x5A3A10, false, true, 15); Go(tx, tw);
        }
    }
    /// <summary>The little swords beside "Select an Option".</summary>
    void Sword(int x, int y, bool left) { for (int i = 0; i < 40; i++) { int px = left ? x + i : x + 39 - i; bool hilt = i is > 27 and < 31; for (int v = -1; v <= 1; v++) if (i > 2 || v == 0) C.Dot(px, y + v, i > 30 ? 0x5A3A18 : v == 0 ? 0xD8D8D0 : 0x8A8A86); if (hilt) for (int v = -4; v <= 4; v++) C.Dot(px, y + v, 0x6A5A30); } }
}
