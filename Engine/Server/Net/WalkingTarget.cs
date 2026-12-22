using System.Numerics;
using Sapien.Combat;

namespace Sapien.Online;

/// <summary>A practice target: walks to and fro and never strikes back.</summary>
public sealed class WalkingTarget(Fight fight, Vector3 from, Vector3 to, float metresPerSecond, int health) : Walker(fight, from, health, 4f)
{
    bool _back;

    protected override Vector3 Want()
    {
        var way = (_back ? Home : to) - Body.Place; way.Y = 0f;
        float far = way.Length();
        if (far >= 0.3f) return way / far * metresPerSecond;
        if (metresPerSecond > 0f) _back = !_back;
        return default;
    }
}
