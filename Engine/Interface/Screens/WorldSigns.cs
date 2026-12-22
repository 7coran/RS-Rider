using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// Names over heads and numbers that fly off a hit. Everything is made once and reused; moving one only moves
/// pixels, never the layout, so a crowd costs little.
/// </summary>
public sealed class WorldSigns
{
    public enum Kind { Foe, Elite, Friend, Mate }
    /// <summary>How a foe's level stands to yours; the style sheet picks the colour.</summary>
    public enum Threat { Even, Easy, Hard, Deadly }

    public static Threat ThreatOf(int level, int mine)
    {
        int more = level - mine;
        return more >= 3 ? Threat.Deadly : more >= 1 ? Threat.Hard : more <= -4 ? Threat.Easy : Threat.Even;
    }

    sealed class Plate
    {
        public int Of;                   // 0: free
        public Element Box, Mark;
        public Label Name, Level, MarkWord;
        public Bar Health;
        public Kind Kind;
        public Threat Threat;
        public bool Seen, Angry, Bare;
        public string MarkText;
        public float Alpha = -1f;
        public Element Bubble;
        public Label Said;
        public string Words;
    }

    sealed class Number
    {
        public Label Text;
        public Vector3 At, To;           // slides to where the last hit put it
        public float Born = -10f, Last;
        public int Of, Sum;
        public bool Live, Great;
    }

    readonly Element _root;
    public Element Root => _root;
    readonly List<Plate> _plates = new();
    readonly Dictionary<int, Plate> _of = new();
    readonly Number[] _numbers = new Number[48];
    int _next;
    int _locked;
    const float NumberLife = 0.9f, Burst = 0.6f, Clear = 72f;

    public WorldSigns(Element parent)
    {
        _root = Ui.Box(parent, "world-signs");
        for (int i = 0; i < _numbers.Length; i++)
        {
            _numbers[i] = new Number { Text = Ui.Text(_root, "hit gone") };
        }
    }

    // ------------------------------------------------------------------ names

    public void Begin()
    {
        foreach (Plate p in _plates) p.Seen = false;
    }

    /// <param name="of">Number of whom the plate belongs to; they keep their plate from frame to frame.</param>
    /// <param name="at">Foot of the plate, in panel units.</param>
    /// <param name="health">0 to 1, or below 0 for no bar.</param>
    /// <param name="mark">Quest mark over the name, or null; <paramref name="bright"/> when there is something to do.</param>
    /// <param name="bare">Only the health: a crowd's names would lie over each other.</param>
    public void Put(int of, Vector2 at, float scale, float alpha, Kind kind, string name, int level, Threat threat, float health, bool angry, string mark = null, bool bright = false, bool bare = false)
    {
        if (!_of.TryGetValue(of, out Plate p))
        {
            p = Free() ?? Make();
            p.Of = of;
            _of[of] = p;
            Ui.On(p.Box, "gone", false);
            Ui.On(p.Box, "locked-on", of == _locked);
            Dress(p, kind, threat, true);
            Ui.On(p.Level, "gone", level <= 0);
        }
        p.Seen = true;
        Dress(p, kind, threat, false);
        Ui.Say(p.Name, name);
        if (level > 0) Ui.Say(p.Level, Ui.Number(level));
        Ui.On(p.Health, "gone", health < 0f);
        if (health >= 0f) p.Health.Set(health);
        if (bare != p.Bare) { p.Bare = bare; Ui.On(p.Box, "bare", bare); }
        if (angry != p.Angry) { p.Angry = angry; Ui.On(p.Box, "angry", angry); }
        if (!ReferenceEquals(mark, p.MarkText)) { p.MarkText = mark; Ui.On(p.Mark, "gone", mark == null); Ui.Say(p.MarkWord, mark ?? ""); }
        if (mark != null) Ui.On(p.Mark, "bright", bright);
        string words = null;
        int say = 0;
        if (_spoken > 0) for (; say < _said.Length; say++) if (_said[say].Of == of && _said[say].Until > _now) { words = _said[say].Words; break; }
        if (!ReferenceEquals(words, p.Words))
        {
            p.Words = words;
            Ui.On(p.Bubble, "gone", words == null);
            if (words != null) { Ui.Say(p.Said, words); Ui.On(p.Bubble, "party", _said[say].Look == "party"); Ui.On(p.Bubble, "yell", _said[say].Look == "yell"); }
        }
        p.Box.Shift = new(at.X, at.Y);
        p.Box.Scale = new(scale, scale);
        if (MathF.Abs(alpha - p.Alpha) > 0.01f) { p.Alpha = alpha; p.Box.Fade = alpha; }
    }

    // ------------------------------------------------------------------ words over heads

    struct Speech { public int Of; public string Words, Look; public float Until; }
    readonly Speech[] _said = new Speech[24];
    float _now;
    int _spoken;

    /// <summary>Once a frame, before the names.</summary>
    public void Tick(float now)
    {
        _now = now;
        _spoken = 0;
        foreach (var s in _said) if (s.Until > now) _spoken++;
    }

