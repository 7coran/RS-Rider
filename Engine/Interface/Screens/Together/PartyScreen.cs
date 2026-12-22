namespace Sapien.Interface;

/// <summary>What the party's frames say about one of them besides health and mana.</summary>
public enum MateState { Fine, Low, Down, Dead, Below, Away }

/// <summary>
/// While playing: the others of the party on the left, somebody's invitation, and what can be done with whoever stands before the player.
/// Takes plain values. Its look is Look/Together.css.
/// </summary>
public sealed class PartyScreen
{
    sealed class Frame
    {
        public required Element Box, Picture, Lead;
        public required Label Name, Level, Role, Far, State;
        public required Bar Health, Mana;
        public int Class = -1, FarSaid = int.MinValue;
        public MateState Is;
        public bool Marked;
    }

    public const int Most = 4, Choices = 6;
    readonly Element _root, _list, _asked, _menu;
    readonly Frame[] _frames = new Frame[Most];
    readonly Label _askedBy, _askedNote, _menuName, _menuNote;
    readonly Bar _askedTime;
    readonly Element[] _choices = new Element[Choices];
    readonly Label[] _choiceWords = new Label[Choices];

    static readonly string[] States = ["", "low", "down", "dead", "below", "away"], StateWords = ["", "", "Down", "Dead", "In a dungeon", "Away"];
    static readonly string[] Near = [.. Enumerable.Range(0, 1000).Select(i => i + " m")];

    /// <summary>The picture a class goes by.</summary>
    public static Picture Class(int which) => Art.Steel ? Art.ClassSign(which) : Art.Skill((which + 1) * 100 + 11);

    /// <param name="yes">The keys that take or refuse an invitation, as they are printed.</param>
    public PartyScreen(Element root, string yes, string no)
    {
        _root = root;
        _list = Ui.Box(root, "mates");
        for (int i = 0; i < Most; i++)
        {
            var box = Ui.Box(_list, "mate gone");
            if (Art.Steel) { Ui.Box(box, "mate-pane").Image = Art.Pane(46, 4, 0); Ui.Box(box, "mate-pane mate-alarm").Image = Art.Pane(46, 5, 1); }
            else Ui.Plate(box, "mate-ground");
            var picture = Ui.Box(box, "mate-picture");
            if (!Art.Steel) Ui.Box(box, "mate-rim");
            var level = Ui.Text(box, "mate-level");
            var lead = Ui.Box(box, "mate-lead gone");
            var body = Ui.Box(box, "mate-body");
            var line = Ui.Box(body, "mate-line");
            var name = Ui.Text(line, "mate-name");
            var role = Ui.Text(line, "mate-role");
            var health = new Bar("lean bar-mate"); body.Add(health);
            var state = Ui.Text(health, "mate-state");
            var mana = new Bar("lean bar-mate-mana"); body.Add(mana);
            var far = Ui.Text(box, "mate-far");
            _frames[i] = new() { Box = box, Picture = picture, Lead = lead, Name = name, Level = level, Role = role, Far = far, State = state, Health = health, Mana = mana };
        }

        _asked = Ui.Box(root, "asked");
        Ui.Plate(_asked, "asked-ground");
        _askedBy = Ui.Text(_asked, "asked-name");
        _askedNote = Ui.Text(_asked, "asked-note");
        _asked.Add(_askedTime = new Bar("bar-asked"));
        var keys = Ui.Box(_asked, "asked-keys");
        Ui.Key(keys, yes, true); Ui.Text(keys, "asked-word", "Join them");
        Ui.Key(keys, no, true); Ui.Text(keys, "asked-word", "No, thanks");

        _menu = Ui.Box(root, "person");
        Ui.Plate(_menu, "asked-ground");
        _menuName = Ui.Text(_menu, "asked-name");
        _menuNote = Ui.Text(_menu, "asked-note");
        Ui.Box(_menu, "rule-thin person-rule");
        for (int i = 0; i < Choices; i++)
        {
            _choices[i] = Ui.Box(_menu, "person-choice gone");
            Ui.Key(_choices[i], Ui.Number(i + 1), true);
            _choiceWords[i] = Ui.Text(_choices[i], "person-word");
        }
    }

    public void SetAway(bool away) => Ui.On(_root, "together-away", away);

    /// <summary>So many others are in the party.</summary>
    public void SetCount(int count) { for (int i = 0; i < Most; i++) Ui.On(_frames[i].Box, "gone", i >= count); }

    /// <summary>When somebody came, went or changed: who stands in this place.</summary>
    public void SetWho(int place, string name, int kind, string role, bool leads)
    {
        var f = _frames[place];
        Ui.Say(f.Name, name);
        Ui.Say(f.Role, role);
        Ui.On(f.Lead, "gone", !leads);
        if (kind != f.Class) { f.Class = kind; f.Picture.Image = Class(kind); }
    }

    /// <param name="health">0 to 1.</param><param name="metres">How far off, below 0 = not said.</param><param name="marked">The player's target.</param>
    public void SetHow(int place, float health, float mana, int level, MateState state, int metres, bool marked)
    {
        var f = _frames[place];
        f.Health.Set(health);
        f.Mana.Set(mana);
        if (level > 0) Ui.Say(f.Level, Ui.Number(level));
        if (state != f.Is)
        {
            f.Is = state;
            for (int i = 1; i < States.Length; i++) Ui.On(f.Box, States[i], i == (int)state);
            Ui.Say(f.State, StateWords[(int)state]);
        }
        if (metres != f.FarSaid) { f.FarSaid = metres; Ui.Say(f.Far, metres < 0 ? "" : metres < 1000 ? Near[metres] : "far"); }
        if (marked != f.Marked) { f.Marked = marked; Ui.On(f.Box, "marked", marked); }
    }

    /// <param name="who">Who asks, or "" for nobody.</param><param name="left">0 to 1 of the time to answer.</param>
    public void SetAsked(string who, string note, float left)
    {
        Ui.On(_asked, "shown", who != "");
        if (who == "") return;
        Ui.Say(_askedBy, who);
        Ui.Say(_askedNote, note);
        _askedTime.Set(left);
    }

    /// <summary>What can be done with somebody: one line for every number key. Null = nobody is asked about.</summary>
    public void SetPerson(string? name, string note, ReadOnlySpan<string> choices)
    {
        Ui.On(_menu, "shown", name != null);
        if (name == null) return;
        Ui.Say(_menuName, name);
        Ui.Say(_menuNote, note);
        for (int i = 0; i < Choices; i++)
        {
            Ui.On(_choices[i], "gone", i >= choices.Length);
            if (i < choices.Length) Ui.Say(_choiceWords[i], choices[i]);
        }
    }
}
