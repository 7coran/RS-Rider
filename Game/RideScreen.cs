using System.Numerics;
using Rider.Body;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>Everything flat over the ride. Looks at the game and says what it sees; it decides nothing.</summary>
sealed class RideScreen
{
    readonly Stage _stage; readonly Play _play; readonly Ground _land;
    readonly Screen _on;
    readonly Label _watts, _wattsName, _rpm, _rpmName, _speed, _heart, _call, _under, _over, _goalName, _goal, _far, _food, _style, _foeName, _foeSaid, _word, _big, _offer, _who, _says, _coins, _load, _deep;
    readonly Element _heartBox, _gauge, _band, _needle, _body, _foe, _callBox, _offerBox, _said, _saidBox, _choices, _ways;
    readonly Bar _groove = new("bar-groove"), _health = new("bar-health"), _spirit = new("bar-spirit"), _foeBar = new("bar-foe"), _callBar = new("bar-call");
    readonly (Element Box, Label Way, Label Text)[] _choice = new (Element, Label, Label)[3];
    readonly (Element Box, Label Turn, Label Name)[] _way = new (Element, Label, Label)[4];
    readonly Label[] _notes = new Label[7], _tags = new Label[4];
    readonly Dictionary<Spot, Vector3> _stand = [];
    readonly PageScreen _page; readonly RouteScreen _routes;
    readonly SmallMap _map; readonly Label _scroll; readonly Gains _gains; readonly Element _zone, _loadBox; readonly Bar _effort = new("bar-effort"), _bagBar = new("bar-bag"); int _zoneIs = -1;
    float _met;
    /// <summary>The gauge reaches from nothing to this effort.</summary>
    const float Most = 1.6f;

    public RideScreen(Stage stage, Play play, Ground land)
    {
        (_stage, _play, _land) = (stage, play, land);
        _on = stage.Screen(10, "Hud", "Rider");
        for (int i = 0; i < _tags.Length; i++) _tags[i] = Ui.Text(_on, "tag gone");

        Ui.Box(_on, "shade-top"); Ui.Box(_on, "shade-legs");
        _zone = Ui.Box(_on, "zone"); _zone.Add(_effort); for (int i = 1; i < 5; i++) Ui.Box(_zone, "zone-mark zone-mark" + i);
        var legs = Ui.Box(_on, "legs");
        (Element Box, Label Value, Label Name) Number(string name, string more = "") { var b = Ui.Box(legs, "legs-one " + more); var n = Ui.Text(b, "legs-number", "0"); return (b, n, Ui.Text(b, "legs-name", name)); }
        (_, _watts, _wattsName) = Number("watts", "legs-main"); (_, _rpm, _rpmName) = Number("rpm"); (_, _speed, _) = Number("km/h"); (_heartBox, _heart, _) = Number("pulse");

        _gauge = Ui.Box(_on, "gauge");
        _call = Ui.Text(_gauge, "gauge-call");
        var line = Ui.Box(_gauge, "gauge-line"); _band = Ui.Box(line, "gauge-band"); _needle = Ui.Box(line, "gauge-needle");
        _gauge.Add(_groove);
        _under = Ui.Text(_gauge, "gauge-side gauge-left"); _over = Ui.Text(_gauge, "gauge-side gauge-right");

        var goal = Ui.Box(_on, "goal"); _goalName = Ui.Text(goal, "goal-name ride-label"); _goal = Ui.Text(goal, "goal-text"); _far = Ui.Text(goal, "goal-far"); _scroll = Ui.Text(_on, "scroll");

        _body = Ui.Box(_on, "body"); _body.Add(_health); _body.Add(_spirit);
        var more = Ui.Box(_body, "body-more"); _food = Ui.Text(more, ""); _style = Ui.Text(more, "");

        _foe = Ui.Box(_on, "foe"); _foeName = Ui.Text(_foe, "foe-name"); _foeSaid = Ui.Text(_foe, "foe-said"); _foe.Add(_foeBar);
        _callBox = Ui.Box(_on, "call"); _word = Ui.Text(_callBox, "call-word"); _callBox.Add(_callBar);
        _big = Ui.Text(_on, "big");

        _offerBox = Ui.Box(_on, "offer"); var o = Ui.Box(_offerBox, "offer-box"); Ui.Key(o, "Enter"); _offer = Ui.Text(o, "offer-text");
        _said = Ui.Box(_on, "said"); _saidBox = Ui.Box(_said, "said-box"); _who = Ui.Text(_saidBox, "said-who"); _says = Ui.Text(_saidBox, "said-text");
        _choices = Ui.Box(_said, "choices");
        for (int i = 0; i < _choice.Length; i++) { var c = Ui.Box(_choices, "choice"); _choice[i] = (c, Ui.Text(c, "choice-way"), Ui.Text(c, "choice-text")); }
        _ways = Ui.Box(_on, "ways");
        for (int i = 0; i < _way.Length; i++) { var w = Ui.Box(_ways, "way"); _way[i] = (w, Ui.Text(w, "way-turn"), Ui.Text(w, "way-name")); }
        _map = new(_on, play);
        var purse = Ui.Box(_on, "purse"); _coins = Ui.Coins(purse, "purse-coins"); _loadBox = Ui.Box(purse, "purse-load"); Ui.Box(_loadBox, "sign sign-bag"); _load = Ui.Text(_loadBox, "purse-word");
        _deep = Ui.Text(_on, "deep"); _gains = new(_on, play);
        var notes = Ui.Box(_on, "notes"); for (int i = 0; i < _notes.Length; i++) _notes[i] = Ui.Text(notes, "note old");
        foreach (var s in play.Roads.Spots) _stand[s] = land.Beside(s).At + Vector3.UnitY * land.Tall(s);
        _routes = new(stage, _on, play);
        _page = new(stage, play);
    }

