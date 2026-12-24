using System.Numerics;
using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>Which men the next game of chess begins with: white, black, or the others each time.</summary>
    public int ChessColour { get; set; } = 2; /// <summary>A hint for every kilometre.</summary>
    public bool ChessLegs { get; set; } /// <summary>What stays marked for a moment is taken, for hands with only two buttons.</summary>
    public bool ChessWaits { get; set; } /// <summary>The squares a man can go to have a mark.</summary>
    public bool ChessMarks { get; set; } = true;
}

/// <summary>
/// The chessboard: a wide strip down the right side of the picture, so that the road, the rider and the numbers of the ride stay in sight on the left. The bars go through the men that
/// can move and OK takes one, then through the squares it can go to; Back lets go of it or opens the row of buttons. A fight, a hunt or a question puts the board aside, and it
/// comes back by itself.
/// </summary>
sealed partial class OldScreen
{
    const int LightSquare = 0xC8B088, DarkSquare = 0x8E6C46;
    ChessTable T => P.Chess; bool _chessMenu, _chessSure; int _held1 = -1, _at1 = -1, _turned = -1; double _marked; 
    /// <summary>The board is wanted; and it is there just now, not put aside.</summary>
    bool ChessWanted => SheetOpen("chess"); bool ChessUp => ChessWanted && !ChessAside;
    bool ChessAside => G.Doing is Doing.Fighting or Doing.Hunting or Doing.Down || P.Choices.Length > 0;
    /// <summary>For pictures and trials: whether the board stands there, and the square the bars are on.</summary>
    public bool ChessStands => ChessUp; public int ChessMark => _at1 < 0 ? -1 : _at1 & 63;
    // a square is as large as its men were drawn for, and large letters go with it wherever there is room
    int Cell => Tall >= 1000 ? 94 : Tall >= 680 ? 62 : 46; int Big2 => Tall >= 680 && Large2 ? 2 : 1; int Rim => Tall >= 680 ? 22 : 13; int ChessW => Cell * 8 + Rim * 2; int ChessX => W - ChessW;
    /// <summary>What is free beside the board, between the numbers of the ride and its edge.</summary>
    int ChessFree => Math.Min(460, ChessX - (P.JustRiding ? RideW + 6 : 0) - 16); int ChessMid => ((P.JustRiding ? RideW + 6 : 0) + ChessX) / 2;

    /// <summary>Opens the board with what is going on there, or its first page; or puts it away.</summary>
    public void Chess() { P.Menu.Close(); P.Sheet = false; if (!ChessWanted) ChessOpens(T.Going || T.Mode == ChessMode.Puzzles ? null : ChessFirst); OpenSheet("chess"); if (ChessWanted) T.GoesOn(); }
    void Sits(Player p) { if (!ChessWanted) { P.Sheet = false; OpenSheet("chess"); } T.Begin(p); ChessOpens(null); }

    /// <summary>Before every picture: the game goes on, whether or not the board can be seen.</summary>
    void ChessFrame()
    {
        if (T.Sit == null) { T.Sit = Sits; T.Shows = () => { if (!ChessWanted) Chess(); }; T.Shuts = () => { if (ChessWanted) Shut(); }; T.Turns = ChessTurns; }
        (T.Colour, T.LegsHelp) = (_wants.ChessColour, _wants.ChessLegs); ChessTimes(); (T.Open, T.Wanted) = (ChessUp && !_chessList, ChessWanted); T.Page = ChessUp && _chessList ? ChessOpen : null; T.Step(); if (!ChessWanted) return;
        if (T.Mode == ChessMode.Game && T.Other == null && _chessAt == null) _chessAt = ChessFirst;
        // puzzles may be begun from outside, by a voice or a quest: then no page stays before them
        if (_turned != T.Turn) { _turned = T.Turn; _held1 = -1; _at1 = -1; _chessSure = false; _marked = _clock; if (T.Mode == ChessMode.Puzzles) { if (_chessAt != null) ChessOpens(null); } else if (!T.Going && _chessAt == null && !_chessMenu) { _chessMenu = true; D.Forget(); } }
        ChessBegan();
        if (_wants.ChessWaits && T.MyTurn && !_chessMenu && _at1 >= 0 && _marked > 0 && _clock - _marked > 2.6) { _marked = 0; ChessTakes(Bike.Press.Ok); }
    }

