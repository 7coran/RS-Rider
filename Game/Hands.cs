using System.Numerics;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Playing with mouse and keyboard, and being led. The game is made for the legs: without them everything can still be done, by a click as in RuneScape, about
/// as fast as on a bike, and faster while Shift is held. In return it all pays a share of what legs earn.
/// </summary>
public sealed partial class Play
{
    /// <summary>Nobody pedals: mouse and keyboard only.</summary>
    public bool ByKeys;
    /// <summary>Shift is held, or Space: the keys run.</summary>
    public bool Runs;
    /// <summary>The effort of an ordinary walk or jog, 5.5 and 8.5 kilometres an hour before the camera: the keys go as fast as that.</summary>
    const float Strolls = 0.65f;
    /// <summary>What mouse and keyboard earn of the experience, coins and rare finds that legs get.</summary>
    public const float Keyed = 0.5f;
    /// <summary>How far the keys get in the time that a ride takes, for telling how long something lasts. 1 for legs.</summary>
    public float Quick => ByKeys ? 0.57f : 1;
    /// <summary>How fast the others race against the keys: a walk stays behind them all, and Shift held to the end is about as good as the best.</summary>
    public float Raced => ByKeys ? 0.74f : 1;

    /// <summary>What legs that nobody moves do by themselves: they ride where a click sent them, and work and fight as asked. 0 when there is nothing to do.</summary>
    public (float Effort, int From, int To) Unmoved()
    {
        if (Paused) return (0, 0, 0); var n = Asked(0.8f);
        // work, a hunt and a workout go by themselves; what a foe does has to be answered by hand, but for what only legs can do
        if (n.Blow && (n.Steer != 0 || Game.Fight!.Next is Blow.Ease or Blow.Break)) n = Styled(Game.Fight!, Game.Grade.Asks, false);
        if (Game.Fight is { CanFinish: true } && !n.Blow) n = Styled(Game.Fight, Game.Grade.Asks, false);
        if (n.Must) return (Game.Doing == Doing.Down ? 0.3f : n.Aim, n.Cadence, n.Cadence);
        if (Rambles) return Game.Doing == Doing.Riding && _keys != default ? (Runs ? 1 : Strolls, 0, 0) : (0, 0, 0);
        return JustRiding || Returns || Wish != null || Tour.Goes || Routes.Now != RouteRide.Stage.None ? (0.8f, 0, 0) : (0, 0, 0);
    }

    /// <summary>Somebody goes on another way.</summary>
    public void Swap(Mode to) => Put(to == Mode.Foot ? "On foot with your first steps before the camera." : "By bike. Until the pedals turn, the keys and the mouse move you.", Channel.Game, "", 0x0000B0);

    /// <summary>Standing still, a lean to either side that is held turns the rider round: 0 to 1, how far that is.</summary>
    public float Rounding { get; private set; }
    void TurnsRound(float dt)
    {
        bool may = !Riding.Stray && Company == null && Speed < 0.4f && Game.Doing == Doing.Riding && Choices.Length == 0 && Said == null && !Menu.Shown && !Sheet && Rounding >= 0 && MathF.Abs(Now.Steer) > 0.27f;
        if (!may) { if (MathF.Abs(Now.Steer) < 0.14f || Rounding > 0) Rounding = 0; Riding.Rounds = 0; return; }
        // below 0: done, and the hand has to come back first
        if ((Rounding += dt / 1.2f) >= 1) { Rounding = -1; Riding.Around(); if (Riding.Goal != null && Riding.GoalBehind && Follows) Tour.Hold(); }
        Riding.Rounds = MathF.Max(0, Rounding) * MathF.Sign(Now.Steer);
    }
    /// <summary>The one thing to know about left and right at this moment, or nothing. Whoever has chosen a few roads knows how, and isn't told again.</summary>
    public string Steers
    {
        get
        {
            if (Game.Doing != Doing.Riding || Choices.Length > 0 || Riding.Stray) return ""; bool foot = Now.OnFoot && !ByKeys; string how = ByKeys ? "Press A or D" : foot ? "Step or lean aside" : Bike.Lean != null ? "Lean" : "Steer";
            if (Rounding > 0) return "Hold it to turn round"; if (Riding.Leaving > 0.3f) return "Hold it to turn off. The route waits";
            if (Riding.NoRoad != 0) return $"No road to the {(Riding.NoRoad < 0 ? "left" : "right")}";
            if (Best(how) is { Length: > 0 } best) return best;
            return Speed > 0.5f && Riding.ToNext < Riding.Within && !Riding.Picked && Routes.Now != RouteRide.Stage.On && Hero.Counts.GetValueOrDefault("roads chosen") < 4 && Riding.Forks && !Travels && !Jump.Away ? how + " to choose your road" : "";
        }
    }
    int _corner; bool _chose;
    void Learns() { if (_corner != Riding.Road) { if (_chose && Hero.Counts.GetValueOrDefault("roads chosen") < 4) Hero.Add(Hero.Counts, "roads chosen", 1); _corner = Riding.Road; } _chose = Riding.Picked; }

