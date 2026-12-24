namespace Rider.Rules.Chess;

/// <summary>
/// Looking ahead: alpha-beta, deeper and deeper, with a table of what was seen before. One of these belongs to one thought at a time and holds everything it needs, so that nothing is
/// asked of the memory while it runs.
/// </summary>
sealed class Search
{
    public const int Mate = 30000, Sure = 29000;
    const int Plies = 80, Slots = 1 << 19;
    struct Seen { public ulong Key; public short Score; public Move Move; public sbyte Depth; public byte Bound; }     // Bound: 1 at least, 2 at most, 3 exactly

    readonly Seen[] _table = new Seen[Slots];
    readonly Move[] _moves = new Move[(Plies + 2) * Position.Most];
    readonly int[] _marks = new int[(Plies + 2) * Position.Most], _history = new int[2 * 4096];
    readonly Move[] _killers = new Move[(Plies + 2) * 2];
    readonly ulong[] _keys = new ulong[128 + Plies + 2];
    readonly Judge _judge = new();
    readonly Position _p = new();
    readonly int[] _scores = new int[Position.Most];
    int _keyed, _me; long _nodes, _limit; bool _halt, _plain, _follows, _greedy; float _blind; ulong _seed; CancellationToken _stop;

    public Thought Think(Match match, Manner m, ulong seed, CancellationToken stop)
    {
        _p.Set(match.Now); _me = _p.Side; _seed = seed; _stop = stop; _nodes = 0; _halt = false; _keyed = 0;
        for (int i = Math.Max(0, match.Keys.Count - 1 - Math.Min(_p.Quiet, 100)); i < match.Keys.Count; i++) _keys[_keyed++] = match.Keys[i];
        // the fewer men, the less there is to overlook
        int men = System.Numerics.BitOperations.PopCount(_p.All); float slip = men < 6 ? 0 : m.Slips + (m.SlipsLate - m.Slips) * Math.Min(1, match.Moves.Count / 80f);
        if (Mind.Chance(ref seed) < slip && Slip(match, m, ref seed) is { } dreadful) return dreadful;
        Set(m, m.Plain, m.Follows, m.Blind * Math.Clamp((men - 4) / 14f, 0, 1));
        return m.Plain ? Weigh(m, match.Moves.Count > 0 ? match.Moves[^1].Move.To : -1, ref seed) : Deepen(m);
    }
    void Set(Manner m, bool plain, bool follows, float blind)
    {
        (_plain, _follows, _blind, _greedy) = (plain, follows, blind, m.Greed > 0); _judge.Is(_me, m, _seed); _halt = false; Array.Clear(_table); Array.Clear(_history); Array.Clear(_killers);
    }

    /// <summary>Searches as far as the positions go that this head may look at.</summary>
    Thought Deepen(Manner m)
    {
        var list = _moves.AsSpan(0, Position.Most); int n = _p.Moves(list); Move best = list[0]; int score = 0, reached = 0; _limit = m.Nodes; if (n == 1 && _limit > 4000) _limit = 4000;
        Order(list, _marks, n, default, 0); for (int i = 0; i < n; i++) Pick(list, _marks, i, n); best = list[0];
        for (int depth = 1; depth <= m.Depth; depth++)
        {
            int low = -Mate, high = Mate, wide = 30; if (depth > 4) { low = score - wide; high = score + wide; }
            while (true)
            {
                int alpha = low, top = -Mate - 1; Move first = best; long at = _nodes;
                // the best so far goes first, the others stay in the order that the last look left them
                for (int i = 0; i < n; i++) if (list[i] == best) { for (; i > 0; i--) list[i] = list[i - 1]; list[0] = best; break; }
                for (int i = 0; i < n; i++)
                {
                    Step(list[i], out var undo); bool check = _p.Check; int got;
                    if (i == 0) got = -Look(depth - 1, -high, -alpha, 1, true, check, list[i]);
                    else
                    {
                        int less = depth >= 3 && i > 5 && !check && undo.Taken == 0 && list[i].Promotes == Man.None ? 1 : 0;
                        got = -Look(depth - 1 - less, -alpha - 1, -alpha, 1, true, check, list[i]); if (got > alpha && (less > 0 || got < high)) got = -Look(depth - 1, -high, -alpha, 1, true, check, list[i]);
                    }
                    Unstep(list[i], undo); if (_halt) break;
                    if (got > top) { top = got; if (got > alpha || i == 0) { if (got > low) { best = list[i]; score = got; reached = depth; } alpha = Math.Max(alpha, got); } if (got >= high) break; }
                }
                if (_halt) return new(best, score, reached, _nodes);
                if (top <= low && low > -Mate) { low = Math.Max(-Mate, low - wide); wide *= 4; best = first; continue; }
                if (top >= high && high < Mate) { high = Math.Min(Mate, high + wide); wide *= 4; continue; }
                break;
            }
            if (Math.Abs(score) > Sure && Mate - Math.Abs(score) <= depth) break;      // nothing shorter is to be found
        }
        return new(best, score, reached, _nodes);
    }

