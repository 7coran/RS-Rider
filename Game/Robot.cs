using Rider.Bike.Sim;
using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Legs without a trainer. On the keyboard the cadence follows what the work asks for, since keys have none.</summary>
public sealed class KeyLegs : IPedals
{
    public bool More, Less, Sprint, Coast; public float Effort; public int From, To;
    /// <summary>What they do when no key is held (<see cref="Play.Legs"/>). A key takes over for a few seconds.</summary>
    public float Alone;
    float _now, _turn, _held;
    public void Step(float dt, float ftp, out float watts, out float cadence, out float heart)
    {
        if (More) Effort = MathF.Min(1.3f, MathF.Max(Effort, 0.4f) + 0.35f * dt);
        if (Less) Effort = MathF.Max(0, Effort - 0.5f * dt);
        _held = More || Less ? 4 : _held - dt; if (Alone > 0 && _held <= 0) Effort = 0;
        float want = Coast ? 0 : Sprint ? 1.9f : Effort > 0 || _held > 0 ? Effort : Alone;
        _now += (want - _now) * MathF.Min(1, dt * (want < _now ? 6 : 4));
        if (_now < 0.02f) _now = 0;
        float spin = To > 0 ? (From + To) / 2f : 70 + 22 * MathF.Min(_now, 1.5f);
        _turn += ((_now == 0 ? 0 : spin) - _turn) * MathF.Min(1, dt * 3);
        (watts, cadence, heart) = (_now * ftp, _turn, 0);
    }
}

/// <summary>
/// Rides the game by itself, seeing only what a rider sees: the goal, the offer, the call. For tests and pictures.
/// It goes for the quests, then for a list of wishes.
/// </summary>
public sealed class Robot(Play play, KeyLegs legs)
{
    /// <summary>"mine 10": the spot's work, and how many pieces; "make": whatever the smithy offers.</summary>
    public readonly Queue<(string What, int Count)> Wishes = [];
    public Action<string> Did = _ => { };
    double _next, _around = -100; string _doing = "";

    /// <summary>Somebody else moves the body, and steers with it.</summary>
    public bool OnFoot; public float Steer { get; private set; }

    public bool Idle => Wishes.Count == 0 && !play.Game.Journal.Running.Any();

    public void Step()
    {
        var g = play.Game; float steer = 0;
        (legs.From, legs.To) = (0, 0);
        legs.Effort = 0.72f;
        if (g.Work is { } w) { var s = w.Way.At(w.Time + 0.8); legs.Effort = (s.Low + s.High) / 2; (legs.From, legs.To) = (s.From, s.To); }
        else if (g.Doing == Doing.Down) legs.Effort = 0.3f;
        else if (g.Doing == Doing.Hunted) legs.Effort = 1.05f;
        else if (g.Fight is { } f)
        {
            legs.Effort = f.CanFinish ? 1.5f : 0.95f;
            if (f.Until < Fight.Warned) switch (f.Next)
            {
                case Blow.Ease when f.Until < Fight.Window + 0.4f: legs.Effort = 0; break;
                case Blow.Break: legs.Effort = 1.2f; break;
                case Blow.SweepLeft when f.Until < 0.8f: steer = 1; break;
                case Blow.SweepRight when f.Until < 0.8f: steer = -1; break;
            }
        }
        Steer = steer; if (!OnFoot) play.Bike.Steer(steer);

        // wishes come when no quest runs
        bool quest = g.Journal.Running.Any();
        play.Wish = null;
        if (!quest && Wishes.TryPeek(out var wish))
        {
            string what = wish.What == "make" ? "smelt" : wish.What;
            play.Wish = play.Roads.Spots.First(s => s.What == what);
            if (g.Work is { } job && job.Job.Id.StartsWith(what) && job.Made >= wish.Count) { Did($"{what} {job.Made}"); Wishes.Dequeue(); play.Bike.Press(Press.Back); _next = play.Time + 2; }
        }
        if (Wishes.Count == 0 && g.Doing == Doing.Working && play.Time > _next && !(play.Goal is { Kind: "job" } on && g.Work!.Job.Id.StartsWith(on.What))) { play.Bike.Press(Press.Back); _next = play.Time + 2; }
        if (g.Doing == Doing.Hunting && play.Time > _next && play.Goal is not { Kind: "job", What: "hunt" }) { play.Bike.Press(Press.Back); _next = play.Time + 2; }
        if (g.Doing == Doing.Riding && play.Riding.GoalBehind && play.Time - _around > 6) { _around = play.Time; play.Bike.Press(Press.UTurn); }
        if (play.Time < _next || g.Doing != Doing.Riding || play.Offer == null) return;
        bool more = play.Goal is { Kind: "foe" } prey && play.Offer == "Fight another " + Play.Low(Foes.Of(prey.What));
        if (!more && (play.Here == null || play.Here != play.Goal)) return;
        if (play.Offer.StartsWith("Make ") && !quest && Wishes.TryPeek(out var make) && make.What == "make") Wishes.Dequeue();
        if (play.Offer != _doing) Did(_doing = play.Offer);
        play.Bike.Press(Press.Ok);
        _next = play.Time + 2;
    }
}
