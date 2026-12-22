using System.Numerics;
using Sapien.Abilities;
using Sapien.Accounts;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Player;
using Sapien.Skills;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>Feeds the two screens before the game from the <see cref="Entrance"/>, and hands it what was pressed on them.</summary>
sealed class EntranceScreens
{
    readonly Entrance _entrance;
    readonly CharacterMake _make;
    readonly CharacterPick _pick;
    readonly Stage _stage;
    static readonly Colour[] Skins = [.. Draft.SkinTones.Select(c => new Colour(c.r, c.g, c.b))], Hairs = [.. Draft.HairTones.Select(c => new Colour(c.r, c.g, c.b))];
    readonly SliderChoice[] _sliders = new SliderChoice[Draft.Sliders];
    PickChoice[] _picks = [];
    int _version = -1, _list = -1;
    (int chosen, string trouble, bool busy) _picked = (-2, "", false);
    (string? trouble, bool busy) _named = ("", false);
    string? _renamed = "";

    public EntranceScreens(Stage stage, Entrance entrance)
    {
        (_stage, _entrance) = (stage, entrance);
        var races = Enumerable.Range(1, (int)PlayRace.Count - 1).Select(r => new RaceChoice(RaceWords.Name((PlayRace)r), RaceWords.About((PlayRace)r), entrance.Playable((PlayRace)r))).ToArray();
        // the first skill of offence stands for the class
        var classes = Enumerable.Range(0, RaceWords.Classes).Select(c => new ClassChoice(RaceWords.Name((SkillClass)c), RaceWords.About((SkillClass)c), 100 * c + 111)).ToArray();
        _make = new(stage.Screen(60, "Menu", "People"), races, classes)
        {
            RaceChosen = r => Change(d => d.Choose((PlayRace)(r + 1), d.Figure.Female)), WomanChosen = w => Change(d => d.Choose(d.Figure.Race, w)), ClassChosen = c => Change(d => d.Class = (SkillClass)c),
            Slid = (i, to) => Change(d => d.Slide(i, to)), Picked = (i, to) => Change(d => Pick(d, i, to)), Random = () => { entrance.Randomize(); ShowDraft(); },
            NameTyped = entrance.Typed, Armour = on => entrance.Armoured = on, Turned = entrance.Turned, Zoomed = entrance.Zoomed, Create = entrance.Create, Back = entrance.Back,
        };
        _pick = new(stage.Screen(60, "Menu", "People"))
        {
            Chosen = entrance.Choose, Play = entrance.Enter, New = entrance.Begin, Leave = entrance.Back, NameTyped = entrance.Typed, Rename = entrance.Rename, Delete = entrance.Delete, BringBack = entrance.BringBack,
            Turned = entrance.Turned, Zoomed = entrance.Zoomed,
        };
    }

    void Change(Action<Draft> how) { if (_entrance.New is not { } d) return; how(d); ShowDraft(); }

    static void Pick(Draft d, int line, int to)
    {
        if (line < d.Choices.Count) d.Pick(line, to);
        else if (line == d.Choices.Count) d.Figure.Skin = (byte)to;
        else d.Figure.HairTone = (byte)to;
    }

    public void ShowDraft()
    {
        var d = _entrance.New!;
        _make.Show((int)d.Figure.Race - 1, d.Figure.Female, (int)d.Class);
        for (int i = 0; i < _sliders.Length; i++) _sliders[i] = new(i < Draft.Sliders - 1 ? "Body" : "Head", Draft.SliderNames[i], d.Slider(i));
        if (_version != d.Version || _picks.Length != d.Choices.Count + 2) { _version = d.Version; _picks = new PickChoice[d.Choices.Count + 2]; }
        for (int i = 0; i < d.Choices.Count; i++) _picks[i] = new("Head", d.Choices[i].Name, d.Choices[i].Names, null, d.Picked(i));
        _picks[^2] = new("Colour", "Skin", null, Skins, d.Figure.Skin);
        _picks[^1] = new("Colour", "Hair colour", null, Hairs, d.Figure.HairTone);
        _make.Show(_sliders, _picks);
    }

