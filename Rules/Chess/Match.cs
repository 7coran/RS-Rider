using System.Numerics;
namespace Rider.Rules.Chess;

public enum Outcome { Open, White, Black, Draw }

/// <summary>One game with its history. Draws by the third repetition and after fifty moves happen by themselves.</summary>
public sealed class Match
{
    readonly Position _start;
    readonly List<(Move Move, string San)> _moves = [];
    readonly List<Position.Undo> _undo = [];
    readonly List<ulong> _keys = [];
    List<Move>? _legal;
    bool? _resigned;     // the colour that gave up
    bool? _late;         // the colour whose time ran out

    public Match() : this(Position.Start()) { }
    /// <summary>A game that begins somewhere else.</summary>
    public Match(Position start) { _start = start.Copy(); Now = start.Copy(); _keys.Add(Now.Key); Judge(); }

    /// <summary>The board as it stands. To look at: only Play and Back may change it; take a Copy to try things.</summary>
    public Position Now { get; }
    public IReadOnlyList<(Move Move, string San)> Moves => _moves;
    /// <summary>The key of the position after each half move, the first one before any.</summary>
    internal IReadOnlyList<ulong> Keys => _keys;
    public Outcome Outcome { get; private set; }
    /// <summary>How it ended: checkmate, stalemate, repetition, fifty moves, too few pieces, resigned, time; empty while it goes on.</summary>
    public string Why { get; private set; } = "";

    /// <summary>What can be played now; nothing once the game is over. The same list until the next move, so it costs nothing to ask every frame.</summary>
    public List<Move> Legal() => _legal ??= Outcome == Outcome.Open ? Now.Legal() : [];

    /// <summary>Plays a move; false, and nothing happens, when it isn't allowed or the game is over.</summary>
    public bool Play(Move m)
    {
        if (!Legal().Contains(m)) return false;
        string san = San(m); Now.Make(m, out var undo); _undo.Add(undo); _moves.Add((m, san)); _keys.Add(Now.Key); Judge(); return true;
    }

    /// <summary>Takes one half move back, or a resignation when that came last.</summary>
    public bool Back()
    {
        if (_resigned != null || _late != null) { (_resigned, _late) = (null, null); Judge(); return true; }
        if (_moves.Count == 0) return false;
        Now.Unmake(_moves[^1].Move, _undo[^1]); _moves.RemoveAt(_moves.Count - 1); _undo.RemoveAt(_undo.Count - 1); _keys.RemoveAt(_keys.Count - 1); Judge(); return true;
    }

    public void Resign(bool white) { if (Outcome != Outcome.Open) return; _resigned = white; Judge(); }

    /// <summary>This colour's time has run out. The other one wins, or nobody when they had too little left to win with.</summary>
    public void Late(bool white) { if (Outcome != Outcome.Open) return; _late = white; Judge(); }

    /// <summary>The same game once more, for somebody who thinks about it while this one goes on.</summary>
    public Match Copy() { var m = new Match(_start); foreach (var (move, san) in _moves) { m.Now.Make(move, out var undo); m._undo.Add(undo); m._moves.Add((move, san)); m._keys.Add(m.Now.Key); } (m._resigned, m._late) = (_resigned, _late); m.Judge(); return m; }

    void Judge()
    {
        _legal = null; (Outcome, Why) = (Outcome.Open, "");
        if (_resigned is { } white) { (Outcome, Why) = (white ? Outcome.Black : Outcome.White, "resigned"); return; }
        if (_late is { } slow) { (Outcome, Why) = ChessClock.CanMate(Now, !slow) ? (slow ? Outcome.Black : Outcome.White, "time") : (Outcome.Draw, "time ran out, but no mate"); return; }
        Span<Move> any = stackalloc Move[Position.Most];
        // mate counts before anything else, on the hundredth half move too
        if (Now.Moves(any) == 0) (Outcome, Why) = Now.Check ? (Now.WhiteMoves ? Outcome.Black : Outcome.White, "checkmate") : (Outcome.Draw, "stalemate");
        else if (TooFew(Now)) (Outcome, Why) = (Outcome.Draw, "too few pieces");
        else if (Times(Now.Key) >= 3) (Outcome, Why) = (Outcome.Draw, "repetition");
        else if (Now.Quiet >= 100) (Outcome, Why) = (Outcome.Draw, "fifty moves");
    }
    int Times(ulong key) { int n = 0; for (int i = _keys.Count - 1, end = Math.Max(0, i - Now.Quiet); i >= end; i -= 2) if (_keys[i] == key) n++; return n; }

