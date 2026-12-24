using Rider.Bike;
using Rider.Body;
using Rider.Rules;
using Legs = Rider.Rules.Legs;

namespace Rider.Game;

/// <summary>
/// What the legs are wanted to do right now, whatever it is for: work, a blow, a hunt, a workout, a stretch of a route. The bar on the screen, the pedals of a trainer
/// and legs that nobody moves (<see cref="Play.Unmoved"/>) all read this one answer, so they never say different things. Efforts are what the rider really does, with the
/// game's difficulty already in them.
/// </summary>
public readonly record struct Need
{
    /// <summary>Above this <see cref="High"/> means that more is never wrong.</summary>
    public const float Open = 2;
    public float Low { get; init; } public float High { get; init; }
    /// <summary>Turns of the pedals a minute, 0 when they don't matter.</summary>
    public int From { get; init; } public int To { get; init; }
    public Legs Legs { get; init; }
    /// <summary>Three words at most, and what it is for.</summary>
    public string Call { get; init; } public string For { get; init; }
    /// <summary>Said in place of the usual verdict, by whoever knows better what it means.</summary>
    public string? Says { get; init; }
    /// <summary>False while somebody only rides along: then the band is a kind suggestion.</summary>
    public bool Must { get; init; }
    /// <summary>A blow on its way: it is called out larger than anything else, and redder when it is <see cref="Soon"/>.</summary>
    public bool Blow { get; init; } public bool Soon { get; init; }
    /// <summary>Seconds left of this, and how much of it that is; 0 when nobody knows.</summary>
    public float Left { get; init; } public float Share { get; init; }
    /// <summary>How far whatever it is for has come, 0 to 1; below 0 there is nothing to show.</summary>
    public float Done { get; init; }
    /// <summary>Steering is asked for, not legs: -1 left, 1 right.</summary>
    public int Steer { get; init; }

    /// <summary>The effort in the middle of it, for a trainer to make the natural one.</summary>
    public float Aim => High >= Open ? Low * 1.07f : (Low + High) / 2;
    public int Cadence => To > 0 ? Legs == Legs.Heavy ? To - 7 : Legs == Legs.Quick ? From + 6 : (From + To) / 2 : 0;

    /// <summary>-1 too little, 0 right, 1 too much.</summary>
    public int Push(in BikeNow n) { float rough = new Pedal(0, 0, OnFoot: n.OnFoot, Walks: n.Walks).Rough; return n.Effort < Low - rough ? -1 : High < Open && n.Effort > High + rough ? 1 : 0; }
    /// <summary>-1: legs too slow (or feet, or knees too low), 1: too fast.</summary>
    public int Turn(in BikeNow n) => To == 0 ? 0 : !n.OnFoot ? n.Cadence < From ? -1 : n.Cadence > To ? 1 : 0 : Legs switch { Legs.Heavy => n.Knees >= Ride.HighKnees ? 0 : -1, Legs.Quick => n.Cadence >= Ride.QuickStrides ? 0 : -1, _ => 0 };
    public bool Right(in BikeNow n) => Push(n) == 0 && Turn(n) == 0;

    /// <summary>The one thing to change, in a few words.</summary>
    public string Verdict(in BikeNow n)
    {
        if (Says != null) return Says;
        if (!Must) return n.Effort < 0.05f ? "" : n.Effort < Low ? "An easy pace" : n.Effort <= High ? "A pace for all day" : n.Effort < 1 ? "A good push" : "That's hard";
        if (Steer != 0) return n.OnFoot ? "Move over" : "Steer";
        int push = Push(n), turn = Turn(n);
        // whoever has the power but not the legs, or can't find the power at these legs, is in the wrong gear
        if (!n.OnFoot && n.Shift != 0 && (push != 0 || turn != 0)) return n.Shift < 0 ? "Shift to an easier gear" : "Shift to a harder gear";
        if (push < 0) return High <= 0.45f ? "" : Low - n.Effort > 0.12f ? "Push harder" : "A bit more";
        if (push > 0) return High <= 0.45f ? "Let go!" : n.Effort - High > 0.12f ? "Ease off" : "A bit less";
        if (turn != 0) return n.OnFoot ? Legs == Legs.Heavy ? "Knees higher" : "Quicker feet" : turn < 0 ? "Turn faster" : "Turn slower, big gear";
        return "Just right";
    }
    /// <summary>The band in watts, or in per cent on foot where nobody counts watts.</summary>
    public string Band(bool foot, float ftp)
    {
        string One(float e) => foot ? $"{e * 100:0}" : $"{MathF.Round(e * ftp):0}"; string unit = foot ? "%" : " W";
        return High >= Open ? $"{One(Low)}{unit} or more" : Low <= 0.01f ? $"under {One(High)}{unit}" : $"{One(Low)} to {One(High)}{unit}";
    }
}