    // ---- hands without a mouse

    /// <summary>The men that can move, from left to right as they stand; or the ways of the one that is held.</summary>
    List<Move> ChessMoves => T.MyTurn ? T.Match.Legal() : [];
    int Column(int square) => T.White ? square & 7 : 7 - (square & 7); int Line1(int square) => T.White ? 7 - square / 8 : square / 8;
    int[] Stops1() => [.. (_held1 < 0 ? ChessMoves.Select(m => (int)m.From).Distinct() : ChessMoves.Where(m => m.From == _held1).Select(m => m.To | (int)m.Promotes << 8)).OrderBy(s => Column(s & 63)).ThenByDescending(s => Line1(s & 63)).ThenByDescending(s => s >> 8)];

    /// <returns>False when the press is for the row of buttons, which is walked through like any window.</returns>
    bool ChessTakes(Bike.Press press)
    {
        if (_chessList) { if (press == Bike.Press.Back) { ChessBack(); return true; } return press == Bike.Press.Map; }
        if (press is Bike.Press.Map || press == Bike.Press.Back && _held1 < 0 && !_chessMenu) { _chessMenu = !_chessMenu; _chessSure = false; D.Forget(); return true; }
        if (_chessMenu) { if (press != Bike.Press.Back) return false; if (T.Going || T.Mode == ChessMode.Puzzles) { _chessMenu = false; D.Forget(); } else Shut(); return true; }
        if (PuzzleTakes(press)) return true;
        if (press == Bike.Press.Back) { (_at1, _held1) = (_held1, -1); _marked = 0; return true; }
        var all = Stops1(); if (all.Length == 0) return true; int at = Array.IndexOf(all, _at1); _marked = _clock;
        switch (press)
        {
            case Bike.Press.Left: _at1 = at < 0 ? all[^1] : all[(at - 1 + all.Length) % all.Length]; break;
            case Bike.Press.Right: _at1 = at < 0 ? all[0] : all[(at + 1) % all.Length]; break;
            case Bike.Press.Up or Bike.Press.Down or Bike.Press.UTurn:
                if (at < 0) { _at1 = all[all.Length / 2]; break; }
                int way = press == Bike.Press.Up ? -1 : 1, me = _at1 & 63; var next = all.Where(s => (Line1(s & 63) - Line1(me)) * way > 0).OrderBy(s => Math.Abs(Line1(s & 63) - Line1(me)) + 2 * Math.Abs(Column(s & 63) - Column(me))).ThenByDescending(s => s >> 8).ToArray(); if (next.Length > 0) _at1 = next[0]; break;
            case Bike.Press.Ok:
                if (T.Shown is { } p && _held1 < 0 && at < 0) { T.Move(Move.Name(p.From), Move.Name(p.To)); break; }
                if (at < 0) { _at1 = T.Hinted is { } h && _held1 < 0 ? h.From : T.Nudge ?? all[0]; break; }
                if (_held1 < 0) { _held1 = _at1; var ways = Stops1(); _at1 = T.Hinted is { } to && to.From == _held1 ? to.To | (int)to.Promotes << 8 : ways.OrderByDescending(s => T.Match.Now.Takes(new((byte)_held1, (byte)(s & 63)))).ThenByDescending(s => s >> 8).First(); }
                else T.Move(new Move((byte)_held1, (byte)(_at1 & 63), (Man)(_at1 >> 8)));
                break;
            default: return false;
        }
        return true;
    }

    // ---- the picture

