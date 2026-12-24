using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Outings: rides that last about two hours for anybody. They are written in the routes file as chapters, each with roads, an hour and weather of its own. How far one leads is worked out from
/// the legs of whoever sets off, and again on the way from how they really ride. Any of them can be left at any place, each waits for itself, and it is no matter how many days pass.
/// </summary>
public sealed partial class RouteRide
{
    /// <summary>The rides made of chapters; <see cref="All"/> are the others.</summary>
    public readonly List<Route> Outings = [];
    /// <summary>The outing being ridden, or null.</summary>
    public Route? Outing => Now != Stage.None && Track!.Route.Minutes > 0 ? Track.Route : null;
    /// <summary>Seconds of the outing that are left at the pace so far.</summary>
    public float Left => Outing == null || _plan == null ? 0 : MathF.Max(0, (_plan.Seconds - _plan.When(Metres)) * _rate);
    /// <summary>The name of the stretch here.</summary>
    public string Stretch => Outing is { } o ? o.Chapters[Math.Min(Track!.LapAt(Metres), o.Chapters.Length - 1)].Name : "";
    /// <summary>In the window a new way is worked out beside the ride, so that no picture waits for it. Trials wait, so that they always come out the same.</summary>
    public bool Beside;

    /// <summary>What of the wind is left out and how hard one rides among others, for telling how far two hours are.</summary>
    static (float Effort, float Draft) Among(Rider.Bike.Pack.Level? level) => level switch { null => (Forecast.Easy(7200), 0), Rider.Bike.Pack.Level.Easy => (.6f, .55f), Rider.Bike.Pack.Level.Steady => (.72f, .55f), Rider.Bike.Pack.Level.Hard => (.84f, .55f), _ => (.88f, .5f) };
    readonly Dictionary<(string, int, int, bool, bool, float, int), (Track Track, Forecast Plan)> _fits = [];
    Forecast? _plan; float _rate = 1, _setOff; double _setOffAt, _looked; int _from = -1; float[] _ends = []; (float Effort, float Draft) _among; Task<(Track, Forecast, Action?)>? _new;

    /// <summary>The outing in the length that takes these legs the time it promises.</summary>
    (Track Track, Forecast Plan) Fit(Route r, Rider.Bike.Pack.Level? with = null)
    {
        var legs = Legs; float share = Track.ShareFor(legs); var key = (r.Id, (int)(legs.Ftp / 6), (int)(legs.Mass / 5), legs.OnFoot, legs.Walks, share * 100 + MathF.Round(legs.Roll * 20), with is { } l ? (int)l : -1);
        if (_fits.TryGetValue(key, out var had)) return had; if (_fits.Count > 60) _fits.Clear(); return _fits[key] = Fit(r, r.Minutes * 60, legs, Among(with), -1);
    }
    (Track Track, Forecast Plan) Fit(Route r, float seconds, Mover legs, (float Effort, float Draft) among, int from)
    {
        float share = Track.ShareFor(legs), km = r.Km * (legs.OnFoot ? 0.4f : 1); Track t = null!; Forecast f = null!;
        // the way depends on the time and the time on the way: from a fair guess three times is within a minute
        for (int i = 0; i < 3; i++) { t = new(_roads, r with { Km = km }, share, null, from); f = new(t, _roads, legs, among.Effort, among.Draft, 1); if (MathF.Abs(f.Seconds / seconds - 1) < 0.012f) break; km *= seconds / f.Seconds; }
        return (t, f);
    }

    /// <summary>How much of an outing is done, in shares of it as it is written: that stays true for other legs on another day.</summary>
    float Done()
    {
        var t = Track!; var written = Outings.First(o => o.Id == t.Route.Id).Chapters; int c = Math.Min(t.LapAt(Metres), written.Length - 1); float from = c == 0 ? 0 : t.LapEnds[c - 1];
        return written[c].From + (written[c].To - written[c].From) * Math.Clamp((Metres - from) / MathF.Max(1, t.LapEnds[c] - from), 0, 1);
    }
    static float Place(Route written, Track t, float done) { int c = written.ChapterAt(done); float from = c == 0 ? 0 : t.LapEnds[c - 1]; return MathF.Min(t.Length - 60, from + (t.LapEnds[c] - from) * (done - written.Chapters[c].From) / (written.Chapters[c].To - written.Chapters[c].From)); }

