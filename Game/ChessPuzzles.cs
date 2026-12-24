using System.Globalization;
using Rider.Rules.Chess;

namespace Rider.Game;

public enum ChessMode { Game, Puzzles }
/// <summary>Asks: the rider's move is wanted. Wrong: theirs stands there for a moment and goes back. Answers: right, and the other side is about to answer. Solved and Shown: over, by them or by Aris.</summary>
public enum PuzzleState { Asks, Wrong, Answers, Solved, Shown }

/// <summary>
/// Puzzles on the same board: a position, the rider to move, one good way. A wrong move is taken back and tried again as often as anybody likes, help comes in two steps, and the
/// next one begins by itself or with OK. A game that was going on waits behind it, untouched.
/// </summary>
public sealed partial class ChessTable
{
    const double WrongStands = 1.3, Answering = 0.9, Showing = 1.1; public const double NextAfter = 2.5; public const int FirstRating = 800;
    static readonly Lazy<Dictionary<string, Dictionary<string, string[]>>> s_aris = new(() => Words(Path.Combine(AppContext.BaseDirectory, "Content", "lines", "chess_puzzles.txt")));

    public ChessMode Mode { get; private set; }
    /// <summary>The puzzle on the board, or null.</summary>
    public Puzzle? Puzzle { get; private set; }
    public PuzzleState PuzzleState { get; private set; } /// <summary>When it became so.</summary>
    public double PuzzleAt { get; private set; }
    /// <summary>The kind that was asked for, null for all of them.</summary>
    public string? Kind { get; private set; }
    /// <summary>Wrong moves in this one.</summary>
    public int Tries { get; private set; }
    /// <summary>What this puzzle did to the rating, null before it did anything.</summary>
    public int? Gained { get; private set; }
    /// <summary>The square of the man that has to move, once the rider asked for help.</summary>
    public int? Nudge { get; private set; }
    /// <summary>Nothing more happens in this puzzle: the next one may come.</summary>
    public bool PuzzleOver => Mode == ChessMode.Puzzles && Puzzle != null && (PuzzleState == PuzzleState.Solved || PuzzleState == PuzzleState.Shown && _puzzled!.Moves.Count >= Puzzle.Moves.Length);
    /// <summary>A real game that was begun and isn't over, also while puzzles lie on top of it.</summary>
    public bool Waits => Other != null && _game.Outcome == Outcome.Open && _game.Moves.Count > 0; /// <summary>How many moves were made in it.</summary>
    public int WaitsAt => (_game.Moves.Count + 1) / 2;
    public int Rating => _play.Hero.Counts.GetValueOrDefault("chess rating", FirstRating);
    /// <summary>How many of a kind were solved; of all of them with null.</summary>
    public int Solved(string? kind) => _play.Hero.Counts.GetValueOrDefault(kind == null ? "chess solved" : "chess solved " + kind);

    Match _game = new(); Match? _puzzled; bool _white = true, _riderWhite, _helped; string? _kept; readonly HashSet<string> _seen = [];

    /// <summary>Puzzles of one kind, or of all. One that was left lies there as it was, and the board opens for it.</summary>
    public void StartPuzzles(string? kind = null)
    {
        bool same = Kind == kind; Kind = kind; if (Mode == ChessMode.Puzzles && Puzzle != null && same) { Show(); return; }
        Forget(); Mode = ChessMode.Puzzles; if (!same) _kept = null;
        if (_kept is { } id && Array.Find(Puzzles.All, p => p.Id == id) is { } left) Lay(left, true); else NextPuzzle();
        if (Mode == ChessMode.Puzzles) Tell(kind == null ? "hello" : "kind_" + kind);
        Show();
    }
    public void NextPuzzle()
    {
        if (Mode != ChessMode.Puzzles) return; if (Puzzle != null) _seen.Add(Puzzle.Id);
        var next = Puzzles.Pick(Rating, Kind, _seen.Contains, Next());
        // whoever has seen all of them begins again
        if (next == null) { _seen.RemoveWhere(id => Array.Find(Puzzles.All, p => p.Id == id) is not { } p || Kind == null || p.Kind == Kind); next = Puzzles.Pick(Rating, Kind, _seen.Contains, Next()); }
        if (next == null) { StopPuzzles(); return; }
        Lay(next, false); if (Next() % 3 == 0) Tell("ask"); else Said = "";
    }
    /// <summary>Another one instead. It costs nothing.</summary>
    public void SkipPuzzle() { if (Mode != ChessMode.Puzzles) return; bool over = PuzzleOver; NextPuzzle(); if (!over) Tell("skip"); }
    void Lay(Puzzle p, bool kept)
    {
        if (!kept) (Tries, Gained, _helped) = (0, null, false); (Puzzle, _kept) = (p, p.Id); _puzzled = new(Position.Fen(p.Fen)); _riderWhite = _puzzled.Now.WhiteMoves; Stands(PuzzleState.Asks); Last = null; Write();
    }
    void Stands(PuzzleState now) { (PuzzleState, PuzzleAt, Shown, Hinted, Nudge) = (now, Time, null, null, null); Turn++; }

    /// <summary>Back to the game, if there is one.</summary>
    public void StopPuzzles()
    {
        if (Mode != ChessMode.Puzzles) return; if (PuzzleOver) { _seen.Add(Puzzle!.Id); _kept = null; } Mode = ChessMode.Game; (Puzzle, _puzzled, Said) = (null, null, ""); Shown = null; Hinted = null; Nudge = null; Last = _game.Moves.Count > 0 ? (_game.Moves[^1].Move, -100) : null; Turn++; Write();
    }

