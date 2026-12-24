using System.Numerics;
using Rider.Bike;
using Rider.Bike.Company;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Bags on the road: metres along the route, and metres to the right of the middle.</summary>
public readonly record struct Find(float At, float Across, string Item, int Count);
/// <summary>What the finish says.</summary>
public sealed record Result(Track Track, double Seconds, bool Clean, int Medal, int MedalBefore, float Won, bool Record, int Met, int Asked, int Coins, double Lesson, int Levels, bool First, bool Today, int Found)
{
    /// <summary>In a race: from 1, and everybody in the order they came in. Row is the line of the rider's own table of times it took.</summary>
    public int Place, Row; public List<(string Name, double Seconds, bool You)> Table = [];
    /// <summary>After an outing: what of the adventure moved forward by itself on the way, a line each.</summary>
    public string[] Moved = [];
}

/// <summary>
/// Routes in the running game: choosing one, the way to its start, the ride itself, waiting while the rider is off somewhere else, and the finish.
/// Whoever leaves the way has not failed: the route waits at that very place, and only its clock is lost.
/// </summary>
public sealed partial class RouteRide
{
    public enum Stage : byte { None, ToStart, On, Waits }
    readonly Play _play; readonly Roads _roads; readonly ulong _seed; readonly Dictionary<string, Track> _tracks = [];
    public readonly List<Route> All; public readonly RouteBook Book; public readonly int Day;
    public Stage Now { get; private set; }
    public Track? Track { get; private set; }
    public float Metres { get; private set; } public double Clock { get; private set; }
    /// <summary>Ridden in one go from the start, so its time counts.</summary>
    public bool Clean { get; private set; }
    /// <summary>Seconds that silver and gold allow; bronze is for getting there.</summary>
    public float Silver { get; private set; } public float Gold { get; private set; }
    public Ghost? Mine { get; private set; }
    /// <summary>Somebody made up who rides at the pace of the next medal.</summary>
    public Ghost? Pacer { get; private set; } public string PacerName { get; private set; } = "";
    public Find[] Finds { get; private set; } = []; public int Found { get; private set; } int _nextFind; int _purse;
    /// <summary>The others, while a race is on or about to be.</summary>
    public Race? Race { get; private set; } /// <summary>The effort that wins it, about every second time.</summary>
    public float Hold { get; private set; } bool _going; double _called;
    /// <summary>One bit for each thing asked that was met; the one running now, and how it goes, 0 to 1.</summary>
    public int Met { get; private set; } public int Asking { get; private set; } = -1; public float AskGoes { get; private set; } float _askTime, _askGood; int _askDone;
    public Pay Pay { get; private set; }
    public Result? Last; public double LastUntil;
    /// <summary>Said about the lap, the hill or the ghost for a moment.</summary>
    public string Word = ""; public double WordUntil;
    Mover _legs; int _leg, _lap; double _lapFrom, _hillFrom; float _bestLap, _lost; int _hill = -1; readonly List<float> _way = []; float[] _hills = []; bool _foot, _walks, _today; float _before = -1; int _finishes;

    /// <summary>A quest that lies near the way, and the way there, if the rider took it.</summary>
    public Spot? Detour { get; private set; } bool _there; double _quiet; readonly HashSet<string> _asked = [];
    /// <summary>Metres that a quest may lie off the way to be worth a word.</summary>
    public const float Near = 170;

    /// <param name="day">Days since anything, for the route of the day.</param>
    public RouteRide(Play play, Roads roads, List<Route> all, string? file, int day, ulong seed) { (_play, _roads, All, Day, _seed) = (play, roads, [.. all.Where(r => r.Minutes <= 0)], day, seed); Outings.AddRange(all.Where(r => r.Minutes > 0)); Book = new(file); }

