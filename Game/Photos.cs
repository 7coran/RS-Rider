using System.Numerics;

namespace Rider.Game;

/// <summary>A picture in the album.</summary>
sealed record Photo(string File, Why Why, string Words, DateTime When);

/// <summary>Taking pictures and watching again, for somebody whose hands are on the bars. It hears what happens in the game, asks <see cref="Taker"/> for moments, develops them when that disturbs nobody, and tells the view what to show.</summary>
sealed class Photos
{
    /// <param name="pictures">Where the finished ones go, the player's own folder.</param><param name="replays">Where takes are kept.</param>
    public Photos(Play play, Taker taker, Cameras cameras, Old.Wants wants, string pictures, string replays) { (Pictures, Replays) = (pictures, replays); }
    public readonly string Pictures, Replays;
    /// <summary>Words of the voice commands and of the buttons: "photo", "photo mode", "next camera", "album", "replay", "stop". True when it did something.</summary>
    public bool Say(string what) => false;
    /// <summary>Once a frame, before the stage: what to show instead of the ride, or null.</summary>
    public Staged? Frame(float dt) => null;
    /// <summary>After a picture was drawn: whether its pixels are wanted now, and then what takes them (RGBA, without the interface).</summary>
    public bool Wants => false; public void Take(byte[] pixels, int wide, int high) { }
    /// <summary>For the screen: photo mode is on, and the seconds to its next picture.</summary>
    public bool Mode => false; public float Until => 0;
    /// <summary>The newest picture and when it came (Play.Time), for the corner of the screen.</summary>
    public (Photo Photo, double At)? Newest => null;
    public IReadOnlyList<Photo> All => [];
    /// <summary>Takes on the disk, newest first, without their inside.</summary>
    public IReadOnlyList<(string File, string Kind, string Title, DateTime When, double Seconds, bool Kept)> Takes => [];
    public void Delete(string file) { } public void Keep(string file, bool keep) { }
    /// <summary>The replay that is on: play, pause, slower, another lens, on to the next mark.</summary>
    public Replay? Now => null; public void Watch(string file) { } public void Stop() { }
}

sealed class Replay
{
    public required Take Take; public double At; public bool Paused; public float Pace = 1;
    /// <summary>Null: the director chooses.</summary>
    public Lens? Lens;
}