    static string BlowWord(Blow b) => b switch { Blow.Ease => "Stop pedalling", Blow.Break => "Push! Break free", Blow.SweepLeft => "Swerve right", _ => "Swerve left" };

    public void Frame(in Eye eye, float dt)
    {
        var p = _play; var g = p.Game; var h = p.Hero; var now = p.Now;
        // on foot nobody counts watts: the share of what this player can hold for an hour, steps, and the pace of the real run
        _watts.Text = Ui.Number((int)(now.OnFoot ? now.Effort * 100 : now.Watts)); _rpm.Text = Ui.Number((int)(now.OnFoot ? now.Cadence * 2 : now.Cadence)); _speed.Text = Ui.Number((int)MathF.Round(p.Speed * 3.6f / (now.OnFoot ? RunModel.Reach : 1)));
        _wattsName.Text = now.OnFoot ? "effort" : "watts"; _rpmName.Text = now.OnFoot ? "steps" : "rpm";
        Ui.On(_heartBox, "gone", now.Heart <= 0); if (now.Heart > 0) _heart.Text = Ui.Number((int)now.Heart);

        // the effort: with a band while working, else only the needle
        _needle.LeftPart = Math.Clamp(now.Effort / Most, 0, 1);
        if (g.Work is { } w)
        {
            var s = w.Way.At(w.Time);
            _band.LeftPart = s.Low * w.Hard / Most; _band.WidthPart = (s.High - s.Low) * w.Hard / Most;
            double left = w.Way.Seconds; double t = w.Time % left; foreach (var x in w.Way.Round) { if (t < x.Seconds) { left = x.Seconds - t; break; } t -= x.Seconds; }
            _call.Text = $"{s.Call}  {(int)Math.Ceiling(left)}";
            _under.Text = s.To > 0 ? $"{s.From} to {s.To} rpm" : now.Effort < s.Low * w.Hard ? "More" : now.Effort > s.High * w.Hard ? "Less" : "Just right";
            _over.Text = $"{w.Job.Name} {(int)(w.Done * 100)}%";
            _groove.Set(w.Groove);
            Ui.On(_gauge, "in", w.In); Ui.On(_gauge, "off", !w.In);
        }
        else if (g.Hunt is { } hunt)
        {
            var (low, high) = hunt.Band; _band.LeftPart = low / Most; _band.WidthPart = (MathF.Min(high, Most) - low) / Most; _call.Text = hunt.Call;
            _under.Text = hunt.Phase == Stalk.Rest ? "" : $"{hunt.Gap:0} m ahead"; _over.Text = $"{hunt.Prey.Name} {(int)(hunt.Held / hunt.Need * 100)}%"; _groove.Set(hunt.Held / hunt.Need); Ui.On(_gauge, "in", hunt.In); Ui.On(_gauge, "off", !hunt.In);
        }
        else { _under.Text = now.Easing switch { Rider.Bike.Easing.RiderStopped => "Pedals let go", Rider.Bike.Easing.LegsEmpty or Rider.Bike.Easing.LegsBogged => "Lighter for a moment", Rider.Bike.Easing.HeartHigh => "Pulse high, easing", _ => "" }; _over.Text = ""; Ui.On(_gauge, "in", false); Ui.On(_gauge, "off", false); }
        bool asks = g.Work != null || g.Hunt != null; Ui.On(_gauge, "quiet", !asks); Ui.On(_band, "gone", !asks); Ui.On(_groove, "gone", !asks);

        _goalName.Text = p.GoalName; _goal.Text = p.GoalText;
        _far.Text = g.Doing != Doing.Riding || p.Goal == null || p.Riding.Goal == null ? "" : p.Riding.GoalBehind ? "It's behind you: press Down to turn round" : $"{(int)(p.Riding.GoalFar) / 10 * 10} m";

        if (p.Routes.Now is RouteRide.Stage.ToStart or RouteRide.Stage.Waits && p.Routes.Detour == null)
        {
            _goalName.Text = p.Routes.Now == RouteRide.Stage.ToStart ? "Way to the start" : "It waits for you"; _goal.Text = p.Routes.Track!.Route.Name;
            _far.Text = g.Doing != Doing.Riding ? "" : p.Riding.GoalBehind ? "It's behind you: press Down to turn round" : $"{(int)p.Routes.ToGo / 10 * 10} m";
        }
        else if (p.Routes.Now == RouteRide.Stage.On) _far.Text = "";

        var f = g.Fight; var c = g.Chase;
        Ui.On(_body, "gone", f == null);
        Ui.On(_foe, "gone", f == null && g.Doing != Doing.Hunted);
        bool call = false;
        if (f != null)
        {
            _health.Set(f.Health / f.MaxHealth); _spirit.Set(f.Spirit); _food.Text = $"{f.Food} {(f.Food == 1 ? "bite" : "bites")} left"; _style.Text = f.Spirit >= 1 ? "Up: let it out" : Play.StyleHow(f.Style);
            _foeName.Text = f.Foe.Name; _foeSaid.Text = f.CanFinish ? "Sprint to finish it" : f.Foe.Boss ? f.Foe.Says : ""; _foeBar.Set(f.FoeHealth / f.Foe.Health);
            if (p.Time - p.HitAt < 1.1) { call = true; _word.Text = "Yes!"; _callBar.Set(0); }
            else if (p.Time - p.StruckAt < 1.1) { call = true; _word.Text = "Ouch"; _callBar.Set(0); }
            else if (f.Until < Fight.Warned) { call = true; _word.Text = BlowWord(f.Next); _callBar.Set(MathF.Max(0, f.Until) / Fight.Warned); }
            Ui.On(_callBox, "met", p.Time - p.HitAt < 1.1); Ui.On(_callBox, "now", f.Until < Fight.Window || p.Time - p.StruckAt < 1.1);
        }
        else if (g.Doing == Doing.Hunted) { _foeName.Text = "Somebody wants your bags"; _foeSaid.Text = $"{(int)c!.Gap} m behind you"; _foeBar.Set(c.Gap / Chase.Away); }
        Ui.On(_callBox, "shown", call);
        _big.Text = g.Doing == Doing.Down ? $"Easy legs  {(int)g.Down + 1}" : p.Big; Ui.On(_big, "shown", !call && (p.Time < p.BigUntil || g.Doing == Doing.Down));

        Ui.On(_offerBox, "gone", p.Offer == null || p.Menu.Shown || p.Said != null || p.Choices.Length > 0); if (p.Offer != null) _offer.Text = p.Offer;
        Ui.On(_said, "gone", p.Said == null && p.Choices.Length == 0);
        Ui.On(_saidBox, "gone", p.Said == null); Ui.On(_choices, "gone", p.Choices.Length == 0);
        if (p.Said is { } l) { _who.Text = l.Who; _says.Text = l.Says; }
        for (int i = 0; i < _choice.Length; i++)
        {
            Ui.On(_choice[i].Box, "gone", i >= p.Choices.Length); if (i >= p.Choices.Length) continue;
            _choice[i].Way.Text = i == 0 ? "Left" : i == p.Choices.Length - 1 ? "Right" : ""; _choice[i].Text.Text = p.Choices[i].Says;
        }

        var ways = p.Riding.Ways(); bool ahead = g.Doing is Doing.Riding or Doing.Hunted && ways.Length > 1 && p.Riding.ToNext < 45;
        Ui.On(_ways, "shown", ahead && f == null); Ui.On(_ways, "under", p.Routes.Now == RouteRide.Stage.On);
        if (ahead) for (int i = 0; i < _way.Length; i++)
        {
            Ui.On(_way[i].Box, "gone", i >= ways.Length); if (i >= ways.Length) continue;
            _way[i].Turn.Text = i == 0 && ways.Length > 1 ? "Left" : i == ways.Length - 1 ? "Right" : "Ahead"; _way[i].Name.Text = p.Roads.Signs[p.Riding.Beyond(ways[i])]; Ui.On(_way[i].Box, "next", (ways[i].Road, ways[i].Forward) == (p.Riding.Next.Road, p.Riding.Next.Forward));
        }

        _coins.Text = h.Has("coins").ToString("N0"); Ui.On(_loadBox, "gone", h.Load <= 0.5f); Ui.On(_loadBox, "full", h.Load > h.Room * 0.95f); _load.Text = $"{h.Load:0} / {h.Room:0} kg"; _deep.Text = g.Depth > 0 ? $"Wilderness {g.Depth}" : "";
        for (int i = 0; i < _notes.Length; i++)
        {
            int k = p.Notes.Count - 1 - i; bool there = k >= 0 && p.Time - p.Notes[k].At < 7;
            Ui.On(_notes[i], "old", !there); if (!there) continue;
            _notes[i].Text = p.Notes[k].Text; Ui.On(_notes[i], "w1", p.Notes[k].Weight == 1); Ui.On(_notes[i], "w2", p.Notes[k].Weight == 2);
        }
        _effort.Set(now.Effort / Most); int zone = now.Effort < 0.55f ? 0 : now.Effort < 0.76f ? 1 : now.Effort < 0.91f ? 2 : now.Effort < 1.06f ? 3 : now.Effort < 1.21f ? 4 : 5;
        if (zone != _zoneIs) { if (_zoneIs >= 0) Ui.On(_zone, "z" + _zoneIs, false); Ui.On(_zone, "z" + zone, true); _zoneIs = zone; }
        Ui.On(_scroll, "gone", p.Scroll == null || g.Fight != null); if (p.Scroll is { } riddle) _scroll.Text = riddle;
        _map.Frame(); _gains.Frame();
        Tags(eye);
        _page.Frame(); _routes.Frame();
        _met += dt;
    }

