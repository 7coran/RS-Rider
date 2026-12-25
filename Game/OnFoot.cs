using Rider.Bike;
using Rider.Body;
using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Game;
using FootFeel = Rider.Body.Gait.Feel;

/// <summary>
/// The camera in the game, for jogging in place of the bike and for steering by leaning on it: turns the camera on and off, keeps what was measured, runs the setup and looks after the player. The camera never goes on by itself:
/// it is asked for once after every start of the game, also of a player who said yes another day, and it goes off when the bike takes over.
/// </summary>
public sealed class OnFoot : IDisposable
{
    public enum Page : byte { None, Ask, Setup, LeanAsk, LeanTry, Light }
    /// <summary>Somebody said yes to the camera since the game was started. Kept nowhere: another day it is asked again.</summary>
    bool _agreed;
    readonly BikeLink _bike; readonly string _file, _nets; readonly Func<string, ICamera> _open; readonly Care _care = new();
    public readonly Jogger Jogger; public Page Now { get; private set; }
    /// <summary>A quiet word about water, breaks and an easy start.</summary>
    public string Advice { get; private set; } = ""; double _adviceUntil, _time;
    /// <summary>Jogging.</summary>
    public bool On => _bike.Body == Jogger || Now == Page.Setup || _waits;
    /// <summary>The camera is on, and whatever moved the rider before goes on doing so until it sees somebody move.</summary>
    bool _waits, _rests; float _stood;
    /// <summary>The keys move the rider while the feet rest. The camera stays on, and the next steps take over again.</summary>
    public void Rest() { if (_bike.Body == Jogger) { _bike.Body = null; _waits = _rests = true; } }
    public bool Rests => _rests;
    /// <summary>On foot, or on the way there: the question or the setup is open.</summary>
    public bool Busy => On || Now is Page.Ask or Page.Light;

    /// <param name="open">Makes the camera of this name; tests and pictures give a made-up one.</param>
    public OnFoot(BikeLink bike, string file, Func<string, ICamera>? open = null)
    {
        (_bike, _file, _nets, _open) = (bike, file, Path.Combine(AppContext.BaseDirectory, "Content", "body"), open ?? (n => new AnyCamera(n)));
        Jogger = new(JogStore.Load(file), bike.Press);
    }

    // ---------- leaning, while the bike gives the watts ----------
    public readonly Leaner Leaner = new();
    /// <summary>Steering by leaning is on, or its try is running: the switch in the settings shows this.</summary>
    public bool Leans => _bike.Lean == Leaner || Now is Page.LeanAsk or Page.LeanTry;
    /// <summary>A page that waits for yes or no; Enter means yes there and nothing else.</summary>
    public bool Asks => Now is Page.Ask or Page.Light or Page.LeanAsk || Now == Page.LeanTry && Leaner.Try is { Unclear: true };
    /// <summary>The switch: asks, or starts the short try, or turns the camera off. Whoever jogs steers with a side step already.</summary>
    public void ToggleLean()
    {
        if (Leans) { StopLean(); return; } if (On || Now != Page.None) { Tell("You steer by stepping aside or leaning over already", 6); return; }
        if (Jogger.Who.Leans && _agreed) TryLean(true); else Now = Page.LeanAsk;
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
        if (!Jogger.Who.Ready) Now = Page.Ask; else if (_agreed) Begin(); else Now = Page.Light;
    }
    /// <summary>Yes on the asking page.</summary>
    public void Yes(bool gentle)
    {
        if (Now == Page.Light) { (Now, _agreed) = (Page.None, true); Begin(); return; }
        if (Now == Page.LeanAsk) { _agreed = true; Jogger.Who = Jogger.Who with { Leans = true }; JogStore.Save(_file, Jogger.Who); TryLean(true); return; }
        if (Now == Page.LeanTry) { if (Leaner.Try is { Unclear: true } t) t.Again(); return; }
        if (Now != Page.Ask) return; (Now, _agreed) = (Page.Setup, true); Jogger.Setup = new(gentle); Watch();
    }
    /// <summary>Yes, with somebody made up instead of the camera: see <see cref="Jogger.Pretend"/>.</summary>
    public void Pretend(bool gentle = false) { Now = Page.Setup; Jogger.Setup = new(gentle); }
    /// <summary>Walk instead of jog, or back: the same key and button at any moment.</summary>
    public void Swap() { if (On) Jogger.Swap(); }
    public bool Walks => Jogger.Walks;

