using System.Globalization;
using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game;

/// <summary>How the games against one person went.</summary>
public readonly record struct Tally(int Won, int Drawn, int Lost) { public int All => Won + Drawn + Lost; }

public sealed partial class Play
{
    ChessTable? _chess;
    /// <summary>The chessboard that every rider carries along. Nobody has to use it.</summary>
    public ChessTable Chess => _chess ??= new(this, SaveTo == null ? null : SaveTo + ".chess");

    /// <summary>Somebody who has nothing else to say and plays chess asks for a game. Whoever doesn't answer rides on.</summary>
    bool OffersChess(string who)
    {
        if (Chess.Sit == null || Array.Find(Players.All, p => p.Who == who) is not { } player) return false;
        Say([new(who, player.Line)], [new("Not now", "", []), new("A game of chess", "", [])]);
        _picks = i => { if (i == 1) Chess.Sit?.Invoke(player); }; return true;
    }
}

/// <summary>
/// A game of chess against somebody of Varrock, played while the pedals turn: whose move it is, what the other one answers and says, hints, and the score against each of them.
/// It knows nothing of how it is painted or which hand moves the men. It lies beside the save as SAVE.chess, written after every move.
/// </summary>
public sealed partial class ChessTable
{
    readonly Play _play; readonly string? _file; readonly Dictionary<string, Tally> _tallies = []; ulong _luck = (ulong)Environment.TickCount64 | 1;
    static readonly Lazy<Dictionary<string, Dictionary<string, string[]>>> s_lines = new(() => Words(Path.Combine(AppContext.BaseDirectory, "Content", "lines", "chess.txt")));

    /// <summary>What stands on the board: the game, or the puzzle that lies on top of it.</summary>
    public Match Match { get => _puzzled ?? _game; private set => _game = value; }
    /// <summary>Who sits on the other side, or null before the first game.</summary>
    public Player? Other { get; private set; }
    /// <summary>The rider has the white men.</summary>
    public bool White { get => _puzzled != null ? _riderWhite : _white; private set => _white = value; }
    /// <summary>Which colour the next game begins with: white, black, or the other one each time.</summary>
    public int Colour = 2;
    /// <summary>Every kilometre ridden earns a hint. Off, it is plain chess without any help.</summary>
    public bool LegsHelp;
    public int Hints { get; private set; } public const int MostHints = 5; const double HintEvery = 1000; double _rode, _metres = -1;
    /// <summary>Metres to the next hint.</summary>
    public int ToHint => (int)Math.Ceiling(HintEvery - _rode);

    /// <summary>The board stands before the rider. Told by whoever paints it; nothing is heard or moved while it is put aside for a fight.</summary>
    public bool Open;
    /// <summary>Shows the board, shuts it, and sits down with somebody: set by whoever paints it.</summary>
    public Action? Shows, Shuts; public Action<Player>? Sit;
    public void Show() => Shows?.Invoke(); public void Shut() => Shuts?.Invoke();

    /// <summary>A game goes on at the board. Not while there are puzzles on it.</summary>
    public bool Going => Mode == ChessMode.Game && Other != null && Match.Outcome == Outcome.Open;
    /// <summary>How it ended, as the end of a sentence.</summary>
    public string Why => Match.Why == "resigned" ? Won ? ", who gave up" : ". You gave up" : Match.Outcome == Outcome.Draw ? $": {Match.Why}" : Match.Why == "time" ? " on time" : $" by {Match.Why}";
    // what they say about the bike is for whoever has one under them
    bool Riding => _play.Speed > 1 && !_play.Now.OnFoot;
    public bool MyTurn => Open && (Going || Mode == ChessMode.Puzzles && Puzzle != null && PuzzleState == PuzzleState.Asks) && Match.Now.WhiteMoves == White;
    /// <summary>Goes up whenever the men stand differently.</summary>
    public int Turn { get; private set; }
    /// <summary>What was moved last and when, for the picture.</summary>
    public (Move Move, double At)? Last { get; private set; }
    /// <summary>A move that is only shown: heard but not yet sure, or a hint.</summary>
    public (int From, int To)? Shown { get; private set; } public Move? Hinted { get; private set; }
    /// <summary>What the other one said last, and until when it is worth showing.</summary>
    public string Said { get; private set; } = ""; public double SaidAt { get; private set; } = -100;
    public bool Thinks => _think != null || _answer != null; public bool Searching => _hint != null;
    public Tally Against(Player p) => _tallies.GetValueOrDefault(p.Id);
    double Time => _play.Time; internal double Now => Time;
    /// <summary>The rider has the board, from opening it until it is shut: also while a fight or a question puts it aside.</summary>
    public bool Wanted;
    /// <summary>The page that lies on the board where the rider sees it, as its method is called, or null; and what turns to another: "" for the board, "first", "people", "fast", "kinds", "says" or "trophies".</summary>
    public string? Page; public Action<string>? Turns;

