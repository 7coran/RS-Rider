using System.Diagnostics;

namespace Rider.Body.Eyes;

/// <summary>What a picture is thought about with: whether somebody is followed, where the joints are, the picture's own size and light, the camera's clock, and the eyes.</summary>
public delegate void Seen(bool ok, in Skeleton s, Picture p, double clock, Watcher eyes);

/// <summary>The camera and the thread that looks through it. Off until <see cref="Watch"/>, which only ever follows the player's yes. One picture is held in memory and written over by the next.</summary>
public sealed class Gaze
{
    Thread? thread; volatile bool run, watching; volatile string? trouble;
    /// <summary>The camera is on. Show it, always.</summary>
    public bool Watching => watching;
    /// <summary>What is wrong with the camera, in words, or null.</summary>
    public string? Trouble => trouble;
    /// <summary>The camera that gives the picture, or "" while none does.</summary>
    public string From => from_ ?? ""; volatile string? from_;
    public int Pictures { get; private set; }
    public float Took { get; private set; }

    /// <param name="seated">Somebody on a bike: the legs may be hidden.</param>
    /// <param name="see">Called for each picture on the looking thread, and now and then when no pictures come.</param>
    /// <param name="over">Called when the camera has gone off, for whatever reason.</param>
    public void Watch(Func<ICamera> open, string folder, bool seated, Seen see, Action over)
    {
        if (thread is { IsAlive: true }) return;
        run = true; (Pictures, Took) = (0, 0); trouble = null; from_ = null;
        thread = new(() =>
        {
            try
            {
                using var camera = open(); using var eyes = new Watcher(folder) { Seated = seated }; var p = new Picture(); double was = -1;
                watching = true;
                while (run)
                {
                    if ((trouble = camera.Trouble) != null) from_ = null;
                    if (!camera.Read(p)) { if (camera.Now - was > 1 && was >= 0) see(false, default, p, camera.Now, eyes); Thread.Sleep(4); continue; }
                    if (p.Time - was < .024 && p.Time >= was) continue; // thirty pictures a second are plenty
                    was = p.Time; from_ = camera.Name; var from = Stopwatch.GetTimestamp(); var ok = eyes.Look(p, out var s); Took += ((float)Stopwatch.GetElapsedTime(from).TotalMilliseconds - Took) * .1f; Pictures++;
                    s.Time = p.Time; see(ok, s, p, camera.Now, eyes);
                }
            }
            catch (Exception e) { trouble = "The camera part stopped: " + e.Message; }
            finally { watching = false; from_ = null; over(); }
        }) { IsBackground = true, Name = "eyes", Priority = ThreadPriority.BelowNormal };
        thread.Start();
    }
    public void Stop() { run = false; thread?.Join(1500); thread = null; watching = false; }
}
