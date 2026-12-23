using Rider.Bike;
using Rider.Body;
using Rider.Body.Eyes;
using Rider.Body.Gait;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>
/// The camera in the game, for jogging in place of the bike and for steering by leaning on it: turns the camera on and off, keeps what was measured, runs the setup and looks after the player. The camera never goes on by itself:
/// a player who has said yes before still presses the key each time.
/// </summary>
public sealed class OnFoot : IDisposable
{
    public enum Page : byte { None, Ask, Setup, LeanAsk, LeanTry }
    readonly BikeLink _bike; readonly string _file, _nets; readonly Func<string, ICamera> _open; readonly Care _care = new();
    public readonly Jogger Jogger; public Page Now { get; private set; }
    /// <summary>A quiet word about water, breaks and an easy start.</summary>
    public string Advice { get; private set; } = ""; double _adviceUntil, _time;
    /// <summary>Jogging.</summary>
    public bool On => _bike.Body == Jogger || Now == Page.Setup;

    /// <param name="open">Makes the camera of this name; tests and pictures give a made-up one.</param>
    public OnFoot(BikeLink bike, string file, Func<string, ICamera>? open = null)
    {
        (_bike, _file, _nets, _open) = (bike, file, Path.Combine(AppContext.BaseDirectory, "Content", "body"), open ?? (n => new SdlCamera(n)));
        Jogger = new(JogStore.Load(file), bike.Press);
    }

    // ---------- leaning, while the bike gives the watts ----------
    public readonly Leaner Leaner = new();
    /// <summary>Steering by leaning is on, or its try is running: the switch in the settings shows this.</summary>
    public bool Leans => _bike.Lean == Leaner || Now is Page.LeanAsk or Page.LeanTry;
    /// <summary>A page that waits for yes or no; Enter means yes there and nothing else.</summary>
    public bool Asks => Now is Page.Ask or Page.LeanAsk || Now == Page.LeanTry && Leaner.Try is { Unclear: true };
    /// <summary>The switch: asks, or starts the short try, or turns the camera off. Whoever jogs steers with a side step already.</summary>
    public void ToggleLean()
    {
        if (Leans) { StopLean(); return; } if (On || Now != Page.None) { Tell("You steer by stepping aside or leaning over already", 6); return; }
        if (Jogger.Who.Leans) TryLean(true); else Now = Page.LeanAsk;
    }
    /// <param name="camera">False for somebody made up: see <see cref="Leaner.Pretend"/>.</param>
    public void TryLean(bool camera) { Leaner.Try = new(); Now = Page.LeanTry; if (!camera) return; var name = Jogger.Who.Camera; Leaner.Watch(() => _open(name), _nets); }
    public void StopLean() { _bike.Lean = null; Leaner.Stop(); Leaner.Try = null; if (Now is Page.LeanAsk or Page.LeanTry) Now = Page.None; Advice = ""; }
    void StepLean(float dt)
    {
        Leaner.Cadence(_bike.Now.Cadence);
        if (Now == Page.LeanTry && Leaner.Try is { Done: true }) { Leaner.Try = null; Now = Page.None; _bike.Lean = Leaner; Tell("You're set. Lean and hold to turn, sit up to go straight on", 9); }
        if (_bike.Lean != Leaner) return;
        _unseen = Leaner.Step(0).Seen ? 0 : _unseen + dt; if (_unseen > 4) Tell(Leaner.Trouble ?? "I can't see you, so leaning doesn't steer just now. The ride goes on", 1);
    }
    float _unseen;

