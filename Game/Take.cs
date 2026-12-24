using System.Numerics;

namespace Rider.Game;

/// <summary>What a camera has to know about one moment: everything in metres of the level, the time in seconds of the take.</summary>
/// <param name="Eye">Where the riding camera was, and <paramref name="Look"/> the point it looked at.</param><param name="Foe">The feet of whoever is fought, or of the nearest rival.</param>
record struct Fact(double At, Vector3 Rider, Vector3 Ahead, float Speed, bool OnFoot, Vector3 Eye, Vector3 Look, Hour Hour, bool Wet, Vector3? Foe, float FoeTall);

enum Why : byte { Asked, Boss, Fight, Sprint, Level, Win, Finish, Overtaken, Passed, Find, Struck, Fell }
/// <summary>Something worth seeing at a second of a take.</summary>
sealed record Mark(double At, Why Why, string Words);

/// <summary>
/// A piece of a ride as it stood on the stage: who and what was where, some twenty times a second. It holds places and poses, never a picture, so it can be looked at from anywhere
/// later. Nothing of the camera that watches a jogger is in it. How it is noted down and put back: <see cref="Taker"/>.
/// </summary>
sealed partial class Take
{
    /// <summary>"race", "fight" or "moment", a sentence for the album, and the marks in order.</summary>
    public string Kind = "moment", Title = ""; public DateTime When = DateTime.Now; public readonly List<Mark> Marks = [];
    /// <summary>Seconds from its first note to its last.</summary>
    public double Length => Facts.Count == 0 ? 0 : Facts[^1].At;
    public readonly List<Fact> Facts = [];
    /// <summary>Between two notes: the places glide, the rest is the earlier one's.</summary>
    public Fact At(double t)
    {
        int hi = Facts.Count - 1, lo = 0; if (hi < 0) return default; if (t >= Facts[hi].At) return Facts[hi]; if (t <= Facts[0].At) return Facts[0];
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (Facts[mid].At <= t) lo = mid; else hi = mid; }
        var (a, b) = (Facts[lo], Facts[hi]); float k = (float)((t - a.At) / Math.Max(b.At - a.At, 1e-6)); if (Vector3.Distance(a.Rider, b.Rider) > 8) return a;
        return a with { At = t, Rider = Vector3.Lerp(a.Rider, b.Rider, k), Ahead = Vector3.Normalize(Vector3.Lerp(a.Ahead, b.Ahead, k) + new Vector3(0, 1e-6f, 0)), Speed = a.Speed + (b.Speed - a.Speed) * k, Eye = Vector3.Lerp(a.Eye, b.Eye, k), Look = Vector3.Lerp(a.Look, b.Look, k), Foe = a.Foe is { } f && b.Foe is { } g ? Vector3.Lerp(f, g, k) : a.Foe };
    }
}

/// <summary>What the view shows instead of the ride: a second of a take, from there.</summary>
/// <param name="Wide">Degrees from left to right.</param><param name="Cut">Nothing glides or smears from the picture before.</param><param name="Bare">Without the interface.</param>
readonly record struct Staged(Take Take, double At, Vector3 Eye, Vector3 Look, float Wide, bool Cut, bool Bare);