    /// <summary>Where the body stands on the screen that is open.</summary>
    public Area Figure => _make.IsOpen ? _make.Figure : _pick.IsOpen ? _pick.Figure : default;
    /// <summary>Letters go into a name.</summary>
    public bool Typing => _make.IsOpen || _pick.Typing;
    public bool TryFind(string name, out Vector2 at) => _make.IsOpen ? _make.TryFind(name, out at) : _pick.TryFind(name, out at);

    public static Hands Read(Window w, Stage stage) => new()
    {
        At = w.Point * stage.Size, Down = w.FirePressed, Up = w.FireReleased, Right = w.AimPressed, Wheel = w.Wheel, Escape = w.Pressed.Contains(SDL_SCANCODE_ESCAPE),
        Enter = w.Pressed.Contains(SDL_SCANCODE_RETURN) || w.Pressed.Contains(SDL_SCANCODE_KP_ENTER), Back = w.Back, Typed = w.Typed,
    };

    /// <summary>Once a picture, after <see cref="Entrance.Frame"/>.</summary>
    public void Frame(in Hands hands, float dt)
    {
        bool making = _entrance.Ready && _entrance.New != null, picking = _entrance.Ready && !making;
        if (making && !_make.IsOpen)
        {
            _pick.SetOpen(false);
            _make.SetOpen(true);
            _entrance.Armoured = true;
            (_version, _named) = (-1, ("", false));
            ShowDraft();
        }
        if (picking && !_pick.IsOpen) { _make.SetOpen(false); _pick.SetOpen(true); _entrance.Armoured = false; }
        if (making)
        {
            // a refusal of the whole character is shown where the name's troubles are, until something else is typed
            var now = (_entrance.Trouble != "" ? _entrance.Trouble : _entrance.NameFree ? null : _entrance.NameTrouble, _entrance.Busy && _entrance.Making);
            if (now != _named) { _named = now; _make.Show(now.Item1, now.Item2); }
        }
        else if (picking)
        {
            if (_list != _entrance.Lists) { _list = _entrance.Lists; List(); }
            var now = (_entrance.Chosen, _entrance.Trouble, _entrance.Busy && !_pick.Typing);
            if (now != _picked) { _picked = now; _pick.Show(now.Item1, now.Item2 == "" ? null : now.Item2, now.Item3); }
            string? name = _entrance.NameFree ? null : _entrance.NameTrouble;
            if (_pick.Typing && name != _renamed) _pick.ShowName(name);
            _renamed = _pick.Typing ? name : "";
        }
        _make.Frame(in hands, dt);
        _pick.Frame(in hands, dt);
    }

    /// <summary>The game begins: both go.</summary>
    public void Close() { _make.SetOpen(false); _pick.SetOpen(false); }

    void List()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _pick.Show([.. _entrance.Here.Select(c => new PersonLine(c.Who.Name, RaceWords.Name(c.Who.Figure.Race), RaceWords.Name(c.Who.Class), c.Level, c.Playing ? "In the world" : c.Where ?? "", c.Played == 0 ? "never played" : Ago(now - c.Played)))],
            [.. _entrance.Gone.Select(c => new GonePerson(c.Who.Name, RaceWords.Name(c.Who.Figure.Race), RaceWords.Name(c.Who.Class), c.Level, (c.Left + 86399) / 86400))], AccountSave.Most);
        _picked = (-2, "", false);
    }

    /// <summary>How long ago, as one would say it.</summary>
    public static string Ago(long seconds) => seconds switch
    {
        < 120 => "just now", < 7200 => $"{seconds / 60} minutes ago", < 86400 => $"{seconds / 3600} hours ago", < 2 * 86400 => "yesterday", < 14 * 86400 => $"{seconds / 86400} days ago",
        < 60L * 86400 => $"{seconds / (7 * 86400)} weeks ago", _ => $"{seconds / (30L * 86400)} months ago",
    };
}
