using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Game.Old;
using Feel = Rider.Body.Gait.Feel;

/// <summary>What can be set for going on foot, and the page where the settings of bike, feet and keys are tried: on the left somebody moves, on the right the lines that change how the game takes it.</summary>
sealed partial class OldScreen
{
    /// <summary>The names of the cameras there are.</summary>
    public Func<string[]> Cameras = SdlCamera.List;
    Feel _alone = new(); Bench? _bench; Bench.With _tries; double _tryAt; string[]? _cameras; Task<string[]>? _looks;
    Feel Feels { get => Camera?.Jogger.Who.Feel ?? _alone; set { if (Camera is { } f) f.Set(value); else _alone = value; } }

    [Section("On foot", 10, "Camera")]
    void FeetOptions(int x)
    {
        if (Camera is not { } f) { Go(x, "Your camera", "Nothing here can use one.", "none", Tint.Grey, "Change", () => { }, false); return; }
        FindCameras();
        var who = f.Jogger.Who; string[] all = _cameras ?? []; int at = Math.Max(0, Array.IndexOf(all, who.Camera)); string name = all.Length == 0 ? "looking" : all.Length == 1 && who.Camera == "" ? "none found" : all[at] == AnyCamera.Obs ? "from OBS" : all[at];
        Go(x, "Your camera", "Which one looks at you. OBS stands for the virtual camera of OBS.", name, all.Length > 1 ? Tint.Green : Tint.Yellow, "Change", () => NextCamera(f), all.Length > 1);
        Go(x, "Measure me again", "For new shoes, another room or somebody else. It takes about a minute.", "", Tint.Grey, "Start", () => { Shut(); f.Again(); }, Rides);
        Tick(x, "The camera is mirrored", "Turn it over when a step to the left takes you to the right.", who.Mirrored, () => f.Mirror());
        Tick(x, "Walk or jog by doing it", "Off, only the K key and the button change it.", Feels.Follows, () => Feels = Feels with { Follows = !Feels.Follows });
        Tick(x, "Raised hands are buttons", "One hand held up is yes while you stand or are asked something, both are back.", Feels.Hands, () => Feels = Feels with { Hands = !Feels.Hands });
        Tell("While you stream", "In OBS, press the cog beside Start Virtual Camera, choose Source and your webcam, then start it. The game finds it.", "read below");
        Tell("Your privacy", "Nobody ever sees your picture: the game shows a stick figure, and keeps and sends nothing.", "read below");
        void Tell(string what, string text, string say) { int y = Line(x, what, text); D.Right(D.Plain, say, x + AllW - 220, y + 3, Tint.Grey, true, 2); D.Place(x, y, AllW - 208, AllLine - 3); }
    }

    /// <summary>Looks for the names of the cameras, which turns none of them on.</summary>
    void FindCameras() { if (_looks == null) _looks = Task.Run(Cameras); else if (_looks.IsCompletedSuccessfully) _cameras = [.. _looks.Result.Distinct(), AnyCamera.Obs]; }
    /// <summary>The next camera there is, and OBS after the last.</summary>
    public void NextCamera(OnFoot f) { if (_cameras is { Length: > 1 } all) f.Choose(all[(Math.Max(0, Array.IndexOf(all, f.Jogger.Who.Camera)) + 1) % all.Length]); }

