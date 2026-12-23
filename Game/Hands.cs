using System.Numerics;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Playing with mouse and keyboard, and being led. The game is made for the legs: without them everything can still be done, by a click as in RuneScape, but
/// time in the game's world runs slowly, and a little faster with every level, until somebody who has finished every skill is as quick as on the bike.
/// </summary>
public sealed partial class Play
{
    /// <summary>Nobody pedals: mouse and keyboard only.</summary>
    public bool ByKeys;
    /// <summary>How fast things go without legs: a fifth at the start, slow for a long time, whole at level 99 in everything.</summary>
    public static float Slowly(int total) { float t = Math.Clamp((total - Beginner) / (float)(Levels.Most * Levels.Count - Beginner), 0, 1); return 0.2f + 0.8f * t * t; }
    const int Beginner = Levels.Count + 9;
    /// <summary>How fast the game's world runs, 1 for whoever pedals or jogs. Roads, work and fights all slow down together, so nothing gets harder.</summary>
    public float Quick => ByKeys ? Slowly(Hero.Total) : 1;

    /// <summary>What legs that nobody moves do by themselves: they ride where a click sent them, and work and fight as asked. 0 when there is nothing to do.</summary>
    public (float Effort, int From, int To) Unmoved()
    {
        var n = Asked(0.8f * Quick);
        // work, a hunt and a workout go by themselves; what a foe does has to be answered by hand, but for what only legs can do
        if (n.Blow && (n.Steer != 0 || Game.Fight!.Next is Blow.Ease or Blow.Break)) n = Styled(Game.Fight!, Game.Grade.Asks, false);
        if (Game.Fight is { CanFinish: true } && !n.Blow) n = Styled(Game.Fight, Game.Grade.Asks, false);
        if (n.Must) return (Game.Doing == Doing.Down ? 0.3f : n.Aim, n.Cadence, n.Cadence);
        return JustRiding || Wish != null || Tour.Goes || Routes.Now != RouteRide.Stage.None ? (0.8f, 0, 0) : (0, 0, 0);
    }

    /// <summary>Somebody goes on another way: it is said once in the chat, and large when the game changed it by itself.</summary>
    public void Swap(Mode to, bool alone)
    {
        Put(to switch { Mode.Bike => "You ride with your legs now. The world runs at its whole pace.", Mode.Foot => "On foot, once the camera sees you.", _ => $"You ride by keyboard now, at {Slowly(Hero.Total) * 100:0}% of the pace. Pedal and the bike takes over." }, Channel.Game, "", 0x0000B0);
        if (alone && Game.Fight == null) Shout(to == Mode.Bike ? "By bike" : "By keyboard", 1.5f); if (to == Mode.Keys) _toldSlow = true;
    }

    /// <summary>What was clicked on is done on arrival, not only ridden to.</summary>
    bool _does, _toldSlow; double _steered = -100, _behind;
    /// <summary>To be led to a place, and to begin there with what it is for.</summary>
    public void Do(Spot at) { if (Tour.Held && at == Goal) { Tour.GoOn(); return; } if (Tour.Goes && at == Goal) return; if (Here == at && Offer != null) { Use(); return; } Lead(at); _does = Wish == at; if (Game.Doing is Doing.Working or Doing.Hunting) { _left = Here; Game.Leave(); } }

    /// <summary>Whoever is led need not touch anything: the bike turns round by itself when the goal lies behind, and what they were led to begins when they are there.</summary>
    void Led(float dt)
    {
        if (ByKeys && !_toldSlow) { _toldSlow = true; Put($"Without legs the world goes at {Quick * 100:0}% of its pace. Click on anything and you ride there and do it. Every level makes it quicker, a bike makes it whole at once.", Channel.Game, "", 0x0000B0); }
        if (MathF.Abs(Now.Steer) > 0.5f) _steered = Time;
        if (Game.Doing != Doing.Riding) { _behind = 0; return; }
        // a hand that took another way knows why; it isn't turned back for a while
        bool turns = Routes.Now == RouteRide.Stage.None && Speed > 0.5f && Riding.GoalBehind && (Wish != null || Time - _steered > 20) && Choices.Length == 0;
        _behind = turns ? _behind + dt : 0; if (_behind > (Wish != null ? 1 : 4)) { _behind = 0; Riding.Around(); }
        if (Wish is not { } to) { _does = false; return; }
        if (JustRiding) { if (Vector3.Distance(to.At, Riding.At) < MathF.Max(7, to.Reach)) Lead((Spot?)null); return; }
        if (to.Kind == "place") { if (Vector3.Distance(to.At, Riding.At) < 7) { Lead((Spot?)null); } return; }
        if (Here != to || !_does && Tour.Goes) return;
        // whoever was only led there decides for themselves; the wish goes once they have. A bank has just one thing to decide, and without legs the ride ends here instead of circling
        bool counter = to.Kind is "bank" or "exchange"; if (!_does && !counter) { if (ByKeys) Lead((Spot?)null); return; }
        Lead((Spot?)null); Goal = to;
        if (counter) { Speed = MathF.Min(Speed, 1); Opens?.Invoke(to.Kind); } else if (Offer != null && !_detour) { _again = null; if (_back is { } b && b.At == to) { _back = null; if (b.Job is { } j && Game.Begin(j)) { Bench = to; Shout(j.Name, 1.5f); return; } } Use(); } else Put(Refuses(to));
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