    readonly List<(float Far, Spot Spot, Vector2 At)> _seen = [];
    void Tags(in Eye eye)
    {
        _seen.Clear();
        foreach (var (s, at) in _stand) if (Hud.Find(eye, at, out var on, out float far) && far < (s == _play.Goal ? 90 : 26) && on.X > 60 && on.X < Renderer.Width - 60 && on.Y > 0 && _land.Free(at, eye.At) > 0.97f) _seen.Add((far, s, on));
        _seen.Sort((a, b) => a.Far.CompareTo(b.Far));
        for (int i = 0; i < _tags.Length; i++)
        {
            bool there = i < _seen.Count && _play.Game.Fight == null; Ui.On(_tags[i], "gone", !there); if (!there) continue;
            var (_, s, on) = _seen[i];
            _tags[i].Text = s.Kind switch { "talk" or "contract" => s.What, "bank" => "Bank", "patch" => s.Say[0..1].ToUpperInvariant() + s.Say[1..], "foe" => Foes.Of(s.What).Name, _ => s.Say }; _tags[i].Left = on.X / _stage.Scale; _tags[i].Top = on.Y / _stage.Scale; Ui.On(_tags[i], "wanted", s == _play.Goal);
        }
    }
}

/// <summary>Skills, gear, bags and quests on one page (Tab). The ride goes on behind it.</summary>
sealed class PageScreen
{
    readonly Play _play; readonly Screen _on;
    readonly (Label Level, Bar Part)[] _skills = new (Label, Bar)[Levels.Count];
    readonly Label[] _gear = new Label[6], _bag = new Label[12]; readonly Label _quests, _totals, _style;
    double _next;