    public Track Lay(Route r) { if (r.Minutes > 0) return r.Is(Outing) ? Track! : Fit(r).Track; float share = Track.ShareFor(Legs); return _tracks.TryGetValue(r.Id, out var t) && t.Share == share ? t : _tracks[r.Id] = new(_roads, r, share); }
    Gait Way => !_foot ? Gait.Wheels : _walks ? Gait.Walk : Gait.Jog;
    public Mover Legs { get { var b = _play.Bike; return new(b.Rider.FtpInUse, b.Rider.Mass + _play.Hero.Felt, _play.Hero.Roll, _play.Now.OnFoot, _play.Now.Walks); } }
    public bool Open(Route r) => _play.Hero.Seals >= r.Seals && _play.Hero[Skill.Agility] >= r.Agility && (r.Of == null || Finishes(r.Of) > 0);
    /// <summary>Why not, in few words.</summary>
    public string Shut(Route r) => _play.Hero.Seals < r.Seals ? $"Needs {r.Seals} {(r.Seals == 1 ? "seal" : "seals")}" : _play.Hero[Skill.Agility] < r.Agility ? $"Agility {r.Agility}" : r.Of != null && Finishes(r.Of) == 0 ? "Finish it forwards first" : "";
    public int Finishes(string id) => _play.Hero.Counts.GetValueOrDefault("route " + id);
    public int Won(string id) => _play.Hero.Counts.GetValueOrDefault("won " + id);
    public int Medal(string id) => _play.Hero.Counts.GetValueOrDefault("medal " + id);
    /// <summary>One of the open ones, another every day. It pays half as much again, once.</summary>
    public Route? Today
    {
        get
        {
            if (Book.Day == Day && All.FirstOrDefault(r => r.Id == Book.DayRoute) is { } drawn && Open(drawn)) return drawn;
            var open = All.Where(r => Open(r) && r.Of == null).ToArray(); if (open.Length == 0) return null;
            var today = open[(int)((uint)(Day * 7919) % (uint)open.Length)]; (Book.Day, Book.DayRoute) = (Day, today.Id); Book.Write(); return today;
        }
    }
    public bool TodayPays => Book.TodayDone != Day;

    /// <summary>Off to the start of a route, or back to where it waits.</summary>
    /// <param name="company">Whoever rides along, for a ride with a bunch.</param>
    public bool Begin(Route r, bool again = false, Func<Track, Race>? company = null)
    {
        if (!Open(r)) return false;
        if (Now != Stage.None) Leave();
        if (company != null) _tracks.Remove(r.Id); // another way every time
        var left = r.Minutes > 0 && again ? Book.Halves.GetValueOrDefault(r.Id) : null; if (r.Minutes > 0 && left == null) Book.Halves.Remove(r.Id);
        Track = r.Minutes > 0 ? SetOff(r, left, company != null ? _play.Group : null) : Lay(r); _legs = Legs; _foot = _play.Now.OnFoot; _walks = _play.Now.Walks; _finishes = Finishes(r.Id); _today = r == Today && TodayPays;
        // nobody takes the time of a ride in company
        var (usual, silver, gold) = r.Minutes > 0 ? (_plan!, _plan!, _plan!) : company != null ? (Forecast.None, Forecast.None, Forecast.None) : Times(Track, _legs);
        Pay = Paid(r, usual.Seconds);
        (Gold, Silver) = (gold.Seconds, silver.Seconds);
        Mine = r.Minutes > 0 ? null : Book.Ghost(Track, Way);
        var (pace, name) = Medal(r.Id) switch { 0 => (usual, "Easy pace"), 1 => (silver, "Silver"), _ => (gold, "Gold") };
        (Pacer, PacerName) = (new(pace.Way), name);
        (Metres, Clock, Clean, Met, Asking, _askDone, _leg, _lap, _lapFrom, _bestLap, _lost, _hill, _nextFind, Found, _before) = (0, 0, true, 0, -1, 0, 0, 0, 0, float.MaxValue, 0, -1, 0, 0, -1);
        Race = null; _going = false; Hold = Forecast.Gold(gold.Seconds) * _play.Game.Grade.Asks;
        if (r.Minutes > 0) (Pacer, _setOff, _setOffAt, _looked) = (null, 0, left?.Clock ?? 0, left?.Clock ?? 0);
        if (company != null) { Race = company(Track); (Pacer, Mine) = (null, null); }
        else if (r.Riders > 0)
        {
            Race = new(Track, _roads, _legs, r.Riders, Hold, _play.Hero.Counts.GetValueOrDefault("race form"), _seed * 7919 + (ulong)r.Id.Sum(c => c) * 104729 + (ulong)_play.Hero.Counts.GetValueOrDefault("starts " + r.Id));
            Race.Passed = Calls; (Pacer, Mine) = (null, null);
        }
        _way.Clear(); _hills = new float[r.Parts.Length]; _asked.Clear(); Detour = null; Last = null;
        Strew();
        (Now, Kept) = (Stage.ToStart, true);
        if (left != null)
        {
            (Metres, Clock, Clean, Met, Found) = (Place(Outings.First(o => o.Id == r.Id), Track, left.Share), left.Clock, false, left.Met, left.Found); _setOff = Metres;
            (Now, _leg, _lap) = (Stage.Waits, Track.LegAt(Metres), Track.LapAt(Metres)); Skip();
        }
        else if (r.Minutes > 0) { }
        else if (again && Race == null && Book.Waits is { } w && w.Route == r.Id)
        {
            (Metres, Clock, Clean, Met, Found, Now) = (w.Share * Track.Length, w.Clock, false, w.Met, w.Found, Stage.Waits);
            _leg = Track.LegAt(Metres); _lap = Track.LapAt(Metres); Skip();
        }
        else if (company == null) Book.Waits = null;
        // whoever only wants to ride is not sent across the town to begin
        if (_play.JustRiding) { _play.Lead((Spot?)null); var leg = Track.Legs[_leg]; float from = Now == Stage.ToStart ? 0 : Metres - leg.Start; _play.Riding.Put(leg.Road, leg.Forward, from * Play.Pace); _play.Jumped(); }
        return true;
    }
    (Forecast Usual, Forecast Silver, Forecast Gold) Times(Track t, Mover legs)
    {
        if (t.Route.Minutes > 0) { var plan = t == Track && _plan != null ? _plan : Fit(t.Route).Plan; return (plan, plan, plan); }
        var usual = new Forecast(t, _roads, legs, 0.7f);
        return (For(Forecast.Easy), For(Forecast.Silver), For(Forecast.Gold));
        // the effort depends on the time and the time on the effort: twice round is close enough
        Forecast For(Func<float, float> effort) { var f = new Forecast(t, _roads, legs, effort(usual.Seconds)); return new(t, _roads, legs, effort(f.Seconds)); }
    }
    /// <summary>What is easier pays less, here as everywhere.</summary>
    Pay Paid(Route r, float seconds) { var p = Pay.Of(r, seconds, _play.Hero[Skill.Agility]); float k = _play.Game.Grade.Pays; return p with { Lesson = p.Lesson * k, First = p.First * k, Coins = (int)(p.Coins * k) }; }
    /// <summary>What a route pays, and the seconds of an easy ride, of silver and of gold for these legs.</summary>
    public (Pay Pay, float Easy, float Silver, float Gold) Tell(Route r) { var (u, s, g) = Times(Lay(r), Legs); return (Paid(r, u.Seconds), u.Seconds, s.Seconds, g.Seconds); }
    void Skip() { while (_askDone < Track!.Asks.Length && Track.Asks[_askDone].To <= Metres) _askDone++; while (_nextFind < Finds.Length && Finds[_nextFind].At < Metres) _nextFind++; }

