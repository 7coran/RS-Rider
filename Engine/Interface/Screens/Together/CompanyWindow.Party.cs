using Sapien.Social;

namespace Sapien.Interface;

public sealed partial class CompanyWindow
{
    sealed class MateRow { public required Element Box, Picture, Lead; public required Label Name, What, Role; }
    readonly MateRow[] _mates = new MateRow[Party.Most];
    readonly Element[] _roles = new Element[4], _nearRows = new Element[6];
    readonly Label[] _nearNames = new Label[6];
    readonly int[] _nearIds = new int[6];
    Label _partyEmpty = null!, _nearNone = null!, _roleWords = null!;
    Element _lead = null!, _sendOut = null!, _leave = null!, _mateLine = null!;
    int _mate = -1;
    float _nearAt = -9f;

    static readonly string[] RoleWords =
    [
        "You do whatever is needed. The others see no role beside your name.", "You stand in front: you draw the blows and break wind-ups.", "You keep the others standing.", "You bring down what the others hold.",
    ];

    void BuildParty(Element page)
    {
        Element left = Ui.Box(page, "company-left"), right = Ui.Box(page, "company-right");
        Ui.Text(left, "eyebrow", "TOGETHER");
        Ui.Box(left, "rule-thin");
        for (int i = 0; i < _mates.Length; i++)
        {
            int place = i;
            var box = Ui.Box(left, "company-row company-mate gone");
            var picture = Ui.Box(box, "company-picture");
            var lead = Ui.Box(box, "mate-lead gone");
            var words = Ui.Box(box, "company-words");
            _mates[i] = new() { Box = box, Picture = picture, Lead = lead, Name = Ui.Text(words, "company-name"), What = Ui.Text(words, "company-what"), Role = Ui.Text(box, "company-side") };
            _touch.Add(box, () => { _mate = place; _party = -1; });
        }
        _partyEmpty = Ui.Text(left, "company-empty", "You are on your own. Ask somebody: up to five go together, share their tasks and cannot hurt each other.");
        _mateLine = Ui.Box(left, "company-line");
        _lead = Button(_mateLine, "Make leader", () => { if (_mate >= 0) _circle.MakeLeader(_mate); });
        _sendOut = Button(_mateLine, "Send out", () => { if (_mate >= 0) _circle.SendOut(_mate); _mate = -1; });
        _leave = Twice(_mateLine, "Leave the party", _circle.Go);

        Ui.Text(right, "eyebrow", "INVITE");
        Ui.Box(right, "rule-thin");
        Field(right, Tab.Party, "A name", "Invite", _circle.Ask);
        for (int i = 0; i < _nearRows.Length; i++)
        {
            int place = i;
            var row = _nearRows[i] = Ui.Box(right, "company-near gone");
            _nearNames[i] = Ui.Text(row, "company-near-name");
            _touch.Add(Ui.Button(row, "company-do", "Invite"), () => _circle.Ask(_nearIds[place]));
        }
        _nearNone = Ui.Text(right, "company-empty", "Nobody else is near you.");
        Ui.Text(right, "eyebrow company-next", "YOUR PART IN A FIGHT");
        Ui.Box(right, "rule-thin");
        var roles = Ui.Box(right, "company-roles");
        for (int i = 0; i < 4; i++) { var role = (Role)i; _roles[i] = Button(roles, Roles[i], () => _circle.TakeRole(role), "company-role"); }
        _roleWords = Ui.Text(right, "company-about");
    }

    void ShowParty()
    {
        if (_now - _nearAt > 0.5f || _party != _circle.Version)
        {
            _nearAt = _now;
            var near = _near();
            int n = Math.Min(near.Count, _nearRows.Length);
            for (int i = 0; i < _nearRows.Length; i++)
            {
                Ui.On(_nearRows[i], "gone", i >= n);
                if (i < n) { _nearIds[i] = near[i].Id; Ui.Say(_nearNames[i], near[i].Name); }
            }
            Ui.On(_nearNone, "gone", n > 0);
            // level and place of the others change by themselves
            for (int i = 0; i < _circle.Count; i++) Fill(i);
        }
        if (_party == _circle.Version) return;
        _party = _circle.Version;
        int count = _circle.Count;
        if (_mate >= count) _mate = -1;
        for (int i = 0; i < _mates.Length; i++)
        {
            var m = _mates[i];
            Ui.On(m.Box, "gone", i >= count);
            Ui.On(m.Box, "chosen", i == _mate);
            if (i < count) { m.Picture.Image = PartyScreen.Class(_circle.Party[i].Class); Ui.On(m.Lead, "gone", i > 0); Fill(i); }
        }
        Ui.On(_partyEmpty, "gone", count > 0);
        Ui.On(_mateLine, "gone", count == 0);
        bool may = _circle.Leads && _mate > 0;
        Ui.On(_lead, "off", !may);
        Ui.On(_sendOut, "off", !may);
        int mine = count > 0 ? (int)_circle.Party[_circle.Mine].Role : 0;
        for (int i = 0; i < 4; i++) { Ui.On(_roles[i], "off", count == 0); Ui.On(_roles[i], "chosen", count > 0 && i == mine); }
        Ui.Say(_roleWords, count == 0 ? "In a party you can say what the others may count on you for." : RoleWords[mine]);
    }

    readonly (int level, Mood mood)[] _said = new (int, Mood)[Party.Most];
    void Fill(int i)
    {
        ref readonly var f = ref _circle.Party[i];
        var m = _mates[i];
        Ui.Say(m.Name, f.Name);
        Ui.Say(m.Role, f.Role == Role.Any ? "" : Roles[(int)f.Role]);
        if (_said[i] == (f.Level, f.Mood) && _party == _circle.Version) return;
        _said[i] = (f.Level, f.Mood);
        Ui.On(m.Box, "faint", (f.Mood & Mood.Away) != 0);
        Ui.Say(m.What, (f.Mood & Mood.Away) != 0 ? "Away, their place is kept for five minutes" : $"Level {f.Level} {ClassOf(f.Class)}{((f.Mood & Mood.InDungeon) != 0 ? ", in a dungeon" : (f.Mood & Mood.Dead) != 0 ? ", dead" : "")}");
    }
}
