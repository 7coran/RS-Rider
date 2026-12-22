using System.Numerics;

namespace Sapien.Motion;

/// <summary>Weapons made of boxes, until the finished ones are here and for films: grip at the origin, z along barrel or blade, y up (a blade's edge, a rifle's sights).</summary>
public static class PlainWeapons
{
    /// <summary>Corners and normals, three a triangle; empty for what has no shape.</summary>
    public static (Vector3[] At, Vector3[] Normal) Make(Held what)
    {
        List<Vector3> at = [], normal = [];
        void Box(Vector3 from, Vector3 to, float wide, float high)
        {
            var z = Vector3.Normalize(to - from);
            var x = Vector3.Normalize(Vector3.Cross(MathF.Abs(z.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY, z)) * wide / 2f;
            var y = Vector3.Normalize(Vector3.Cross(z, x)) * high / 2f;
            Vector3 mid = (from + to) / 2f, l = (to - from) / 2f;
            foreach (var (n, u, v) in new[] { (x, y, l), (-x, y, l), (y, x, l), (-y, x, l), (l, x, y), (-l, x, y) })
            {
                bool turned = Vector3.Dot(Vector3.Cross(u, v), n) < 0f;
                foreach (var (i, j) in turned ? new[] { (-1, -1), (1, 1), (1, -1), (-1, -1), (-1, 1), (1, 1) } : [(-1, -1), (1, -1), (1, 1), (-1, -1), (1, 1), (-1, 1)]) { at.Add(mid + n + u * i + v * j); normal.Add(Vector3.Normalize(n)); }
            }
        }
        switch (what)
        {
            case Held.Rifle:
                Box(new(0, 0.045f, -0.30f), new(0, 0.05f, -0.06f), 0.04f, 0.10f); Box(new(0, 0.06f, -0.06f), new(0, 0.06f, 0.20f), 0.05f, 0.09f); Box(new(0, 0.06f, 0.20f), new(0, 0.06f, 0.42f), 0.05f, 0.06f); Box(new(0, 0.065f, 0.42f), new(0, 0.065f, 0.62f), 0.02f, 0.02f);
                Box(new(0, 0.03f, 0.005f), new(0, -0.07f, -0.025f), 0.03f, 0.045f); Box(new(0, 0.02f, 0.11f), new(0, -0.13f, 0.14f), 0.025f, 0.06f); Box(new(0, 0.125f, 0.0f), new(0, 0.125f, 0.12f), 0.03f, 0.035f); break;
            case Held.Pistol: Box(new(0, 0.055f, -0.03f), new(0, 0.055f, 0.17f), 0.03f, 0.045f); Box(new(0, 0.04f, 0.005f), new(0, -0.06f, -0.02f), 0.028f, 0.045f); break;
            case Held.Bow:
                for (int i = -6; i < 6; i++) { Vector3 P(int k) { float t = k / 6f; return new(0, t * 0.72f, 0.02f - 0.26f * t * t); } Box(P(i), P(i + 1), 0.03f, 0.03f); }
                break;
            case Held.Staff: Box(new(0, 0, -0.95f), new(0, 0, 0.75f), 0.035f, 0.035f); Box(new(0, 0, 0.75f), new(0, 0, 0.87f), 0.10f, 0.10f); break;
            case Held.Wand: Box(new(0, 0, -0.05f), new(0, 0, 0.30f), 0.02f, 0.02f); break;
            case Held.Shield: Box(new(0, 0, 0.05f), new(0, 0, 0.08f), 0.5f, 0.65f); break;
            case Held.Dagger: Box(new(0, 0, -0.06f), new(0, 0, 0.05f), 0.028f, 0.028f); Box(new(0, 0, 0.05f), new(0, 0, 0.065f), 0.03f, 0.10f); Box(new(0, 0, 0.065f), new(0, 0, 0.32f), 0.010f, 0.035f); break;
            case Held.Blade: Box(new(0, 0, -0.10f), new(0, 0, 0.07f), 0.03f, 0.03f); Box(new(0, 0, 0.07f), new(0, 0, 0.09f), 0.04f, 0.20f); Box(new(0, 0, 0.09f), new(0, 0, 0.85f), 0.012f, 0.055f); break;
            case Held.GreatBlade: Box(new(0, 0, -0.26f), new(0, 0, 0.08f), 0.035f, 0.035f); Box(new(0, 0, 0.08f), new(0, 0, 0.11f), 0.05f, 0.28f); Box(new(0, 0, 0.11f), new(0, 0, 1.20f), 0.018f, 0.09f); break;
        }
        return ([.. at], [.. normal]);
    }
}