    /// <summary>The one key: asks, or starts, or stops.</summary>
    public void Toggle()
    {
        if (Leans) StopLean(); if (On || Now != Page.None) { Leave(); return; }
        if (Jogger.Who.Ready) Begin(); else Now = Page.Ask;
    }
    /// <summary>Yes on the asking page.</summary>
    public void Yes(bool gentle)
    {
        if (Now == Page.LeanAsk) { Jogger.Who = Jogger.Who with { Leans = true }; JogStore.Save(_file, Jogger.Who); TryLean(true); return; }
        if (Now == Page.LeanTry) { if (Leaner.Try is { Unclear: true } t) t.Again(); return; }
        if (Now != Page.Ask) return; Now = Page.Setup; Jogger.Setup = new(gentle); Watch();
    }
    /// <summary>Yes, with somebody made up instead of the camera: see <see cref="Jogger.Pretend"/>.</summary>
    public void Pretend() { Now = Page.Setup; Jogger.Setup = new(); }
    /// <summary>Measures again: new shoes, another room, another player.</summary>
    public void Again() { StopLean(); _bike.Body = null; Jogger.Stop(); Jogger.Setup = null; Now = Page.Ask; }
    public void Leave() { if (Leans) { StopLean(); return; } _bike.Body = null; Jogger.Stop(); Jogger.Setup = null; Now = Page.None; Advice = ""; }
    void Begin() { Watch(); _bike.Body = Jogger; }
    void Watch() { var name = Jogger.Who.Camera; Jogger.Watch(() => _open(name), _nets); }

    public void Step(float dt)
    {
        _time += dt; Keep(dt); Jogger.Heart(_bike.Now.Heart); StepLean(dt); if (_time > _adviceUntil) Advice = "";
        if (Now == Page.Setup && Jogger.Setup is { Done: true }) { Jogger.Setup = null; Now = Page.None; _bike.Body = Jogger; JogStore.Save(_file, Jogger.Who); Tell("You're set. One hand up is yes, both are back", 9); }
        if (Jogger.Learned) JogStore.Save(_file, Jogger.Who);
        if (_bike.Body != Jogger) return;
        _care.Step(dt, _bike.Now.Effort); if (_care.TryAdvice(out var a)) Tell(a, 12);
    }
    double _kept; int _pictures, _counted; float _lost, _still, _moved, _hard; string _wrong = "";
    /// <summary>What a jog leaves in the game's log, so that its report says how well it went: numbers once a minute, never a picture.</summary>
    void Keep(float dt)
    {
        var j = Jogger; if (!j.Watching && _kept == 0) return;
        if ((j.Trouble ?? "") is var wrong && wrong != _wrong) { _wrong = wrong; if (wrong != "") Sapien.Core.Log.Warn("Camera: " + wrong); }
        var n = j.Step(0); if (!n.Seen) _lost += dt; else if (n.Effort <= 0) _still += dt; else { _moved += dt; _hard += n.Effort * dt; }
        _kept += dt; if (_kept < 60 && j.Watching) return; var s = j.Shown; var w = j.Who;
        Sapien.Core.Log.Say(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"On foot, {_kept:0} s{(Now == Page.Setup ? " of the setup" : "")}: {(j.Pictures >= _pictures ? j.Pictures - _pictures : j.Pictures) / _kept:0.0} pictures a second, {j.Took:0} ms each, light {s.Light:0.00}, {s.Sight}; {(j.Count >= _counted ? j.Count - _counted : j.Count)} steps, moving {_moved:0} s at effort {(_moved > 0 ? _hard / _moved : 0):0.00}, still {_still:0} s, not seen {_lost:0} s. Own: easy {w.Chat:0.00}, most {w.Sprint:0.00}, {w.Rate:0} steps, lift {w.Lift:0.00}{(w.Gentle ? ", walking" : "")}"));
        (_kept, _lost, _still, _moved, _hard, _pictures, _counted) = (0, 0, 0, 0, 0, j.Pictures, j.Count);
    }
    void Tell(string text, float seconds) => (Advice, _adviceUntil) = (text, _time + seconds);
    public void Dispose() { Jogger.Dispose(); Leaner.Dispose(); }
}

