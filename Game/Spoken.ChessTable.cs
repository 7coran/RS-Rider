using Rider.Rules.Chess;
using Rider.Voice;

namespace Rider.Game;

/// <summary>
/// A whole evening at the board without a hand: the first page, who to play and for how long, puzzles, help, one more game, and putting it all away. It offers only what makes sense at
/// that moment, so that nothing else can be understood, and leaves the moves to Spoken.Chess.cs.
/// </summary>
public sealed partial class Spoken
{
    static readonly (string Kind, string Name)[] s_kinds = [("mate1", "mate in one"), ("hanging", "free men"), ("fork", "forks"), ("pin", "pins"), ("skewer", "skewers"), ("discovered", "uncovered"), ("sacrifice", "sacrifices"), ("mate2", "mate in two"), ("promotion", "new queens"), ("endgame", "endgames"), ("mate3", "mate in three")];
    // written as they sound: Gunthor is heard as gunther
    static readonly (string Id, string Name)[] s_people = [("chicken", "the chicken"), ("charlie", "charlie"), ("romeo", "romeo"), ("gunthor", "gunther"), ("banker", "the banker"), ("lawrence", "father lawrence"), ("reldo", "reldo"), ("duck", "the duck")];
    static readonly (int Minutes, string Name)[] s_minutes = [(1, "one minute"), (2, "two minutes"), (3, "three minutes"), (5, "five minutes")];
    static readonly Phrase s_back = new("undo", "undo", "take back", "take back my move", "take that back"), s_resign = new("resign", "i resign", "i give up", "resign the game"), s_new = new("new game", "new game", "start again"), s_again = new("new game", "again", "one more", "another game", "new game", "play again"),
        s_hint = new("hint", "give me a hint", "hint", "help me"), s_answer = new("answer", "show me", "show me the answer", "show the answer", "i give up"), s_next = new("next puzzle", "next", "next puzzle", "another one", "one more"), s_skip = new("next puzzle", "skip", "skip it", "skip this one", "next puzzle", "another puzzle"),
        s_close = new("close", "close", "close it", "close the board", "go back"), s_goOn = new("board", "go on", "carry on", "back to the game", "back to the board"), s_puzzles = new("puzzles", "puzzles", "play puzzles", "all puzzles"), s_people1 = new("people", "another player", "who can i play", "play a game", "somebody else"), s_fast = new("fast", "fast game", "a fast game", "play a fast game"),
        s_first = new("first", "show the menu", "chess menu"), s_trophies = new("trophies", "trophies", "show my trophies"), s_kindsPage = new("kinds", "which puzzles", "what puzzles are there", "kinds of puzzles"), s_whose = new("whose", "whose move", "whose move is it", "whose turn", "whose turn is it"), s_repeat = new("repeat", "say it again", "say that again", "what was the move"), s_time = new("time", "how much time", "how much time is left", "the clock");
    static readonly Phrase[] s_minuteGames = [.. s_minutes.Select(m => new Phrase("fast " + m.Minutes, m.Name, "play " + m.Name, $"a {m.Name.Replace("minutes", "minute")} game", $"{m.Name.Replace("minutes", "minute")} game"))],
        s_people2 = [.. s_people.Select(p => new Phrase("with " + p.Id, "play " + p.Name, "a game with " + p.Name))], s_against = [.. s_people.Select(p => new Phrase("against " + p.Id, "against " + p.Name))], s_names = [.. s_people.Select(p => new Phrase("against " + p.Id, p.Name, "against " + p.Name))],
        s_both = [.. s_people.SelectMany(p => s_minutes.Select(m => new Phrase($"with {p.Id} {m.Minutes}", $"play {p.Name} {m.Name}", $"play {p.Name} for {m.Name}", $"{m.Name} against {p.Name}", $"{m.Name} with {p.Name}")))],
        s_puzzlesOf = [.. s_kinds.Select(k => new Phrase("puzzles " + k.Kind, "puzzles " + k.Name, k.Name + " puzzles"))], s_puzzlesHere = [.. s_kinds.Select(k => new Phrase("puzzles " + k.Kind, k.Name, "puzzles " + k.Name, k.Name + " puzzles"))];
    /// <summary>From the road straight to the puzzles; not in the list of commands, which is full.</summary>
    static readonly Phrase s_roadPuzzles = new("puzzles", "chess puzzles", "play chess puzzles", "chess puzzle");
    /// <summary>What the page of the board shows: what to say, and what for.</summary>
    public static readonly (string Say, string For)[] AtBoard =
    [
        ("Knight to f3", "a move"), ("Take the pawn", "a move too"), ("Castle", "so is this"), ("Take back", "your last move"), ("Give me a hint", "a little help"), ("I resign", "ends the game"), ("Again", "one more game"), ("Puzzles", "of every kind"), ("Puzzles, forks", "of one kind"),
        ("Next", "another puzzle"), ("Show me", "the answer"), ("Play Gunthor", "anybody's name"), ("Three minutes", "a fast game"), ("Whose move", "and the last one"), ("Close", "the board away"),
    ];

