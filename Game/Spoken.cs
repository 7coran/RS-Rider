using Rider.Bike;
using Rider.Rules;
using Rider.Voice;

namespace Rider.Game;

/// <summary>
/// Commands by voice, for somebody whose hands are on the bars. The microphone never opens by itself: the player says yes once, turns it on for each ride (or has said that it may turn on with it),
/// and it closes when the ride goes back to the first page. What was understood ends in <see cref="Do"/>, and nowhere else.
/// A command that wasn't meant is worse than one that wasn't heard. So whatever does no harm is done at once and can be taken back for ten seconds,
/// and whatever drops what the rider is doing is said first and done three seconds later, unless they say no.
/// </summary>
public sealed partial class Spoken : IDisposable
{
    /// <summary>One command: what the help window shows, what it does, and all the ways to say it.</summary>
    public sealed record Command(string Id, string Does, params string[] Says) { public readonly Phrase Phrase = new(Id, Says); public readonly string Shown = char.ToUpperInvariant(Says[0][0]) + Written(Says[0])[1..]; }
    /// <summary>As it is written, not as it is heard.</summary>
    static string Written(string says) => ChessWords.Written(says.Replace(" i ", " I "));
    public static readonly Command[] All =
    [
        new("left", "the road to the left", "left", "turn left", "go left"), new("right", "the road to the right", "right", "turn right", "go right"), new("straight", "no turn at a fork", "straight on", "straight ahead", "keep straight"), new("round", "the other way", "turn round", "turn around"),
        new("stop", "everything waits", "stop", "pause", "take a break"), new("on", "on with ride or trip", "go on", "carry on", "resume", "keep going"), new("next", "good things to do", "what next", "next task", "what now"), new("bank", "to the nearest bank", "bank", "go to the bank", "ride to the bank"),
        new("map", "the map of the world", "map", "open the map", "show the map"), new("statistics", "your numbers", "statistics", "show my statistics"), new("routes", "all routes and races", "routes", "show the routes"), new("away", "end work or a route", "leave this", "enough of this"),
        new("ride", "without any quests", "just ride", "only ride"), new("adventure", "with quests again", "adventure", "back to the adventure"), new("louder", "a little more", "music louder", "louder"), new("quieter", "a little less", "music quieter", "quieter"),
        new("eat", "a bite in a fight", "eat", "eat something"), new("special", "when the orb is full", "special attack", "special"), new("yes", "what the sign offers", "yes", "okay", "do it"), new("no", "not that", "no", "no thanks", "cancel"),
        new("close", "shuts a window", "close", "close it", "go back"), new("undo", "the last one back", "undo", "take that back"), new("say", "this list", "what can i say", "voice help"), new("finish", "to the first page", "finish the ride", "end the ride"), new("chess", "calls for the board", "play chess", "show the board"), .. Jumps,
    ];
    static readonly Dictionary<string, Command> s_by = All.ToDictionary(c => c.Id);
    static readonly Phrase[] s_numbers = [new("1", "one", "number one", "the first"), new("2", "two", "number two", "the second"), new("3", "three", "number three", "the third"), new("4", "four", "number four"), new("5", "five", "number five"), new("6", "six", "number six")];

    readonly Play _play; readonly Old.Wants _wants; readonly Action<Ears> _open; double _clock; bool _opened, _rode, _attended;
    public readonly Ears Ears = new(Path.Combine(Report.Home, "Voice"));
    readonly Fetched? _files;
    /// <param name="open">Opens the microphone; tests only pretend.</param>
    /// <param name="files">What the ears need, fetched when somebody says yes; null for tests.</param>
    public Spoken(Play play, Old.Wants wants, Action<Ears> open, Fetched? files = null) { _files = files; (_play, _wants, _open) = (play, wants, open); play.First = First; (Others, OthersDo) = (ChessCalls, ChessDoes); }