    [Sheet("chess")]
    void ChessPage(int _, int __)
    {
        if (ChessAside) return;
        int x = ChessX; D.Only(); D.Cover(x, 0, ChessW, Tall); D.Framed(x, 0, ChessW, Tall);
        if (_chessAt != null) { _chessAt(x); return; }
        int side = Cell * 8, by = (Tall - side) / 2 + (Tall >= 680 ? 2 : 4), bx = x + Rim; bool buttons = _chessMenu;
        Across(x, by - Rim); Board(bx, by); Mine(x, by + side + Rim, buttons);
        // painted last, so that whoever walks begins with the buttons
        int s = 21; bool on = D.Place(W - s - 10, 9, s, s, new Option("Close", "", Shut)); C.Mid(Art[on ? "close_lit" : "close"], W - s - 10, 9, s, s);
    }
    /// <summary>A face in a round window, or a chessman where nobody was photographed.</summary>
    void Portrait(string who, int mx, int my, int r) { C.Disc(mx, my, r + 2, 0x0E0E0C); C.Disc(mx, my, r + 1, 0x8F826C); C.Disc(mx, my, r, 0x2E281F); if (Head?.Invoke(who) is { } h) C.Turned(h, mx, my, r - 1, h.W / 2f, h.H / 2f, 0, 1, h.W / (2f * r)); else C.Mid(Art["chess_icon"], mx - 18, my - 16, 36, 32); }

    static readonly Player s_aris = new("aris", "Aris", "Aris", 0, "", Players.Helper);
    /// <summary>Who sits across, what they say, and the men they have lost.</summary>
    void Across(int x, int low)
    {
        bool puzzle = T.Mode == ChessMode.Puzzles; var p = puzzle ? s_aris : T.Other!; int r = Math.Min(low / 2 - 6, Tall >= 1000 ? 52 : 40), left = x + 14 + r * 2 + 10, w = W - left - 14; Portrait(p.Who, x + 12 + r, low / 2 + 1, r); bool timed = !puzzle && T.Timed > 0; w -= timed ? 26 + ChessTime(false, W - 40, 4, low - 6) : 0;
        D.Text(D.Bold, p.Name, left, 9, Tint.Orange, true, Big2); var t = T.Against(p); string score = puzzle ? KindOf(T.Kind).Name : t.All == 0 ? $"Level {p.Level} of {Players.All.Length}" : $"You {t.Won}, drawn {t.Drawn}, lost {t.Lost}"; if (D.Bold.Wide(p.Name) * Big2 + D.Plain.Wide(score) + 50 < w) D.Right(D.Plain, score, timed ? left + w : W - 40, 14, 0xC8C0B0);
        int ly = 9 + 14 * Big2 + (Big2 > 1 ? 2 : 4), line = 13 * Big2 - (Big2 > 1 ? 2 : 0), room = low - ly - 4;
        string says = T.Said != "" && (puzzle || P.Time - T.SaidAt < 6 + T.Said.Length * 0.06) ? T.Said : T.Thinks && P.Time - (T.Last?.At ?? 0) > 1 ? "..." : ""; if (says == "") { Lost1(!T.White, left, ly + 4); return; }
        // large where it fits, small where it doesn't
        int big = Big2; var lines = D.Plain.Break(says, w / big); if (lines.Count * line > room && big > 1) { big = 1; line = 14; lines = D.Bold.Break(says, w); }
        for (int i = 0; i < lines.Count && (i + 1) * line <= room + 4; i++) D.Text(big == Big2 ? D.Plain : D.Bold, lines[i], left, ly + i * line, says[0] == '.' && says.Length == 3 ? 0xC8C0B0 : Tint.Yellow, true, big);
    }
    /// <summary>The men of one colour that are off the board.</summary>
    void Lost1(bool white, int x, int y) { int dx = 0; Man was = Man.None; foreach (var m in T.Match.Taken(white)) { if (was != Man.None) dx += m == was ? 12 : 19; was = m; C.Show(Art[Picture(m, white, 22)], x + dx, y); } }
    static string Picture(Man m, bool white, int size) => $"chess_{(white ? 'w' : 'b')}_{Low(m.ToString())}_{size}";

