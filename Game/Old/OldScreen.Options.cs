using Rider.Bike;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game.Old;

/// <summary>
/// Everything that can be set, in one window with a page for each kind. It is laid out in letters of twice the size, to be read from the saddle, two metres away; at a desk it is painted half as large (<see cref="Canvas.Half"/>).
/// It opens from the settings tab and over the first page, and what a line does is told at the bottom, for the mouse and for whoever walks through it with the bars.
/// </summary>
sealed partial class OldScreen
{
    /// <summary>At a desk it is exactly as large as the bank and every other window.</summary>
    int AllW => C.Half ? PaneW * 2 - 16 : 880; int AllH => C.Half ? PaneH * 2 - 16 : 500; int AllLine => C.Half ? 38 : _tight ? 33 : 37; bool _tight;
    public static int Pages => s_all.Length;
    static readonly (string Name, string Icon, string About)[] s_all =
    [
        ("Bike", "icon_bike", "Your trainer, your other devices, and how hills feel."), ("On foot", "icon_foot", "Your camera, and how your steps are taken."), ("Game", "orb_sword", "How hard it is, and what happens by itself."), ("Picture", "orb_globe", "How large and how fine everything is drawn."),
        ("Sound", "sound_on", "How loud each kind of sound is."), ("Comfort", "tab_rider", "Colours, contrast and a voice that tells you what to do."), ("Help", "tab_quests", "All keys, and a report for whoever gave you the game."),
    ];
    int _all; bool _fromAll, _walksFirst; string? _why; int _ay;

    /// <summary>Opens the window, on the first page as well.</summary>
    public void AllOptions(int page = -1) { if (page >= 0) _all = page; (Pane, _fromAll) = (Pane.Options, false); D.Forget(); _painted = -1; }
    /// <summary>One window of ours lies over the first page, and has the keys and the bars.</summary>
    public bool OverFirst => First is { Open: true } && Pane is Pane.Options or Pane.Trainer or Pane.Statistics or Pane.Try or Pane.Own or Pane.Test;
    /// <summary>A key or a button of the bike on the first page or on a window over it. False when it is for the page itself.</summary>
    public bool PressFirst(Bike.Press press)
    {
        if (!OverFirst && (First is not { Page: not Page.Who } || press is Bike.Press.Back or Bike.Press.Map)) return false; _walksFirst = true; if (Pane == Pane.Test) { Press(press); return true; }
        if (press is Bike.Press.ShiftUp or Bike.Press.ShiftDown) { if (!P.Bike.Settings.LeversChoose) return true; press = press == Bike.Press.ShiftUp ? Bike.Press.Right : Bike.Press.Left; }
        Press(press); return true;
    }
    /// <summary>Esc on the first page. False when there was nothing to shut.</summary>
    public bool ShutFirst() { if (!OverFirst) return false; if (D.MenuOpen) D.Dismiss(); else Shut(); _painted = -1; return true; }

    void PaintOverFirst()
    {
        D.Walks = _walksFirst; D.Begin(_hand, _clock); _dim += ((First!.Ready ? 0.5f : 1) - _dim) * 0.04f; C.Fill(0, 0, W, Tall, 0x0A0704, (int)(_dim * 255)); SizeWindow();
        if (Pane == Pane.Test) TestPage(); else if (Pane == Pane.Options) All((W - AllW) / 2, (Tall - AllH) / 2); else if (Pane == Pane.Own) PaintSheet((W - AllW) / 2, (Tall - AllH) / 2); else if (Pane == Pane.Try) TryPage((W - AllW) / 2, (Tall - AllH) / 2); else if (Pane == Pane.Statistics) StatisticsPage(); else Trainer((W - AllW) / 2, (Tall - AllH) / 2);
        C.Half = false; C.Whole(); D.End(); if (D.Clicked) _painted = -1;
    }