    // ---- what it needs of the screen
    /// <summary>The window that is open: "" for none, "next", "summary", "ask", "say", or any other name.</summary>
    public Func<string> Window = () => ""; /// <summary>Opens "map", "next", "statistics", "say" or "ask".</summary>
    public Action<string> Open = _ => { }; /// <summary>Shuts whatever lies over the ride. False when there was nothing.</summary>
    public Func<bool> Shut = () => false;
    /// <summary>How many things "What next?" offers, and one of them begun.</summary>
    public Func<int> Offers = () => 0; public Action<int> Take = _ => { };
    /// <summary>The end of the ride, with its summary; something was set that has to be kept and heard; a tone: "listens", "heard" or "missed".</summary>
    public Action Leaves = () => { }; public Action Changed = () => { }; public Action<string> Tone = _ => { };
    /// <summary>For another way to play, a game of chess say: while it gives phrases they take the place of the steering words, and what it knows is for <see cref="OthersDo"/> first. It is asked four times a second, and does well to give the same list while nothing changes.</summary>
    public Func<IEnumerable<Phrase>?>? Others; public Func<string, bool, bool>? OthersDo;

    // ---- on and off
    /// <summary>Switched on for this ride. The microphone itself is open only while somebody rides.</summary>
    public bool On { get; private set; }
    /// <summary>The switch in the options. The first time it asks.</summary>
    public void Toggle() { if (On) { _files?.Stop(); Off(); return; } if (_wants.VoiceYes) Turn1(); else Open("ask"); }
    /// <summary>Yes on the asking page.</summary>
    public void Yes() { _wants.VoiceYes = true; Turn1(); Changed(); }
    void Turn1() { On = true; if (_files is { Ready: false }) _files.Get(); }
    /// <summary>What is wrong, in words for the player, or null.</summary>
    public string? Trouble => Ears.Trouble ?? _files?.Trouble;
    /// <summary>How much of the speech recognition is here while it is fetched, 0 to 1, else null.</summary>
    public float? Comes => On && _files is { Comes: true } f ? f.Got : null;
    /// <summary>The speech recognition has to be fetched first.</summary>
    public bool Fetches => _files is { Ready: false };
    public void Off() { On = _opened = false; Ears.Stop(); Ears.Phrases = []; (_now, _others, _coming, _back) = (default, null, null, null); Said = ""; }
    /// <summary>Back to the first page: the microphone closes, and nobody stays standing with their pedals let go.</summary>
    public void Leave() { Off(); _play.Continue(); _rode = false; }
    /// <summary>The button or the key: for five seconds a command counts without the name.</summary>
    public void Button() { if (!Ears.Listening) { Says(Comes != null ? "Still fetching the speech recognition" : "Voice is off: Options, Game, Voice", true); return; } Ears.Attend(5); Said = ""; }

    // ---- what the sign shows
    /// <summary>What was understood a moment ago, in words, or "".</summary>
    public string Said { get => _clock < _saidUntil ? _said : ""; private set => _said = value; } string _said = ""; double _saidUntil;
    /// <summary>It is bad news: not caught, or not possible now.</summary>
    public bool Wrong { get; private set; }
    void Says(string text, bool wrong = false, float seconds = 3) => (_said, Wrong, _saidUntil) = (text, wrong, _clock + seconds);
    /// <summary>What happens in a moment unless somebody says no, and how much of that moment is left.</summary>
    public string Coming => _coming?.Text ?? ""; /// <summary>It waits for a yes, and silence is a no.</summary>
    public bool Asks => _coming is { Asks: true }; public float Left => _coming is { } c ? Math.Clamp(c.Left / c.Of, 0, 1) : 0;
    /// <summary>Two or three things that can be said now, for the sign.</summary>
    public string[] Hints { get; private set; } = [];
    public bool May(string id) { foreach (var p in Ears.Phrases) if (p.Id == id) return true; return false; }

