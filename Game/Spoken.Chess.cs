using System.Text.RegularExpressions;
using Rider.Voice;

namespace Rider.Game;

using Way = (string From, string To, char Piece, char Taken, char Promotes);

/// <summary>
/// What a rider may call out over the chessboard, made from the moves that are legal at this moment: nothing else is listened for, so nothing else can be understood.
/// One way to say it can fit two moves ("knight to d2", "take the pawn"); then it stands for both, and the game asks which.
/// </summary>
static class ChessWords
{
    static readonly string[] s_files = ["ay", "bee", "see", "dee", "ee", "eff", "gee", "aitch"], s_ranks = ["one", "two", "three", "four", "five", "six", "seven", "eight"];
    static string File(string square) => s_files[square[0] - 'a']; static string Rank(string square) => s_ranks[square[1] - '1']; static string Square(string square) => $"{File(square)} {Rank(square)}";
    public static string Man(char piece) => piece switch { 'K' => "king", 'Q' => "queen", 'R' => "rook", 'B' => "bishop", 'N' => "knight", _ => "pawn" };
    static bool Castles(Way w) => w.Piece == 'K' && Math.Abs(w.From[0] - w.To[0]) == 2;

    /// <summary>A move by its squares, as it goes through the ears and back: "e7e8Q".</summary>
    static string Id(Way w) => w.From + w.To + (w.Promotes == '\0' ? "" : w.Promotes);
    /// <summary>The moves that a heard Id stands for, as far as they are still possible.</summary>
    public static List<Way> Of(string id, IReadOnlyList<Way> ways) { string[] ids = id.Split('/'); return [.. ways.Where(w => ids.Contains(Id(w)))]; }

    /// <summary>For the eyes: "Knight to f3", and with the square it comes from when another could go there too.</summary>
    public static string Shown(Way w, bool from = false)
    {
        if (Castles(w)) return w.To[0] == 'g' ? "Castle king side" : "Castle queen side";
        string man = Man(w.Piece); return $"{char.ToUpperInvariant(man[0])}{man[1..]}{(from ? " " + w.From : "")} {(w.Taken != '\0' ? "takes" : "to")} {w.To}{(w.Promotes == '\0' ? "" : ", " + Man(w.Promotes))}";
    }

    /// <summary>All the ways to say one move.</summary>
    /// <param name="twin">Another man of the same kind can go to the same square.</param><param name="last">The square of the move before, for "take it".</param>
    static IEnumerable<string> Says(Way w, bool twin, string? last)
    {
        string man = Man(w.Piece), to = Square(w.To);
        if (Castles(w)) { bool king = w.To[0] == 'g'; string side = king ? "king side" : "queen side"; return ["castle", $"castle {side}", $"{side} castle", king ? "castle short" : "castle long", $"{man} to {to}"]; }
        List<string> all = [$"{man} to {to}", $"{man} {to}", $"{Square(w.From)} to {to}", $"{Square(w.From)} {to}"];
        if (w.Taken != '\0')
        {
            string taken = Man(w.Taken); all.AddRange([$"{man} takes {to}", $"{man} takes {taken}", $"{man} takes the {taken}", $"{man} takes", $"take {to}", $"takes {to}", $"take the {taken}", $"{Square(w.From)} takes {to}"]);
            if (w.Piece == 'P') all.Add($"{File(w.From)} takes {to}"); if (w.To == last) all.AddRange(["take it", $"{man} takes it"]);
        }
        else if (w.Piece == 'P') all.Add(to);
        if (twin) foreach (string at in new[] { File(w.From), Rank(w.From), Square(w.From) }) all.AddRange([$"{man} {at} to {to}", $"{man} {at} takes {to}"]);
        // a pawn that arrives becomes a queen when nobody says what else
        if (w.Promotes == '\0') return all; var named = all.SelectMany(s => new[] { $"{s} {Man(w.Promotes)}", $"{s} promote to {Man(w.Promotes)}" }); return w.Promotes == 'Q' ? all.Concat(named) : named;
    }
    /// <summary>One phrase for each move or group of moves that somebody can mean by the same words.</summary>
    public static List<Phrase> Phrases(IReadOnlyList<Way> ways, string? last = null)
    {
        Dictionary<string, List<string>> means = [];
        foreach (var w in ways) foreach (string says in Says(w, ways.Any(o => o.Piece == w.Piece && o.To == w.To && o.From != w.From), last).Distinct()) { if (!means.TryGetValue(says, out var ids)) means[says] = ids = []; ids.Add(Id(w)); }
        return [.. means.GroupBy(m => string.Join('/', m.Value)).Select(g => new Phrase(g.Key, [.. g.Select(m => m.Key)]) { Guess = true })];
    }
    /// <summary>A move in the recorded words of the chessboard, see tools/chess/aloud.py.</summary>
    public static string[] Aloud(Way w, IReadOnlyList<Way> ways)
    {
        if (Castles(w)) return [w.To[0] == 'g' ? "castles_short" : "castles_long"]; List<string> all = []; if (w.Piece != 'P' || w.Taken != '\0') all.Add(Man(w.Piece)); if (w.Taken != '\0') all.Add("takes"); all.Add(w.To);
        var twins = ways.Where(o => o.Piece == w.Piece && o.To == w.To && o.From != w.From).ToList(); if (twins.Count > 0) all.Add("from_" + (twins.Any(o => o.From[0] == w.From[0]) ? w.From[1] : w.From[0])); if (w.Promotes != '\0') all.Add(Man(w.Promotes)); return [.. all];
    }
    static readonly Regex s_square = new($@"\b({string.Join('|', s_files)}) ({string.Join('|', s_ranks)})\b", RegexOptions.Compiled);
    /// <summary>"eff three" as people write it: f3.</summary>
    public static string Written(string says) => s_square.Replace(says, m => $"{(char)('a' + Array.IndexOf(s_files, m.Groups[1].Value))}{Array.IndexOf(s_ranks, m.Groups[2].Value) + 1}");
}

