using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Interface;

namespace Rider.Game.Old;

/// <summary>What the rider set in the settings tab. Kept with the person, not with the character.</summary>
public sealed partial class Wants
{
    public float Volume { get; set; } = 1; /// <summary>And of that, how much each kind of sound gets.</summary>
    public float CityLoud { get; set; } = 1; public float BikeLoud { get; set; } = 1; public float DeedsLoud { get; set; } = 1; public float WarnLoud { get; set; } = 1; public float MusicLoud { get; set; } = 0.6f; public float VoiceLoud { get; set; } = 1; public float CoachLoud { get; set; } = 1; /// <summary>How hard the whole game is.</summary>
    /// <summary>Minutes the rider wants to move in a week; 0: what is usual for them.</summary>
    public int WeekGoal { get; set; }
    public Difficulty Level { get; set; } = Difficulty.Elite; public bool EatsAlone { get; set; } = true; public bool BanksAlone { get; set; } = true; public bool Sorts { get; set; } = true; /// <summary>The world shows through the chatbox and through the side panel.</summary>
    public bool SeeChat { get; set; } = true; public bool SeePanel { get; set; } = true;
    /// <summary>How large the interface is: 0 small, 1 as meant, 2 large.</summary>
    public int Size { get; set; } = 1;
    /// <summary>Pixels of the minimap for a metre, as the wheel left it.</summary>
    public float MapZoom { get; set; } = 1.4f;
    /// <summary>When windows are written in letters of twice the size, for whoever reads them from the saddle.</summary>
    public Letters Letters { get; set; } public bool Numbers { get; set; } = true; public bool Whole { get; set; } = true;
    /// <summary>The most frames a second, 0 for as many as the screen shows. On a screen with 240 a laptop would run hot for the whole ride.</summary>
    public int Frames { get; set; } = 120;
    /// <summary>How much the picture moves with the ride: the eye that falls behind in a sprint, the horizon that leans along, a wider view at speed. 0 none, 1 all of it, which is modest.</summary>
    public float Sway { get; set; } = 1;
    /// <summary>Off: a screen finer than 1080 lines gets as many pixels as those have, and the frames before fill in the rest. For the next start.</summary>
    public bool EveryPixel { get; set; } = true;
    /// <summary>How much of the picture's width a slow card draws, found out once for each card and screen (<see cref="Fit"/>).</summary>
    public float Share { get; set; } = 1; public string FitFor { get; set; } = "";
    /// <summary>The player's body: a woman's, or else a man's.</summary>
    /// <summary>Who they are (<see cref="Guise"/>), and what they chose about them; nothing yet means as they were painted.</summary>
    public string Body { get; set; } = ""; public Looks? Chosen { get; set; } [System.Text.Json.Serialization.JsonIgnore] public Looks Look { get => Chosen ?? Who.Plain; set => Chosen = value; }
    /// <summary>Somebody else from now on: whoever comes with a beard has it, until the player says otherwise.</summary>
    public void Be(Guise to) { if (Chosen is { } mine && mine.Beard == Who.Bearded) Chosen = mine with { Beard = to.Bearded }; Body = to.Id; }
    /// <summary>Which door was taken last: only riding, or the adventure.</summary>
    public bool JustRide { get; set; }
    /// <summary>The game takes the turns, for a little less of everything.</summary>
    public bool AutoTravel { get; set; }
    /// <summary>How strongly a lean, a step and a key steer.</summary>
    public float SteerBike { get; set; } = 1; public float SteerFoot { get; set; } = 1; public float SteerKeys { get; set; } = 1;
    /// <summary>The weather and the season that always are; null: they change by themselves. And whether storms flash.</summary>
    public Weather? Weather { get; set; } public Season? Season { get; set; } public bool Lightning { get; set; } = true;
    /// <summary>How far somebody got with the first pages who then closed the game.</summary>
    public string HalfName { get; set; } = ""; public Page HalfPage { get; set; }
    /// <summary>The door taken last: to the adventure, or else to a ride. And whether they were asked who they are, which happens once.</summary>
    public bool Adventures { get; set; } = true; public bool Met { get; set; }
    /// <summary>The same for a report, which never holds a name.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Wants Nameless { get { var w = (Wants)MemberwiseClone(); w.HalfName = ""; return w; } }
    [System.Text.Json.Serialization.JsonIgnore] public Guise Who => Guise.Of(Body); [System.Text.Json.Serialization.JsonIgnore] public string Rider => Who.Id;
}