    sealed class Wait { public required string Text; public required Action Then; public float Left, Of; public bool Asks; /// <summary>Whether it still makes sense; what to clear away when it doesn't come to it; and what each number does when there is a choice.</summary>
        public Func<bool>? Still; public Action? Not; public Action[] Picks = []; }
    Wait? _coming; Action? _back; double _backUntil;
    /// <summary>Says what is about to happen and gives a moment to say no. With <paramref name="asks"/> silence is a no.</summary>
    void Soon(string text, Action then, bool asks = false, Func<bool>? still = null, Action? not = null) { Drop(); float s = asks ? 8 : 3; _coming = new() { Text = text, Then = then, Left = s, Of = s, Asks = asks, Still = still, Not = not }; Said = ""; Ears.Attend(s); }
    void Undoes(Action back) => (_back, _backUntil) = (back, _clock + 10);
    /// <summary>No to what was about to happen. False when nothing was.</summary>
    public bool Cancel() { if (_coming == null) return false; Drop(); Says("Never mind"); return true; }
    void Drop() { var was = _coming; _coming = null; was?.Not?.Invoke(); }
    /// <summary>A number has to be said, a yes is not enough.</summary>
    public bool Chooses => _coming is { Picks.Length: > 0 };
    void Now1() { var then = _coming!.Then; _coming = null; then(); }

    /// <summary>The buttons of the bike answer too: Back is no, OK is yes, and OK goes on after a stop.</summary>
    bool First(Press press)
    {
        if (_coming != null && press is Press.Back or Press.Ok) { if (press == Press.Back) Cancel(); else if (Chooses) return false; else Now1(); return true; }
        if (_play.Paused && press == Press.Ok && !Busy && _play.Choices.Length == 0 && _play.Said == null) { _play.Continue(); return true; }
        return false;
    }

    /// <summary>Once a frame.</summary>
    /// <param name="rides">False on the first page, where nobody listens.</param>
    public void Step(float dt, bool rides)
    {
        _clock += dt; if (rides && !_rode && _wants is { VoiceAlone: true, VoiceYes: true }) On = true; if (!rides && _rode) Leave(); _rode = rides;
        if (!rides || !On) { if (Ears.Listening) Ears.Stop(); _opened = false; while (Ears.TryHear(out _)) { } Drop(); return; }
        if (!_opened) { if (_files is { Ready: false }) { if (_files.Trouble == null) _files.Get(); return; } _opened = true; _open(Ears); }
        Ears.OnlyAsked = _wants.VoiceByButton; if (_back != null && _clock > _backUntil) _back = null;
        ChessHushes(); bool attends = Ears.Attends; if (attends && !_attended) Tone("listens"); _attended = attends;
        if (_coming is { Still: { } still } && !still()) Drop();
        if (_coming is { } c && !Ears.Deaf && (c.Left -= dt) <= 0) { if (c.Asks) Cancel(); else Now1(); }
        while (Ears.TryHear(out var heard))
        {
            if (heard.Id == "") { Says("Didn't catch that", true); Tone("missed"); continue; }
            Said = ""; if (Do(heard.Id, heard.Sure >= Ears.Clear)) Tone("heard"); else { if (Said == "") Says("Not just now", true); Tone("missed"); }
        }
        Phrases();
    }

    // ---- what can be said at this moment

