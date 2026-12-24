using System.Numerics;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Rules;
using SDL;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// `Rider ride -drive FILE [-body]`: the game itself, in its real window, played by whoever writes lines to FILE instead of by a hand. Every line goes the way of a real key, click or pedal, so what
/// works here works for a player. Time runs as fast as the computer can, and only what is looked at is drawn. A made-up KICKR stands beside it, or with -body somebody in front of a made-up camera.
/// What happened is written to FILE.out: each new goal, line, offer, chat line and call once, with the time of the ride, and "done N" after line N. `tools/drive.sh` sends lines and waits.
/// <code>
/// go 10                 ten seconds pass                 until said 60          until somebody speaks, or offer, choice, quiet, doing NAME, pane NAME, at NAME, first, ride, or a sixtieth second
/// legs 0.7 85           push at 70 % of an hour's best    feet 150 0.3 [aside]    steps a minute, how high the knees go, metres to the side
/// arms LeftOut          what the body before the camera does with its arms: LeftOut, RightOut, OneUp, BothUp, Swing, Drink
/// tap RETURN            a key, by SDL's name              hold W+LSHIFT 5         several, for so many seconds
/// press Adventure       a click on the first text on the screen that begins so; "press 2 Take" the second; rpress the right button
/// click 640 300, wheel -3, type Steve                     in the lines of the interface
/// text                  every text on the screen           state                    where the rider stands
/// near banker           set down at the crossing next to a place of the world file
/// shot NAME             a picture beside FILE             robot on|off             the made-up rider of `try` plays, with real presses, and is led at every crossing
/// wander SEED SECONDS   W, A, S, D, Shift and the arrows at random, for walking into everything         monkey SEED SECONDS   every key, and clicks anywhere
/// to PLACE METRES SEC   walks freely and straight towards a place, feeling its way along walls         told    how the last wander went
/// robot keys [sprint]   the same with a keyboard only: W on the road, A, D, W and S in a fight, and Shift all the time if told
/// </code>
/// </summary>
sealed class Driven
{
    public const float Tick = 1 / 30f;
    readonly string _file, _dir; readonly StreamWriter _out; readonly KeyLegs _legs = new(); readonly SimRadio _radio; readonly SimTrainer _trainer; readonly bool _afoot; readonly Rider.Body.Sim.MadeUp _body = new() { Middle = new(320, 215), PixelsAMetre = 190, Rate = 0 };
    readonly Queue<string> _lines = []; long _read; int _n; double _time, _left, _most; string[]? _until; SDL_Scancode[] _held = []; bool _click, _rclick, _shoots; string _shot = ""; int _drawn; Robot? _robot; string _start = "";
    readonly List<(string Text, int X, int Y)> _texts = []; readonly Dictionary<string, string> _was = []; int _chat; Vector2 _at = new(0.5f);
    public IRadio Radio => _radio; public bool Afoot => _afoot; public bool Draws { get; private set; } = true; public Play Play = null!; public OnFoot Foot = null!; public Begin Begin = null!; public View View = null!;

    public Driven(string file, bool afoot, bool alone = false)
    {
        (_file, _dir, _afoot) = (file, Path.GetDirectoryName(Path.GetFullPath(file))!, afoot); File.AppendAllText(file, ""); _out = new(file + ".out") { AutoFlush = true };
        _trainer = new(SimKind.Kickr, "sim:1", new Uneven(_legs), 113 /* what the game takes for a new rider of 75 kg */) { Rolls = 75, Ratio = 2.27f }; _radio = afoot || alone ? new() : new(_trainer); Old.Canvas.Heard = (s, x, y) => { if (s.Length > 1) _texts.Add((s, x, y)); };
    }
    /// <summary>A camera that never brings a picture: the joints come from somebody made up.</summary>
    public sealed class Blind : Rider.Body.Eyes.ICamera { public string Name => "Made up"; public string? Trouble => null; public double Now => 0; public bool Read(Rider.Body.Eyes.Picture into) { Thread.Sleep(5); return false; } public void Dispose() { } }

