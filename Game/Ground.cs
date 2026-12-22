using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What the ride needs to know of a world, whether it is made of plain shapes (<see cref="Land"/>) or finished (<see cref="Town"/>).</summary>
abstract class Ground
{
    public abstract float Height(float x, float z);
    /// <summary>Where a spot's own thing stands: beside the road, out of the way of wheels. Yaw in degrees.</summary>
    public abstract (Vector3 At, float Yaw) Beside(Spot spot);
    /// <summary>How high a name hangs over it.</summary>
    public virtual float Tall(Spot spot) => 2.2f;
    /// <summary>How much of the way from a rider's head to the camera is free, 0 to 1.</summary>
    public virtual float Free(Vector3 from, Vector3 to) => 1;
}