/// <summary>`-note FILE`: one line a second of a try-out, in numbers only. Says how well the camera follows and what it costs in frames.</summary>
public sealed class FootNote(string file, OnFoot foot, BikeLink bike) : IDisposable
{
    int _lines;
    readonly StreamWriter _to = new(file) { AutoFlush = true }; double _since; float _longest; int _frames, _pictures; string _trouble = ""; bool _begun; int _second;
    public void Frame(float dt)
    {
        if (!_begun) { _begun = true; _to.WriteLine($"{Environment.ProcessorCount} threads, {Environment.OSVersion}\nsecond fps longest-ms camera pictures ms-each sight people light page step steps effort watts-kg steps-a-minute quick knees steer"); }
        _since += dt; _frames++; _longest = Math.Max(_longest, dt); if (_since < 1) return;
        if (foot.Leans) { Lean(); return; }
        var j = foot.Jogger; var s = j.Shown; var n = bike.Now; int seen = Math.Max(0, j.Pictures - _pictures); _pictures = j.Pictures;
        if ((j.Trouble ?? "") != _trouble) { _trouble = j.Trouble ?? ""; _to.WriteLine("trouble: " + (_trouble == "" ? "over" : _trouble)); }
        _to.WriteLine($"{++_second} {_frames / _since:0} {_longest * 1000:0} {(j.Watching ? "on" : "off")} {seen} {j.Took:0.0} {s.Sight} {s.People} {s.Light:0.00} {foot.Now} {j.Setup?.Part.ToString() ?? "-"} {j.Count} {n.Effort:0.00} {j.Working:0.00} {j.Pace:0} {n.Cadence:0} {n.Knees:0.00} {n.Steer:0.00}");
        (_since, _frames, _longest) = (0, 0, 0);
    }
    void Lean()
    {
        if (_lines++ == 0) _to.WriteLine("leaning: second fps longest-ms camera pictures ms-each sight people light page part watts cadence over busy steer trouble");
        var j = foot.Leaner; var s = j.Shown; var n = bike.Now; int seen = Math.Max(0, j.Pictures - _pictures); _pictures = j.Pictures; var (over, busy) = j.Leans;
        _to.WriteLine($"lean {++_second} {_frames / _since:0} {_longest * 1000:0} {(j.Watching ? "on" : "off")} {seen} {j.Took:0.0} {s.Sight} {s.People} {s.Light:0.00} {foot.Now} {j.Try?.Part.ToString() ?? "-"} {n.Watts:0} {n.Cadence:0} {over:0.00} {(busy ? 1 : 0)} {n.Steer:0.00} {j.Trouble}"); (_since, _frames, _longest) = (0, 0, 0);
    }
    public void Dispose() => _to.Dispose();
}

/// <summary>The setup on one screen, and while the camera is on the red dot with a small stick figure. The camera's picture itself is never shown or handed to the screen.</summary>
sealed class FootScreen
{
    readonly OnFoot _foot; readonly Screen _on, _sign; readonly Element _ask, _leanAsk, _go, _ring, _box; readonly Label? _head; readonly Label _title, _help, _say, _advice; readonly Bar _part = new("bar-call foot-part"); readonly Figure _large, _small; readonly Label[] _steps = new Label[5];
    static readonly string[] Names = ["Place", "Stand", "Jog", "Step aside", "Sprint"];

    public FootScreen(Stage stage, OnFoot foot)
    {
        _foot = foot;
        _on = stage.Screen(30, "Hud", "Rider"); _on.Shown = false;
        var w = Ui.Window(_on, "foot", "Run on the spot", out _head);
        _ask = Ui.Box(w, "foot-ask"); Ui.Text(_ask, "foot-title", Setup.Ask); Ui.Text(_ask, "foot-text", Setup.Promise); Ui.Text(_ask, "page-head", "Before you start");
        foreach (var s in Setup.Safety) Ui.Text(_ask, "foot-safe", s);
        var keys = Ui.Box(_ask, "foot-keys"); foreach (var (key, text) in new[] { ("Enter", "Yes, jogging"), ("M", "Yes, walking or marching"), ("Esc", "Not now") }) { var k = Ui.Box(keys, "foot-key"); Ui.Key(k, key); Ui.Text(k, "foot-keytext", text); }
        _leanAsk = Ui.Box(w, "foot-ask"); Ui.Text(_leanAsk, "foot-title", LeanTry.Ask); Ui.Text(_leanAsk, "foot-text", LeanTry.Promise); Ui.Text(_leanAsk, "page-head", "How it works");
        foreach (var s in LeanTry.Tips) Ui.Text(_leanAsk, "foot-safe", s);
        var yes = Ui.Box(_leanAsk, "foot-keys"); foreach (var (key, text) in new[] { ("Enter", "Yes, watch me lean"), ("Esc", "Not now") }) { var k = Ui.Box(yes, "foot-key"); Ui.Key(k, key); Ui.Text(k, "foot-keytext", text); }
        _go = Ui.Box(w, "foot-go"); var left = Ui.Box(_go, "foot-view"); _large = new(left, 520, 520, 9);
        var right = Ui.Box(_go, "foot-words"); var list = Ui.Box(right, "foot-steps"); for (int i = 0; i < _steps.Length; i++) _steps[i] = Ui.Text(list, "foot-step", Names[i]);
        _title = Ui.Text(right, "foot-title"); _help = Ui.Text(right, "foot-text"); right.Add(_part);

        _sign = stage.Screen(12, "Hud", "Rider"); _sign.Shown = false;
        var box = _box = Ui.Box(_sign, "eye"); Ui.Box(box, "eye-dot"); Ui.Text(box, "eye-text", "Camera on"); _small = new(Ui.Box(box, "eye-view"), 96, 96, 3);
        _ring = Ui.Box(_sign, "eye-hold"); _say = Ui.Text(_sign, "eye-say"); _advice = Ui.Text(_sign, "eye-advice");
    }