    public PageScreen(Stage stage, Play play)
    {
        _play = play; _on = stage.Screen(20, "Hud", "Rider"); _on.Shown = false;
        var w = Ui.Window(_on, "page", "The rider", out _); var row = Ui.Box(w, "page-row");
        Element Part(string name) { var p = Ui.Box(row, "page-part"); Ui.Text(p, "page-head", name); return p; }
        (Label Name, Label Value) Line(Element to, string name) { var l = Ui.Box(to, "page-line"); return (Ui.Text(l, "", name), Ui.Text(l, "page-value")); }
        var a = Part("Skills");
        for (int i = 0; i < Levels.Count; i++) { _skills[i] = (Line(a, ((Skill)i).ToString()).Value, new("bar-learn")); a.Add(_skills[i].Part); }
        var b = Part("Worn"); _style = Ui.Text(b, "page-text"); for (int i = 0; i < 6; i++) _gear[i] = Line(b, ((Slot)i).ToString()).Value;
        Ui.Text(b, "page-head", "Quests"); _quests = Ui.Text(b, "page-text"); Ui.Text(b, "page-head", "So far"); _totals = Ui.Text(b, "page-text");
        var c = Part("On the bike"); for (int i = 0; i < _bag.Length; i++) _bag[i] = Ui.Text(c, "page-text");
    }

