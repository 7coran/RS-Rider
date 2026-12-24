using System.Numerics;
using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("Rules.Tests")]
namespace Rider.Rules.Chess;

public enum Man : byte { None, Pawn, Knight, Bishop, Rook, Queen, King }

/// <summary>One half move. Squares count from a1 = 0, b1 = 1 to h8 = 63; castling is the king's move (e1 to g1), and a pawn that arrives always says what it becomes.</summary>
public readonly record struct Move(byte From, byte To, Man Promotes = Man.None)
{
    public static string Name(int square) => $"{(char)('a' + (square & 7))}{square / 8 + 1}";
    /// <summary>The square of this name, or -1.</summary>
    public static int Square(ReadOnlySpan<char> name) => name.Length == 2 && name[0] is >= 'a' and <= 'h' && name[1] is >= '1' and <= '8' ? name[0] - 'a' + (name[1] - '1') * 8 : -1;
    /// <summary>As saves have it: e2e4, e7e8q.</summary>
    public override string ToString() => Name(From) + Name(To) + (Promotes == Man.None ? "" : " pnbrqk"[(int)Promotes]);
    public static Move? Read(ReadOnlySpan<char> text)
    {
        if (text.Length is not (4 or 5)) return null;
        int from = Square(text[..2]), to = Square(text[2..4]), man = text.Length == 5 ? "nbrq".IndexOf(text[4]) : -2;
        return from < 0 || to < 0 || from == to || man == -1 ? null : new((byte)from, (byte)to, man < 0 ? Man.None : (Man)(2 + man));
    }
}

/// <summary>
/// What stands where, whose move it is, and everything the rules need besides: who may still castle, which pawn may be taken in passing, how long nothing was
/// taken and no pawn moved. One bit for every square, so that a thinking player can turn over a few million of these a second.
/// </summary>
public sealed class Position
{
    public const string First = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    const string Letters = " PNBRQK  pnbrqk";

    /// <summary>Where the men are, by colour * 7 + man; 0 and 7 are all of white's and all of black's.</summary>
    internal readonly ulong[] Men = new ulong[14];
    /// <summary>The man on every square, plus 8 when it is black's.</summary>
    internal readonly byte[] At = new byte[64];
    /// <summary>0 when white moves, 1 when black does.</summary>
    internal int Side;
    /// <summary>Who may still castle: 1 and 2 for white's short and long side, 4 and 8 for black's.</summary>
    internal int Rights;
    /// <summary>The square a pawn has just jumped over, but only when it can really be taken there now; otherwise -1. Two positions are the same only when the same moves can be made in them.</summary>
    internal int Passing = -1;
    /// <summary>Half moves since a pawn moved or something was taken, and the number of the move.</summary>
    internal int Quiet, Number = 1;
    public ulong Key { get; private set; }

    public static Position Start() => Fen(First);
    public (Man Man, bool White) this[int square] => ((Man)(At[square] & 7), At[square] is > 0 and < 8);
    public bool WhiteMoves => Side == 0;
    /// <summary>Whether the king of whoever moves is attacked.</summary>
    public bool Check => Attackers(King(Side), Side ^ 1, All) != 0;
    internal ulong All => Men[0] | Men[7];
    internal int King(int side) => BitOperations.TrailingZeroCount(Men[side * 7 + 6]);

    public Position Copy() { var p = new Position(); p.Set(this); return p; }
    internal void Set(Position p) { p.Men.CopyTo(Men, 0); p.At.CopyTo(At, 0); (Side, Rights, Passing, Quiet, Number, Key) = (p.Side, p.Rights, p.Passing, p.Quiet, p.Number, p.Key); }

    // ---- reading and writing