    void Board(int bx, int by)
    {
        int s = Cell, side = s * 8; var now = T.Match.Now; C.Edge(bx - 2, by - 2, side + 4, side + 4, 0x0E0E0C); C.Edge(bx - 1, by - 1, side + 2, side + 2, 0x6E5A3A); (int X, int Y) At(int square) => (bx + Column(square) * s, by + Line1(square) * s);
        for (int i = 0; i < 8; i++)
        {
            string file = ((char)('a' + (T.White ? i : 7 - i))).ToString(), rank = (T.White ? 8 - i : i + 1).ToString();
            D.Middle(D.Bold, file, bx + i * s, by + side + (Big2 > 1 ? -1 : 0), s, 0xE8DCB8, true, Big2); D.Middle(D.Bold, rank, bx - Rim + 1, by + i * s + (s - 13 * Big2) / 2, Rim, 0xE8DCB8, true, Big2);
        }
        for (int q = 0; q < 64; q++) { var (x, y) = At(q); C.Fill(x, y, s, s, ((q & 7) + q / 8) % 2 == 1 ? LightSquare : DarkSquare); }
        // what moved last, a king in danger, what is meant and what is held
        if (T.Last is { } last) { foreach (int q in new int[] { last.Move.From, last.Move.To }) { var (x, y) = At(q); C.Fill(x, y, s, s, T.Mode == ChessMode.Puzzles && T.PuzzleState == PuzzleState.Wrong ? 0xD06020 : 0xD8C020, 95); } }
        if (now.Check) for (int q = 0; q < 64; q++) if (now[q] is (Man.King, var white) && white == now.WhiteMoves) { var (x, y) = At(q); C.Fill(x, y, s, s, 0xD02010, 150); }
        int over = D.Over(bx, by, side, side) && !D.Walks ? Enumerable.Range(0, 64).First(q => { var (x, y) = At(q); return D.Over(x, y, s, s); }) : -1; var moves = ChessMoves;
        if (_held1 >= 0) { var (x, y) = At(_held1); C.Fill(x, y, s, s, 0x40C040, 130); }
        // a man slides to where it goes; the taken one is there until it is reached
        float slide = T.Last is { } went && P.Time - went.At < 0.35 ? 1 - (float)((P.Time - went.At) / 0.35) : 0; slide = slide * slide * (3 - 2 * slide); int slides = slide > 0 && T.Match.Moves.Count > 0 ? T.Last!.Value.Move.To : -1;
        for (int q = 0; q < 64; q++) if (q != slides && now[q] is { Man: not Man.None } m) { var (x, y) = At(q); C.Show(Art[Picture(m.Man, m.White, s)], x, y); }
        if (_held1 >= 0 && _wants.ChessMarks) foreach (int q in moves.Where(m => m.From == _held1).Select(m => (int)m.To).Distinct()) { var (x, y) = At(q); if (now.Takes(new((byte)_held1, (byte)q))) for (int k = 0; k < Math.Max(3, s / 16); k++) C.Edge(x + k, y + k, s - 2 * k, s - 2 * k, 0x30A030, 210); else C.Disc(x + s / 2, y + s / 2, s / 7f, 0x2E8A2E, 210); }
        if (slides >= 0) { var move = T.Last!.Value.Move; var (x, y) = At(move.To); var (fx, fy) = At(move.From); var m = now[move.To]; C.Show(Art[Picture(m.Man, m.White, s)], x + (int)((fx - x) * slide), y + (int)((fy - y) * slide)); }
        if (T.Hinted is { } hint) Arrow(At(hint.From), At(hint.To), s, 0x3E8BE0); if (T.Shown is { } shown) Arrow(At(shown.From), At(shown.To), s, 0xF0B020);
        if (T.Mode == ChessMode.Puzzles) PuzzleOver(bx, by, At);
        if (!_chessMenu && _at1 >= 0 && T.MyTurn)
        {
            var (x, y) = At(_at1 & 63); int ink = (int)(_clock * 3) % 2 == 0 ? 0xFFFF00 : 0xFFFFFF, thick = Math.Max(3, s / 14); C.Edge(x - 1, y - 1, s + 2, s + 2, 0); for (int k = 0; k < thick; k++) C.Edge(x + k, y + k, s - 2 * k, s - 2 * k, ink); C.Edge(x + thick, y + thick, s - 2 * thick, s - 2 * thick, 0);
            // a pawn that arrives shows what it would become
            if (_at1 >> 8 is > 0 and var becomes) C.Show(Art[Picture((Man)becomes, T.White, s)], x, y);
            if (_wants.ChessWaits && _marked > 0) C.Fill(x + thick, y + s - thick - 5, (int)((s - 2 * thick) * Math.Clamp((_clock - _marked) / 2.6, 0, 1)), 4, 0x40FF40);
        }
        if (over < 0) return;
        // the mouse: a man is taken with one click and put down with another
        var here = moves.Where(m => m.From == _held1 && m.To == over).OrderByDescending(m => m.Promotes).ToArray(); var (ox, oy) = At(over);
        void Take(int q) => (_held1, _at1, _marked) = (q, -1, 0);
        if (here.Length > 0) D.Place(ox, oy, s, s, [.. here.Select(m => new Option(m.Promotes == Man.None ? "Move" : $"Become a {Low(m.Promotes.ToString())}", m.Promotes == Man.None ? "to " + Move.Name(over) : "", () => T.Move(m)))]);
        else if (moves.Exists(m => m.From == over)) { C.Edge(ox, oy, s, s, Tint.White, 160); D.Place(ox, oy, s, s, new Option(over == _held1 ? "Put back" : "Take", $"the {Low(now[over].Man.ToString())}", () => Take(over == _held1 ? -1 : over))); }
        else if (_held1 >= 0) D.Place(ox, oy, s, s, new Option("Put back", "", () => Take(-1)));
    }
    void Arrow((int X, int Y) from, (int X, int Y) to, int s, int ink)
    {
        Vector2 a = new(from.X + s / 2, from.Y + s / 2), b = new(to.X + s / 2, to.Y + s / 2), way = Vector2.Normalize(b - a), side = new(-way.Y, way.X), neck = b - way * s * 0.36f; a += way * s * 0.2f; b -= way * s * 0.06f;
        foreach (var (wide, colour) in new[] { (s * 0.16f + 4, 0), (s * 0.16f, ink) }) { C.Line(a, neck, wide, colour); for (float k = 0; k <= 1; k += 0.05f) { var mid = Vector2.Lerp(neck, b, k); var half = side * s * 0.22f * (1 - k); C.Line(mid - half, mid + half, colour == 0 ? 7 : 3, colour); } }
    }

