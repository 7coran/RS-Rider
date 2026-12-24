using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Legs without a trainer. On the keyboard the cadence follows what the work asks for, since keys have none.</summary>
public sealed class KeyLegs : IPedals
{
    public bool More, Less, Sprint, Coast; public float Effort; public int From, To;
    /// <summary>What they do when no key is held (<see cref="Play.Unmoved"/>). A key takes over for a few seconds.</summary>
    public float Alone;
    float _now, _pace, _turn, _held, _spent;
    /// <summary>Slower still, once there is no effort left to take away: then the hands help.</summary>
    public float Brake => Less && Effort <= 0 ? 0.5f : 0;
    /// <summary>Takes over from real legs in the middle of a ride, at the pace they had.</summary>
    public void Take(float effort, float cadence) { Effort = _now = effort < 0.1f ? 0 : MathF.Min(effort, 1); (_turn, _held, _pace) = (cadence, 0, 0); }
    public void Step(float dt, float ftp, out float watts, out float cadence, out float heart)
    {
        if (More) Effort = MathF.Min(1.3f, MathF.Max(Effort, 0.4f) + 0.35f * dt);
        if (Less) Effort = MathF.Max(0, Effort - 0.5f * dt);
        _held = More || Less ? 4 : _held - dt; if (Alone > 0 && _held <= 0) Effort = 0;
        // a kick is there after four tenths of a second, and legs hold the whole of it for five
        _spent = Sprint && !Coast ? _spent + dt : MathF.Max(0, MathF.Min(_spent, 20) - dt);
        float want = Coast ? 0 : Sprint ? 1.9f - 0.5f * (1 - MathF.Exp(-MathF.Max(0, _spent - 5) / 5)) : Effort > 0 || _held > 0 ? Effort : Alone;
        Course.Settle(ref _now, ref _pace, want, want < _now ? 0.35f : Sprint ? 0.2f : 0.25f, dt); if (want < 0.02f && _now < 0.02f) _now = _pace = 0;
        float spin = To > 0 ? (From + To) / 2f : 70 + 22 * MathF.Min(_now, 1.5f);
        _turn += ((_now == 0 ? 0 : spin) - _turn) * (1 - MathF.Exp(-dt / 0.06f));
        (watts, cadence, heart) = (_now * ftp, _turn, 0);
    }
}

/// <summary>
/// Rides the game by itself, seeing only what a rider sees: the goal, the offer, the call. For tests and pictures.
/// It goes for the quests, then for a list of wishes.
/// </summary>
public sealed class Robot(Play play, KeyLegs legs)
{
    /// <summary>Goes on with a hunt nobody sent it on, for a picture of it.</summary>
    public bool Stays;
    /// <summary>Lets everybody finish what they are saying.</summary>
    public bool Listens;
    /// <summary>"mine 10": the spot's work, and how many pieces; "make": whatever the smithy offers.</summary>
    public readonly Queue<(string What, int Count)> Wishes = [];
    public Action<string> Did = _ => { };
    double _next, _around = -100; string _doing = "";

    /// <summary>Somebody else moves the body, and steers with it.</summary>
    public bool OnFoot; public float Steer { get; private set; }

    public bool Idle => Wishes.Count == 0 && !play.Game.Journal.Leading.Any();

    public void Step()
    {
        var g = play.Game; float steer = 0;
        (legs.From, legs.To) = (0, 0);
        legs.Effort = 0.72f;
        var n = play.Asked(0.8f);
        if (n.Must) { legs.Effort = n.High <= 0.45f ? 0 : g.Doing == Doing.Down ? 0.3f : n.Aim; if (n.Cadence > 0) (legs.From, legs.To) = (n.Cadence, n.Cadence); }
        if (n.Steer != 0 && g.Fight!.Until < 0.8f) steer = n.Steer;
        Steer = steer; if (!OnFoot) play.Bike.Steer(steer);

        // wishes come when no quest runs
        bool quest = g.Journal.Leading.Any();
        play.Wish = null;
        if (!quest && Wishes.TryPeek(out var wish))
        {
            string what = wish.What == "make" ? "smelt" : wish.What;
            play.Wish = play.Roads.Spots.First(s => s.What == what);
            if (g.Work is { } job && job.Job.Id.StartsWith(what) && job.Made >= wish.Count) { Did($"{what} {job.Made}"); Wishes.Dequeue(); play.Bike.Press(Press.Back); _next = play.Time + 2; }
        }
        if (Wishes.Count == 0 && g.Doing == Doing.Working && play.Time > _next && !(play.Goal is { Kind: "job" } on && g.Work!.Job.Id.StartsWith(on.What))) { play.Bike.Press(Press.Back); _next = play.Time + 2; }
        if (!Stays && g.Doing == Doing.Hunting && play.Time > _next && play.Goal is not { Kind: "job", What: "hunt" }) { play.Bike.Press(Press.Back); _next = play.Time + 2; }
        if (g.Doing == Doing.Riding && play.Riding.GoalBehind && play.Time - _around > 6) { _around = play.Time; play.Bike.Press(Press.UTurn); }
        if (play.Time < _next || g.Doing != Doing.Riding || play.Offer == null || Listens && play.Said != null) return;
        bool more = play.Goal is { Kind: "foe" } prey && play.Offer == "Fight another " + Play.Low(Foes.Of(prey.What));
        bool detour = play.Routes.Now == RouteRide.Stage.On && play.Offer.StartsWith("Detour");
        if (!more && !detour && (play.Here == null || play.Here != play.Goal)) return;
        if (play.Offer.StartsWith("Make ") && !quest && Wishes.TryPeek(out var make) && make.What == "make") Wishes.Dequeue();
        if (play.Offer != _doing) Did(_doing = play.Offer);
        play.Bike.Press(Press.Ok);
        _next = play.Time + 2;
    }
}
