namespace Sapien.Interface;

/// <summary>
/// The foot of the picture, with nothing behind it but the game: health and mana, the skills under them, what is in hand in the lower right
/// corner, experience along the very edge.
/// </summary>
/// <remarks>
/// Four places are large and four a little smaller, because eyes need somewhere to go first; the others stand beside them in rows of four that
/// are only there when something lies in them. The left button's place is with the weapon.
/// </remarks>
public sealed class SteelBar : SkillBar
{
    sealed class Slot
    {
        public required Element Box, Pane, Sign, Sweep, Refused, StepBox;
        public readonly Element[] Steps = new Element[4];
        public required Label Key, Level, Word;
        public int Size, Row, Kind = 4;
        public bool Empty = true, Flash;
        public Look Look;
        public float Part = -1f;
    }

    public readonly Element Root;
    readonly Slot[] _slots;
    readonly List<(Element Box, int First, int Count)> _rows = [];
    readonly Bar _health, _mana, _xp;
    readonly Label _healthText, _manaText, _level, _won;
    readonly Element _signs, _hands, _vitals, _skills;
    readonly Element[] _sets = new Element[2], _weapons = new Element[4];
    readonly List<(Element Box, Element Picture, Label Text)> _signList = [];
    int _healthNow = -1, _healthMost = -1, _manaNow = -1;

    public SteelBar(Element parent, int slots)
    {
        Root = Ui.Box(parent, "action");
        Ui.Box(Root, "action-dusk");
        _signs = Ui.Box(Root, "signs");

        _vitals = Ui.Box(Root, "vitals");
        _healthText = Ui.Text(_vitals, "vital-health", "100");
        var bars = Ui.Box(_vitals, "vital-bars");
        bars.Add(_health = new Bar("lean bar-health", true));
        for (int i = 1; i < 4; i++) Ui.Box(_health, "bar-mark bar-mark-" + i);
        bars.Add(_mana = new Bar("lean bar-mana"));
        _manaText = Ui.Text(_vitals, "vital-mana", "100");
        _won = Ui.Text(_vitals, "won");

        _slots = new Slot[slots];
        _skills = Ui.Box(Root, "skills");
        Element left = Ui.Box(_skills, "skill-side skill-left"), middle = Ui.Box(_skills, "skill-middle"), right = Ui.Box(_skills, "skill-side skill-right");
        Row(left, "skill-row skill-upper", 21, 3, 46); Row(left, "skill-row", 9, 4, 46);
        Row(middle, "skill-row", 1, 4, 72); Row(middle, "skill-row", 5, 4, 60);
        Row(right, "skill-row skill-upper", 17, 4, 46); Row(right, "skill-row", 13, 4, 46);

        _hands = Ui.Box(Root, "arms");
        var held = Ui.Box(_hands, "arm-line");
        _rows.Add((Ui.Box(held, "skill-row arm-skill"), 0, 1));
        _slots[0] = Make(_rows[^1].Box, 46, _rows.Count - 1);
        for (int k = 0; k < 2; k++)
        {
            _sets[k] = Ui.Box(held, "arm-set");
            for (int h = 0; h < 2; h++) _weapons[k * 2 + h] = Ui.Box(_sets[k], "arm gone");
        }
        Ui.Key(held, "X", true);

        var foot = Ui.Box(Root, "xp");
        foot.Add(_xp = new Bar("bar-xp"));
        _level = Ui.Text(foot, "xp-level");

        void Row(Element into, string classes, int first, int count, int size)
        {
            var row = Ui.Box(into, classes);
            _rows.Add((row, first, count));
            for (int i = first; i < Math.Min(slots, first + count); i++) _slots[i] = Make(row, size, _rows.Count - 1);
        }
    }

    static Slot Make(Element row, int size, int inRow)
    {
        var box = Ui.Box(row, "skill skill-" + size + " empty");
        var pane = Ui.Box(box, "skill-pane");
        var s = new Slot
        {
            Box = box, Pane = pane, Size = size, Row = inRow,
            Sign = Ui.Box(box, "skill-sign"), StepBox = Ui.Box(box, "skill-steps gone"), Sweep = Ui.Box(box, "skill-sweep gone"), Refused = Ui.Box(box, "skill-refused"),
            Word = Ui.Text(box, "skill-word"), Level = Ui.Text(box, "skill-level"), Key = Ui.Text(box, "skill-key"),
        };
        for (int k = 0; k < s.Steps.Length; k++) s.Steps[k] = Ui.Box(s.StepBox, "skill-step");
        pane.Image = Art.Pane(size, 4, 2);
        s.Refused.Image = Art.Pane(size, 5, 1);
        return s;
    }

    public override void SetAway(bool away) => Ui.On(Root, "away", away);

    public override void SetQuiet(bool quiet) => Ui.On(Root, "quiet", quiet);

    public override void SetGun(bool gun) => Ui.On(_hands, "gun", gun);

    // ------------------------------------------------------------------ skills

    int _reach = -1;
    public override void SetReach(int first)
    {
        if (first == _reach) return;
        _reach = first;
        for (int i = 0; i < _slots.Length; i++) { Ui.On(_slots[i].Box, "in-reach", first > 0 && i >= first && i < first + 8); Ui.On(_slots[i].Box, "out-of-reach", first > 0 && (i < first || i >= first + 8)); }
    }

    public override string KeyOf(int i) => _slots[i].Key.Text;
    public override void SetKey(int i, string key, bool pad = false) { Ui.Say(_slots[i].Key, key ?? ""); Ui.On(_slots[i].Key, "pad-name", pad); }