    void All(int x, int y)
    {
        Sheet2(x, y, "Options");
        for (int i = 0; i < s_all.Length; i++)
        {
            int n = i, by = y + 54 + i * 54; Knob(x + 14, by, 168, 50, i == _all); C.Mid(Art[s_all[i].Icon], x + 18, by, 40, 50); D.Text(D.Bold, s_all[i].Name, x + 64, by + 11, i == _all ? Tint.White : Tint.Orange, true, 2);
            D.Place(x + 14, by, 168, 50, new Option("Open", s_all[i].Name, () => { _all = n; }));
        }
        D.Raised(x + 14, y + AllH - 64, 168, 50, D.Over(x + 14, y + AllH - 64, 168, 50)); D.Middle(D.Bold, "Try it out", x + 14, y + AllH - 53, 168, Tint.Yellow, true, 2); D.Place(x + 14, y + AllH - 64, 168, 50, new Option("Try", "how it all feels", () => TryOut(_all switch { 0 => Bench.With.Bike, 1 => Bench.With.Feet, _ => null })));
        (_why, _ay) = (null, y + 56);
        PaintSections(x + 194, y + AllH - 72);
        int hy = y + AllH - 72; D.Sunk(x + 194, hy, AllW - 208, 58); var lines = D.Plain.Break(_why ?? s_all[_all].About, (AllW - 228) / 2); for (int i = 0; i < Math.Min(2, lines.Count); i++) D.Text(D.Plain, lines[i], x + 204, hy + (lines.Count == 1 ? 14 : 1) + i * 26, _why == null ? 0xD8D0B0 : Tint.Yellow, true, 2);
        Cross(x, y);
    }
    /// <summary>A window for the saddle. What lies round it is not walked through.</summary>
    void Sheet2(int x, int y, string name) { D.Only(); if (C.Half) { D.Cover(x - 8, y - 8, AllW + 16, AllH + 16); D.Framed(x - 8, y - 8, AllW + 16, AllH + 16); D.Rule(x + 4, y + 36, AllW - 8); } else { D.Cover(x, y, AllW, AllH); D.Framed(x, y, AllW, AllH); D.Rule(x + 6, y + 41, AllW - 12); } D.Middle(D.Bold, name, x, y + 11, AllW, Tint.Orange, true, 2); }
    /// <summary>Its cross, painted last, so that whoever walks begins with what the window is for.</summary>
    void Cross(int x, int y) => Cross(x + AllW - 34, y + 13, 21, Shut);
    void Cross(int x, int y, int side, Action shut) { if (C.Half) (x, y, side) = (x + side - 42 + 6, y - 9, 42); bool on = D.Place(x, y, side, side, new Option("Close", "", shut)); C.Mid(Art[on ? "close_lit" : "close"], x, y, side, side); }

    // ---- the kinds of line

    /// <summary>The ground of a line and its name. The line under the mouse is lit and says at the bottom what it does.</summary>
    int Line(int x, string name, string why)
    {
        int y = _ay, w = AllW - 208; _ay += AllLine; bool on = D.Over(x, y, w, AllLine - 3); D.Raised(x, y, w, AllLine - 3, on); if (on) _why = why; D.Text(D.Plain, name, x + 12, y + 3, on ? Tint.White : Tint.Orange, true, 2); return y;
    }
    void Set(int x, string name, string why, string value, Action<int> by)
    {
        int y = Line(x, name, why), r = x + AllW - 208;
        void Step(int bx, string sign, string verb, int d) { D.Raised(bx, y + 3, 40, AllLine - 9, D.Over(bx, y + 3, 40, AllLine - 9)); C.Fill(bx + 13, y + 15, 14, 4, Tint.White); if (d > 0) C.Fill(bx + 18, y + 10, 4, 14, Tint.White); D.Place(bx, y + 3, 40, AllLine - 9, new Option(verb, sign, () => { by(d); Changed?.Invoke(); })); }
        Step(r - 210, name, "Less", -1); D.Middle(D.Bold, value, r - 168, y + 4, 122, Tint.White, true, 2); Step(r - 46, name, "More", 1);
    }
    void Tick(int x, string name, string why, bool on, Action does)
    {
        int y = Line(x, name, why), r = x + AllW - 208; D.Sunk(r - 44, y + 4, 38, AllLine - 11); if (on) C.Mid(Art["tick"], r - 44, y + 4, 38, AllLine - 11); D.Text(D.Bold, on ? "On" : "Off", r - 106, y + 4, on ? Tint.Green : Tint.Grey, true, 2);
        D.Place(x, y, AllW - 208, AllLine - 3, new Option(on ? "Turn off" : "Turn on", name, () => { does(); Changed?.Invoke(); }));
    }
    void Pick(int x, string name, string why, string[] all, int at, int wide, Action<int> does, Func<int, string>? each = null)
    {
        int y = Line(x, name, why), left = x + AllW - 208 - 6 - all.Length * wide;
        for (int i = 0; i < all.Length; i++) { int n = i, bx = left + i * wide; Knob(bx, y + 3, wide - 3, AllLine - 9, i == at); D.Middle(D.Plain, all[i], bx, y + 3, wide - 3, i == at ? Tint.White : Tint.Orange, true, 2); if (D.Place(bx, y + 3, wide - 3, AllLine - 9, new Option("Select", all[i], () => { does(n); Changed?.Invoke(); })) && each != null) _why = each(i); }
    }
    void Go(int x, string name, string why, string state, int ink, string verb, Action does, bool may = true)
    {
        int y = Line(x, name, why), r = x + AllW - 208; if (state != "") D.Right(D.Plain, D.Plain.Break(state, 150)[0], r - 122, y + 3, ink, true, 2); D.Raised(r - 110, y + 3, 104, AllLine - 9, may && D.Over(r - 110, y + 3, 104, AllLine - 9)); D.Middle(D.Plain, verb, r - 110, y + 3, 104, may ? Tint.White : Tint.Grey, true, 2);
        if (may) D.Place(r - 110, y + 3, 104, AllLine - 9, new Option(verb, name, does));
    }