    /// <summary>All that decides what can be said round the board.</summary>
    readonly record struct Table(int Turn, bool Mine, bool Hints, ChessMode Mode, PuzzleState Puzzle, bool Over, string? Page, bool Going, bool Waits, bool Paused, int Timed, bool Moved);
    Table _table; List<Phrase>? _calls; int _asked = -1; string? _pageAsked; double _hush; Move? _helped; int? _nudged;

    /// <summary>What can be said at the board now, or null while it isn't there. The same list as long as nothing changes.</summary>
    List<Phrase>? ChessCalls()
    {
        var c = _play.Chess; bool page = !c.Open && c.Page != null; if (!c.Open && !page) { (_calls, _asked, _pageAsked) = (null, -1, null); return null; }
        bool over = c.Mode == ChessMode.Puzzles ? c.PuzzleOver : c.Other != null && !c.Going; ChessListens(c, page, over); if (c.HandsFree && c.Open) Helps(c);
        bool puzzles = c.Mode == ChessMode.Puzzles, asks = puzzles && c.MyTurn; var now = new Table(c.Turn, c.MyTurn, c.MyTurn && c.Hinted == null && (puzzles || c is { LegsHelp: true, Hints: > 0 }), c.Mode, c.PuzzleState, over, page ? c.Page : null, c.Going, c.Waits, _play.Paused, c.Timed, c.Match.Moves.Count > 0);
        if (now == _table && _calls != null) return _calls; _table = now; List<Phrase> all = [];
        if (page)
        {
            if (!now.Paused && (now.Waits || now.Going || puzzles)) all.Add(s_goOn); if (c.Page == "ChessKinds") all.AddRange(s_puzzlesHere); if (c.Page == "ChessPeople") all.AddRange(s_names);
            if (c.Page == "ChessMinutes") all.AddRange(s_minuteGames); all.Add(s_puzzles); all.Add(s_fast);
        }
        else if (puzzles)
        {
            if (over) all.Add(s_next); if (c.MyTurn) all.AddRange(ChessWords.Phrases(c.Ways, LastTo(c))); if (!over) { if (now.Hints) all.Add(s_hint); if (c.PuzzleState is PuzzleState.Asks or PuzzleState.Wrong) all.Add(s_answer); all.Add(s_skip); } if (now.Waits && !now.Paused) all.Add(s_goOn);
        }
        else
        {
            if (over) all.Add(s_again); if (c.MyTurn) all.AddRange(ChessWords.Phrases(c.Ways, LastTo(c))); if (now.Going) { if (now.Moved) all.Add(s_back); if (now.Hints) all.Add(s_hint); all.Add(s_resign); all.Add(s_new); } all.Add(s_puzzles);
        }
        if (!page) { all.Add(s_whose); if (now.Moved || puzzles) all.Add(s_repeat); if (now.Timed > 0 && now.Going) all.Add(s_time); all.Add(s_first); }
        // over a game that goes on nobody is offered eight others: fewer words, fewer mistakes
        if (page || puzzles || !now.Going) { all.AddRange(s_minuteGames); all.AddRange(s_people2); all.AddRange(s_against); all.AddRange(s_both); all.AddRange(s_puzzlesOf); all.AddRange([s_puzzles, s_people1, s_fast, s_kindsPage, s_trophies]); }
        all.Add(s_close); return _calls = Once(all);
    }
    static string? LastTo(ChessTable c) => c.Match.Moves.Count > 0 ? Move.Name(c.Match.Moves[^1].Move.To) : null;
    /// <summary>Every way to say something once: whoever comes first has it, and one thing is one phrase.</summary>
    static List<Phrase> Once(List<Phrase> all) { HashSet<string> had = []; List<Phrase> to = []; foreach (var q in all) if (q.Says.Any(had.Contains)) { string[] left = [.. q.Says.Where(had.Add)]; if (left.Length > 0) to.Add(new(q.Id, left) { Guess = q.Guess }); } else { had.UnionWith(q.Says); to.Add(q); } return to; }