    /// <summary>Whether nobody can be mated any more, however badly both play: kings alone, with one knight or bishop, or with bishops of one colour of square.</summary>
    internal static bool TooFew(Position p)
    {
        if ((p.Men[1] | p.Men[8] | p.Men[4] | p.Men[11] | p.Men[5] | p.Men[12]) != 0) return false;
        ulong knights = p.Men[2] | p.Men[9], bishops = p.Men[3] | p.Men[10]; const ulong dark = 0xAA55AA55AA55AA55;
        return BitOperations.PopCount(knights | bishops) <= 1 || knights == 0 && ((bishops & dark) == 0 || (bishops & ~dark) == 0);
    }

    /// <summary>The men of this colour that stand beside the board, the dearest first: what the set held at the beginning and the board doesn't now. A pawn that became a queen lies there, unless the queen came from there.</summary>
    public IReadOnlyList<Man> Taken(bool white)
    {
        var list = new List<Man>(16); int c = white ? 0 : 7;
        for (var m = Man.Queen; m >= Man.Pawn; m--) for (int n = BitOperations.PopCount(_start.Men[c + (int)m]) - BitOperations.PopCount(Now.Men[c + (int)m]); n > 0; n--) list.Add(m);
        return list;
    }

    /// <summary>A move that can be played now as players write it: Nf3, exd5, O-O, e8=Q+, Qh7#.</summary>
    public string San(Move m)
    {
        const string letters = "  NBRQK"; var (man, _) = Now[m.From]; string s;
        if (man == Man.King && Math.Abs(m.To - m.From) == 2) s = m.To > m.From ? "O-O" : "O-O-O";
        else if (man == Man.Pawn) s = (Now.Takes(m) ? $"{(char)('a' + (m.From & 7))}x" : "") + Move.Name(m.To) + (m.Promotes == Man.None ? "" : "=" + letters[(int)m.Promotes]);
        else
        {
            // which of two is told by the file, else by the row, else by both
            bool others = false, file = false, row = false;
            foreach (var o in Legal()) if (o.To == m.To && o.From != m.From && Now[o.From].Man == man) { others = true; file |= (o.From & 7) == (m.From & 7); row |= o.From / 8 == m.From / 8; }
            string from = Move.Name(m.From); s = letters[(int)man] + (!others ? "" : !file ? from[..1] : !row ? from[1..] : from) + (Now.Takes(m) ? "x" : "") + Move.Name(m.To);
        }
        var next = Now.Copy(); next.Play(m); if (!next.Check) return s;
        Span<Move> any = stackalloc Move[Position.Most]; return s + (next.Moves(any) == 0 ? '#' : '+');
    }

    /// <summary>One line for a save: the moves as e2e4 e7e8q, before them the position when it isn't the usual one, behind them who gave up or ran out of time. A game that hasn't begun is an empty line.</summary>
    public string Text()
    {
        var words = new List<string>(); string start = _start.Fen();
        if (start != Position.First) words.Add("from:" + start.Replace(' ', '_'));
        foreach (var (m, _) in _moves) words.Add(m.ToString());
        if (_resigned is { } white) words.Add(white ? "white-resigns" : "black-resigns");
        if (_late is { } slow) words.Add(slow ? "white-late" : "black-late");
        return string.Join(' ', words);
    }

    /// <summary>Reads such a line; null when it is damaged.</summary>
    public static Match? Read(string text)
    {
        if (text == null) return null;
        try
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries); int i = 0; Match m;
            if (words.Length > 0 && words[0].StartsWith("from:", StringComparison.Ordinal)) { m = new(Position.Fen(words[0][5..].Replace('_', ' '))); i++; } else m = new();
            for (; i < words.Length; i++)
            {
                if (words[i] is "white-resigns" or "black-resigns" && i == words.Length - 1 && m.Outcome == Outcome.Open) { m.Resign(words[i][0] == 'w'); continue; }
                if (words[i] is "white-late" or "black-late" && i == words.Length - 1 && m.Outcome == Outcome.Open) { m.Late(words[i][0] == 'w'); continue; }
                if (Move.Read(words[i]) is not { } move || !m.Play(move)) return null;
            }
            return m;
        }
        catch (FormatException) { return null; }
    }
}