    // ---- the pages

    void ToTrainer(bool others) { (Pane, _others, _fromAll) = (Pane.Trainer, others, true); D.Forget(); }
    /// <summary>Somebody rides, so the trainer can be checked and calibrated. Not on the first page, where the world stands still.</summary>
    bool Rides => First is not { Open: true } && G.Doing == Doing.Riding;
    void Calibrate(string? name) { P.Check = null; if (!P.Bike.Calibrate()) P.Put($"{name ?? "It"} can't be calibrated from here. The Wahoo app can do it: Sensors, KICKR, Spindown."); }

    [Section("Game", 10, "The game")]
    void GameOptions(int x)
    {
        Pick(x, "Difficulty", "", [.. Grade.All.Select(g => g.Name)], Array.FindIndex(Grade.All, g => g.Is == _wants.Level), 96, i => Choose(Grade.All[i]), i => Pays(Grade.All[i]).Replace("\n", ". ").Replace("..", ".")); if (_why == "") _why = Pays(Grade.Of(_wants.Level), true) + ".";
        Tick(x, "Eats by itself", "Takes a bite whenever your health runs low in a fight.", _wants.EatsAlone, () => _wants.EatsAlone = G.EatsAlone = !_wants.EatsAlone);
        Tick(x, "Banks by itself", "Leads to the bank when the bags are full, puts it all away, and leads back again.", _wants.BanksAlone, () => _wants.BanksAlone = !_wants.BanksAlone);
        Tick(x, "The bag sorts itself", "Things of a kind lie together.", _wants.Sorts, () => { _wants.Sorts = !_wants.Sorts; _sorted = 0; });
    }
    [Section("Game", 20, "Steering")]
    void Steering(int x)
    {
        if (Leans != null && Rides) Tick(x, "Steer by leaning", "A camera sees your body lean to the left or right. Its picture is never stored.", Leans(), () => Lean?.Invoke());
        SteerOptions(x);
    }

    static readonly int[] s_frames = [60, 120, 0];
    [Section("Picture", 10, "The screen")]
    void PictureOptions(int x)
    {
        Tick(x, "Full screen", "Off puts the game in a window.", _wants.Whole, () => _wants.Whole = !_wants.Whole);
        Pick(x, "Size of the interface", "Large is easiest to read from the bike.", ["Small", "Normal", "Large"], _wants.Size, 104, i => _wants.Size = i);
        Pick(x, "Large letters in windows", "To read them from the bike or in front of the camera. At a desk they are as small as the rest.", ["Riding", "Always", "Never"], (int)_wants.Letters, 104, i => _wants.Letters = (Letters)i);
        Pick(x, "Most FPS", "Fewer keep the computer cooler and quieter.", ["60", "120", "No limit"], Array.IndexOf(s_frames, _wants.Frames), 118, i => _wants.Frames = s_frames[i]);
        { bool every = _wants.EveryPixel && _wants.Share == 1; Tick(x, "Every pixel", "Sharper, and more work for the graphics card. It counts from the next start.", every, () => { if (Renderer.Height > 1080) (_wants.EveryPixel, _wants.Share) = (!every, 1); else (_wants.EveryPixel, _wants.Share) = (true, every ? 0.7f : 1); }); }
        Tick(x, "Watts and rpm on screen", "The numbers of your legs, at the upper left.", _wants.Numbers, () => _wants.Numbers = !_wants.Numbers);
        Tick(x, "See through the chatbox", "The world shows behind the words.", _wants.SeeChat, () => _wants.SeeChat = !_wants.SeeChat);
        Tick(x, "See through the side panel", "The world shows behind the tabs.", _wants.SeePanel, () => _wants.SeePanel = !_wants.SeePanel);
    }

