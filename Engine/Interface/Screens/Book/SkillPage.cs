using Sapien.Abilities;
using Sapien.Skills;

namespace Sapien.Interface;

/// <summary>What the page asks of the book behind it.</summary>
public interface ISkillDesk
{
    void SetSlot(int slot, ushort value);
    void SetPassive(int i, ushort id);
    void SetComboStep(int combo, int step, ushort id);
    void Rebind(int slot);
    void ResetKeys();
    /// <summary>Put a class's ready-made set on the keys and in the passive places.</summary>
    void UseKit(SkillClass of);
    void Close();
    /// <summary>The words of a skill in the terms of the weapon it would use, and that weapon.</summary>
    string Describe(SkillInfo info, out string weapon);
}

/// <summary>
/// The skill book's page: a class's skills in its four columns, the one looked at beside them, and along the foot the
/// keys, passives and combo keys. Drag a skill onto a key, passive or combo step, or click it and then the place.
/// Right-click clears. Built once; <see cref="Show"/> puts in what changed. Look: Kit/Book.uss.
/// </summary>
public sealed class SkillPage
{
    /// <summary>A skill or combo in hand; From is the key it was lifted off, or -1.</summary>
    sealed class Load { public ushort Value; public int From = -1; }

    sealed class Card { public Element Box, Picture; public Label Name, Note; public SkillInfo Info; }
    sealed class Place { public Element Box, Picture, Steps; public Element[] Step; public Label Word, Key; }

    static readonly string[] Columns = { "Movement", "Offence", "Defence", "Utility" };
    const int Basics = 7;

    readonly ISkillDesk _desk;
    readonly Element _root, _page, _held;
    readonly Touch _touch = new();
    readonly Element[] _tabs = new Element[8];
    readonly Card[] _cards = new Card[16];
    readonly Place[] _keys = new Place[AbilityLoadout.SlotCount], _passives = new Place[AbilityLoadout.PassiveCount];
    readonly Place[,] _steps = new Place[AbilityLoadout.ComboCount, AbilityLoadout.ComboSteps];
    readonly Element[] _combos = new Element[AbilityLoadout.ComboCount];
    readonly Element _bigPicture;
    readonly Label _name, _kind, _text, _potency, _hint;
    readonly Label _mana;
    static readonly string[] FactNames = { "Cast time", "Lasts", "Hand", "Key" };
    readonly Label[] _facts = new Label[4];

    AbilityLoadout _loadout;
    IReadOnlyList<string>? _labels;
    int _class, _combo = -1, _binding = -1;
    Element _kit;
    Label _kitWords;
    bool _kitSure;
    ushort _picked;
    SkillInfo _shown;

    public SkillPage(Element root, ISkillDesk desk)
    {
        _root = root;
        _desk = desk;
        _page = Ui.Box(root, "book");
        Ui.Box(_page, "book-veil");

        Element bar = Ui.Box(_page, "book-bar");
        Element tabs = Ui.Box(bar, "book-tabs");
        for (int c = 0; c < 8; c++)
        {
            int cls = c;
            _tabs[c] = Ui.Box(tabs, "book-tab");
            Ui.Text(_tabs[c], "book-tab-name", c == Basics ? "Basics" : ((SkillClass)c).ToString());
            Ui.Box(_tabs[c], "book-tab-line");
            _touch.Add(_tabs[c], () => Turn(cls));
        }
        Element close = Ui.Box(bar, "book-close");
        Ui.Text(close, "book-close-word", "Close");
        Ui.Key(close, "Esc");
        _touch.Add(close, desk.Close);

        Element body = Ui.Box(_page, "book-body");
        Element columns = Ui.Window(body, "book-columns", null, out _);
        for (int k = 0; k < 4; k++)
        {
            Element column = Ui.Box(columns, "book-column");
            Ui.Text(column, "book-column-name", Columns[k]);
            Ui.Box(column, "rule-thin");
            for (int t = 0; t < 4; t++) _cards[k * 4 + t] = MakeCard(column);
        }

        Element detail = Ui.Window(body, "book-detail", null, out _);
        Element head = Ui.Box(detail, "detail-head");
        Element frame = Ui.Box(head, "detail-frame");
        _bigPicture = Ui.Box(frame, "detail-picture");
        Ui.Box(frame, "detail-rim");
        Element words = Ui.Box(head, "detail-words");
        _name = Ui.Text(words, "detail-name");
        _kind = Ui.Text(words, "detail-kind");
        _mana = Ui.Text(words, "detail-mana");
        Ui.Box(detail, "rule");
        _text = Ui.Text(detail, "detail-text");
        for (int i = 0; i < FactNames.Length; i++)
        {
            Element fact = Ui.Box(detail, i == 0 ? "fact fact-first" : "fact");
            Ui.Text(fact, "fact-name", FactNames[i]);
            _facts[i] = Ui.Text(fact, "fact-value");
        }
        _potency = Ui.Text(detail, "detail-potency");
        Ui.Box(detail, "detail-fill");
        _hint = Ui.Text(detail, "detail-hint");

        Element foot = Ui.Window(_page, "book-foot", null, out _);
        BuildKeys(Ui.Box(foot, "foot-part"));
        BuildPassives(Ui.Box(foot, "foot-part"));
        BuildCombos(Ui.Box(foot, "foot-part"));

        Element last = Ui.Box(_page, "book-last");
        Element how = Ui.Box(last, "book-how");
        Hint(how, "LMB", "Drag onto a key");
        Hint(how, "RMB", "Clear");

        _held = Ui.Box(root, "book-held gone");
    }

