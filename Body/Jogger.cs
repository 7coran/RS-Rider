using Rider.Bike;
using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Body;

/// <summary>What can be drawn of the player: a stick figure, never the picture.</summary>
public readonly record struct Shown(Skeleton Skeleton, int Wide, int High, Sight Sight, int People, float Light, float HandsUp);

/// <summary>
/// A person on their feet in place of a bike: <c>link.Body = jogger</c>. The camera is off until <see cref="Watch"/> and while <see cref="Watching"/> is true the game must show its sign.
/// Looking happens on a thread of its own below the game's; pictures stay in memory and are written over by the next.
/// </summary>
public sealed class Jogger : IBody, IDisposable
{
    readonly Lock gate = new(); readonly Action<Press>? pressed;
    readonly Whole whole = new(); readonly Steps steps = new(); readonly Lean lean = new(); readonly Hands hands = new(); readonly Arms arms = new(); readonly Pace gait = new(); readonly Smooth delay = new(2);
    Fitness fitness; BodyNow now; Shown shown; readonly Gaze gaze = new(); volatile bool pretends;
    double seenAt = -10, last = double.NaN; float lift, work, pace, pulse, gap; int counted; volatile Setup? setup; volatile bool changed;

    /// <param name="pressed">Where raised hands go: the bike link's Press.</param>
    public Jogger(JogProfile who, Action<Press>? pressed = null) { fitness = new(who); this.pressed = pressed; Fit(who); }
    void Fit(JogProfile who) { lean.Mirrored = who.Mirrored; lean.Set(who.Feel); arms.Set(who.Feel); steps.Easily = who.Feel.Steps; }

    public BodyNow Step(float dt) { lock (gate) return now; }
    public JogProfile Who { get { lock (gate) return fitness.Who; } set { lock (gate) { fitness.Set(value); Fit(value); } } }
    /// <summary>True once after the profile learned something: time to keep it.</summary>
    public bool Learned { get { var c = changed; changed = false; return c; } }
    /// <summary>Walking rather than jogging.</summary>
    public bool Walks { get { lock (gate) return fitness.Who.Gentle; } }
    /// <summary>Nothing is asked of the legs just now, so what they do is this player's own wish: then a change from a walk to a jog is taken for one, and an easy pace is learned.</summary>
    public bool Free { get; set; } = true;
    /// <summary>What the player set. It counts from the next picture, and what was measured of them stays.</summary>
    public Feel Feel { get => Who.Feel; set { lock (gate) { fitness.Feel(value); Fit(fitness.Who); } } }
    /// <summary>Walk instead of jog, or back.</summary>
    public void Swap() { lock (gate) Change(); }
    void Change() { fitness.Set(fitness.Who.Swapped()); gait.Forget(); steps.Anew(); learnt = 0; learnFor = -3; lift = Math.Min(lift, .5f); changed = swapped = true; }
    /// <summary>True once after a change that the player made by doing it, or by <see cref="Swap"/>.</summary>
    public bool Swapped { get { var c = swapped; swapped = false; return c; } }
    volatile bool swapped; float learnFor = -3, learnt, learntRate, learntLift;
    // the pace somebody falls into when nothing is asked is their easy one: 14 seconds of it, after three to get going
    void Learn(float dt)
    {
        if (work <= 0) return; if (learnFor < 0) { learnFor += dt; learnt = learntRate = learntLift = 0; return; }
        learnFor += dt; learnt += work * dt; learntRate += pace * dt; learntLift += lift * dt; if (learnFor < 14) return;
        var w = fitness.Who; var chat = w.ChatInUse; fitness.Set(w with { Chat = Math.Clamp(learnt / learnFor, chat * .3f, chat * 2), Rate = learntRate / learnFor, Lift = learntLift / learnFor, Guessed = false }); learnFor = -3; changed = true;
    }

    /// <summary>From a chest strap, if there is one: it makes the learning better.</summary>
    public void Heart(float beats) { lock (gate) pulse = beats; }
    public Shown Shown { get { lock (gate) return shown; } }
    /// <summary>The camera is on. Show it, always.</summary>
    public bool Watching => gaze.Watching || pretends;
    /// <summary>What is wrong with the camera, in words, or null.</summary>
    public string? Trouble => gaze.Trouble;
    /// <summary>The camera that gives the picture, or "" while none does.</summary>
    public string From => gaze.From;
    /// <summary>Steps since the camera went on.</summary>
    public int Count { get { lock (gate) return counted; } }
    /// <summary>Pictures looked at since the camera went on, and how long the last ones took, in milliseconds: for the diary of a try-out.</summary>
    public int Pictures => gaze.Pictures;
    public float Took => gaze.Took;
    /// <summary>Work in watts a kilogram just now, for the setup.</summary>
    public float Working { get { lock (gate) return work; } }
    /// <summary>Steps a minute as they are, for showing: what the game counts by is <see cref="Own"/>.</summary>
    public float Pace { get { lock (gate) return pace; } }
    public float Lifting { get { lock (gate) return lift; } }
    /// <summary>The setup that runs, or null.</summary>
    public Setup? Setup { get => setup; set => setup = value; }

