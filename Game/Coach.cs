using Rider.Bike;
using Rider.Rules;
using Legs = Rider.Rules.Legs;

namespace Rider.Game;

/// <summary>How much the coach says: nothing, what matters, or also watts, places and praise.</summary>
public enum Talks : byte { Off, Key, All }

/// <summary>
/// Somebody who tells the legs what to do, for whoever works too hard to read. It looks at the same <see cref="Need"/> as the push bar, once a frame, and says one short
/// line at a time: a blow before anything else, then the body's own warnings, a new stretch, what is wrong, the time left, praise. What can't be said soon is not said at all.
/// The lines are Content/lines/coach.txt; what plays them is <see cref="Say"/>.
/// </summary>
public sealed class Coach
{
    /// <summary>The lines, named as their files are without "Coach" in front.</summary>
    public enum Word : byte
    {
        Hard, Steady, Easy, Sprint, Grind, Spin, Knees, Feet, Free, Same, MuchMore, More, MuchLess, Less, LetGo, Faster, Slower, EasierGear, HarderGear, KneesHigher, FeetQuicker, Right,
        Halfway, Thirty, Ten, Nearly, Three, Waits, Done, DoneFoot, ReadyStop, ReadyStand, Stop, Stand, SwerveLeft, SwerveRight, StepLeft, StepRight, Break, BreakFoot, Brace, BlowGrind, BlowKnees, BlowSpin, BlowFeet, Gust, Dodged, Struck,
        FightHard, FightSpin, FightSteady, FightKnees, FightFeet, Finish, FinishFoot, Hurt, Won, Lost, Hunted, Escaped, Caught, CloseIn, StayBehind, DontLose, NotSoClose, Line, LineFoot,
        PlaceFirst, PlaceSecond, PlaceThird, PlaceFourth, PlaceFifth, PlaceSixth, PlaceSeventh, PlaceEighth, PlaceNinth, PlaceTenth, PlaceEleventh, PlaceTwelfth, Pulse, LetsGo, Lighter, Gone, Back, Hello, SprintWalk, FinishWalk, LineWalk, DoneWalk,
    }
    /// <summary>What matters more, from the least on.</summary>
    enum Rank : byte { Praise, Time, Fix, Stretch, Body, Blow }
    sealed class Clip
    {
        public string Name = ""; public readonly List<(string File, string Says, float Long)> Takes = []; public double Last = -100; int _take = -1;
        /// <summary>Another take than the last time.</summary>
        public (string File, string Says, float Long) Next() => Takes[_take = Takes.Count < 2 ? 0 : _take < 0 ? Random.Shared.Next(Takes.Count) : (_take + 1 + Random.Shared.Next(Takes.Count - 1)) % Takes.Count];
    }
    /// <summary>One piece of what is asked: it changes when the rider has to do something else.</summary>
    readonly record struct Piece(byte Of, int Which, float Low = 0, int From = 0);

    readonly Dictionary<string, Clip> _all = []; readonly Dictionary<string, (string File, string Says, float Long)> _files = []; readonly Clip?[] _words, _watts = new Clip?[61];
    /// <summary>Lines the game may say that the list lacks, and lines of the list that nobody says.</summary>
    public readonly List<string> Missing = [], Unused;

    Talks _how; bool _hello;
    /// <summary>How much it says. Whoever turns it on in the middle of a ride is greeted, so they hear what it sounds like.</summary>
    public Talks How { get => _how; set { _hello = _how == Talks.Off && value != Talks.Off && _t > 1; if (value == Talks.Off) (_later, _follow, _says) = (null, null, ""); _how = value; } }
    /// <summary>Plays a line: the name of its file, and whether it may cut off whatever is being said.</summary>
    public Action<string, bool>? Say; /// <summary>Whether a quest is being told aloud: then only blows are called.</summary>
    public Func<bool>? Quest; /// <summary>Whether the coach can still be heard. Without it a line takes as long as its words suggest.</summary>
    public Func<bool>? Busy;

    double _t, _until, _laterTill, _since = -100, _fixed = -100, _right, _hurtAt = -100, _easedAt = -100, _goneFor, _placeAt, _well; float _dt, _effort, _turn, _wrong, _part, _eases; Rank _laterRank; Clip? _later, _follow;
    Piece _piece; Word _kind = Word.Easy; bool _asked, _due, _owes, _long, _readied, _gone, _waited; int _wrongWay, _tries, _place, _ahead, _told; Doing _doing; Fight? _fight; Blow? _blow; double _hitAt = -10, _struckAt = -10; Bike.Training.WorkoutRun? _run;