public sealed partial class Play
{
    /// <summary>What is wanted at this moment, worked out once a step.</summary>
    public Need Need { get; private set; }

    /// <param name="ahead">Seconds from now: pedals need a moment to get heavier, so they are told early.</param>
    public Need Asked(float ahead = 0)
    {
        float k = Game.Grade.Asks; bool foot = Now.OnFoot;
        Need Of(in Stretch s, float left = 0, float whole = 0) => new() { Low = s.Low * k, High = s.High >= Need.Open ? s.High : s.High * k, From = s.From, To = s.To, Legs = s.Legs, Call = foot ? s.CallOnFoot : s.Call, For = "", Must = true, Left = left, Share = whole > 0 ? left / whole : 0, Done = -1 };
        if (Game.Doing == Doing.Down) return new() { High = 0.5f, Call = "Easy legs", For = "You get up again", Must = true, Left = Game.Down, Share = Game.Down / 20, Done = -1 };
        if (Game.Work is { } w)
        {
            double t = (w.Time + ahead) % w.Way.Seconds; var s = w.Way.Round[^1]; float left = 0;
            foreach (var q in w.Way.Round) { if (t < q.Seconds) { (s, left) = (q, (float)(q.Seconds - t)); break; } t -= q.Seconds; }
            return Of(s, left, s.Seconds) with { For = $"{w.Job.Name} {(int)(w.Done * 100)}%", Done = w.Groove / w.Most };
        }
        if (Game.Hunt is { } h) return new() { Low = h.Band.Low * k, High = h.Phase == Stalk.Sprint ? 9 : h.Band.High * k, Call = h.Call, For = h.Phase == Stalk.Rest ? h.Prey.Name : $"{h.Prey.Name}, {h.Gap:0} m ahead", Must = true, Done = h.Held / h.Need };
        if (Game.Fight is { } f)
        {
            float until = f.Until - ahead;
            if (until < Fight.Warned)
            {
                bool soon = until < Fight.Window; string call = Fight.Call(f.Next, foot);
                if (Fight.Test(f.Next) is var (ask, within))
                {
                    float rest = within - (Fight.Warned - f.Until), needs = f.Next == Blow.Break ? f.Grab : ask.Seconds;
                    return Of(ask, MathF.Max(0, rest), within) with { For = f.Foe.Own == f.Next ? f.Foe.Cry : "It has hold of you", Blow = true, Soon = rest < needs - f.Stood + 1.5f, Done = f.Stood / needs };
                }
                var blow = Styled(f, k, foot) with { Call = call, Blow = true, Soon = soon, Left = MathF.Max(0, until), Share = MathF.Max(0, until) / Fight.Warned, For = "" };
                if (f.Next != Blow.Ease) return blow with { Steer = f.Next == Blow.SweepLeft ? 1 : -1 };
                // the power that is told is a few seconds' own, so letting go has to begin a little before the blow
                // until then the legs go on, and the words say so
                return until < Fight.Window + 0.8f ? blow with { Low = 0, High = Ride.Eased, From = 0, To = 0, Legs = Legs.Any } : blow with { Call = foot ? "Get ready to stand" : "Get ready to stop" };
            }
            if (f.CanFinish) return new() { Low = 1.3f * k, High = 9, Call = foot ? "Run! Finish it" : "Sprint! Finish it", For = "Twice the loot", Must = true, Done = -1 };
            return Styled(f, k, foot);
        }
        if (Game.Doing == Doing.Hunted && Game.Chase is { } c) return new() { Low = c.Against * k, High = 9, Call = "Get away", For = $"{(int)c.Gap} m behind you", Must = true, Done = c.Gap / Chase.Away };
        if (Training.Run is { Done: false } run)
        {
            float want = run.Target, room = MathF.Max(0.07f, want * 0.08f); var b = run.Block;
            return new() { Low = b.Free ? 0.96f : MathF.Max(0, want - room), High = b.Free ? 9 : want + room, From = b.Cadence > 0 ? (int)b.Cadence - 6 : 0, To = b.Cadence > 0 ? (int)b.Cadence + 6 : 0, Legs = b.Cadence > 0 ? Legs.Even : Legs.Any, Must = !run.Waiting, Call = run.Waiting ? "It goes on when you do" : b.Free ? "As hard as you like" : "Hold it", For = $"{run.Workout.Name} {run.Index + 1} of {run.Workout.Blocks.Count}", Left = run.Left, Share = run.Left / MathF.Max(1, b.Seconds), Done = -1 };
        }
        if (Routes.Now == RouteRide.Stage.On && Routes.Asking >= 0)
        {
            var (part, _, end) = Routes.Track!.Asks[Routes.Asking]; string far = $"{(int)MathF.Max(0, end - Routes.Metres)} m";
            Need Part(float low, float high, int from, int to, Legs legs, string call) => new() { Low = low, High = high, From = from, To = to, Legs = legs, Call = call, For = $"{part.Name}, {far}", Must = true, Done = Routes.AskGoes };
            if (part.What == Lies.Sprint) return Part(1.05f, 9, 0, 0, Legs.Any, "Sprint!"); if (part.What == Lies.Spin) return Part(0.4f, 9, 92, 140, Legs.Quick, foot ? "Quick light feet" : "Light gear, spin"); if (part.What == Lies.Grind) return Part(0.65f, 9, 30, 72, Legs.Heavy, foot ? "High knees" : "Big gear, grind"); if (part.What == Lies.Steady) return Part(0.62f, 0.82f, 0, 0, Legs.Any, "Even, no surges");
        }
        if (Company is { } with && Game.Doing == Doing.Riding) return with.Told(Now);
        if (Routes is { Now: RouteRide.Stage.On, Race: { } race } && Game.Doing == Doing.Riding)
        {
            // what wins it is what gold asks for over this time; the last stretch is all that is left
            float left = Routes.Track!.Length - Routes.Metres, hold = Routes.Hold; string place = $"{Race.Ordinal(race.Place)} of {race.Field.Length + 1}"; var next = race.Field.Where(r => r.Done == null && r.Metres > Routes.Metres).MinBy(r => r.Metres);
            if (left < 200) return new() { Low = hold * 1.15f, High = 9, Call = foot ? "Run for the line!" : "Sprint for the line!", For = place, Must = true, Done = -1 };
            return new() { Low = hold * 0.93f, High = hold * 1.06f, Call = place, For = next == null ? "Nobody ahead" : $"{next.Who.Name} {MathF.Max(1, next.Metres - Routes.Metres):0} m ahead", Must = true, Done = -1 };
        }
        return new() { Low = 0.55f, High = 0.76f, Call = "", For = "", Done = -1 };
    }
    /// <summary>What a way of fighting wants between two blows.</summary>
    static Need Styled(Fight f, float k, bool foot)
    {
        string call = f.Style switch { Style.Melee => foot ? "Hard, knees up" : "Push hard", Style.Ranged => foot ? "Quick feet" : "Spin fast", _ => "Hold it steady" };
        float mid = Math.Clamp(f.Mean, 0.6f, 1.05f) * k, room = foot ? 0.1f : 0.07f;
        return f.Style switch
        {
            Style.Melee => new() { Low = 0.9f * k, High = 9, Call = call, For = "", Must = true, Done = -1 },
            Style.Ranged => new() { Low = 0.55f * k, High = 9, From = 98, To = 140, Legs = Legs.Quick, Call = call, For = "", Must = true, Done = -1 },
            _ => new() { Low = mid * (1 - room), High = mid * (1 + room), Call = call, For = "", Must = true, Done = -1 },
        };
    }

    /// <summary>What the pedals should feel like: the road's own hill, or a hill on which what is wanted comes by itself. Each kind of work, each blow and each style so has a feel of its own.</summary>
    BikeAsk Ask()
    {
        if (Game.Doing == Doing.Down) return BikeAsk.Road(-0.01f);
        if (Game.Work == null && Game.Fight == null && Game.Hunt == null && Game.Doing != Doing.Hunted) return Routes.Feels(Roads.Wild(Riding.At) ? Surface.Dirt : Surface.Paved, 0, Hero.Felt / Bike.Rider.Mass);
        // a trainer takes a good second to get heavier, and tells what legs do a little late
        var n = Asked(1.2f + MathF.Min(1, Now.Delay));
        if (n.High <= 0.45f) return BikeAsk.Exactly(-0.01f);
        if (Game.Work != null && Bike.Settings.Holds) return BikeAsk.Fixed(n.Aim);
        return BikeAsk.Work(n.Aim, n.Cadence, n.Legs == Legs.Heavy ? 0.045f : n.Legs == Legs.Quick ? 0 : n.Aim * 0.03f - 0.012f);
    }
}