    /// <summary>The way of an outing for these legs, from here or from where it was left.</summary>
    Track SetOff(Route r, Paused? left, Rider.Bike.Pack.Level? with)
    {
        _among = Among(with); _new = null; float done = left?.Share ?? 0; r = Outings.First(o => o.Id == r.Id);
        // whoever goes on has so much time left for so much of it; an hour lost to a long talk doesn't cut the ride to nothing
        float rest = left == null ? r.Minutes * 60 : MathF.Max(r.Minutes * 60 - (float)left.Clock, r.Minutes * 60 * (1 - done) * 0.6f), whole = rest / MathF.Max(0.03f, 1 - done);
        _from = left == null && !_play.JustRiding ? _play.Riding.Node : -1; var (t, f) = left == null && _from < 0 ? Fit(r, with) : Fit(r, whole, Legs, _among, _from);
        (_plan, _rate, _ends) = (f, 1, t.LapEnds); return t;
    }

    /// <summary>
    /// Looks every other minute whether it still comes out at the time promised, and makes what is left longer or shorter. The stretch being ridden keeps its length unless it is far off:
    /// a hill that has been seen stays where it is.
    /// </summary>
    void Fits()
    {
        if (_new is { IsCompleted: true } done)
        {
            _new = null; var (t, f, more) = done.Result; if (done.IsFaulted) return; float was = Metres; int next = _nextFind; var found = Finds;
            Track = t; _plan = f; _ends = t.LapEnds; more?.Invoke(); _leg = t.LegAt(Metres); (_setOff, _setOffAt) = (Metres, Clock); _tracks[t.Route.Id] = t;
            // bags that can be seen already stay lying there
            Strew(); Finds = [.. found.Where(b => b.At < Metres + 150), .. Finds.Where(b => b.At >= Metres + 150)]; _nextFind = next; return;
        }
        if (Outing is not { } r || _new != null || Now != Stage.On || Clock - _looked < 120) return; _looked = Clock; float rode = Metres - _setOff, took = (float)(Clock - _setOffAt); if (rode < 400 || took < 100 || Race?.Waits == true) return;
        // the rate is how long it takes against what was thought; the first minutes say less than the rest
        float thought = _plan!.When(Metres) - _plan.When(_setOff); if (thought < 30) return; float now = Math.Clamp(took / thought, 0.4f, 8), sure = MathF.Min(1, took / 600); _rate += (now - _rate) * MathF.Max(sure, now > 2 ? 0.8f : 0.3f);
        float left = Left, wanted = r.Minutes * 60 - (float)Clock; if (wanted < 240 || left < 60 || MathF.Abs(left - wanted) < MathF.Max(60, wanted * 0.03f)) return;
        var ends = (float[])_ends.Clone(); int c = Track!.LapAt(Metres); float s = wanted / left, stay = ends[c], rest = Track.Length - stay;
        if (rest < 500 || MathF.Abs(s - 1) > 0.3f || (stay - Metres) + rest * 0.3f > (Track.Length - Metres) * s) stay = MathF.Max(Metres + 500, Metres + (ends[c] - Metres) * s);
        if (c == ends.Length - 1 && stay >= ends[c] - 1 && s <= 1 && stay > ends[c]) return;
        float all = MathF.Max(200, (Track.Length - Metres) * s - (stay - Metres)), k = rest > 1 ? all / rest : 0, before = ends[c]; for (int i = c; i < ends.Length; i++) ends[i] = i == c ? stay : stay + (ends[i] - before) * k;
        var (written, legs, among, from, share, race) = (Outings.First(o => o.Id == r.Id), _legs, _among, _from, Track.Share, Race); _rate = MathF.Max(_rate, 0.1f);
        _new = Task.Run(() => { var t = new Track(_roads, written, share, ends, from); return (t, new Forecast(t, _roads, legs, among.Effort, among.Draft, 1), race?.Onto(t)); });
        if (!Beside) _new.Wait();
    }

