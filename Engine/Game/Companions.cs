using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Player;
using Sapien.Social;

namespace Sapien.Game;

/// <summary>
/// Made-up players beside the real one, on the server inside the game (`-company`): they answer invitations, talk and get hurt, so that
/// everything about other people can be seen and tried alone.
/// </summary>
sealed class Companions
{
    sealed class One { public required Body Body; public required Circle Circle; public required string Name; }
    readonly List<One> _all = [];
    readonly Crowd _crowd;
    readonly Body _me;
    readonly float _yaw;
    int _start;

    static readonly (string name, SkillClass kind, int race, bool woman, float right, float ahead)[] Who =
    [
        ("Mother Ilse", SkillClass.Healing, 4, true, -2.4f, 5.5f), ("Dorrim Ashbeard", SkillClass.Melee, 11, false, 0.4f, 6.5f), ("Skaal", SkillClass.Summoner, 6, false, 3.2f, 6f), ("Oskar", SkillClass.Gunner, 7, false, 5.6f, 8f), ("Veyra", SkillClass.Archer, 12, true, -5.4f, 9f),
    ];

    public Companions(Fight fight, Crowd crowd, Body me, Vector3 at, float yaw)
    {
        (_crowd, _me, _yaw) = (crowd, me, yaw + 180f);
        foreach (var w in Who)
        {
            var kit = StartingKit.Of(w.kind);
            var body = fight.AddPlayer(Realm.On(fight.Solids, at, yaw, w.right, w.ahead) + Vector3.UnitY * 0.1f, yaw + 180f, in kit);
            var one = new One { Body = body, Circle = new(), Name = w.name };
            one.Circle.Write = letter => crowd.Hear(body, letter);
            _all.Add(one);
            crowd.Join(body, -body.Id, w.name, (byte)w.kind);
        }
    }

    /// <summary>Friends on this player's list, and a guild that has been building for some weeks.</summary>
    void Befriend()
    {
        var mine = _crowd.Find(_me)!;
        foreach (var o in _all) mine.Contacts.Friends.Add(new() { Account = _crowd.Find(o.Body)!.Account, Name = o.Name, Note = o == _all[0] ? "heals first, asks later" : "" });
        string[] away = ["Tamsin", "Old Ferro", "Corvin Hale", "Brannoch", "Little Wren", "Ysolde", "Marrow", "Quill", "Hester Vane"];
        for (int i = 0; i < away.Length; i++) mine.Contacts.Friends.Add(new() { Account = 5000 + i, Name = away[i], Note = i == 1 ? "sells good arrows" : "" });
        _all[0].Circle.FoundGuild("Lamplighters");
        if (_crowd.Guilds.Of(_all[0].Body) is not { } house) return;
        long now = _crowd.Clock();
        _all[0].Circle.AskIntoGuild(_all[1].Name); _all[1].Circle.Answer(true);
        _crowd.Guilds.Books.Of(_me)?.Join((long)house.Id);
        for (int i = 0; i < away.Length + 4; i++) house.Builders.Add(new() { Account = (ulong)(5000 + i), Name = i < away.Length ? away[i] : "Builder " + (char)('A' + i - away.Length), Role = i == 1 ? Guild.HouseRole.Officer : Guild.HouseRole.Member });
        house.Builders.Add(new() { Account = (ulong)mine.Account, Name = mine.Name, Role = Guild.HouseRole.Officer });
        for (int week = 9; week >= 0; week--)
            for (int i = 0; i < house.Builders.Count; i++) house.Give(house.Builders[i].Account, (i * 7 + week * 5) % 9 < 6 ? Guild.HouseRules.Share : Guild.HouseRules.Share / 3, now - week * 7 * 86400);
    }

    /// <summary>A letter for one of them. False when it is for somebody else.</summary>
    public bool Post(Body to, ReadOnlySpan<byte> letter)
    {
        foreach (var o in _all) if (o.Body == to) { o.Circle.Read(letter); return true; }
        return false;
    }

    public void Step(int tick, ISolids solids)
    {
        if (_start == 0) { _start = tick; Befriend(); }
        int t = tick - _start;
        foreach (var o in _all) o.Body.Seat.Step(tick, solids);
        // the first three say yes after a breath; the last asks this player herself when they are alone
        for (int i = 0; i < 3; i++) if (_all[i].Circle.AskedBy != "" && t % 30 == 10 * i) _all[i].Circle.Answer(true);
        var last = _all[^1];
        if (t == 60 && _crowd.Find(_me)?.Party == null) last.Circle.Ask(_me.Id);
        switch (t)
        {
            case 90: _all[3].Circle.Say(Channel.Zone, "Anyone for the undercroft tonight? We are two and a very brave dog."); break;
            case 110: _all[1].Circle.Say(Channel.Say, "You there! Is that bow for hire, or only for show?"); break;
            case 150: last.Circle.Whisper(_crowd.Find(_me)!.Name, "psst, the bridge guard pays twice for wolf pelts"); break;
            case 170: _all[0].Circle.Say(Channel.Party, "Full mana, ready when you are."); break;
            case 200: _all[2].Circle.Say(Channel.Yell, "Look out, behind the wagon!"); break;
        }
        if (t == 120) { _all[1].Body.Health = _all[1].Body.MaxHealth / 5; _all[2].Body.Health = _all[2].Body.MaxHealth * 2 / 3; _all[0].Body.Seat.State.Skills.Mana /= 2; }
    }

    public void See(List<BodyNews> into)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            var b = _all[i].Body;
            into.Add(new() { Id = b.Id, Side = b.Side, Race = (byte)Who[i].race, Woman = Who[i].woman, Figure = new() { Race = (PlayRace)Who[i].race, Female = Who[i].woman }, Party = b.Party, Feet = b.Feet, Yaw = _yaw, Health = b.Health, MaxHealth = b.MaxHealth, Grounded = true });
        }
    }
}
