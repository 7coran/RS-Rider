using Sapien.Social;

namespace Sapien.Interface;

public sealed partial class CompanyWindow
{
    sealed class PersonRow { public required Element Dot; public required Label Name, What, Side; }
    Roll<PersonRow> _people = null!;
    bool _ignored;
    string _person = "";
    Element _friendTab = null!, _ignoredTab = null!, _friendSide = null!, _whisper = null!, _invite = null!, _remove = null!, _guildAsk = null!;
    Label _friendName = null!, _friendWhat = null!, _friendNote = null!, _addHead = null!;

    PersonRow Person(Element box, int place, Roll<PersonRow> list, Action<int> press)
    {
        Ui.On(box, "company-row", true);
        var dot = Ui.Box(box, "company-dot");
        var words = Ui.Box(box, "company-words");
        var row = new PersonRow { Dot = dot, Name = Ui.Text(words, "company-name"), What = Ui.Text(words, "company-what"), Side = Ui.Text(box, "company-side") };
        if (list == _people) _named["row" + place] = box;
        list.Reach(box, () => press(place));
        return row;
    }

    void BuildFriends(Element page)
    {
        Element left = Ui.Box(page, "company-left"), right = Ui.Box(page, "company-right");
        var which = Ui.Box(left, "company-which");
        _friendTab = Button(which, "Friends", () => Which(false), "company-small");
        _ignoredTab = Button(which, "Not heard", () => Which(true), "company-small");
        left.Add(_people = new("company-list", _touch, (box, i) => Person(box, i, _people, at => { _person = List[at].Name; ShowFriends(); }), ""));

        _addHead = Ui.Text(right, "eyebrow", "");
        Ui.Box(right, "rule-thin");
        Field(right, Tab.Friends, "A name", "Add", name => { if (_ignored) _circle.Ignore(name); else _circle.Befriend(name); });
        _friendSide = Ui.Box(right, "company-next");
        _friendName = Ui.Text(_friendSide, "company-big");
        _friendWhat = Ui.Text(_friendSide, "company-about");
        _friendNote = Ui.Text(_friendSide, "company-note");
        var buttons = Ui.Box(_friendSide, "company-column");
        _whisper = Button(buttons, "Whisper", () => { string to = Chosen?.As ?? ""; if (to != "") { SetOpen(false); Whisper(to); } }, "button-main");
        _invite = Button(buttons, "Invite to the party", () => { if (Chosen is { Here: true } f) _circle.Ask(f.As); });
        _guildAsk = Button(buttons, "Invite to the guild", () => { if (Chosen is { Here: true } f) _circle.AskIntoGuild(f.As); });
        _remove = Twice(buttons, "Take off the list", () => { if (_ignored) _circle.Unignore(_person); else _circle.Unfriend(_person); _person = ""; });
    }

    List<FriendLine> List => _ignored ? _circle.Ignored : _circle.Friends;
    FriendLine? Chosen => List.Find(f => f.Name == _person);

    void Which(bool ignored) { (_ignored, _person, _askedAt, _lists) = (ignored, "", -99f, -1); _people.Top(); }

    void ShowFriends()
    {
        Ui.On(_friendTab, "chosen", !_ignored); Ui.On(_ignoredTab, "chosen", _ignored);
        Ui.Say(_addHead, _ignored ? "HEAR NOTHING MORE OF" : "ADD A FRIEND");
        _people.Empty = _ignored ? "There is nobody you do not want to hear." : "Nobody yet. Add somebody by name, or press J while you look at them.";
        var list = List;
        _people.Set(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            var (f, row) = (list[i], _people[i]);
            Ui.Say(row.Name, f.Here && f.As != f.Name ? $"{f.Name}, as {f.As}" : f.Name);
            Ui.Say(row.What, f.Here ? $"Level {f.Level} {ClassOf(f.Class)}{(f.Where != "" ? ", " + f.Where : "")}" : _ignored ? "" : f.Elsewhere ? "Playing elsewhere" : "Away");
            Ui.Say(row.Side, f.Note);
            Ui.On(row.Dot, "here", f.Here);
            Ui.On(_people.Box(i), "faint", !f.Here && !_ignored);
            Ui.On(_people.Box(i), "chosen", f.Name == _person);
        }
        var c = Chosen;
        Ui.On(_friendSide, "gone", c == null);
        if (c == null) return;
        Ui.Say(_friendName, c.Name);
        Ui.Say(_friendWhat, _ignored ? "Their words, whispers and invitations do not reach you. They are not told." : c.Here ? $"Level {c.Level} {ClassOf(c.Class)}{(c.Where != "" ? "\n" + c.Where : "")}" : c.Elsewhere ? "Playing on another server" : "Not in the world now");
        Ui.Say(_friendNote, c.Note);
        Ui.On(_whisper, "gone", _ignored); Ui.On(_invite, "gone", _ignored); Ui.On(_guildAsk, "gone", _ignored || _circle.Guild.Name == "");
        Ui.On(_whisper, "off", !c.Here); Ui.On(_invite, "off", !c.Here || _circle.Count > 0 && !_circle.Leads); Ui.On(_guildAsk, "off", !c.Here);
    }
}