    static void Hint(Element parent, string key, string words)
    {
        Element h = Ui.Box(parent, "book-hint");
        Ui.Key(h, key);
        Ui.Text(h, "book-hint-words", words);
    }

    // ------------------------------------------------------------------ building

    Card MakeCard(Element column)
    {
        var c = new Card { Box = Ui.Box(column, "card") };
        Element frame = Ui.Box(c.Box, "card-frame");
        c.Picture = Ui.Box(frame, "card-picture");
        Ui.Box(frame, "card-rim");
        Element words = Ui.Box(c.Box, "card-words");
        c.Name = Ui.Text(words, "card-name");
        c.Note = Ui.Text(words, "card-note");
        _touch.Add(c.Box, () => Pick(c.Info)).Carry = () => c.Info != null ? new Load { Value = c.Info.Id } : null;
        return c;
    }

    Place MakePlace(Element parent, string classes, Action press, Action clear, Action<Load> drop, Func<ushort> value, int from)
    {
        var p = new Place { Box = Ui.Box(parent, "place " + classes) };
        p.Picture = Ui.Box(p.Box, "place-picture");
        Ui.Box(p.Box, "place-rim");
        p.Word = Ui.Text(p.Box, "place-word");
        Touch.Spot s = _touch.Add(p.Box, press, clear);
        s.Drop = o => drop((Load)o);
        s.Carry = () => value() is var v and not 0 ? new Load { Value = v, From = from } : null;
        return p;
    }

    void BuildKeys(Element part)
    {
        Element head = Ui.Box(part, "foot-head");
        Ui.Text(head, "eyebrow", "KEYS");
        Element buttons = Ui.Box(head, "foot-buttons");
        _kit = Ui.Button(buttons, "foot-reset gone", "");
        _kitWords = (Label)_kit[1];
        _touch.Add(_kit, PressKit);
        Element reset = Ui.Button(buttons, "foot-reset", "Reset keys");
        _touch.Add(reset, _desk.ResetKeys);
        Element row = null;
        for (int i = 0; i < _keys.Length; i++)
        {
            if (i % 12 == 0) row = Ui.Box(part, "key-row");
            int slot = i;
            Element both = Ui.Box(row, "key-place");
            Place p = _keys[i] = MakePlace(both, "place-key", () => PressKey(slot), () => _desk.SetSlot(slot, 0), o => DropOnKey(slot, o), () => _loadout.GetSlot(slot), slot);
            p.Steps = Ui.Box(p.Box, "place-steps gone");
            p.Step = new Element[4];
            for (int k = 0; k < 4; k++) p.Step[k] = Ui.Box(p.Steps, "place-step");
            p.Key = Ui.Text(both, "bind");
            _touch.Add(p.Key, () => _desk.Rebind(slot));
        }
    }

    void BuildPassives(Element part)
    {
        Ui.Text(Ui.Box(part, "foot-head"), "eyebrow", "PASSIVES");
        Element grid = Ui.Box(part, "passive-grid");
        for (int i = 0; i < _passives.Length; i++)
        {
            int k = i;
            _passives[i] = MakePlace(grid, "place-passive", () => Passive(k, _picked), () => _desk.SetPassive(k, 0), o => Passive(k, o.Value), () => _loadout.GetPassive(k), -1);
        }
    }