    /// <summary>Weighs every move by itself, with what this head overlooks and where its heart is.</summary>
    Thought Weigh(Manner m, int last, ref ulong seed)
    {
        var list = _moves.AsSpan(0, Position.Most); int n = _p.Moves(list), men = System.Numerics.BitOperations.PopCount(_p.All), depth = m.Depth + (m.Depth < 3 ? 0 : men < 6 ? 5 : men < 11 ? 1 : 0); _limit = Math.Max(m.Nodes, 2000);
        Rate(list[..n], depth, _scores, out int reached);
        int best = 0, top = int.MinValue;
        for (int i = 0; i < n; i++)
        {
            int s = _scores[i], mark = s;
            if (Math.Abs(s) < Sure)
            {
                mark += (int)((Mind.Chance(ref seed) + Mind.Chance(ref seed) - 1) * m.Luck * Math.Min(1, (men - 2) / 14f));
                if (_blind > 0 && !(_greedy && _p.Takes(list[i])) && Hidden(list[i], 0.4f, last)) mark -= 120;      // didn't come to mind
                int back = (list[i].From / 8 - list[i].To / 8) * (_me == 0 ? 1 : -1); if (back > 0 && (_p.At[list[i].From] & 7) != 6) mark -= m.Retreat * back;
                if (m.Greed > 0 && _p.Takes(list[i])) mark += (int)(m.Greed * Math.Max(100, Judge.Worth[_p.At[list[i].To] & 7]));
            }
            if (mark > top) { top = mark; best = i; }
        }
        return new(list[best], _scores[best], reached, _nodes);
    }

    /// <summary>What each of these moves is worth, looked at so many half moves deep. Moves much worse than the best only count as such.</summary>
    void Rate(Span<Move> list, int depth, int[] scores, out int reached)
    {
        const int Margin = 400; reached = 0; Array.Clear(scores); Span<int> now = stackalloc int[list.Length];
        for (int d = 1; d <= depth; d++)
        {
            int best = -Mate;
            for (int i = 0; i < list.Length; i++)
            {
                Step(list[i], out var undo); int floor = Math.Max(-Mate, best - Margin); now[i] = -Look(d - 1, -Mate, -floor, 1, false, _p.Check, list[i]); Unstep(list[i], undo);
                if (_halt) return; best = Math.Max(best, now[i]);
            }
            now.CopyTo(scores); reached = d;
        }
    }

    /// <summary>A move that looks good at first sight and isn't; null when nothing here tempts, or when the only good answer is plain to see.</summary>
    Thought? Slip(Match match, Manner m, ref ulong seed)
    {
        var list = _moves.AsSpan(0, Position.Most); int n = _p.Moves(list); if (n < 5) return null; _limit = 400000;
        Set(m, true, true, 0); var truth = new int[Position.Most]; Rate(list[..n], 3, truth, out _); int good = 0; for (int i = 1; i < n; i++) if (truth[i] > truth[good]) good = i;
        int last = match.Moves.Count > 0 ? match.Moves[^1].Move.To : -1; if (truth[good] > Sure || list[good].To == last && _p.Takes(list[good])) return null;
        Set(m, true, false, 0); Rate(list[..n], 1, _scores, out _); int best = -1, top = int.MinValue;
        for (int i = 0; i < n; i++)
        {
            int loses = truth[good] - truth[i]; if (loses < 170 || truth[i] < -Sure && truth[i] < -Mate + 3) continue;
            int mark = _scores[i] + (int)(Mind.Chance(ref seed) * 120); if (mark > top) { top = mark; best = i; }
        }
        return best < 0 ? null : new(list[best], _scores[best], 1, _nodes);
    }

    void Step(Move m, out Position.Undo undo) { _p.Make(m, out undo); _keys[_keyed++] = _p.Key; }
    void Unstep(Move m, in Position.Undo undo) { _p.Unmake(m, undo); _keyed--; }