/// <summary>
/// Chess by voice. A move is marked on the board and named before it counts; what was only half understood waits for a yes. With hands-free a clearly heard move is made at once, and
/// what the game asks is asked aloud. Everything round the moves, from the first page to the last word of the evening, is in Spoken.ChessTable.cs.
/// </summary>
public sealed partial class Spoken
{
    /// <summary>A move that was called out. False when it isn't one, or not possible now.</summary>
    bool ChessMoves(ChessTable c, string id, bool sure)
    {
        if (id.Length < 4 || !c.MyTurn) return false; var fit = ChessWords.Of(id, c.Ways); if (fit.Count == 0) return false; int turn = c.Turn; bool Same() => c.Open && c.Turn == turn;
        // named by where it comes from too, when only that tells it from another
        bool Twin(Way w) => c.Ways.Any(o => o.Piece == w.Piece && o.To == w.To && o.From != w.From);
        void Makes(Way w, string name) { if (c.Move(w.From, w.To, w.Promotes)) Says(name); else Says("Not possible now", true); }
        if (fit.Count == 1)
        {
            var w = fit[0]; string name = ChessWords.Shown(w, Twin(w)); if (sure && c.HandsFree) { Drop(); Makes(w, name); return true; }
            c.Mark(w.From, w.To); Soon(sure ? name : name + "?", () => Makes(w, name), !sure, Same, () => { if (Same()) c.Mark(null, null); }); if (!sure) Asks1(c, ["did_you_say", .. ChessWords.Aloud(w, c.Ways)]);
        }
        else if (fit.Count > 4) { Says("Which one? Say it with its square", false, 6); Asks1(c, "which_one"); Ears.Attend(8); }
        // the number is an answer to a question that was read: no third one after it
        else
        {
            Soon(string.Join("\n", fit.Select((w, i) => $"{i + 1}: {ChessWords.Shown(w, fit.Count(o => o.To == w.To && o.Piece == w.Piece) > 1)}")), () => { }, true, Same); _coming!.Picks = [.. fit.Select(w => (Action)(() => Makes(w, ChessWords.Shown(w, true))))];
            Asks1(c, ["which_one", .. fit.Count > 3 ? [] : fit.SelectMany(w => ChessWords.Aloud(w, c.Ways))]);
        }
        return true;
    }
    /// <summary>A question for somebody who doesn't look at the board. The ears wait until it has been said.</summary>
    static void Asks1(ChessTable c, params string[] words) { if (c.HandsFree) c.Announce(words); }
}