    /// <summary>Turns the camera on. Only after the player's yes.</summary>
    /// <param name="open">Makes the camera, on the looking thread.</param>
    /// <param name="folder">Where the two nets are.</param>
    public void Watch(Func<ICamera> open, string folder) => gaze.Watch(open, folder, false, See, () => { lock (gate) { now = default; shown = default; } });
    /// <summary>Turns the camera off and lets go of it.</summary>
    public void Stop() { gaze.Stop(); pretends = false; lock (gate) { now = default; shown = default; pace = 0; steps.Forget(); lean.Centre(); } }
    public void Dispose() => Stop();

    void See(bool ok, in Skeleton s, Picture p, double clock, Watcher eyes)
    {
        var press = See(ok, s, clock);
        lock (gate) shown = new(ok ? s : default, p.Wide, p.High, eyes.Sight, eyes.People, eyes.Light, hands.Filling);
        setup?.See(this, eyes.Sight, clock);
        if (press != Press.None) { if (setup is { } u) u.Pressed(press); else pressed?.Invoke(press); }
    }

    /// <summary>Somebody made up in place of a camera, for pictures of the game and for trying it: nothing is opened, but everything after the eyes is real.</summary>
    public void Pretend(in Skeleton s, int wide, int high, Sight sight = Sight.Good)
    {
        pretends = true; var ok = sight.Works(); var press = See(ok, s, s.Time);
        lock (gate) shown = new(ok ? s : default, wide, high, sight, 1, .5f, hands.Filling);
        setup?.See(this, sight, s.Time); if (press != Press.None) { if (setup is { } u) u.Pressed(press); else pressed?.Invoke(press); }
    }

    /// <summary>The game is on the open road and waits for no answer, so a hand over the head turns there and is no yes.</summary>
    public bool Road { get; set; }

    /// <summary>One picture's worth of thinking. Tests call it with joints they made up.</summary>
    /// <param name="clock">The camera's clock at the end of looking.</param>
    public Press See(bool ok, in Skeleton joints, double clock)
    {
        lock (gate)
        {
            var s = ok ? whole.See(joints) : joints;
            var press = Press.None; var at = ok ? s.Time : clock; var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(at - last, 0, .5); last = at;
            if (ok)
            {
                seenAt = s.Time; gap += (dt - gap) * .1f;
                steps.See(s); lean.See(s, steps.Trunk); press = hands.See(s, steps.Trunk); if (!fitness.Who.Feel.Hands && setup == null) press = Press.None;
                // under way a hand over the head turns; standing, or where something is asked, it says yes
                var turns = Road && setup == null && fitness.Who.Feel.Arms > 0 && work > 0; arms.See(s, steps.Trunk, fitness.Who.Mirrored, turns || setup == null && !fitness.Who.Feel.Hands); if (turns && press == Press.Ok) press = Press.None;
                while (steps.TryStep(out var step)) { counted++; lift += ((step.Lift < 0 ? Hidden : step.Lift) - lift) * .5f; }
                delay.Step((float)(clock - s.Time) + gap / 2, dt);
            }
            else { lean.Fade(dt); arms.Forget(); }
            // a picture or two without the player is nothing; a second is
            var seen = at - seenAt < 1; var rate = seen ? steps.Rate(at) : 0; if (rate == 0) lift *= MathF.Exp(-dt / .3f);
            pace = rate; work = Work.Of(rate, lift, steps.Bounce); var effort = Effort.Of(work, fitness.Who);
            if (setup == null && fitness.Step(dt, effort, pulse)) changed = true;
            if (setup == null && Free) { if (fitness.Who.Feel.Follows && gait.See(dt, fitness.Who.Gentle, rate, steps.Bounce)) Change(); else if (fitness.Who.Guessed) Learn(dt); } else gait.Forget();
            // the lens and the cable take their time before a picture gets a time at all: about a twentieth of a second with usual webcams
            now = new() { Seen = seen, Walks = fitness.Who.Gentle, Effort = effort, Cadence = Own.Steps(rate, fitness.Who) / 2, Steer = seen ? arms.With(lean.Steer) : 0, Knees = rate > 0 ? Math.Clamp(Own.Knees(lift, fitness.Who), 0, 1) : 0, Delay = delay.Value + .05f };
            return press;
        }
    }
    // no leg in the picture: this player's own easy lift, and more of it when the body bobs more than usual
    float Hidden => (fitness.Who.Lift > 0 ? fitness.Who.Lift : .3f) * steps.Livelier;
    internal float Aside { get { lock (gate) return lean.Aside; } }
    internal bool Going { get { lock (gate) return work > 0; } }
    internal void Centre() { lock (gate) lean.Centre(); }
}
