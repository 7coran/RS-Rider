namespace Rider.Voice;

/// <summary>Words in the net's own spelling: it writes pieces of words, 650 of them, and one word can be put together in several ways.</summary>
sealed class Words
{
    readonly Dictionary<string, int[]> _piece = []; public readonly int[] Marks; const char Gap = '\u2581';
    /// <summary>What the net tends to write for words of ours that it has never read. Letters of the chessboard come written as they are said.</summary>
    static readonly Dictionary<string, string[]> s_also = new()
    {
        ["rider"] = ["rider", "ryder", "writer"], ["ay"] = ["a", "ay", "eight"], ["bee"] = ["b", "be", "bee"], ["see"] = ["c", "see"], ["dee"] = ["d", "dee"], ["ee"] = ["e"], ["eff"] = ["f"], ["gee"] = ["g"], ["aitch"] = ["h"],
        ["one"] = ["one", "1", "won"], ["two"] = ["two", "to", "too", "2"], ["three"] = ["three", "3"], ["four"] = ["four", "for", "4"], ["five"] = ["five", "5"], ["six"] = ["six", "6"], ["seven"] = ["seven", "7"], ["eight"] = ["eight", "ate", "8"],
        ["knight"] = ["knight", "night"], ["rook"] = ["rook", "rock"], ["pawn"] = ["pawn", "porn"], ["queen"] = ["queen"], ["right"] = ["right", "write"], ["no"] = ["no", "know"], ["undo"] = ["undo"], ["bank"] = ["bank"], ["okay"] = ["okay", "ok"],
    };
    public Words(string folder)
    {
        var all = File.ReadLines(Path.Combine(folder, "sounds.txt")).Select(l => (Text: l[..l.LastIndexOf(' ')], Number: int.Parse(l[(l.LastIndexOf(' ') + 1)..]))).Where(p => p.Number > 2).ToArray();
        // large or small letters are the same to the ear
        foreach (var same in all.GroupBy(p => p.Text.ToLowerInvariant())) _piece[same.Key] = [.. same.Select(p => p.Number)];
        Marks = [0, .. all.Where(p => p.Text.All(c => !char.IsLetterOrDigit(c) && c is not (Gap or '\''))).Select(p => p.Number)];
    }
    /// <summary>The pieces that count as this one.</summary>
    public int[] Like(int piece) => _like.TryGetValue(piece, out var l) ? l : _like[piece] = _piece.Values.First(p => p.Contains(piece));
    readonly Dictionary<int, int[]> _like = [];

    readonly Dictionary<string, Spelling> _spelt = [];
    /// <summary>All ways to put a word together, as a tree of pieces.</summary>
    public Spelling Spelt(string word)
    {
        if (_spelt.TryGetValue(word, out var known)) return known; var root = new Spelling();
        foreach (string w in s_also.GetValueOrDefault(word) ?? [word]) Put(root, Gap + w); return _spelt[word] = root;
    }
    void Put(Spelling at, string rest)
    {
        if (rest == "") { at.Ends = true; return; }
        for (int n = Math.Min(rest.Length, 10); n > 0; n--) if (_piece.TryGetValue(rest[..n], out var p)) { if (!at.Next.TryGetValue(p[0], out var next)) at.Next[p[0]] = next = new(); Put(next, rest[n..]); }
    }
}
/// <summary>How far a word is written: the pieces that may come next, and whether it may end here.</summary>
sealed class Spelling { public readonly Dictionary<int, Spelling> Next = []; public bool Ends; }
