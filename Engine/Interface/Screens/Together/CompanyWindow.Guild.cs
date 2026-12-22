using Sapien.Guild;
using Sapien.Social;

namespace Sapien.Interface;

public sealed partial class CompanyWindow
{
    sealed class Storey { public required Element Box, Mark; public required Label Name, Gives, Needs; }
    readonly Storey[] _storeys = new Storey[HouseRules.Tiers];
    Roll<PersonRow> _folk = null!;
    Element _none = null!, _have = null!, _rankUp = null!, _rankDown = null!, _putOut = null!, _guildField = null!, _raise = null!, _guildLeave = null!, _takeLead = null!;
    Label _guildName = null!, _guildCount = null!, _houseName = null!, _laid = null!, _yard = null!, _builders = null!, _mine = null!, _folkName = null!;
    Bar _laidBar = null!, _mineBar = null!;
    readonly List<GuildLine> _order = [];
    string _member = "", _rankWords = "";

    static readonly string[] Ranks = ["Member", "Officer", "Leader"];
    /// <summary>What every tier adds, in the order of <see cref="HousePerks"/>.</summary>
    static readonly string[] Gives =
    [
        "A travel point and a workbench at home", "A training yard", "You choose the weapon of the free dungeon kit", "Shared Locker, a second travel point, a weekly bounty",
        "A better free kit, quiet dungeon runs, a trader", "The weekly expedition for thirty",
    ];

    void BuildGuild(Element page)
    {
        _none = Ui.Box(page, "company-none");
        Ui.Text(_none, "company-big", "Found a guild");
        Ui.Text(_none, "company-about", "A guild has its own talk, its own Locker and a house in the city that its people build together. A few friends can raise it to a House. A Keep takes thirty people about a year.");
        Field(_none, Tab.Guild, "The name of your guild", "Found it", name => { if (_circle.Guild.Name == "") _circle.FoundGuild(name); else _circle.AskIntoGuild(name); });
        Ui.Text(_none, "company-about", "To join one instead, let one of its officers invite you.");

        _have = Ui.Box(page, "company-have");
        Element left = Ui.Box(_have, "company-left"), right = Ui.Box(_have, "company-right company-house");
        var head = Ui.Box(left, "company-head");
        _guildName = Ui.Text(head, "company-big");
        _guildCount = Ui.Text(head, "company-side");
        left.Add(_folk = new("company-list company-folk", _touch, (box, i) => Person(box, i, _folk, at => { _member = _order[at].Name; ShowGuild(); }), "One moment"));
        _guildField = Ui.Box(left, "");
        var line = Ui.Box(left, "company-line");
        _folkName = Ui.Text(line, "company-side company-who");
        _rankUp = Button(line, "Raise in rank", () => Rank(1));
        _rankDown = Button(line, "Lower in rank", () => Rank(-1));
        _putOut = Twice(line, "Send from the guild", () => { _circle.SendFromGuild(_member); _member = ""; });
        _guildLeave = Twice(line, "Leave the guild", () => { if (Me is { } me) _circle.SendFromGuild(me); });

        Ui.Text(right, "eyebrow", "THE HOUSE");
        Ui.Box(right, "rule-thin");
        _houseName = Ui.Text(right, "company-big");
        for (int i = HouseRules.Tiers - 1; i >= 0; i--)
        {
            var box = Ui.Box(right, "storey");
            var mark = Ui.Box(box, "storey-mark");
            var words = Ui.Box(box, "company-words");
            _storeys[i] = new() { Box = box, Mark = mark, Name = Ui.Text(words, "storey-name", HouseRules.Name(i + 1)), Gives = Ui.Text(words, "company-what", Gives[i]), Needs = Ui.Text(box, "company-side") };
            Ui.Say(_storeys[i].Needs, HouseRules.NeedsBuilders(i + 1) > 1 ? HouseRules.NeedsBuilders(i + 1) + " builders" : "");
        }
        _laid = Ui.Text(right, "company-about company-next");
        right.Add(_laidBar = new Bar("bar-house"));
        _yard = Ui.Text(right, "company-about");
        _builders = Ui.Text(right, "company-about");
        _raise = Button(right, "Call a raising", _circle.StartRaising, "button-main company-raise");
        _mine = Ui.Text(right, "company-about company-next");
        right.Add(_mineBar = new Bar("bar-house"));
        _takeLead = Twice(right, "Take over from the leader", _circle.TakeLead);
        Ui.On(_takeLead, "company-raise", true);
    }

    /// <summary>This player's own name, as the guild knows it.</summary>
    public string? Me;

    void Rank(int by)
    {
        if (_circle.Folk.Find(f => f.Name == _member) is { } f && (int)f.Role + by is >= 0 and <= 2 and var to) _circle.SetRank(f.Name, (HouseRole)to);
        _askedAt = _now - 3.8f;
    }