    CancellationTokenSource? _stop; Task<Thought>? _think, _hint; Move? _answer; double _answerAt, _askedAt, _spokeAt = -100; int _before = Unknown, _lost; bool _wondered; const int Unknown = int.MinValue;

    public ChessTable(Play play, string? file) { (_play, _file) = (play, file); Read(); }

    // ---- for whoever moves the men without a mouse: by voice

    (int Turn, (string, string, char, char, char)[] All) _ways = (-1, []);
    /// <summary>Every move the rider may make now, squares as "e2", men as K Q R B N P, '\0' for nothing. Castling is the king's move.</summary>
    public IReadOnlyList<(string From, string To, char Piece, char Taken, char Promotes)> Ways
    {
        get
        {
            if (!MyTurn) return [];
            if (_ways.Turn != Turn) _ways = (Turn, [.. Match.Legal().Select(m => (Rules.Chess.Move.Name(m.From), Rules.Chess.Move.Name(m.To), Letter(Match.Now[m.From].Man), Match.Now.Takes(m) ? Match.Now[m.To].Man is var t && t == Man.None ? 'P' : Letter(t) : '\0', Letter(m.Promotes)))]);
            return _ways.All;
        }
    }
    static char Letter(Man m) => m == Man.None ? '\0' : " PNBRQK"[(int)m];
    public bool Move(string from, string to, char promotes = '\0')
    {
        int a = Rules.Chess.Move.Square(from), b = Rules.Chess.Move.Square(to); if (a < 0 || b < 0) return false;
        var man = promotes == '\0' ? Man.None : (Man)Math.Max(0, " PNBRQK".IndexOf(char.ToUpperInvariant(promotes))); var move = new Move((byte)a, (byte)b, man);
        // a pawn that arrives becomes a queen when nobody says what else
        if (man == Man.None && Match.Legal().Exists(m => m.From == a && m.To == b && m.Promotes == Man.Queen)) move = move with { Promotes = Man.Queen };
        return Move(move);
    }
    /// <summary>Marks a move without making it. Nulls take the mark away. With no hand to say yes it is made at once, when it can be.</summary>
    public void Mark(string? from, string? to) => Shown = from != null && to != null && Rules.Chess.Move.Square(from) is >= 0 and var a && Rules.Chess.Move.Square(to) is >= 0 and var b ? (a, b) : null;
    /// <summary>The same, and with hands-free the move is made at once.</summary>
    public void Propose(string? from, string? to) { Mark(from, to); if (HandsFree && Shown != null) Move(from!, to!); }

    // ---- the game

    public bool Move(Move m)
    {
        if (!MyTurn) return false; if (Mode == ChessMode.Puzzles) return PuzzleMove(m); bool takes = Match.Now.Takes(m); var taken = Match.Now[m.To].Man; if (!Match.Play(m)) return false;
        Presses(); Moved(m); if (Over()) return true;
        if (Match.Now.Check) Speak("checked", 0.6f); else if (takes) Speak(taken == Man.Queen ? "loses_queen" : "loses", taken is Man.Queen or Man.Rook ? 1 : 0.4f);
        Ask(); return true;
    }
    void Moved(Move m) { Last = (m, Time); Turn++; Shown = null; Hinted = null; _hint = null; Write(); }

    /// <summary>The other one begins to think, on a copy and beside the ride. They never answer at once: nobody likes to play a machine.</summary>
    void Ask()
    {
        Forget(); _stop = new(); var (match, stop, seed) = (Match.Copy(), _stop.Token, Next()); _askedAt = Time; _wondered = false;
        double quick = Match.Moves.Count < 8 ? 0.9 : 1.3; _answerAt = Time + quick + Next() % 1000 / 1000.0 * (Match.Moves.Count < 8 ? 0.8 : 2.2) + (Next() % 9 == 0 ? 2.5 : 0);
        var manner = Hurries(ref _answerAt); _think = Task.Run(() => Mind.Think(match, manner, seed, stop));
    }
    void Forget() { _stop?.Cancel(); (_stop, _think, _answer, _hint) = (null, null, null, null); }
    ulong Next() { _luck ^= _luck << 13; _luck ^= _luck >> 7; _luck ^= _luck << 17; return _luck; }

