using Rider.Bike;
using Rider.Rules;
using SDL;

namespace Rider.Game;

/// <summary>The short games beside a ride (<see cref="SideGames"/>): when one may be offered, and the keys that play them.</summary>
public sealed partial class Play
{
    public SideGames? Side;
    /// <summary>In which rides games are offered at all; as built while somebody only rides.</summary>
    public Func<bool>? SideRides;
    /// <summary>Nothing of the ride wants an answer or lies over it. A game that is being played stands still otherwise.</summary>
    public bool SideFree => (Jump.Plays || (SideRides?.Invoke() ?? (JustRiding || Routes.Outing != null))) && !Jump.Shown && !Testing && !Sheet && !Reading && !Menu.Shown && Choices.Length == 0 && Said == null && Game.Doing == Doing.Riding && !(Card != null && Time < CardUntil);
    /// <summary>And a good moment to ask: somebody rides, no race and no workout wants the legs, and no hand is steering.</summary>
    public bool SideCalm => SideFree && Speed > 0.5f && (Company is { } with ? with.Pack!.Level != Rider.Bike.Pack.Level.Race && !with.Waits && Training.Run is not { Done: false } : !Need.Must && Routes.Race == null) && (Company != null || MathF.Abs(Now.Steer) < 0.2f);

    /// <summary>A frame of the games.</summary>
    /// <param name="free">Nothing else lies on the screen that the play doesn't know of.</param>
    public void SideStep(float dt, bool free) => Side?.Step(dt, free && (Side.Shown ? SideFree : SideCalm));

    bool _sideHeld;
    /// <summary>The arrows and the two buttons of a presentation clicker (Page Up, Page Down) steer, and play while there is something to play; A and D always steer.</summary>
    /// <param name="left">How much the keys steer to each side; put to what is left of it.</param>
    public void SideKeys(Func<SDL_Scancode, bool> hit, Func<SDL_Scancode, bool> down, ref float left, ref float right)
    {
        const SDL_Scancode L1 = SDL_Scancode.SDL_SCANCODE_LEFT, L2 = SDL_Scancode.SDL_SCANCODE_PAGEUP, R1 = SDL_Scancode.SDL_SCANCODE_RIGHT, R2 = SDL_Scancode.SDL_SCANCODE_PAGEDOWN;
        if (Jump.Keyed(hit)) _sideHeld = true; else if (Side?.Listens == true) { if (hit(L1) || hit(L2)) _sideHeld |= Side.Press(Press.Left); if (hit(R1) || hit(R2)) _sideHeld |= Side.Press(Press.Right); }
        // the press that shut a game steers nowhere until it is let go
        if (!down(L1) && !down(L2) && !down(R1) && !down(R2)) _sideHeld = false; if (!_sideHeld) return;
        left = down(SDL_Scancode.SDL_SCANCODE_A) ? 1 : 0; right = down(SDL_Scancode.SDL_SCANCODE_D) ? 1 : 0;
    }
}

/// <summary>Makes the games for a ride in the window and keeps their time.</summary>
sealed class SideExtra : Extra
{
    double _ride;
    protected override void Opened()
    {
        var w = S.Wants; S.Play.Side = new((ulong)DateTime.Now.Ticks, n => w.SideBest.GetValueOrDefault(n), (n, s) => { w.SideBest[n] = s; S.Remember(); }); _ride = S.Play.RidesSince;
        Offered(S.Play, S.Play.Side);
    }
    /// <summary>What others keep and is offered here as well.</summary>
    public static void Offered(Play play, SideGames to) => to.Guests.Add(new("A chess puzzle", "The board opens beside the road.", "gear_helm_melee_4", () => play.Chess.StartPuzzles(), () => play.Chess.Wanted));
    public override void Frame(float dt)
    {
        if (S.Play.Side is not { } side || !S.Rides) return; (side.Offers, side.Levers) = (S.Wants.SideGames, S.Wants.SideLevers);
        if (_ride != S.Play.RidesSince) { _ride = S.Play.RidesSince; side.Anew(); }
        S.Play.SideStep(dt, S.Screen.Pane == Old.Pane.None && !S.Foot.Asks);
    }
}