    public Coach(string content)
    {
        foreach (string line in File.ReadLines(Path.Combine(content, "lines", "coach.txt")))
        {
            string[] p = line.Split('\t'); if (line.StartsWith('#') || p.Length < 3) continue; string name = p[0].TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'); if (!_all.TryGetValue(name, out var c)) _all[name] = c = new() { Name = name };
            var take = (p[0], p[2], 0.3f + 0.35f * p[2].Split(' ').Length); c.Takes.Add(take); _files[p[0]] = take;
        }
        var used = new HashSet<string>(); Clip? Of(string name) { used.Add(name); if (_all.TryGetValue(name, out var c)) return c; Missing.Add(name); return null; }
        _words = [.. Enum.GetNames<Word>().Select(n => Of("Coach" + n))]; for (int i = 4; i <= 60; i++) _watts[i] = Of($"Coach{i * 10}W"); Unused = [.. _all.Keys.Where(k => !used.Contains(k))];
    }
    /// <summary>The words of a file and about how many seconds they take.</summary>
    public (string Says, float Long) Told(string file) => _files.TryGetValue(file, out var t) ? (t.Says, t.Long) : ("", 0);
    /// <summary>What is being said, for a second longer than it is heard, and whether it cannot wait. Nothing otherwise.</summary>
    /// <summary>Nobody has recorded the lines: then they are written, whatever the rider set.</summary>
    public bool Voiceless { get; } = Directory.GetFiles(Path.Combine(Start.Content, "sound"), "CoachHard1.*", SearchOption.AllDirectories).Length == 0;
    public (string Says, bool Urgent)? Shown => _how != Talks.Off && _t < _until + 0.7 && _says != "" ? (_says, _urgent) : null;
    string _says = ""; bool _urgent;

    // ---- one mouth

    /// <summary>Nobody who walks is told to run.</summary>
    Word Fits(Word w) => !_walks ? w : w switch { Word.Sprint => Word.SprintWalk, Word.FinishFoot => Word.FinishWalk, Word.LineFoot => Word.LineWalk, Word.DoneFoot => Word.DoneWalk, Word.BreakFoot => Word.Break, _ => w }; bool _walks;
    void Tell(Word w, Rank rank, float fresh = 1.5f) => Tell(_words[(int)Fits(w)], rank, fresh);
    void Tell(Clip? c, Rank rank, float fresh)
    {
        if (c == null) return;
        if (rank == Rank.Blow) { (_later, _follow) = (null, null); Speak(c, rank); return; }
        if (_blow != null || _t - c.Last < 6.5) return;
        if (_t >= _until && _later == null) { Speak(c, rank); return; }
        // one line waits, the one that matters most, and not for long
        if (_later == null || rank >= _laterRank) (_later, _laterRank, _laterTill) = (c, rank, _t + fresh);
    }
    void Speak(Clip c, Rank rank)
    {
        // a quest speaks for itself; only what is about to hit cannot wait
        if (rank != Rank.Blow && _quest) return;
        var take = c.Next(); (c.Last, _until, _says, _urgent, _begun) = (_t, _t + take.Long + 0.35f, take.Says, rank == Rank.Blow, _t); if (rank == Rank.Fix) _fixed = _t; Say?.Invoke(take.File, _urgent);
    }
    bool _quest; double _begun; double Rest => _how == Talks.All ? 8 : 15;

    /// <summary>Once a frame, after the game itself.</summary>
    public void Step(Play p, float dt)
    {
        _t += _dt = dt; if (_how == Talks.Off) return; _quest = Quest?.Invoke() ?? p.Said != null; if (_hello) { _hello = false; Tell(Word.Hello, Rank.Body, 4); }
        if (_t < _begun + 8 && Busy?.Invoke() == true) _until = Math.Max(_until, _t + 0.3);        // the recording takes longer than its words
        var n = p.Need; var now = p.Now; var g = p.Game; _walks = now.OnFoot && now.Walks; bool all = _how == Talks.All, foot = now.OnFoot; float quick = MathF.Min(1, dt / 0.8f); _effort += (now.Effort - _effort) * quick; _turn += (now.Cadence - _turn) * quick;
        Blows(p, n, foot, all); if (_blow != null) { _wrong = 0; _since = Math.Max(_since, _t - 1); return; }
        News(p, g, foot, all); Body(now, n);
        _due = g.Fight is { } on && on.Until < Fight.Warned + 1.6f; var piece = Of(p, g, n); if (piece != _piece || n.Must != _asked) { bool began = piece.Of != _piece.Of || !_asked; (_piece, _asked) = (piece, n.Must); New(p, g, n, foot, all, began); }
        // a warm-up grows harder without a new stretch
        if (_piece.Of == 6) _kind = Kind(n, g.Grade.Asks, foot);
        if (n.Must) { Fix(n, now, foot); Clock(p, n, all); Places(p, all); }
        if (_t < _until) return;
        if (_later is { } c) { _later = null; if (_t <= _laterTill) Speak(c, _laterRank); } else if (_follow is { } f) { _follow = null; if (_t - _since < 5) Speak(f, Rank.Time); }
    }

