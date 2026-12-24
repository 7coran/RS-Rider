using Sapien.Engine;

namespace Rider.Game;

/// <summary>Notes down what stands on the stage in every frame, and puts a noted moment back on it.</summary>
sealed class Taker(Scene scene, Folk? folk)
{
    /// <summary>After everything of the frame was placed and before the people move: once a frame while the ride is shown.</summary>
    public void Note(in Fact now) { }
    /// <summary>A take that goes on until <see cref="End"/>. One at a time; a second one ends the first.</summary>
    public void Begin(string kind, string title) { }
    public Take? End() => null; public bool Running => false; public void Mark(Why why, string words) { }
    /// <summary>The last seconds, always at hand, as a take of its own.</summary>
    public Take? Last(double seconds) => null;
    /// <summary>In place of what the frame placed: the take's moment, on the same stage.</summary>
    public void Put(Take take, double at, float dt) { }
    /// <summary>The ride is shown again: everything the take put there and the ride doesn't is gone.</summary>
    public void Clear() { }
}
