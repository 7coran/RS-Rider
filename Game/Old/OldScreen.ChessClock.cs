using Rider.Rules;
using Rider.Rules.Chess;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>Chess without hands: a spoken move is made at once, the other one's are said aloud, and the next game begins by itself.</summary>
    public bool ChessHands { get; set; } /// <summary>The other one's moves are said aloud in any game.</summary>
    public bool ChessAloud { get; set; } /// <summary>Three seconds back for every move of a fast game.</summary>
    public bool ChessVoiceTime { get; set; }
}

/// <summary>Fast games on the board: who has how much time left, how many minutes the next one gets, and what makes them playable without hands.</summary>
sealed partial class OldScreen
{
    bool _chessFast, _chessWent;

    /// <summary>Before the board's own step.</summary>
    void ChessTimes() => (T.HandsFree, T.Bonus) = (_wants.ChessHands, _wants.ChessVoiceTime ? ChessTable.VoiceTime : 0);
    /// <summary>After it: a game that began by itself, or by a word, finds the men and not the buttons of the last one.</summary>
    void ChessBegan() { if (T.Going && !_chessWent && _chessMenu) { _chessMenu = false; D.Forget(); } _chessWent = T.Going; if (!_chessList) _chessFast = false; }

    /// <summary>Opens the choice of minutes; whoever takes one is asked who to play.</summary>
    void ChessMinutesPage() { (_chessList, _chessFast, _chessMenu) = (true, true, false); D.Forget(); }
    /// <summary>The same from anywhere: a word that was spoken, or a button.</summary>
    public void ChessFast() { if (!ChessWanted) Chess(); ChessMinutesPage(); }
    /// <summary>One, two, three or five minutes, in rows that can be hit from a bike.</summary>
    void ChessMinutes(int x)
    {
        int head = 14 * Big2 + 16, foot = 26 * Big2 + 12, rows = ChessClock.Fast.Length, line = Math.Min((Tall - head - foot) / rows, 200), top = head + (Tall - head - foot - rows * line) / 2; D.Middle(D.Bold, "How long for all your moves?", x, 9, ChessW, Tint.Orange, true, Big2);
        for (int i = 0; i < rows; i++)
        {
            int m = ChessClock.Fast[i], y = top + i * line, h = line - 5, big = h >= 110 ? 5 : h >= 70 ? 3 : 2, mid = y + h / 2; bool on = D.Place(x + 10, y, ChessW - 20, h, new Option("Play", m == 1 ? "for one minute each" : $"for {m} minutes each", () => { T.Minutes = m; _chessFast = false; D.Forget(); })); if (m == (T.Minutes > 0 ? T.Minutes : 5)) D.Prefer2(x + 10, y, ChessW - 20, h);
            D.Raised(x + 10, y, ChessW - 20, h, on); string n = m.ToString(); D.Text(D.Bold, n, x + 34, mid - 7 * big, on ? Tint.White : Tint.Yellow, true, big); int tx = x + 34 + D.Bold.Wide("5") * big + 24;
            D.Text(D.Bold, m == 1 ? "minute" : "minutes", tx, mid - 14 * Big2, on ? Tint.White : Tint.Orange, true, Big2); D.Text(D.Plain, m switch { 1 => "Hardly time to be wrong.", 2 => "Quick, with a thought or two.", 3 => "Quick, and still chess.", _ => "The best one to begin with." }, tx, mid + 2, 0xE0D4B4, true, Big2);
        }
        var about = D.Plain.Break(T.Bonus > 0 ? "You get 3 seconds back for every move." : "By voice? Voice time in the options gives you 3 seconds a move.", (ChessW - 28) / Big2); for (int k = 0; k < Math.Min(2, about.Count); k++) D.Middle(D.Plain, about[k], x, Tall - foot + 4 + k * 13 * Big2, ChessW, 0xC8C0B0, true, Big2);
        bool shut = D.Place(W - 31, 9, 21, 21, new Option("Close", "", Shut)); C.Mid(Art[shut ? "close_lit" : "close"], W - 31, 9, 21, 21);
    }

    /// <summary>One side's clock, its right edge at x. Yellow while it runs, red when it is nearly out.</summary>
    /// <returns>How wide it is, with the gap beside it; nothing in a game without one.</returns>
    int ChessTime(bool rider, int right, int y, int high)
    {
        if (T.Timed == 0) return 0; double left = T.Clock(rider); bool turn = T.Going && T.Match.Now.WhiteMoves == (rider ? T.White : !T.White), low = left < 10; string says = ChessClock.Says(left);
        // theirs leaves room for a long name
        int big = Math.Clamp((high - 4) / 14, 1, rider ? 4 : 3), w = D.Bold.Wide(low ? "0:00.0" : "0:00") * big + 8 * Big2, h = 14 * big + 4, x = right - w; y += (high - h) / 2;
        C.Fill(x, y, w, h, 0x14100A, 235); int edge = low && turn ? 0xE03020 : turn ? Tint.Yellow : 0x6E5A3A; for (int k = 0; k < (turn ? Big2 + 1 : 1); k++) C.Edge(x + k, y + k, w - 2 * k, h - 2 * k, edge);
        D.Middle(D.Bold, says, x, y + 1, w, left <= 0 || low && turn && (int)(_clock * 2) % 2 == 0 ? 0xFF5040 : turn ? Tint.Yellow : 0xB0A890, true, big); return w + 8;
    }

    void ChessClockOptions(int x)
    {
        int at = Array.IndexOf(ChessClock.Fast, T.Minutes) + 1; Pick(x, "Minutes a side", "From the next game on. The clock waits while you fight, answer or pause.", ["Off", .. ChessClock.Fast.Select(m => m.ToString())], at, 76, i => T.Minutes = i == 0 ? 0 : ChessClock.Fast[i - 1]);
        Tick(x, "Voice time", "In a game with a clock you get 3 seconds back for every move, because saying one takes longer.", _wants.ChessVoiceTime, () => _wants.ChessVoiceTime = !_wants.ChessVoiceTime);
        Tick(x, "Say moves aloud", "A calm voice tells you what the other one played. Hands-free does that anyway.", _wants.ChessAloud, () => _wants.ChessAloud = !_wants.ChessAloud);
        Tick(x, "Hands-free", "What you say is played at once, moves are said aloud, and the next game begins by itself.", _wants.ChessHands, () => _wants.ChessHands = !_wants.ChessHands);
    }
}