    /// <summary>What the player set about how they are taken, kept at once.</summary>
    public void Set(FootFeel feel) { Jogger.Feel = feel; JogStore.Save(_file, Jogger.Who); }
    /// <summary>Another camera, from the next picture on when one is on already.</summary>
    public void Choose(string camera)
    {
        Jogger.Who = Jogger.Who with { Camera = camera }; JogStore.Save(_file, Jogger.Who); if (Leaner.Watching) { Leaner.Stop(); Leaner.Watch(() => _open(camera), _nets); } else if (Jogger.Watching) { Jogger.Stop(); Watch(); }
    }
    public void Mirror() { Jogger.Who = Jogger.Who with { Mirrored = !Jogger.Who.Mirrored }; JogStore.Save(_file, Jogger.Who); }

    /// <summary>Measures again: new shoes, another room, another player.</summary>
    public void Again() { StopLean(); _waits = _rests = false; _bike.Body = null; Jogger.Stop(); Jogger.Setup = null; Now = Page.Ask; }
    public void Leave() { if (Leans) { StopLean(); return; } _waits = _rests = false; _bike.Body = null; Jogger.Stop(); Jogger.Setup = null; Now = Page.None; Advice = ""; }
    void Begin() { Watch(); (_waits, _rests, _stood) = (true, false, 0); }
    void Watch() { var name = Jogger.Who.Camera; Jogger.Watch(() => _open(name), _nets); }

    public void Step(float dt)
    {
        _time += dt; Keep(dt); Jogger.Heart(_bike.Now.Heart); StepLean(dt); if (_time > _adviceUntil) Advice = "";
        if (Now == Page.Setup && Jogger.Setup is { Done: true }) { Jogger.Setup = null; Now = Page.None; _bike.Body = Jogger; JogStore.Save(_file, Jogger.Who); Tell("You're set. One hand up is yes, both are back", 9); }
        // the first steps take over, or whoever only stands there for a while
        if (_waits) { var n = Jogger.Step(0); _stood = n.Seen ? _stood + dt : 0; if (n.Effort > 0.1f || !_rests && _stood > 3) { _waits = _rests = false; _bike.Body = Jogger; } }
        if (Jogger.Swapped && Now != Page.Setup) Tell(Jogger.Walks ? "Walking. An easy walk counts as much as a jog, only the way takes longer (K)" : "Jogging. You get about faster now (K)", 6);
        if (Jogger.Learned) JogStore.Save(_file, Jogger.Who);
        if (_bike.Body != Jogger) return;
        _care.Step(dt, _bike.Now.Effort); if (_care.TryAdvice(out var a)) Tell(a, 12);
    }
    double _kept; int _pictures, _counted; float _lost, _still, _moved, _hard; string _wrong = "", _name = "";
    /// <summary>What a jog leaves in the game's log, so that its report says how well it went: numbers once a minute, never a picture.</summary>
    void Keep(float dt)
    {
        var j = Jogger; if (!j.Watching && _kept == 0) return;
        if ((j.Trouble ?? "") is var wrong && wrong != _wrong) { _wrong = wrong; if (wrong != "") Sapien.Core.Log.Warn("Camera: " + wrong); }
        if (j.From is { Length: > 0 } name && name != _name) Sapien.Core.Log.Say($"Camera: the picture comes from {_name = name}, wanted {(j.Who.Camera == "" ? "any" : j.Who.Camera)}");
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