public enum Letters { Riding, Always, Never }

/// <summary>The tabs of the side panel, fourteen in a row; Logout hides behind the cross beside the minimap.</summary>
public enum Tab { Combat, Skills, Quests, Inventory, Worn, Prayer, Magic, Company, People, Rider, Logout, Settings, Emotes, Workouts, Music }
public enum Pane { None, Bank, Shop, Guide, Journal, Diary, Log, Stats, Death, Prices, Routes, Bounties, Map, Workout, Times, Trip, Lamp, Trainer, Loot, Options, Next, Statistics, Summary, Try, Own, Test }

/// <summary>
/// The whole interface over the ride, built and working as Old School RuneScape's today, in its "Resizable, modern" shape: one row of tabs at the bottom right with
/// the panel floating over it, a see-through chatbox, the minimap with its orbs, a menu under the right mouse button. It paints on a <see cref="Desk"/> of 720 lines (or
/// 1080 or 540, as the rider likes) and decides nothing of the game itself. Parts: Side (the tabs), Chat, Round
/// (minimap and orbs), Over (what lies over the world), Panes (windows).
/// </summary>
sealed partial class OldScreen
{
    readonly Play P; readonly Ground _land; Glass _glass; public Desk D; Canvas C; readonly Folk? _folk; readonly Wants _wants;
    Hero H => P.Hero; Adventure G => P.Game; Sprites Art => D.Art;
    int W => C.Half ? C.W * 2 : C.W; int Tall => C.Half ? C.H * 2 : C.H;
    /// <summary>The windows that are laid out for the saddle, and whether somebody sits there: with a trainer or a camera, and not moved by the keys. The rest of the interface has one size.</summary>
    bool Large2 => _wants.Letters switch { Letters.Always => true, Letters.Never => false, _ => First is { Open: true } b ? b.At == Mode.Foot ? b.HasFoot : b.HasBike : !P.ByKeys };
    bool _large; Pane _sized;
    /// <summary>A window never shrinks while it is read; it grows when the pedals turn.</summary>
    void SizeWindow() { if (Large2 || Pane != _sized) _large = Large2; _sized = Pane; C.Half = !_large && !ChessWanted && Pane is Pane.Trainer or Pane.Options or Pane.Next or Pane.Own or Pane.Try or Pane.Statistics or Pane.Summary; }
    /// <summary>Steering by leaning in front of the camera: whether it is on, and the switch. Null where there is no camera part.</summary>
    public Func<bool>? Leans; public Action? Lean;
    /// <summary>Back to the first page, and somebody makes a gesture.</summary>
    /// <summary>Writes the report for whoever made the game and says where it lies.</summary>
    /// <summary>The backups, and what starts the game again after another rider was chosen.</summary>
    public Keepsafe? Safe; public Action? Restarts; public Func<string?>? Reports; string? _reported; void SaveReport() { _reported = Reports?.Invoke() is { } file ? $"Saved {Report.Where(file)}: {Path.GetFileName(file)}" : "The report couldn't be written."; P.Put(_reported); }
    public Action? Leaves; public Action<string>? Emote; public Action? Changed;

    readonly Func<int, (Desk, Glass)> _make; readonly Dictionary<int, (Desk Desk, Glass Glass)> _sizes = []; int _lines;
    /// <summary>Lines of the canvas. The picture is never finer than the renderer's, or the smallest letters would melt.</summary>
    int Lines => Math.Min((int)Renderer.Height, _wants.Size switch { 0 => 1080, 2 => 540, _ => 720 });
    void Resize()
    {
        if (Lines == _lines) return;
        _glass.Shown = false; if (!_sizes.TryGetValue(Lines, out var other)) other = _sizes[Lines] = _make(Lines);
        ((D, _glass), C, _lines) = (other, other.Desk.C, Lines); _glass.Shown = true; _painted = -1;
    }

    public Tab Tab = Tab.Inventory; public Pane Pane; Hand _hand; double _clock, _painted = -1; int _changes; Eye _eye;
    /// <summary>Where the foe of a fight stands and how tall they are, told by whoever draws them.</summary>
    public (Vector3 At, float Tall)? Foe;

