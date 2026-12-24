using System.Globalization;
namespace Rider.Rules.Chess;

/// <summary>One puzzle. In Fen the rider moves, Moves[0] is theirs, then comes the answer, then theirs again; the last one is always the rider's. Kind is one of <see cref="ChessDeeds.Kinds"/>.</summary>
public sealed record Puzzle(string Id, string Kind, int Rating, string Fen, Move[] Moves)
{
    /// <summary>How many moves the rider has to find.</summary>
    public int Asks => (Moves.Length + 1) / 2;
    /// <summary>The position to begin with, as a game: what is played in it is how far the puzzle has come.</summary>
    public Match Begin() => new(Position.Fen(Fen));
    /// <summary>Whether this move, not yet played, is right in the puzzle's game as it stands. Any mate is: nobody who mates did it the wrong way.</summary>
    public bool Solves(Match game, Move move)
    {
        int at = game.Moves.Count; if (at >= Moves.Length || (at & 1) != 0 || !game.Legal().Contains(move)) return false;
        if (move == Moves[at]) return true;
        var then = game.Now.Copy(); then.Play(move); return then.Check && then.Legal().Count == 0;
    }
    /// <summary>What comes next in the puzzle's game: the rider's right move, or the answer to it. Null when it is solved.</summary>
    public Move? Next(Match game) => Done(game) ? null : Moves[game.Moves.Count];
    /// <summary>Whether nothing is left to find: all of it was played, or it was mate before that.</summary>
    public bool Done(Match game) => game.Moves.Count >= Moves.Length || game.Outcome != Outcome.Open;
}

/// <summary>
/// The puzzles in Content/chess/puzzles.txt, picked by tools/chess/puzzles.py from Lichess's own (public domain, CC0). Read when somebody first asks for one and not before; when the
/// file is missing or a line is damaged there are fewer of them, and nothing else happens.
/// </summary>
public static class Puzzles
{
    /// <summary>What a new rider begins with, and between what a rating stays.</summary>
    public const int First = 800, Least = 400, Best = 2800;
    /// <summary>How much easier than the rider the puzzles are that they get: about seven of ten should go well, beside a ride.</summary>
    public const int Kinder = 150;

    static readonly Lazy<Puzzle[]> s_all = new(() => Find() is { } file ? Read(File.ReadLines(file)) : []);
    /// <summary>All of them, the easiest first.</summary>
    public static IReadOnlyList<Puzzle> All => s_all.Value;
    static readonly Lazy<Dictionary<string, Puzzle>> s_ids = new(() => { var d = new Dictionary<string, Puzzle>(s_all.Value.Length); foreach (var p in s_all.Value) d.TryAdd(p.Id, p); return d; });
    /// <summary>The one of this id, for a save; null when it isn't there any more.</summary>
    public static Puzzle? Of(string id) => s_ids.Value.GetValueOrDefault(id);

    // beside the program, or for the tests in the folder of the sources above it
    static string? Find()
    {
        for (string? at = AppContext.BaseDirectory; at != null; at = Path.GetDirectoryName(at)) { string file = Path.Combine(at, "Content", "chess", "puzzles.txt"); if (File.Exists(file)) return file; }
        return null;
    }

    /// <summary>A line is "id kind rating | position | moves"; # begins a remark. Lines that aren't so are left out. Whether the moves can be played is not asked here: the tests did.</summary>
    internal static Puzzle[] Read(IEnumerable<string> lines)
    {
        var list = new List<Puzzle>(2100);
        foreach (string line in lines)
        {
            if (line.StartsWith('#')) continue; var part = line.Split('|'); if (part.Length != 3) continue;
            var head = part[0].Split(' ', StringSplitOptions.RemoveEmptyEntries); var words = part[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (head.Length != 3 || !int.TryParse(head[2], CultureInfo.InvariantCulture, out int rating) || (words.Length & 1) == 0) continue;
            int kind = Array.IndexOf(ChessDeeds.Kinds, head[1]); if (kind < 0) continue;
            var moves = new Move[words.Length]; int i = 0; for (; i < words.Length && Move.Read(words[i]) is { } m; i++) moves[i] = m;
            if (i == words.Length) list.Add(new(head[0], ChessDeeds.Kinds[kind], rating, part[1].Trim(), moves));
        }
        return [.. list.OrderBy(p => p.Rating)];
    }

    /// <summary>
    /// A puzzle for a rider of this rating, a little easier than they are. Of any kind when kind is null or "any", and then every kind that has something fitting is as likely. Seen says
    /// which they had; when they had all of them, old ones come again. The same seed gives the same one. Null only when there are none of the kind.
    /// </summary>
    public static Puzzle? Pick(int rating, string? kind, Func<string, bool> seen, ulong seed) => Pick(s_all.Value, rating, kind, seen, seed);
    internal static Puzzle? Pick(Puzzle[] all, int rating, string? kind, Func<string, bool> seen, ulong seed)
    {
        if (kind == "any") kind = null; int aim = Math.Clamp(rating, Least, Best) - Kinder;
        var mine = Array.FindAll(all, p => (kind == null || p.Kind == kind) && !seen(p.Id)); if (mine.Length == 0) mine = Array.FindAll(all, p => kind == null || p.Kind == kind);
        if (mine.Length == 0) return null;
        // the nearest dozen at least, and everything within 75
        Array.Sort(mine.Select(p => (Math.Abs(p.Rating - aim), p.Id)).ToArray(), mine); int n = Math.Min(12, mine.Length); while (n < mine.Length && Math.Abs(mine[n].Rating - aim) <= 75) n++;
        var near = mine.AsSpan(0, n).ToArray();
        if (kind == null) { var kinds = Array.FindAll(ChessDeeds.Kinds, k => Array.Exists(near, p => p.Kind == k)); string one = kinds[(int)(Position.Next(ref seed) % (ulong)kinds.Length)]; near = Array.FindAll(near, p => p.Kind == one); }
        return near[(int)(Position.Next(ref seed) % (ulong)near.Length)];
    }

    /// <summary>The rider's new rating. Solved: at the first try and without help. Tried: how many puzzles they had done before this one; the first thirty move the rating faster, to find where they stand.</summary>
    public static int Rate(int rating, int puzzle, bool solved, int tried)
    {
        double hoped = 1 / (1 + Math.Pow(10, (puzzle - rating) / 400.0)); int step = tried < 10 ? 80 : tried < 30 ? 48 : 24;
        int by = (int)Math.Round(step * ((solved ? 1 : 0) - hoped)); return Math.Clamp(rating + (solved ? Math.Max(1, by) : Math.Min(-1, by)), Least, Best);
    }
}