    /// <summary>Words over somebody's head for as long as it takes to read them. They only show while the name does.</summary>
    /// <param name="look">"party", "yell" or "".</param>
    public void Say(int of, string words, string look)
    {
        int at = 0;
        for (int i = 0; i < _said.Length; i++) { if (_said[i].Of == of) { at = i; break; } if (_said[i].Until < _said[at].Until) at = i; }
        if (words.Length > 120) words = words[..117].TrimEnd() + "...";
        _said[at] = new() { Of = of, Words = words, Look = look, Until = _now + 3f + words.Length * 0.06f };
        _spoken++;
    }

    /// <summary>The one whose name stands in the target frame already: over its head only the health stays. 0 for none.</summary>
    public void SetLocked(int of)
    {
        if (of == _locked) return;
        _locked = of;
        foreach (Plate p in _plates) Ui.On(p.Box, "locked-on", p.Of != 0 && p.Of == of);
    }

    /// <summary>Puts away the plates nobody asked for this frame.</summary>
    public void End()
    {
        foreach (Plate p in _plates)
        {
            if (p.Seen || p.Of == 0) continue;
            _of.Remove(p.Of);
            p.Of = 0;
            Ui.On(p.Box, "gone", true);
        }
    }

    static void Dress(Plate p, Kind kind, Threat threat, bool force)
    {
        if (!force && p.Kind == kind && p.Threat == threat) return;
        p.Kind = kind;
        p.Threat = threat;
        Ui.On(p.Box, "elite", kind == Kind.Elite);
        Ui.On(p.Box, "friend", kind == Kind.Friend);
        Ui.On(p.Box, "mate", kind == Kind.Mate);
        Ui.On(p.Box, "easy", threat == Threat.Easy);
        Ui.On(p.Box, "hard", threat == Threat.Hard);
        Ui.On(p.Box, "deadly", threat == Threat.Deadly);
    }

    Plate Free()
    {
        foreach (Plate p in _plates) if (p.Of == 0) return p;
        return null;
    }

    Plate Make()
    {
        var p = new Plate { Box = Ui.Box(_root, "plate gone") };
        Element body = Ui.Box(p.Box, "plate-body"); // hangs above the point it is put at
        p.Bubble = Ui.Box(body, "bubble gone");
        p.Said = Ui.Text(p.Bubble, "bubble-words");
        p.Mark = Ui.Box(body, "quest-mark gone");
        p.MarkWord = Ui.Text(p.Mark, "quest-mark-word");
        Element line = Ui.Box(body, "plate-line");
        p.Level = Ui.Text(line, "plate-level");
        p.Name = Ui.Text(line, "plate-name");
        body.Add(p.Health = new Bar("lean bar-plate"));
        _plates.Add(p);
        return p;
    }

    // ------------------------------------------------------------------ numbers

    /// <summary>Damage done, beside whoever took it. Hits that follow each other closely make one number that grows, so a burst never piles up on the target.</summary>
    /// <param name="of">Who was hit.</param><param name="world">A place at their side.</param>
    /// <param name="great">A weak spot, the peak of a Rhythm, or the last one it took.</param>
    public void Hit(int of, Vector3 world, int amount, bool onPlayer, float now, bool great = false)
    {
        Number n = null;
        foreach (var o in _numbers) if (o.Live && o.Of == of && now - o.Last < Burst) n = o;
        if (n == null)
        {
            n = _numbers[_next];
            _next = (_next + 1) % _numbers.Length;
            (n.Of, n.Sum, n.Great, n.Live, n.At, n.Born) = (of, 0, false, true, world, now);
            Ui.On(n.Text, "own", onPlayer);
        }
        (n.Sum, n.To, n.Last, n.Great) = (n.Sum + amount, world, now, n.Great | great);
        Ui.Say(n.Text, Ui.Number(n.Sum));
        Ui.On(n.Text, "great", n.Great && !onPlayer);
    }

    /// <summary>Panel place of a point in the world, or null when it is behind the camera.</summary>
    public delegate bool Place(Vector3 world, out Vector2 at);

    /// <param name="middle">The crosshair; no number comes nearer to it than <see cref="Clear"/>, so that sights stay free.</param>
    public void MoveNumbers(float now, Place place, Vector2 middle)
    {
        for (int i = 0; i < _numbers.Length; i++)
        {
            Number n = _numbers[i];
            if (!n.Live) continue;
            float age = now - n.Last;
            n.At += (n.To - n.At) * 0.25f;
            Vector2 at = default;
            bool on = age < NumberLife && place(n.At, out at);
            if (age >= NumberLife) n.Live = false;
            Ui.On(n.Text, "gone", !on);
            if (!on) continue;
            // A small jump for every hit, larger for the first; it drifts up and fades once no more come.
            float t = Maths.Clamp01((age - 0.35f) / (NumberLife - 0.35f)), jump = n.Born == n.Last ? 0.35f : 0.16f;
            float size = 1f + jump * (1f - Maths.Clamp01(age / 0.12f));
            at.X += 14f;
            if (at.X < middle.X + Clear && at.X > middle.X - Clear * 2f && MathF.Abs(at.Y - middle.Y) < Clear) at.X = middle.X + Clear;
            n.Text.Shift = new(at.X, at.Y - 34f * t);
            n.Text.Scale = new(size, size);
            n.Text.Fade = 1f - t * t;
        }
    }
}