    /// <summary>First which man it is, then where it goes. The rider still moves it.</summary>
    public bool Help()
    {
        if (Mode != ChessMode.Puzzles || PuzzleState != PuzzleState.Asks || Hinted != null) return false; var move = Puzzle!.Moves[_puzzled!.Moves.Count]; _helped = true; if (Nudge == null) { Nudge = move.From; Tell("help"); } else { Hinted = move; Tell("help_more"); } Write(); return true;
    }
    /// <summary>Aris plays the rest of it, slowly.</summary>
    public void ShowAnswer()
    {
        if (Mode != ChessMode.Puzzles || PuzzleState is PuzzleState.Solved or PuzzleState.Shown) return;
        if (PuzzleState == PuzzleState.Wrong) TakeBack(); Rated(false); Stands(PuzzleState.Shown); Tell("shown"); Write();
    }

    bool PuzzleMove(Move m)
    {
        var board = _puzzled!; if (!board.Legal().Contains(m)) return false; bool right = Puzzle!.Solves(board, m); board.Play(m); Last = (m, Time);
        if (!right) { Tries++; Rated(false); Stands(PuzzleState.Wrong); Tell("wrong"); Write(); return true; }
        // another mate than the one that was written down ends it as well
        if (board.Outcome == Outcome.Open && board.Moves.Count < Puzzle.Moves.Length) { Stands(PuzzleState.Answers); Tell("right", 0.6f); return true; }
        bool clean = Tries == 0 && !_helped; if (clean) Rated(true); _seen.Add(Puzzle.Id); Stands(PuzzleState.Solved); Tell(clean ? "solved" : "solved_late"); Write(); _play.Game.ChessSolved(Puzzle.Kind, Puzzle.Rating, clean); return true;
    }
    /// <summary>A puzzle counts once, with the first thing that decides it. Help alone changes nothing.</summary>
    void Rated(bool solved)
    {
        if (Gained != null) return; var counts = _play.Hero.Counts; int was = Rating, tried = counts.GetValueOrDefault("chess tried"); if (_helped && !solved) { Gained = 0; return; }
        int now = Puzzles.Rate(was, Puzzle!.Rating, solved, tried); (counts["chess rating"], counts["chess tried"], Gained) = (now, tried + 1, now - was); if (!solved) counts.Remove("chess run");
    }
    void TakeBack() { _puzzled!.Back(); Last = _puzzled.Moves.Count > 0 ? (_puzzled.Moves[^1].Move, -100) : null; }

    void PuzzleStep()
    {
        if (!Open || Puzzle == null) return; double since = Time - PuzzleAt;
        switch (PuzzleState)
        {
            case PuzzleState.Wrong when since > WrongStands: TakeBack(); Stands(PuzzleState.Asks); break;
            case PuzzleState.Answers when since > Answering: Plays(); Stands(PuzzleState.Asks); break;
            case PuzzleState.Shown when !PuzzleOver: if (since > Showing) { Plays(); PuzzleAt = Time; Turn++; } break;
            case PuzzleState.Solved or PuzzleState.Shown when HandsFree && since > NextAfter: NextPuzzle(); break;
        }
        void Plays() { var m = Puzzle!.Moves[_puzzled!.Moves.Count]; _puzzled.Play(m); Last = (m, Time); }
    }

    /// <summary>What Aris says. It stays there until she says something else: nobody reads quickly on a bike.</summary>
    void Tell(string when, float chance = 1)
    {
        if (chance < 1 && Next() % 1000 / 1000f > chance || !s_aris.Value.TryGetValue("aris", out var all) || !all.TryGetValue(when, out var lines)) return;
        string says = ""; for (int i = 0; i < 4 && (says == "" || says == Said); i++) says = lines[(int)(Next() % (ulong)lines.Length)]; (Said, SaidAt) = (says, Time);
    }

    // ---- kept: "puzzle ID KIND|any TRIES HELPED GAINED|-" and "seen ID ID ..."

    IEnumerable<string> PuzzleLines()
    {
        if (_kept != null && !PuzzleOver) yield return string.Create(CultureInfo.InvariantCulture, $"puzzle {_kept} {Kind ?? "any"} {Tries} {(_helped ? 1 : 0)} {Gained?.ToString(CultureInfo.InvariantCulture) ?? "-"}");
        if (_seen.Count > 0) yield return "seen " + string.Join(' ', _seen);
    }
    /// <summary>One such line. The puzzle itself is only looked for when somebody wants it, so that a start never waits for the file of all puzzles.</summary>
    void ReadPuzzle(string line)
    {
        string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p[0] == "seen") _seen.UnionWith(p[1..]);
        else if (p.Length >= 6 && int.TryParse(p[3], out int tries)) (_kept, Kind, Tries, _helped, Gained) = (p[1], ChessDeeds.Kinds.Contains(p[2]) ? p[2] : null, tries, p[4] == "1", int.TryParse(p[5], CultureInfo.InvariantCulture, out int gained) ? gained : null);
    }
}

/// <summary>A puzzle that is solved can be heard.</summary>
sealed class ChessPuzzleSound : Extra
{
    double _at = -1;
    public override void Frame(float dt) { var c = S.Play.Chess; if (c.Puzzle == null || c.PuzzleAt == _at) return; _at = c.PuzzleAt; if (c is { Open: true, PuzzleState: PuzzleState.Solved }) S.Noise.Solved(); }
}
