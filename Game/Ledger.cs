using System.Text.Json;
using Rider.Bike;
using Rider.Bike.Training;
using Rider.Rules;
using RideLog = Rider.Bike.Training.RideLog;

namespace Rider.Game;

using Way = Rider.Bike.Training.Way;

/// <summary>
/// Keeps account of one outing while it goes on: how far and how long by bike, on foot and by keyboard, each for itself, and what it brought in the game. What the
/// game brought is the difference to how the rider stood at the start, so nothing can be counted that isn't really theirs.
/// </summary>
public sealed class Ledger
{
    readonly Play _play; readonly string? _half; readonly Tally[] _legs = [new(), new(), new()]; DateTime _start; double[] _points = []; int _coins; long _earned; int _made; double _estimated, _told, _kept, _built = -9; float _y = float.NaN; bool _open; Outing? _now; int _rules = 1; double _group, _sheltered, _saved;
    readonly Dictionary<string, int> _beaten = []; readonly List<string> _finds = [], _quests = []; readonly List<RouteDone> _routes = [];
    sealed class Tally { public double Seconds, Metres, Climbed, Turned, Beats, Turning, Beating; public int Top; public float Up; }
    public Outings Outings { get; }
    /// <summary>An outing shorter than this is none.</summary>
    public const int Least = 120;

    public Ledger(Play play, string? folder, Outings outings) { (_play, Outings) = (play, outings); _half = folder == null ? null : Path.Combine(folder, "outing.json"); }
    /// <summary>The outing that a crash cut off, without what the bike's own journal has.</summary>
    public Outing? Cut() { try { return _half != null && File.Exists(_half) ? JsonSerializer.Deserialize<Outing>(File.ReadAllText(_half)) : null; } catch (JsonException) { return null; } }
    public void Forget() { if (_half != null) File.Delete(_half); }

    public void Step(float dt, float metres, RideLog? log)
    {
        var now = _play.Now; var h = _play.Hero; bool moves = metres > 0.0001f || now.Pedalling || now.Cadence > 1;
        if (!_open) { if (!moves) return; Clear(); (_open, _start, _points, _coins) = (true, DateTime.UtcNow, [.. h.Points], h.Has("coins")); }
        float y = _play.Riding.At.Y, was = _y; _y = y; Purse();
        // by which rules its metres were made, and what the others kept off
        if (_play.Company is { } with) { _rules = Bike.Pack.Physics.Version; if (moves && !now.OnFoot && !_play.ByKeys) { float saved = 1 - with.You.Share; _group += dt; _saved += saved * dt; if (saved >= 0.2f) _sheltered += dt; } }
        // what a trainer says is in the log, second by second; the other two are only added up
        if (now.OnFoot || _play.ByKeys)
        {
            var l = _legs[(int)(_play.ByKeys ? Way.Keys : Way.Foot)]; if (moves) l.Seconds += dt;
            // the city's metres go by 2.6 times as fast on foot, and good wheels stretch them: what is counted are those of the rider's own legs
            float real = _play.ByKeys ? 1 : 1 / (Rider.Body.RunModel.Reach * h.Roll); metres *= real; l.Metres += metres;
            // as in a ride's log, half a metre has to be climbed before it counts
            l.Up += _play.Routes.Now == RouteRide.Stage.On || _play.Loose ? _play.Routes.Slope * metres : float.IsNaN(was) || metres <= 0 ? 0 : Math.Clamp(y - was, -1, 1) * real; if (l.Up > 0.5f) { l.Climbed += l.Up; l.Up = 0; } else if (l.Up < 0) l.Up = 0;
            if (!_play.ByKeys) { if (now.Cadence > 0) { l.Turned += now.Cadence * dt; l.Turning += dt; } if (now.Heart > 0) { l.Beats += now.Heart * dt; l.Beating += dt; l.Top = Math.Max(l.Top, (int)now.Heart); } }
        }
        else if (now.Connected && now.Pedalling) { _told += dt; if (now.PowerEstimated) _estimated += dt; }
        if (_half != null && _play.Time - _kept > 60) { _kept = _play.Time; try { Save.Put(_half, JsonSerializer.Serialize(Half())); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn("The outing couldn't be written: " + e.Message); } }
    }
    void Purse() { int coins = _play.Hero.Has("coins"); if (coins > _coins) _earned += coins - _coins; _coins = coins; }
    /// <summary>For after a crash. The watts are in the bike's journal; what it doesn't have is whose they were and whether they were measured.</summary>
    Outing Half() => Sum(null) with { Power = _told > 0 ? new(0, 0, 0, 0, 0, 0, Known, Estimated, new float[Records.Spans.Length], []) : null };
    bool Known => _play.Bike.Rider.Ftp > 0; bool Estimated => _estimated > _told * 0.1;
    void Clear() { for (int i = 0; i < 3; i++) _legs[i] = new(); (_earned, _made, _estimated, _told, _kept, _built, _now) = (0, 0, 0, 0, _play.Time, -9, null); (_rules, _group, _sheltered, _saved) = (1, 0, 0, 0); _beaten.Clear(); _finds.Clear(); _quests.Clear(); _routes.Clear(); }