    public OldScreen(Gpu gpu, Stage stage, Flats flats, Play play, Ground land, Folk? folk, Wants wants, int inFlight)
    {
        (P, _land, _folk, _wants) = (play, land, folk, wants);
        _make = lines =>
        {
            int wide = (int)(lines * Renderer.Width / Renderer.Height) & ~1; var desk = new Desk(Path.Combine(AppContext.BaseDirectory, "look", "osrs"), wide, lines);
            return (desk, new Glass(gpu, stage, flats, desk.C, 10, inFlight));
        };
        (D, _glass) = _sizes[Lines] = _make(Lines); (C, _lines) = (D.C, Lines);
        play.Stands2 = s => land.Beside(s).At; foreach (var s in play.Roads.Spots) _stand[s] = land.Beside(s).At + Vector3.UnitY * land.Tall(s);
        play.Page = Press; play.Opens = k => { if (k == "next") { Next(); return; } _walksFirst = true; if (k == "trip") { Pane = Pane.Trip; D.Forget(); return; } Pane = k == "bank" ? Pane.Bank : Pane.Shop; (play.Sheet, _counter) = (true, play.Riding.At); (Tab, _scroll) = (Tab.Inventory, 0); };
        Roads2();
        play.Put("Welcome to RS Rider.");
    }

    /// <summary>What the bars and the buttons of the bike do while they are in the panel instead of on the road.</summary>
    bool Press(Bike.Press press)
    {
        _walksFirst = true; if (Pane == Pane.Test && TestTakes(ref press) || ChessUp && ChessTakes(press)) { _painted = -1; return true; }
        switch (press)
        {
            case Bike.Press.Left: D.Step(-1, 0); break;
            case Bike.Press.Right: D.Step(1, 0); break;
            case Bike.Press.Up: D.Step(0, -1); break;
            case Bike.Press.Down or Bike.Press.UTurn: D.Step(0, 1); break;
            case Bike.Press.Ok: D.Take(); break;
            case Bike.Press.Map when Pane == Pane.Options: _all = (_all + 1) % s_all.Length; D.Forget(); break;
            case Bike.Press.Map when Pane == Pane.Try: _tries = (Bench.With)(((int)_tries + 1) % 3); D.Forget(); break;
            case Bike.Press.Map when SheetOpen("rider"): SafeTab((_safeTab + 1) % s_safes.Length); break;
            case Bike.Press.Map when Pane == Pane.Next: Shut(); break;
            case Bike.Press.Map when Pane == Pane.Statistics: (_stat, _ride, _listAt) = ((_stat + 1) % s_pages.Length, null, 0); _known.Clear(); _stands = true; break;
            case Bike.Press.Map when OverFirst || Pane is Pane.Summary or Pane.Own: break;
            case Bike.Press.Map: Pane = _had = Pane.None; Open(s_row[(Array.IndexOf(s_row, Tab) + 1) % s_row.Length]); break;
            case Bike.Press.Back: if (Pane == Pane.None) return false; Shut(); break;
            default: return false;
        }
        _painted = -1; return true;
    }
    /// <summary>One window straight away, for a picture of it.</summary>
    public void Show(Pane pane, string? which)
    {
        _scroll = 0; if (pane == Pane.Next) { if (Pane != pane) Next(); return; } if (pane == Pane.Routes) P.Menu.Open(); if (pane == Pane.Guide && which != null) _skill = Enum.Parse<Skill>(which, true); if (pane == Pane.Journal) _quest = which ?? G.Journal.Running.Select(r => r.Item1.Id).FirstOrDefault(""); if (pane == Pane.Diary) _chapter = which ?? G.Diaries!.All[0].Id; if (pane == Pane.Shop && which != null) _shopTab = int.Parse(which); if (pane == Pane.Workout) _workout = 6; if (pane == Pane.Loot && which != null) _foe = which; if (pane == Pane.Options) _all = int.Parse(which ?? "0"); if (pane == Pane.Lamp) _lamp = Math.Max(0, Array.FindIndex(H.Lamps, n => n > 0));
        (Pane, _posed) = (pane, true);
    }
    bool _posed;
    /// <summary>The panel is put away: only its row of tabs is there.</summary>
    bool _away;
    /// <summary>Opens a tab, or shuts the panel when it is the open one.</summary>
    public void Toggle(Tab t) { if (Tab == t && !_away) { _away = true; D.Forget(); } else Open(t); }
    public void Open(Tab t) { Tab = t; _away = false; _picked = null; _spell = null; D.Forget(); }
    /// <summary>Esc: shuts what is open, or goes to the bags.</summary>
    /// <returns>False when there was nothing left to shut.</returns>
    public bool Escape()
    {
        if (P.Testing) Shut(); else if (Voice?.Cancel() == true) { } else if (D.MenuOpen) D.Dismiss(); else if (_spell != null) _spell = null; else if (P.Jump.Shown) P.Jump.Close(); else if (P.Menu.Shown) P.Menu.Close(); else if (Pane != Pane.None) Shut(); else if (P.Sheet) P.Sheet = false; else if (P.Hush()) { } else if (P.JustRiding && !_away) _away = true; else if (Tab != Tab.Inventory && !_away) Open(Tab.Inventory); else return P.JustRiding && AsksRide();
        return true;
    }