    /// <summary>Below the board: whose move it is, the last moves, and the buttons when they are asked for.</summary>
    void Mine(int x, int top, bool buttons)
    {
        if (T.Mode == ChessMode.Puzzles) { PuzzleMine(x, top, buttons); return; }
        int lx = x + 14, w = ChessW - 28, line = 14 * Big2; var match = T.Match; top += Big2 > 1 ? 3 : 1; int clock = ChessTime(true, x + ChessW - 14, top, buttons ? line + 2 : Tall - top - 6), end = x + ChessW - 14 - clock;
        string how = P.ByKeys ? "Arrows and Enter" : "Left, right, OK", state = !T.Going ? T.Match.Outcome == Outcome.Draw ? $"A draw: {match.Why}" : match.Why == "resigned" ? T.Won ? "They gave up. You win!" : "You gave up" : $"{(T.Won ? "You win" : T.Other!.Name + " wins")}{T.Why}"
            : T.Shown is { } s ? $"{Move.Name(s.From)} to {Move.Name(s.To)}?" : !T.MyTurn ? $"{T.Other!.Name} thinks" : now1() ? "Check! Your move" : _held1 >= 0 ? "Where to?" : T.Searching ? "Looking for a hint" : "Your move"; bool now1() => match.Now.Check;
        D.Text(D.Bold, state, lx, top, !T.Going ? T.Won ? Tint.Green : Tint.Orange : T.MyTurn ? Tint.Yellow : 0xC8C0B0, true, Big2);
        // the last moves, as many as there is room for
        for (int from = Math.Max(0, (match.Moves.Count - 1) / 2 * 2 - 8); from < match.Moves.Count; from += 2)
        {
            string last = string.Join(' ', Enumerable.Range(from, match.Moves.Count - from).Select(i => (i % 2 == 0 ? $"{i / 2 + 1}. " : "") + match.Moves[i].San)); if (D.Plain.Wide(last) > w - clock - D.Bold.Wide(state) * Big2 - 20) continue;
            D.Right(D.Plain, last, end, top + (Big2 > 1 ? 9 : 1), 0xE0D4B4); break;
        }
        int y = top + line + 2;
        if (!buttons)
        {
            Lost1(T.White, lx, y + (Big2 > 1 ? 4 : 0)); int bw = 76 + (Big2 - 1) * 34, bh = Math.Min(Tall - y - 8, 30); if (D.Button(end - bw, y, bw, bh, "Menu (Tab)", false, "Open", "the menu", () => { _chessMenu = true; D.Forget(); })) D.Tip("Take back, hints, a new game");
            if (T.Match.Moves.Count < 4 && T.MyTurn) D.Right(D.Plain, _wants.ChessWaits ? "Left, right, and wait" : how + ", or the mouse", end - 10 - bw, y + (bh - 12) / 2 - 1, 0xC8C0B0); else if (_wants.ChessLegs && T.Going) D.Right(D.Plain, $"{T.Hints} hint{(T.Hints == 1 ? "" : "s")}{(T.Hints < ChessTable.MostHints ? $", next in {T.ToHint} m" : "")}", end - 10 - bw, y + (bh - 12) / 2 - 1, T.Hints > 0 ? 0x80C0FF : 0xC8C0B0);
            return;
        }
        List<(string Name, string Tip, bool May, Action Does)> all = []; void Back1() { _chessMenu = false; D.Forget(); }
        if (T.Going) { all.Add(("Go on", "Back to the men", true, Back1)); all.Add(("Take back", "Your last move, and the answer to it", T.Match.Moves.Count > (T.White ? 1 : 2) || !T.MyTurn && T.Match.Moves.Count > 0, () => { if (T.Undo()) Back1(); })); if (_wants.ChessLegs) all.Add(($"Hint ({T.Hints})", "One for every kilometre you ride", T.Hints > 0 && T.MyTurn, () => { if (T.Hint()) Back1(); })); all.Add((_chessSure ? "Really?" : "Give up", "The game is lost then", true, () => { if (_chessSure) T.Resign(); else _chessSure = true; })); }
        else all.Add((T.NextIn > 0 ? $"Again ({T.NextIn})" : "Again", "Another game against the same", true, () => { T.New(); Back1(); }));
        all.Add(("Others", "Choose somebody else to play", true, () => ChessOpens(ChessPeople))); all.Add(("Chess", "Puzzles and fast games", true, () => ChessOpens(ChessFirst))); all.Add(("Close", "Everything stays as it stands", true, Shut)); ChessRow(lx, y, w, all);
    }

