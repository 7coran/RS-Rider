using System.Diagnostics;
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
    readonly Steps steps = new(); readonly Lean lean = new(); readonly Hands hands = new(); readonly Smooth delay = new(2);
    Fitness fitness; BodyNow now; Shown shown; Thread? thread; volatile bool run; string? trouble; volatile bool watching;
    double seenAt = -10, last = double.NaN; float lift, work, pulse, gap; int counted; volatile Setup? setup; volatile bool changed;

    /// <param name="pressed">Where raised hands go: the bike link's Press.</param>
    public Jogger(JogProfile who, Action<Press>? pressed = null) { fitness = new(who); this.pressed = pressed; lean.Mirrored = who.Mirrored; }

    public BodyNow Step(float dt) { lock (gate) return now; }
    public JogProfile Who { get { lock (gate) return fitness.Who; } set { lock (gate) { fitness.Set(value); lean.Mirrored = value.Mirrored; } } }
    /// <summary>True once after the profile learned something: time to keep it.</summary>
    public bool Learned { get { var c = changed; changed = false; return c; } }
    /// <summary>From a chest strap, if there is one: it makes the learning better.</summary>
    public void Heart(float beats) { lock (gate) pulse = beats; }
    public Shown Shown { get { lock (gate) return shown; } }
    /// <summary>The camera is on. Show it, always.</summary>
    public bool Watching => watching;
    /// <summary>What is wrong with the camera, in words, or null.</summary>
    public string? Trouble { get { lock (gate) return trouble; } }
    /// <summary>Steps since the camera went on.</summary>
    public int Count { get { lock (gate) return counted; } }
    /// <summary>Pictures looked at since the camera went on, and how long the last ones took, in milliseconds: for the diary of a try-out.</summary>
    public int Pictures { get; private set; }
    public float Took { get; private set; }
    /// <summary>Work in watts a kilogram just now, for the setup.</summary>
    public float Working { get { lock (gate) return work; } }
    /// <summary>The setup that runs, or null.</summary>
    public Setup? Setup { get => setup; set => setup = value; }

    /// <summary>Turns the camera on. Only after the player's yes.</summary>
    /// <param name="open">Makes the camera, on the looking thread.</param>
    /// <param name="folder">Where the two nets are.</param>
    public void Watch(Func<ICamera> open, string folder)
    {
        if (thread is { IsAlive: true }) return;
        run = true; (Pictures, Took) = (0, 0); lock (gate) trouble = null;
        thread = new(() =>
        {
            try
            {
                using var camera = open(); using var eyes = new Watcher(folder); var p = new Picture(); double was = -1;
                watching = true;
                while (run)
                {
                    lock (gate) trouble = camera.Trouble;
                    if (!camera.Read(p)) { if (camera.Now - was > 1 && was >= 0) See(false, default, p, camera.Now, eyes); Thread.Sleep(4); continue; }
                    if (p.Time - was < .024 && p.Time >= was) continue; // thirty pictures a second are plenty
                    was = p.Time; var from = Stopwatch.GetTimestamp(); var ok = eyes.Look(p, out var s); Took += ((float)Stopwatch.GetElapsedTime(from).TotalMilliseconds - Took) * .1f; Pictures++; s.Time = p.Time; See(ok, s, p, camera.Now, eyes);
                }
            }
            catch (Exception e) { lock (gate) trouble = "The camera part stopped: " + e.Message; }
            finally { watching = false; lock (gate) { now = default; shown = default; } }
        }) { IsBackground = true, Name = "eyes", Priority = ThreadPriority.BelowNormal };
        thread.Start();
    }
    /// <summary>Turns the camera off and lets go of it.</summary>
    public void Stop() { run = false; thread?.Join(1500); thread = null; watching = false; lock (gate) { now = default; shown = default; steps.Forget(); lean.Centre(); } }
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
        watching = true; var press = See(sight == Sight.Good, s, s.Time);
        lock (gate) shown = new(sight == Sight.Good ? s : default, wide, high, sight, 1, .5f, hands.Filling);
        setup?.See(this, sight, s.Time); if (press != Press.None) { if (setup is { } u) u.Pressed(press); else pressed?.Invoke(press); }
    }

    /// <summary>One picture's worth of thinking. Tests call it with joints they made up.</summary>
    /// <param name="clock">The camera's clock at the end of looking.</param>
    public Press See(bool ok, in Skeleton s, double clock)
    {
        lock (gate)
        {
            var press = Press.None; var at = ok ? s.Time : clock; var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(at - last, 0, .5); last = at;
            if (ok)
            {
                seenAt = s.Time; gap += (dt - gap) * .1f;
                steps.See(s); lean.See(s, steps.Trunk); press = hands.See(s, steps.Trunk);
                while (steps.TryStep(out var step)) { counted++; lift += (step.Lift - lift) * .5f; }
                delay.Step((float)(clock - s.Time) + gap / 2, dt);
            }
            else lean.Fade(dt);
            // a picture or two without the player is nothing; a second is
            var seen = at - seenAt < 1; var rate = seen ? steps.Rate(at) : 0; if (rate == 0) lift *= MathF.Exp(-dt / .3f);
            work = Work.Of(rate, lift, steps.Bounce); var effort = Effort.Of(work, fitness.Who);
            if (setup == null && fitness.Step(dt, effort, pulse)) changed = true;
            // the lens and the cable take their time before a picture gets a time at all: about a twentieth of a second with usual webcams
            now = new() { Seen = seen, Effort = effort, Cadence = rate / 2, Steer = seen ? lean.Steer : 0, Knees = rate > 0 ? Math.Clamp(lift, 0, 1) : 0, Delay = delay.Value + .05f };
            return press;
        }
    }
    internal float Aside { get { lock (gate) return lean.Aside; } }
    internal bool Going { get { lock (gate) return work > 0; } }
    internal void Centre() { lock (gate) lean.Centre(); }
}
