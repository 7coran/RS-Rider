using System.Text.RegularExpressions;

namespace Sapien.Interface;

/// <summary>
/// The style sheets: which lines go for which box. Selectors are classes only, with ' ' (somewhere inside) and '>' (directly inside),
/// and ":root" for names every sheet can use. A later line wins over an earlier one unless the earlier names more classes.
/// </summary>
sealed class Sheets
{
    sealed class Rule
    {
        public string[][] Parts = [];       // the box itself last
        public bool[] Direct = [];          // Direct[i]: part i holds part i + 1 directly
        public (string name, string value)[] Lines = [];
        public int Weight, Number;
        public uint Sheet;                  // the sheet it stands in, as a bit
    }

    readonly Dictionary<string, List<Rule>> _rules = [];
    readonly Dictionary<(Look above, ulong rules, bool words), Look> _known = [];
    readonly List<Rule> _found = [];
    readonly Dictionary<string, string> _roots = [];
    readonly HashSet<string> _reach = [];
    readonly List<string> _names = [];
    int _count;

    /// <summary>Whether a class says something about boxes inside the one that wears it.</summary>
    public bool Reaches(string c) => _reach.Contains(c);

    public Look Ground = Look.Bare;
    /// <summary>Different looks worked out so far.</summary>
    public int Looks => _known.Count;

    /// <summary>The bits of these sheets, and of Skin and Kit, which every screen uses.</summary>
    public uint Bits(params ReadOnlySpan<string> names)
    {
        uint bits = 1u << _names.IndexOf("Skin") | 1u << _names.IndexOf("Kit");
        foreach (string n in names) bits |= _names.IndexOf(n) is var i and >= 0 ? 1u << i : throw new ArgumentException("There is no sheet " + n);
        return bits;
    }

    public void Read(string name, string text)
    {
        _names.Add(name);
        uint sheet = 1u << _names.Count - 1;
        text = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
        foreach (Match m in Regex.Matches(text, @"([^{}]+)\{([^{}]*)\}"))
        {
            var lines = Look.Split(m.Groups[2].Value, ';').Select(l => { int c = l.IndexOf(':'); return (l[..c].Trim(), l[(c + 1)..].Trim()); }).ToArray();
            foreach (string one in m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries))
            {
                if (one == ":root") { foreach (var (n, v) in lines) _roots[n] = v; continue; }
                var words = one.Replace(">", " > ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var parts = new List<string[]>(); var direct = new List<bool>();
                foreach (string w in words)
                    if (w == ">") direct[^1] = true;
                    else { if (w[0] != '.') throw new FormatException("Only classes can be named: " + one); parts.Add(w[1..].Split('.').Select(string.Intern).ToArray()); direct.Add(false); }
                var r = new Rule { Parts = [.. parts], Direct = [.. direct], Lines = lines, Weight = parts.Sum(p => p.Length), Number = _count++, Sheet = sheet };
                foreach (var p in r.Parts[..^1]) _reach.UnionWith(p);
                string key = r.Parts[^1][0];
                if (!_rules.TryGetValue(key, out var list)) _rules[key] = list = [];
                list.Add(r);
            }
        }
        _known.Clear();
        Ground = new Look { Names = _roots };
    }

    static bool Wears(Element e, string[] all) { foreach (string c in all) if (!e.Has(c)) return false; return true; }

    static bool Fits(Rule r, Element e)
    {
        if (!Wears(e, r.Parts[^1])) return false;
        return Up(r, r.Parts.Length - 2, e.Parent);
        static bool Up(Rule r, int i, Element? e)
        {
            if (i < 0) return true;
            if (r.Direct[i]) return e != null && Wears(e, r.Parts[i]) && Up(r, i - 1, e.Parent);
            for (; e != null; e = e.Parent) if (Wears(e, r.Parts[i]) && Up(r, i - 1, e.Parent)) return true;
            return false;
        }
    }

    /// <summary>The look of a box whose parent's look is known.</summary>
    public Look Of(Element e, Look above)
    {
        uint sheets = e.Root!.Sheets;
        _found.Clear();
        foreach (string c in e.Classes)
            if (_rules.TryGetValue(c, out var list))
                foreach (var r in list) if ((r.Sheet & sheets) != 0 && Fits(r, e)) _found.Add(r);
        // few enough for the plainest sort
        for (int i = 1; i < _found.Count; i++)
            for (int k = i; k > 0 && (_found[k].Weight, _found[k].Number).CompareTo((_found[k - 1].Weight, _found[k - 1].Number)) < 0; k--) (_found[k], _found[k - 1]) = (_found[k - 1], _found[k]);
        ulong hash = 14695981039346656037;
        foreach (var r in _found) { hash = (hash ^ (uint)(r.Number + 1)) * 1099511628211; hash ^= hash >> 29; }
        var key = (above, hash, e is Label);
        if (_known.TryGetValue(key, out var known)) return known;

        var look = above.Inner(e is Label);
        bool own = false;
        foreach (var r in _found)
            foreach (var (n, v) in r.Lines)
                if (n.StartsWith("--")) { if (!own) { look.Names = new(look.Names); own = true; } look.Names[n] = v; }
        foreach (var r in _found)
            foreach (var (n, v) in r.Lines)
                if (!n.StartsWith("--") && Filled(v, look.Names) is { } filled) look.Read(n, filled);
        look.Done();
        return _known[key] = look;
    }

    /// <summary>Puts names in; nothing if one is not set here, which leaves its line out (a slot without a quality has no colour of quality).</summary>
    static string? Filled(string v, Dictionary<string, string> names)
    {
        for (int i; (i = v.IndexOf("var(", StringComparison.Ordinal)) >= 0;)
        {
            // var(--name) or var(--name, what to take without it)
            int end = i + 4;
            for (int deep = 1; ; end++) if (v[end] == '(') deep++; else if (v[end] == ')' && --deep == 0) break;
            string n = v[(i + 4)..end], other = "";
            if (n.IndexOf(',') is var comma and >= 0) (n, other) = (n[..comma], n[(comma + 1)..].Trim());
            if (!names.TryGetValue(n.Trim(), out var to)) { if (other.Length == 0) return null; to = other; }
            v = v[..i] + to + v[(end + 1)..];
        }
        return v;
    }
}
