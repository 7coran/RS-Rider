namespace Rider.Voice;

/// <summary>
/// Looks for a few phrases in what the net hears. Every phrase is a way through a tree of word pieces; at each moment many are followed side by side, and beside them goes a free ear that follows no phrase
/// and takes whatever sounds likeliest. A phrase counts when it explains the sound nearly as well as the free ear does. So speech that is not for the game needs no list: it simply fits no phrase.
/// </summary>
sealed class Search(Net net, Words words)
{
    /// <summary>A word in its place within the phrases that begin alike.</summary>
    sealed class Word { public readonly Dictionary<string, Word> Next = []; public int Phrase = -1; }
    /// <summary>Somewhere within a word, with the two pieces that came before: only as many of these are made as somebody comes close to saying.</summary>
    sealed class Node { public required Word At; public required Spelling In; public (int, int) Two; public int[] Like = []; public Node[]? Next; public Path? Now, Then; }
    /// <summary>One way of having heard it so far.</summary>
    sealed record Path(float Score, float Worst, int Began, int Last, int Pieces);
    /// <summary>A phrase heard to its end. <paramref name="Behind"/>: how much less likely than what the free ear made of it, as a logarithm; 0 is perfect. <paramref name="Worst"/>: its least likely piece.</summary>
    public readonly record struct Found(int Phrase, float Behind, float Worst, int Began, int Ended, int Pieces);

    Word _words = new(); Node[] _first = []; readonly Dictionary<(Word, Spelling, (int, int)), Node> _nodes = []; List<Node> _live = []; readonly List<(int, int)> _pairs = []; readonly Dictionary<(int, int), int> _row = []; float[] _likely = [];
    (int, int) _free; float _best; List<int> _spoke = [];
    /// <summary>When the free ear wrote something, for telling whether somebody is still talking.</summary>
    public IReadOnlyList<int> Spoke => _spoke; public int Clock;
    public readonly List<Found> Ends = [];
    /// <summary>A phrase may begin only from this moment on.</summary>
    public int From;
    /// <summary>Somebody is in the middle of a phrase.</summary>
    public bool Busy => _live.Any(n => n.Now!.Pieces > 1 && n.Now.Score - _best > -6);

    public void For(IEnumerable<(string Says, int Phrase)> phrases)
    {
        _words = new(); _live = []; _nodes.Clear();
        foreach (var (says, phrase) in phrases) { var at = _words; foreach (string w in says.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)) { if (!at.Next.TryGetValue(w, out var next)) at.Next[w] = next = new(); at = next; } if (at != _words && at.Phrase < 0) at.Phrase = phrase; }
        _first = [.. Begin(_words, default)];
    }
    IEnumerable<Node> Begin(Word after, (int, int) two) => after.Next.SelectMany(w => Along(w.Value, words.Spelt(w.Key), two));
    IEnumerable<Node> Along(Word at, Spelling from, (int, int) two) => from.Next.Select(n => { var now = (two.Item2, n.Key); if (!_nodes.TryGetValue((at, n.Value, now), out var node)) _nodes[(at, n.Value, now)] = node = new() { At = at, In = n.Value, Two = now, Like = words.Like(n.Key) }; return node; });
    Node[] Next(Node n) => n.Next ??= [.. Along(n.At, n.In, n.Two), .. n.In.Ends ? Begin(n.At, n.Two) : []];
    public void Forget() { foreach (var n in _live) n.Now = null; _live = []; Ends.Clear(); _free = default; _best = 0; _spoke = []; }

    /// <summary>All it knows at this moment, to come back to after a look ahead.</summary>
    public Action Mark()
    {
        var live = _live.Select(n => (n, n.Now)).ToArray(); var (free, best, spoke, clock, from) = (_free, _best, _spoke.ToList(), Clock, From);
        return () => { foreach (var n in _live) n.Now = null; _live = []; foreach (var (n, p) in live) { n.Now = p; _live.Add(n); } (_free, _best, _spoke, Clock, From) = (free, best, spoke, clock, from); Ends.Clear(); };
    }

    /// <summary>One moment, a twenty-fifth of a second.</summary>
    public void Step(ReadOnlySpan<float> moment)
    {
        Ends.Clear(); _pairs.Clear(); _row.Clear();
        int Row((int, int) two) { if (_row.TryGetValue(two, out int r)) return r; _pairs.Add(two); return _row[two] = _pairs.Count - 1; }
        int free = Row(_free), start = Row(default); foreach (var n in _live) Row(n.Two);
        net.Join(moment, _pairs, ref _likely); int wide = net.Sounds;
        // the free ear. Commas and full stops say as little as silence
        var all = _likely.AsSpan(free * wide, wide); int top = 0; float most = How(free, words.Marks), before = _best; for (int i = 3; i < wide; i++) if (all[i] > most && !words.Marks.Contains(i)) (top, most) = (i, all[i]);
        _best += most; if (top != 0) { _free = (_free.Item2, top); _spoke.Add(Clock); if (_spoke.Count > 400) _spoke.RemoveRange(0, 200); }

        List<Node> on = [];
        void Go(Node to, Path path) { if (path.Score - _best < -Loose || to.Then is { } had && had.Score >= path.Score) return; if (to.Then == null) on.Add(to); to.Then = path; }
        if (Clock >= From) foreach (var n in _first) { float how = How(start, n.Like); Go(n, new(before + how, how, Clock, Clock, 1)); }
        foreach (var n in _live)
        {
            int row = _row[n.Two]; var p = n.Now!; if (Clock - p.Last < Patient) Go(n, p with { Score = p.Score + How(row, words.Marks) });
            foreach (var next in Next(n)) { float how = How(row, next.Like); Go(next, new(p.Score + how, MathF.Min(p.Worst, how), p.Began, Clock, p.Pieces + 1)); }
        }
        foreach (var n in _live) n.Now = null; _live = on;
        foreach (var n in on) { (n.Now, n.Then) = (n.Then, null); var p = n.Now!; if (n.In.Ends && n.At.Phrase >= 0) Ends.Add(new(n.At.Phrase, p.Score - _best, p.Worst, p.Began, p.Last, p.Pieces)); }
        Clock++;
    }
    /// <summary>How far behind the free ear a way may fall before it is given up. Wider finds more in noise, and costs more.</summary>
    public float Loose = 12; public static int Patient = 30;
    float How(int row, int[] pieces) { float sum = 0; foreach (int p in pieces) sum += MathF.Exp(_likely[row * net.Sounds + p]); return MathF.Log(MathF.Max(sum, 1e-9f)); }
}
