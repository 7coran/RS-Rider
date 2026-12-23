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
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Person>(File.ReadAllText(file)) ?? new() : new(); }
        catch (Exception e) when (e is JsonException or IOException) { return new(); }      // a broken file costs a pairing, never the game
    }
    public void Save(string file)
    {
        try { Rules.Save.Put(file, JsonSerializer.Serialize(this)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn("The settings couldn't be written: " + e.Message); }
    }
}

public enum Mode : byte { Bike, Foot, Keys }
/// <summary>Whoever is new goes through the first four; everybody else starts at Home, where all of it fits on one page.</summary>
public enum Page : byte { How, Who, Legs, Plays, Home }

/// <summary>
/// The first page: how somebody wants to ride today, whether their bike is there, and what they weigh. The city is loaded behind it. The rider doesn't move
/// before a choice was made here, and Esc comes back to it.
/// </summary>
public sealed class Begin(BikeLink bike, OnFoot? foot, KeyLegs legs, Mode mode)
{
    /// <summary>The finished level was not found, so plain shapes are shown: said out loud, or it looks like the game.</summary>
    public bool Grey;
    public Mode At { get; private set; } = mode;
    public bool Open { get; private set; } = true;
    /// <summary>The city stands. <see cref="Waiting"/>: a choice was made before it did.</summary>
    public bool Ready; public bool Waiting { get; private set; } public bool Began { get; private set; }
    int _trainer;

    /// <summary>Which page is open, and whether this is somebody's first start.</summary>
    public Page Page { get; private set; } = Page.Home; public bool New { get; private set; }
    public Old.Wants Wants = new(); public Rules.Hero Hero = new();
    /// <summary>The name is being typed: letters are letters then.</summary>
    public bool Writing; public int Row;
    public void Meet(string name = "", Page page = Page.How) { (New, Page, Writing) = (true, page, page == Page.Who); Hero.Name = name; }
    /// <summary>Back to the mirror, from the page everybody knows.</summary>
    public void Mirror() { Page = Page.Who; Row = 1; }
    const int LongestName = 12;
    /// <summary>The name is only what we call somebody who gave none, so the first letter takes its place.</summary>
    bool _nobody;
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

    /// <summary>One page on, or into the game from the last.</summary>
    public void Next()
    {
        switch (Page)
        {
            case Page.Who: Writing = false; Hero.Name = Hero.Name.Trim(); if (Hero.Name == "") (Hero.Name, _nobody) = ("Rider", true); Page = New ? Page.Legs : Page.Home; break;
            case Page.How: if (At == Mode.Bike && !HasBike) { if (Offered is { } f) { bike.Pair(f); _trainer = 0; } } else (Page, Writing, Row) = (Page.Who, true, 0); break;
            case Page.Legs: Page = Page.Plays; break;
            default: if (Page == Page.Home && At == Mode.Bike && !HasBike) { if (Offered is { } g) { bike.Pair(g); _trainer = 0; } break; } Waiting = true; break;
        }
    }
    /// <summary>One page back; false on the first one, where there is nothing behind.</summary>
    public bool Back()
    {
        Writing = false;
        if (!New) { bool was = Page != Page.Home; if (was) Next(); return was; }
        if (Page is Page.How or Page.Home) return false; Page--; if (Page == Page.Who) (Writing, Row) = (true, 0); Waiting = false; return true;
    }