    /// <summary>Reads a position in the usual notation. Throws a FormatException for anything that can't be a game of chess.</summary>
    public static Position Fen(string text)
    {
        static Exception Bad(string why) => new FormatException("no position: " + why);
        var part = text.Split(' ', StringSplitOptions.RemoveEmptyEntries); var p = new Position();
        if (part.Length is < 4 or > 6) throw Bad("parts are missing");
        var rows = part[0].Split('/'); if (rows.Length != 8) throw Bad("not eight rows");
        for (int r = 0; r < 8; r++)
        {
            int f = 0;
            foreach (char c in rows[r])
            {
                if (c is >= '1' and <= '8') { f += c - '0'; continue; }
                int code = c == ' ' ? -1 : Letters.IndexOf(c); if (code < 1 || f > 7) throw Bad("a row is wrong");
                p.Put((7 - r) * 8 + f++, code);
            }
            if (f != 8) throw Bad("a row is too short or too long");
        }
        if (BitOperations.PopCount(p.Men[6]) != 1 || BitOperations.PopCount(p.Men[13]) != 1) throw Bad("one king each");
        if (((p.Men[1] | p.Men[8]) & 0xFF000000000000FF) != 0) throw Bad("a pawn on the last row");
        p.Side = part[1] switch { "w" => 0, "b" => 1, _ => throw Bad("whose move?") };
        if (p.Attackers(p.King(p.Side ^ 1), p.Side, p.All) != 0) throw Bad("a king can be taken");
        if (part[2] != "-") foreach (char c in part[2]) { int i = "KQkq".IndexOf(c); if (i < 0) throw Bad("castling"); p.Rights |= 1 << i; }
        // a right without its king and rook at home is none
        if (p.At[4] != 6) p.Rights &= ~3; if (p.At[7] != 4) p.Rights &= ~1; if (p.At[0] != 4) p.Rights &= ~2;
        if (p.At[60] != 14) p.Rights &= ~12; if (p.At[63] != 12) p.Rights &= ~4; if (p.At[56] != 12) p.Rights &= ~8;
        if (part[3] != "-")
        {
            int s = Move.Square(part[3]); if (s < 0 || s / 8 != (p.Side == 0 ? 5 : 2)) throw Bad("en passant");
            int pawn = s + (p.Side == 0 ? -8 : 8); if (p.At[pawn] == (p.Side == 0 ? 9 : 1) && p.At[s] == 0) p.Passing = p.Passes(s, pawn, p.Side) ? s : -1;
        }
        if (part.Length > 4 && (!int.TryParse(part[4], out p.Quiet) || p.Quiet < 0)) throw Bad("half moves");
        if (part.Length > 5 && (!int.TryParse(part[5], out p.Number) || p.Number < 0)) throw Bad("moves");
        p.Key = p.Fresh(); return p;
    }

    public string Fen()
    {
        var s = new System.Text.StringBuilder(80);
        for (int r = 7; r >= 0; r--)
        {
            int gap = 0;
            for (int f = 0; f < 8; f++) { int m = At[r * 8 + f]; if (m == 0) { gap++; continue; } if (gap > 0) s.Append(gap); gap = 0; s.Append(Letters[m]); }
            if (gap > 0) s.Append(gap); if (r > 0) s.Append('/');
        }
        s.Append(Side == 0 ? " w " : " b "); for (int i = 0; i < 4; i++) if ((Rights >> i & 1) != 0) s.Append("KQkq"[i]); if (Rights == 0) s.Append('-');
        return s.Append(' ').Append(Passing < 0 ? "-" : Move.Name(Passing)).Append(' ').Append(Quiet).Append(' ').Append(Number).ToString();
    }
    public override string ToString() => Fen();

    // ---- the moves

    /// <summary>Every move the rules allow.</summary>
    public List<Move> Legal() { Span<Move> into = stackalloc Move[Most]; int n = Moves(into); var list = new List<Move>(n); for (int i = 0; i < n; i++) list.Add(into[i]); return list; }
    /// <summary>Whether something is taken by this move, in passing too.</summary>
    public bool Takes(Move m) => At[m.To] != 0 || (At[m.From] & 7) == 1 && (m.From & 7) != (m.To & 7);
    /// <summary>Makes a move that the rules allow; it is not asked again whether they do.</summary>
    public void Play(Move m) => Make(m, out _);

    /// <summary>More moves than any position has.</summary>
    internal const int Most = 256;
    /// <summary>What a move wipes out, to take it back.</summary>
    internal struct Undo { public ulong Key; public byte Taken; public sbyte Passing; public byte Rights; public int Quiet; }

