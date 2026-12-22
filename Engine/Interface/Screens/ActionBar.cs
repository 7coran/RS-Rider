namespace Sapien.Interface;

/// <summary>Level, health and mana over two rows of skills on one plate, what is in hand beside them, experience along the foot.</summary>
public sealed class ActionBar : SkillBar
{
    sealed class Slot
    {
        public Element Box, Picture, Sweep, Refused;
        public readonly Element[] Steps = new Element[4];
        public Element StepBox;
        public Label Key, Level, Word;
        public Look Look;
        public float Part = -1f;
        public bool Flash;
    }

    public readonly Element Root;
    readonly Slot[] _slots;
    readonly Bar _health, _mana, _xp;
    readonly Label _healthText, _manaText, _level, _won;
    readonly Element[] _sets = new Element[2], _weapons = new Element[4];
    readonly Element _signs, _hands;
    readonly List<(Element Box, Element Picture, Label Text)> _signList = new();
    int _healthNow = -1, _healthMost = -1, _manaNow = -1;

    public ActionBar(Element parent, int slots)
    {
        const int perRow = 12;
        Root = Ui.Box(parent, "action");
        _signs = Ui.Box(Root, "signs");

        Element body = Ui.Box(Root, "action-body");
        Ui.Plate(body, "deck");
        Element hands = _hands = Ui.Box(body, "arms gone");
        Ui.Plate(hands, "arms-plate");
        for (int k = 0; k < 2; k++)
        {
            _sets[k] = Ui.Box(hands, "arm-set");
            for (int h = 0; h < 2; h++) _weapons[k * 2 + h] = Ui.Box(_sets[k], "arm");
        }
        Ui.Key(hands, "X", true);

        Element middle = Ui.Box(body, "action-middle");
        Element unit = Ui.Box(middle, "unit");
        Element bars = Ui.Box(unit, "unit-bars");
        bars.Add(_health = new Bar("bar-health", true));
        _healthText = Ui.Text(_health, "bar-text");
        _won = Ui.Text(_health, "won");
        bars.Add(_mana = new Bar("bar-mana"));
        _manaText = Ui.Text(_mana, "bar-text bar-text-small");
        Element medal = Ui.Box(unit, "medal");
        Ui.Box(medal, "medal-stone");
        _level = Ui.Text(medal, "medal-level");

        _slots = new Slot[slots];
        for (int first = 0; first < slots; first += perRow)
        {
            Element row = Ui.Box(middle, first == 0 ? "skill-row skill-row-first" : "skill-row skill-row-more");
            for (int i = first; i < Math.Min(slots, first + perRow); i++) _slots[i] = Make(row);
        }
        middle.Add(_xp = new Bar("bar-xp"));
    }

    static Slot Make(Element row)
    {
        var s = new Slot { Box = Ui.Box(row, "skill empty") };
        s.Picture = Ui.Box(s.Box, "skill-picture");
        s.StepBox = Ui.Box(s.Box, "skill-steps gone");
        for (int k = 0; k < s.Steps.Length; k++) s.Steps[k] = Ui.Box(s.StepBox, "skill-step");
        Ui.Box(s.Box, "skill-shade");
        s.Sweep = Ui.Box(s.Box, "skill-sweep gone");
        Ui.Box(s.Box, "skill-rim");
        s.Refused = Ui.Box(s.Box, "skill-refused");
        s.Word = Ui.Text(s.Box, "skill-word");
        s.Level = Ui.Text(s.Box, "skill-level");
        s.Key = Ui.Text(s.Box, "skill-key");
        return s;
    }

    public override void SetAway(bool away) => Ui.On(Root, "away", away);

    public override void SetQuiet(bool quiet) => Ui.On(Root, "quiet", quiet);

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
        var picture = id == 0 ? default : Art.Skill(id);
        Slot s = _slots[i];
        bool empty = !picture && string.IsNullOrEmpty(word);
        Ui.On(s.Box, "empty", empty);
        Ui.On(s.Picture, "gone", false);
        Ui.On(s.StepBox, "gone", true);
        s.Picture.Image = picture;
        Ui.Say(s.Word, picture ? "" : word ?? "");
        Ui.Say(s.Level, level ?? "");
    }

    public override void SetCombo(int i, IReadOnlyList<int> steps)
    {
        Slot s = _slots[i];
        Ui.On(s.Box, "empty", false);
        Ui.On(s.Picture, "gone", true);
        Ui.On(s.StepBox, "gone", false);
        for (int k = 0; k < s.Steps.Length; k++)
            s.Steps[k].Image = k < steps.Count ? Art.Skill(steps[k]) : default;
        Ui.Say(s.Word, "");
        Ui.Say(s.Level, "");
    }

    public override void SetLook(int i, Look look)
    {
        Slot s = _slots[i];
        if (s.Look == look) return;
        s.Look = look;
        Ui.On(s.Box, "locked", (look & Look.Locked) != 0);
        Ui.On(s.Box, "dry", (look & Look.NoMana) != 0);
        Ui.On(s.Box, "busy", (look & Look.Busy) != 0);
        Ui.On(s.Box, "combo", (look & Look.Combo) != 0);
        Ui.On(s.Box, "next", (look & Look.Next) != 0);
        Ui.On(s.Box, "lit", (look & Look.On) != 0);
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
        Ui.On(_health, "low", part < 0.3f);
        if (!Art.Bare) Ui.Say(_healthText, now + " / " + most);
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
        if (!Art.Bare) Ui.Say(_manaText, now + " / " + most);
    }

    public override void SetLevel(int level, float part)
    {
        Ui.Say(_level, Ui.Number(level));
        _xp.Set(part);
    }

    public override void SetWeapons(int a, int b, int c, int d, int drawn)
    {
        Ui.On(_hands, "gone", a < 0 && b < 0 && c < 0 && d < 0);
        Arm(0, a); Arm(1, b); Arm(2, c); Arm(3, d);
        for (int k = 0; k < 2; k++) Ui.On(_sets[k], "drawn", k == drawn);
    }

    void Arm(int i, int number)
    {
        _weapons[i].Image = ItemPictures.Square(number);
        Ui.On(_weapons[i], "gone", number < 0);
    }

    public override void SetSign(int i, string? text, int skill = 0)
    {
        while (_signList.Count <= i)
        {
            Element box = Ui.Box(_signs, "sign-chip gone");
            _signList.Add((box, Ui.Box(box, "sign-picture gone"), Ui.Text(box, "sign-chip-text")));
        }
        bool was = _signList[i].Box.Has("gone");
        Ui.On(_signList[i].Box, "gone", text == null);
        if (was && text != null)
        {
            Ui.On(_signList[i].Picture, "gone", skill == 0);
            _signList[i].Picture.Image = skill == 0 ? default : Art.Skill(skill);
        }
        if (text != null) Ui.Say(_signList[i].Text, text);
    }
}
