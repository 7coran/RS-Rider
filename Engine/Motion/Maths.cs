using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sapien.Motion;

/// <summary>Turns are System.Numerics quaternions; <c>a * b</c> turns by b first. Axes: x right, y up, z ahead. Angles are in degrees.</summary>
static class Maths
{
    public const float Rad = MathF.PI / 180f, Deg = 180f / MathF.PI, Tau = 2f * MathF.PI;

    public static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Clamp01(t);
    public static float Share(float from, float to, float x) => Clamp01((x - from) / (to - from));
    public static float Smooth(float x) { x = Clamp01(x); return x * x * (3f - 2f * x); }
    public static float Towards(float a, float b, float step) => MathF.Abs(b - a) <= step ? b : a + MathF.CopySign(step, b - a);
    /// <summary>How far to go towards a target in <paramref name="dt"/> seconds at <paramref name="rate"/> a second, whatever the frame rate.</summary>
    public static float Ease(float rate, float dt) => 1f - MathF.Exp(-rate * dt);
    public static float Wrap(float x) => x - MathF.Floor(x);
    /// <summary>The shortest way from one heading to another.</summary>
    public static float Turned(float from, float to) { float d = (to - from) / 360f; return (d - MathF.Round(d)) * 360f; }

    public static Quaternion X(float degrees) { var (s, c) = MathF.SinCos(degrees * 0.5f * Rad); return new(s, 0f, 0f, c); }
    public static Quaternion Y(float degrees) { var (s, c) = MathF.SinCos(degrees * 0.5f * Rad); return new(0f, s, 0f, c); }
    public static Quaternion Z(float degrees) { var (s, c) = MathF.SinCos(degrees * 0.5f * Rad); return new(0f, 0f, s, c); }
    public static Quaternion About(Vector3 unit, float degrees) => Quaternion.CreateFromAxisAngle(unit, degrees * Rad);

    /// <summary>Mixes two turns the short way round. Straight line and normalized: next to a true arc only the timing differs, by a hair.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Quaternion Mix(Quaternion a, Quaternion b, float t)
    {
        Vector4 x = Unsafe.BitCast<Quaternion, Vector4>(a), y = Unsafe.BitCast<Quaternion, Vector4>(b);
        if (Vector4.Dot(x, y) < 0f) y = -y;
        x += (y - x) * t;
        return Unsafe.BitCast<Vector4, Quaternion>(x / MathF.Sqrt(Vector4.Dot(x, x)));
    }

    public static Quaternion Part(Quaternion q, float share) => Mix(Quaternion.Identity, q, share);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Turn(Quaternion q, Vector3 v)
    {
        var u = new Vector3(q.X, q.Y, q.Z);
        var t = 2f * Vector3.Cross(u, v);
        return v + q.W * t + Vector3.Cross(u, t);
    }

    /// <summary>The shortest turn that brings one direction to another.</summary>
    public static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        float l = MathF.Sqrt(a.LengthSquared() * b.LengthSquared());
        if (l < 1e-12f) return Quaternion.Identity;
        float w = l + Vector3.Dot(a, b);
        if (w < 1e-6f * l) // straight back: any axis across will do
        {
            var across = Vector3.Cross(a, MathF.Abs(a.X) < MathF.Abs(a.Y) ? Vector3.UnitX : Vector3.UnitY);
            return new(Vector3.Normalize(across), 0f);
        }
        return Quaternion.Normalize(new(Vector3.Cross(a, b), w));
    }

    public static float Angle(Vector3 a, Vector3 b)
    {
        float l = MathF.Sqrt(a.LengthSquared() * b.LengthSquared());
        return l < 1e-12f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / l, -1f, 1f)) * Deg;
    }

    public static Vector3 AtMost(Vector3 v, float length) { float l = v.Length(); return l > length ? v * (length / l) : v; }
}

/// <summary>Three rows of a 3x4 matrix, as the card reads bones.</summary>
public struct Rows
{
    public Vector4 X, Y, Z;
    public readonly Vector3 Move(Vector3 p) { var v = new Vector4(p, 1f); return new(Vector4.Dot(X, v), Vector4.Dot(Y, v), Vector4.Dot(Z, v)); }
    /// <summary>First <paramref name="b"/>, then this.</summary>
    public readonly Rows After(in Rows b) { var last = Vector4.UnitW; return new() { X = X.X * b.X + X.Y * b.Y + X.Z * b.Z + X.W * last, Y = Y.X * b.X + Y.Y * b.Y + Y.Z * b.Z + Y.W * last, Z = Z.X * b.X + Z.Y * b.Y + Z.Z * b.Z + Z.W * last }; }
}
