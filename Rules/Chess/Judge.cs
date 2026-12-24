using System.Numerics;
namespace Rider.Rules.Chess;

/// <summary>
/// What a position is worth, in hundredths of a pawn: men, where they stand, how freely they move, pawns, and the safety of kings. Every number is worked out twice, for the middle
/// of the game and for its end, and mixed by what is left on the board. All of it was made up for this game.
/// </summary>
sealed class Judge
{
    static readonly int[] s_early = [0, 90, 325, 338, 480, 990, 0], s_late = [0, 112, 305, 325, 530, 970, 0], s_weight = [0, 0, 1, 1, 2, 4, 0];
    /// <summary>What a man costs in an exchange.</summary>
    internal static readonly int[] Worth = [0, 100, 325, 335, 500, 980, 10000];
    // by colour * 7 + man, then square: the man's own value is in it
    static readonly short[] s_placeEarly = new short[14 * 64], s_placeLate = new short[14 * 64];
    static readonly ulong[] s_ahead = new ulong[128], s_beside = new ulong[8], s_shelter = new ulong[128];
    const ulong FileA = 0x0101010101010101;

    static Judge()
    {
        static int By(int off, int a, int b, int c, int d) => off switch { 0 => a, 1 => b, 2 => c, _ => d };
        int[] march = [0, 0, 4, 12, 28, 52, 85, 0];
        for (int s = 0; s < 64; s++)
        {
            int f = s & 7, r = s / 8, off = Math.Max(Math.Abs(2 * f - 7), Math.Abs(2 * r - 7)) / 2, wide = Math.Abs(2 * f - 7) / 2;     // off the middle: 0 to 3
            for (int m = 1; m < 7; m++)
            {
                (int early, int late) = (Man)m switch
                {
                    Man.Pawn => (r * 3 + (wide == 0 ? r switch { 1 => -14, 2 => 2, 3 => 20, 4 => 24, _ => 14 } : wide == 1 ? r is 3 or 4 ? 10 : 0 : wide == 3 ? -7 : 0), march[r]),
                    Man.Knight => (By(off, 20, 12, -4, -26) - (r == 0 ? 12 : 0) + (r is 4 or 5 ? 8 : 0), By(off, 14, 7, -6, -24)),
                    Man.Bishop => (By(off, 12, 9, 4, -6) - (r == 0 ? 12 : 0) + (f == r || f + r == 7 ? 6 : 0), By(off, 8, 5, 0, -6)),
                    Man.Rook => (r == 6 ? 18 : r == 0 ? 4 - wide * 2 : 0, r == 6 ? 14 : r > 6 ? 8 : 0),
                    Man.Queen => (r == 0 ? 0 : By(off, 2, 2, 0, -5), By(off, 14, 8, 0, -12)),
                    _ => (r == 0 ? By(wide, -14, -6, 26, 22) : -18 * r - 8, By(off, 26, 16, 0, -24)),
                };
                s_placeEarly[m * 64 + s] = s_placeEarly[(7 + m) * 64 + (s ^ 56)] = (short)(s_early[m] + early); s_placeLate[m * 64 + s] = s_placeLate[(7 + m) * 64 + (s ^ 56)] = (short)(s_late[m] + late);
            }
            ulong files = Files(f); s_beside[f] = files & ~(FileA << f);
            for (int i = r + 1; i < 8; i++) s_ahead[s] |= files & 0xFFul << i * 8; for (int i = r - 1; i >= 0; i--) s_ahead[64 + s] |= files & 0xFFul << i * 8;
            for (int i = 1; i < 3; i++) { if (r + i < 8) s_shelter[s] |= files & 0xFFul << (r + i) * 8; if (r - i >= 0) s_shelter[64 + s] |= files & 0xFFul << (r - i) * 8; }
        }
    }
    static ulong Files(int f) => FileA << f | (f > 0 ? FileA << f - 1 : 0) | (f < 7 ? FileA << f + 1 : 0);

    // whoever thinks, and what they love; the other side is always judged soberly
    int _me; float _queen, _storm, _trade; int _luck; ulong _seed; bool _loves;
    public void Is(int me, Manner m, ulong seed) { (_me, _queen, _storm, _trade, _luck, _seed) = (me, m.Queen, m.Storm, m.Trade, m.Plain ? 0 : m.Luck, seed); _loves = _queen != 0 || _storm != 0 || _trade != 0; }

