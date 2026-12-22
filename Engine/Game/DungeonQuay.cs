using System.Numerics;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// The city's ground with the things on the quay before the undercroft's gate: the Locker, coffins, tables, barrels. A box each. They are drawn by
/// <see cref="Givers"/> and the level undercroft_quay, but stop bodies and shots also where nothing is drawn, as on a server.
/// </summary>
sealed class DungeonQuay : ISolids, IDisposable
{
    /// <summary>Metres to the right of the gate and ahead of it, degrees away from where it looks, then the box in the thing's own space.</summary>
    readonly record struct Thing(float Right, float Ahead, float Turn, Vector3 Middle, Vector3 Size, Surface Of);

    // written by: python Blender/envpipe/raid/kit/quay.py solids
    static readonly Thing[] s_solid =
    [
        new(-9.9f, 1.2f, 0f, new(0f, 1.34f, 0.04f), new(2.20f, 2.68f, 0.96f), Surface.Wood),   // locker
        new(5.1f, 1.9f, -20f, new(-0.07f, 1.21f, -0.05f), new(2.19f, 2.42f, 0.79f), Surface.Wood),   // notice
        new(-3.5f, 0.9f, 0f, new(0f, 0.56f, 0f), new(0.83f, 1.13f, 0.83f), Surface.Metal),   // brazier
        new(3.5f, 0.9f, 0f, new(0f, 0.56f, 0f), new(0.83f, 1.13f, 0.83f), Surface.Metal),   // brazier
        new(9.1f, 0.55f, 0f, new(0f, 0.98f, -0.02f), new(0.74f, 1.96f, 0.82f), Surface.Wood),   // coffinup
        new(11.0f, 0.5f, 6f, new(0f, 0.98f, -0.02f), new(0.74f, 1.96f, 0.82f), Surface.Wood),   // coffinup
        new(13.6f, 1.9f, 84f, new(0f, 0.45f, 0f), new(2.50f, 0.90f, 0.71f), Surface.Wood),   // bier
        new(-8.6f, 7.0f, 60f, new(0.11f, 0.43f, 0.06f), new(0.77f, 0.85f, 0.65f), Surface.Metal),   // anvil
        new(-11.6f, 6.6f, 90f, new(0f, 0.75f, -0.02f), new(2.00f, 1.50f, 0.73f), Surface.Wood),   // workbench
        new(-11.0f, 4.2f, 70f, new(0f, 0.90f, 0f), new(2.00f, 1.83f, 1.22f), Surface.Metal),   // bellstand
        new(-9.6f, 8.1f, 0f, new(0.03f, 0.22f, 0f), new(1.36f, 0.44f, 1.30f), Surface.Stone),   // coal
        new(-10.0f, 7.6f, 0f, new(0f, 0.49f, 0f), new(0.72f, 0.98f, 0.72f), Surface.Metal),   // brazier
        new(9.6f, 8.3f, 200f, new(0.01f, 0.47f, 0.18f), new(1.50f, 0.95f, 1.24f), Surface.Wood),   // barrels
        new(6.0f, 8.5f, 180f, new(-0.02f, 0.22f, 0f), new(1.66f, 0.43f, 0.93f), Surface.Wood),   // coils
        new(11.5f, 8.2f, 170f, new(-0.10f, 0.81f, -0.06f), new(2.24f, 1.62f, 1.24f), Surface.Wood),   // crates
        new(7.9f, 8.6f, 190f, new(-0.06f, 0.40f, -0.05f), new(1.49f, 0.79f, 0.63f), Surface.Wood),   // traps
        new(9.0f, 7.2f, 0f, new(0f, 0.23f, 0f), new(0.37f, 0.47f, 0.35f), Surface.Wood),   // stool
        new(6.6f, 3.8f, 110f, new(0f, 0.64f, 0f), new(0.68f, 1.28f, 0.60f), Surface.Wood),   // lectern
        new(7.7f, 4.7f, 100f, new(0f, 0.53f, 0f), new(1.50f, 1.06f, 0.84f), Surface.Wood),   // table
    ];
    /// <summary>Everything lies this near to the gate; questions from farther away go straight to the city.</summary>
    const float Reach = 20f;

    readonly ISolids _city;
    readonly MovingSolids _both;
    readonly Vector3 _gate;

    public DungeonQuay(ISolids city, Vector3 gate, float yaw)
    {
        (_city, _gate, _both) = (city, gate, new(city));
        foreach (var t in s_solid)
        {
            var half = t.Size / 2f;
            _both.Add([TwoGrounds.Slab(t.Middle - half, t.Middle + half, t.Of)], gate + Maths.Turn(yaw, new Vector3(t.Right, 0f, t.Ahead)), yaw + t.Turn, stays: true);
        }
    }

    /// <summary>What has to be asked about somebody who goes this far this way.</summary>
    ISolids Near(Vector3 from, Vector3 way, float far)
    {
        var to = _gate - from;
        return (to - way * Math.Clamp(Vector3.Dot(to, way), 0f, far)).LengthSquared() < Reach * Reach ? _both : _city;
    }

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) => Near(a, way, far).Cast(a, b, radius, way, far, out hit);
    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Near(from, way, far).Ray(from, way, far, out hit);
    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => Near(a, default, 0f).Overlap(a, b, radius, into);
    public bool Ready(Vector3 at, float around) => _city.Ready(at, around);
    public void Dispose() => _both.Dispose();
}
