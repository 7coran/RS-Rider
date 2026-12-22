using System.Numerics;
using System.Runtime.CompilerServices;

namespace Rider.Body;

/// <summary>The points that are followed. Left and right are the player's own.</summary>
public enum Joint : byte { Nose, EyeL, EyeR, EarL, EarR, ShoulderL, ShoulderR, ElbowL, ElbowR, WristL, WristR, HipL, HipR, KneeL, KneeR, AnkleL, AnkleR }

[InlineArray(Skeleton.Count)] public struct Joints { Vector3 first; }

/// <summary>One person in one picture: where each joint is in pixels (y down) and, in Z, how sure that is.</summary>
public struct Skeleton
{
    public const int Count = 17;
    /// <summary>Below this a joint is a guess.</summary>
    public const float Sure = .35f;
    public Joints At;
    /// <summary>Seconds on the clock of the camera, at the middle of the exposure as well as it is known.</summary>
    public double Time;

    public Vector3 this[Joint j] { readonly get => At[(int)j]; set => At[(int)j] = value; }
    public readonly bool Has(Joint j) => At[(int)j].Z >= Sure;
    public readonly bool Has(Joint a, Joint b) => Has(a) && Has(b);
    public readonly Vector2 Point(Joint j) => new(At[(int)j].X, At[(int)j].Y);
    public readonly Vector2 Middle(Joint a, Joint b) => (Point(a) + Point(b)) / 2;
    public readonly Vector2 Hips => Middle(Joint.HipL, Joint.HipR);
    public readonly Vector2 Shoulders => Middle(Joint.ShoulderL, Joint.ShoulderR);

    /// <summary>The smallest box round all sure joints, or an empty one.</summary>
    public readonly Box Around()
    {
        var a = new Vector2(float.MaxValue); var b = new Vector2(float.MinValue); var n = 0;
        for (var i = 0; i < Count; i++) if (At[i].Z >= .3f) { var p = new Vector2(At[i].X, At[i].Y); a = Vector2.Min(a, p); b = Vector2.Max(b, p); n++; }
        return n >= 5 ? new(a, b) : default;
    }
}

public readonly record struct Box(Vector2 A, Vector2 B)
{
    public Vector2 Middle => (A + B) / 2;
    public Vector2 Size => B - A;
    public bool Empty => B.X <= A.X || B.Y <= A.Y;
    public float Area => Empty ? 0 : Size.X * Size.Y;
    public float Shared(Box o) => new Box(Vector2.Max(A, o.A), Vector2.Min(B, o.B)).Area;
    /// <summary>1 the same box, 0 apart.</summary>
    public float Same(Box o) { var s = Shared(o); return s <= 0 ? 0 : s / (Area + o.Area - s); }
}