    /// <summary>When a word counts without the name: for ten seconds after something that wants an answer, and with hands-free for as long as it is the rider's turn. Never for whoever chose to press for it.</summary>
    void ChessListens(ChessTable c, bool page, bool over)
    {
        if (!Ears.Listening || Ears.OnlyAsked || Ears.Deaf) return; bool wants = c.MyTurn || over;
        if (page) { if (_pageAsked != c.Page) { _pageAsked = c.Page; Ears.Attend(10); } return; } _pageAsked = null;
        if (c.HandsFree && wants) { Ears.Attend(3); return; } if (!wants || _asked == c.Turn) return; _asked = c.Turn; if (over || c.Match.Moves.Count > 0 || c.Mode == ChessMode.Puzzles) Ears.Attend(10);
    }
    /// <summary>While a voice of the game says a move, and until its echo is gone, nobody listens; then a question has its whole time.</summary>
    void ChessHushes() { if (_play.Chess is { Open: true, Talks: true }) _hush = _clock + 0.25; bool deaf = _clock < _hush; if (Ears.Deaf && !deaf && _coming is { } c) Ears.Attend(c.Left); Ears.Deaf = deaf; }
    /// <summary>A hint is a mark on the board. For whoever doesn't look it is said: first which man, then the move.</summary>
    void Helps(ChessTable c)
    {
        if (c.Hinted != _helped) { _helped = c.Hinted; if (c.Hinted is { } h && c.Ways.FirstOrDefault(w => w.From == Move.Name(h.From) && w.To == Move.Name(h.To)) is { From: not null } way) c.Announce(ChessWords.Aloud(way, c.Ways)); }
        if (c.Nudge != _nudged) { _nudged = c.Nudge; if (c is { Nudge: { } n, Hinted: null } && c.Ways.FirstOrDefault(w => w.From == Move.Name(n)) is { From: not null } way) c.Announce(ChessWords.Man(way.Piece)); }
    }