    /// <summary>Whether this head doesn't see that move. It overlooks the same one in every line it thinks of, as people do: it isn't that they forget, it never came to mind.</summary>
    bool Hidden(Move m, float share, int last)
    {
        float p = _blind * share; int man = _p.At[m.From] & 7, way = Math.Max(Math.Abs((m.From & 7) - (m.To & 7)), Math.Abs(m.From / 8 - m.To / 8)), taken = _p.At[m.To] & 7;
        if (way > 3) p *= 1.5f; if (man == 2) p *= 1.3f; if (man == 1) p *= 0.7f; if (taken == 5) p *= 0.5f; if (m.To == last) { if (_greedy) return Lot(m, man) < (taken == 5 ? 0.25f : 0.7f); p *= 0.2f; }
        if ((m.To / 8 - m.From / 8) * (_p.Side == 0 ? 1 : -1) < 0) p *= 1.4f;
return Lot(m, man) < p;
    }
    float Lot(Move m, int man) { ulong h = _seed ^ (ulong)(m.From * 64 + m.To + 4096 * (man + 1)); return (Position.Next(ref h) >> 40) / (float)(1 << 24); }

    /// <summary>Whether this position was there before, or nothing has happened for fifty moves (then mate must be asked for), or nobody can win.</summary>
    bool Drawn()
    {
        for (int i = _keyed - 3, end = Math.Max(0, _keyed - 1 - _p.Quiet); i >= end; i -= 2) if (_keys[i] == _p.Key) return true;
        return Match.TooFew(_p);
    }

    int Look(int depth, int alpha, int beta, int ply, bool may, bool check, Move last)
    {
        if ((++_nodes & 1023) == 0 && _stop.IsCancellationRequested || _nodes > _limit && !(_nodes < 2000)) _halt = true;
        if (_halt) return 0;
        if (Drawn()) return 0;
        if (ply >= Plies - 1) return _judge.Of(_p);
        if (_p.Quiet >= 100) { if (!check || _p.Moves(_moves.AsSpan(ply * Position.Most, Position.Most)) > 0) return 0; return ply - Mate; }
        if (check && ply < 40 && !_plain) depth++;
        if (depth <= 0) return Loud(alpha, beta, ply, check, last, 0);
        // a mate that is shorter than anything here was found already
        alpha = Math.Max(alpha, ply - Mate); beta = Math.Min(beta, Mate - ply - 1); if (alpha >= beta) return alpha;

        ref var seen = ref _table[_p.Key & Slots - 1]; Move known = default; bool wide = beta - alpha > 1;
        if (seen.Key == _p.Key && seen.Bound != 0)
        {
            known = seen.Move; int s = seen.Score; if (s > Sure) s -= ply; else if (s < -Sure) s += ply;
            if (seen.Depth >= depth && (!wide || _plain) && (seen.Bound == 3 || seen.Bound == 1 && s >= beta || seen.Bound == 2 && s <= alpha)) return s;
        }
        int still = 0;
        if (!check && !_plain)
        {
            still = _judge.Of(_p);
            if (!wide && depth < 5 && still - 85 * depth >= beta && beta > -Sure) return still;
            if (!wide && may && depth > 2 && still >= beta && (_p.Men[_p.Side * 7] & ~_p.Men[_p.Side * 7 + 1] & ~_p.Men[_p.Side * 7 + 6]) != 0)
            {
                // even a move given away leaves enough
                _p.Pass(out var pass); _keys[_keyed++] = _p.Key; int got = -Look(depth - 3 - depth / 5, -beta, -beta + 1, ply + 1, false, false, default); _keyed--; _p.Unpass(pass);
                if (_halt) return 0; if (got >= beta) return got > Sure ? beta : got;
            }
        }
        var list = _moves.AsSpan(ply * Position.Most, Position.Most); int n = _p.Moves(list); if (n == 0) return check ? ply - Mate : 0;
        var marks = _marks.AsSpan(ply * Position.Most, Position.Most); Order(list, marks, n, known, ply);
        int top = -Mate, from = alpha, tried = 0; Move best = default; bool dull = !_plain && !wide && !check && depth < 4 && still + 90 + 110 * depth <= alpha && alpha > -Sure;
        for (int i = 0; i < n; i++)
        {
            Pick(list, marks, i, n); var m = list[i]; bool loud = _p.At[m.To] != 0 || m.Promotes != Man.None;
            if ((_blind > 0 || _greedy) && Hidden(m, 1, last == default ? -1 : last.To)) continue;
            Step(m, out var undo); bool gives = _p.Check; tried++;
            if (dull && tried > 1 && !loud && !gives) { Unstep(m, undo); if (top == -Mate) top = still; continue; }
            int got;
            if (tried == 1 || _plain) got = -Look(depth - 1, -beta, -alpha, ply + 1, true, gives, m);
            else
            {
                int less = 0; if (depth > 2 && tried > 3 && !loud && !check && !gives) { less = 1 + (tried > 11 ? 1 : 0) + (depth > 6 ? 1 : 0) - (wide ? 1 : 0); if (marks[i] > 800000) less--; less = Math.Clamp(less, 0, depth - 2); }
                got = -Look(depth - 1 - less, -alpha - 1, -alpha, ply + 1, true, gives, m);
                if (got > alpha && less > 0) got = -Look(depth - 1, -alpha - 1, -alpha, ply + 1, true, gives, m);
                if (got > alpha && got < beta) got = -Look(depth - 1, -beta, -alpha, ply + 1, true, gives, m);
            }
            Unstep(m, undo); if (_halt) return 0;
            if (got <= top) continue;
            top = got; if (got <= alpha) continue;
            alpha = got; best = m; if (got < beta) continue;
            if (!loud)
            {
                int k = ply * 2; if (_killers[k] != m) { _killers[k + 1] = _killers[k]; _killers[k] = m; }
                ref int h = ref _history[_p.Side * 4096 + m.From * 64 + m.To]; h = Math.Min(h + depth * depth, 700000);
            }
            break;
        }
        if (tried == 0) return _judge.Of(_p);        // saw none of the moves there are
        if (best == default) best = known;
        int keep = top > Sure ? top + ply : top < -Sure ? top - ply : top;
        if (seen.Key != _p.Key || depth >= seen.Depth || top > from) seen = new() { Key = _p.Key, Score = (short)keep, Move = best, Depth = (sbyte)depth, Bound = (byte)(top >= beta ? 1 : top > from ? 3 : 2) };
        return top;
    }