    /// <summary>Everybody who plays, the easiest on top, each with a word about them and the score so far.</summary>
    void ChessPeople(int x)
    {
        int head = 14 * Big2 + 16, rows = Players.All.Length, line = Math.Min((Tall - head - 8) / rows, Big2 == 1 ? 64 : 200), r = Math.Min(line / 2 - 5, 40); D.Middle(D.Bold, T.Minutes > 0 ? $"{T.Minutes} minute{(T.Minutes == 1 ? "" : "s")} each. Who with?" : "Who do you want to play?", x, 9, ChessW, Tint.Orange, true, Big2);
        for (int i = 0; i < rows; i++)
        {
            var p = Players.All[i]; int y = head + i * line; bool goes = T.Waits && T.Other == p && T.Timed == T.Minutes, on = D.Place(x + 10, y, ChessW - 20, line - 3, new Option(goes ? "Go on" : "Play", p.Name, () => { if (goes) { T.StopPuzzles(); ChessOpens(null); T.GoesOn(); } else Sits(p); })); if (p == T.Other || T.Other == null && i == 1) D.Prefer2(x + 10, y, ChessW - 20, line - 3);
            D.Raised(x + 10, y, ChessW - 20, line - 3, on); Portrait(p.Who, x + 18 + r, y + (line - 3) / 2, r); int tx = x + 30 + 2 * r, ty = y + (line - 3 - 14 * Big2 - 2 * 13) / 2; if (Big2 == 1) ty = y + (line - 3 - 40) / 2;
            D.Text(D.Bold, p.Name, tx, ty, on ? Tint.White : Tint.Orange, true, Big2); var t = T.Against(p); D.Right(D.Plain, goes ? "Go on" : s_strength[i], x + ChessW - 20, ty, goes ? Tint.Green : Tint.Yellow, true, Big2);
            var about = D.Plain.Break(_about.TryGetValue(p.Id, out var known) ? known : _about[p.Id] = T.Says(p, "about"), ChessW - 44 - 2 * r); for (int k = 0; k < Math.Min(2, about.Count); k++) D.Text(D.Plain, about[k], tx, ty + 14 * Big2 + k * 13, 0xE0D4B4);
            if (t.All > 0) D.Right(D.Small, $"won {t.Won}, drawn {t.Drawn}, lost {t.Lost}", x + ChessW - 20, y + line - 18, 0xC8C0B0);
        }
        bool shut = D.Place(W - 31, 9, 21, 21, new Option("Close", "", Shut)); C.Mid(Art[shut ? "close_lit" : "close"], W - 31, 9, 21, 21);
    }
    readonly Dictionary<string, string> _about = []; static readonly string[] s_strength = ["First game", "Beginner", "Easy", "Casual", "Careful", "Good", "Strong", "Strongest"];

    [Section("Game", 50, "Chess")]
    void ChessOptions(int x)
    {
        Pick(x, "Your men", "", ["White", "Black", "In turn"], _wants.ChessColour, 104, i => _wants.ChessColour = i, i => i switch { 0 => "You always begin.", 1 => "The other one always begins.", _ => "White in one game, black in the next." }); if (_why == "") _why = "From the next game on. White begins.";
        Tick(x, "Legs earn hints", "Every kilometre you ride shows you one good move when you want it. Off, it is plain chess.", _wants.ChessLegs, () => _wants.ChessLegs = !_wants.ChessLegs);
        Tick(x, "Show where a man can go", "Marks the squares when you have taken one up.", _wants.ChessMarks, () => _wants.ChessMarks = !_wants.ChessMarks);
        Tick(x, "Choose by waiting", "What you leave marked for three seconds is taken. For a clicker with only two buttons, or for leaning.", _wants.ChessWaits, () => _wants.ChessWaits = !_wants.ChessWaits);
        ChessClockOptions(x);
        Go(x, "Play now", "Games and puzzles, beside your ride. X opens and shuts it at any time.", "", Tint.White, "Open", () => { Shut(); Chess(); }, First is not { Open: true });
    }
}
