using System.Globalization;
using System.Numerics;
namespace Rider.Rules.Chess;

/// <summary>
/// Two clocks for one game, in seconds. Whoever owns the game says whose clock runs and for how long, so nothing here looks at the time of day: a pause, a fight or a slow computer
/// costs nobody a second.
/// </summary>
public sealed class ChessClock
{
    /// <summary>What a fast game may begin with, in minutes.</summary>
    public static readonly int[] Fast = [1, 2, 3, 5];
    /// <summary>The longest stretch that counts at once. A picture that took longer was the computer's fault.</summary>
    public const double Most = 0.1;

    public int Minutes { get; } public double Rider { get; private set; } public double Other { get; private set; }
    public ChessClock(int minutes) : this(minutes, minutes * 60, minutes * 60) { }
    public ChessClock(int minutes, double rider, double other) => (Minutes, Rider, Other) = (minutes, rider, other);

    public double Left(bool rider) => rider ? Rider : Other;
    /// <summary>One of them runs. True when it has just run out.</summary>
    public bool Run(bool rider, double seconds)
    {
        double left = Left(rider); if (left <= 0 || !(seconds > 0)) return false; left = Math.Max(0, left - Math.Min(seconds, Most)); if (rider) Rider = left; else Other = left; return left <= 0;
    }
    /// <summary>Seconds given to the rider for a move that was made: speaking takes longer than a hand does.</summary>
    public void Give(double seconds) { if (Rider > 0) Rider += seconds; }

    public string Text() => string.Create(CultureInfo.InvariantCulture, $"{Minutes} {Rider:0.0} {Other:0.0}");
    /// <summary>Reads such a line; null when it is damaged or there is no clock.</summary>
    public static ChessClock? Read(string text)
    {
        string[] p = text.Split(' ', StringSplitOptions.RemoveEmptyEntries); const NumberStyles any = NumberStyles.Float;
        return p.Length == 3 && int.TryParse(p[0], out int m) && m is > 0 and <= 180 && double.TryParse(p[1], any, CultureInfo.InvariantCulture, out double a) && double.TryParse(p[2], any, CultureInfo.InvariantCulture, out double b) && a is >= 0 and < 36000 && b is >= 0 and < 36000 ? new(m, a, b) : null;
    }
    /// <summary>As it stands on the board: 2:05, and with tenths in the last ten seconds. A clock that still runs never shows nothing.</summary>
    public static string Says(double left) => left <= 0 ? "0:00" : left < 9.95 ? string.Create(CultureInfo.InvariantCulture, $"0:0{Math.Max(0.1, Math.Floor(left * 10) / 10):0.0}") : $"{(int)Math.Ceiling(left - 0.05) / 60}:{(int)Math.Ceiling(left - 0.05) % 60:00}";

    /// <summary>Whether this side could still give mate if the other one helped. Whoever runs out of time against somebody who couldn't has a draw.</summary>
    public static bool CanMate(Position p, bool white)
    {
        int me = white ? 0 : 7, they = 7 - me; if ((p.Men[me + 1] | p.Men[me + 4] | p.Men[me + 5]) != 0) return true;
        ulong knights = p.Men[me + 2], bishops = p.Men[me + 3]; const ulong dark = 0xAA55AA55AA55AA55;
        if (knights != 0) return BitOperations.PopCount(knights) + BitOperations.PopCount(bishops) > 1 || (p.Men[they + 1] | p.Men[they + 2] | p.Men[they + 3] | p.Men[they + 4]) != 0;
        if (bishops == 0) return false;
        // bishops of one colour of square need something of the other one's in the king's way
        ulong all = bishops | p.Men[they + 3]; return (all & dark) != 0 && (all & ~dark) != 0 || (p.Men[they + 1] | p.Men[they + 2]) != 0;
    }

    // ---- how the people of Varrock bear it

    /// <summary>How flustered somebody is, 0 to 1: the shorter the game and the emptier their clock, the more. The weaker they are the worse they take it; the duck doesn't notice.</summary>
    public static float Fluster(int level, int minutes, double left)
    {
        float game = minutes switch { <= 1 => 0.5f, 2 => 0.38f, 3 => 0.3f, <= 5 => 0.2f, _ => 0.1f }, low = 1 - (float)Math.Clamp(left / (12 + 6 * minutes), 0, 1);
        return Math.Clamp((game + low * 0.6f) * Math.Clamp((Players.All.Length - level) / (Players.All.Length - 1f) + 0.12f * MathF.Sign(Players.All.Length - level), 0, 1), 0, 1);
    }
    /// <summary>The same person in a hurry: they look at less, overlook more and slip more often. Nobody becomes better by it.</summary>
    public static Manner Hurried(Manner m, float fluster) => fluster <= 0 ? m : m with
    {
        Nodes = m.Plain ? m.Nodes : (int)(m.Nodes * (1 - 0.6f * fluster)), Blind = m.Plain ? Math.Min(0.9f, m.Blind + 0.22f * fluster) : m.Blind, Luck = m.Luck + (int)(70 * fluster),
        Slips = m.Slips + 0.07f * fluster, SlipsLate = m.SlipsLate + 0.1f * fluster,
    };
    /// <summary>For how many seconds they think about a move, of what is left. Known openings and single answers go quickly; chance is 0 to 1. Weaker people spend their time badly: too much early on, and then it is short.</summary>
    public static double Takes(int level, int minutes, double left, int move, int choices, double chance)
    {
        double share = left / (level >= 6 ? 34 : level >= 3 ? 30 : 27), takes = share * (0.45 + 1.25 * chance * chance); if (move < 6) takes *= 0.5; if (choices == 1) takes = Math.Min(takes, 0.6);
        // with nothing left it is a matter of hands
        return Math.Clamp(takes, 0.45 + 0.25 * chance, 9);
    }
}