    /// <summary>Goes on until nothing hangs in the air: only what takes something, or every move out of a check.</summary>
    int Loud(int alpha, int beta, int ply, bool check, Move last, int deep)
    {
        if ((++_nodes & 1023) == 0 && _stop.IsCancellationRequested) _halt = true;
        if (_halt) return 0;
        var list = _moves.AsSpan(ply * Position.Most, Position.Most); var marks = _marks.AsSpan(ply * Position.Most, Position.Most);
        if (!_follows) return check && _p.Moves(list) == 0 ? ply - Mate : _judge.Of(_p);
        if (ply >= Plies - 1 || deep > 0 && Match.TooFew(_p)) return ply >= Plies - 1 ? _judge.Of(_p) : 0;
        int still = _judge.Of(_p), top = check && deep < 6 ? ply - Mate : still; bool all = check && deep < 6;
        if (!all) { if (still >= beta) return still; alpha = Math.Max(alpha, still); }
        int n = _p.Moves(list, !all), tried = 0; if (all && n == 0) return ply - Mate; Order(list, marks, n, default, ply);
        for (int i = 0; i < n; i++)
        {
            Pick(list, marks, i, n); var m = list[i];
            if ((_blind > 0 || _greedy) && Hidden(m, 1, last == default ? -1 : last.To)) continue;
            if (!all && (marks[i] < 0 || still + Judge.Worth[_p.At[m.To] & 7] + (m.Promotes != Man.None ? 900 : 0) + 180 <= alpha)) continue;
            Step(m, out var undo); tried++; int got = -Loud(-beta, -alpha, ply + 1, _p.Check, m, deep + 1); Unstep(m, undo); if (_halt) return 0;
            if (got > top) { top = got; if (got > alpha) { alpha = got; if (got >= beta) break; } }
        }
        return all && tried == 0 ? still : top;
    }

    /// <summary>What promises most comes first: what was best before, good exchanges, what refuted a neighbour, what often did, bad exchanges.</summary>
    void Order(Span<Move> list, Span<int> marks, int n, Move known, int ply)
    {
        Move a = _killers[ply * 2], b = _killers[ply * 2 + 1]; int side = _p.Side * 4096;
        for (int i = 0; i < n; i++)
        {
            var m = list[i]; int taken = _p.At[m.To] & 7, man = _p.At[m.From] & 7;
            if (m == known) marks[i] = 4000000;
            else if (taken != 0 || m.Promotes != Man.None || man == 1 && (m.From & 7) != (m.To & 7))
                marks[i] = (Judge.Worth[man] <= Judge.Worth[taken] && m.Promotes is Man.None or Man.Queen || Judge.Exchange(_p, m) >= 0 ? 2000000 : -1000000) + Judge.Worth[taken] * 16 - Judge.Worth[man] + (m.Promotes == Man.Queen ? 9000 : 0);
            else marks[i] = m == a ? 900000 : m == b ? 890000 : _history[side + m.From * 64 + m.To];
        }
    }
    static void Pick(Span<Move> list, Span<int> marks, int i, int n)
    {
        int best = i; for (int j = i + 1; j < n; j++) if (marks[j] > marks[best]) best = j;
        if (best != i) { (list[i], list[best]) = (list[best], list[i]); (marks[i], marks[best]) = (marks[best], marks[i]); }
    }
}