    [Section("Picture", 30, "Weather")]
    void WeatherOptions(int x)
    {
        Set(x, "Weather", "It never changes your speed. Clear is the lightest for the graphics card.", _wants.Weather?.ToString() ?? "Changes", d => _wants.Weather = Turned(_wants.Weather, 6, d));
        Set(x, "Season", "By itself it changes every three hours of play. Summer is the land as it was made.", _wants.Season?.ToString() ?? "Changes", d => _wants.Season = Turned(_wants.Season, 4, d));
        Tick(x, "Lightning", "Storms light up the sky. Off leaves only the thunder.", _wants.Lightning, () => _wants.Lightning = !_wants.Lightning);
    }

    /// <summary>The next or the one before among all of a kind and "it changes".</summary>
    static T? Turned<T>(T? now, int all, int by) where T : struct, Enum { int i = ((now is { } n ? Convert.ToInt32(n) + 1 : 0) + by + all + 1) % (all + 1); return i == 0 ? null : (T)Enum.ToObject(typeof(T), i - 1); }

    [Section("Sound", 10, "How loud")]
    void SoundOptions(int x)
    {
        void Loud(string name, string why, float now, Action<float> set) => Set(x, name, why, now <= 0 ? "off" : $"{now * 100:0}%", d => set(Math.Clamp(MathF.Round(now * 10 + d) / 10, 0, 1)));
        Loud("Everything", "All of the sounds together.", _wants.Volume, v => _wants.Volume = v);
        Loud("Music", "It changes with the place. The Music tab has all of it.", _wants.MusicLoud, v => _wants.MusicLoud = v);
        Loud("Voices", "Everybody who has something to say to you.", _wants.VoiceLoud, v => _wants.VoiceLoud = v);
        Loud("Coach", "The voice that says when to push and when to dodge.", _wants.CoachLoud, v => _wants.CoachLoud = v);
        Loud("The world", "People, animals, water, wind and bells.", _wants.CityLoud, v => _wants.CityLoud = v);
        Loud("Bike and feet", "The chain, the tyres and your steps.", _wants.BikeLoud, v => _wants.BikeLoud = v);
        Loud("Fights and work", "Blows, spells, anvils and coins.", _wants.DeedsLoud, v => _wants.DeedsLoud = v);
        Loud("Warnings", "The tones that tell you to dodge or push without looking. Better left on.", _wants.WarnLoud, v => _wants.WarnLoud = v);
    }

    static readonly (string Key, string Does)[] s_allKeys =
    [
        ("W, S", "pedal, or walk"), ("Shift, C", "sprint, coast"), ("Space", "goes on with a talk"), ("A, D", "steer, or walk"), ("B", "brake"), ("Down", "turn round"), ("Enter", "yes, do it"), ("Back", "leave, go back"), ("1 to 9", "answers"),
        ("Arrows", "answer, or look"), ("F", "eat"), ("R", "routes"), ("Tab", "into the panel"), ("F1 to F12", "the tabs"), ("Esc", "close, then leave"), ("Right click", "all choices"),
    ];
    void KeyList(int x, IReadOnlyList<(string Key, string Does)> all)
    {
        int half = (AllW - 208) / 2, rows = (all.Count + 1) / 2; D.Sunk(x, _ay, AllW - 208, rows * 32 + 10);
        for (int i = 0; i < all.Count; i++) { int kx = x + 12 + i / rows * half, ky = _ay + 6 + i % rows * 32; D.Text(D.Plain, all[i].Key, kx, ky, Tint.Yellow, true, 2); D.Text(D.Plain, all[i].Does, kx + 122, ky, Tint.White, true, 2); }
        _ay += rows * 32 + 16;
    }
    [Section("Help", 5, "Trouble")]
    void Trouble(int x)
    {
        // what somebody in trouble looks for comes first: the keys fill the rest of the page
        Go(x, "Test your trainer", "Four minutes on the bike, told step by step. It shows what works, and saves a file for whoever gave you the game.", "", Tint.White, "Open", () => { _fromAll = true; TestTrainer(); });
        if (Reports != null) Go(x, "Something went wrong?", _reported ?? "Puts one file on your desktop: what the game and the trainer did, never your name. Send it to whoever gave you the game.", "", Tint.White, "Report", SaveReport); if (_reported != null) _why = _reported;
    }
    [Section("Help", 10, "Riding")]
    void Help(int x)
    {
        KeyList(x, s_allKeys);
    }
    [Section("Help", 20, "More keys")]
    void MoreKeys(int x) => KeyList(x, [.. Extras.Keys.Select(k => (k.Says, k.Does))]);
}
