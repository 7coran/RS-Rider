using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>What is known of the rider's own body and devices: weight, strength and paired devices. Kept beside the save, since it belongs to the person and not to the character.</summary>
public sealed record Person
{
    public float Kilograms { get; init; } = 75; public float Ftp { get; init; } public Mode Mode { get; init; } public BikeSettings Bike { get; init; } = new(); public Old.Wants Wants { get; init; } = new();

    public static Person Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Person>(File.ReadAllText(file)) is { } p ? p with { Wants = p.Wants ?? new(), Bike = p.Bike ?? new(), Mode = p.Mode == Mode.Foot ? Mode.Foot : Mode.Bike } : new() : new(); }
        catch (Exception e) when (e is JsonException or IOException) { return new(); }      // a broken file costs a pairing, never the game
    }
    public void Save(string file)
    {
        try { Rules.Save.Put(file, JsonSerializer.Serialize(this)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn("The settings couldn't be written: " + e.Message); }
    }
}

/// <summary>What moves the rider. The keyboard is no third way: it is always there beside either (<see cref="Begin.Keys"/>).</summary>
public enum Mode : byte { Bike, Foot }
/// <summary>Everybody starts at Home, from where one press rides. Whoever goes on an adventure for the first time is asked the other two on the way.</summary>
public enum Page : byte { Home, Who, Legs }

/// <summary>
/// The first page: on the bike or on foot, whether the bike is there, and two doors, one to a ride and one to the adventure. The city is loaded behind it. The rider
/// doesn't move before a choice was made here, and Esc comes back to it.
/// </summary>
public sealed class Begin(BikeLink bike, OnFoot? foot, KeyLegs legs, Mode mode)
{
    /// <summary>The finished level was not found, so plain shapes are shown: said out loud, or it looks like the game.</summary>
    public bool Grey;
    public Mode At { get; private set; } = mode;
    public bool Open { get; private set; } = true;
    /// <summary>The city stands. <see cref="Waiting"/>: a choice was made before it did.</summary>
    public bool Ready; public bool Waiting { get; private set; } public bool Began { get; private set; }
    /// <summary>A window lies over the page, and whoever pedals behind it opens no door.</summary>
    public bool Covered;
    int _trainer;

    /// <summary>Which page is open, and whether this is somebody's first start.</summary>
    public Page Page { get; private set; } = Page.Home; public bool New { get; private set; }
    public Old.Wants Wants = new(); public Rules.Hero Hero = new();
    /// <summary>The name is being typed: letters are letters then.</summary>
    public bool Writing; public int Row;
    public void Meet(string name = "", Page page = Page.Home) { (New, Page, Writing) = (true, page, page == Page.Who); Hero.Name = name; if (page != Page.Home && Play is { } p) _go = () => { p.Adventure(); if (!Wants.Roams) Deeds.FirstOrDefault()?.Go(); }; }
    /// <summary>To the mirror and back again, with nothing else behind it.</summary>
    public void Mirror() { (Page, Row, _go) = (Page.Who, 1, null); }
    const int LongestName = 12; const string Nameless = "Rider";
    /// <summary>The name is only what we call somebody who gave none, so the first letter takes its place.</summary>
    bool _nobody;