    static Piece Of(Play p, Adventure g, in Need n) => !n.Must ? default : g.Doing == Doing.Down ? new(1, 0) : g.Work != null ? new(2, (int)n.Legs, n.Low, (int)(n.High * 1000)) : g.Hunt is { } h ? new(3, (int)h.Phase) : g.Fight is { } f ? new(4, f.CanFinish ? 9 : (int)f.Style)
        : g.Doing == Doing.Hunted ? new(5, 0) : p.Training.Run is { Done: false } r ? new(6, r.Index) : p.Routes.Asking >= 0 ? new(7, p.Routes.Asking) : new(8, n.High >= 9 ? 1 : 0);

    /// <summary>What a stretch is for the legs, whatever the game calls it. The grade is taken out, so easy riders hear the same as the strong.</summary>
    static Word Kind(in Need n, float asks, bool foot)
    {
        float mid = (n.High >= Need.Open ? n.Low * 1.07f : (n.Low + n.High) / 2) / asks;
        return n.High >= 9 && n.Low / asks >= 1 || mid >= 1.1f ? Word.Sprint : n.Legs == Legs.Heavy ? foot ? Word.Knees : Word.Grind : n.Legs == Legs.Quick || !foot && n.From >= 90 ? foot ? Word.Feet : Word.Spin : mid < 0.6f ? Word.Easy : mid < 0.86f ? Word.Steady : Word.Hard;
    }
    static bool Works(Word w) => w is Word.Hard or Word.Sprint or Word.Grind or Word.Spin or Word.Knees or Word.Feet;

    /// <summary>Something else is asked from now on.</summary>
    void New(Play p, Adventure g, in Need n, bool foot, bool all, bool began)
    {
        var was = _kind; float before = _part; (_since, _wrong, _owes, _follow) = (_t, 0, false, null); _part = n.Must ? n.Aim : 0; if (n.Must) _kind = Kind(n, g.Grade.Asks, foot);
        switch (_piece.Of)
        {
            case 0: if (Works(was) && g.Doing == Doing.Riding && _told is 7) Tell(Word.Easy, Rank.Stretch); _kind = Word.Easy; break;
            case 1: Tell(Word.Lost, Rank.Body, 4); break;
            case 3: var h = g.Hunt!; if (h.Phase == Stalk.Rest) Tell(Word.Easy, Rank.Stretch); else Tell(h.Phase switch { Stalk.Close => Word.CloseIn, Stalk.Shadow => Word.StayBehind, _ => Word.Sprint }, Rank.Stretch); Number(p, n, foot, all && h.Caught + h.Away == 0 && h.Phase != Stalk.Rest); break;
            case 4: if (_piece.Which == 9) Tell(foot ? Word.FinishFoot : Word.Finish, Rank.Stretch, 3); else if (began || g.Fight != _fight) { Tell(g.Fight!.Style switch { Style.Melee => foot ? Word.FightKnees : Word.FightHard, Style.Ranged => foot ? Word.FightFeet : Word.FightSpin, _ => Word.FightSteady }, Rank.Stretch, 3); _fight = g.Fight; } break;
            case 5: Tell(Word.Hunted, Rank.Stretch, 3); break;
            case 6 when p.Training.Run!.Block.Free: Tell(Word.Free, Rank.Stretch, 3); break;
            case 8 when _piece.Which == 1: Tell(foot ? Word.LineFoot : Word.Line, Rank.Stretch, 3); break;
            case 2:
                // a round of work comes again and again: soon they know it, and only the hard parts need a word
                double rounds = g.Work!.Time / g.Work.Way.Seconds; bool hard = Works(_kind), brief = n.Share > 0 && n.Left / n.Share < 15;
                if (!all && !began && (_kind == was || !hard && (rounds >= 3 || brief && rounds >= 1))) return; Begin(was, before, all && rounds < 3); Number(p, n, foot, all && rounds < 1); break;
            default: if (!all && !began && _kind == was && MathF.Abs(_part - before) < 0.12f) break; Begin(was, before, !began); Number(p, n, foot, all); break;
        }
        _told = _piece.Of;
    }
    /// <summary>The word for a new stretch, or how it differs when it is of the same kind.</summary>
    void Begin(Word was, float before, bool compare)
    {
        float more = _part - before; Tell(!compare || _kind != was ? _kind : MathF.Abs(more) < 0.04f ? Word.Same : more > 0 ? Word.More : Word.Less, Rank.Stretch, 2.5f);
    }
    void Number(Play p, in Need n, bool foot, bool may)
    {
        if (!may || foot || n.High <= 0.45f) return; int tens = (int)MathF.Round((n.High >= Need.Open ? n.Low : n.Aim) * p.Now.Ftp / 10); if (tens is >= 4 and <= 60) _follow = _watts[tens];
    }

