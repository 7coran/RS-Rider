using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game.Old;

/// <summary>What chess has brought: numbers on the left, trophies and things to wear on the right, the kinds of puzzles below. Opened from the collection's chess page, or with <see cref="ChessShelf"/>.</summary>
sealed partial class OldScreen
{
    static readonly string[] s_kindMen = ["w_king", "b_pawn", "w_knight", "w_bishop", "w_rook", "w_queen", "b_rook", "b_king", "w_pawn", "b_bishop", "b_queen"], s_kindShort = ["Mate in 1", "Free", "Fork", "Pin", "Skewer", "Reveal", "Gift", "Mate in 2", "Promote", "Endgame", "Mate in 3"];
    static string KindPicture(string kind) => $"chess_{s_kindMen[Math.Max(0, Array.IndexOf(ChessDeeds.Kinds, kind))]}_22";
    /// <summary>Opens the shelf, or shuts it.</summary>
    public void ChessShelf() { P.Menu.Close(); P.Sheet = false; OpenSheet("chess-shelf"); }

    [Sheet("chess-shelf")]
    void ShelfPage(int x, int y)
    {
        Sheet2(x, y, "Your chess"); int left = x + 14, top = y + 50, lw = 318, rx = left + lw + 8, rw = AllW - 28 - lw - 8, kh = 84, fh = 58, fy = y + AllH - fh - 12, ky = fy - kh - 8, high = ky - top - 8; string? told = null;
        // the numbers; before anything was tried they would only be noughts
        int Of(string what) => ChessDeeds.Count(H, what); int tried = Of("tried"), ly = top + 8; D.Sunk(left, top, lw, high); D.Text(D.Plain, "Rating", left + 12, ly + 6, Tint.Orange, true, 2); D.Right(D.Bold, tried == 0 ? "-" : $"{Of("rating")}", left + lw - 12, ly - 2, Tint.Yellow, true, 3); ly += 44;
        void Fact(string name, string value) { D.Text(D.Plain, name, left + 12, ly, Tint.Orange, true, 2); D.Right(D.Plain, value, left + lw - 12, ly, Tint.White, true, 2); ly += 30; }
        Fact("Puzzles", $"{Of("solved"):N0}"); Fact("In a row", Of("longest") > Of("run") ? $"{Of("run")}, best {Of("longest")}" : $"{Of("run")}"); Fact("Games won", Of("clock") > 0 ? $"{Of("won"):N0}, {Of("clock")} timed" : $"{Of("won"):N0}");
        var (done, paid) = ChessDeeds.Today(H, G.Day()); D.Text(D.Plain, paid ? "Today, paid" : "Today", left + 12, ly, Tint.Orange, true, 2); for (int i = 0; i < ChessDeeds.Daily; i++) C.Mid(Art["star_gold"], left + lw - 12 - (ChessDeeds.Daily - i) * 34, ly - 2, 32, 32, i < done ? 255 : 60); ly += 34;
        const int go = 46; int gy = top + high - go - 6; if (tried > 0 && ChessDeeds.Ranks.FirstOrDefault(r => r.Count > ChessDeeds.Best(H)) is { } rank) Fact("Next title at", $"{rank.Count}");
        bool lit = D.Place(left + 6, gy, lw - 12, go, new Option("Play", "chess", () => { if (!ChessWanted) Chess(); })); D.Raised(left + 6, gy, lw - 12, go, lit); D.Middle(D.Bold, "To the board", left + 6, gy + 8, lw - 12, lit ? Tint.White : Tint.Yellow, true, 2);
        // the shelf itself: eight trophies on two boards, and what can be worn beside them
        D.Sunk(rx, top, rw, high); int cw = (rw - 16) / 6, ch = (high - 12) / 2;
        for (int i = 0; i < 12; i++)
        {
            var f = ChessDeeds.Feats[i]; bool worn = i >= 8, has = H.Got.Contains(f.Id); int col = worn ? 4 + (i - 8) % 2 : i % 4, row = worn ? (i - 8) / 2 : i / 4, cx = rx + 6 + col * cw + (worn ? 4 : 0), cy = top + 6 + row * ch;
            if (!worn) { C.Fill(cx, cy + ch - 16, cw, 6, 0x6E4A28); C.Fill(cx, cy + ch - 16, cw, 1, 0x9A6E40); C.Fill(cx, cy + ch - 10, cw, 2, 0x20160C); } else D.Raised(cx + 2, cy + 2, cw - 4, ch - 6, D.Over(cx + 2, cy + 2, cw - 4, ch - 6));
            if (Stop(f, cx, cy, cw, ch)) C.Edge(cx + 1, cy + 1, cw - 2, ch - 4, Tint.Yellow); Shown2(Art[f.Id] ?? Art["map_quest"], cx + cw / 2, cy + ch / 2 - (worn ? 2 : 8), has);
        }
        // the kinds: how many of ten
        D.Sunk(left, ky, AllW - 28, kh); int kw = (AllW - 36) / ChessDeeds.Kinds.Length;
        for (int i = 0; i < ChessDeeds.Kinds.Length; i++)
        {
            var f = ChessDeeds.Feats[12 + i]; var (have, of) = f.Far(H); int cx = left + 4 + i * kw; if (Stop(f, cx, ky + 2, kw, kh - 4)) C.Fill(cx, ky + 2, kw, kh - 4, 0x6A5C48, 160);
            Shown2(Art[KindPicture(ChessDeeds.Kinds[i])], cx + kw / 2, ky + (C.Half ? 36 : 28), have > 0); if (!C.Half) D.Middle(D.Plain, s_kindShort[i], cx, ky + 50, kw, have >= of ? Tint.Green : Tint.White); else if (D.Over(cx, ky + 2, kw, kh - 4)) D.Tip(s_kindShort[i]); D.Bar(cx + 6, ky + kh - 16, kw - 12, 9, have / (float)of, have >= of ? 0x22A52A : 0xD8A020, 0x23201B);
        }
        if (told == null) told = ChessDeeds.Next(H) is { } next ? "Next: " + Says(next) : "That is all of it. The duck has asked for your autograph.";
        D.Sunk(left, fy, AllW - 28, fh); var lines = D.Plain.Break(told, (AllW - 52) / 2); for (int i = 0; i < Math.Min(2, lines.Count); i++) D.Text(D.Plain, lines[i], left + 12, fy + (lines.Count == 1 ? 14 : 1) + i * 26, 0xD8D0B0, true, 2);
        Cross(x, y);

        string Says(Feat f) { var (have, of) = f.Far(H); return H.Got.Contains(f.Id) ? $"{f.Name}. Yours." : $"{f.Name}. {f.How}{(of > 1 ? $": {have} of {of}" : "")}."; }
        bool Stop(Feat f, int cx, int cy, int w, int h) { bool wear = H.Got.Contains(f.Id) && Items.All.ContainsKey(f.Id), on = wear ? D.Place(cx, cy, w, h, new Option(H.Shown.ContainsValue(f.Id) ? "Take off" : "Show", f.Name, () => { H.Show(f.Id); D.Forget(); })) : D.Place(cx, cy, w, h, new Option("Look at", f.Name, () => { })); if (on) told = Says(f); return on; }
        // twice as large where it is had; a shadow of it where it isn't
        void Shown2(Sprite? s, int mx, int my, bool has) { if (s == null) return; if (has) Giant(s, mx, my, 2); else C.Mid(s, mx - s.W / 2, my - s.H / 2, s.W, s.H, 90, 60); }
    }
}
