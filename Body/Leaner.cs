using Rider.Bike;
using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Body;

/// <summary>Watches somebody who rides the bike and hands over nothing but which way they lean: set it as <see cref="BikeLink.Lean"/>. Power and cadence stay the bike's.</summary>
public sealed class Leaner : IBody, IDisposable
{
    readonly Lock gate = new(); readonly BikeLean lean = new(); readonly Gaze gaze = new(); BodyNow now; Shown shown; volatile LeanTry? ask; volatile bool pretends; volatile float cadence; double seenAt = -10;

    public BodyNow Step(float dt) { lock (gate) return now; }
    /// <summary>From the bike, each frame: the body rocks with the pedals.</summary>
    public void Cadence(float turns) => cadence = turns;
    public Shown Shown { get { lock (gate) return shown; } }
    /// <summary>The camera is on. Show it, always.</summary>
    public bool Watching => gaze.Watching || pretends;
    public string? Trouble => gaze.Trouble;
    /// <summary>The camera that gives the picture, or "" while none does.</summary>
    public string From => gaze.From;
    public int Pictures => gaze.Pictures; public float Took => gaze.Took;
    /// <summary>How far over, as a share of the lean that was shown, and whether the rider is doing something else: for the diary of a try-out.</summary>
    public (float Over, bool Busy) Leans { get { lock (gate) return (lean.Over, lean.Busy); } }
    /// <summary>The short try that runs, or null.</summary>
    public LeanTry? Try { get => ask; set { lock (gate) { if (value != null) lean.Forget(); ask = value; } } }

    /// <summary>Turns the camera on. Only after the rider's yes.</summary>
    public void Watch(Func<ICamera> open, string folder) => gaze.Watch(open, folder, true, (bool ok, in Skeleton s, Picture p, double clock, Watcher eyes) => { See(ok, s, clock, eyes.Sight, p.Wide, p.High, eyes.People, eyes.Light); }, () => { lock (gate) { now = default; shown = default; } });
    public void Stop() { gaze.Stop(); pretends = false; lock (gate) { now = default; shown = default; lean.Forget(); } }
    public void Dispose() => Stop();

    /// <summary>A made-up rider in place of the camera: nothing is opened, everything after the eyes is real.</summary>
    public void Pretend(in Skeleton s, int wide, int high, Sight sight = Sight.Good) { pretends = true; See(sight == Sight.Good, s, s.Time, sight, wide, high, 1, .5f); }

    void See(bool ok, in Skeleton s, double clock, Sight sight, int wide, int high, int people, float light)
    {
        lock (gate)
        {
            lean.Cadence = cadence; if (ok) { lean.See(s); seenAt = s.Time; } else lean.Fade(1 / 30f);
            ask?.See(lean, sight, ok ? s.Time : clock); shown = new(ok ? s : default, wide, high, sight, people, light, 0);
            now = new() { Seen = lean.Known && ask == null && clock - seenAt < 1, Steer = ask == null ? lean.Steer : 0 };
        }
    }
}
