using System.Numerics;
using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game.Old;

/// <summary>
/// The pages in front of the board, with rows as large as the window allows, and what is different on the board while a puzzle lies on it: Aris sits across, below it stands what
/// is wanted, and once it is solved any button brings the next one.
/// </summary>
sealed partial class OldScreen
{
    /// <summary>The page that lies on the board, or null when the board itself is there. Another part opens a page of its own with <see cref="ChessOpens"/>; Back leads from it to the first one.</summary>
    Action<int>? _chessAt; bool _chessList => _chessAt != null;
    void ChessOpens(Action<int>? page) { (_chessAt, _chessMenu, _chessSure, _held1, _at1) = (page, false, false, -1, -1); D.Forget(); _painted = -1; }
    void ChessBack() { if (_chessAt == ChessSays && (T.Going || T.Mode == ChessMode.Puzzles)) ChessOpens(null); else if (_chessAt == ChessFirst) Shut(); else ChessOpens(ChessFirst); }
    /// <summary>For a voice: another page, or "" for the board itself.</summary>
    void ChessTurns(string to)
    {
        if (!ChessWanted) { P.Menu.Close(); P.Sheet = false; OpenSheet("chess"); } if (to == "trophies") { Shut(); ChessShelf(); return; }
        ChessOpens(to switch { "first" => ChessFirst, "people" => ChessPeople, "fast" => ChessMinutes, "kinds" => ChessKinds, "says" => ChessSays, _ => null });
    }
    /// <summary>What can be called out at the board. Back leads to it again.</summary>
    void ChessSays(int x)
    {
        ChessTitle(x, _wants.VoiceByButton ? "Press H, then say" : T.HandsFree ? "On your move, just say" : $"Say \"{Rider.Voice.Ears.Name}\", then"); var all = Spoken.AtBoard; int each = (Tall - ChessHead - 8) / all.Length;
        for (int i = 0; i < all.Length; i++) { int y = ChessHead + i * each, ty = y + (each - 14 * Big2) / 2; if (i % 2 == 0) C.Fill(x + 10, y, ChessW - 20, each, 0x000000, 60); D.Text(D.Bold, all[i].Say, x + 20, ty, Tint.Yellow, true, Big2); D.Right(D.Plain, all[i].For, x + ChessW - 20, ty, Tint.White, true, Big2); }
    }
    /// <summary>For trials: the page that is open, as its method is called, empty for the board.</summary>
    public string ChessOpen => _chessAt?.Method.Name ?? "";

    /// <summary>The name of a kind, what it is about, and what is asked for when the rider chose it.</summary>
    static (string Name, string About, string Asks) KindOf(string? kind) => kind switch
    {
        "mate1" => ("Mate in one", "Over in one move", "mate in one"), "hanging" => ("Free men", "Nobody guards them", "take what's free"), "fork" => ("Forks", "One attacks two", "attack two at once"),
        "pin" => ("Pins", "Stuck in front", "make use of a pin"), "skewer" => ("Skewers", "Two in one line", "find the skewer"), "discovered" => ("Uncovered", "One steps aside", "uncover an attack"),
        "sacrifice" => ("Sacrifices", "Give little, win big", "give, then take"), "mate2" => ("Mate in two", "Over in two", "mate in two"), "promotion" => ("New queens", "Pawns with plans", "bring a pawn home"),
        "endgame" => ("Endgames", "Few men, much room", "find the way through"), "mate3" => ("Mate in three", "Over in three", "mate in three"), _ => ("All kinds", "One of everything", "find the best move"),
    };

    // ---- pages

