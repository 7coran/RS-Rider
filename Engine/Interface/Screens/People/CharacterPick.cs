using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// Choosing who to play: the player's characters on the right, the chosen one's body in the free middle, which the game draws. Renaming,
/// deleting and bringing back go through here too. It says what was pressed and is shown what became of it. Its look is Look/People.css.
/// </summary>
public sealed class CharacterPick
{
    const float DoubleClick = 0.35f;

    readonly Element _page, _list, _play, _new, _gone, _rename, _delete, _ask, _askYes;
    readonly Label _title, _count, _name, _what, _trouble, _playWord, _goneWord, _empty, _askTitle, _askText, _askTrouble, _askYesWord;
    readonly NameField _typed;
    readonly BodySpace _body;
    readonly Touch _touch = new(), _rows = new(), _asks = new();
    readonly Dictionary<string, Element> _named = [];
    readonly List<Element> _lines = [];
    IReadOnlyList<PersonLine> _people = [];
    IReadOnlyList<GonePerson> _lost = [];
    int _chosen = -1, _most = 10;
    bool _open, _busy, _showGone;
    enum Asking { Nothing, NewName, Deletion }
    Asking _asking;
    string? _nameTrouble = "";
    float _sincePress = 9f;

    public Action<int> Chosen = _ => { };
    /// <summary>Play the chosen one.</summary>
    public Action Play = () => { }, New = () => { }, Leave = () => { };
    /// <summary>A new name for the chosen one is being typed: answer with <see cref="ShowName"/>.</summary>
    public Action<string> NameTyped = _ => { };
    public Action<int, string> Rename = (_, _) => { };
    /// <summary>Which one, and its name as the player typed it.</summary>
    public Action<int, string> Delete = (_, _) => { };
    /// <summary>A place on the list of the deleted.</summary>
    public Action<int> BringBack = _ => { };
    /// <summary>Degrees the body was turned by, and notches of the wheel, up is nearer.</summary>
    public Action<float> Turned { set => _body.Turned = value; }
    public Action<float> Zoomed { set => _body.Zoomed = value; }

    /// <summary>Where the body stands, in points of the panel.</summary>
    public Area Figure => _body.At;
    /// <summary>A name is being typed: the window has to pass letters on.</summary>
    public bool Typing => _open && _asking != Asking.Nothing;

    public CharacterPick(Element screen)
    {
        _page = Ui.Box(screen, "people");
        Ui.Box(_page, "people-shade-right"); Ui.Box(_page, "people-shade-low");
        Ui.Text(_page, "people-game", "Sapien");
        _body = new(_page, _touch);

        var right = Ui.Window(_page, "pick-right", "Characters", out var title);
        _title = title!;
        _count = Ui.Text(title!.Parent, "pick-count");
        _list = Ui.Box(right, "pick-list");
        _empty = Ui.Text(right, "pick-empty gone");
        _new = _named["new"] = Ui.Button(right, "pick-new", "New character");
        _touch.Add(_new, () => New());
        _gone = _named["deleted"] = Ui.Button(right, "pick-gone gone", "");
        _goneWord = (Label)_gone[1];
        _touch.Add(_gone, () => { _showGone = !_showGone; Build(); });

        var low = Ui.Box(_page, "pick-low");
        _name = Ui.Text(low, "pick-name");
        _what = Ui.Text(low, "pick-what");
        _trouble = Ui.Text(low, "pick-trouble");
        _play = _named["play"] = Ui.Button(low, "button-main pick-play off", "Enter the world");
        _playWord = (Label)_play[1];
        _touch.Add(_play, Enter);

        var under = Ui.Box(_page, "pick-under");
        _touch.Add(_named["leave"] = Ui.Button(under, "pick-small", "Quit"), () => Leave());
        _touch.Add(_rename = _named["rename"] = Ui.Button(under, "pick-small", "Rename"), () => Ask(Asking.NewName));
        _touch.Add(_delete = _named["delete"] = Ui.Button(under, "pick-small", "Delete"), () => Ask(Asking.Deletion));

        _ask = Ui.Box(_page, "ask gone");
        Ui.Box(_ask, "ask-veil");
        var window = Ui.Window(_ask, "ask-window", "", out var asked);
        _askTitle = asked!;
        _askText = Ui.Text(window, "ask-text");
        window.Add(_typed = new("", "", CharacterMake.LongestName));
        _askTrouble = Ui.Text(window, "make-word");
        var answers = Ui.Box(window, "ask-answers");
        _asks.Add(_named["no"] = Ui.Button(answers, "ask-answer", "Cancel", "Esc"), () => Ask(Asking.Nothing));
        _askYes = _named["yes"] = Ui.Button(answers, "button-main ask-answer off", "");
        _askYesWord = (Label)_askYes[1];
        _asks.Add(_askYes, Yes);
    }