    /// <summary>Real legs are never quite even, and the game takes numbers that never move for a stuck sensor.</summary>
    sealed class Uneven(IPedals legs) : IPedals { float _time; public void Step(float dt, float ftp, out float watts, out float cadence, out float heart) { legs.Step(dt, ftp, out watts, out cadence, out heart); _time += dt; float sway = 0.02f * MathF.Sin(_time * 1.9f) + 0.015f * MathF.Sin(_time * 4.7f + 1); (watts, cadence) = (watts * (1 + sway), cadence * (1 + 0.6f * sway)); } }
    void Say(string what) => _out.WriteLine($"{(int)_time / 60}:{(int)_time % 60:00} {what}");
    void Next()
    {
        while (_left <= 0 && _until == null && !_shoots)
        {
            if (_lines.Count == 0)
            {
                using var f = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); f.Position = _read; string s = new StreamReader(f).ReadToEnd(); int end = s.LastIndexOf('\n'); if (end < 0) { Thread.Sleep(20); return; }
                _read += System.Text.Encoding.UTF8.GetByteCount(s[..(end + 1)]); foreach (string l in s[..end].Split('\n')) _lines.Enqueue(l.Trim());
            }
            string line = _lines.Dequeue(); _n++; try { Do(line); } catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException) { _out.WriteLine("WRONG LINE " + line + ": " + e.Message); }
            if (_left <= 0 && _until == null && !_shoots) _out.WriteLine("done " + _n);
        }
    }
    void Do(string line)
    {
        string[] w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0) return; float F(int i, float no = 0) => w.Length > i ? float.Parse(w[i]) : no; string rest = line[w[0].Length..].Trim();
        switch (w[0])
        {
            case "go": _left = F(1); break;
            case "until": _most = _time + F(w.Length - 1); _until = w[1..^1]; _start = Know(_until[0]); break;
            case "legs": _legs.Effort = F(1); (_legs.From, _legs.To) = w.Length > 2 ? ((int)F(2), (int)F(2)) : (0, 0); break;
            case "feet": (_body.Rate, _body.Lift, _body.Aside) = (F(1), F(2, 0.3f), F(3)); break;
            case "arms": _body.Hands = Enum.Parse<Rider.Body.Sim.MadeUp.Arms>(w[1], true); break;
            case "tap": case "hold": _held = [.. w[1].Split('+').Select(k => Enum.Parse<SDL_Scancode>("SDL_SCANCODE_" + k, true))]; _fresh = true; _left = w[0] == "tap" ? 0.12 : F(2); break;
            case "click": _at = new((F(1) + 0.5f) / View.Screen.D.C.W, (F(2) + 0.5f) / View.Screen.D.C.H); _click = true; _left = 0.2; break;
            case "press": case "rpress": case "over":
                int nth = w.Length > 2 && int.TryParse(w[1], out int k) ? k : 1; string find = nth > 1 || w.Length > 2 && w[1] == "1" ? rest[(rest.IndexOf(' ') + 1)..] : rest;
                var hits = _screen.Where(t => Clean(t.Text).StartsWith(find, StringComparison.OrdinalIgnoreCase)).ToArray(); if (hits.Length < nth) { _out.WriteLine($"NOT THERE: {find}"); break; }
                _at = new((hits[nth - 1].X + 4.5f) / View.Screen.D.C.W, (hits[nth - 1].Y + 7.5f) / View.Screen.D.C.H); (_click, _rclick) = (w[0] == "press", w[0] == "rpress"); _left = 0.2; break;
            case "wheel": _wheel = F(1); _left = 0.1; break;
            case "type": _typed = rest; _left = 0.1; break;
            case "text": (_shoots, _shot, _drawn) = (true, "", 0); break;
            case "state": State(); break;
            case "near": var spot = Play.Roads.Spots.FirstOrDefault(x => x.Id.StartsWith(rest)) ?? throw new FormatException("no such place"); Play.Riding.Put(Enumerable.Range(0, Play.Roads.At.Length).MinBy(i => Vector3.Distance(Play.Roads.At[i], spot.At))); break;
            case "shot": (_shoots, _shot, _drawn) = (true, rest, 0); break;
            case "free": Play.KeysFree = w[1] != "off"; Play.AsksKeys = w[1] == "asks"; Play.StartsFree = w[1] == "on"; break;
            case "robot": if (w[1] != "off") { Play.KeysFree = Play.AsksKeys = Play.StartsFree = false; } _byKeys = w[1] == "keys"; _sprints = w.Length > 2; if (_byKeys) _legs.Effort = 0; _robot = w[1] != "off" ? new Robot(Play, _byKeys ? _wish : _legs) { OnFoot = _afoot, Did = s => Say("robot: " + s) } : null; if (_robot == null) _legs.Effort = 0; if (_robot != null) (_legs.From, _legs.To) = (0, 0); Play.Guided = _robot != null; break;
            case "wander": case "monkey": _dice = new((int)F(1)); _left = F(2, 60); _wild = w[0] == "monkey"; _walked = new(); (_nextKeys, _held) = (0, []); break;
            case "to": _to = Play.Roads.Spots.FirstOrDefault(x => x.Id.StartsWith(w[1]))?.At ?? throw new FormatException("no such place"); _toFar = F(2, 4); _dice = new(3); _walked = new(); (_left, _nextKeys, _held, _path) = (F(3, 120), 0, [], null); break;
            case "told": Told1(); break;
            case "pane": View.Screen.Show(Enum.Parse<Old.Pane>(w[1], true), w.Length > 2 ? w[2] : null); _left = 0.3; break;
            case "letters": Begin.Wants!.Letters = (Old.Letters)(int)F(1); break;
            case "size": Begin.Wants!.Size = (int)F(1); break;
            default: throw new FormatException("unknown");
        }
    }
    /// <summary>The robot has a keyboard only: it holds W on the road, A, D, W or S when a blow comes, and Shift when it was told to sprint.</summary>
    bool _byKeys, _sprints; readonly KeyLegs _wish = new();
    bool _fresh; float _wheel; string? _typed; List<(string Text, int X, int Y)> _screen = [];
    static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<[0-9a-fA-F]{6}>|</>", "");
    void Texts() { string told = ""; foreach (var row in _screen.Where(t => t.Text != "RS Rider").GroupBy(t => (t.Text, t.X / 12, t.Y / 12)).Select(g => g.First()).OrderBy(t => t.Y / 6).ThenBy(t => t.X)) if (told != row.Text) _out.WriteLine($"  {row.X},{row.Y} {Clean(told = row.Text)}"); }
    void State()
    {
        var p = Play; var g = p.Game; var h = p.Hero;
        _out.WriteLine($"  {(Begin.Open ? "first page " + Begin.Page : p.JustRiding ? "just riding" : "adventure")}, {Begin.At}{(Begin.Keys ? ", keys" : "")}, {g.Doing} at {p.Riding.At.X:0},{p.Riding.At.Z:0} {p.Speed:0.0} m/s effort {p.Now.Effort:0.00} cadence {p.Now.Cadence:0} steer {p.Now.Steer:0.00} pane {View.Screen.Pane} tab {View.Screen.Tab} sheet {p.Sheet}; goal {p.GoalName}: {p.GoalText}; offer {p.Offer}; here {p.Here?.What}; route {p.Routes.Now}; trip {p.Tour.Goes}; life {(g.Fight is { } f ? $"{f.Health:0}" : "whole")} bag {string.Join(' ', h.Bag.Select(b => b.Key + "x" + b.Value))}; quests {string.Join(' ', h.Quests.Select(q => q.Key + "=" + q.Value))}; {h.Metres / 1000:0.0} km, total level {h.Total}, {h.Points.Sum():0} XP, seals {h.Seals}, {string.Join(' ', Enum.GetValues<Skill>().Where(s => h[s] > 1).Select(s => s + " " + h[s]))}");
    }
    string Know(string what) => what switch { "said" => Play.Said?.Says ?? "", "goal" => Play.GoalName, "offer" => Play.Offer ?? "", _ => "" };
    bool Met() => _until![0] switch
    {
        "said" => Play.Said != null && Play.Said.Says != _start, "goal" => Play.GoalName != _start, "offer" => Play.Offer != null && (_until.Length < 2 ? Play.Offer != _start : Play.Offer.StartsWith(string.Join(' ', _until[1..]))), "choice" => Play.Choices.Length > 0, "quiet" => Play.Said == null && Play.Choices.Length == 0,
        "doing" => Play.Game.Doing.ToString().Equals(_until[1], StringComparison.OrdinalIgnoreCase), "pane" => View.Screen.Pane.ToString().Equals(_until[1], StringComparison.OrdinalIgnoreCase), "at" => Play.Here?.What == _until[1], "first" => Begin.Open, "ride" => !Begin.Open,
        "quest" => Play.Game.Journal.Finished(_until[1]), "route" => Play.Routes.Now.ToString().Equals(_until[1], StringComparison.OrdinalIgnoreCase), _ => throw new FormatException(_until[0]),
    };

    // ---- hands that press at random

    sealed class Walked { public float Metres, Least = 9, Jump, Stuck, MostStuck, Deep; public Vector3 At, StuckAt; public bool Knows; public string What = ""; public readonly HashSet<(int, int)> Places = []; public int Paged; }
    Random? _dice; bool _wild; Walked _walked = new(); double _nextKeys; Vector3? _to; float _toFar; List<Vector2>? _path; Vector3 _toWas; readonly HashSet<SDL_Scancode> _taps = [];
    static readonly SDL_Scancode[] s_any = [.. "RETURN E SPACE 1 2 3 4 5 9 N G Z K L J T R TAB O Q F B C BACKSPACE DOWN UP LEFT RIGHT X V M F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 ESCAPE MINUS EQUALS PAGEUP PAGEDOWN PERIOD H".Split(' ').Select(k => Enum.Parse<SDL_Scancode>("SDL_SCANCODE_" + k))];
    void Random1(Window window)
    {
        SDL_Scancode K(string k) => Enum.Parse<SDL_Scancode>("SDL_SCANCODE_" + k); float R() => _dice!.NextSingle(); _taps.Clear(); if (_left <= Tick * 2) { _dice = null; _to = null; _held = []; window.Middle = false; return; }
        if (_to is { } to && !Begin.Open)
        {
            var at = new Vector2(Play.Riding.At.X, Play.Riding.At.Z); if (Vector2.Distance(at, new(to.X, to.Z)) <= _toFar) { _out.WriteLine($"  there: {Play.Offer}"); _left = Tick; _to = null; _dice = null; _held = []; return; }
            _path ??= Around1(at, new(to.X, to.Z)); if (_path.Count == 0) { _out.WriteLine("  NOT reachable on foot"); _left = Tick; _to = null; _dice = null; _held = []; return; }
            while (_path.Count > 1 && Vector2.Distance(_path[0], at) < 0.7f) _path.RemoveAt(0); var way = _path[0] - at; Play.EyeYaw = MathF.Atan2(way.X, way.Y); _held = [K("W")]; if (_time >= _nextKeys) { _nextKeys = _time + 3; if (Vector3.Distance(_toWas, Play.Riding.At) < 1) _path = null; _toWas = Play.Riding.At; } return;
        }
        if (_time < _nextKeys) return; _nextKeys = _time + 0.1 + R() * (R() < 0.2f ? 4 : 0.8f); var keys = new List<SDL_Scancode>(); window.Middle = R() < 0.05f;
        if (Begin.Open) { if (++_walked.Paged > 3) { _walked.Paged = 0; var open = _screen.Where(t => Clean(t.Text) is "Adventure" or "Just ride" or "Next" or "Ride" or "Done" or "Free-roam").ToArray(); if (open.Length > 0) { var o = open[_dice!.Next(open.Length)]; _at = new((o.X + 4.5f) / View.Screen.D.C.W, (o.Y + 7.5f) / View.Screen.D.C.H); _click = true; _held = []; return; } } }
        if (!_wild || R() < 0.55f) { string[] ways = ["W", "W", "W", "W+A", "W+D", "S", "A", "D", "S+A", "", "W+LSHIFT", "W+D+LSHIFT", "A+LSHIFT"]; string way = ways[_dice!.Next(ways.Length)]; if (way != "") keys.AddRange(way.Split('+').Select(K)); if (R() < 0.35f) keys.Add(K(R() < 0.5f ? "LEFT" : "RIGHT")); if (R() < 0.1f) keys.Add(K(R() < 0.5f ? "UP" : "DOWN")); }
        else if (R() < 0.6f) { var k = s_any[_dice!.Next(s_any.Length)]; if (!(Begin.Open && k == K("ESCAPE"))) { keys.Add(k); _taps.Add(k); Say("key " + k.ToString()[13..]); } _nextKeys = _time + 0.1 + R(); }
        else { _at = new(R(), R()); if (R() < 0.8f) _click = true; else if (R() < 0.6f) _rclick = true; else _wheel = R() * 6 - 3; _nextKeys = _time + 0.1 + R(); }
        _held = [.. keys]; _fresh = true;
    }
    /// <summary>The shortest walk over the map of free places, half a metre a step.</summary>
    List<Vector2> Around1(Vector2 from, Vector2 to)
    {
        var w = Play.Walks1!; Vector2 At((int X, int Z) c) => from + new Vector2(c.X, c.Z) * 0.5f; var came = new Dictionary<(int X, int Z), (int X, int Z)> { [(0, 0)] = (0, 0) }; var next = new Queue<(int X, int Z)>(); next.Enqueue((0, 0));
        while (next.TryDequeue(out var c))
        {
            if (Vector2.Distance(At(c), to) <= _toFar * 0.8f) { var path = new List<Vector2>(); for (; c != (0, 0); c = came[c]) path.Add(At(c)); path.Reverse(); if (path.Count == 0) path.Add(to); return path; }
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { var o = (c.X + dx, c.Z + dz); var p = At(o); var half = (p + At(c)) / 2; if (came.ContainsKey(o) || w.Room(p.X, p.Y) < 0.33f || !w.Free(half.X, half.Y)) continue; came[o] = c; next.Enqueue(o); }
        }
        return [];
    }
    /// <summary>What must hold wherever somebody walks: never in a wall, never a jump, and never stuck while a key is held.</summary>
    void Watch()
    {
        if (Begin.Open) { _walked.Knows = false; return; } var p = Play; var w = _walked; var at = p.Riding.At; if (!float.IsFinite(at.X + at.Y + at.Z + p.Speed)) throw new InvalidOperationException($"nowhere: {at}");
        if (!p.Rambles) { w.Knows = false; w.Stuck = 0; return; } float far = w.Knows ? Vector2.Distance(new(at.X, at.Z), new(w.At.X, w.At.Z)) : 0; w.Metres += far; if (far > w.Jump) { w.Jump = far; if (far > 0.5f) _out.WriteLine($"JUMP {far:0.0} m from {w.At.X:0.0},{w.At.Z:0.0} to {at.X:0.0},{at.Z:0.0} {p.Game.Doing}"); } w.Least = MathF.Min(w.Least, p.Walks1!.Room(at.X, at.Z)); w.Deep = MathF.Max(w.Deep, MathF.Abs(at.Y - p.Walks1.Height(at.X, at.Z)));
        (w.At, w.Knows) = (at, true); w.Places.Add(((int)MathF.Floor(at.X / 5), (int)MathF.Floor(at.Z / 5))); if (w.Stuck == 0 || Vector3.Distance(at, w.StuckAt) > 1) (w.StuckAt, w.Stuck) = (at, 0.001f); else if (_held.Length > 0) w.Stuck += Tick; if (w.Stuck > w.MostStuck) (w.MostStuck, w.What) = (w.Stuck, $"{p.Game.Doing} pane {View.Screen.Pane} sheet {p.Sheet} talk {p.Talks} at {at.X:0.0},{at.Z:0.0}");
    }
    void Told1() { var w = _walked; _out.WriteLine($"  walked {w.Metres:0} m in {w.Places.Count} places, room at least {w.Least:0.00} m, longest step {w.Jump * 100:0} cm, {w.Deep * 100:0} cm off the ground at most, one metre's stop at most {w.MostStuck:0} s ({w.What})"); }

    /// <summary>In place of the hand: puts the line's keys and clicks into the window.</summary>
    public void Hand(Window window)
    {
        window.Down.Clear(); window.Pressed.Clear(); (window.Fire, window.FirePressed, window.FireReleased, window.AimPressed, window.Typed, window.Back) = (false, _release = false, false, false, null, false);
        if (_released) { window.FireReleased = true; _released = false; }
        if (_until != null && Met()) { _until = null; _out.WriteLine("done " + _n); } else if (_until != null && _time > _most) { _until = null; _out.WriteLine("NOT IN TIME\ndone " + _n); }
        if (_left > 0 && (_left -= Tick) <= 0) { _held = []; _left = 0; _out.WriteLine("done " + _n); }
        if (_shoots && ++_drawn > 4) { if (_shot == "") Texts(); else Rides.Save(Path.Combine(_dir, _shot + ".png"), View.Picture()); _shoots = false; _out.WriteLine("done " + _n); }
        Next(); if (_dice != null) Random1(window); if (_dice != null && Play != null!) Watch(); window.Point = _at;
        foreach (var key in _held) { window.Down.Add(key); if (_fresh) window.Pressed.Add(key); } _fresh = false;
        if (_byKeys && _robot != null && !Begin.Open)
        {
            if (Play.Game.Doing == Doing.Riding) { window.Down.Add(SDL_Scancode.SDL_SCANCODE_W); if (_sprints) window.Down.Add(SDL_Scancode.SDL_SCANCODE_LSHIFT); }
            else if (Play.Asked(0.8f) is { Must: true, Blow: true }) { float off = _wish.Effort - Play.Now.Effort; if (MathF.Abs(off) > 0.06f) window.Down.Add(off > 0 ? SDL_Scancode.SDL_SCANCODE_W : SDL_Scancode.SDL_SCANCODE_S); }
            if (_robot.Steer != 0) window.Down.Add(_robot.Steer < 0 ? SDL_Scancode.SDL_SCANCODE_A : SDL_Scancode.SDL_SCANCODE_D);
        }
        if (_click) { window.Fire = window.FirePressed = true; _click = false; _released = true; } if (_rclick) { window.AimPressed = true; _rclick = false; }
        window.Wheel = _wheel; _wheel = 0; window.Typed = _typed; _typed = null; if (_shoots) Thread.Sleep(15); Draws = Begin.Open && (!Begin.Ready || ++_frame % 8 == 0) || _shoots || window.FirePressed || window.FireReleased || window.AimPressed;
    }
    bool _release, _released; int _frame;

    /// <summary>The body and the trainer of whoever is made up, for the time of one picture. True while the ride waits for the next line.</summary>
    public void Body()
    {
        _time += Tick; if (_robot != null || Play.Bike.Settings.Checked && Play.Check == null) _trainer.Rolls = 0; /* the check wants to feel hills; afterwards the legs do what they are told */ _radio.Step(_time); Play.Bike.Pump(_time); if (_afoot && Foot.Busy && Foot.Now != OnFoot.Page.Ask) Foot.Jogger.Pretend(_body.Step(_time, Tick), 640, 480);
        if (_robot != null && !Begin.Open) { _robot.Step(); if (_afoot) (_body.Rate, _body.Aside) = (_legs.Effort <= 0 ? 0 : Math.Clamp(_body.Rate + Math.Clamp(_legs.Effort - Play.Now.Effort, -0.4f, 0.4f) * 2.5f, 90, 230), _robot.Steer * 0.5f); }
    }
    public bool Waits => _left <= 0 && _until == null && !_shoots;

    /// <summary>The interface alone, without the world behind it.</summary>
    public void Unseen() { View.Screen.Frame(default, Tick, View.Hand); View.Hand = new() { At = View.Hand.At, Down = View.Hand.Down }; }
    /// <summary>After each picture: what is new since the last.</summary>
    public void Look()
    {
        if (_texts.Count > 0) { _screen = [.. _texts]; _texts.Clear(); }
        void New(string kind, string now) { if (_was.GetValueOrDefault(kind) == now) return; _was[kind] = now; if (now != "") Say($"{kind}: {now}"); }
        if (Begin.Open) { New("page", Begin.Page.ToString()); return; } _was["page"] = "";
        var p = Play; New("goal", p.GoalName + " | " + System.Text.RegularExpressions.Regex.Replace(p.GoalText, @"[\d.,]+", "#")); New("says", p.Said is { } l ? $"{l.Who}: {l.Says}" : ""); New("choices", string.Join(" / ", p.Choices.Select(c => c.Says))); New("offer", p.Offer ?? ""); New("big", p.Time < p.BigUntil ? p.Big : ""); New("call", p.Need.Must ? p.Need.Call : ""); New("doing", p.Game.Doing.ToString()); New("route", p.Routes.Now.ToString()); New("pane", View.Screen.Pane.ToString()); New("advice", Foot.Advice);
        for (int i = Math.Min(p.Lines - _chat, p.Chat.Count); i > 0; i--) { var c = p.Chat[^i]; Say($"chat: {c.Who} {c.Text}"); } _chat = p.Lines;
    }
}
