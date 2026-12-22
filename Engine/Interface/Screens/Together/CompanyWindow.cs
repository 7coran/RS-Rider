using Sapien.Guild;
using Sapien.Social;

namespace Sapien.Interface;

/// <summary>Somebody near by who could be asked.</summary>
public readonly record struct Neighbour(int Id, string Name);

/// <summary>
/// The window of people (O): the party, friends and whoever is not heard, and the guild with its house. It reads a <see cref="Circle"/> and
/// writes its letters, nothing else. Its look is Look/Together.css.
/// </summary>
public sealed partial class CompanyWindow
{
    public enum Tab { Party, Friends, Guild }

    readonly Circle _circle;
    readonly Func<IReadOnlyList<Neighbour>> _near;
    readonly Element _page;
    readonly Element[] _tabs = new Element[3], _pages = new Element[3];
    readonly Touch _touch = new();
    readonly NameField[] _fields = new NameField[3];
    Tab _tab;
    /// <summary>The field letters go to, or -1.</summary>
    int _typing = -1;
    float _now, _askedAt = -99f;
    int _party = -1, _lists = -1;

    public bool IsOpen { get; private set; }
    public bool Typing => IsOpen && _typing >= 0;
    /// <summary>Begin a line to somebody; the window has closed.</summary>
    public Action<string> Whisper = _ => { };

    public static readonly string[] Classes = ["Archer", "Gunner", "Melee", "Magic", "Healing", "Summoner"], Roles = ["Any", "Guard", "Mender", "Striker"];
    public static string ClassOf(int kind) => (uint)kind < (uint)Classes.Length ? Classes[kind] : "";

    readonly Label _answer;
    float _answerUntil;

    /// <summary>What came of a wish, said in the window too: it lies over the talk, where the words go otherwise.</summary>
    public void Answer(string words)
    {
        if (!IsOpen) return;
        Ui.Say(_answer, words);
        Ui.On(_answer, "shown", true);
        _answerUntil = _now + 5f;
    }

    public CompanyWindow(Element screen, Circle circle, Func<IReadOnlyList<Neighbour>> near)
    {
        (_circle, _near) = (circle, near);
        _page = Ui.Box(screen, "company");
        var window = Ui.Window(_page, "company-window", null, out _);
        var head = Ui.Box(window, "company-tabs");
        string[] names = ["Party", "Friends", "Guild"];
        for (int i = 0; i < 3; i++)
        {
            var tab = (Tab)i;
            _tabs[i] = Ui.Box(head, "company-tab");
            Ui.Text(_tabs[i], "company-tab-name", names[i]);
            Ui.Box(_tabs[i], "company-tab-line");
            _touch.Add(_tabs[i], () => Turn(tab));
        }
        _answer = Ui.Text(head, "company-said");
        Ui.Key(head, "O");
        Ui.Box(window, "rule");
        for (int i = 0; i < 3; i++) _pages[i] = Ui.Box(window, "company-page gone");
        BuildParty(_pages[0]); BuildFriends(_pages[1]); BuildGuild(_pages[2]);
        Turn(Tab.Party);
    }

    public void SetOpen(bool open)
    {
        if (open != IsOpen) Touch.Sound(open ? HudSound.Open : HudSound.Close);
        IsOpen = open;
        Ui.On(_page, "open", open);
        _touch.Release();
        if (!open) { _answerUntil = 0f; Ui.On(_answer, "shown", false); }
        Listen(-1);
        if (open) (_askedAt, _party, _lists) = (-99f, -1, -1);
    }

    public void Turn(Tab tab)
    {
        _tab = tab;
        for (int i = 0; i < 3; i++) { Ui.On(_tabs[i], "on", i == (int)tab); Ui.On(_pages[i], "gone", i != (int)tab); }
        Listen(-1);
        _askedAt = -99f;
    }

    void Listen(int field)
    {
        _typing = field;
        for (int i = 0; i < 3; i++) if (_fields[i] != null) Ui.On(_fields[i], "listening", i == field);
    }

    /// <summary>A line to type a name in, that listens once it was pressed. Enter does what its button does.</summary>
    NameField Field(Element parent, Tab tab, string hint, string button, Action<string> done)
    {
        var line = Ui.Box(parent, "company-ask");
        var field = _fields[(int)tab] = new NameField("company-field", hint, 24);
        line.Add(field);
        _named["field" + (int)tab] = field;
        _touch.Add(field, () => Listen((int)tab));
        void Do() { string name = field.Name.Trim(); field.Put(""); Listen(-1); if (name != "") done(name); }
        _touch.Add(_named["done" + (int)tab] = Ui.Button(line, "company-do", button), Do);
        _done[(int)tab] = Do;
        return field;
    }
    readonly Action[] _done = new Action[3];

    /// <summary>Once a frame, open or not.</summary>
    /// <param name="next">Tab was pressed: the next page.</param>
    public void Frame(in Hands hands, bool next, float dt)
    {
        _now += dt;
        if (!IsOpen) return;
        if (_answerUntil > 0f && _now > _answerUntil) { _answerUntil = 0f; Ui.On(_answer, "shown", false); }
        if (_typing >= 0)
        {
            _fields[_typing].Keys(in hands, dt);
            if (hands.Enter) _done[_typing]();
            else if (hands.Escape) { Listen(-1); return; }
        }
        else if (hands.Escape) { SetOpen(false); return; }
        else if (next) Turn((Tab)(((int)_tab + 1) % 3));
        if (hands.Down && _typing >= 0 && !_fields[_typing].World.Holds(hands.At)) Listen(-1);
        _touch.Update(in hands);
        if (!IsOpen) return;
        // others come and go: a list on show is asked for again now and then
        if (_now - _askedAt > 4f)
        {
            _askedAt = _now;
            if (_tab == Tab.Friends) _circle.Turn(_ignored ? Page.Ignored : Page.Friends); else if (_tab == Tab.Guild) _circle.Turn(Page.Guild);
        }
        foreach (var calm in _calm) calm();
        switch (_tab)
        {
            case Tab.Party: ShowParty(); break;
            case Tab.Friends: if (_lists != _circle.ListVersion) { _lists = _circle.ListVersion; ShowFriends(); } _people.Frame(); break;
            case Tab.Guild: if (_lists != _circle.ListVersion) { _lists = _circle.ListVersion; ShowGuild(); } _folk.Frame(); break;
        }
    }

    /// <summary>Middle of something by its name, for a script and for pictures.</summary>
    public bool TryFind(string name, out System.Numerics.Vector2 at)
    {
        at = default;
        if (!_named.TryGetValue(name, out var e) || !e.There) return false;
        at = e.World.Middle;
        return true;
    }
    readonly Dictionary<string, Element> _named = [];

    /// <summary>A button known by its words.</summary>
    Element Button(Element parent, string words, Action press, string look = "") { var b = _named[words] = Ui.Button(parent, "company-button " + look, words); _touch.Add(b, press); return b; }

    /// <summary>Does something that cannot be taken back only at the second press.</summary>
    Element Twice(Element parent, string words, Action press)
    {
        Element b = null!;
        float sure = -99f;
        b = Button(parent, words, () =>
        {
            if (_now - sure < 4f) { sure = -99f; Ui.Say((Label)b[1], words); press(); return; }
            sure = _now;
            Ui.Say((Label)b[1], "Press again to be sure");
        });
        _calm.Add(() => { if (sure > -99f && _now - sure >= 4f) { sure = -99f; Ui.Say((Label)b[1], words); } });
        return b;
    }
    readonly List<Action> _calm = [];
}
