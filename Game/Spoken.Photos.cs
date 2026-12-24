namespace Rider.Game;

public sealed partial class Play
{
    /// <summary>Photos and replays by name, told by whoever has them (<see cref="Photos.Say"/>).</summary>
    public Func<string, bool>? Pictures;
}

public sealed partial class Spoken
{
    static Command[] Photos => [new("photo", "takes a picture", "photo", "take a photo"), new("next camera", "in a replay", "next camera"), new("album", "your pictures", "album", "open the album"), new("replay", "what just happened", "replay", "show the replay")];
    bool Shoots(string id) { if (_play.Pictures?.Invoke(id) != true) return false; Says(s_by[id].Shown); return true; }
}