    public void Frame()
    {
        var j = _foot.Jogger; bool leans = _foot.Leans; var s = leans ? _foot.Leaner.Shown : j.Shown; bool page = _foot.Now != OnFoot.Page.None, watching = j.Watching || _foot.Leaner.Watching;
        _on.Shown = page; _sign.Shown = watching || j.Trouble != null && _foot.On || _foot.Advice != ""; if (page && _head != null) _head.Text = leans ? "Steer by leaning" : "Run on the spot";
        Ui.On(_ask, "gone", _foot.Now != OnFoot.Page.Ask); Ui.On(_leanAsk, "gone", _foot.Now != OnFoot.Page.LeanAsk); Ui.On(_go, "gone", _foot.Now is not (OnFoot.Page.Setup or OnFoot.Page.LeanTry));
        if (_foot.Now == OnFoot.Page.Setup && j.Setup is { } u)
        {
            _title.Text = u.Title; _help.Text = j.Trouble ?? u.Help; _part.Set(u.Progress); _large.Show(s, j.Who.Mirrored);
            for (int i = 0; i < _steps.Length; i++) { _steps[i].Text = i == 4 && u.Gentle ? "Brisk" : i == 2 && u.Gentle ? "Walk" : Names[i]; Ui.On(_steps[i], "done", i < (int)u.Part); Ui.On(_steps[i], "now", i == (int)u.Part); }
        }
        if (_foot.Now == OnFoot.Page.LeanTry && _foot.Leaner.Try is { } t)
        {
            _title.Text = t.Title; _help.Text = _foot.Leaner.Trouble ?? (t.Unclear ? t.Help + " Enter: again. Esc: leave it off." : t.Help); _part.Set(t.Progress); _large.Show(s, false);
            for (int i = 0; i < _steps.Length; i++) { _steps[i].Text = LeanTry.Names[i]; Ui.On(_steps[i], "done", i < (int)t.Part && !t.Unclear); Ui.On(_steps[i], "now", i == (int)t.Part); }
        }
        if (!_sign.Shown) return; Ui.On(_box, "gone", !watching);
        _small.Show(s, !leans && j.Who.Mirrored);
        string say = page || !_foot.On ? "" : j.Trouble ?? (j.Step(0).Seen ? "" : Setup.Say(s.Sight)); _say.Text = say; Ui.On(_say, "gone", say == "");
        _advice.Text = _foot.Advice; Ui.On(_advice, "gone", page || say != "" || _foot.Advice == "");
        Ui.On(_ring, "gone", page || s.HandsUp <= 0); _ring.Width = 220 * s.HandsUp;
    }