    int ChessHead => 14 * Big2 + 16;
    void ChessTitle(int x, string title)
    {
        D.Middle(D.Bold, title, x, 9, ChessW, Tint.Orange, true, Big2);
        bool on = D.Place(W - 31, 9, 21, 21, new Option("Close", "", Shut)); C.Mid(Art[on ? "close_lit" : "close"], W - 31, 9, 21, 21);
    }
    /// <summary>What stands at the beginning: everything there is, in rows that a thumb hits on a bike.</summary>
    void ChessFirst(int x)
    {
        var rows = new List<(string Name, string About, Action<int, int, int> Paints, Action Does)>(); Action<int, int, int> Man(string name) => (mx, my, r) => { int size = r >= 47 ? 94 : r >= 30 ? 62 : 46; C.Mid(Art[$"chess_w_{name}_{size}"], mx - 47, my - 47, 94, 94); };
        if (T.Waits) { var p = T.Other!; rows.Add(("Go on", $"{p.Name}, move {T.WaitsAt}", (mx, my, r) => Portrait(p.Who, mx, my, r), () => { T.StopPuzzles(); ChessOpens(null); T.GoesOn(); })); }
        rows.Add(("Play", "A game without a clock", Man("king"), () => { T.Minutes = 0; ChessOpens(ChessPeople); }));
        rows.Add(("Fast game", "One to five minutes each", Watch, ChessMinutesPage));
        rows.Add(("Puzzles", T.Solved(null) is > 0 and var n ? $"Rating {T.Rating}, {n} solved" : "One good move, or a few", Man("knight"), () => ChessOpens(ChessKinds)));
        rows.Add(("Trophies", $"{Log.Done(G.Hero, Log.Chess).Have} of {Log.Chess.Entries.Length}", Man("queen"), () => { Shut(); ChessShelf(); }));
        ChessTitle(x, "Chess"); int each = Math.Min((Tall - ChessHead - 8) / rows.Count, Big2 == 1 ? 72 : Tall / 4), big = Big2 + 1;
        for (int i = 0; i < rows.Count; i++)
        {
            var (name, about, paints, does) = rows[i]; int y = ChessHead + i * each, h = each - 6, r = Math.Min(h / 2 - 8, 52), tx = x + 34 + 2 * r, ty = y + (h - 14 * big - 13 * Big2 - 4) / 2; bool on = D.Place(x + 10, y, ChessW - 20, h, new Option(name, "", does));
            if (i == 0) D.Prefer2(x + 10, y, ChessW - 20, h); D.Raised(x + 10, y, ChessW - 20, h, on); paints(x + 20 + r, y + h / 2, r);
            D.Text(D.Bold, name, tx, ty, on ? Tint.White : Tint.Orange, true, big); D.Text(D.Plain, about, tx, ty + 14 * big + 4, 0xE0D4B4, true, Fits(D.Plain, about, x + ChessW - 20 - tx));
        }
    }
    /// <summary>The size of letters with which a line fits.</summary>
    int Fits(Face f, string s, int w) => f.Wide(s) * Big2 > w ? 1 : Big2;
    void Watch(int mx, int my, int r)
    {
        r = r * 3 / 4; C.Disc(mx, my, r + 2, 0x0E0E0C); C.Disc(mx, my, r, 0xB08A3A); C.Disc(mx, my, r * 0.82f, 0xE8DCB8); Vector2 mid = new(mx, my);
        for (int i = 0; i < 12; i++) { var way = new Vector2(MathF.Sin(i * MathF.Tau / 12), -MathF.Cos(i * MathF.Tau / 12)); C.Line(mid + way * r * 0.66f, mid + way * r * 0.76f, 2, 0x3E3529); }
        C.Line(mid, mid + new Vector2(0, -r * 0.62f), Math.Max(2, r / 12f), 0x8A1E10); C.Line(mid, mid + new Vector2(r * 0.4f, r * 0.1f), Math.Max(2, r / 9f), 0x1A1814);
    }

    /// <summary>The kinds of puzzles in two columns, the easiest first, with how many of each are done.</summary>
    void ChessKinds(int x)
    {
        ChessTitle(x, $"Puzzles: rating {T.Rating}"); string?[] kinds = [null, .. ChessDeeds.Kinds]; int rows = (kinds.Length + 1) / 2, high = Math.Min((Tall - ChessHead - 8) / rows, Big2 == 1 ? 60 : 200), wide = (ChessW - 20) / 2;
        for (int i = 0; i < kinds.Length; i++)
        {
            string? kind = kinds[i]; var (name, about, _) = KindOf(kind); int cx = x + 10 + i % 2 * wide, y = ChessHead + i / 2 * high, w = wide - 4, h = high - 4, had = T.Solved(kind), all = HowMany(kind); bool on = D.Place(cx, y, w, h, new Option("Puzzles", name, () => { T.StartPuzzles(kind); ChessOpens(null); }));
            if (kind == T.Kind) D.Prefer2(cx, y, w, h); D.Raised(cx, y, w, h, on); int ty = y + Math.Max(4, (h - 14 * Big2 - 28 * Big2) / 2), low = ty + 28 * Big2 + 1; string done = $"{had} of {all}"; int far = D.Plain.Wide(done) * Big2 + 10;
            D.Text(D.Bold, name, cx + 10, ty, on ? Tint.White : Tint.Orange, true, Big2); D.Text(D.Plain, about, cx + 10, ty + 14 * Big2, 0xE0D4B4, true, Fits(D.Plain, about, w - 16));
            D.Bar(cx + 10, low + 4 * Big2, w - 20 - far, 5 * Big2, (float)had / Math.Max(1, all), 0x2E8A2E, 0x2A241B); D.Right(D.Plain, done, cx + w - 10, low, had > 0 ? Tint.Yellow : 0xC8C0B0, true, Big2);
        }
    }
    Dictionary<string, int>? _howMany; int HowMany(string? kind) { _howMany ??= Puzzles.All.GroupBy(p => p.Kind).ToDictionary(g => g.Key, g => g.Count()); return kind == null ? _howMany.Values.Sum() : _howMany.GetValueOrDefault(kind); }