    /// <summary>For whoever moves.</summary>
    public int Of(Position p)
    {
        int early = 0, late = 0, left = 0, sign = 1; ulong all = p.All; Span<int> men = stackalloc int[2];
        for (int side = 0; side < 2; side++, sign = -1)
        {
            int us = side * 7, them = 7 - us, e = 0, l = 0, king = p.King(side ^ 1), hits = 0, hitters = 0, worth = 0;
            ulong own = p.Men[us], pawns = p.Men[us + 1], foes = p.Men[them + 1], zone = Position.Kings[king] | 1ul << king;
            ulong covered = side == 0 ? (foes & ~FileA) >> 9 | (foes & ~(FileA << 7)) >> 7 : (foes & ~FileA) << 7 | (foes & ~(FileA << 7)) << 9, free = ~own & ~covered;
            for (int m = 1; m < 7; m++)
                for (ulong some = p.Men[us + m]; some != 0; some &= some - 1)
                {
                    int s = BitOperations.TrailingZeroCount(some), f = s & 7; e += s_placeEarly[(us + m) * 64 + s]; l += s_placeLate[(us + m) * 64 + s]; left += s_weight[m]; worth += s_early[m]; ulong sees;
                    switch (m)
                    {
                        case 1:
                            if ((s_beside[f] & pawns) == 0) { e -= 10; l -= 12; }
                            ulong ahead = s_ahead[side * 64 + s];
                            if ((ahead & FileA << f & pawns) != 0) { e -= 8; l -= 18; }
                            else if ((ahead & foes) == 0)
                            {
                                int r = side == 0 ? s / 8 : 7 - s / 8, stop = side == 0 ? s + 8 : s - 8; e += r * r * 2; l += r * r * 4;
                                if ((all >> stop & 1) != 0) l -= r * r * 2;
                                // whoever has the nearer king has the pawn
                                l += (Far(stop, p.King(side ^ 1)) * 2 - Far(stop, p.King(side))) * Math.Max(0, r - 2);
                            }
                            break;
                        case 2: sees = Position.Knights[s]; Count(sees, 2, BitOperations.PopCount(sees & free) * 4 - 16, ref e, ref l); break;
                        case 3: sees = Position.Slanted(s, all ^ p.Men[us + 5]); Count(sees, 2, BitOperations.PopCount(sees & free) * 4 - 24, ref e, ref l); break;
                        case 4:
                            sees = Position.Straight(s, all ^ p.Men[us + 4] ^ p.Men[us + 5]); int runs = BitOperations.PopCount(sees & free); Count(sees, 3, runs * 2 - 14, ref e, ref l); l += runs * 2 - 14;
                            if ((pawns & FileA << f) == 0) { e += (foes & FileA << f) == 0 ? 24 : 12; l += 8; }
                            break;
                        case 5: sees = Position.Slanted(s, all) | Position.Straight(s, all); Count(sees, 4, BitOperations.PopCount(sees & free) - 13, ref e, ref l); break;
                    }
                    void Count(ulong sees, int weight, int moves, ref int e, ref int l) { e += moves; l += moves; int n = BitOperations.PopCount(sees & zone); if (n > 0) { hits += n * weight; hitters++; } }
                }
            if (BitOperations.PopCount(p.Men[us + 3]) > 1) { e += 28; l += 42; }
            // the other king: who comes near him, and who stands before him
            int danger = hitters < 2 ? hits : Math.Min(hits * hits / 3 + hits * 2, 320); if (p.Men[us + 5] == 0) danger /= 3;
            int bare = 3 - Math.Min(3, BitOperations.PopCount(s_shelter[(side ^ 1) * 64 + king] & foes)); danger += bare * 13; e += danger;
            men[side] = worth;
            if (_loves && side == _me) Love(p, side, king, danger, ref e, ref l);
            early += sign * e; late += sign * l;
        }
        left = Math.Min(left, 24); int score = (early * left + late * (24 - left)) / 24;
        // a lead without pawns that can't win counts for little, and a bare king is driven to the edge
        int ahead2 = score > 0 ? 0 : 1, a = ahead2 * 7, b = 7 - a;
        if (p.Men[a + 1] == 0 && men[ahead2] - men[ahead2 ^ 1] < 400 && score != 0) score /= 8;
        else if (men[ahead2 ^ 1] == 0 && men[ahead2] >= 480)
        {
            int k = p.King(ahead2 ^ 1), edge = Math.Abs(2 * (k & 7) - 7) + Math.Abs(2 * (k / 8) - 7); int own = p.King(ahead2), apart = Math.Abs((k & 7) - (own & 7)) + Math.Abs(k / 8 - own / 8);
            score += (ahead2 == 0 ? 1 : -1) * (edge * 12 - apart * 9);
        }
        if (_trade != 0 && Math.Abs(men[0] - men[1]) > 80) { int lead = men[_me] - men[_me ^ 1]; score += (_me == 0 ? 1 : -1) * (int)(_trade * Math.Sign(lead) * (7800 - men[0] - men[1]) / 40); }
        if (p.Quiet > 20) score = score * (120 - Math.Min(100, p.Quiet)) / 100;       // a lead that doesn't move is melting
        if (_luck > 0) { ulong h = p.Key ^ _seed; score += (int)(Position.Next(ref h) % (ulong)(2 * _luck + 1)) - _luck; }
        return (p.Side == 0 ? score : -score) + 8;
    }

