using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Body;
using Rider.Body.Eyes;
using Rider.Body.Gait;
using Rider.Body.Sim;

namespace Rider.Game;
using FootFeel = Rider.Body.Gait.Feel;

/// <summary>
/// What stands behind the page where the settings are tried: the player's own bike, camera or keys when they are there, otherwise somebody made up who does everything once, round and round.
/// The made-up ones have a bike link and a jogger of their own, so nothing they do moves the hero or earns anything; the settings they go by are the player's.
/// </summary>
sealed class Bench
{
    public enum With : byte { Bike, Feet, Keys }
    readonly BikeSettings _set; readonly RiderProfile _who; readonly BikeLink _link; readonly Jogger _feet; readonly MadeUp _body = new(5) { Middle = new(320, 262) };
    readonly double _mine; double _t; float _x; string _does = "";
    /// <summary>The length of the made-up person's round, in seconds.</summary>
    public const double Round = 55;

    public Bench(BikeSettings mine, RiderProfile who)
    {
        (_who, _set) = (who, new() { VirtualGears = mine.VirtualGears }); _link = new(who, _set) { Pretend = SimRider.Tour() };
        // their own easy jog and walk first, as the setup measures them
        _feet = new(new() { Feel = new() { Follows = false } }); double t = 0; float Easy(double secs) { for (double to = t + secs; t < to; t += 1 / 30.0) _feet.See(true, _body.Step(t, 1 / 30f), t); return _feet.Working; }
        (_body.Rate, _body.Lift, _body.Bounce) = (104, 0.22f, 0.03f); float walk = Easy(8), low = _feet.Lifting; (_body.Rate, _body.Lift, _body.Bounce) = (152, 0.3f, 0.25f); float jog = Easy(8);
        _feet.Who = new() { Chat = jog, Rate = 152, Lift = _feet.Lifting, Other = new(walk, 0, 104, low, 0, false) }; _mine = t;
    }

    /// <summary>What the page shows of whoever is tried.</summary>
    public BikeNow Now { get; private set; }
    /// <summary>The stick figure, for whoever is on foot.</summary>
    public Shown Shown { get; private set; }
    public float Pace { get; private set; }
    /// <summary>The player themself, not somebody made up.</summary>
    public bool Real { get; private set; }
    /// <summary>What the made-up one does just now.</summary>
    public string Does => Real ? "This is you" : _does;
    /// <summary>The slope that is asked for, and how far to the side the steering has brought them, -1 to 1.</summary>
    public float Slope { get; private set; }
    public float Across => _x;

    /// <summary>One picture on.</summary>
    /// <param name="own">The player's own bike link, and whether the world stands still, so that the hills come from here.</param>
    public void Step(float dt, With with, BikeLink own, bool still, Jogger? feet, FootFeel feel, float strength)
    {
        _t += dt; var o = own.Settings; float steer = 0; double at = _t % Round;
        if (with == With.Bike)
        {
            Slope = MathF.Max(0, MathF.Sin((float)_t * MathF.Tau / 22)) * 0.09f; var road = BikeAsk.Road(Slope, at > 33 ? Surface.Mud : Surface.Paved);
            Real = own.Pretend == null && own.Devices.Any(d => d.Stage == DeviceStage.Ready && (d.Can & Parts.Power) != 0);
            if (Real) { if (still) own.Ask(road); Now = own.Now; }
            else
            {
                (_set.HillFeel, _set.SteepestFelt, _set.GroundFeel, _set.HillPace, _set.Evens, _set.VirtualGears, _set.Holds, _set.MostWatts) = (o.HillFeel, o.SteepestFelt, o.GroundFeel, o.HillPace, o.Evens, o.VirtualGears, o.Holds, o.MostWatts);
                _link.Felt(); _link.Ask(road); _link.Pump(_t); Now = _link.Now; _does = Now.Effort < 0.05f ? "rests" : Now.Push > 1.4f ? "sprints" : Now.Push > 1.05f ? "pushes hard" : Now.Push > 0.75f ? "rides steadily" : "rides easily"; if (Slope > 0.02f) _does += ", uphill"; else if (at > 33) _does += ", in mud";
            }
            steer = Now.Steer;
        }
        else if (with == With.Feet)
        {
            if (Real = feet is { Watching: true }) (Now, Shown, Pace) = (From(feet!.Step(0)), feet.Shown, feet.Pace);
            else
            {
                float aside = 0, over = 0; (_body.Rate, _body.Lift, _body.Bounce, _body.Feet, _body.Knees, _does) = at switch
                {
                    < 9 => (104, 0.22f, 0.03f, 0.8f, 0.8f, "walks"), < 22 => (152, 0.3f, 0.25f, 0.8f, 0.8f, "jogs"), < 27 => (182, 0.22f, 0.16f, 0.8f, 0.8f, "takes quick steps"), < 32 => (150, 0.72f, 0.2f, 0.8f, 0.8f, "lifts the knees"),
                    < 36 => (152, 0.3f, 0.25f, 0.8f, 0.8f, "steps to the right"), < 40 => (152, 0.3f, 0.25f, 0.8f, 0.8f, "comes back"), < 44 => (152, 0.3f, 0.25f, 0.8f, 0.8f, "leans to the left"), < 48 => (152, 0.3f, 0.25f, 0.8f, 0.8f, "lifts the right arm"), _ => (0f, 0.3f, 0.1f, 0.8f, 0.8f, "stands and sways"),
                };
                if (at is >= 32 and < 36) aside = 0.35f; if (at is >= 40 and < 44) over = -0.45f; _body.Hands = at is >= 45 and < 48 ? MadeUp.Arms.RightOut : MadeUp.Arms.Swing; if (at >= 48) aside = 0.05f * MathF.Sin((float)at * 4);
                _body.Aside += Math.Clamp(aside - _body.Aside, -dt, dt); _body.Over += Math.Clamp(over - _body.Over, -dt * 1.2f, dt * 1.2f);
                if (_feet.Feel != feel) _feet.Feel = feel; if (at < dt && _feet.Walks != true || at is >= 9 and < 32 && !feel.Follows && _feet.Walks) _feet.Swap();
                _feet.Pretend(_body.Step(_mine + _t, Math.Min(dt, 0.1f)), 640, 480); (Now, Shown, Pace) = (From(_feet.Step(0)), _feet.Shown, _feet.Pace);
            }
            steer = Now.Steer;
        }
        else
        {
            Real = MathF.Abs(own.Now.Steer) > 0.1f && own.Lean == null && own.Body == null; steer = Real ? own.Now.Steer : at % 11 is < 2 ? -1 : at % 11 is > 5 and < 7 ? 1 : 0; _does = steer < 0 ? "holds A" : steer > 0 ? "holds D" : "lets go"; Now = own.Now with { Steer = steer };
        }
        _x = Math.Clamp(_x + Math.Clamp(steer * strength, -1, 1) * dt * 0.35f, -1, 1); if (MathF.Abs(steer) < 0.05f) _x *= MathF.Exp(-dt / 0.8f);
    }
    BikeNow From(in BodyNow b) => new() { OnFoot = true, Walks = b.Walks, Effort = b.Effort, Push = b.Effort, Cadence = b.Cadence, Knees = b.Knees, Steer = b.Steer, Ftp = _who.FtpInUse };
}