    /// <summary>What was clicked on is done on arrival, not only ridden to.</summary>
    bool _does, _toldSlow; double _steered = -100, _behind;
    /// <summary>To be led to a place, and to begin there with what it is for.</summary>
    public void Do(Spot at) { if (Tour.Held && at == Goal) { Tour.GoOn(); return; } if (Tour.Goes && at == Goal) return; if (Here == at && Offer != null) { Use(); return; } Lead(at); _does = Wish == at; }

    /// <summary>Whoever is led need not touch anything: the bike turns round by itself when the goal lies behind, and what they were led to begins when they are there.</summary>
    Spot? _reached; double _reachedAt;
    void Led(float dt)
    {
        if (ByKeys && !_toldSlow) { _toldSlow = true; Put($"By keyboard you get about as fast as on a bike, and Shift sprints. Click on anything to go there and do it. Experience, coins and rare finds are {Keyed * 100:0}% of what you get on a bike or on foot.", Channel.Game, "", 0x0000B0); }
        if (MathF.Abs(Now.Steer) > 0.3f || Riding.Picked) _steered = Time; TurnsRound(dt);
        if (Game.Doing != Doing.Riding) { _behind = 0; return; }
        // a hand that took another way knows why; it isn't turned back for a while
        bool turns = !Riding.Stray && Follows && _reached == null && Routes.Now == RouteRide.Stage.None && Speed > 0.5f && Riding.GoalBehind && Time - _steered > (Wish != null ? 6 : 20) && Choices.Length == 0;
        _behind = turns ? _behind + dt : 0; if (_behind > (Wish != null ? 1 : 4)) { _behind = 0; Riding.Around(); }
        if (Wish is not { } to) { _does = false; _reached = null; return; }
        if (JustRiding) { if (Vector3.Distance(to.At, Riding.At) < MathF.Max(7, to.Reach)) Lead((Spot?)null); return; }
        if (to.Kind == "place") { if (Vector3.Distance(to.At, Riding.At) < 7) { Lead((Spot?)null); } return; }
        if (_reached == to && !_does && (Here != to || Time - _reachedAt > 12)) { _reached = null; Lead((Spot?)null); return; }
        if (Here != to || !_does && Tour.Goes) return;
        // whoever was only led there decides for themselves; the wish goes once they have, and with auto-travel, after a halt, when they ride on: it would circle round the place for ever. A bank has just one thing to decide, and without legs the ride ends here instead of circling
        bool counter = to.Kind is "bank" or "exchange"; if (!_does && !counter) { if (ByKeys) Lead((Spot?)null); else if (Travels && _reached != to) (_reached, _reachedAt, _slows) = (to, Time, true); return; }
        Lead((Spot?)null); Goal = to;
        if (counter) { _slows = true; Opens?.Invoke(to.Kind); } else if (Offer != null && !_detour) { _again = null; if (_back is { } b && b.At == to) { _back = null; if (b.Job is { } j && Game.Begin(j)) { Bench = to; Shout(j.Name, 1.5f); return; } } Use(); } else Put(Refuses(to));
    }
    /// <summary>Full bags are ridden to the nearest bank and the work goes on afterwards, all by itself.</summary>
    public bool BanksAlone;
    (Spot At, Job? Job)? _back;
    /// <summary>The way to the bank with bags that hold no more. False for whoever does that themselves, or is on a route.</summary>
    bool ToBank()
    {
        if (Tour.Goes) return true;
        if (!BanksAlone || Bench is not { } bench || Routes.Now != RouteRide.Stage.None) return false;
        if (Roads.Spots.Where(s => s.Kind == "bank").MinBy(s => Vector3.Distance(s.At, Riding.At)) is not { } bank) return false;
        // what was being done a moment ago: the work is still there when its last step is told
        var job = bench.Kind == "job" ? Game.Last : null;
        Lead(bank); _back = (bench, job); Tell("Bags full. Off to the bank, then back", 1);
        return true;
    }
    void BackToWork(Spot bank) { if (_back is not { } b) return; if (Wish != null && Wish.Kind != "bank") { _back = null; return; } Lead(b.At); _does = true; }

    /// <summary>Why nothing begins at a place.</summary>
    string Refuses(Spot s)
    {
        if (s.Kind == "foe") return $"{Foes.Of(s.What).Name} wants to see {Foes.Of(s.What).Needs} seals first.";
        if (s.Kind == "job" && Jobs.List.Where(j => j.Id.StartsWith(s.What)).MinBy(j => j.Level) is { } least) return Hero[least.Skill] < least.Level ? $"You need a {least.Skill} level of {least.Level} for this." : "You don't have what it takes. Literally: something is missing from your bags and the bank.";
        return "Nothing interesting happens.";
    }
}