    public void Hear(Event e)
    {
        if (!_open) return;
        switch (e.What)
        {
            case What.Won: _beaten[e.Who] = _beaten.GetValueOrDefault(e.Who) + 1; break;
            case What.Made: if (e.Who != "coins") _made += e.Count; break;
            case What.Drop when e.Worth: case What.Pet: case What.Find: case What.Sent: Found(Items.All.TryGetValue(e.Who, out var item) ? item.Name : e.Who); break;
            case What.Seal: Found($"Seal {e.Count}"); break;
            case What.QuestDone: _quests.Add(e.Quest!.Name); break;
        }
        void Found(string name) { if (_finds.Count < 60) _finds.Add(name); }
    }
    public void Rode(RouteDone r) { if (_open) _routes.Add(r); }

    /// <summary>The outing as it stands, worked out at most once a second, or null when nobody has moved yet.</summary>
    public Outing? Now(RideLog? log) { if (!_open) return null; if (_now != null && _play.Time - _built < 1) return _now; _built = _play.Time; return _now = Sum(log); }

    Outing Sum(RideLog? log)
    {
        Purse(); Went? Of(Way w) { var l = _legs[(int)w]; return l.Seconds < 1 ? null : new((int)l.Seconds, l.Metres, (float)l.Climbed, l.Turning > 0 ? (float)(l.Turned / l.Turning) : 0, l.Beating > 0 ? (float)(l.Beats / l.Beating) : 0, l.Top); }
        var h = _play.Hero; var points = new Dictionary<string, double>(); var levels = new Dictionary<string, int[]>();
        for (int i = 0; i < _points.Length; i++) { double up = h.Points[i] - _points[i]; if (up < 1) continue; string name = ((Skill)i).ToString(); points[name] = Math.Floor(up); int a = Levels.Of(_points[i]), b = Levels.Of(h.Points[i]); if (b > a) levels[name] = [a, b]; }
        var o = new Outing { Start = _start, Foot = Of(Way.Foot), Keys = Of(Way.Keys), Physics = _rules, Group = _group < 1 ? null : new((int)_group, (int)_sheltered, (float)(_saved / _group)), Earned = new() { Points = points, Levels = levels, Beaten = new(_beaten), Coins = _earned, Made = _made, Finds = [.. _finds], Quests = [.. _quests], Routes = [.. _routes] } };
        return log is { Samples.Count: > 0 } ? With(o, log, Known, Estimated) : o;
    }
    public static Outing With(Outing o, RideLog log, bool known, bool estimated) { var (leg, power, lines) = Outing.Of(log, known, estimated); return o with { Bike = leg, Power = power, Lines = lines }; }

    /// <summary>It is over. Kept unless it was shorter than two minutes.</summary>
    public Outing? End(RideLog? log, string? file, string? footFile = null)
    {
        if (!_open) return null; var o = Sum(log) with { File = file ?? "", FootFile = footFile ?? "" }; _open = false; _now = null; Keep(o); return o;
    }
    public void Keep(Outing o)
    {
        if ((o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0) + (o.Keys?.Seconds ?? 0) < Least) { Forget(); return; }
        try { Outings.Add(o); Forget(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _play.Note("This outing couldn't be added to your statistics: " + e.Message, 2); }
    }
}