    /// <summary>Once a picture. A closed board stands still, and only the kilometres go on counting.</summary>
    public void Step()
    {
        double m = _play.Hero.Metres; if (_metres >= 0 && m > _metres && LegsHelp && Going) { _rode += m - _metres; while (_rode >= HintEvery) { _rode -= HintEvery; if (Hints < MostHints) Hints++; } if (Hints == MostHints) _rode = 0; } _metres = m;
        if (Mode == ChessMode.Puzzles) { PuzzleStep(); return; }
        if (!Open || Other == null) return; if (ClockStep()) return;
        if (_hint is { IsCompleted: true } h) { _hint = null; if (h.IsCompletedSuccessfully && MyTurn) { Hinted = h.Result.Move; Hints--; Write(); } }
        if (!Going || Match.Now.WhiteMoves == White) { if (Going && !_wondered && Time - Math.Max(Last?.At ?? 0, SaidAt) > 45) { _wondered = true; if (Riding) Speak("rode", 0.7f); } return; }
        if (_think == null && _answer == null) { Ask(); return; }
        if (_think is { IsCompleted: true } t)
        {
            _think = null; if (!t.IsCompletedSuccessfully) { if (t.Exception is { } e) { Sapien.Core.Log.Warn("Chess: " + e.InnerException?.Message); _answer = Match.Legal()[0]; } return; }
            _answer = t.Result.Move; Judge(t.Result.Score);
            if (Other.Id is "banker" or "lawrence" or "reldo" && t.Result.Score < -1100) { if (++_lost >= 4) { Match.Resign(!White); Ended("resigns"); return; } } else _lost = 0;
        }
        if (!_wondered && Time - _askedAt > 2.6) { _wondered = true; Speak("think", 0.6f); }
        if (_answer is { } move && Time >= _answerAt && Time - (Last?.At ?? 0) > (_clock == null ? 0.8 : 0.4))
        {
            _answer = null; bool takes = Match.Now.Takes(move); var taken = Match.Now[move.To].Man; Match.Play(move); _wondered = false; _movedAt = Time; Moved(move); if (Over()) return;
            if (move.Promotes == Man.Queen) Speak("promotes", 1); else if (takes && taken == Man.Queen) Speak("takes_queen", 1); else if (Match.Now.Check) Speak("check", 0.8f); else if (takes) Speak("takes", 0.45f); else if (Riding) Speak("rode", 0.05f);
        }
    }
    /// <summary>What the rider's move was worth, as the other one sees it. Somebody who hardly looks ahead has no opinion.</summary>
    void Judge(int score) { if (Other!.Level >= 4 && _before != Unknown && Math.Abs(_before) < 900) { if (score - _before > 220) Speak("mistake", 0.7f); else if (score - _before < -170) Speak("good", 0.7f); } _before = score; }

    bool Over()
    {
        if (Match.Outcome == Outcome.Open) return false;
        Ended(Match.Outcome == Outcome.Draw ? "draw" : Won ? "loses_game" : "wins"); return true;
    }
    public bool Won => Match.Outcome == (White ? Outcome.White : Outcome.Black);
    void Ended(string says)
    {
        Forget(); var t = Against(Other!); _tallies[Other!.Id] = Match.Outcome == Outcome.Draw ? t with { Drawn = t.Drawn + 1 } : Won ? t with { Won = t.Won + 1 } : t with { Lost = t.Lost + 1 }; Turn++; Shown = null; Hinted = null; Speak(says, 1); Rests(); Write();
        // told where the ride tells its news, too: the board may be shut a moment later
        _play.Put($"Chess: {(Match.Outcome == Outcome.Draw ? $"a draw with {Other.Name}" : Won ? $"you beat {Other.Name}" : $"{Other.Name} won")}{Why}.");
        if (Won) _play.Game.ChessBeat(Other.Id, Timed);
    }

    /// <summary>A new game, against the same person when nobody else is named.</summary>
    public void Begin(Player with)
    {
        StopPuzzles(); Forget(); bool again = Against(with).All > 0 || Other == with && Match.Moves.Count > 0; White = Colour switch { 0 => true, 1 => false, _ => Other == null || !White }; Other = with; Match = new(); Winds(); Last = null; Shown = null; Hinted = null; (_before, _lost, _wondered) = (Unknown, 0, false); Turn++; Speak(again ? "again" : "hello", 1); Write();
    }
    public bool New() { if (Other == null) return false; Begin(Other); return true; }
    /// <summary>Takes the rider's last move back, and the answer to it.</summary>
    public bool Undo()
    {
        if (!Going || Match.Moves.Count == 0 || Match.Now.WhiteMoves == White && Match.Moves.Count < 2) return false;
        Forget(); if (Match.Now.WhiteMoves == White) Match.Back(); Match.Back(); Last = Match.Moves.Count > 0 ? (Match.Moves[^1].Move, -100) : null; Shown = null; Hinted = null; (_before, _lost, _wondered) = (Unknown, 0, false); Turn++; Write(); return true;
    }
    public bool Resign() { if (!Going) return false; Match.Resign(White); Ended("resigned"); return true; }
    /// <summary>Spends a hint: the best move is shown, and still has to be made.</summary>
    public bool Hint()
    {
        if (Mode == ChessMode.Puzzles) return Help();
        if (!MyTurn || !LegsHelp || Hints == 0 || _hint != null || Hinted != null) return false;
        _stop ??= new(); var (match, stop) = (Match.Copy(), _stop.Token); _hint = Task.Run(() => Mind.Think(match, Players.Helper, 1, stop)); return true;
    }
    /// <summary>Somebody comes back to a game from another day.</summary>
    public void GoesOn() { if (Going && Match.Moves.Count > 0 && Time - SaidAt > 60) Speak("back", 1); }