    // ---- the board

    /// <returns>True when a press was for the puzzle: once it is over, every button but Back and Tab brings the next.</returns>
    bool PuzzleTakes(Bike.Press press)
    {
        if (!T.PuzzleOver || press is not (Bike.Press.Ok or Bike.Press.Left or Bike.Press.Right)) return false;
        // whoever was still choosing when it was solved shouldn't skip the applause
        if (P.Time - T.PuzzleAt > 0.5) T.NextPuzzle(); return true;
    }

    /// <summary>Below the board: what is wanted, or how it went, and one large button.</summary>
    void PuzzleMine(int x, int top, bool buttons)
    {
        int lx = x + 14, w = ChessW - 28, y = top + 14 * Big2 + 2 + (Big2 > 1 ? 3 : 1); top += Big2 > 1 ? 3 : 1; string side = T.White ? "White" : "Black", asks = KindOf(T.Kind == null && !T.Puzzle!.Kind.StartsWith("mate") ? null : T.Puzzle!.Kind).Asks;
        var (state, ink) = T.PuzzleState switch
        {
            PuzzleState.Wrong => ("Not that one", Tint.Orange), PuzzleState.Answers => ("Right! And now...", Tint.Green), PuzzleState.Shown => (T.PuzzleOver ? "That was the way" : "Watch", Tint.Orange), PuzzleState.Solved => (T.Tries == 0 ? "Solved!" : "Solved, and well earned!", Tint.Green),
            _ when T.Shown is { } s => ($"{Move.Name(s.From)} to {Move.Name(s.To)}?", Tint.Yellow), _ when _held1 >= 0 => ("Where to?", Tint.Yellow), _ when T.Tries > 0 => ($"Try again: {asks}", Tint.Yellow), _ => ($"{side} to move: {asks}", Tint.Yellow),
        };
        int big = Fits(D.Bold, state, w); D.Text(D.Bold, state, lx, top + (Big2 - big) * 6, ink, true, big);
        if (!buttons)
        {
            bool over = T.PuzzleOver; int bw = (over ? 100 : 76) + (Big2 - 1) * 34, bh = Math.Min(Tall - y - 8, 30), ty = y + (bh - 13 * Big2) / 2; // a gain is told, a loss isn't rubbed in
            var (rated, colour) = T.Gained is > 0 and var g ? ($"Rating {T.Rating} (+{g})", Tint.Green) : ($"Rating {T.Rating}", 0xC8C0B0);
            D.Text(D.Plain, rated, lx, ty, colour, true, Big2);
            if (over)
            {
                Large1(x + ChessW - 14 - bw, y, bw, bh, "Next", Big2, T.NextPuzzle); if (T.HandsFree) C.Fill(x + ChessW - 11 - bw, y + bh - 6, (int)((bw - 6) * Math.Clamp((P.Time - T.PuzzleAt) / ChessTable.NextAfter, 0, 1)), 3, 0x40FF40);
                int run = G.Hero.Counts.GetValueOrDefault("chess run"); if (T.PuzzleState == PuzzleState.Solved && T.Tries == 0 && run > 1) D.Right(D.Plain, $"{run} in a row", x + ChessW - 24 - bw, ty, Tint.Yellow, true, Big2);
            }
            else if (D.Button(x + ChessW - 14 - bw, y, bw, bh, "Menu (Tab)", false, "Open", "the menu", () => { _chessMenu = true; D.Forget(); })) D.Tip("Help, the answer, another puzzle");
            return;
        }
        void Back1() { _chessMenu = false; D.Forget(); } bool asked = T.PuzzleState == PuzzleState.Asks; List<(string Name, string Tip, bool May, Action Does)> all = [];
        if (T.PuzzleOver) all.Add(("Next", "Another puzzle", true, () => { T.NextPuzzle(); Back1(); }));
        else { all.Add(("Go on", "Back to the men", true, Back1)); all.Add((T.Nudge == null ? "Help" : "More", T.Nudge == null ? "Which man it is" : "Where it goes", asked && T.Hinted == null, () => { if (T.Help()) Back1(); })); all.Add(("Show", "Aris plays it for you", asked, () => { T.ShowAnswer(); Back1(); })); all.Add(("Skip", "Another one instead, no harm done", true, () => { T.SkipPuzzle(); Back1(); })); }
        all.Add(("Kinds", "Choose another kind of puzzle", true, () => ChessOpens(ChessKinds))); all.Add(("Chess", "Games, people and fast games", true, () => ChessOpens(ChessFirst))); ChessRow(lx, y, w, all);
    }
    /// <summary>The row of buttons below the board, their words as large as the longest allows.</summary>
    void ChessRow(int x, int y, int w, List<(string Name, string Tip, bool May, Action Does)> all)
    {
        int each = (w + 4) / all.Count, high = Math.Min(Tall - y - 10, 40), big = all.Max(b => D.Bold.Wide(b.Name)) * Big2 > each - 6 ? 1 : Big2;
        for (int i = 0; i < all.Count; i++) { var (name, tip, may, does) = all[i]; if (Large1(x + i * each, y, each - 4, high, name, big, does, may) && !D.Walks) D.Tip(tip); }
    }
    bool Large1(int x, int y, int w, int h, string text, int big, Action does, bool may = true)
    {
        bool on = D.Button(x, y, w, h, "", false, text, "", does, D.Bold, may); D.Middle(D.Bold, text, x, y + (h - 12 * big) / 2 - big, w, !may ? Tint.Grey : on ? Tint.White : Tint.Orange, true, big); return on;
    }