    public Found[] Around => [.. bike.Around.Where(f => bike.Devices.All(d => d.Address != f.Address)).OrderByDescending(f => f.Signal)];
    public Found? Offered => bike.Suggestion ?? (Around is { Length: > 0 } all && !bike.Devices.Any(d => d.Stage == DeviceStage.Ready) ? all[_trainer % all.Length] : null);
    public DeviceLine[] Paired => [.. bike.Devices.OrderByDescending(d => (d.Can & Parts.Slope) != 0).ThenByDescending(d => (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0)];
    public bool HasBike => bike.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & (Parts.Power | Parts.Cadence | Parts.Speed)) != 0);
    public float Kilograms => bike.Rider.Kilograms;
    public string? Trouble => bike.Trouble;
    public BikeNow Now => bike.Now;

    public void Show() { Open = true; Waiting = false; bike.Pretend = null; bike.Look(At == Mode.Bike); }

    public void Choose(Mode mode) { if (mode == At) return; At = mode; Waiting = false; bike.Look(At == Mode.Bike); }
    public void Press(Press press)
    {
        if (Page == Page.Who)
        {
            var rows = Rows().ToArray(); Row = Math.Clamp(Row, 0, rows.Length); int by = press is Bike.Press.Left ? -1 : press is Bike.Press.Right ? 1 : 0;
            if (press == Bike.Press.Ok) Next(); else if (press is Bike.Press.Up) Row = Math.Max(0, Row - 1); else if (press is Bike.Press.Down or Bike.Press.UTurn) Row = Math.Min(rows.Length, Row + 1);
            else if (by != 0 && Row > 0 && rows[Row - 1] is var r && (r.Colours?.Length ?? r.Names.Length) is var of) r.To((r.At + by + of) % of); else if (press == Bike.Press.Back) Back();
            Writing = Row == 0 && press != Bike.Press.Ok; return;
        }
        if (New && press == Bike.Press.Back) { Back(); return; }
        if (Page == Page.Legs && press is Bike.Press.Left or Bike.Press.Right) { Wants.Level = (Rules.Difficulty)Math.Clamp((int)Wants.Level + (press == Bike.Press.Left ? -1 : 1), 0, 3); return; }
        if (Page is Page.Legs or Page.Plays && press is Bike.Press.Left or Bike.Press.Right) return;
        switch (press)
        {
            case Bike.Press.Left or Bike.Press.Right: At = (Mode)(((int)At + (press == Bike.Press.Left ? 2 : 1)) % 3); Waiting = false; bike.Look(At == Mode.Bike); break;
            case Bike.Press.Up: bike.Rider = bike.Rider with { Kilograms = MathF.Min(200, MathF.Round(Kilograms) + 1) }; break;
            case Bike.Press.Down or Bike.Press.UTurn: bike.Rider = bike.Rider with { Kilograms = MathF.Max(30, MathF.Round(Kilograms) - 1) }; break;
            case Bike.Press.Map: _trainer++; break;
            case Bike.Press.Ok: Next(); break;
        }
    }

    public void Step()
    {
        // whoever sits on the bike already need not get off to press a key
        if (Open && Page is Page.Home or Page.Plays && At == Mode.Bike && HasBike && Ready && bike.Now.Cadence > 40) Waiting = true;
        if (!Open || !Waiting || !Ready) return;
        (Open, Waiting, Began, New, Page) = (false, false, true, false, Page.Home); bike.Look(false);
        _under = HasBike ? Mode.Bike : Mode.Keys; bike.Pretend = _under == Mode.Keys ? legs : null; To(At);
    }

    // ---------- the bike, the feet and the keys, changed at any moment of the ride ----------
    /// <summary>What moves the rider while the camera is off, or not looking yet.</summary>
    Mode _under; Mode? _picked; float _rests, _turns, _still, _held; bool _off;
    /// <summary>The way that is lit on the screen: the chosen one, or one that a key is just passing over.</summary>
    public Mode Lit => _picked ?? At; public bool HasFoot => foot != null;
    /// <summary>Another way of moving from now on. Tells which, and whether the game noticed it by itself.</summary>
    public Action<Mode, bool>? Swapped;

    /// <summary>Changes how the rider is moved, at once and wherever they are. What they had of speed goes on; the camera asks, and takes over only once it sees somebody.</summary>
    public void To(Mode mode, bool alone = false)
    {
        if (mode == Mode.Foot && foot == null) return; var was = At; _picked = null; _turns = _still = _held = 0;
        if (mode == Mode.Foot) { if (!foot!.Busy) foot.Toggle(); }
        else
        {
            var now = bike.Now; if (foot is { Busy: true }) foot.Leave(); if (mode == Mode.Keys && !alone) foot?.StopLean(); _under = mode;
            // whoever takes the keys while the pedals still turn meant it: those have to rest once before they count again
            _off = bike.Turning < 20; if (mode == Mode.Bike) bike.Pretend = null; else if (bike.Pretend != legs) { legs.Take(now.Effort, now.Cadence); bike.Pretend = legs; }
        }
        At = mode; if (was != mode) Swapped?.Invoke(mode, alone);
    }
    /// <summary>One key goes round the three. The camera waits a moment, since somebody may only be passing by.</summary>
    public void Round()
    {
        var to = Lit; do to = (Mode)(((int)to + 1) % 3); while (to == Mode.Bike && !HasBike || to == Mode.Foot && foot == null);
        if (to == Mode.Foot) (_picked, _rests) = (to, 0); else To(to);
    }

    /// <summary>In every frame of the ride: notices whoever sits down on the bike, or takes the keyboard because nothing else moves.</summary>
    /// <param name="more">The key for more is held.</param>
    public void Ride(float dt, bool more)
    {
        if (Open) return;
        // the camera has its own key and its own way out
        bool feet = foot is { Busy: true }; if (feet && At != Mode.Foot) { (At, _picked) = (Mode.Foot, null); Swapped?.Invoke(At, false); } else if (!feet && At == Mode.Foot) To(_under);
        if (_picked is { } p && (_rests += dt) > 1.2f) To(p);
        if (foot != null && foot.Now != OnFoot.Page.None) { _turns = _still = _held = 0; return; }
        if (At == Mode.Keys) { float real = bike.Turning; if (real < 20) _off = true; _turns = _off && real > 40 ? _turns + dt : 0; if (_turns >= 1) To(Mode.Bike, true); return; }
        _still = bike.Now.Pedalling ? 0 : _still + dt; _held = more && _still >= 3 ? _held + dt : 0; if (_held >= 0.5f) To(Mode.Keys, true);
    }
}
