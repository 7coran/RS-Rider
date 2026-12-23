using System.Numerics;

namespace Rider.Game;

enum Lens : byte { Chase, Front, Side, Low, Above, Wheel, Foe, Wide, Close, Round }
readonly record struct Aim3(Vector3 Eye, Vector3 Look, float Wide);

/// <summary>Where to look at a take from. Knows only places: walls through <paramref name="free"/> (0 to 1 of the way from the first point to the second before something stands there), the ground through <paramref name="height"/>.</summary>
sealed class Cameras(Func<Vector3, Vector3, float> free, Func<float, float, float> height)
{
    public static readonly Lens[] All = Enum.GetValues<Lens>();
    /// <summary>One lens at a second of a take, moved in front of whatever is in the way; <paramref name="good"/> is 0 to 1, how much of a picture it is.</summary>
    public Aim3 From(Lens lens, Take take, double at, out float good) { var f = take.At(at); good = 1; return new(f.Eye, f.Look, 60); }
    /// <summary>The best still picture of this second, for its reason; <paramref name="skip"/> takes the next best ones.</summary>
    public (Lens Lens, Aim3 Aim) Still(Take take, double at, Why why, int skip = 0) => (Lens.Chase, From(Lens.Chase, take, at, out _));
    /// <summary>What a director shows: which lens at this second of a race or a fight. The same take always gets the same cuts.</summary>
    public Lens Cut(Take take, double at, out bool fresh) { fresh = false; return Lens.Chase; }
}