    public void Frame()
    {
        _on.Shown = _play.Sheet;
        if (!_play.Sheet || _play.Time < _next && _play.Time > _next - 1) return;
        _next = _play.Time + 0.5;
        var h = _play.Hero;
        for (int i = 0; i < Levels.Count; i++) { _skills[i].Level.Text = Ui.Number(h[(Skill)i]); _skills[i].Part.Set((float)Levels.Part(h.Points[i])); }
        _style.Text = $"Fighting with {h.Style}: {Play.StyleHow(h.Style)}. Up changes it.";
        for (int i = 0; i < 6; i++) _gear[i].Text = h.Worn[i >= 3 ? 0 : (int)h.Style, i]?.Name ?? "nothing";
        _quests.Text = string.Join("\n", _play.Game.Journal.Running.Select(q => $"{q.Quest.Name}: {q.Step.Short}").DefaultIfEmpty("None running")) + $"\n{h.Quests.Count(q => q.Value < 0)} done";
        _totals.Text = $"{h.Metres / 1000:0.0} km, {h.Climbed:0} m up, {h.Seconds / 3600:0.0} hours, {h.Killed.Values.Sum()} foes, {h.Seals} of 8 seals";
        var bag = h.Bag.Take(_bag.Length).ToArray();
        for (int i = 0; i < _bag.Length; i++) _bag[i].Text = i < bag.Length ? $"{bag[i].Value} {Items.Of(bag[i].Key).Name}" : "";
    }
}