    void BuildCombos(Element part)
    {
        Ui.Text(Ui.Box(part, "foot-head"), "eyebrow", "COMBO KEYS");
        Element grid = Ui.Box(part, "combo-grid");
        for (int c = 0; c < _combos.Length; c++)
        {
            int combo = c;
            Element line = Ui.Box(grid, "combo-line");
            Element name = _combos[c] = Ui.Box(line, "combo-name");
            Ui.Text(name, "combo-number", Ui.Number(c + 1));
            _touch.Add(name, () => PickCombo(combo)).Carry = () => new Load { Value = (ushort)(AbilityLoadout.ComboFlag | combo) };
            for (int s = 0; s < AbilityLoadout.ComboSteps; s++)
            {
                int step = s;
                if (s > 0) Ui.Box(line, "combo-link");
                _steps[c, s] = MakePlace(line, "place-step-box", () => Step(combo, step, _picked), () => _desk.SetComboStep(combo, step, 0), o => Step(combo, step, o.Value), () => _loadout.GetComboStep(combo, step), -1);
            }
        }
    }

    // ------------------------------------------------------------------ presses

    /// <summary>It replaces the player's own keys, so it asks once.</summary>
    void PressKit()
    {
        if (!_kitSure) { ShowKit(true); return; }
        ShowKit(false);
        _desk.UseKit((SkillClass)_class);
    }

    void ShowKit(bool sure)
    {
        _kitSure = sure;
        bool has = _class != Basics && ClassKit.Of((SkillClass)_class) != null;
        Ui.On(_kit, "gone", !has);
        if (has) Ui.Say(_kitWords, sure ? "Replace my keys?" : "Use the " + (SkillClass)_class + "'s set");
    }

    public void Turn(int cls)
    {
        _class = cls;
        ShowKit(false);
        ShowCards();
        Pick(_cards[0].Info);
    }

    void Pick(SkillInfo info)
    {
        if (info == null) return;
        _picked = info.Id;
        _combo = -1;
        Say("");
        Look(info);
        Marks();
    }

    void PickCombo(int combo)
    {
        _combo = combo;
        _picked = 0;
        Say("Now click a key for combo " + (combo + 1) + ", or drag it there.");
        Marks();
    }

    static bool IsCombo(ushort value) => (value & AbilityLoadout.ComboFlag) != 0;
    static AbilityKind? KindOf(ushort id) => id != 0 && !IsCombo(id) && SkillCatalog.TryGet(id, out SkillInfo s) ? s.Kind : null;

    void PressKey(int slot)
    {
        if (_combo >= 0) { Say(""); _desk.SetSlot(slot, (ushort)(AbilityLoadout.ComboFlag | _combo)); return; }
        Key(slot, _picked);
    }

    bool Key(int slot, ushort value)
    {
        if (value == 0) { Say("Pick a skill or a combo first, then a key."); return false; }
        if (KindOf(value) == AbilityKind.Passive) { Say("Passives go in the passive places."); return false; }
        Say("");
        _desk.SetSlot(slot, value);
        return true;
    }

    /// <summary>Off one key and onto another: the two change places.</summary>
    void DropOnKey(int slot, Load load)
    {
        if (load.From == slot) return;
        ushort was = _loadout.GetSlot(slot);
        if (Key(slot, load.Value) && load.From >= 0) _desk.SetSlot(load.From, was);
    }

    void Passive(int i, ushort id)
    {
        if (KindOf(id) != AbilityKind.Passive) { Say("Only a passive skill fits there."); return; }
        Say("");
        _desk.SetPassive(i, id);
    }

    void Step(int combo, int step, ushort id)
    {
        if (KindOf(id) != AbilityKind.Active) { Say("Combos chain active skills."); return; }
        Say("");
        _desk.SetComboStep(combo, step, id);
    }

    // ------------------------------------------------------------------ showing

    /// <summary>One line at the foot of the page: what to do next, or why something did not work. The next thing that is done takes it away.</summary>
    public void Say(string words) => Ui.Say(_hint, words);

    public void SetOpen(bool open)
    {
        Ui.On(_page, "open", open);
        if (open && _shown == null) Turn(0);
        if (open) Say("");
        _touch.Release();
        Ui.On(_held, "gone", true);
    }

    /// <summary>Key waiting for its new binding, or -1.</summary>
    public void SetBinding(int slot)
    {
        _binding = slot;
        for (int i = 0; i < _keys.Length; i++) Ui.On(_keys[i].Key, "waiting", i == slot);
    }