    // ---------- the two doors ----------
    public Play? Play; Action? _go; float _pedals; Quick[]? _rides, _todo;
    /// <summary>What is offered under each door. Looked up once for as long as the page is open, since nothing changes behind it.</summary>
    public Quick[] Rides => Ready ? _rides ??= Play?.QuickRides() ?? [] : []; public Quick[] Deeds => Ready ? _todo ??= Play?.Presets() ?? [] : [];
    /// <summary>Another one of its kind in that place.</summary>
    public void Other(Quick of) { of.Other?.Invoke(); _rides = _todo = null; }
    /// <summary>The page leads on to an adventure, and was not only opened to change something.</summary>
    public bool Asks => _go != null; 
    /// <summary>The door that was taken, now or the last time.</summary>
    public bool Adventures => Wants.Adventures;
    /// <summary>How far the pedals have opened the door they took last time.</summary>
    public float Opening => Math.Clamp(_pedals / 3, 0, 1);
    /// <summary>Off, by one of the doors or straight to something behind it. A ride starts at once. An adventure wants to know first who goes on it, but only once.</summary>
    /// <param name="roams">Which kind of adventure, free-roam or one that leads; left out it is the kind of last time.</param>
    public void Go(bool adventure, Quick? to = null, bool? roams = null)
    {
        if (Waiting || Play is not { } play) return; (Wants.Adventures, Wants.Roams) = (adventure, roams ?? Wants.Roams); _pedals = 0; bool free = Wants.Roams;
        _go = () =>
        {
            if (roams == true && adventure) { play.Adventure(); play.Roam(true, false); return; }
            play.Remember(free); if (!adventure) { play.JustRide(); to?.Go(); return; }
            // the door itself, and pedalling, begin the best adventure there is; whoever is in the middle of a route or a race rides on
            play.Adventure(); (to ?? (free || play.Routes.Now != RouteRide.Stage.None ? null : Deeds.FirstOrDefault()))?.Go();
        };
        if (At == Mode.Bike && !HasBike && Around.Length == 1 && !bike.Settings.Asks && Offered is { } only) bike.Pair(only);        // the only trainer far and wide needs no question
        if (adventure && (New || _nobody || Hero.Name == Nameless) && !Wants.Met) { (Page, Writing, Row) = (Page.Who, true, 0); if (Hero.Name == Nameless) _nobody = true; return; }
        if (Hero.Name.Trim() == "") (Hero.Name, _nobody) = (Nameless, true); Waiting = true;
    }
    public void Type(string? typed, bool erase)
    {
        if (!Writing) return; if (_nobody && (erase || typed?.Length > 0)) (Hero.Name, _nobody) = ("", false); if (erase && Hero.Name.Length > 0) Hero.Name = Hero.Name[..^1];
        foreach (char c in typed ?? "") if (Hero.Name.Length < LongestName && (char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' && Hero.Name != "")) Hero.Name += c;
    }

    /// <summary>What can be chosen about somebody's look, row by row: what it is called, which of how many, their colours or their names, and what choosing does.</summary>
    public IEnumerable<(string Name, int At, uint[]? Colours, string[] Names, Action<int> To)> Rows()
    {
        var (look, who) = (Wants.Look, Wants.Who);
        if (Guise.All.Length > 1) yield return ("Body", Array.IndexOf(Guise.All, who), null, Array.ConvertAll(Guise.All, k => k.Name), i => Wants.Be(Guise.All[i]));
        if (who.Styled > 1) yield return ("Hair", Math.Clamp(look.Hair, 0, who.Styled - 1), null, [.. Enumerable.Range(0, who.Styled).Select(i => who.Styles?.ElementAtOrDefault(i) ?? $"Style {i + 1}")], i => Wants.Look = Wants.Look with { Hair = i });
        for (int k = 0; k < Looks.Hues.Length; k++) if (who.Takes(k)) { int kind = k; var (at, colours) = who.Palette(k); yield return (s_kinds[k], Math.Max(0, Array.IndexOf(at, look[k])), colours, [], i => Wants.Look = Wants.Look.With(kind, at[i])); }
        if (who.Beard) yield return ("Beard", look.Beard ? 1 : 0, null, ["None", "Beard"], i => Wants.Look = Wants.Look with { Beard = i == 1 });
    }
    static readonly string[] s_kinds = ["Hair colour", "Skin", "Jersey", "Shorts"];
    /// <summary>What is being chosen is best seen from close by.</summary>
    public bool Face => Row > 0 && Rows().ElementAtOrDefault(Row - 1).Name is "Hair" or "Hair colour" or "Skin" or "Beard";
    public void Surprise() { if (Guise.All.Length == 0) return; Wants.Body = Guise.All[Random.Shared.Next(Guise.All.Length)].Id; Wants.Look = Wants.Who.Any(Random.Shared); }

    /// <summary>One page on: from the mirror to the legs and into the game, or back to where it was opened from.</summary>
    public void Next()
    {
        if (Page == Page.Who)
        {
            Writing = false; Hero.Name = Hero.Name.Trim(); _nobody = Hero.Name == "" || _nobody; if (_nobody) Hero.Name = Nameless; else Wants.Met = true;
            Page = Asks ? Page.Legs : Page.Home;
        }
        else if (Page == Page.Legs) (Wants.Met, Waiting) = (true, true);
    }
    /// <summary>One page back; false on the first one, where there is nothing behind.</summary>
    public bool Back()
    {
        Writing = false; Waiting = false; if (Page == Page.Home) return false;
        if (Page == Page.Legs) (Page, Writing, Row) = (Page.Who, true, 0); else (Page, _go) = (Page.Home, null); return true;
    }

    public Found[] Around => [.. bike.Around.Where(f => bike.Devices.All(d => d.Address != f.Address)).OrderByDescending(f => f.Signal)];
    public Found? Offered => bike.Suggestion ?? (Around is { Length: > 0 } all && !bike.Devices.Any(d => d.Stage == DeviceStage.Ready) ? all[_trainer % all.Length] : null);
    public DeviceLine[] Paired => [.. bike.Devices.OrderByDescending(d => (d.Can & Parts.Slope) != 0).ThenByDescending(d => (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0)];
    public bool HasBike => bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0);
    public float Kilograms => bike.Rider.Kilograms;
    public string? Trouble => bike.Trouble;
    public BikeNow Now => bike.Now;

    public void Show() { Open = true; Waiting = false; Let(); (_rides, _todo, _go, _pedals, Page) = (null, null, null, 0, Page.Home); bike.Look(At == Mode.Bike); }

    public void Choose(Mode mode) { if (mode == At) return; At = mode; Waiting = false; bike.Look(At == Mode.Bike); if (mode == Mode.Bike && foot is { Busy: true }) foot.Leave(); }
    /// <summary>Yes, that one is mine. Or not, and the next one is shown.</summary>
    public void Mine(bool yes)
    {
        if (yes) { if (Offered is { } it) { bike.Pair(it); (_trainer, Guessed) = (0, null); } return; }
        // taken without a question and wrong: from now on there is always one
        if (Guessed is { } not) { bike.Settings.Asks = true; (Guessed, _trainer) = (null, 0); bike.Forget(not); } else _trainer++;
    }
    /// <summary>The trainer that was connected without asking, until a ride begins on it: the only one around, or by far the nearest.</summary>
    public string? Guessed { get; private set; } string? _seen; float _sure, _alone;
    /// <summary>Nothing was found for so long that looking further needs help.</summary>
    public bool Lost => _alone > 20;
    void Guess(float dt)
    {
        bool looks = Open && At == Mode.Bike && !bike.Devices.Any(d => (d.Can & Parts.Slope) != 0 || d.Stage != DeviceStage.Ready); var it = looks ? bike.Suggestion : null; _alone = looks && Around.Length == 0 ? _alone + dt : 0;
        // two seconds, in which a second trainer has the time to show up
        _sure = it != null && it.Address == _seen ? _sure + dt : 0; _seen = it?.Address; if (_sure < 2 || bike.Settings.Asks) return; bike.Pair(it!); (Guessed, _sure) = (it!.Address, 0);
    }
    public void Weigh(int more) => bike.Rider = bike.Rider with { Kilograms = Math.Clamp(MathF.Round(Kilograms) + more, 30, 200) };
    public void Level(Rules.Difficulty to) { Wants.Level = to; _todo = null; }
    /// <summary>A key or a button of the bike before the mirror. The other pages are walked through like every window.</summary>
    public void Press(Press press)
    {
        if (Page != Page.Who) { if (press == Bike.Press.Back) Back(); else if (press == Bike.Press.Map) Mine(false); return; }
        var rows = Rows().ToArray(); Row = Math.Clamp(Row, 0, rows.Length); int by = press is Bike.Press.Left ? -1 : press is Bike.Press.Right ? 1 : 0;
        if (press == Bike.Press.Ok) Next(); else if (press is Bike.Press.Up) Row = Math.Max(0, Row - 1); else if (press is Bike.Press.Down or Bike.Press.UTurn) Row = Math.Min(rows.Length, Row + 1);
        else if (by != 0 && Row > 0 && rows[Row - 1] is var r && (r.Colours?.Length ?? r.Names.Length) is var of) r.To((r.At + by + of) % of); else if (press == Bike.Press.Back) Back();
        Writing = Page == Page.Who && Row == 0 && press != Bike.Press.Back;
    }

    public void Step(float dt = 1 / 60f)
    {
        Guess(dt); Mount(dt);
        // whoever sits on the bike already need not get off to press a key: three seconds of pedalling open the door of the last time
        _pedals = Open && !Covered && Page == Page.Home && !New && !Waiting && Ready && HasBike && At == Mode.Bike && bike.Now.Cadence > 40 ? _pedals + dt : 0; if (_pedals > 3) Go(Wants.Adventures);
        if (!Open || !Waiting || !Ready) return; var go = _go;
        Guessed = null; (Open, Waiting, Began, New, Page, _go) = (false, false, true, false, Page.Home, null); bike.Look(false);
        if (HasBike) Let(); else Take(); To(At); go?.Invoke();
    }

    // ---------- the bike or the feet, and the keys beside either, at any moment of the ride ----------
    /// <summary>The keys and the mouse move the rider just now, because the legs rest or there is no trainer. Pedals and steps win the moment they move.</summary>
    public bool Keys { get; private set; }
    public bool HasFoot => foot != null;
    /// <summary>Another way of moving from now on.</summary>
    public Action<Mode>? Swapped;
    /// <summary>Whoever got on the bike and pedals plays by bike, and the camera that watched their feet goes off.</summary>
    void Mount(float dt)
    {
        _mounted = At == Mode.Foot && foot is { On: true, Now: OnFoot.Page.None } && bike.Turning > 25 && bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & Parts.Power) != 0) ? _mounted + dt : 0;
        if (_mounted > 3) { _mounted = 0; To(Mode.Bike); if (Keys) Let(); }
    }
    float _mounted;
    void Take() { legs.Take(0, 0); bike.Pretend = legs; Keys = true; }
    void Let() { bike.Pretend = null; Keys = false; }