    /// <summary>Over the men: the square of the man that helps, a cross on a wrong move, and gold and a tick on the right one.</summary>
    void PuzzleOver(int bx, int by, Func<int, (int X, int Y)> at)
    {
        int s = Cell; float since = (float)(P.Time - T.PuzzleAt);
        if (T.Nudge is { } man && _held1 < 0) { var (x, y) = at(man); int cover = 150 + (int)(90 * MathF.Sin((float)_clock * 5)); for (int k = 0; k < Math.Max(3, s / 14); k++) C.Edge(x + k, y + k, s - 2 * k, s - 2 * k, 0x3E8BE0, cover); }
        if (T.Last is not { } last) return; var (lx, ly) = at(last.Move.To); Vector2 mid = new(lx + s / 2f, ly + s / 2f), corner = new(lx + s * 0.8f, ly + s * 0.2f); float r = s * 0.2f;
        if (T.PuzzleState == PuzzleState.Wrong && since > 0.3f) { C.Disc((int)corner.X, (int)corner.Y, r + 2, 0); C.Disc((int)corner.X, (int)corner.Y, r, 0xC05018); foreach (int k in new[] { -1, 1 }) C.Line(corner + new Vector2(-r, -r * k) * 0.45f, corner + new Vector2(r, r * k) * 0.45f, r * 0.28f, 0xFFFFFF); }
        if (!(T.PuzzleState is PuzzleState.Solved or PuzzleState.Answers) || since < 0.3f) return;
        C.Disc((int)corner.X, (int)corner.Y, r + 2, 0); C.Disc((int)corner.X, (int)corner.Y, r, 0x2E9A2E); C.Line(corner + new Vector2(-0.5f, 0.05f) * r, corner + new Vector2(-0.12f, 0.45f) * r, r * 0.28f, 0xFFFFFF); C.Line(corner + new Vector2(-0.12f, 0.45f) * r, corner + new Vector2(0.55f, -0.4f) * r, r * 0.28f, 0xFFFFFF);
        // a handful of gold flies up from where the last man landed, and stays within the board
        float t = since - 0.3f; if (T.PuzzleState != PuzzleState.Solved || t > 1.4f) return; C.Clip(bx, by, s * 8, s * 8);
        for (int i = 0; i < 26; i++) { float a = i * 2.39996f, fast = s * (1.6f + i * 7 % 10 * 0.17f), px = mid.X + MathF.Cos(a) * fast * t, py = mid.Y + MathF.Sin(a) * fast * t - s * 1.2f * t + s * 2.2f * t * t; C.Disc((int)px, (int)py, Math.Max(1.5f, s * 0.075f * (1 - t * 0.5f)), i % 3 == 0 ? 0xFFF080 : 0xF0B020, (int)(255 * Math.Clamp((1.4f - t) * 2, 0, 1))); }
        C.Whole();
    }
}