    /// <summary>All moves, or only those that take something or make a queen.</summary>
    internal int Moves(Span<Move> list, bool loud = false)
    {
        int n = 0, us = Side * 7, side = Side, other = Side ^ 1, king = King(Side);
        ulong own = Men[us], foe = Men[other * 7], all = own | foe, checks = Attackers(king, other, all);
        ulong to = Kings[king] & (loud ? foe : ~own), away = all & ~(1ul << king);
        for (; to != 0; to &= to - 1) { int t = BitOperations.TrailingZeroCount(to); if (Attackers(t, other, away) == 0) list[n++] = new((byte)king, (byte)t); }
        if ((checks & checks - 1) != 0) return n;        // two at once: only the king can help
        ulong helps = checks == 0 ? ~0ul : checks | Between[king * 64 + BitOperations.TrailingZeroCount(checks)], aims = helps & (loud ? foe : ~own), pinned = 0;
        ulong snipers = Straight(king, foe) & (Men[other * 7 + 4] | Men[other * 7 + 5]) | Slanted(king, foe) & (Men[other * 7 + 3] | Men[other * 7 + 5]);
        for (; snipers != 0; snipers &= snipers - 1) { ulong b = Between[king * 64 + BitOperations.TrailingZeroCount(snipers)] & own; if (b != 0 && (b & b - 1) == 0) pinned |= b; }
        for (ulong men = own & ~Men[us + 1] & ~Men[us + 6]; men != 0; men &= men - 1)
        {
            int f = BitOperations.TrailingZeroCount(men);
            to = (At[f] & 7) switch { 2 => Knights[f], 3 => Slanted(f, all), 4 => Straight(f, all), _ => Slanted(f, all) | Straight(f, all) } & aims;
            if ((pinned >> f & 1) != 0) to &= Line[king * 64 + f];
            for (; to != 0; to &= to - 1) list[n++] = new((byte)f, (byte)BitOperations.TrailingZeroCount(to));
        }
        int up = side == 0 ? 8 : -8, home = side == 0 ? 1 : 6, last = side == 0 ? 7 : 0;
        for (ulong men = Men[us + 1]; men != 0; men &= men - 1)
        {
            int f = BitOperations.TrailingZeroCount(men), t = f + up; ulong may = (pinned >> f & 1) != 0 ? helps & Line[king * 64 + f] : helps; bool ends = t / 8 == last;
            to = Pawns[side * 64 + f] & foe;
            if ((all >> t & 1) == 0 && (!loud || ends)) { to |= 1ul << t; if (f / 8 == home && (all >> t + up & 1) == 0) to |= 1ul << t + up; }
            for (to &= may; to != 0; to &= to - 1)
            {
                t = BitOperations.TrailingZeroCount(to);
                if (!ends) { list[n++] = new((byte)f, (byte)t); continue; }
                list[n++] = new((byte)f, (byte)t, Man.Queen);
                if (!loud) for (var m = Man.Rook; m >= Man.Knight; m--) list[n++] = new((byte)f, (byte)t, m);
            }
            if (Passing >= 0 && (Pawns[side * 64 + f] >> Passing & 1) != 0 && Passes(f, Passing, Passing - up, side)) list[n++] = new((byte)f, (byte)Passing);
        }
        if (loud || checks != 0) return n;
        int right = Rights >> side * 2;
        if ((right & 1) != 0 && (all & 3ul << king + 1) == 0 && Attackers(king + 1, other, all) == 0 && Attackers(king + 2, other, all) == 0) list[n++] = new((byte)king, (byte)(king + 2));
        if ((right & 2) != 0 && (all & 7ul << king - 3) == 0 && Attackers(king - 1, other, all) == 0 && Attackers(king - 2, other, all) == 0) list[n++] = new((byte)king, (byte)(king - 2));
        return n;
    }

    /// <summary>Whether this pawn may take in passing without giving up its king: two men leave the row at once, which no ordinary pin covers.</summary>
    bool Passes(int from, int to, int pawn, int side)
    {
        ulong gone = 1ul << pawn;
        return (Attackers(King(side), side ^ 1, All & ~gone & ~(1ul << from) | 1ul << to) & ~gone) == 0;
    }
    bool Passes(int to, int pawn, int side) { for (ulong men = Pawns[(side ^ 1) * 64 + to] & Men[side * 7 + 1]; men != 0; men &= men - 1) if (Passes(BitOperations.TrailingZeroCount(men), to, pawn, side)) return true; return false; }