    public override void SetSkill(int i, int id, string? word, string? level)
    {
        Slot s = _slots[i];
        var sign = id == 0 ? default : Art.Sign(id);
        Ui.On(s.Sign, "gone", !sign);
        Ui.On(s.StepBox, "gone", true);
        s.Sign.Image = sign;
        Ui.Say(s.Word, sign ? "" : word ?? "");
        Ui.Say(s.Level, level ?? "");
        Fill(s, id == 0 && string.IsNullOrEmpty(word), id == 0 ? 4 : Art.KindOf(id));
    }

    public override void SetCombo(int i, IReadOnlyList<int> steps)
    {
        Slot s = _slots[i];
        Ui.On(s.Sign, "gone", true);
        Ui.On(s.StepBox, "gone", false);
        for (int k = 0; k < s.Steps.Length; k++) s.Steps[k].Image = k < steps.Count ? Art.Sign(steps[k]) : default;
        Ui.Say(s.Word, "");
        Ui.Say(s.Level, "");
        Fill(s, false, 4);
    }

    void Fill(Slot s, bool empty, int kind)
    {
        (s.Empty, s.Kind) = (empty, kind);
        Ui.On(s.Box, "empty", empty);
        Light(s);
        var (box, first, count) = _rows[s.Row];
        bool any = s.Size > 46;     // the middle keeps its shape
        for (int i = first; i < Math.Min(_slots.Length, first + count); i++) any |= !_slots[i].Empty;
        Ui.On(box, "gone", !any);
    }

    static void Light(Slot s) => s.Pane.Image = Art.Pane(s.Size, s.Kind, s.Empty || (s.Look & (Look.Locked | Look.NoMana)) != 0 ? 2 : (s.Look & (Look.Busy | Look.On | Look.Combo)) != 0 ? 1 : 0);

    public override void SetLook(int i, Look look)
    {
        Slot s = _slots[i];
        if (s.Look == look) return;
        s.Look = look;
        Ui.On(s.Box, "locked", (look & Look.Locked) != 0);
        Ui.On(s.Box, "dry", (look & Look.NoMana) != 0);
        Ui.On(s.Box, "busy", (look & Look.Busy) != 0);
        Ui.On(s.Box, "next", (look & Look.Next) != 0);
        Light(s);
    }

    public override void SetSweep(int i, float part)
    {
        Slot s = _slots[i];
        if (MathF.Abs(part - s.Part) < 0.001f) return;
        s.Part = part;
        Ui.On(s.Sweep, "gone", part <= 0f);
        s.Sweep.Scale = new(1f, part);
    }

    public override void SetRefused(int i, bool on)
    {
        Slot s = _slots[i];
        if (s.Flash == on) return;
        s.Flash = on;
        Ui.On(s.Refused, "on", on);
    }

    // ------------------------------------------------------------------ the player

    public override void SetHealth(int now, int most)
    {
        if (now == _healthNow && most == _healthMost) return;
        _healthNow = now;
        _healthMost = most;
        float part = most > 0 ? now / (float)most : 0f;
        _health.Set(part);
        Ui.On(_vitals, "low", part < 0.3f);
        Ui.Say(_healthText, Ui.Number(now));
    }

    public override void SetWinnable(float points) => _health.SetWon(points > 0f && _healthMost > 0 ? (_healthNow + points) / _healthMost : 0f);

    public override void SetWon(int points)
    {
        if (points == _wonNow) return;
        _wonNow = points;
        Ui.On(_won, "shown", points > 0);
        if (points > 0) Ui.Say(_won, "+" + points);
    }
    int _wonNow;

    public override void SetMana(int now, int most)
    {
        if (now == _manaNow) return;
        _manaNow = now;
        _mana.Set(most > 0 ? now / (float)most : 0f);
        Ui.Say(_manaText, Ui.Number(now));
    }

    public override void SetLevel(int level, float part)
    {
        Ui.Say(_level, "Level " + level);
        _xp.Set(part);
    }

    public override void SetWeapons(int a, int b, int c, int d, int drawn)
    {
        Arm(0, a); Arm(1, b); Arm(2, c); Arm(3, d);
        for (int k = 0; k < 2; k++) Ui.On(_sets[k], "drawn", k == drawn);
        Ui.On(_hands, "one", c < 0 && d < 0 || a < 0 && b < 0);
    }

    void Arm(int i, int number)
    {
        Ui.On(_weapons[i], "gone", number < 0);
        if (number < 0) return;
        _weapons[i].Image = ItemPictures.Bare(number, out float wide, out float high);
        float by = MathF.Min(176f / wide, 54f / high);
        (_weapons[i].Width, _weapons[i].Height) = (wide * by, high * by);
    }

    public override void SetSign(int i, string? text, int skill = 0)
    {
        while (_signList.Count <= i)
        {
            Element box = Ui.Box(_signs, "sign-chip gone"), pane = Ui.Box(box, "sign-pane");
            pane.Image = Art.Pane(46, 4, 0);
            _signList.Add((box, Ui.Box(box, "sign-picture gone"), Ui.Text(box, "sign-chip-text")));
        }
        bool was = _signList[i].Box.Has("gone");
        Ui.On(_signList[i].Box, "gone", text == null);
        if (was && text != null)
        {
            Ui.On(_signList[i].Picture, "gone", skill == 0);
            _signList[i].Picture.Image = skill == 0 ? default : Art.Sign(skill);
        }
        if (text != null) Ui.Say(_signList[i].Text, text);
    }
}