    /// <summary>Changes how the rider is moved, wherever they are. The camera asks, and takes over with the first steps; until then the ride goes on as it was. Without a trainer the keys play, and it is listened for.</summary>
    public void To(Mode mode)
    {
        if (mode == Mode.Foot && foot == null) return; var was = At; At = mode;
        if (mode == Mode.Foot) { if (!foot!.Busy) foot.Toggle(); }
        else { if (foot is { Busy: true }) foot.Leave(); if (!HasBike && !Keys) Take(); }
        if (was != mode) Swapped?.Invoke(mode);
    }

    /// <summary>In every frame of the ride: the keys act whenever the legs rest.</summary>
    /// <param name="keys">A key that rides is held, or a click sent the rider somewhere.</param>
    public void Ride(bool keys)
    {
        if (Open) return;
        // the camera has its own key and its own way out
        bool feet = foot is { Busy: true }; if (feet && At != Mode.Foot) { At = Mode.Foot; Swapped?.Invoke(At); } else if (!feet && At == Mode.Foot) To(Mode.Bike);
        bike.Afoot = At == Mode.Foot && foot!.Now == OnFoot.Page.None;
        if (Keys) { if (bike.Body != null || bike.Turning > 25) Let(); return; }
        if (!keys || bike.Now.Pedalling || foot != null && foot.Now != OnFoot.Page.None) return;
        foot?.Rest(); Take();
    }
}