    PersonLine? Who => (uint)_chosen < (uint)_people.Count ? _people[_chosen] : null;

    /// <summary>Everybody there is. Call it when something of it changed.</summary>
    /// <param name="gone">Those deleted who can still be brought back.</param>
    /// <param name="most">So many characters fit on the account.</param>
    public void Show(IReadOnlyList<PersonLine> people, IReadOnlyList<GonePerson> gone, int most)
    {
        (_people, _lost, _most) = (people, gone, most);
        if (gone.Count == 0) _showGone = false;
        Build();
    }

    /// <summary>Who is chosen, what went wrong (null = nothing), and whether an answer is awaited.</summary>
    public void Show(int chosen, string? trouble, bool busy)
    {
        (_chosen, _busy) = (chosen, busy);
        if (!_showGone) for (int i = 0; i < _lines.Count; i++) Ui.On(_lines[i], "chosen", i == chosen);
        var who = Who;
        Ui.Say(_name, who?.Name ?? "");
        Ui.Say(_what, who == null ? "" : $"Level {who.Level} {who.Race} {who.Class}");
        Ui.Say(_trouble, trouble ?? "");
        Ui.On(_play, "off", busy || who == null);
        Ui.Say(_playWord, busy ? "One moment" : "Enter the world");
        Ui.On(_rename, "off", busy || who == null);
        Ui.On(_delete, "off", busy || who == null);
        Ui.On(_new, "off", busy || _people.Count >= _most);
    }

    /// <summary>How the new name stands: null = it is free, "" = nothing to say yet, otherwise what is wrong with it.</summary>
    public void ShowName(string? trouble) { _nameTrouble = trouble; Tell(); }

    void Build()
    {
        _list.Clear();
        _rows.Clear();
        _lines.Clear();
        Ui.Say(_title, _showGone ? "Deleted" : "Characters");
        Ui.Say(_count, _showGone ? "" : $"{_people.Count} / {_most}");
        Ui.Say(_goneWord, _showGone ? "Back to your characters" : _lost.Count == 1 ? "1 deleted character" : $"{_lost.Count} deleted characters");
        Ui.On(_gone, "gone", _lost.Count == 0);
        Ui.On(_new, "gone", _showGone);
        Ui.On(_empty, "gone", _showGone || _people.Count > 0);
        Ui.Say(_empty, "Nobody yet. Make your first character.");
        for (int i = 0; i < (_showGone ? _lost.Count : _people.Count); i++)
        {
            int k = i;
            var row = Ui.Box(_list, "person");
            Ui.Box(row, "person-light");
            _named["person" + i] = row;
            _lines.Add(row);
            var words = Ui.Box(row, "person-words");
            if (_showGone)
            {
                var g = _lost[i];
                Ui.Text(words, "person-name", g.Name);
                Ui.Text(words, "person-what", $"Level {g.Level} {g.Race} {g.Class}");
                Ui.Text(words, "person-where", g.DaysLeft <= 1 ? "Gone for good tomorrow" : $"{g.DaysLeft} days left");
                _rows.Add(_named["back" + i] = Ui.Button(row, "person-back", "Bring back"), () => { if (!_busy) BringBack(k); });
                continue;
            }
            var p = _people[i];
            Ui.Text(words, "person-name", p.Name);
            Ui.Text(words, "person-what", $"{p.Race} {p.Class}");
            Ui.Text(words, "person-where", p.Where.Length > 0 && p.LastPlayed.Length > 0 ? $"{p.Where}, {p.LastPlayed}" : p.Where + p.LastPlayed);
            Ui.Text(row, "person-level", Ui.Number(p.Level));
            _rows.Add(row, () => Press(k));
        }
        Show(_chosen, _trouble.Text, _busy);
    }

