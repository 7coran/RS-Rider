namespace Rider.Game;

public sealed partial class Spoken
{
    // TODO PHOTOS: the photo mode isn't here yet. Once play.Photos has its bool Say(string what), these two lines are all there is to change:
    //   static Command[] Photos => [new("photo", "takes a picture", "photo", "take a photo"), new("photo mode", "look about", "photo mode"), new("next camera", "another view", "next camera"), new("album", "your pictures", "album", "open the album"), new("replay", "what just happened", "replay", "show the replay")];
    //   bool Shoots(string id) => _play.Photos.Say(id);
    // From there they are in the list of what can be said, count whenever somebody rides, works, hunts or fights, and a false is told as "Not just now".
    static Command[] Photos => [];
    bool Shoots(string id) => false;
}