    public void Show(in AbilityLoadout l, IReadOnlyList<string> labels)
    {
        _loadout = l;
        _labels = labels;
        ShowCards();
        for (int i = 0; i < _keys.Length; i++)
        {
            Place p = _keys[i];
            bool combo = l.IsCombo(i);
            Ui.On(p.Steps, "gone", !combo);
            if (combo)
                for (int k = 0; k < 4; k++) p.Step[k].Image = Art.Skill(l.GetComboStep(l.ComboOf(i), k));
            Fill(p, l.AbilityOnSlot(i));
            Ui.On(p.Box, "empty", l.GetSlot(i) == 0);
            string key = _labels != null && i < _labels.Count ? _labels[i] : null;
            Ui.Say(p.Key, i == _binding ? "..." : string.IsNullOrEmpty(key) ? "set key" : key);
            Ui.On(p.Key, "unset", i != _binding && string.IsNullOrEmpty(key));
        }
        for (int i = 0; i < _passives.Length; i++) Fill(_passives[i], l.GetPassive(i));
        for (int c = 0; c < _combos.Length; c++)
            for (int s = 0; s < AbilityLoadout.ComboSteps; s++) Fill(_steps[c, s], l.GetComboStep(c, s));
        if (_shown != null) { SkillInfo again = _shown; _shown = null; Look(again); }
        Marks();
    }

    static void Fill(Place p, ushort id)
    {
        Picture picture = Art.Skill(id);
        p.Picture.Image = picture;
        Ui.On(p.Box, "empty", id == 0);
        Ui.Say(p.Word, id != 0 && !picture && SkillCatalog.TryGet(id, out SkillInfo info) ? info.Name : "");
    }

    static readonly List<SkillInfo> Found = new();

    void ShowCards()
    {
        Found.Clear();
        foreach (SkillInfo info in SkillCatalog.All)
            if (_class == Basics ? info.IsBasic : !info.IsBasic && (int)info.Class == _class) Found.Add(info);
        foreach (Card c in _cards) c.Info = null;
        foreach (SkillInfo info in Found)
        {
            int at = info.IsBasic ? (info.Id - 1) * 4 : (int)info.Column * 4 + info.Tier - 1;
            if ((uint)at < 16u) _cards[at].Info = info;
        }
        foreach (Card c in _cards)
        {
            Ui.On(c.Box, "gone", c.Info == null);
            if (c.Info == null) continue;
            bool locked = c.Info.RequiredLevel > _loadout.Level;
            c.Picture.Image = Art.Skill(c.Info.Id);
            Ui.Say(c.Name, c.Info.Name);
            Ui.Say(c.Note, locked ? "Level " + c.Info.RequiredLevel : c.Info.Kind == AbilityKind.Passive ? "Passive" : c.Info.ManaCost > 0f ? c.Info.ManaCost.ToString("0") + " mana" : "No mana");
            Ui.On(c.Box, "locked", locked);
            Ui.On(c.Box, "passive", c.Info.Kind == AbilityKind.Passive);
        }
        for (int c = 0; c < _tabs.Length; c++) Ui.On(_tabs[c], "on", c == _class);
        Marks();
    }

    static readonly System.Globalization.CultureInfo Point = System.Globalization.CultureInfo.InvariantCulture;

    void Fact(int i, string value)
    {
        Ui.On(_facts[i].Parent!, "gone", value == null);
        if (value != null) Ui.Say(_facts[i], value);
    }

    /// <summary>The key a skill is on, or what to do to use it.</summary>
    string KeyOf(SkillInfo s)
    {
        if (s.Kind == AbilityKind.Passive)
        {
            for (int i = 0; i < _passives.Length; i++) if (_loadout.GetPassive(i) == s.Id) return "In use";
            return "Not in use";
        }
        for (int i = 0; i < _keys.Length; i++)
            if (_loadout.GetSlot(i) == s.Id) return _labels != null && i < _labels.Count && !string.IsNullOrEmpty(_labels[i]) ? _labels[i] : "Place " + (i + 1);
        return "None yet";
    }

    void Marks()
    {
        foreach (Card c in _cards) if (c.Info != null) Ui.On(c.Box, "chosen", c.Info.Id == _picked);
        for (int c = 0; c < _combos.Length; c++) Ui.On(_combos[c], "chosen", c == _combo);
    }

