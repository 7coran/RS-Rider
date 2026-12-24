using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Standing still on purpose, and what else a voice may ask of the ride. A game that moves by pedalling has always stood still when the legs did, but foes went on, and the pedals stayed heavy.
/// Here the wheels are braked, the pedals go light, and then the whole world waits: no foe, no work, no clock of a quest. It goes on when asked, or when somebody who had rested pedals again.
/// </summary>
public sealed partial class Play
{
    /// <summary>The rider asked for a stop: the bike brakes, and once it stands nothing in the world goes on.</summary>
    public bool Paused { get; private set; } float _rested, _turning;
    /// <summary>A press that somebody wants before everybody else: an answer to what was just asked, Enter while all stands still.</summary>
    public Func<Press, bool>? First;

    public void Pause() { if (Paused) return; (Paused, _rested, _turning) = (true, 0, 0); Bike.Stop(); }
    public void Continue() { if (!Paused) return; Paused = false; Bike.Resume(); }

    /// <summary>One step of standing still. False while the bike still rolls out, and when it goes on.</summary>
    bool Stands1(float dt)
    {
        // whoever is in a fight or at work doesn't roll: there the world stops at once
        if (Speed > 0 && Game.Doing == Doing.Riding) return false;
        Halt(); Now = Bike.Now; Leads1(); Presses(); if (!Paused) return false;
        Bike.Ask(BikeAsk.Road(0)); Routes.Rest(dt);
        // legs that only spin out don't end it; legs that had a rest and turn again do
        _rested = Now.Pedalling ? _rested >= 1 ? 1 : 0 : _rested + dt; _turning = _rested >= 1 && Now.Pedalling ? _turning + dt : 0;
        if (_turning > 1.5f) Continue(); return Paused;
    }

    // ---- steering for a moment

    int _aside; double _asideUntil; bool _dodges;
    /// <summary>Steers to one side for about a second, as a hand would. When a blow is on its way that is dodged by moving over, it stays there until the blow has landed: that is when it counts.</summary>
    public void Swerve(int side) { _dodges = Game.Fight is { Next: Blow.SweepLeft or Blow.SweepRight, Until: < Fight.Warned }; (_aside, _asideUntil) = (side, Time + (_dodges ? 6 : 0.8)); if (_dodges) _met = Game.Fight!.Met + Game.Fight.Missed; } int _met;
    /// <summary>What was asked for by voice counts like a hand, unless a hand does something else.</summary>
    void Swerves()
    {
        if (_aside == 0) return;
        if (_dodges && !(Game.Fight is { } f && f.Met + f.Missed == _met) || Time > _asideUntil) { _aside = 0; return; }
        if (MathF.Abs(Now.Steer) < 0.3f) Now = Now with { Steer = _aside };
    }

    // ---- single wishes

    /// <summary>Turns round, as the button does. A trip that led the other way waits.</summary>
    public void Round() { if (Game.Doing == Doing.Working) return; if (Riding.Stray) { EyeYaw = MathF.IEEERemainder(EyeYaw + MathF.PI, MathF.Tau); _turnedAt = Time; return; } Riding.Around(); if (!JustRiding && Riding.Goal != null && Riding.GoalBehind && Follows) Tour.Hold(); }
    /// <summary>The nearest bank by road.</summary>
    public Spot? Bank => Nearest("bank", "");
    /// <summary>Away from the work or the hunt, or off the route, which waits.</summary>
    public void Away() { if (Game.Doing is Doing.Working or Doing.Hunting) { _left = Here; Game.Leave(); } else Routes.Leave(); }
}

public sealed partial class RouteRide
{
    /// <summary>The rider stands still on purpose. As with a lost signal a moment is forgiven, and more is a rest that no clock can count; in a race the others ride on.</summary>
    public void Rest(float dt)
    {
        if (_going) { Race!.Step(dt, Metres, 0, _play.Riding.Across, _play.Raced); Clock += dt; }
        else if (Now == Stage.On && (_lost += dt) > 10 && Clean) (Clean, Why) = (false, "A rest of more than ten seconds");
    }
}
