using System.Numerics;
using static System.MathF;

namespace Sapien.Foes;

/// <summary>Arms and legs that reach for something.</summary>
static class Limbs
{
    /// <summary>
    /// Two bones and what hangs on them: the end goes to <paramref name="to"/> as far as the limb reaches, the joint between points to
    /// <paramref name="pole"/> (at rest: <paramref name="restPole"/>). Without a turn for the end it goes on in the line of the lower bone.
    /// </summary>
    public static void Reach(Vector3[] at, Quaternion[] turn, Vector3[] r, int upper, Vector3 to, Quaternion end, Vector3 pole, Vector3 restPole)
    {
        Vector3 a = r[upper + 1] - r[upper], b = r[upper + 2] - r[upper + 1], s = at[upper], d = to - s;
        float la = a.Length(), lb = b.Length(), far = Math.Clamp(d.Length(), Abs(la - lb) + 0.02f, (la + lb) * 0.9985f);
        d = Maths.Unit(d, -Vector3.UnitY);
        Vector3 p = pole - d * Vector3.Dot(pole, d);
        p = p.LengthSquared() > 1e-5f ? Vector3.Normalize(p) : Maths.Unit(Vector3.Cross(d, Vector3.UnitX), Vector3.UnitZ);
        float c = (la * la + far * far - lb * lb) / (2f * la * far);
        Vector3 joint = s + d * (la * c) + p * (la * Sqrt(Math.Max(0f, 1f - c * c))), hand = s + d * far;
        Vector3 n0 = Vector3.Cross(r[upper + 2] - r[upper], restPole), n = Vector3.Cross(d, p);
        turn[upper] = Turned(a, n0, joint - s, n);
        turn[upper + 1] = Turned(b, n0, hand - joint, n);
        at[upper + 1] = joint; at[upper + 2] = hand;
        turn[upper + 2] = end == default ? turn[upper + 1] : end;
    }

    /// <summary>The turn that brings one pair of ways (the first exactly, the second as near as it goes) to another.</summary>
    public static Quaternion Turned(Vector3 a, Vector3 u, Vector3 to, Vector3 toUp)
    {
        a = Vector3.Normalize(a); to = Vector3.Normalize(to);
        u = Maths.Unit(u - a * Vector3.Dot(u, a), Perp(a)); toUp = Maths.Unit(toUp - to * Vector3.Dot(toUp, to), Perp(to));
        Vector3 s = Vector3.Cross(a, u), t = Vector3.Cross(to, toUp);
        // rows: where x, y and z go
        Vector3 x = to * a.X + toUp * u.X + t * s.X, y = to * a.Y + toUp * u.Y + t * s.Y, z = to * a.Z + toUp * u.Z + t * s.Z;
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f)));
    }

    static Vector3 Perp(Vector3 a) => Vector3.Normalize(Vector3.Cross(a, Abs(a.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
}