    /// <summary>How going on foot feels, nine lines of it.</summary>
    [Section("On foot", 20, "How it feels")]
    void FeetFeel(int x)
    {
        var f = Feels; string[] three = ["Easy", "Normal", "Hard"];
        Pick(x, "Counting steps", "Generous catches small shuffles. Strict lets you sway and dance without walking off.", ["Strict", "Normal", "Generous"], f.Steps, 122, i => Feels = f with { Steps = i });
        Set(x, "Your movement is worth", "More when it is too hard for you, less when it is too easy. 100% is as you were measured.", $"{f.Worth * 100:0}%", d => Feels = f with { Worth = Math.Clamp(MathF.Round(f.Worth * 20 + d) / 20, 0.5f, 1.5f) });
        Pick(x, "Quick feet", "Hard: your steps must be much quicker than at your easy pace.", three, f.Quick, 98, i => Feels = f with { Quick = i });
        Pick(x, "High knees", "Hard: your knees must come much higher than at your easy pace.", three, f.High, 98, i => Feels = f with { High = i });
        Pick(x, "You steer by", "Both, a step to the side, leaning over, or neither: then an arm or the keys.", ["Both", "Steps", "Leaning", "Neither"], f.Steers, 96, i => Feels = f with { Steers = i });
        Pick(x, "Turning begins", "Late: you may drift far from your place before it turns you.", ["Soon", "Normal", "Late"], f.Middle, 98, i => Feels = f with { Middle = i });
        Pick(x, "Lift an arm to turn", "The left arm turns left, the right arm right, for as long as it is up.", ["Off", "Gentle", "Normal", "Strong"], f.Arms, 96, i => Feels = f with { Arms = i });
        Set(x, "Strength of turning", "More: a smaller step or lean is enough.", $"{_wants.SteerFoot * 100:0}%", d => _wants.SteerFoot = Math.Clamp(MathF.Round(_wants.SteerFoot * 10 + d) / 10, 0.5f, 2));
        Go(x, "As it was", "Puts the lines above back to how they were on the first day. What was measured of you stays.", "", Tint.Grey, "Reset", () => { Feels = new() { Hands = f.Hands, Follows = f.Follows }; _wants.SteerFoot = 1; Changed?.Invoke(); });
    }

    static readonly (string Name, string Icon)[] s_tries = [("Bike", "icon_bike"), ("On foot", "icon_foot"), ("Keys", "icon_keys")];
    /// <summary>Opens the page where everything can be tried, with what the player uses.</summary>
    public void TryOut(Bench.With? with = null)
    {
        _tries = with ?? (First is { Open: true } b ? b.At == Mode.Foot ? Bench.With.Feet : Bench.With.Bike : P.ByKeys ? Bench.With.Keys : P.Now.OnFoot ? Bench.With.Feet : Bench.With.Bike);
        (_fromAll, Pane) = (Pane == Pane.Options, Pane.Try); (_bench, _tryAt) = (new(P.Bike.Settings, P.Bike.Rider), _clock); D.Forget(); _painted = -1;
    }

    void TryPage(int x, int y)
    {
        Sheet2(x, y, "Try it out"); _bench ??= new(P.Bike.Settings, P.Bike.Rider); var b = _bench;
        // in short steps, so that a slow picture leaves nothing out
        for (double gap = Math.Min(0.5, _clock - _tryAt); gap > 1e-4; gap -= 1 / 30.0) b.Step((float)Math.Min(gap, 1 / 30.0), _tries, P.Bike, First is { Open: true }, Camera?.Jogger, Feels, _tries switch { Bench.With.Bike => _wants.SteerBike, Bench.With.Feet => _wants.SteerFoot, _ => _wants.SteerKeys }); _tryAt = _clock;
        for (int i = 0; i < s_tries.Length; i++)
        {
            var n = (Bench.With)i; int by = y + 52 + i * 38; bool on = _tries == n; Knob(x + 14, by, 168, 35, on); if (Art[s_tries[i].Icon] != null) C.Mid(Art[s_tries[i].Icon], x + 18, by, 36, 35); D.Text(D.Bold, s_tries[i].Name, x + 60, by + 4, on ? Tint.White : Tint.Orange, true, 2);
            D.Place(x + 14, by, 168, 35, new Option("Try", s_tries[i].Name, () => _tries = n));
        }
        Seen1(b, x + 14, y + 170, 168, AllH - 184);
        (_why, _ay) = (null, y + 52); if (_tries == Bench.With.Bike) BikeFeel(x + 194); else if (_tries == Bench.With.Feet) FeetFeel(x + 194); else SteerOptions(x + 194);
        int hy = y + AllH - 72; D.Sunk(x + 194, hy, AllW - 208, 58); string say = _why ?? (b.Real ? "Change a line and see at once what it does to you." : _tries switch
        {
            Bench.With.Feet => "Somebody made up shows it. With your camera on (J in the game) you see yourself as a stick figure.", Bench.With.Bike => "Somebody made up rides here. Connect your trainer and it is you.", _ => "Hold A or D, or watch what they do.",
        });
        var lines = D.Plain.Break(say, (AllW - 228) / 2); for (int i = 0; i < Math.Min(2, lines.Count); i++) D.Text(D.Plain, lines[i], x + 204, hy + (lines.Count == 1 ? 14 : 1) + i * 26, _why == null ? 0xD8D0B0 : Tint.Yellow, true, 2);
        Cross(x, y);
    }

