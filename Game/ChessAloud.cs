using Rider.Rules.Chess;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// The board for whoever doesn't look at it: the other one's moves, whose move it is, the clock and the end, in one calm voice. A sentence is joined from recorded words in
/// Content/sound/chess, which tools/chess/aloud.py makes; nothing but the words of chess is said here. It waits for a quest and for the coach, and what has become old is not said.
/// </summary>
sealed class ChessAloud : Extra
{
    static string Folder => Path.Combine(Start.Content, "sound", "chess"); const double Fresh = 5;
    static readonly Lazy<Task<Dictionary<string, Clip>>> s_words = new(() => Task.Run(() => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "chess-*.ogg").ToDictionary(f => Path.GetFileNameWithoutExtension(f)[6..], Clip.Load) : []));
    int _turn = -1; string[]? _next; double _since; bool _short, _nudged, _says;

    static bool On(Session s) => s.Wants.ChessHands || s.Wants.ChessAloud;
    /// <summary>Something is said now, or is about to be.</summary>
    bool Talks => _next != null || _says && S.Noise.SpeakingAs(Talk.Coach);
    void Tell(params string[] words) { if (On(S) && words.Length > 0) (_next, _since) = (words, S.Play.Time); }

    public override void Frame(float dt)
    {
        var c = S.Play.Chess; if (c.Says1 == null) { c.Speaks = () => Talks; c.Says1 = Tell; }
        double now = S.Play.Time; if (!On(S)) { (_next, _turn, _says) = (null, c.Turn, false); return; } if (!c.Open) { if (_next != null && now - _since > Fresh) _next = null; return; }
        var words = s_words.Value;
        if (_turn != c.Turn) { bool first = _turn < 0; _turn = c.Turn; if (!first || c.Match.Moves.Count == 0) Tell(News(c)); if (c.Match.Moves.Count < 2) _short = false; _nudged = false; }
        // a last word before the time runs out, and one for whoever forgot that it is their move
        if (c.Runs && c.MyTurn && !_short && c.Clock(true) < 10.5) { _short = true; Tell("ten_seconds"); }
        if (c.Timed == 0 && c.Going && c.MyTurn && !_nudged && c.Last is { } last && last.At > 0 && now - last.At > 25) { _nudged = true; Tell("your_move"); }
        if (_says && !S.Noise.SpeakingAs(Talk.Coach)) _says = false;
        if (_next == null || !words.IsCompleted) return; if (now - _since > Fresh || !words.IsCompletedSuccessfully) { _next = null; return; }
        if (S.Noise.Speaking) { if (!_says) return; S.Noise.Quiet(Talk.Coach); }
        _says = Join(words.Result, _next) is { } clip && S.Noise.Say(clip, Talk.Coach); _next = null;
    }

    /// <summary>What has just happened at the board, for whoever made the last move with their own mouth: only what they can't know.</summary>
    internal static string[] News(ChessTable c)
    {
        if (c.Mode == ChessMode.Puzzles) return Puzzle(c);
        var all = new List<string>(); var match = c.Match; bool mine = match.Now.WhiteMoves != c.White;
        if (match.Moves.Count == 0) { if (!c.Going) return []; if (c.Timed is > 0 and var m && Array.IndexOf(ChessClock.Fast, m) >= 0) all.Add(Minutes(m)); all.Add(c.White ? "you_white" : "you_black"); if (c.White) all.Add("your_move"); return [.. all]; }
        bool gone = match.Why is "resigned" or "time" || match.Why.StartsWith("time"); if (!gone && !(mine && !match.Moves[^1].San.EndsWith('#'))) all.AddRange(mine ? ["checkmate"] : Move(match.Moves[^1].San));
        if (match.Outcome == Outcome.Open) return [.. all]; if (match.Why.StartsWith("time")) all.Add("time_up");
        all.Add(match.Outcome == Outcome.Draw ? match.Why == "stalemate" ? "stalemate" : "draw" : c.Won ? "you_win" : "you_lose"); return [.. all];
    }
    /// <summary>A puzzle: who moves and what is wanted, the answers of the other side, and how it went. The kind is a hint, so it is only named to whoever asked for it, or when it is a mate.</summary>
    static string[] Puzzle(ChessTable c)
    {
        if (c.Puzzle is not { } p) return []; var moves = c.Match.Moves; bool played = c.Last is { } last && c.Now - last.At < 0.5;
        return c.PuzzleState switch
        {
            PuzzleState.Wrong => ["try_again"], PuzzleState.Solved => [c.Tries == 0 ? "correct" : "solved"],
            PuzzleState.Asks when moves.Count == 0 && c.Tries == 0 => [c.White ? "white_moves" : "black_moves", .. c.Kind != null || p.Kind.StartsWith("mate") ? [p.Kind] : Array.Empty<string>()],
            PuzzleState.Asks or PuzzleState.Shown when played && moves.Count > 0 => Move(moves[^1].San), _ => [],
        };
    }
    internal static string Minutes(int m) => m == 1 ? "minutes_1" : "minutes_" + m;
    /// <summary>A move as it is written, in words: Nbxd7+ is "knight takes d7, from b, check". Where it came from stands behind: "rook a to d8" sounds like "rook a2".</summary>
    internal static string[] Move(string san)
    {
        var all = new List<string>(); string end = san[^1] switch { '#' => "checkmate", '+' => "check", _ => "" }; string s = san.TrimEnd('#', '+');
        if (s is "O-O" or "O-O-O") all.Add(s.Length == 3 ? "castles_short" : "castles_long");
        else
        {
            string queen = ""; if (s.IndexOf('=') is > 0 and var at) { queen = Man(s[at + 1]); s = s[..at]; }
            bool pawn = char.IsLower(s[0]), takes = s.Contains('x'); string to = s[^2..], from = (pawn ? "" : s[1..^2]).Replace("x", ""); if (!pawn) all.Add(Man(s[0])); else if (takes) all.Add("pawn");
            if (takes) all.Add("takes"); all.Add(to); foreach (char c in from) all.Add("from_" + c); if (queen != "") all.Add(queen);
        }
        if (end != "") all.Add(end); return [.. all];
    }
    static string Man(char c) => c switch { 'N' => "knight", 'B' => "bishop", 'R' => "rook", 'Q' => "queen", 'K' => "king", _ => "pawn" };

    /// <summary>One clip of these words. A man and where it goes belong together, what comes after stands a little apart, as somebody would say it.</summary>
    internal static Clip? Join(Dictionary<string, Clip> words, string[] says)
    {
        var parts = new List<Clip>(); foreach (string w in says) if (words.TryGetValue(w, out var c)) parts.Add(c); else return null; if (parts.Count == 0) return null;
        int rate = parts[0].Rate; int Gap(int i) => i == 0 ? 0 : (int)(rate * (says[i] is "check" or "checkmate" || says[i].Length > 7 || says[i - 1].Length > 7 ? 0.22 : says[i].StartsWith("from") || says[i] is "queen" or "rook" or "bishop" or "knight" ? 0.12 : 0.03));
        var data = new short[parts.Select((p, i) => p.Data.Length + Gap(i)).Sum()]; int at = 0; for (int i = 0; i < parts.Count; i++) { at += Gap(i); parts[i].Data.CopyTo(data, at); at += parts[i].Data.Length; } return new(string.Join(' ', says), data, 1, rate);
    }

    /// <summary>Every word that may be asked for.</summary>
    static IEnumerable<string> Every() =>
    [
        .. from f in "abcdefgh" from r in "12345678" select $"{f}{r}", .. "abcdefgh12345678".Select(c => "from_" + c), "pawn", "knight", "bishop", "rook", "queen", "king", "takes", "castles_short", "castles_long", "check", "checkmate", "stalemate", "draw", "you_win", "you_lose", "time_up",
        "ten_seconds", "your_move", "you_white", "you_black", "white_moves", "black_moves", "correct", "try_again", "solved", "next_puzzle", .. ChessClock.Fast.Select(Minutes), .. ChessDeeds.Kinds,
    ];
    /// <summary>`Rider chess-aloud [OUT]`: whether there is a clip for every word, of one kind and loudness; with OUT, sentences as files, for ears or for tools/chess/aloud.py hear.</summary>
    [Verb("chess-aloud")]
    static int Try(string[] args)
    {
        var words = s_words.Value.Result; int wrong = 0; void Bad(string s) { wrong++; Console.WriteLine("WRONG  " + s); }
        foreach (string w in Every()) if (!words.ContainsKey(w)) Bad($"no clip for {w}"); foreach (string w in words.Keys.Except(Every())) Bad($"nobody says {w}"); foreach (var (w, c) in words) if (c.Channels != 1 || c.Rate != 44100 || c.Seconds is < 0.1f or > 1.8f) Bad($"{w}: {c.Channels} channels, {c.Rate} Hz, {c.Seconds:0.00} s");
        (string San, string Says)[] sure = [("Nbxd7+", "knight takes d7 from_b check"), ("e4", "e4"), ("exd8=Q#", "pawn takes d8 queen checkmate"), ("O-O-O+", "castles_long check"), ("R1a3", "rook a3 from_1"), ("Qh4e1", "queen e1 from_h from_4"), ("Kxe2", "king takes e2")]; foreach (var (san, says) in sure) if (string.Join(' ', Move(san)) is var got && got != says) Bad($"{san} is said as {got}");
        // no move of a few whole games is left without words
        double most = 0; int moves = 0; for (ulong g = 1; g <= 12; g++) { var m = new Match(); while (m.Outcome == Outcome.Open) { m.Play(Mind.Think(m, new Manner(1, 2000) { Plain = true, Wild = 0.4f }, g).Move); if (Join(words, Move(m.Moves[^1].San)) is not { } clip) Bad(m.Moves[^1].San); else { moves++; most = Math.Max(most, clip.Seconds); } } }
        Console.WriteLine($"{words.Count} words, {moves} moves said, the longest in {most:0.0} s");
        if (args.Length > 1)
        {
            Directory.CreateDirectory(args[1]); string[][] some = [.. new[] { "Nf6", "Nf6+", "Bxc4", "e5", "exd5", "Qh7#", "O-O", "O-O-O", "Rad8", "e1=Q+", "Kg7", "Nbxd7", "Rxa1", "Bb4+", "Qxf2#", "d5", "Kxe7", "R8c3", "Ra8", "Nge2", "Qd1+" }.Select(Move), ["minutes_1", "you_black"], ["minutes_3", "you_white", "your_move"], ["minutes_5", "you_black"], ["checkmate", "you_win"], ["time_up", "you_lose"], ["ten_seconds"], ["draw"], ["correct"], ["try_again"], ["white_moves", "mate2"], ["black_moves", "discovered"]];
            for (int i = 0; i < some.Length; i++) if (Join(words, some[i]) is { } clip) Wave(Path.Combine(args[1], $"{i:00} {string.Join(' ', some[i])}.wav"), clip); foreach (var (w, c) in words) Wave(Path.Combine(args[1], $"w {w}.wav"), c);
        }
        return wrong == 0 ? 0 : 1;
    }
    static void Wave(string file, Clip c)
    {
        using var w = new BinaryWriter(File.Create(file)); int n = c.Data.Length * 2; w.Write("RIFF"u8); w.Write(36 + n); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(c.Rate); w.Write(c.Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n); foreach (short s in c.Data) w.Write(s);
    }
}