    /// <summary>All that decides which commands make sense. Only when it changes is the list made anew.</summary>
    readonly record struct Moment(Doing Doing, string Window, bool Paused, int Coming, bool Undo, bool Rides, int Choices, int Offers, bool Walks, bool Held, bool Route, bool Offer, bool Special, bool Food, bool Talks, bool Forks, int Picks, bool Board, bool Jumps, bool Returns, bool Automatic);
    Moment _now; IEnumerable<Phrase>? _others; double _askOthers;
    /// <summary>A window or a list has the bars: left and right go through it.</summary>
    bool Busy => _play.Menu.Shown || _play.Reading || _play.Sheet;
    void Phrases()
    {
        var p = _play; var f = p.Game.Fight; var others = _others; if (_clock >= _askOthers) { others = Others?.Invoke(); _askOthers = _clock + 0.25; }
        var now = new Moment(p.Game.Doing, Window(), p.Paused, _coming == null ? 0 : _coming.Asks ? 2 : 1, _back != null, p.JustRiding, p.Choices.Length, Window() == "next" ? Offers() : 0, Busy && Window() != "say", p.Tour.Held, p.Routes.Now != RouteRide.Stage.None, p.Offer != null, f is { Spirit: >= 1 }, f is { Food: > 0 }, p.Said != null || p.Grown != null, p.Riding.Forks, _coming?.Picks.Length ?? 0, _play.Chess.Open, p.Jump.Shown, p.Jump.Returns, p.Jump.Automatic);
        if (now == _now && ReferenceEquals(others, _others) && Ears.Phrases.Count > 0) return; (_now, _others) = (now, others);

        List<Phrase> all = []; void Can(params string[] ids) { foreach (string id in ids) all.Add(s_by[id].Phrase); } void Numbers(int n) => all.AddRange(s_numbers.Take(n));
        bool riding = now.Doing == Doing.Riding, window = now.Window != "" || now.Walks;
        if (now.Coming != 0) { if (now.Picks > 0) { Numbers(now.Picks); Can("no"); } else Can("yes", "no"); if (now.Board && others != null) all.AddRange(others.Select(q => q with { Guess = false })); }
        else if (now.Window == "ask") Can("close");
        else if (now.Window == "summary") Can("yes", "close", "finish");
        else
        {
            if (others != null) all.AddRange(others); else if (now.Choices > 0) { Numbers(now.Choices); Can("left", "right"); } else if (now.Walks || riding && !now.Paused || now.Doing is Doing.Fighting or Doing.Hunted) Can("left", "right");
            if (now.Offers > 0) Numbers(now.Offers); if (window) Can("close");
            if (others == null && riding && !now.Walks && !now.Paused && now.Choices == 0) Can("straight", "round");
            if (others == null && now.Choices == 0 && (now.Walks || now.Talks || now.Offer) && now.Doing != Doing.Fighting) Can("yes");
            if (now.Undo) Can("undo"); Can(now.Paused ? "on" : "stop"); if (!now.Paused && (now.Held && riding && !now.Route || now.Talks)) Can("on");
            if (now.Special) Can("special"); if (now.Food) Can("eat");
            if (others == null) all.AddRange(JumpsNow());
            if (others != null) Can("louder", "quieter", "say", "finish"); else if (now.Doing is Doing.Riding or Doing.Working or Doing.Hunting) { Can("map", "statistics", "louder", "quieter", "say", "finish", "chess"); all.Add(s_roadPuzzles); if (now.Doing != Doing.Hunting) Can("next"); if (!now.Rides) Can("bank", "ride"); else Can("adventure"); if (riding) Can("routes"); if (now.Doing != Doing.Riding || now.Route) Can("away"); }
        }
        // no two commands share a word: whoever comes first has it, and that is the other way to play
        if (others != null) { HashSet<string> had = []; all.RemoveAll(q => { if (q.Says.Any(had.Contains)) return true; had.UnionWith(q.Says); return false; }); }
        Ears.Phrases = all;
        string[] best = now.Picks > 0 ? ["1", "2", "no"] : now.Coming != 0 ? ["yes", "no"] : others != null ? [.. others.Take(3).Select(o => o.Id)] : now.Paused ? ["on", "finish", "say"] : now.Choices > 0 || now.Offers > 0 ? ["1", "2", now.Choices == 2 ? "left" : "3"] : window && now.Window != "say" ? ["yes", "left", "right", "close"] : now.Doing switch
        {
            Doing.Fighting => ["special", "eat", "left", "right"], Doing.Hunted => ["left", "right", "stop"], Doing.Working or Doing.Hunting => ["stop", "away", "say"], _ => [now.Undo ? "undo" : now.Held ? "on" : now.Forks ? "left" : "round", now.Rides ? "stop" : "next", "say"],
        };
        Hints = [.. best.Select(b => all.Find(q => q.Id == b)).OfType<Phrase>().Take(3).Select(q => Written(q.Says[0]))];
    }