    /// <summary>Bones as thin boxes. Shown as in a mirror, since that is how people know themselves.</summary>
    sealed class Figure
    {
        static readonly (Joint A, Joint B)[] Bones = [(Joint.ShoulderL, Joint.ShoulderR), (Joint.ShoulderL, Joint.HipL), (Joint.ShoulderR, Joint.HipR), (Joint.HipL, Joint.HipR), (Joint.ShoulderL, Joint.ElbowL), (Joint.ElbowL, Joint.WristL), (Joint.ShoulderR, Joint.ElbowR), (Joint.ElbowR, Joint.WristR), (Joint.HipL, Joint.KneeL), (Joint.KneeL, Joint.AnkleL), (Joint.HipR, Joint.KneeR), (Joint.KneeR, Joint.AnkleR)];
        readonly Element[] _bones = new Element[Bones.Length]; readonly Element _head; readonly float _w, _h, _thick;
        public Figure(Element on, float w, float h, float thick) { (_w, _h, _thick) = (w, h, thick); for (int i = 0; i < _bones.Length; i++) { _bones[i] = Ui.Box(on, "bone"); _bones[i].Height = thick; } _head = Ui.Box(on, "bone head"); }
        public void Show(in Shown s, bool mirrored)
        {
            float k = s.High > 0 ? MathF.Min(_w / s.Wide, _h / s.High) : 0; var from = new System.Numerics.Vector2((_w - s.Wide * k) / 2, (_h - s.High * k) / 2); int wide = s.Wide;
            System.Numerics.Vector2 At(System.Numerics.Vector2 p) => from + new System.Numerics.Vector2(mirrored ? p.X : wide - p.X, p.Y) * k;
            for (int i = 0; i < Bones.Length; i++)
            {
                var (a, b) = Bones[i]; bool there = k > 0 && s.Skeleton.Has(a, b); Ui.On(_bones[i], "gone", !there); if (!there) continue;
                var p = At(s.Skeleton.Point(a)); var d = At(s.Skeleton.Point(b)) - p; float l = d.Length(); var m = p + d / 2;
                _bones[i].Width = l + _thick; _bones[i].Left = m.X - (l + _thick) / 2; _bones[i].Top = m.Y - _thick / 2; _bones[i].Turn = MathF.Atan2(d.Y, d.X) * 180 / MathF.PI;
            }
            bool head = k > 0 && s.Skeleton[Joint.Nose].Z > .3f; Ui.On(_head, "gone", !head); if (!head) return;
            float r = MathF.Max(_thick * 1.5f, (s.Skeleton.Shoulders - s.Skeleton.Hips).Length() * .19f * k); var n = At(s.Skeleton.Point(Joint.Nose));
            (_head.Width, _head.Height, _head.Left, _head.Top) = (r * 2, r * 2, n.X - r, n.Y - r);
        }
    }
}

/// <summary>The robot on its feet: somebody made up jogs what the robot's legs should do, and the game sees them only through the thinking behind the camera. For `Rider try -foot`.</summary>
sealed class RobotFeet
{
    readonly Jogger _jogger = new(new()); readonly Rider.Body.Sim.MadeUp _body = new() { Lift = 0.3f }; readonly BikeLink _bike; double _next; float _rate = 150;
    public RobotFeet(BikeLink bike)
    {
        _bike = bike; bike.Pretend = null; double t = -30;
        // the own chatting jog and the own sprint first, as the setup measures them
        float Work(float rate, float lift, double until) { (_body.Rate, _body.Lift) = (rate, lift); for (; t < until; t += 1 / 30.0) _jogger.See(true, _body.Step(t, 1 / 30f), t); return _jogger.Working; }
        float chat = Work(150, 0.3f, -12), sprint = Work(210, 0.6f, -4); _jogger.Who = new() { Chat = chat, Sprint = sprint }; Work(0, 0.3f, 0); bike.Body = _jogger;
    }
    /// <param name="steer">Where the robot wants to go: it steps aside for it.</param>
    public void Step(double time, KeyLegs want, float steer)
    {
        if (time < _next) return; _next = time + 1 / 30.0;
        bool quick = want.From >= 90, heavy = want.To is > 0 and <= 76; float now = _jogger.Step(0).Effort;
        // like anybody: a little faster when it should be harder, and higher knees when asked
        _body.Lift += ((heavy ? 0.75f : quick ? 0.12f : want.Effort > 1 ? 0.55f : 0.3f) - _body.Lift) * 0.1f; _body.Bounce = quick ? 0.05f : 0.08f;
        _rate = Math.Clamp(_rate + Math.Clamp(want.Effort - now, -0.4f, 0.4f) * 2.5f, quick ? 176 : 70, 235);
        _body.Rate = want.Effort <= 0 ? 0 : _rate; _body.Aside += Math.Clamp(steer * 0.5f - _body.Aside, -0.07f, 0.07f);
        _jogger.See(true, _body.Step(time, 1 / 30f), time + 0.03);
    }
}
