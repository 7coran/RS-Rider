namespace Rider.Rules;

/// <param name="Place">A node of the world, "town", "wild", or nothing for anywhere.</param>
/// <param name="Back">Only for somebody whose legs have just stood still.</param>
public sealed record Passer(string Place, bool Back, Line Line);

/// <summary>What people say to somebody who rides past (Content/lines/passers.txt). Never anything that matters, never while anybody else talks, and the same line only once in a long while.</summary>
public sealed class Passers
{
    public readonly Passer[] All;
    /// <summary>Seconds between two of them, and how long legs must stand still before the city holds it against them.</summary>
    public const float Every = 75, Still = 20;
    float _wait = 25, _still; readonly Queue<Passer> _said = [];

    public Passers(string text) => All = Read(text);

    /// <summary>"# at PLACE" and "# back" open a part, "# anywhere" closes it; lines are written as in a quest.</summary>
    static Passer[] Read(string text)
    {
        List<Passer> all = []; string place = ""; bool back = false; int at = 0;
        Exception Bad(string why) => new InvalidDataException($"passers, line {at}: {why}");
        foreach (string raw in text.Split('\n'))
        {
            at++; string s = raw.Trim();
            if (s.Length == 0) continue;
            if (s[0] == '#') { if (s.StartsWith("# at ")) (place, back) = (s[5..].Trim(), false); else if (s == "# back") (place, back) = ("", true); else if (s == "# anywhere") (place, back) = ("", false); continue; }
            var (when, rest) = Hearsay.Condition(s); int colon = rest.IndexOf(": ", StringComparison.Ordinal);
            if (colon < 1) throw Bad("a line needs somebody who says it");
            var line = new Line(rest[..colon], rest[(colon + 2)..].Trim(), when);
            if (line.Says.Split(' ').Length > QuestText.MostWords) throw Bad($"more than {QuestText.MostWords} words");
            if (Hearsay.Wrong(line) is { } wrong) throw Bad(wrong);
            all.Add(new(place, back, line));
        }
        return [.. all];
    }

    /// <summary>A line for now, or nothing. To be asked every moment, also while the legs stand still.</summary>
    /// <param name="quiet">Nobody else talks and nothing is being fought or fled.</param>
    public Line? Step(float dt, bool moving, bool quiet, string here, bool wild, Hearsay told, Func<float> roll)
    {
        if (!moving) { _still += dt; return null; }
        bool back = _still >= Still; told.Pause = (int)_still;
        _wait -= dt;
        if (!quiet || !back && _wait > 0) { if (!back) _still = 0; return null; }
        _still = 0; _wait = Every * (0.7f + 0.6f * roll());
        bool Fits(Passer p) => p.Back == back && (p.Place == "" || p.Place == here || p.Place == (wild ? "wild" : "town")) && !_said.Contains(p) && told.Is(p.Line.When);
        var fit = All.Where(Fits).ToList();
        if (fit.Count == 0) return null;
        // what belongs to this very place, or to this very rider, is worth more than small talk
        var close = fit.Where(p => p.Place == here && here != "" || p.Line.When != "").ToList();
        if (close.Count > 0 && roll() < 0.6f) fit = close;
        var pick = fit[(int)(roll() * fit.Count) % fit.Count];
        _said.Enqueue(pick); while (_said.Count > All.Length / 2) _said.Dequeue();
        return told.Say([pick.Line]).First();
    }
}