    public void Frame(in Eye eye, float dt, in Hand hand)
    {
        Eyes.Set(_wants.Sight, _wants.Contrast); if (_changes != Eyes.Changes) (_changes, _painted) = (Eyes.Changes, -1);
        Resize(); if (hand.At != _hand.At) _walksFirst = false; _eye = eye; _clock += dt; _hand = _hand.With(hand); bool first = First is { Open: true }; if (first) First!.Covered = OverFirst; else { Learn(dt); Meet(dt); } StepTest(dt);
        bool now = _hand.Pressed || _hand.Released || _hand.Right || _hand.Wheel != 0 || _hand.Down;
        if (_glass.Busy || _painted >= 0 && _clock - _painted < 1 / 50.0 && !now) return;
        _painted = _clock; if (OverFirst) PaintOverFirst(); else if (first) FirstPage(First!); else Paint(); _hand = new() { At = _hand.At, Down = _hand.Down }; _glass.Changed();
    }

    /// <summary>Where the bank or the shop opened: it shuts for whoever rides away from there. And what was open in the picture before.</summary>
    Vector3 _counter; Pane _had; bool _sheeted;
    void Paint()
    {
        if (Pane == Pane.Test) { PaintTest(); return; }
        ChessFrame();
        if (P.Menu.Shown) Pane = Pane.Routes; else if (Pane == Pane.Routes) Pane = Pane.None;
        if (Pane is Pane.Bank or Pane.Shop && P.Here?.Kind is not ("bank" or "exchange") && Vector3.Distance(P.Riding.At, _counter) > 30 && !_posed) Pane = Pane.None;
        // a window that is gone gives the bars back to the road; Tab gives them to the panel, until the mouse moves
        if (_had != Pane.None && Pane == Pane.None) P.Sheet = false; if (P.Sheet && !_sheeted) _walksFirst = true; (_had, _sheeted) = (Pane, P.Sheet);
        P.Reading = Pane is Pane.Statistics or Pane.Summary || ChessUp || Pane == Pane.Own && !ChessWanted;
        D.Walks = P.Reading ? _walksFirst && (!ChessUp || _chessList || _chessMenu) : P.Sheet && _walksFirst && G.Doing is Doing.Riding or Doing.Working && !P.Menu.Shown;
        if (Pane == Pane.Next && !P.Sheet) Shut();
        if (P.Sheet && !P.JustRiding && Pane != Pane.Next || Pane is Pane.Bank or Pane.Shop) { if (_away) Open(Tab); }
        D.Begin(_hand, _clock);
        D.Aside = true;
        bool rides = Rides1(); if (!rides) { World(); Over(); Round(); Chat(); }
        D.Aside = false;
        if (rides && _away) { } else if (Pane == Pane.None || !D.Walks) Side(); else { D.Aside = true; Side(); D.Aside = false; }
        if (Pane != Pane.None) Panes();
        D.Aside = true; Done(); RideCard(); EndCard(); JumpPanel(); D.Aside = false;
        if (Camera is { } eyes) { if (eyes.Now != OnFoot.Page.None) CameraPage(eyes); else CameraSign(eyes); }
        VoiceSign();
        if (_spell != null) { D.C.Show(Art["spell_" + _spell.Id], D.X - 12, D.Y - 12); }
        D.End();
        if (D.Clicked) _painted = -1;
    }

    // ---- small things used everywhere