    static string Shares(int effort) => effort % HouseRules.Share == 0 ? (effort / HouseRules.Share).ToString() : (effort / (float)HouseRules.Share).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    void ShowGuild()
    {
        ref readonly var g = ref _circle.Guild;
        bool none = g.Name == "";
        Ui.On(_none, "gone", !none); Ui.On(_have, "gone", none);
        // one field serves both: a new guild's name, or somebody to invite
        var line = _fields[2].Parent!;
        var home = none ? _none : _guildField;
        if (line.Parent != home) { home.Add(line); _fields[2].Hint = none ? "The name of your guild" : "Somebody to invite"; Ui.Say((Label)line[1][1], none ? "Found it" : "Invite"); }
        if (none) return;
        Ui.On(_guildField, "gone", g.Mine < HouseRole.Officer);
        Ui.Say(_guildName, g.Name);
        int here = 0;
        foreach (var f in _circle.Folk) if (f.Level > 0) here++;
        Ui.Say(_guildCount, $"{here} of {g.Members} here");

        // who is here first, then by rank and by what they gave
        var folk = _order;
        folk.Clear(); folk.AddRange(_circle.Folk);
        folk.Sort((a, b) => (a.Level > 0) != (b.Level > 0) ? (a.Level > 0 ? -1 : 1) : a.Role != b.Role ? b.Role.CompareTo(a.Role) : a.Shares != b.Shares ? b.Shares - a.Shares : string.CompareOrdinal(a.Name, b.Name));
        _folk.Set(folk.Count);
        for (int i = 0; i < folk.Count; i++)
        {
            var (f, row) = (folk[i], _folk[i]);
            Ui.Say(row.Name, f.Name);
            Ui.Say(row.What, f.Level > 0 ? $"{Ranks[(int)f.Role]}, level {f.Level} {ClassOf(f.Class)}" : Ranks[(int)f.Role]);
            Ui.Say(row.Side, f.Shares == 1 ? "1 share" : f.Shares + " shares");
            Ui.On(row.Dot, "here", f.Level > 0);
            Ui.On(_folk.Box(i), "faint", f.Level == 0);
            Ui.On(_folk.Box(i), "chosen", f.Name == _member);
        }
        var chosen = folk.Find(f => f.Name == _member);
        bool own = chosen != null && chosen.Name == Me, over = chosen != null && !own && g.Mine > chosen.Role;
        Ui.Say(_folkName, chosen == null || own ? "" : _member);
        Ui.On(_folkName, "gone", chosen == null || own);
        Ui.On(_rankUp, "gone", !over || g.Mine != HouseRole.Leader);
        Ui.On(_rankDown, "gone", !over || g.Mine != HouseRole.Leader || chosen!.Role == HouseRole.Member);
        Ui.On(_putOut, "gone", !over);
        Ui.On(_guildLeave, "gone", !own && chosen != null);
        _rankWords = chosen?.Role == HouseRole.Officer ? "Hand over the lead" : "Raise in rank";
        Ui.Say((Label)_rankUp[1], _rankWords);

        Ui.Say(_houseName, g.Tier == 0 ? "An empty plot" : HouseRules.Name(g.Tier));
        for (int i = 0; i < _storeys.Length; i++)
        {
            int tier = i + 1;
            var box = _storeys[i].Box;
            Ui.On(box, "built", tier <= g.Tier); Ui.On(box, "rests", tier <= g.Tier && tier > g.Working); Ui.On(box, "next", tier == g.Next && g.Tier < g.Next);
        }
        bool done = g.Tier >= HouseRules.Tiers;
        int from = HouseRules.Total(g.Tier), to = HouseRules.Total(g.Next);
        Ui.Say(_laid, done ? "The Keep is finished." : $"{Shares(g.Laid - from)} of {Shares(to - from)} shares laid for the {HouseRules.Name(g.Next)}");
        _laidBar.Set(done ? 1f : (g.Laid - from) / (float)Math.Max(1, to - from));
        bool raised = !done && g.Next >= HouseRules.FirstRaised;
        Ui.On(_yard, "gone", !raised); Ui.On(_builders, "gone", !raised);
        if (raised)
        {
            Ui.Say(_yard, $"{Shares(g.Yard)} shares wait in the yard for a raising");
            int needs = HouseRules.NeedsBuilders(g.Next), hands = HouseRules.NeedsHands(g.Next);
            Ui.Say(_builders, g.Raising > 0 ? $"A raising is under way: {g.Hands} of {hands} pairs of hands, {g.Raising / 60}:{g.Raising % 60:00} left" : g.Builders < needs ? $"{g.Builders} of the {needs} builders this takes" : $"{hands} people have to work side by side");
            Ui.On(_builders, "bad", g.Builders < needs);
        }
        Ui.On(_raise, "gone", !raised || g.Mine < HouseRole.Officer);
        Ui.On(_raise, "off", g.Raising > 0 || g.Yard == 0 || g.Builders < HouseRules.NeedsBuilders(g.Next));
        Ui.Say(_mine, $"Your share this week: {g.GivenThisWeek * 100 / HouseRules.Share} percent. In all you gave {Shares(g.Given)}.");
        _mineBar.Set(g.GivenThisWeek / (float)HouseRules.Share);
        Ui.On(_takeLead, "gone", g.Mine != HouseRole.Officer);
    }
}