    internal void Make(Move m, out Undo undo)
    {
        int from = m.From, to = m.To, man = At[from], other = Side ^ 1;
        undo = new() { Key = Key, Taken = At[to], Passing = (sbyte)Passing, Rights = (byte)Rights, Quiet = Quiet };
        ulong key = Key ^ Moving; if (Passing >= 0) key ^= PassingKeys[Passing & 7];
        int passed = Passing, back = Side == 0 ? -8 : 8; Passing = -1; Quiet++; Number += Side;
        if (At[to] != 0) { key ^= Keys[At[to] * 64 + to]; Clear(to); Quiet = 0; }
        Clear(from); key ^= Keys[man * 64 + from];
        if ((man & 7) == 1)
        {
            Quiet = 0;
            if (to == passed && (from & 7) != (to & 7)) { undo.Taken = At[to + back]; key ^= Keys[At[to + back] * 64 + to + back]; Clear(to + back); }
            if (m.Promotes != Man.None) man = man & 8 | (int)m.Promotes;
        }
        else if ((man & 7) == 6 && Math.Abs(to - from) == 2)
        {
            var (a, b) = to > from ? (from + 3, from + 1) : (from - 4, from - 1); int rook = At[a];
            Clear(a); Put(b, rook); key ^= Keys[rook * 64 + a] ^ Keys[rook * 64 + b];
        }
        Put(to, man); key ^= Keys[man * 64 + to];
        int rights = Rights & Keeps[from] & Keeps[to]; if (rights != Rights) { key ^= RightKeys[Rights] ^ RightKeys[rights]; Rights = rights; }
        if ((man & 7) == 1 && Math.Abs(to - from) == 16 && Passes(to + back, to, other)) { Passing = to + back; key ^= PassingKeys[Passing & 7]; }
        Side = other; Key = key;
    }

    internal void Unmake(Move m, in Undo undo)
    {
        Side ^= 1; int from = m.From, to = m.To, man = At[to], back = Side == 0 ? -8 : 8;
        Clear(to); if (m.Promotes != Man.None) man = man & 8 | 1;
        Put(from, man);
        if (undo.Taken != 0) Put((man & 7) == 1 && to == undo.Passing && (from & 7) != (to & 7) ? to + back : to, undo.Taken);
        if ((man & 7) == 6 && Math.Abs(to - from) == 2) { var (a, b) = to > from ? (from + 3, from + 1) : (from - 4, from - 1); int rook = At[b]; Clear(b); Put(a, rook); }
        (Key, Passing, Rights, Quiet) = (undo.Key, undo.Passing, undo.Rights, undo.Quiet); Number -= Side;
    }

    /// <summary>Lets the other side move, as if whoever moves had passed.</summary>
    internal void Pass(out Undo undo)
    {
        undo = new() { Key = Key, Passing = (sbyte)Passing, Quiet = Quiet }; Key ^= Moving; if (Passing >= 0) Key ^= PassingKeys[Passing & 7];
        Passing = -1; Side ^= 1; Quiet++;
    }
    internal void Unpass(in Undo undo) { (Key, Passing, Quiet) = (undo.Key, undo.Passing, undo.Quiet); Side ^= 1; }

    void Put(int square, int man) { ulong b = 1ul << square; int c = (man >> 3) * 7; At[square] = (byte)man; Men[c] |= b; Men[c + (man & 7)] |= b; }
    void Clear(int square) { ulong b = ~(1ul << square); int man = At[square], c = (man >> 3) * 7; At[square] = 0; Men[c] &= b; Men[c + (man & 7)] &= b; }

    // ---- who attacks what