    void Look(SkillInfo s)
    {
        if (s == null || s == _shown) return;
        _shown = s;
        bool locked = s.RequiredLevel > _loadout.Level;
        _bigPicture.Image = Art.Skill(s.Id);
        Ui.Say(_name, s.Name);
        string words = _desk.Describe(s, out string weapon);
        Ui.Say(_kind, s.Kind == AbilityKind.Passive ? "Passive" : "With your " + weapon.ToLowerInvariant());
        Fact(0, s.Kind == AbilityKind.Passive ? null : s.WindupSeconds < 0.05f ? "Instant" : s.WindupSeconds.ToString("0.0#", Point) + " s");
        Fact(1, s.ActiveSeconds >= 1f ? s.ActiveSeconds.ToString("0.#", Point) + " s" : null);
        Fact(2, s.Kind == AbilityKind.Passive || s.Channel is ActionChannel.Movement or ActionChannel.Instant ? null : s.Hand == Hand.Off ? "Left" : "Right");
        Fact(3, KeyOf(s));
        Ui.Say(_mana, s.Kind == AbilityKind.Passive ? "Always on" : s.ManaCost > 0f ? s.ManaCost.ToString("0") + " mana" : "Costs no mana");
        Ui.Say(_text, words);
        Ui.On(_potency, "locked", locked);
        int grown = (int)MathF.Round((TierRules.Potency(s.RequiredLevel, _loadout.Level) - 1f) * 100f);
        Ui.Say(_potency, locked ? "Unlocks at level " + s.RequiredLevel : grown > 0 ? grown + "% stronger than when you learnt it" : "");
    }

    // ------------------------------------------------------------------ every frame while open

    public void Frame(in Hands hands)
    {
        _touch.Update(in hands);
        var load = _touch.Carried as Load;
        Ui.On(_held, "gone", load == null);
        Wanted(load);
        if (load != null)
        {
            _held.Image = Art.Skill(IsCombo(load.Value) ? _loadout.GetComboStep(load.Value & 0xFF, 0) : load.Value);
            _held.Shift = new(_touch.At.X - 32f, _touch.At.Y - 32f);
            return;
        }
        SkillInfo over = null;
        if (_touch.Over != null) over = InfoAt(_touch.Over.Box);
        if (over != null) Look(over);
        else if (_picked != 0 && _shown != null && _shown.Id != _picked && SkillCatalog.TryGet(_picked, out SkillInfo picked)) Look(picked);
    }

    /// <summary>Middle of something by name and number, for a script: tab, card, key, bind, passive, combo, step (combo * 4 + step), kit.</summary>
    public bool TryFind(string what, int i, out System.Numerics.Vector2 at)
    {
        Element e = what switch
        {
            "tab" => _tabs[i], "card" => _cards[i].Box, "key" => _keys[i].Box, "bind" => _keys[i].Key, "passive" => _passives[i].Box, "combo" => _combos[i],
            "step" => _steps[i / AbilityLoadout.ComboSteps, i % AbilityLoadout.ComboSteps].Box, "kit" => _kit, _ => throw new ArgumentException(what),
        };
        at = e.World.Middle;
        return e.There;
    }

    /// <summary>What the line at the foot says.</summary>
    public string Said => _hint.Text;

    SkillInfo InfoAt(Element box)
    {
        foreach (Card c in _cards) if (c.Box == box) return c.Info;
        for (int i = 0; i < _keys.Length; i++) if (_keys[i].Box == box) return Info(_loadout.AbilityOnSlot(i));
        for (int i = 0; i < _passives.Length; i++) if (_passives[i].Box == box) return Info(_loadout.GetPassive(i));
        for (int c = 0; c < _combos.Length; c++)
            for (int s = 0; s < AbilityLoadout.ComboSteps; s++) if (_steps[c, s].Box == box) return Info(_loadout.GetComboStep(c, s));
        return null;
    }

    static SkillInfo Info(ushort id) => id != 0 && SkillCatalog.TryGet(id, out SkillInfo s) ? s : null;

    ushort _wantedFor;

    /// <summary>The places that would take what is in hand light up.</summary>
    void Wanted(Load load)
    {
        ushort value = load?.Value ?? 0;
        if (value == _wantedFor) return;
        _wantedFor = value;
        AbilityKind? kind = KindOf(value);
        bool key = value != 0 && kind != AbilityKind.Passive;
        foreach (Place p in _keys) Ui.On(p.Box, "wanted", key);
        foreach (Place p in _passives) Ui.On(p.Box, "wanted", kind == AbilityKind.Passive);
        foreach (Place p in _steps) Ui.On(p.Box, "wanted", kind == AbilityKind.Active);
    }
}
