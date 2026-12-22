using System;
using System.Numerics;

namespace Sapien.Combat
{
    /// <summary>A capsule: segment A-B swept by a sphere of <see cref="Radius"/>.</summary>
    public struct HitCapsule
    {
        public Vector3 A;
        public Vector3 B;
        public float Radius;

        public HitCapsule(Vector3 a, Vector3 b, float radius)
        {
            A = a;
            B = b;
            Radius = radius;
        }

        public static HitCapsule Lerp(in HitCapsule from, in HitCapsule to, float t) =>
            new HitCapsule(Maths.Mix(from.A, to.A, t), Maths.Mix(from.B, to.B, t), Maths.Mix(from.Radius, to.Radius, t));
    }

    /// <summary>
    /// Analytic capsule queries for lag-compensated hit detection. They run against rewound hitbox
    /// capsules that exist only as data (no colliders, no physics scene), so they're cheap and allocation free.
    /// </summary>
    public static class CapsuleMath
    {
        /// <summary>Closest point to <paramref name="p"/> on segment a-b.</summary>
        public static Vector3 ClosestPointOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len2 = Vector3.Dot(ab, ab);
            if (len2 < 1e-12f) return a;
            float t = Maths.Clamp01(Vector3.Dot(p - a, ab) / len2);
            return a + ab * t;
        }

        /// <summary>
        /// Ray (origin, unit dir) against a capsule. Returns the entry distance in [0, maxDistance] or -1.
        /// A ray starting inside the capsule hits at distance 0.
        /// </summary>
        public static float Raycast(Vector3 origin, Vector3 dir, float maxDistance, in HitCapsule c)
        {
            float r = c.Radius;
            if (Vector3.DistanceSquared(origin, ClosestPointOnSegment(origin, c.A, c.B)) <= r * r) return 0f;

            Vector3 ba = c.B - c.A;
            Vector3 oa = origin - c.A;
            float baba = Vector3.Dot(ba, ba);
            float bard = Vector3.Dot(ba, dir);
            float baoa = Vector3.Dot(ba, oa);
            float rdoa = Vector3.Dot(dir, oa);
            float oaoa = Vector3.Dot(oa, oa);
            float a = baba - bard * bard;
            float t = -1f;

            if (a > 1e-8f)
            {
                // infinite cylinder, then reject hits outside the segment's span
                float b = baba * rdoa - baoa * bard;
                float cc = baba * oaoa - baoa * baoa - r * r * baba;
                float h = b * b - a * cc;
                if (h < 0f) return -1f;
                float tc = (-b - MathF.Sqrt(h)) / a;
                float y = baoa + tc * bard;
                if (y > 0f && y < baba) t = tc;
            }

            if (t < 0f)
            {
                // the end spheres
                float ts = SphereRay(origin, dir, c.A, r);
                float tb = SphereRay(origin, dir, c.B, r);
                if (tb >= 0f && (ts < 0f || tb < ts)) ts = tb;
                t = ts;
            }
            return t >= 0f && t <= maxDistance ? t : -1f;
        }

        /// <summary>Ray against a sphere: entry distance or -1 (origin assumed outside).</summary>
        public static float SphereRay(Vector3 origin, Vector3 dir, Vector3 center, float r)
        {
            Vector3 oc = origin - center;
            float b = Vector3.Dot(oc, dir);
            float c = Vector3.Dot(oc, oc) - r * r;
            float h = b * b - c;
            if (h < 0f) return -1f;
            float t = -b - MathF.Sqrt(h);
            return t >= 0f ? t : -1f;
        }

        /// <summary>Sphere of <paramref name="radius"/> swept along a ray: same as a ray against the capsule grown by the radius.</summary>
        public static float SphereSweep(Vector3 origin, Vector3 dir, float radius, float maxDistance, in HitCapsule c) =>
            Raycast(origin, dir, maxDistance, new HitCapsule(c.A, c.B, c.Radius + radius));

        /// <summary>Outward surface normal of the capsule at (or nearest to) <paramref name="point"/>.</summary>
        public static Vector3 Normal(Vector3 point, in HitCapsule c)
        {
            Vector3 n = point - ClosestPointOnSegment(point, c.A, c.B);
            float len = n.Length();
            return len > 1e-6f ? n / len : new Vector3(0f, 1f, 0f);
        }

        /// <summary>Squared distance between segments p1-q1 and p2-q2 (Ericson, Real-Time Collision Detection 5.1.9).</summary>
        public static float SegmentSegmentDistanceSq(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            const float eps = 1e-10f;
            if (a <= eps && e <= eps) return Vector3.Dot(r, r);
            if (a <= eps)
            {
                s = 0f;
                t = Maths.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = Maths.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Maths.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Maths.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Maths.Clamp01((b - c) / a); }
                }
            }
            Vector3 diff = (p1 + d1 * s) - (p2 + d2 * t);
            return Vector3.Dot(diff, diff);
        }

        public static bool CapsulesOverlap(in HitCapsule x, in HitCapsule y)
        {
            float r = x.Radius + y.Radius;
            return SegmentSegmentDistanceSq(x.A, x.B, y.A, y.B) <= r * r;
        }

        public static Vector3 ToVector3(this Vector3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