    /// <summary>The end of an outing: no medal and no best time, since it is as long as the legs make it. Everything met on the way counts.</summary>
    void Home()
    {
        if (Asking >= 0) Asked(); var t = Track!; var r = t.Route; var h = _play.Hero; bool with = Race != null, first = _finishes == 0; int asked = t.Asks.Count(a => a.Part.What != Lies.Foe && !(with && a.Part.What == Lies.Steady)), met = System.Numerics.BitOperations.PopCount((uint)Met);
        float more = 1 + (asked > 0 ? Pay.AllGoals * met / asked : 0); int coins = Math.Max(1, (int)((Pay.Coins - _purse) * more)); double lesson = Pay.Lesson * more + (first ? Pay.First : 0);
        Hero.Add(h.Counts, "route " + r.Id, 1); Hero.Add(h.Counts, "outings", 1); Hero.Add(h.Bank, "coins", coins); if (first && r.Prize is { } p) { Hero.Add(h.Bank, p.Item, p.Count); _play.Note($"First time: {p.Count} {Items.Of(p.Item).Name}", 2); }
        int up = h.Learn(Skill.Agility, lesson); _play.Training.Ledger.Rode(new(r.Id, r.Name, (float)Clock, 0, 0, _foot, false, false)); Book.Halves.Remove(r.Id); if (Book.Chosen == r.Id) Book.Chosen = null;
        Now = Stage.None; Asking = -1; Race = null; _new = null; _play.Riding.Planned = null; _play.Riding.Goal = null; if (up > 0) _play.Note($"Agility {h[Skill.Agility]}", 2); Book.Write();
        var last = new Result(t, Clock, false, 0, 0, 0, false, met, asked, coins, lesson, up, first, false, Found) { Moved = _play.Progress ? _play.Meanwhile.Moved() : [] }; _play.Meanwhile.Anew(); _play.Rode(r.Id); if (with) _play.Onward(); Last = last; LastUntil = _play.Time + 40;
    }

    /// <summary>The outing that stands ready: the one chosen last, then the one that was left most recently, then the one ridden least.</summary>
    public Route? Ready => Outings.FirstOrDefault(o => o.Id == Book.Chosen) ?? Outings.Where(o => Book.Halves.ContainsKey(o.Id)).MaxBy(o => Book.Halves[o.Id].When) ?? Outings.MinBy(o => Finishes(o.Id));
    /// <summary>Puts the next one in its place.</summary>
    public void Another() { if (Ready is not { } r) return; Book.Chosen = Outings[(Outings.IndexOf(r) + 1) % Outings.Count].Id; Book.Write(); }
}

public sealed partial class Play
{
    /// <summary>Off on an outing, or on with it where it was left. On a bike some of them have company.</summary>
    public void SetOut(Route outing) { Routes.Book.Chosen = outing.Id; if (outing.Company && !Now.OnFoot && !ByKeys) Automatic(Group, outing); else Routes.Begin(outing, true); }

    /// <summary>Two hours, as one press: what the first page has ready on either side.</summary>
    public Quick? Outing1(bool alone = false)
    {
        if (Routes.Ready is not { } r) return null; var left = Routes.Book.Halves.GetValueOrDefault(r.Id); var t = Routes.Lay(r); float share = 1 - (left?.Share ?? 0), minutes = left == null ? r.Minutes : MathF.Max(1, MathF.Max(r.Minutes - (float)left.Clock / 60, r.Minutes * share * 0.6f));
        string far = $"{Far(t.Length * share, Now.OnFoot)}, {t.Climb * share:0} m up", line = left == null ? $"Two hours: {far}" : $"Go on, {Mins(minutes)} left: {Far(t.Length * share, Now.OnFoot)}";
        return new(r.Name, Fits(line), r.Company ? "icon_bike" : "map_route", () => SetOut(r)) { Minutes = minutes, Why = r.Says, More = r.Says.Split(". ")[0].TrimEnd('.') + ".", Other = Routes.Another };
    }
}

/// <summary>Keeps the pictures coming while the way ahead is worked out again.</summary>
sealed class OutingExtra : Extra { protected override void Opened() => S.Play.Routes.Beside = true; }