    /// <summary>What was called out at the board. False when it is none of its business.</summary>
    bool ChessDoes(string id, bool sure)
    {
        var c = _play.Chess; if (!c.Open && c.Page == null) return false; int turn = c.Turn; bool Same() => (c.Open || c.Page != null) && c.Turn == turn; string[] says = id.Split(' '); bool puzzles = c.Mode == ChessMode.Puzzles;
        switch (says[0])
        {
            case "close": c.Shut(); Says("Close"); return true;
            case "say": Says("At the board"); c.Turns?.Invoke("says"); return true;
            case "undo": if (!c.Undo()) return false; Says("Taken back"); return true;
            case "hint": if (!c.Hint()) return false; Says(puzzles ? c.Hinted != null ? "There it goes" : "This one" : "Let me see"); return true;
            case "answer": if (!puzzles || c.PuzzleOver) return false; c.ShowAnswer(); Says("Watch"); return true;
            case "resign": if (!c.Going) return false; Soon("Resign this game?", () => { c.Resign(); Says("You gave up"); }, true, Same); Asks1(c, "give_up"); return true;
            case "new": if (c.Other == null) return false; Instead("A new game", () => c.New()); return true;
            case "next": if (!puzzles) return false; Says(c.PuzzleOver ? "Next puzzle" : "Another one"); c.SkipPuzzle(); return true;
            case "puzzles": string? kind = says.Length > 1 ? says[1] : null; Says(kind == null ? "Puzzles" : Capital(s_kinds.First(k => k.Kind == kind).Name)); c.StartPuzzles(kind); c.Turns?.Invoke(""); return true;
            case "board": if (c.Page != "ChessSays" || !puzzles) c.StopPuzzles(); if (c.Other == null && c.Mode == ChessMode.Game) return false; Says("Go on"); c.Turns?.Invoke(""); c.GoesOn(); return true;
            case "people": c.Minutes = 0; Says("Who? Say a name", false, 5); c.Turns?.Invoke("people"); return true;
            case "fast": if (says.Length > 1) { Begins(c.Other ?? Next1(c), int.Parse(says[1])); return true; } Says("How many minutes?", false, 5); c.Turns?.Invoke("fast"); return true;
            case "with": Begins(Players.Of(says[1])!, says.Length > 2 ? int.Parse(says[2]) : 0); return true;
            case "against": Begins(Players.Of(says[1])!, c.Minutes); return true;
            case "first" or "kinds" or "trophies": Says(says[0] switch { "first" => "Chess", "kinds" => "Which kind?", _ => "Trophies" }); c.Turns?.Invoke(says[0]); return true;
            case "whose": Says(c.MyTurn ? $"Your move, you have {(c.White ? "white" : "black")}" : c.Going ? $"{c.Other!.Name} thinks" : "Nobody's: it is over"); if (c.MyTurn) c.Announce("your_move"); return true;
            case "repeat": Repeats(c); return true;
            case "time": if (c.Timed == 0) return false; Says($"{ChessClock.Says(c.Clock(true))} for you, {ChessClock.Says(c.Clock(false))} for them", false, 4); return true;
        }
        return ChessMoves(c, id, sure);

        // a game that has begun is given up only after a yes
        void Instead(string name, Action then) { void Now() { then(); Says(name); } if (!c.Waits) { Now(); return; } Soon("Give your game up for this?", Now, true, Same); Asks1(c, "give_up"); }
        void Begins(Player with, int minutes) { if (c.Waits && c.Other == with && c.Timed == minutes) { ChessDoes("board", true); return; } string name = minutes == 0 ? with.Name : $"{with.Name}, {(minutes == 1 ? "a minute" : minutes + " minutes")}"; Instead(name, () => { c.Minutes = minutes; if (c.Sit != null) c.Sit(with); else c.Begin(with); }); }
    }
    static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    /// <summary>For whoever names nobody: the weakest they haven't beaten yet.</summary>
    static Player Next1(ChessTable c) => Players.All.FirstOrDefault(p => c.Against(p).Won == 0) ?? Players.All[^1];
    /// <summary>The other one's last move once more, or what the puzzle wants.</summary>
    void Repeats(ChessTable c)
    {
        var moves = c.Match.Moves; int at = moves.Count - (c.Match.Now.WhiteMoves == c.White ? 1 : 2);
        if (at >= 0 && at < moves.Count) { Says(moves[at].San, false, 4); c.Announce(ChessAloud.Move(moves[at].San)); return; }
        Says(c.White ? "You have white" : "You have black"); if (c.Mode == ChessMode.Puzzles) c.Announce(c.White ? "white_moves" : "black_moves"); else c.Announce(c.White ? "you_white" : "you_black");
    }
}
