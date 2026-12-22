using System.Globalization;

namespace Rider.Rules;

/// <summary>The scroll somebody follows: the riddles by their ids, which one it is, and how much of it is done. Kinds 0 to 3, easy to elite.</summary>
public sealed record Scroll(int Kind, string[] Steps, int At = 0, int Count = 0);

/// <param name="Aim">Ride to a place, Hold a skill's way of riding, Kill somebody or Climb.</param>
/// <param name="Place">Where, a node of the world; nothing when it may be anywhere.</param>
/// <param name="From">The easiest kind of scroll it may stand in.</param>
/// <param name="Says">What the scroll says. It never says more than it must.</param>
public sealed record Riddle(string Id, Aim Aim, string What, int Count, string? Place, int From, string Says);

/// <summary>
/// The riddles that one world can ask, out of a text file (Content/clues). Whoever draws the world hands in its places; riddles about others are left out,
/// so one file serves every map.
/// </summary>
public sealed class Clues
{
    public readonly Dictionary<string, Riddle> All;
    public Clues(string text, IEnumerable<string> places)
    {
        var there = places.ToHashSet();
        All = Read(text).Where(r => r.Place == null || there.Contains(r.Place)).ToDictionary(r => r.Id);
        if (All.Values.Count(r => r.From == 0) < Most) throw new InvalidDataException($"Clue scrolls need {Most} easy riddles for this world, there are {All.Values.Count(r => r.From == 0)}");
    }

    public const int Most = 5, MostWords = 26;
    /// <summary>The kind of scroll that a foe of this level carries.</summary>
    public static int Kind(int level) => level < 20 ? 0 : level < 43 ? 1 : level < 65 ? 2 : 3;

    /// <summary>"id aim what [count] [at place] [from kind]", and the riddle in the next line, indented.</summary>
    public static List<Riddle> Read(string text)
    {
        List<Riddle> all = []; Riddle? open = null; int at = 0;
        Exception Bad(string why) => new InvalidDataException($"Clues, line {at}: {why}");
        foreach (string raw in text.Split('\n'))
        {
            at++;
            string s = raw.Trim();
            if (s.Length == 0 || s[0] == '#') continue;
            if (char.IsWhiteSpace(raw[0]))
            {
                if (open == null) throw Bad("a riddle's words before the riddle");
                if (s.Split(' ').Length > MostWords) throw Bad($"more than {MostWords} words");
                all.Add(open with { Says = s }); open = null;
                continue;
            }
            if (open != null) throw Bad(open.Id + " says nothing");
            var w = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            string? After(string key) { int i = w.IndexOf(key); if (i < 0) return null; if (i + 1 >= w.Count) throw Bad("nothing after " + key); string v = w[i + 1]; w.RemoveRange(i, 2); return v; }
            int Number(string n) => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : throw Bad("not a number: " + n);
            string? place = After("at"); int from = After("from") is { } f ? Number(f) : 0;
            if (w.Count is < 3 or > 4 || !Enum.TryParse(w[1], true, out Aim aim)) throw Bad("id aim what [count] [at place] [from kind]");
            int count = w.Count > 3 ? Number(w[3]) : 1;
            switch (aim)
            {
                case Aim.Ride: place = w[2]; break;
                case Aim.Kill: if (!Foes.Knows(w[2])) throw Bad("no such foe: " + w[2]); break;
                case Aim.Climb: break;
                // only work that needs nothing brought along
                case Aim.Hold: if (!Enum.TryParse(w[2], out Skill skill) || !Jobs.List.Any(j => j.Skill == skill && j.Level == 1 && j.In.Length == 0)) throw Bad("not to be done with empty hands: " + w[2]); break;
                default: throw Bad("a scroll never asks for " + aim);
            }
            if (all.Any(r => r.Id == w[0])) throw Bad("there twice: " + w[0]);
            open = new(w[0], aim, w[2], count, place, from, "");
        }
        if (open != null) throw Bad(open.Id + " says nothing");
        return all;
    }

    /// <summary>Riddles for a new scroll, all different and all to be done by this rider as they are now.</summary>
    public Scroll Write(int kind, Hero h, Func<float> roll)
    {
        var fit = All.Values.Where(r => r.From <= kind && (r.Aim != Aim.Kill || Foes.Of(r.What) is { } f && h.Seals >= f.Needs && f.Level <= h.Best + 3)).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        int n = Math.Min(Most, 3 + (int)(roll() * 2) + kind / 2);
        var steps = new string[n];
        for (int i = 0; i < n; i++) { var r = fit[(int)(roll() * fit.Count) % fit.Count]; steps[i] = r.Id; fit.Remove(r); }
        return new(kind, steps);
    }

    public static readonly string[][] Looks = [["hat_cone", "bell_goat", "flag_white"], ["hat_shower", "bell_duck", "cape_curtain"], ["hat_colander", "flag_pants", "bell_church"], ["cape_carpet", "hat_crown", "flag_finish"]];
    /// <summary>One casket in this many holds something to be seen in.</summary>
    public const int LookIn = 5;

    /// <summary>What is in the casket: coins, two or three useful things of the kind's own metals, and sometimes something nobody needs and everybody wants.</summary>
    public static List<(string Item, int Count)> Casket(int kind, Func<float> roll)
    {
        int t = Math.Min(7, kind * 2 + (int)(roll() * 2)); string n = t.ToString();
        int worth = Items.Of("ore" + n).Value;
        List<(string, int)> got = [("coins", (int)(worth * (15 + 25 * roll())))];
        (string, int)[] table = [("bar" + n, 6), ("log" + n, 14), ("rune" + n, 60), ("herb" + n, 5), ("potion" + n, 2), ("dish" + n, 8), ("arrow" + n, 100), ("hide" + n, 10), ("essence", 60), (t < 4 ? "big_bones" : "dragon_bones", 5)];
        for (int i = 0; i < 2 + kind / 2; i++) got.Add(table[(int)(roll() * table.Length) % table.Length]);
        if (roll() < 1f / LookIn) got.Add((Looks[kind][(int)(roll() * 3) % 3], 1));
        return got;
    }
}
