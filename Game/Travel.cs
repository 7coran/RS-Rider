using Rider.Rules;

namespace Rider.Game;

/// <summary>
/// Who takes the turns. In the adventure the rider does: the way to the goal is shown on the road, the map and the signs, and whoever doesn't steer rides straight on.
/// With auto-travel the game takes them, and everything there pays a little less meanwhile. Trips of several stops always travel by themselves, for the same price. What needs no turns
/// anyway costs nothing: just riding, routes and races, and playing by mouse and keyboard, which has its own share (<see cref="Keyed"/>).
/// </summary>
public sealed partial class Play
{
    /// <summary>Auto-travel is switched on.</summary>
    public bool Travels { get; private set; }
    /// <summary>Told when it is switched on the way, for whoever remembers it.</summary>
    public Action? Travelled;
    /// <summary>The made-up riders of trials and pictures have no hands: they are led, and nobody takes anything from them. Off in the game that is played.</summary>
    public bool Guided = true;
    /// <summary>A trip somebody planned is on. What was picked from "What next?" is ridden to by hand like any other goal.</summary>
    bool Trips => Tour.Goes && !Tour.Quick;
    /// <summary>The game takes the turns now.</summary>
    public bool Follows => Guided || Travels || ByKeys && (!Unguided || Wish != null || Tour.Goes) || JustRiding || Trips || Jump.Away || Routes.Now != RouteRide.Stage.None;
    /// <summary>And that costs a share of what is earned.</summary>
    public bool Costs => !Guided && (Travels || Trips || Jump.Away) && !ByKeys && !JustRiding && Routes.Now == RouteRide.Stage.None;
    public static string Less => $"{(1 - Rider.Rules.Adventure.Led) * 100:0}%";
    public void Travel(bool on, bool say = true)
    {
        if (Travels == on) return; Travels = on; Riding.Missed = 0; Travelled?.Invoke(); if (!say) return;
        Put(on ? $"Auto-travel is on: every turn is taken for you. Experience, coins and rare finds are {Less} less meanwhile; your kilometres and times stay whole." : "Auto-travel is off: you take the turns, and everything pays in full.", Channel.Game, "", 0x0000B0);
    }

    /// <summary>How strongly a lean on the bike, a step or lean on foot, and a key steer: 1 as meant, 0.5 to 2.</summary>
    public float SteerBike = 1, SteerFoot = 1, SteerKeys = 1;
    /// <summary>The one place where they count, right after the legs were heard.</summary>
    void Leads1()
    {
        float strong = ByKeys ? 1 : Now.OnFoot ? SteerFoot : SteerBike; if (strong != 1) Now = Now with { Steer = Math.Clamp(Now.Steer * strong, -1, 1) };
        Jump.Arms(); Swerves();
        // a key is pressed or it isn't: there it is how quickly the rider crosses the road
        Riding.Swing = ByKeys ? SteerKeys : 1; Riding.Own = !Follows; Game.Share = ByKeys ? Keyed : Costs ? Rider.Rules.Adventure.Led : 1;
    }

    /// <summary>Which way to steer for the goal, for somebody who takes the turns.</summary>
    string Best(string how)
    {
        var r = Riding; if (Unguided || !r.Own || r.Goal == null || Goal == null || Speed < 0.5f) return "";
        if (r.GoalBehind) return ByKeys ? "It lies behind you. Down turns round" : $"It lies behind you. Stop and hold a {(Now.OnFoot ? "step to one side" : Bike.Lean != null ? "lean" : "turn")} to turn round";
        if (r.ToNext > r.Within || r.Best is not { } best || (best.Road, best.Forward) == (r.Next.Road, r.Next.Forward)) return "";
        if (r.Missed >= 3) return $"Rather not steer? V: auto-travel, {Less} less";
        var ways = r.Ways(); int to = Array.FindIndex(ways, w => (w.Road, w.Forward) == (best.Road, best.Forward)), at = Array.FindIndex(ways, w => (w.Road, w.Forward) == (r.Next.Road, r.Next.Forward));
        return $"{how.Replace(" aside", "").Replace("Press A or D", to < at ? "Press A" : "Press D").Replace("Step or lean", "Step")} {(to < at ? "left" : "right")}: {r.Sign(best)}";
    }
}
