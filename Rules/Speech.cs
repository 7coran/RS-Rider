using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rider.Rules;

/// <summary>Which sound file holds a spoken line. The files are made ahead by tools/voices, which does the same sum in lines.py: a line that has been rewritten has no file, and is only read.</summary>
public static partial class Speech
{
    /// <summary>Whoever speaks for the rider.</summary>
    public const string HisYou = "You/m", HerYou = "You/f";

    /// <summary>FNV-1a over who and what. Ends in a letter, since the sound engine takes a last digit for one take of several.</summary>
    public static string Name(string who, string says)
    {
        ulong h = 14695981039346656037;
        foreach (byte b in Encoding.UTF8.GetBytes($"{who}|{says}")) h = (h ^ b) * 1099511628211;
        return h.ToString("x16", CultureInfo.InvariantCulture) + "v";
    }

    [GeneratedRegex(@"\{(gap|away)\}")] private static partial Regex Days();
    /// <summary>A line's words as they were recorded: days are filled in, since each number has its own file; every other hole stays, those lines are spoken without their number.</summary>
    public static string Words(string says, Func<string, string> fill) => says.Contains('{') ? Days().Replace(says, m => fill(m.Value)) : says;
}