    void Press(int i)
    {
        if (_busy) return;
        bool twice = i == _chosen && _sincePress < DoubleClick;
        _sincePress = 0f;
        if (i != _chosen) Chosen(i);
        else if (twice) Enter();
    }

    void Enter() { if (!_play.Has("off")) Play(); }

    // ---------------------------------------------------------------- renaming and deleting

    void Ask(Asking what)
    {
        if (what != Asking.Nothing && Who == null) return;
        _asking = what;
        _asks.Release();
        Ui.On(_ask, "gone", what == Asking.Nothing);
        if (what == Asking.Nothing) return;
        _typed.Put("");
        _nameTrouble = "";
        string name = Who!.Name;
        Ui.Say(_askTitle, what == Asking.NewName ? "Rename " + name : "Delete " + name);
        Ui.Say(_askText, what == Asking.NewName ? "Type the new name. Everybody will see it from then on."
            : $"{name} and everything they own will be gone. You can bring them back for 30 days. Type {name} to go on.");
        Ui.Say(_askYesWord, what == Asking.NewName ? "Rename" : "Delete");
        Tell();
    }

    void Tell()
    {
        bool deletes = _asking == Asking.Deletion;
        bool can = !_busy && (deletes ? Who is { } w && string.Equals(_typed.Name.Trim(), w.Name, StringComparison.CurrentCultureIgnoreCase) : _nameTrouble == null && _typed.Name.Length > 0);
        Ui.On(_askYes, "off", !can);
        Ui.Say(_askTrouble, deletes ? "" : _nameTrouble ?? (_typed.Name.Length > 0 ? "This name is free." : ""));
        Ui.On(_askTrouble, "bad", _nameTrouble is { Length: > 0 });
        Ui.On(_askTrouble, "good", _nameTrouble == null);
    }

    void Yes()
    {
        if (_askYes.Has("off")) return;
        var (what, name) = (_asking, _typed.Name);
        Ask(Asking.Nothing);
        if (what == Asking.NewName) Rename(_chosen, name); else Delete(_chosen, name);
    }

    // ---------------------------------------------------------------- running

    public bool IsOpen => _open;

    public void SetOpen(bool open)
    {
        if (open == _open) return;
        _open = open;
        Ui.On(_page, "open", open);
        _touch.Release();
        _rows.Release();
        Ask(Asking.Nothing);
        if (_showGone) { _showGone = false; Build(); }
    }

    /// <summary>Once a frame.</summary>
    public void Frame(in Hands hands, float dt)
    {
        if (!_open) return;
        _sincePress += dt;
        if (_asking != Asking.Nothing)
        {
            if (hands.Escape) { Ask(Asking.Nothing); return; }
            _asks.Update(in hands);
            if (_asking == Asking.Nothing) return;
            if (_typed.Keys(in hands, dt)) { _nameTrouble = ""; Tell(); if (_asking == Asking.NewName) NameTyped(_typed.Name); }
            if (hands.Enter) Yes();
            return;
        }
        _touch.Update(in hands);
        _rows.Update(in hands);
        _body.Frame();
        if (hands.Enter && _open) Enter();
    }

    /// <summary>Middle of something by its name, for a script: person0, back0, new, deleted, play, leave, rename, delete, yes, no.</summary>
    public bool TryFind(string name, out Vector2 at)
    {
        at = default;
        if (!_named.TryGetValue(name, out var e) || !e.There) return false;
        at = e.World.Middle;
        return true;
    }
}
