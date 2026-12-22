using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Social;
using Mood = Sapien.Social.Mood;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// Other people while playing: the party's frames, invitations, talking, names, and J, which asks what to do with whoever stands before the
/// player. Everything goes through letters to the server (<see cref="Circle"/>); this only shows what came back.
/// </summary>
sealed class Company
{
    public readonly Circle Circle = new();
    readonly GameView _view;
    readonly PartyScreen _party;
    readonly TalkScreen _talk;
    readonly WorldSigns _signs;
    double _now, _nextAsk;
    int _asking;
    bool _asked;
    int _version = -1;

    // an invitation: when it came, and whose it was
    double _askedAt;
    string _askedBy = "", _askedNote = "";

    // whoever is asked about: number in the fight, name, what can be done
    enum Do { Invite, Trade, Whisper, Lead, SendOut, Befriend, Guild, Ignore }
    int _person;
    string _personName = "";
    readonly List<Do> _can = [];
    readonly string[] _words = new string[PartyScreen.Choices];
    IReadOnlyList<BodyNews> _others = [];
    Eye _eye;

    /// <summary>Too short a time to have read an invitation: a J meant for something else does not take it.</summary>
    const double Reads = 0.7;
    const float MenuReach = 30f;

    public bool Typing => _talk.Typing;
    public bool Invited => Circle.AskedBy != "";
    /// <summary>The number keys belong to the menu on somebody.</summary>
    public bool Asks => _person != 0;

    public Company(GameView view, Stage stage, WorldSigns signs)
    {
        (_view, _signs) = (view, signs);
        _party = new(stage.Screen(5, "Hud", "Together"), "J", "Back");
        _talk = new(stage.Screen(12, "Hud", "Together"))
        {
            Heard = v => v switch { Voice.Party => Circle.Count > 0, Voice.Guild => Circle.Guild.Name != "", Voice.Zone => !InDungeon, _ => true },
            Said = (how, to, words) => { if (how == Voice.Whisper) Circle.Whisper(to, words); else Circle.Say((Channel)how, words); },
            Order = Order,
        };
        Circle.Write = letter => view.Write(letter);
        Circle.Heard = (how, name, id, words) =>
        {
            _talk.Hear((Voice)how, name, words);
            if (how is Channel.Say or Channel.Yell or Channel.Party && id != view.Me.Id) _signs.Say(id, words, how == Channel.Yell ? "yell" : how == Channel.Party ? "party" : "");
            if (how == Channel.Whisper) Interface.Touch.Sound(HudSound.Tick);
        };
        Circle.Told = (what, name) =>
        {
            string words = string.Format(TalkRules.Words(what), name);
            _talk.Hear(Voice.Game, "", words);
            Answered(words);
            if (what is Told.RaisingBegins or Told.HouseGrew) Circle.Turn(Page.Guild);
            if (what is Told.CameIn or Told.LineBack) Interface.Touch.Sound(HudSound.Found);
        };
    }

    /// <summary>What the server said to a wish of this player's, for the window that is open.</summary>
    public Action<string> Answered = _ => { };

    /// <summary>The guild plots of this level.</summary>
    public Vector3[] Plots = [];
    /// <summary>Where the guild raises its house and this player's part is not done yet.</summary>
    bool AtRaising
    {
        get
        {
            ref readonly var g = ref Circle.Guild;
            if (g.Raising <= 0 || g.Strokes >= Guild.HandWork.Whole || InDungeon) return false;
            foreach (var p in Plots) if (Vector3.DistanceSquared(p, _view.Me.Feet) < GuildHall.AtHouseReach * GuildHall.AtHouseReach) return true;
            return false;
        }
    }
    public string? Prompt => AtRaising ? _raising[Math.Clamp(Circle.Guild.Strokes, 0, Guild.HandWork.Whole)] : null;
    static readonly string[] _raising = [.. Enumerable.Range(0, Guild.HandWork.Whole + 1).Select(i => $"Work at the raising, {i} of {Guild.HandWork.Whole}")];

    bool InDungeon => _view.Deep is { Below: true };

    public bool IsMate(int id) { for (int i = 0; i < Circle.Count; i++) if (i != Circle.Mine && Circle.Party[i].Id == id) return true; return false; }

    public string NameOf(int id) => Circle.NameOf(id) switch { null => "", "" => Crowd.Stranger, var name => name };

    public void SetAway(bool away) { _party.SetAway(away); _talk.SetAway(away); }