    void Love(Position p, int side, int king, int danger, ref int e, ref int l)
    {
        int us = side * 7;
        if (_queen != 0)
        {
            ulong queen = p.Men[us + 5]; if (queen == 0) return; int q = BitOperations.TrailingZeroCount(queen), r = side == 0 ? q / 8 : 7 - q / 8; ulong sees = Position.Slanted(q, p.All) | Position.Straight(q, p.All);
            int love = 420 + (r > 0 ? 70 + 12 * Math.Min(r, 5) : 0) + BitOperations.PopCount(sees & ~p.Men[us]) * 5; e += (int)(_queen * love); l += (int)(_queen * love);
            // the others don't get out of bed for her
            for (int m = 2; m < 4; m++) for (ulong some = p.Men[us + m]; some != 0; some &= some - 1) { int s = BitOperations.TrailingZeroCount(some); e -= (int)(_queen * (s_placeEarly[(us + m) * 64 + s] - s_early[m] + 20)); }
        }
        if (_storm != 0)
        {
            int near = 0; for (int m = 1; m < 6; m++) for (ulong some = p.Men[us + m]; some != 0; some &= some - 1) { int s = BitOperations.TrailingZeroCount(some), way = Math.Max(Math.Abs((s & 7) - (king & 7)), Math.Abs(s / 8 - king / 8)); near += (7 - way) * (m == 1 ? 3 : 7); }
            e += (int)(_storm * (danger * 1.5f + near)); l += (int)(_storm * near * 0.5f);
        }
    }
    static int Far(int a, int b) => Math.Max(Math.Abs((a & 7) - (b & 7)), Math.Abs(a / 8 - b / 8));

    /// <summary>What an exchange on the square of this move ends with for whoever begins it, when both always take with their cheapest man and stop when it hurts.</summary>
    public static int Exchange(Position p, Move m)
    {
        Span<int> gain = stackalloc int[34]; int to = m.To, n = 0, side = p.Side, man = p.At[m.From] & 7; ulong all = p.All & ~(1ul << m.From);
        gain[0] = Worth[p.At[to] & 7]; if (gain[0] == 0 && p.Takes(m)) { gain[0] = Worth[1]; all &= ~(1ul << (m.From / 8 * 8 + (to & 7))); }
        if (m.Promotes != Man.None) { gain[0] += Worth[(int)m.Promotes] - Worth[1]; man = (int)m.Promotes; }
        while (true)
        {
            side ^= 1; ulong by = p.Attackers(to, side, all) & all; if (by == 0) break;
            int next = 1; while ((by & p.Men[side * 7 + next]) == 0) next++;
            if (next == 6 && (p.Attackers(to, side ^ 1, all) & all) != 0) break;
            gain[++n] = Worth[man] - gain[n - 1]; man = next; ulong first = by & p.Men[side * 7 + next]; all &= ~(first & (0 - first));
            if (n > 31) break;
        }
        for (; n > 0; n--) gain[n - 1] = Math.Min(gain[n - 1], -gain[n]);
        return gain[0];
    }
}