    /// <summary>Whoever is tried, live: the figure or the hill, the road and where the steering takes them, and what the game makes of the legs.</summary>
    void Seen1(Bench b, int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); C.Fill(x + 2, y + 2, w - 4, h - 4, 0x0E0C09, 170); var n = b.Now; bool feet = _tries == Bench.With.Feet, bike = _tries == Bench.With.Bike; int fy = y + (C.Half ? 34 : 22), fh = C.Half ? 150 : 116, each = C.Half ? 30 : 18;
        D.Middle(D.Plain, b.Real ? "This is you" : C.Half ? "Made up" : "Made up: " + b.Does, x, y + 6, w, b.Real ? Tint.Green : 0xD8D0B0);
        if (feet) { C.Clip(x + 2, fy, w - 4, fh); Sticks(b.Shown, x + 4, fy, w - 8, fh, 5, b.Real && Camera!.Jogger.Who.Mirrored); C.Whole(); }
        else if (bike)
        {
            // the hill that is there, and the one the legs feel
            int gy = fy + 78; void Hill(float slope, int ink, string name, int ty) { for (int i = 0; i < w - 24; i++) { int up = (int)(slope * i * 3.6f); C.Fill(x + 12 + i, gy - up, 1, 3, ink); } D.Text(D.Plain, name, x + 10, ty, ink); D.Right(D.Bold, $"{slope * 100:0.0}%", x + w - 10, ty, ink); }
            Hill(b.Slope, 0xB8AE96, "The hill", fy + 86); Hill(n.FeltSlope, Tint.Orange, C.Half ? "Legs" : "In your legs", fy + (C.Half ? 114 : 102));
        }
        else foreach (var (key, on, kx) in new[] { ("A", n.Steer < -0.1f, 24), ("D", n.Steer > 0.1f, 92) }) { Knob(x + kx, fy + 34, 52, 52, on); D.Middle(D.Large, key, x + kx, fy + 46, 52, on ? Tint.White : Tint.Orange); }
        // the road from above
        int ry = fy + fh + 6; C.Fill(x + 8, ry, w - 16, 26, 0x4A4238); C.Fill(x + 8, ry, 3, 26, 0x8A8070); C.Fill(x + w - 11, ry, 3, 26, 0x8A8070); C.Fill(x + w / 2 - 1, ry + 4, 2, 18, 0x6A6050); int mx = x + w / 2 + (int)(b.Across * (w / 2 - 24)); C.Disc(mx, ry + 13, 8, 0); C.Disc(mx, ry + 13, 6.5f, Tint.Yellow);
        int ly = ry + 34; void Row(string name, string value, int ink = Tint.White) { D.Text(D.Plain, name, x + 10, ly + 2, Tint.Orange); D.Right(D.Bold, value, x + w - 10, ly, ink); ly += each; }
        if (bike) { Row("Watts", $"{n.Watts:0}"); if (n.Cadence > 0 || n.Watts <= 0) Row("Rpm", $"{n.Cadence:0}"); if (n.Gear > 0) Row("Gear", $"{n.Gear}"); if (n.Heart > 0) Row("Pulse", $"{n.Heart:0}"); Row(C.Half ? "Push" : "This push", $"{n.Push * 100:0}%"); }
        else if (feet) { Row(C.Half ? "You" : "Way of going", n.Cadence <= 0 ? "stands" : n.Walks ? "walks" : "jogs"); Row(C.Half ? "Steps" : "Steps a minute", $"{b.Pace:0}"); Row(C.Half ? "Quick" : "Quick feet", n.Cadence >= Rules.Ride.QuickStrides ? "yes" : "no", n.Cadence >= Rules.Ride.QuickStrides ? Tint.Green : Tint.Grey); Row(C.Half ? "Knees" : "High knees", n.Knees >= Rules.Ride.HighKnees ? "yes" : "no", n.Knees >= Rules.Ride.HighKnees ? Tint.Green : Tint.Grey); }
        else Row(C.Half ? "" : "Turning", MathF.Abs(n.Steer) < 0.1f ? "straight on" : n.Steer < 0 ? "left" : "right");
        if (_tries == Bench.With.Keys) return; Row("Effort", $"{n.Effort * 100:0}%", Tint.Yellow); D.Bar(x + 10, ly, w - 20, 12, n.Effort / 1.6f, 0xE0A020, 0x23201B);
    }
}