    /// <summary>All men of this side that attack a square, when these squares are taken.</summary>
    internal ulong Attackers(int square, int by, ulong all)
    {
        int c = by * 7; ulong queen = Men[c + 5];
        return Pawns[(by ^ 1) * 64 + square] & Men[c + 1] | Knights[square] & Men[c + 2] | Kings[square] & Men[c + 6]
            | Slanted(square, all) & (Men[c + 3] | queen) | Straight(square, all) & (Men[c + 4] | queen);
    }
    /// <summary>How a bishop sees from here.</summary>
    internal static ulong Slanted(int s, ulong all) => Up(1, s, all) | Up(3, s, all) | Down(5, s, all) | Down(7, s, all);
    /// <summary>How a rook sees from here.</summary>
    internal static ulong Straight(int s, ulong all) => Up(0, s, all) | Up(2, s, all) | Down(4, s, all) | Down(6, s, all);
    // a ray goes to the first man in its way: the rest of it is what that man would see beyond itself
    static ulong Up(int way, int s, ulong all) { ulong ray = Rays[way * 64 + s], hit = ray & all; return hit == 0 ? ray : ray ^ Rays[way * 64 + BitOperations.TrailingZeroCount(hit)]; }
    static ulong Down(int way, int s, ulong all) { ulong ray = Rays[way * 64 + s], hit = ray & all; return hit == 0 ? ray : ray ^ Rays[way * 64 + 63 - BitOperations.LeadingZeroCount(hit)]; }

    /// <summary>Where a pawn takes: by side * 64 + square.</summary>
    internal static readonly ulong[] Pawns = new ulong[128];
    internal static readonly ulong[] Knights = new ulong[64], Kings = new ulong[64], Between = new ulong[4096], Line = new ulong[4096];
    // north, north-east, east, north-west (towards h8), then their opposites (towards a1)
    static readonly ulong[] Rays = new ulong[512];
    static readonly byte[] Keeps = new byte[64];
    static readonly ulong[] Keys = new ulong[16 * 64], RightKeys = new ulong[16], PassingKeys = new ulong[8];
    static readonly ulong Moving;

    static Position()
    {
        static ulong Bit(int f, int r) => f is >= 0 and < 8 && r is >= 0 and < 8 ? 1ul << r * 8 + f : 0;
        (int F, int R)[] ways = [(0, 1), (1, 1), (1, 0), (-1, 1), (0, -1), (-1, -1), (-1, 0), (1, -1)];
        for (int s = 0; s < 64; s++)
        {
            int f = s & 7, r = s / 8; Keeps[s] = 15;
            Pawns[s] = Bit(f - 1, r + 1) | Bit(f + 1, r + 1); Pawns[64 + s] = Bit(f - 1, r - 1) | Bit(f + 1, r - 1);
            foreach (int a in (int[])[-2, 2]) foreach (int b in (int[])[-1, 1]) Knights[s] |= Bit(f + a, r + b) | Bit(f + b, r + a);
            for (int w = 0; w < 8; w++)
            {
                var (x, y) = ways[w]; Kings[s] |= Bit(f + x, r + y); ulong ray = 0, both = 1ul << s;
                for (int i = 1; Bit(f + x * i, r + y * i) is > 0 and var b; i++) { Between[s * 64 + BitOperations.TrailingZeroCount(b)] = ray; ray |= b; }
                Rays[w * 64 + s] = ray;
                for (int i = -7; i < 8; i++) both |= Bit(f + x * i, r + y * i);
                for (ulong on = ray; on != 0; on &= on - 1) Line[s * 64 + BitOperations.TrailingZeroCount(on)] = both;
            }
        }
        Keeps[4] = 12; Keeps[7] = 14; Keeps[0] = 13; Keeps[60] = 3; Keeps[63] = 11; Keeps[56] = 7;
        ulong seed = 0x52696465724B696E;
        for (int i = 0; i < Keys.Length; i++) Keys[i] = Next(ref seed);
        for (int i = 1; i < 16; i++) RightKeys[i] = Next(ref seed);
        for (int i = 0; i < 8; i++) PassingKeys[i] = Next(ref seed);
        Moving = Next(ref seed);
    }
    /// <summary>Numbers that look like luck and are the same every time.</summary>
    internal static ulong Next(ref ulong seed)
    {
        ulong z = seed += 0x9E3779B97F4A7C15; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9; z = (z ^ z >> 27) * 0x94D049BB133111EB; return z ^ z >> 31;
    }

    /// <summary>The key worked out anew; the one that is carried along must be the same.</summary>
    internal ulong Fresh()
    {
        ulong key = RightKeys[Rights]; for (int s = 0; s < 64; s++) if (At[s] != 0) key ^= Keys[At[s] * 64 + s];
        if (Passing >= 0) key ^= PassingKeys[Passing & 7]; return Side == 1 ? key ^ Moving : key;
    }
}