    /// <summary>A bag every forty seconds or so. Most lie on the side where nobody rides by themselves, so they have to be steered for.</summary>
    void Strew()
    {
        var r = Track!.Route; if (Race != null) { (Finds, _purse) = ([], 0); return; } int n = Math.Max(2, (int)(Pay.Minutes * 60 / 40)); _purse = Pay.Coins / 2;
        ulong d = _seed * 31 + (ulong)_finishes * 7 + (ulong)r.Id.Sum(c => c) + 1; float Roll() { d ^= d << 13; d ^= d >> 7; d ^= d << 17; return (d >> 40) / (float)(1 << 24); }
        for (int i = 0; i < 5; i++) Roll();
        Finds = new Find[n];
        for (int i = 0; i < n; i++)
        {
            float at = (i + 0.2f + 0.6f * Roll()) * Track.Length / n, side = Roll() < 0.65f ? -1.2f : 1.2f;
            // not right before a junction: leaning there means turning off
            var leg = Track.Legs[Track.LegAt(at)]; float room = MathF.Min(Riding.Choosing1 / Play.Pace + 4, (leg.End - leg.Start) * 0.6f); at = MathF.Min(at, leg.End - room);
            // where the street is wide enough to steer for it, if that is anywhere near
            float best = at, most = -1; for (int k = 0; k < 12; k++) { float a = at - k * 4; if (a <= leg.Start) break; var (left, right) = Track.Room(a); float there = MathF.Min(1.2f, side < 0 ? left : right); if (there > most + 0.05f) (best, most) = (a, there); }
            at = best; side = side < 0 ? -most : most;
            bool thing = r.Finds.Length > 0 && Roll() < 0.3f; int count = Math.Max(1, _purse / n);
            Finds[i] = thing ? new(at, side, r.Finds[(int)(Roll() * r.Finds.Length) % r.Finds.Length] + r.Tier, 1 + (int)(Roll() * 2)) : new(at, side, "coins", count);
        }
        // on market day somebody drops something behind every stall
        for (int lap = 0; lap < Track.LapEnds.Length; lap++) if (Track.Happens[lap].What == Luck.Market)
            Finds = [.. Finds, .. Finds.Where(f => Track.LapAt(f.At) == lap && Track.LapAt(f.At + 14) == lap).Select(f => f with { At = f.At + 14, Across = MathF.Sign(f.Across) * MathF.Min(MathF.Abs(f.Across), f.Across < 0 ? Track.Room(f.At + 14).Left : Track.Room(f.At + 14).Right), Item = "coins", Count = Math.Max(1, _purse / n) })];
        Array.Sort(Finds, (a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>Gives the ride back to the rider. The route waits, also until another day.</summary>
    public void Leave()
    {
        if (Now == Stage.None) return;
        if (Outing != null) { Halve(); _new = null; }
        else if (Race == null && Now != Stage.ToStart && Metres > 30) Book.Waits = new(Track!.Route.Id, Metres / Track.Length, Met, Clock, Found, _foot);
        Now = Stage.None; Race = null; Detour = null; Asking = -1; _play.Riding.Planned = null; _play.Riding.Goal = null; _play.Fresh(); Book.Write();
    }
    void Halve() { if (Now != Stage.ToStart && Metres > 30) Book.Halves[Track!.Route.Id] = new(Track.Route.Id, Done(), Met, Clock, Found, _foot, Race != null, DateTime.Now); }
    /// <summary>For the save every minute: a pulled plug costs the clock, not the kilometres.</summary>
    public void Keep() { if (Outing != null) Halve(); else if (Race == null && Now is Stage.On or Stage.Waits) Book.Waits = new(Track!.Route.Id, Metres / Track.Length, Met, Clock, Found, _foot); Book.Write(); }

    /// <summary>It was chosen, so W, A, S and D follow the road to it as well. Whoever turned off it comes back to it when they ask.</summary>
    public bool Kept { get; private set; }
    public void GoOn() { if (Now is Stage.ToStart or Stage.Waits) Kept = true; }

    void Say(string word, float seconds = 4) => (Word, WordUntil) = (word, _play.Time + seconds);
    float Local { get { var r = _play.Riding; return (r.Forward ? r.Along : _roads.All[r.Road].Length - r.Along) / Play.Pace; } }
    bool OnLeg(int i) => i < Track!.Legs.Length && _play.Riding.Road == Track.Legs[i].Road && _play.Riding.Forward == Track.Legs[i].Forward;

    float _slope, _slopes, _extra, _extras; bool _felt;
    /// <summary>Seconds over which another slope comes into the legs. It begins as much earlier, so that half of it is there where it begins on the road.</summary>
    const float Comes = 0.9f;
    /// <summary>Hills, mud, carts and wind begin and end somewhere, but under wheels nothing does at once.</summary>
    public void Feel(float dt)
    {
        var r = _play.Riding; float on = _play.Speed * _play.Hero.Roll * Comes, most = Rider.Game.Track.Most; var to = BikeAsk.Road(_play.Loose ? _play.Free.Level(on) : Math.Clamp(r.Rise(on * Play.Pace, Road.Few), -most, most));
        if (Now == Stage.On) { float at = MathF.Min(Metres + on, Track!.Length - 0.1f); to = Track.Feels(at, Track.Level(at), r.Ahead, Surface.Paved, _play.Speed, _legs.Mass, 0); if (Race?.Pack != null) to = to with { ExtraSlope = MathF.Min(Race.Eases, MathF.Max(0, most * Track.Share - to.Slope)) }; }
        if (!_felt) (_felt, _slope, _extra) = (true, to.Slope, to.ExtraSlope);
        Course.Settle(ref _slope, ref _slopes, to.Slope, Comes, dt); Course.Settle(ref _extra, ref _extras, to.ExtraSlope, Comes, dt);
    }
    /// <summary>What the wheels and the pedals feel. Off a route it is the road as it lies.</summary>
    /// <param name="load">Share of the rider's weight that a hill weighs more.</param>
    public BikeAsk Feels(Surface surface, float draft, float load)
    {
        if (Now == Stage.On) { if (Race != null) draft = MathF.Max(draft, Race.Shelter); if (Track!.On(Lies.Mud, Metres) != null) surface = Surface.Gravel; }
        return BikeAsk.Road(_slope, surface, draft, _extra + load * MathF.Max(0, _slope));
    }
    /// <summary>What the slope here is more than the land shows: the part that is only in the legs.</summary>
    public float Hill => Now == Stage.On ? Track!.Slope(Metres) - Track.Ground(Metres) : _play.Loose ? _play.Free.Hill : 0;
    /// <summary>The slope the legs feel here.</summary>
    public float Slope => Now == Stage.On ? Track!.Slope(Metres) : _play.Loose ? _play.Free.Slope : _play.Riding.Slope;

    /// <param name="moved">Metres ridden in this step.</param>
    public void Step(float dt, float moved)
    {
        if (Now == Stage.None) return;
        var g = _play.Game; var riding = _play.Riding; var t = Track!;
        // the others don't wait for whoever turns off, only for a lost signal
        if (_walks && _play.Now is { OnFoot: true, Walks: false, Effort: > 0.1f }) _walks = false;        // and some of it jogged is no time for a walk
        if (_going && _foot && !_play.Now.OnFoot) _foot = false;        // whoever takes the bike on the way has no time on foot
        if (_going && _play.Now.Connected) { Race!.Step(dt, Metres, _play.Speed, riding.Across, _play.Raced); if (Now == Stage.Waits) Clock += dt; }
        if (Now == Stage.On)
        {
            if (g.Doing == Doing.Working) { Halt("The route waits while you work"); return; }
            // lost sight or signal: a moment is forgiven, more is a rest
            if (!_play.Now.Connected) { if ((_lost += dt) > 10 && Clean) (Clean, Why) = (false, "No signal for ten seconds"); }
            else Clock += dt;
            Follow(moved);
            if (Now != Stage.On) return;
            while (Clock >= _way.Count * RouteBook.Every) _way.Add(Metres);
            Laps(); Hills(); Asks(dt); Pick(); if (Outing != null) Fits();
        }
        else
        {
            var leg = t.Legs[_leg]; float wait = Now == Stage.ToStart ? 0 : Metres - leg.Start;
            // a rider who works at the roadside is not on the way back yet
            if (g.Doing != Doing.Working && OnLeg(_leg) && Detour == null && !_play.Rambles && (Kept || !_play.KeysFree || !_play.ByKeys)) { float local = Local; if (local >= wait && (_before >= 0 && _before <= wait || local < wait + 12 && moved > 0)) { Resume(MathF.Max(local, wait)); return; } _before = local; }
            else _before = -1;
            Away(dt);
            // the signs already belong to the road just entered: without this they say for a moment that the way lies behind
            Steer();
        }
    }

    void Resume(float local)
    {
        bool start = Now == Stage.ToStart; Now = Stage.On; Metres = Track!.Legs[_leg].Start + local; _before = -1; _hill = -1;
        if (start && Race != null) { _going = true; Race.Go(_play.Speed); if (Race.Pack == null) Hero.Add(_play.Hero.Counts, "starts " + Track.Route.Id, 1); }
        if (start && Outing is { } o) { _play.Loud(o.Name, 3); Say($"First: {o.Chapters[0].Name}", 6); } else if (start) { _play.Loud(Track.Route.Name, 3); if (Track.Route.Parts.Any(p => p.What == Lies.Hill)) Say(_foot ? "The land is flat. The hills are in your legs" : "The land is flat. The hills are in your pedals", 7); }
        else { Skip(); Say($"Back on {Track.Route.Name}", 3); }
    }
    /// <summary>Why the route waited last, for tests.</summary>
    public string Why { get; private set; } = "";
    void Halt(string why) { if (Clean) Why = $"{why} at {Metres:0} of leg {Track!.Legs[_leg]}, on road {_play.Riding.Road} {_play.Riding.Forward} at {Local:0.0}, {_play.Game.Doing}, steer {_play.Now.Steer}, speed {_play.Speed}, wish {_play.Riding.Next}"; if (Now != Stage.On) return; (Now, Kept) = (Stage.Waits, false); Clean = false; Asking = -1; _before = Local; Say(Race != null ? "You left the road. The race goes on" : why, 5); }

    /// <summary>Whoever is passed, or passes, has a word to say about it.</summary>
    void Calls(Rival r, bool behind) { if (_play.Time < _called) return; _called = _play.Time + 9; _play.Put(behind ? r.Who.Beaten : r.Who.Passing, Channel.Public, r.Who.Name); }

    void Follow(float moved)
    {
        var t = Track!; var leg = t.Legs[_leg];
        if (OnLeg(_leg) && !(Metres > leg.End - 8 && Local < 8 && leg.End - leg.Start > 20)) { Metres = MathF.Max(Metres, MathF.Min(leg.Start + Local, leg.End)); return; }
        // the road has ended: onto the next one, or off the way
        if (Metres < leg.End - 8 - moved) { Halt("You turned off. The route waits here"); return; }
        Metres = leg.End;
        if (_leg == t.Legs.Length - 1) { Laps(); Finish(); return; }
        _leg++;
        if (OnLeg(_leg)) { Metres = t.Legs[_leg].Start + MathF.Max(0, Local); return; }
        Halt("You turned off. The route waits here");
    }

    void Laps()
    {
        var ends = Track!.LapEnds;
        while (_lap < ends.Length && Metres >= ends[_lap] - 0.01f)
        {
            float took = (float)(Clock - _lapFrom); _lapFrom = Clock; _lap++;
            if (Outing is { } o) { if (_lap < ends.Length) { var c = o.Chapters[_lap]; _play.Loud(c.Name, 3); Say($"{_lap + 1} of {ends.Length}" + (c.Weather.Says is { Length: > 0 } air ? ". " + air : ""), 6); } continue; }
            if (Race?.Pack != null) { if (_lap < ends.Length && Track.Happens[_lap].What is Luck.Wind or Luck.Rain) Say(Track.Happens[_lap].Says); continue; }
            if (ends.Length == 1) continue;
            string more = _bestLap < float.MaxValue && Clean && Track.SameLaps ? took < _bestLap ? $", {_bestLap - took:0.0} s faster" : $", {took - _bestLap:0.0} s slower" : "";
            if (Track.Route.Laps.Length > 1) more = "";
            _bestLap = MathF.Min(_bestLap, took);
            if (_lap < ends.Length) Say($"Lap {_lap} of {ends.Length}: {Time(took)}{more}{(Track.Happens[_lap].Says is { Length: > 0 } says ? ". " + says : "")}");
        }
    }

    void Hills()
    {
        int now = Array.FindIndex(Track!.Route.Parts, p => p.What == Lies.Hill && Metres >= p.From * Track.Length && Metres < p.To * Track.Length);
        if (now == _hill) return;
        if (_hill >= 0 && _hillFrom >= 0 && Track.Route.Parts[_hill] is var p && Metres >= p.To * Track.Length - 1)
        {
            float took = (float)(Clock - _hillFrom); _hills[_hill] = took;
            float was = Book.Of(Track, Way) is { } b && _hill < b.Hills.Length ? b.Hills[_hill] : 0;
            Say($"{p.Name}: top. {Time(took)}{(was <= 0 ? "" : took < was ? $", {was - took:0} s better than ever" : $", best {Time(was)}")}");
        }
        // a hill joined halfway has no time
        if (now >= 0) _hillFrom = Metres < Track.Route.Parts[now].From * Track.Length + 15 ? Clock : -1;
        _hill = now;
    }

    void Asks(float dt)
    {
        var all = Track!.Asks; var now = _play.Now; var g = _play.Game;
        if (Asking >= 0)
        {
            var (p, _, to) = all[Asking];
            _askTime += dt; if (Good(p.What, now)) _askGood += dt;
            AskGoes = _askTime > 0 ? _askGood / _askTime : 0;
            if (Metres < to) return;
            Asked();
            return;
        }
        if (_askDone >= all.Length || Metres < all[_askDone].From) return;
        var (next, from, _) = all[_askDone++];
        if (next.What == Lies.Foe)
        {
            if (_play.JustRiding) return; var foe = Foes.Of(next.Name);
            // they have no time for whoever is busy already
            if (_play.Goes) { g.ByItself = true; g.Begin(foe); g.ByItself = false; return; }
            if (g.Doing == Doing.Riding && g.Begin(foe)) { _play.FoeAt = 14; _play.Loud(foe.Name + "!", 2); }
            return;
        }
        // an even effort of one's own and the wheel of the group are two different things
        if (Metres > from + 30 || g.Doing != Doing.Riding || next.What == Lies.Steady && _play.Company != null) return;
        (Asking, _askTime, _askGood, AskGoes) = (_askDone - 1, 0, 0, 1);
    }
    void Asked()
    {
        var p = Track!.Asks[Asking].Part; bool met = AskGoes >= Share(p.What); if (met) { Met |= 1 << Asking; _play.Cheer(); }
        Say(met ? $"{p.Name}: done" : $"{p.Name}: missed", 3); Asking = -1;
    }
    /// <summary>The share of the time it has to be right: legs and sensors need a moment to follow.</summary>
    public static float Share(Lies w) => w == Lies.Sprint ? 0.5f : 0.65f;
    public static bool Good(Lies w, in BikeNow n) => w switch
    {
        Lies.Sprint => n.Effort >= 1.05f,
        Lies.Spin => n.Effort >= 0.4f && n.Cadence >= (n.OnFoot ? Ride.QuickStrides : 92),
        Lies.Grind => n.Effort >= 0.65f && (n.OnFoot ? n.Knees >= Ride.HighKnees : n.Cadence is > 30 and <= 72),
        Lies.Steady => n.Effort >= 0.62f - new Pedal(0, 0, OnFoot: n.OnFoot, Walks: n.Walks).Rough && n.Effort <= 0.82f + new Pedal(0, 0, OnFoot: n.OnFoot, Walks: n.Walks).Rough,
        _ => true,
    };
    public static string How(Lies w, bool foot) => w switch { Lies.Sprint => "Sprint!", Lies.Spin => foot ? "Quick light feet" : "Light gear, over 92 rpm", Lies.Grind => foot ? "High knees" : "Big gear, under 72 rpm", Lies.Steady => "Even and easy, no surges", _ => "" };

    void Pick()
    {
        while (_nextFind < Finds.Length && Metres >= Finds[_nextFind].At)
        {
            var f = Finds[_nextFind++]; if (_play.JustRiding) continue;
            // on a path nobody can swerve on, every bag is in the way; elsewhere it takes more than riding along
            float off = MathF.Abs(MathF.Min(Riding.Mine, Track!.Room(f.At).Right) - f.Across);
            if (off > 0.4f && MathF.Abs(_play.Riding.Across - f.Across) > MathF.Min(0.8f, off * 0.6f)) continue;
            // straight to the bank: a bag that grows would make every lap slower than the one before
            Hero.Add(_play.Hero.Bank, f.Item, f.Count); Found++; _play.Note($"+{f.Count} {Items.Of(f.Item).Name}"); _play.Cheer();
        }
    }
    /// <summary>The bags that are still to come and can be seen.</summary>
    public IEnumerable<Find> Ahead(float metres) { if (Now == Stage.On && !_play.JustRiding) for (int i = _nextFind; i < Finds.Length && Finds[i].At < Metres + metres; i++) yield return Finds[i]; }

    /// <summary>Off the way: how a detour ends by itself.</summary>
    void Away(float dt)
    {
        if (Detour is not { } d) return;
        var g = _play.Game;
        if (!_there) { _there = Vector3.Distance(d.At, _play.Riding.At) < d.Reach; _quiet = 0; if (_play.Goal != d) Return(); return; }
        // done there: the quest has moved on, or nothing has happened for a while
        if (_play.Goal != d && _play.Said == null && _play.Choices.Length == 0 && g.Doing == Doing.Riding) { Return(); return; }
        _quiet = g.Doing == Doing.Riding && _play.Said == null ? _quiet + dt : 0;
        if (_quiet > 14) Return();
    }
    /// <summary>Straight back to the route.</summary>
    public void Undetour() { if (Detour != null) Return(); }
    void Return() { Detour = null; Say($"{Track!.Route.Name} waits for you", 4); }

    /// <summary>What the one button would do for the route, or null.</summary>
    public string? Offer()
    {
        if (Now != Stage.On || Race != null || _play.Goes || _play.Goal is not { } goal || _play.Riding.ToNext > 70 || _asked.Contains(goal.Id)) return null;
        float off = Off(goal); if (off > Near) return null;
        return $"Detour, {(int)(off / 10) * 10} m: {_play.GoalText}";
    }
    /// <summary>Metres to ride from the next junction to a spot.</summary>
    float Off(Spot s) { var far = _play.Far(s); return far[_play.Riding.Node] / Play.Pace; }
    public void TakeDetour() { if (_play.Goal is not { } goal) return; Halt("The route waits here"); _asked.Add(goal.Id); (Detour, _there, _quiet) = (goal, false, 0); }

    /// <summary>Tells the bike which way to go: along the route, back to it, or to the detour.</summary>
    public void Steer()
    {
        var r = _play.Riding; r.Lure = 0; foreach (var f in Ahead(45)) { r.Lure = MathF.Sign(f.Across); break; }
        if (Now == Stage.None) { r.Planned = null; return; }
        if (Detour != null) { r.Planned = null; r.Lead(Detour.At); return; }
        if (Now == Stage.On) { (r.Planned, r.Goal) = (_leg + 1 < Track!.Legs.Length ? new Turn(Track.Legs[_leg + 1].Road, Track.Legs[_leg + 1].Forward, 0) : null, null); return; }
        var leg = Track!.Legs[_leg]; var road = _roads.All[leg.Road]; int from = leg.Forward ? road.From : road.To;
        float wait = Now == Stage.ToStart ? 0 : Metres - leg.Start;
        if (OnLeg(_leg) && Local <= wait) { (r.Planned, r.Goal) = (null, null); return; }
        r.Goal = _play.Far(from);
        r.Planned = r.Node == from && r.Road != leg.Road ? new Turn(leg.Road, leg.Forward, 0) : null;
    }
    /// <summary>Metres to the start or to where the route waits, NaN while on it.</summary>
    public float ToGo
    {
        get
        {
            var r = _play.Riding; if (Now is Stage.None or Stage.On) return float.NaN; var leg = Track!.Legs[_leg]; float wait = Now == Stage.ToStart ? 0 : Metres - leg.Start;
            if (r.Goal == null) return MathF.Max(0, wait - Local); return r.Goal[r.Node] / Play.Pace + r.ToNext / Play.Pace + (Detour == null ? wait : 0);
        }
    }

    void Finish()
    {
        if (Outing != null) { Home(); return; }
        if (Race?.Pack != null) { _play.Onward(); return; }
        if (Asking >= 0) Asked();
        var t = Track!; var r = t.Route; var h = _play.Hero; int asked = t.Asks.Count(a => a.Part.What != Lies.Foe), met = BitOperations.PopCount((uint)Met), was = Medal(r.Id);
        int place = 0; if (Race != null) { Race.Finish(); place = Race.Place; }
        int medal = place > 0 ? Game.Race.Medal(place) : !Clean ? 1 : Clock <= Gold ? 3 : Clock <= Silver ? 2 : 1;
        float more = 1 + (asked > 0 ? Pay.AllGoals * met / asked : 0) + (place > 0 ? Game.Race.Prize(place, r.Riders) : medal == 3 ? Pay.GoldMore : medal == 2 ? Pay.SilverMore : 0) + (_today ? Pay.TodayMore : 0);
        bool first = place > 0 ? place == 1 && Won(r.Id) == 0 : _finishes == 0, record = false;
        int coins = (int)((Pay.Coins - _purse) * more); double lesson = Pay.Lesson * more + (first ? Pay.First : 0);
        if (place == 1) Hero.Add(h.Counts, "won " + r.Id, 1);
        if (place > 0) h.Counts["race form"] = Math.Clamp(h.Counts.GetValueOrDefault("race form") + Game.Race.Form(place, r.Riders + 1), -Game.Race.MostDown, Game.Race.MostUp);
        Hero.Add(h.Counts, "route " + r.Id, 1); if (medal > was) h.Counts["medal " + r.Id] = medal;
        Hero.Add(h.Bank, "coins", Math.Max(coins, 1)); if (first && r.Prize is { } p) { Hero.Add(h.Bank, p.Item, p.Count); _play.Note($"{(place > 0 ? "First win" : "First time")}: {p.Count} {Items.Of(p.Item).Name}", 2); }
        var before = All.Where(Open).ToHashSet();
        int up = h.Learn(Skill.Agility, lesson);
        float won = 0;
        if (Clean)
        {
            var old = Book.Of(t, Way); record = old == null || Clock < old.Seconds || MathF.Abs(old.Length - t.Length) > 5; if (old != null && record) won = old.Seconds - (float)Clock;
            var hills = _hills.Select((s, i) => old != null && i < old.Hills.Length && old.Hills[i] > 0 && (s <= 0 || old.Hills[i] < s) ? old.Hills[i] : s).ToArray();
            if (record) Book.Put(t, Way, new((float)Clock, _bestLap, [.. _way], DateTime.Today, hills, t.Length)); else Book.Put(t, Way, old! with { Hills = hills, Lap = MathF.Min(old.Lap, _bestLap) });
        }
        _play.Training.Ledger.Rode(new(r.Id, r.Name, (float)Clock, medal, place, _foot, Clean, record));
        int row = Clean ? Book.Add(t, Way, new((float)Clock, DateTime.Today, place)) : 0;
        if (_today) Book.TodayDone = Day;
        Book.Waits = null; Now = Stage.None; Asking = -1; _play.Riding.Planned = null; _play.Riding.Goal = null;
        while (RoutePrizes.Next(h) is { } prize && RoutePrizes.Medals(h) >= prize.Medals) { Hero.Add(h.Counts, "route prizes", 1); Hero.Add(h.Bank, prize.Item, prize.Count); _play.Note($"{prize.Medals} medals: {Items.Of(prize.Item).Name}", 2); }
        foreach (var n in All.Where(o => Open(o) && !before.Contains(o))) _play.Note("New route: " + n.Name, 2);
        Last = new(t, Clock, Clean, medal, was, won, record, met, asked, coins, lesson, up, first, _today, Found) { Place = place, Row = row, Table = Race?.Table() ?? [] }; LastUntil = _play.Time + (place > 0 ? 25 : 16); Race = null;
        if (up > 0) _play.Note($"Agility {h[Skill.Agility]}", 2);
        // quests may ask for a route by its id
        _play.Rode(r.Id);
    }

    /// <summary>Seconds in front of a ghost, below 0 behind.</summary>
    public float? Lead(Ghost? g) => g == null || !Clean || Now != Stage.On ? null : g.Lead((float)Clock, Metres);
    public static string Time(double seconds) { int s = (int)Math.Round(seconds); return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}"; }
}