    static string Low(string s) => s.ToLowerInvariant();
    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    static string Small1(Skill s) => "small_" + Low(s.ToString());
    static string Big1(Skill s) => "skill_" + Low(s.ToString());
    static string N(double n) => ((long)n).ToString("N0");
    static string Name(string item) => Items.Of(item).Name;
    static bool Stacks(string item) => Items.Of(item).Kind is Kind.Coin or Kind.Rune or Kind.Ammo or Kind.Seed or Kind.Token or Kind.Find || item is "feather";
    /// <summary>The picture of a piece of gear. Prizes have the same, with a glow.</summary>
    static string Picture(in Gear g) => g.Slot switch { Slot.Weapon => $"gear_weapon_{Low(g.Style.ToString())}_{g.Tier}", Slot.Body => $"gear_body_{Low(g.Style.ToString())}_{g.Tier}", Slot.Helm => $"gear_helm_{Low(g.Style.ToString())}_{g.Tier}", _ => $"gear_{Low(g.Slot.ToString())}_{g.Tier}" };
    void Piece(in Gear g, int x, int y, int shade = 255) { if (g.Prize) { for (int i = 0; i < 4; i++) C.Disc(x + 18, y + 16, 15 - i * 3, 0xB01818, 40); } C.Show(Art[Picture(g)], x, y, 255, shade); }

    /// <summary>What there is to say about a thing.</summary>
    static string Examine(string item)
    {
        var i = Items.Of(item); string n = Low(i.Name);
        return i.Kind switch
        {
            Kind.Coin => "Lovely money!", Kind.Food => $"It looks {(i.Heals > 30 ? "very " : "")}edible. Heals {i.Heals}.", Kind.Potion => "Not on any list. Yet.", Kind.Rune => "One of the many small stones that shops take seriously.", Kind.Ammo => "Pointy at one end. That is the end.",
            Kind.Loot => "Worth nothing until it's in a bank.", Kind.Token => "Somebody hid something, and wrote a poem about it.", Kind.Seed => "Give it earth, and time you spend elsewhere.", Kind.Load => $"{i.Weight:0} kilograms of plan.", Kind.Find => "It rattles.", Kind.Look => "You'd look good in this. You'd look.",
            _ when item.StartsWith("ore") => $"This needs refining. So do you.", _ when item.StartsWith("log") => "A number of wooden logs.", _ when item.Contains("bones") => "Ew. Somebody used to be this.", _ when item.StartsWith("raw") || item.StartsWith("fish") => "I should try cooking this.", _ when item.StartsWith("bar") => $"It's a {n}.", _ => $"It's {n}. What else did you expect?",
        };
    }

    // ---- what is learnt, for the drops of experience beside the minimap

    readonly double[] _was = new double[Levels.Count], _owed = new double[Levels.Count]; bool _met; double _beat, _busyAt = -100, _roadAt = -100; Skill _last = Skill.Agility; double _lastAt = -100;
    readonly List<(double At, (Skill Skill, long Points)[] What)> _drops = [];
    void Learn(float dt)
    {
        for (int i = 0; i < Levels.Count; i++) { double p = H.Points[i]; if (_met && p > _was[i]) _owed[i] += p - _was[i]; _was[i] = p; }
        _met = true; if (G.Doing != Doing.Riding) _busyAt = _clock; if (_clock < _beat) return;
        // what the road teaches comes in all the time: told together now and then, and never in the way of what a fight or work brought
        bool road = _clock - _busyAt > 2, waits = road && _clock - _roadAt < 10;
        // one tick of old is six tenths of a second; two of them make drops worth a look
        var all = Enumerable.Range(0, Levels.Count).Where(i => _owed[i] >= 1 && (!waits || i == (int)Skill.Agility) && (i != (int)Skill.Agility || _owed[i] >= 12 || _clock - _lastAt > 6)).OrderByDescending(i => _owed[i]).Take(4).Select(i => ((Skill)i, (long)_owed[i])).ToArray(); _beat = _clock + Math.Max(1.2, all.Length * 0.36); if (all.Length == 0) return; if (road && !waits) _roadAt = _clock;
        foreach (var (s, n) in all) _owed[(int)s] -= n; _drops.Add((_clock, all)); if (all[0].Item1 != Skill.Agility || all.Length == 1) (_last, _lastAt) = (all[0].Item1, _clock); _drops.RemoveAll(d => _clock - d.At > 4);
    }
}