    // ---- what is said

    /// <summary>One of the lines for a moment, or nothing.</summary>
    public string Says(Player p, string when) => s_lines.Value.TryGetValue(p.Id, out var all) && all.TryGetValue(when, out var lines) ? lines[(int)(Next() % (ulong)lines.Length)] : "";
    void Speak(string when, float chance)
    {
        // small talk leaves a pause; what matters doesn't wait
        if (chance < 1 && (Time - _spokeAt < 7 || Next() % 1000 / 1000f > chance)) return;
        string says = ""; for (int i = 0; i < 4 && (says == "" || says == Said); i++) says = Says(Other!, when); if (says != "") (Said, SaidAt, _spokeAt) = (says, Time, Time);
    }
    static Dictionary<string, Dictionary<string, string[]>> Words(string file)
    {
        var all = new Dictionary<string, Dictionary<string, List<string>>>(); Dictionary<string, List<string>>? who = null; if (!File.Exists(file)) return [];
        foreach (string raw in File.ReadLines(file))
        {
            string line = raw.Trim(); if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '[') { who = all[line.Trim('[', ']')] = []; continue; }
            int at = line.IndexOf(": ", StringComparison.Ordinal); if (at < 0 || who == null) continue; string when = line[..at]; if (!who.TryGetValue(when, out var list)) who[when] = list = []; list.Add(line[(at + 2)..]);
        }
        return all.ToDictionary(p => p.Key, p => p.Value.ToDictionary(w => w.Key, w => w.Value.ToArray()));
    }

    // ---- kept for another day

    void Write()
    {
        if (_file == null) return;
        try { Save.Put(_file, string.Join('\n', [$"game {Other?.Id} {(_white ? "white" : "black")} {_game.Text()}", string.Create(CultureInfo.InvariantCulture, $"hints {Hints} {_rode:0}"), .. _tallies.Select(t => $"score {t.Key} {t.Value.Won} {t.Value.Drawn} {t.Value.Lost}"), .. PuzzleLines(), .. ClockLines()]) + "\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn("The chess game couldn't be saved: " + e.Message); }
    }
    /// <summary>What was written when the ride ends, hints on the way included.</summary>
    public void Keep() { if (Other != null || _seen.Count > 0 || _kept != null) Write(); }
    void Read()
    {
        if (_file == null || !File.Exists(_file)) return;
        try
        {
            foreach (string line in File.ReadLines(_file))
            {
                if (line.StartsWith("puzzle ") || line.StartsWith("seen ")) { ReadPuzzle(line); continue; }
                string[] p = line.Split(' ', 4);
                if (p[0] == "game" && p.Length >= 3 && Players.Of(p[1]) is { } who && Match.Read(p.ElementAtOrDefault(3) ?? "") is { } match) { (Other, White, Match) = (who, p[2] == "white", match); if (match.Moves.Count > 0) Last = (match.Moves[^1].Move, -100); }
                else if (p[0] == "clock") ReadClock(line);
                else if (p[0] == "hints" && p.Length >= 3 && int.TryParse(p[1], out int n) && double.TryParse(p[2], CultureInfo.InvariantCulture, out double rode)) (Hints, _rode) = (Math.Clamp(n, 0, MostHints), Math.Clamp(rode, 0, HintEvery));
                else if (p[0] == "score" && p.Length == 4 && p[3].Split(' ') is { Length: 2 } more && int.TryParse(p[2], out int won) && int.TryParse(more[0], out int drawn) && int.TryParse(more[1], out int lost)) _tallies[p[1]] = new(won, drawn, lost);
            }
        }
        // a damaged game is a lost game, never a lost ride
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { Sapien.Core.Log.Warn("The chess game couldn't be read: " + e.Message); }
    }
}