    /// <summary>What a key means here while playing. True when it was for this and nothing else shall hear it.</summary>
    public bool Keys(Window w)
    {
        bool Hit(SDL.SDL_Scancode k) => w.Pressed.Contains(k);
        if (Hit(SDL_SCANCODE_RETURN) || Hit(SDL_SCANCODE_KP_ENTER)) { Close(); _talk.Begin(); return true; }
        if (Circle.AskedBy != "" && _now - _askedAt > Reads)
        {
            if (Hit(SDL_SCANCODE_J)) { Circle.Answer(true); return true; }
            if (Hit(SDL_SCANCODE_BACKSPACE)) { Circle.Answer(false); return true; }
        }
        if (Asks)
        {
            if (Hit(SDL_SCANCODE_J) || Hit(SDL_SCANCODE_ESCAPE)) { Close(); return true; }
            for (int i = 0; i < _can.Count; i++) if (Hit(SDL_SCANCODE_1 + i)) { Choose(_can[i]); return true; }
        }
        else if (Hit(SDL_SCANCODE_J)) { Ask(Before()); return true; }
        if (Hit(SDL_SCANCODE_E) && AtRaising) Circle.WorkAtRaising();
        return false;
    }

    /// <summary>Nobody waits for an answer or stands where the player looks: J is free for something else.</summary>
    public bool Alone => Circle.AskedBy == "" && !Asks && Before() == 0;

    /// <summary>Who stands where the player looks: the one locked, or the nearest to the middle of the picture.</summary>
    int Before()
    {
        (int id, float best) = (0, 0.985f);
        foreach (var o in _others)
        {
            if (o.Side != Side.Players || o.Kind != default || o.Foe.Id != 0) continue;
            var d = o.Feet + Vector3.UnitY * 1.2f - _eye.At;
            float far = d.Length();
            if (far > MenuReach || far < 0.1f) continue;
            // near by a body fills more of the picture
            float straight = Vector3.Dot(d / far, _view.Camera.Ahead) + 0.1f / MathF.Max(1f, far);
            if (o.Id == _view.Controls.Target) straight = 2f;
            if (straight > best) (id, best) = (o.Id, straight);
        }
        return id;
    }

    /// <summary>What can be done with somebody.</summary>
    public void Ask(int id)
    {
        if (id == 0) return;
        (_person, _personName) = (id, NameOf(id));
        _can.Clear();
        bool known = _personName != "" && _personName != Crowd.Stranger;
        if (IsMate(id))
        {
            _can.Add(Do.Trade); _can.Add(Do.Whisper);
            if (Circle.Leads) { _can.Add(Do.Lead); if (!InDungeon) _can.Add(Do.SendOut); }
        }
        else
        {
            if (!InDungeon) _can.Add(Do.Invite);
            _can.Add(Do.Trade);
            if (known) { _can.Add(Do.Whisper); if (!Circle.Friends.Exists(f => f.As == _personName || f.Name == _personName)) _can.Add(Do.Befriend); if (Circle.Guild.Mine >= Guild.HouseRole.Officer) _can.Add(Do.Guild); _can.Add(Do.Ignore); }
        }
        for (int i = 0; i < _can.Count; i++) _words[i] = _can[i] switch { Do.Invite => "Invite to the party", Do.Trade => "Trade", Do.Whisper => "Whisper", Do.Lead => "Make leader", Do.Befriend => "Add to your friends", Do.Guild => "Invite to the guild", Do.Ignore => "Hear nothing more of them", _ => "Send out of the party" };
        Interface.Touch.Sound(HudSound.Tick);
    }

    void Close() => _person = 0;

    readonly List<Neighbour> _near = [];
    /// <summary>Who stands near and could be asked along.</summary>
    public IReadOnlyList<Neighbour> Near()
    {
        _near.Clear();
        foreach (var o in _others)
            if (o.Side == Side.Players && o.Kind == default && o.Foe.Id == 0 && !IsMate(o.Id) && Vector3.Distance(o.Feet, _view.Me.Feet) < Crowd.AskReach && NameOf(o.Id) is var name && name != "" && name != Crowd.Stranger) _near.Add(new(o.Id, name));
        return _near;
    }

    /// <summary>Begins a whisper.</summary>
    /// <summary>A line from the game itself among what people say.</summary>
    public void Tell(string words) => _talk.Hear(Voice.Game, "", words);
    public void Talk(string to) => _talk.Begin(to);

    /// <summary>What this player is called here, once it is known.</summary>
    public string? MyName => Circle.NameOf(_view.Me.Id);

    void Choose(Do what)
    {
        int id = _person, place = Place(id);
        Close();
        Interface.Touch.Sound(HudSound.Tick);
        switch (what)
        {
            case Do.Invite: Circle.Ask(id); break;
            case Do.Trade: _view.Trade.Ask(Loot.TradeOp.Invite, id); break;
            case Do.Whisper: _talk.Begin(_personName); break;
            case Do.Befriend: Circle.Befriend(_personName); break;
            case Do.Guild: Circle.AskIntoGuild(id); break;
            case Do.Ignore: Circle.Ignore(_personName); break;
            case Do.Lead: if (place >= 0) Circle.MakeLeader(place); break;
            case Do.SendOut: if (place >= 0) Circle.SendOut(place); break;
        }
    }

    int Place(int id) { for (int i = 0; i < Circle.Count; i++) if (Circle.Party[i].Id == id) return i; return -1; }

