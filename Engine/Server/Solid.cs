using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using JoltPhysicsSharp;
using Sapien;

namespace NetLab
{
    /// <summary>
    /// The solid world of the server's test maps: boxes, on Jolt. Any number of threads may ask at once. <see cref="Boxes"/> answers first
    /// whether anything is near at all, which most of a player's questions end with. The binding wants query transforms transposed:
    /// without that every query silently runs at the world's origin (SelfTest checks it).
    /// </summary>
    sealed class Solid : ISolids
    {
        /// <summary>The map in use.</summary>
        public static Solid World;
        readonly PhysicsSystem _system; [ThreadStatic] static List<ShapeCastResult> t_hits; [ThreadStatic] static List<CollideShapeResult> t_overlaps;
        static readonly ConcurrentDictionary<(float, float), Shape> s_capsules = new(); static readonly Shape s_dot; static readonly ShapeCastSettings s_cast; static readonly CollideShapeSettings s_collide;
        static Solid() { Foundation.Init(false); s_dot = new SphereShape(.002f); s_cast = new() { BackFaceModeTriangles = BackFaceMode.CollideWithBackFaces }; s_collide = new() { BackFaceMode = BackFaceMode.CollideWithBackFaces }; }

        public Solid(int most = 8192)
        {
            Boxes.Clear(); var pairs = new ObjectLayerPairFilterTable(2); pairs.EnableCollision(0, 1); var broad = new BroadPhaseLayerInterfaceTable(2, 2); broad.MapObjectToBroadPhaseLayer(0, 0); broad.MapObjectToBroadPhaseLayer(1, 1);
            _system = new PhysicsSystem(new PhysicsSystemSettings { MaxBodies = most, MaxBodyPairs = 1024, MaxContactConstraints = 1024, ObjectLayerPairFilter = pairs, BroadPhaseLayerInterface = broad, ObjectVsBroadPhaseLayerFilter = new ObjectVsBroadPhaseLayerFilterTable(broad, 2, pairs, 2) });
        }
        /// <summary>First tipped by pitch, then turned by yaw, in degrees.</summary>
        public static Quaternion Turned(float pitch, float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Maths.ToRadians) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * Maths.ToRadians);
        public void Box(Vector3 centre, Vector3 half, Quaternion q) { Boxes.Add(centre, half, q); _system.BodyInterface.CreateAndAddBody(new BodyCreationSettings(new BoxShape(half, 0f), centre, q, MotionType.Static, (ObjectLayer)0), Activation.DontActivate); }
        public void Finish() { _system.OptimizeBroadPhase(); Boxes.Build(); World = this; }

        static bool Near(Vector3 a, Vector3 b, float r, Vector3 way) { var e = new Vector3(r); return Boxes.Any(Vector3.Min(a, b) + Vector3.Min(way, default) - e, Vector3.Max(a, b) + Vector3.Max(way, default) + e); }
        static Shape Capsule(float r, float h) => s_capsules.TryGetValue((r, h), out var s) ? s : s_capsules.GetOrAdd((r, h), new CapsuleShape(h / 2, r));
        bool Sweep(Shape shape, Vector3 at, Vector3 way, float far, out Touch hit)
        {
            var hits = t_hits ??= new(); hits.Clear(); hit = default;
            _system.NarrowPhaseQueryNoLock.CastShape(shape, Matrix4x4.Transpose(Matrix4x4.CreateTranslation(at)), way * far, s_cast, at, CollisionCollectorType.ClosestHit, hits, null, null, null, null); if (hits.Count == 0) return false;
            var r = hits[0]; hit = new Touch { Far = r.Fraction * far, Normal = -Vector3.Normalize(r.PenetrationAxis), Point = at + r.ContactPointOn2 }; return true;
        }
        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) { hit = default; return Near(a, b, radius, way * far) && Sweep(Capsule(radius, (b - a).Length()), (a + b) / 2, way, far, out hit); }
        public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) { hit = default; return Near(from, from, .002f, way * far) && Sweep(s_dot, from, way, far, out hit); }
        /// <summary>A ray in the map in use.</summary>
        public static bool Hit(Vector3 from, Vector3 way, out Touch hit, float far) => World.Ray(from, way, far, out hit);
        public static bool Hit(Vector3 from, Vector3 way, float far) => World.Ray(from, way, far, out _);
        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
        {
            if (!Near(a, b, radius, default)) return 0; var found = t_overlaps ??= new(); found.Clear(); var at = (a + b) / 2; var one = Vector3.One; int n = 0;
            _system.NarrowPhaseQueryNoLock.CollideShape(Capsule(radius, (b - a).Length()), one, Matrix4x4.Transpose(Matrix4x4.CreateTranslation(at)), s_collide, at, CollisionCollectorType.ClosestHit, found, null, null, null, null);
            foreach (var h in found) if (h.PenetrationDepth > 0 && n < into.Length) into[n++] = new Push { Way = -Vector3.Normalize(h.PenetrationAxis), Depth = h.PenetrationDepth }; return n;
        }
        public bool Ready(Vector3 at, float around) => true;
    }
}