    // ---- and what it does

    /// <summary>Shuts all there is, one behind the other.</summary>
    void Clear() { for (int i = 0; i < 4 && Shut(); i++) { } }
    /// <summary>Does what was said. False when that can't be done now.</summary>
    /// <param name="sure">False when it was guessed at (<see cref="Phrase.Guess"/>), and has to be shown and asked about first.</param>
    public bool Do(string id, bool sure = true)
    {
        var p = _play; var g = p.Game;
        if (_coming != null) { if (id == "yes" && !Chooses) { Now1(); return true; } if (id is "no" or "close" or "stop" or "undo") return Cancel(); var picks = _coming.Picks; Drop(); if (int.TryParse(id, out int pick) && pick <= picks.Length) { picks[pick - 1](); return true; } }
        if (_others != null && OthersDo?.Invoke(id, sure) == true) return true;
        if (int.TryParse(id, out int n))
        {
            if (p.Choices.Length > 0) { if (n > p.Choices.Length) return false; Says(p.Choices[n - 1].Says); p.Choose(n - 1); return true; }
            if (p.Jump.Shown) return Jumped(id); if (Window() != "next" || n > Offers()) return false; Says($"Number {n}"); Take(n - 1); return true;
        }
        // whoever reads the list and says something from it means the ride
        if (Window() == "say" && id is not ("close" or "no" or "undo" or "say")) Clear();
        string window = Window(); bool riding = g.Doing == Doing.Riding, route = p.Routes.Now != RouteRide.Stage.None;
        switch (id)
        {
            case "left": return Side(-1); case "right": return Side(1);
            case "straight": if (!riding || p.Paused || p.Routes.Now == RouteRide.Stage.On) return false; Says("Straight on"); p.Riding.Call(0); Undoes(p.Riding.Uncall); return true;
            case "round":
                if (!riding || p.Paused) return false; void Turn() { bool went = p.Tour.Goes; Says("Turn round"); p.Round(); bool held = went && p.Tour.Held; Undoes(() => { p.Round(); if (held && p.Tour.Held) p.Tour.GoOn(); }); }
                if (p.Routes.Now == RouteRide.Stage.On) Soon("Turning round, off the route", Turn); else Turn(); return true;
            case "stop": if (p.Paused) return true; Says("Stop"); p.Pause(); Undoes(p.Continue); return true;
            case "on":
                if (p.Paused) { Says("On we go"); p.Continue(); return true; }
                if (window == "summary") { Shut(); return true; } if (p.Said != null || p.Grown != null) { Says("Go on"); p.Next(); return true; }
                if (!p.Tour.Held || !riding || route) return false; Says("On with your trip"); p.Tour.GoOn(); Undoes(() => p.Tour.Hold()); return true;
            case "map" or "statistics" or "say": if (window == id) return true; Says(s_by[id].Shown); Open(id); Undoes(() => Shut()); return true;
            case "routes": if (!riding) return false; Says("Routes"); Clear(); p.Menu.Open(); Undoes(p.Menu.Close); return true;
            // the list, and not at once the first thing on it: one more word starts it, that word needs no name, and nobody finds themselves in a fight they never saw coming
            case "next":
                if (g.Doing is not (Doing.Riding or Doing.Working)) return false; if (window == "next") return true;
                void List() { Says("What next? Say a number", false, 4); Clear(); Open("next"); Ears.Attend(8); Undoes(() => Shut()); } if (p.JustRiding) Soon("Back to the adventure", List); else List(); return true;
            case "eat": if (g.Fight is not { Food: > 0 }) return false; Says("Eat"); p.Bike.Press(Press.Action2); return true;
            case "special": if (g.Fight is not { Spirit: >= 1 }) return false; Says("Special attack"); p.Special(); return true;
            case "bank":
                if (p.JustRiding || p.Bank is not { } bank || g.Doing is not (Doing.Riding or Doing.Working or Doing.Hunting)) return false;
                void Go() { var was = p.Wish; bool went = p.Tour.Goes; Says("To the bank"); Clear(); if (route) p.Routes.Leave(); p.Do(bank); Undoes(() => { if (went && p.Tour.Held) p.Tour.GoOn(); else p.Lead(was); }); }
                if (!riding || route || p.Tour.Goes) Soon("Riding to the bank", Go); else Go(); return true;
            case "ride": if (p.JustRiding) return true; if (g.Fight != null) return false; Soon("Only riding from now on", () => { Says("Just ride"); Clear(); p.JustRide(); Undoes(p.Adventure); }); return true;
            case "chess": if (p.Game.Fight != null) return false; Says("Chess"); Clear(); p.Chess.Show(); Undoes(p.Chess.Shut); return true;
            case "puzzles": if (p.Game.Fight != null) return false; Says("Puzzles"); Clear(); p.Chess.StartPuzzles(); Undoes(p.Chess.Shut); return true;
            case "adventure": if (!p.JustRiding) return true; Soon("Back to the adventure", () => { Says("Adventure"); Clear(); p.Adventure(); Undoes(p.JustRide); }); return true;
            case "away": if (riding && !route || g.Doing is not (Doing.Riding or Doing.Working or Doing.Hunting)) return false; Soon(riding ? $"Leaving {p.Routes.Track!.Route.Name}" : "Leaving this", () => { Says(riding ? "The route is left" : "Left"); p.Away(); }); return true;
            case "louder" or "quieter": float had = _wants.MusicLoud; Loud(MathF.Round(Math.Clamp(had + (id == "louder" ? 0.2f : -0.2f), 0, 1) * 10) / 10); Undoes(() => Loud(had)); return true;
            case "close": if (!Shut()) return false; Says("Close"); return true;
            case "undo": if (_back is not { } back) return false; _back = null; back(); Says("Taken back"); return true;
            case "yes": if (p.Choices.Length > 0 || !(Busy || p.Said != null || p.Grown != null || p.Offer != null)) return false; Says(Busy || p.Said != null || p.Offer == null ? "Yes" : p.Offer); p.Bike.Press(Press.Ok); return true;
            case "no": return Shut();
            case "finish": if (g.Doing is Doing.Fighting or Doing.Hunted) return false; if (window == "summary") { p.Bike.Press(Press.Ok); return true; } Soon("Finish the ride?", () => { Clear(); Leaves(); }, true); return true;
            default: return Jumped(id);
        }
        void Loud(float to) { _wants.MusicLoud = to; Says(to <= 0 ? "Music off" : $"Music {to * 100:0}%"); Changed(); }
    }

    /// <summary>Left and right mean what a hand would mean: a window, an answer, a blow to get away from, something beside a route, and else the next road on that side, however far it is.</summary>
    bool Side(int side)
    {
        var p = _play; string name = side < 0 ? "Left" : "Right"; if (p.Choices.Length > 0 || Busy) { Says(name); p.Bike.Press(side < 0 ? Press.Left : Press.Right); return true; }
        if (p.Paused) return false; if (p.Game.Fight != null || p.Game.Doing == Doing.Riding && p.Routes.Now == RouteRide.Stage.On) { Says(name); p.Swerve(side); return true; }
        if (p.Game.Doing is not (Doing.Riding or Doing.Hunted)) return false;
        Says(p.Riding.Call(side) is { } to ? $"{name}: {p.Riding.Sign(to)}" : $"{name} at the next chance"); Undoes(p.Riding.Uncall); return true;
    }
    public void Dispose() { _files?.Stop(); Ears.Dispose(); }
}
