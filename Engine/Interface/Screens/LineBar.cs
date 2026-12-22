namespace Sapien.Interface;

/// <summary>
/// The foot of the picture at its plainest: a line of health, a thinner one of mana, and under them a thin drawing with its key for every
/// place that holds a skill. No frames and no grounds. In a quiet moment all of it goes (<see cref="SetCalm"/>).
/// </summary>
public sealed class LineBar : SkillBar
{
    sealed class Slot
    {
        public required Element Box, Sign, StepBox, Sweep;
        public readonly Element[] Steps = new Element[4];
        public required Label Key, Word;
        public bool Flash;
        public Look Look;
        public float Part = -1f;
    }

    public readonly Element Root;
    readonly Slot[] _slots;
    readonly Bar _health, _mana;
    readonly Label _healthText, _won;
    readonly Element _signs, _vitals;
    readonly List<Label> _signList = [];
    int _healthNow = -1, _healthMost = -1, _manaNow = -1, _wonNow;

    public LineBar(Element parent, int slots)
    {
        Root = Ui.Box(parent, "action");
        Ui.Box(Root, "action-dusk");
        _signs = Ui.Box(Root, "signs");
        _vitals = Ui.Box(Root, "vitals");
        _healthText = Ui.Text(_vitals, "vital-health", "100");
        _won = Ui.Text(_vitals, "won");
        _vitals.Add(_health = new Bar("lean bar-health", true));
        _vitals.Add(_mana = new Bar("lean bar-mana"));
        var row = Ui.Box(Root, "skills");
        _slots = new Slot[slots];
        for (int i = 0; i < slots; i++)
        {
            var box = Ui.Box(row, "skill gone");
            var s = _slots[i] = new() { Box = box, Sign = Ui.Box(box, "skill-sign"), StepBox = Ui.Box(box, "skill-steps gone"), Word = Ui.Text(box, "skill-word"), Sweep = Ui.Box(box, "skill-sweep gone"), Key = Ui.Text(box, "skill-key") };
            for (int k = 0; k < s.Steps.Length; k++) s.Steps[k] = Ui.Box(s.StepBox, "skill-step");
        }
    }

    public override void SetAway(bool away) => Ui.On(Root, "away", away);
    public override void SetQuiet(bool quiet) { }

    /// <summary>Nothing is happening: the skills go, and with full health the line too.</summary>
    public override void SetCalm(bool calm) => Ui.On(Root, "calm", calm);

    // ------------------------------------------------------------------ skills

    int _reach = -1;
    public override void SetReach(int first)
    {
        if (first == _reach) return;
        _reach = first;
        for (int i = 0; i < _slots.Length; i++) Ui.On(_slots[i].Box, "out-of-reach", first > 0 && (i < first || i >= first + 8));
    }

    public override string KeyOf(int i) => _slots[i].Key.Text;
    public override void SetKey(int i, string key, bool pad = false) { Ui.Say(_slots[i].Key, key ?? ""); Ui.On(_slots[i].Key, "pad-name", pad); }

    public override void SetSkill(int i, int id, string? word, string? level)
    {
        Slot s = _slots[i];
        var sign = id == 0 ? default : Art.Small(id);
        Ui.On(s.Sign, "gone", !sign);
        Ui.On(s.StepBox, "gone", true);
        s.Sign.Image = sign;
        Ui.Say(s.Word, sign || word == null ? "" : Letters(word));
        // the left button is the weapon's own, and nobody needs telling
        Ui.On(s.Box, "gone", i == 0 || id == 0 && string.IsNullOrEmpty(word));
    }

    /// <summary>What stands for a skill that has no drawing yet: the first letters of its name.</summary>
    static string Letters(string word) => string.Concat(word.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    public override void SetCombo(int i, IReadOnlyList<int> steps)
    {
        Slot s = _slots[i];
        Ui.On(s.Sign, "gone", true);
        Ui.On(s.StepBox, "gone", false);
        for (int k = 0; k < s.Steps.Length; k++) s.Steps[k].Image = k < steps.Count ? Art.Small(steps[k]) : default;
        Ui.Say(s.Word, "");
        Ui.On(s.Box, "gone", i == 0);
    }

    public override void SetLook(int i, Look look)
    {
        Slot s = _slots[i];
        if (s.Look == look) return;
        s.Look = look;
        Ui.On(s.Box, "locked", (look & Look.Locked) != 0);
        Ui.On(s.Box, "dry", (look & Look.NoMana) != 0);
        Ui.On(s.Box, "busy", (look & (Look.Busy | Look.On)) != 0);
        Ui.On(s.Box, "next", (look & Look.Next) != 0);
    }

    public override void SetSweep(int i, float part)
    {
        Slot s = _slots[i];
        if (MathF.Abs(part - s.Part) < 0.001f) return;
        s.Part = part;
        Ui.On(s.Sweep, "gone", part <= 0f);
        Ui.On(s.Box, "wait", part > 0f);
        s.Sweep.Scale = new(1f - part, 1f);
    }

    public override void SetRefused(int i, bool on)
    {
        Slot s = _slots[i];
        if (s.Flash == on) return;
        s.Flash = on;
        Ui.On(s.Box, "refused", on);
    }

    // ------------------------------------------------------------------ the player

    public override void SetHealth(int now, int most)
    {
        if (now == _healthNow && most == _healthMost) return;
        (_healthNow, _healthMost) = (now, most);
        float part = most > 0 ? now / (float)most : 0f;
        _health.Set(part);
        Ui.On(_vitals, "low", part < 0.3f);
        Ui.On(Root, "whole", now >= most);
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

    public override void SetMana(int now, int most)
    {
        if (now == _manaNow) return;
        _manaNow = now;
        _mana.Set(most > 0 ? now / (float)most : 0f);
    }

    // the character window has these
    public override void SetLevel(int level, float part) { }
    public override void SetWeapons(int a, int b, int c, int d, int drawn) { }

    public override void SetSign(int i, string? text, int skill = 0)
    {
        while (_signList.Count <= i) _signList.Add(Ui.Text(_signs, "sign-word gone"));
        Ui.On(_signList[i], "gone", text == null);
        if (text != null) Ui.Say(_signList[i], text);
    }
}