    /// <summary>A big blow: called the moment it is on its way, and when the legs have to stop, once more at that very moment.</summary>
    void Blows(Play p, in Need n, bool foot, bool all)
    {
        if (!n.Blow || p.Game.Fight is not { } f)
        {
            if (_blow == null) return; _blow = null; _since = _t; if (!all) return;
            if (p.HitAt > _hitAt) Tell(Word.Dodged, Rank.Praise); else if (p.StruckAt > _struckAt) Tell(Word.Struck, Rank.Praise); return;
        }
        if (_blow == null)
        {
            (_blow, _readied, _hitAt, _struckAt) = (f.Next, f.Next == Blow.Ease && n.High > Ride.Eased, p.HitAt, p.StruckAt);
            Tell(f.Next switch
            {
                Blow.Ease => _readied ? foot ? Word.ReadyStand : Word.ReadyStop : foot ? Word.Stand : Word.Stop, Blow.SweepLeft => foot ? Word.StepRight : Word.SwerveRight, Blow.SweepRight => foot ? Word.StepLeft : Word.SwerveLeft, Blow.Break => foot ? Word.BreakFoot : Word.Break,
                Blow.Brace => Word.Brace, Blow.Grind => foot ? Word.BlowKnees : Word.BlowGrind, Blow.Spin => foot ? Word.BlowFeet : Word.BlowSpin, _ => Word.Gust,
            }, Rank.Blow);
        }
        else if (_readied && n.High <= Ride.Eased) { _readied = false; Tell(foot ? Word.Stand : Word.Stop, Rank.Blow); }
    }

    /// <summary>What has just ended, and what is happening to the rider.</summary>
    void News(Play p, Adventure g, bool foot, bool all)
    {
        if (g.Doing != _doing)
        {
            if (_doing == Doing.Fighting && g.Doing == Doing.Riding && _t - _since > -1 && p.Time - p.FellAt < 1) Tell(Word.Won, Rank.Stretch, 3);
            if (_doing == Doing.Hunted) Tell(g.Doing == Doing.Fighting ? Word.Caught : Word.Escaped, Rank.Stretch, 3); _doing = g.Doing; if (g.Fight == null) _fight = null;
        }
        if (g.Fight is { } f && f.Food > 0 && !g.EatsAlone && f.Health < f.MaxHealth * 0.4f && _t - _hurtAt > 20) { _hurtAt = _t; Tell(Word.Hurt, Rank.Body, 4); }
        var run = p.Training.Run; if (run != _run) { if (_run is { Done: true }) Tell(foot ? Word.DoneFoot : Word.Done, Rank.Body, 4); (_run, _waited) = (run, true); }
        if (run is { Done: false } && g.Doing == Doing.Riding) { if (run.Waiting && !_waited && p.Now.Connected) Tell(Word.Waits, Rank.Body, 4); _waited = run.Waiting; }
    }

    /// <summary>The heart, the legs that give in, and a trainer that has gone quiet: once each time.</summary>
    void Body(in BikeNow now, in Need n)
    {
        bool easing = now.Easing is Easing.HeartHigh or Easing.LegsEmpty or Easing.LegsBogged || now.Easing == Easing.RiderStopped && n.Must && !n.Blow && n.High > 0.5f;
        _eases = easing && now.Cadence > 10 ? _eases + _dt : 0; if (_eases > 0.8f && _t - _easedAt > 45) { _easedAt = _t; Tell(now.Easing switch { Easing.HeartHigh => Word.Pulse, Easing.RiderStopped => Word.LetsGo, _ => Word.Lighter }, Rank.Body, 4); }
        if (now.Connected) { _goneFor = 0; _long = !now.OnFoot; if (_gone) { _gone = false; Tell(Word.Back, Rank.Body, 4); } }
        else if (_long && (_goneFor += _dt) > 3 && !_gone) { _gone = true; Tell(Word.Gone, Rank.Body, 4); }
    }