    bool Order(string word, string rest)
    {
        switch (word)
        {
            case "invite" or "inv": if (rest != "") Circle.Ask(rest); return true;
            case "friend": if (rest != "") Circle.Befriend(rest); return true;
            case "ignore": if (rest != "") Circle.Ignore(rest); return true;
            case "unignore": if (rest != "") Circle.Unignore(rest); return true;
            case "leave": Circle.Go(); return true;
            case "join": if (Circle.AskedBy != "") Circle.Answer(true); return true;
            case "role": if (Enum.TryParse<Role>(rest, true, out var role)) Circle.TakeRole(role); return true;
            default: return false;
        }
    }

    /// <summary>Everybody in sight, once a picture.</summary>
    public void See(IReadOnlyList<BodyNews> others, in Eye eye)
    {
        (_others, _eye) = (others, eye);
        if (_person != 0)
        {
            bool there = false;
            foreach (var o in others) if (o.Id == _person && Vector3.Distance(o.Feet, _view.Me.Feet) < MenuReach + 5f) there = true;
            if (!there) Close();
        }
        if (Wanted == "party")
        {
            if (_now > _nextAsk && Circle.Count < 4) foreach (var o in others) if (o.Side == Side.Players && !IsMate(o.Id) && NameOf(o.Id) != "") { Circle.Ask(o.Id); _nextAsk = _now + 0.6; if ((_asking = (_asking + 1) % 3) == 0) break; }
        }
        else if (Wanted != "" && _now > 1.5)
        {
            int near = 0; float best = MenuReach;
            foreach (var o in others) if (o.Side == Side.Players && !IsMate(o.Id) && Vector3.Distance(o.Feet, _view.Me.Feet) is var d && d < best) (near, best) = (o.Id, d);
            if (near != 0 && NameOf(near) != "") { if (Wanted == "person") Ask(near); else _talk.Begin(); Wanted = ""; }
        }
        Mates(others);
    }

    static readonly string[] Roles = ["", "Guard", "Mender", "Striker"];

    void Mates(IReadOnlyList<BodyNews> others)
    {
        int place = 0;
        bool anew = _version != Circle.Version;
        if (anew) { _version = Circle.Version; _party.SetCount(Math.Max(0, Circle.Count - 1)); }
        var here = _view.Me.Feet;
        for (int i = 0; i < Circle.Count; i++)
        {
            if (i == Circle.Mine) continue;
            ref readonly var f = ref Circle.Party[i];
            if (anew) _party.SetWho(place, f.Name, f.Class, Roles[(int)f.Role], i == 0);
            (int health, int most, bool down) = (f.Health, f.MaxHealth, false);
            var at = f.At;
            // whoever is in sight is known better than by letter
            if (f.Id != 0) for (int k = 0; k < others.Count; k++) if (others[k].Id == f.Id) { (health, most, down, at) = (others[k].Health, others[k].MaxHealth, others[k].Down, others[k].Feet); break; }
            float part = most > 0 ? Math.Clamp(health / (float)most, 0f, 1f) : 0f;
            bool away = (f.Mood & Mood.Away) != 0, below = (f.Mood & Mood.InDungeon) != 0;
            var state = away ? MateState.Away : (f.Mood & Mood.Dead) != 0 ? MateState.Dead : down ? MateState.Down : below != InDungeon ? below ? MateState.Below : MateState.Fine : part < 0.3f ? MateState.Low : MateState.Fine;
            _party.SetHow(place++, away ? 0f : part, away ? 0f : f.Mana, f.Level, state, away || below != InDungeon ? -1 : (int)Vector3.Distance(here, at), f.Id != 0 && f.Id == _view.Controls.Target);
        }
    }

    public void Frame(in Hands hands, bool next, float dt)
    {
        _now += dt;
        // the lists are wanted once before any window shows them: who is a friend, whether there is a guild
        if (!_asked && _now > 1) { _asked = true; Circle.Turn(Page.Friends); Circle.Turn(Page.Guild); }
        Circle.Frame(_now);
        if (_askedBy != Circle.AskedBy)
        {
            (_askedBy, _askedAt) = (Circle.AskedBy, _now);
            _askedNote = Circle.AskedGuild != "" ? $"invites you into the guild {Circle.AskedGuild}" : Circle.AskedParty > 1 ? $"invites you to their party of {Circle.AskedParty}" : "wants to go on together with you";
            if (_askedBy != "") Interface.Touch.Sound(HudSound.Found);
        }
        _party.SetAsked(_askedBy, _askedNote, 1f - (float)((_now - _askedAt) / Math.Max(1, Circle.AskedFor)));
        _party.SetPerson(_person != 0 ? _personName : null, "What now?", _words.AsSpan(0, _can.Count));
        _talk.Frame(in hands, next, dt);
    }

    /// <summary>For pictures: "talk" opens the line for talking, "person" asks about whoever stands nearest, as soon as somebody does, "party" gathers one.</summary>
    public string Wanted = "";
}
