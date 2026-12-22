using System.Numerics;

namespace Sapien;

/// <summary>What something is made of, for footsteps, sparks and wallrun rules. Stored in level files: only ever add at the end.</summary>
public enum Surface : byte { None, Earth, Street, Square, Green, RiverBed, Yard, Stone, Wood, Metal, Tree, Water, Cloth, Glass, Bone }

/// <summary>What a cast met. <see cref="Far"/> is the distance travelled until then, <see cref="Normal"/> points at whoever asked.</summary>
public struct Touch { public float Far; public Vector3 Point, Normal; public Surface Surface; }

/// <summary>The way out of something solid, and how far.</summary>
public struct Push { public Vector3 Way; public float Depth; }

/// <summary>
/// The still world, as movement, shots and sound ask about it. Any number of threads may ask at once and nothing is
/// allocated. The same question gets the same answer on every machine, whatever order the districts were loaded in.
/// Metres, x east, y up, z north. Surfaces stop you from their front only.
/// </summary>
public interface ISolids
{
    /// <summary>Moves a capsule and stops at the first thing it meets. <paramref name="a"/> (below) and <paramref name="b"/> (above) are the centres of its round ends; <paramref name="way"/> has length 1.</summary>
    bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit);

    /// <summary>The first thing along a line. <paramref name="way"/> has length 1.</summary>
    bool Ray(Vector3 from, Vector3 way, float far, out Touch hit);

    /// <summary>What an upright capsule is stuck in: the deepest push-out of each district it touches. Returns how many were written.</summary>
    int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into);

    /// <summary>Is everything solid within <paramref name="around"/> metres (sideways) loaded? Until it is, hold the body still: it would fall through.</summary>
    bool Ready(Vector3 at, float around);
}