    /// <summary>The one thing that has been wrong for a while. Whoever rides at the very edge is left in peace, and a new stretch gives legs and trainer time to follow. Who doesn't manage it hears it less and less often: they know, and they are doing what they can.</summary>
    void Fix(in Need n, in BikeNow now, bool foot)
    {
        if (_t - _since < 2.5 || _due || n.Says != null) return; float room = 0.035f + new Pedal(0, 0, OnFoot: foot, Walks: now.Walks).Rough, low = n.Low - _effort, high = n.High >= Need.Open ? -1 : _effort - n.High;
        int push = low > room ? -1 : high > room ? 1 : 0, turn = n.To == 0 ? 0 : foot ? n.Legs == Legs.Heavy && now.Knees < Ride.HighKnees - 0.04f || n.Legs == Legs.Quick && _turn < Ride.QuickStrides - 3 ? -1 : 0 : _turn < n.From - 3 ? -1 : _turn > n.To + 3 ? 1 : 0;
        // easy stretches ask for little: nobody is chased through a rest
        if (push < 0 && _kind == Word.Easy && _effort > 0.05f) push = 0;
        int way = push != 0 ? push : turn * 2; if (way == 0) { _wrong = MathF.Max(0, _wrong - 3 * _dt); if ((_well += _dt) > 5) _tries = 0; if (_owes && low <= 0 && high <= 0 && (_right += _dt) > 1.2) { (_owes, _tries) = (false, 0); if (_t - _fixed < 20) Tell(Word.Right, Rank.Praise); } return; }
        _right = _well = 0; if (way != _wrongWay) (_wrongWay, _wrong) = (way, 0); _wrong += _dt; if (_wrong < (_how == Talks.All ? 2.5f : 5) || _t - _fixed < Rest * Math.Clamp(_tries, 1, 4) || _t < _until) return; (_wrong, _owes) = (0, true); _tries++;
        if (_piece.Of == 3 && push != 0 && _piece.Which == (int)Stalk.Shadow) { Tell(n.Call == "Don't lose it" ? Word.DontLose : n.Call == "Not so close" ? Word.NotSoClose : push < 0 ? Word.More : Word.Less, Rank.Fix); return; }
        Tell(push > 0 && n.High <= 0.45f ? Word.LetGo : !foot && now.Shift != 0 ? now.Shift < 0 ? Word.EasierGear : Word.HarderGear : push < 0 ? low > 0.12f ? Word.MuchMore : Word.More : push > 0 ? high > 0.12f ? Word.MuchLess : Word.Less
            : foot ? n.Legs == Legs.Heavy ? Word.KneesHigher : Word.FeetQuicker : turn < 0 ? Word.Faster : Word.Slower, Rank.Fix);
    }

    float _left;
    /// <summary>How long it still takes, for stretches long enough to wish for the end.</summary>
    void Clock(Play p, in Need n, bool all)
    {
        float was = _left, left = _left = n.Left; if (n.Share <= 0 || left <= 0 || was <= left) return; float whole = left / n.Share; bool Now(float at) => was > at && left <= at;
        if (_piece.Of == 1) return; bool hard = Works(_kind);
        if (_piece.Of == 6 && p.Training.Run is { } r)
        {
            bool last = r.Index == r.Workout.Blocks.Count - 1; if (last && whole > 100 && Now(60)) Tell(Word.Nearly, Rank.Time);
            // the next one is hard: nobody likes to be surprised by that
            if (!last && whole > 12 && !hard && (r.Workout.Blocks[r.Index + 1] is var next) && (next.Free || next.From >= 0.95f) && Now(2.4f)) Tell(Word.Three, Rank.Time, 0.2f);
        }
        if (hard && whole >= (all ? 19.9f : 29.9f) && Now(10) && (p.Game.Work == null || p.Game.Work.Time < 3 * p.Game.Work.Way.Seconds)) Tell(Word.Ten, Rank.Time, 1);
        if (whole >= 89.9f && _kind != Word.Easy) { if (Now(whole / 2) && whole >= 119) Tell(Word.Halfway, Rank.Time); if (Now(30)) Tell(Word.Thirty, Rank.Time); }
    }
    void Places(Play p, bool all)
    {
        if (_piece.Of != 8 || p.Routes.Race is not { Pack: null } race) { _place = 0; return; }
        int at = race.Place; if (at != _ahead) (_ahead, _placeAt) = (at, _t); if (_place == 0 && _t - _since > 8) _place = at; if (!all || at == _place || _place == 0 || _t - _placeAt < 3 || at > 12) return;
        _place = at; Tell((Word)((int)Word.PlaceFirst + at - 1), Rank.Time);
    }
}
