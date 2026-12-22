using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using JoltPhysicsSharp;
using JoltShape = JoltPhysicsSharp.Shape;

namespace Sapien.World;

/// <summary>One heap of triangles that never changes, as a small Jolt world of its own. Any number of threads may ask it.</summary>
sealed unsafe class Block : IDisposable
{
    public required PhysicsSystem System;
    public required MeshShape Mesh;
    public required BodyID Body;
    /// <summary>When it was dropped; see <see cref="LevelSolids"/>.</summary>
    public long Left;

    // The library keeps all its worlds in one table without a lock: two made at the same moment crashed on Windows and hung on Linux. So they
    // are made one at a time and never freed, but used again for the next district. What a world is told about its layers it only points at,
    // so these live as long as the program; they never change and all worlds share them.
    static readonly object s_making = new();
    static readonly ConcurrentBag<PhysicsSystem> s_spare = [];
    static readonly ObjectLayerPairFilterTable s_pairs;
    static readonly BroadPhaseLayerInterfaceTable s_broad;
    static readonly ObjectVsBroadPhaseLayerFilterTable s_against;

    static Block()
    {
        Foundation.Init(false);
        s_pairs = new(1);
        s_broad = new(1, 1);
        s_broad.MapObjectToBroadPhaseLayer(0, 0);
        s_against = new(s_broad, 1, s_pairs, 1);
    }

    // JoltPhysicsSharp 2.19 forgets that settings are its own to free: every dropped district left all its triangles behind.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_OwnsHandle")]
    static extern void Owns(NativeObject what, bool yes);

    /// <summary>Each triangle's user data is its <see cref="Surface"/>.</summary>
    public static Block Of(Span<Vector3> points, Span<IndexedTriangle> triangles)
    {
        using var settings = new MeshShapeSettings(points, triangles) { PerTriangleUserData = true };
        Owns(settings, true);
        var mesh = new MeshShape(settings);
        using var body = new BodyCreationSettings(mesh, Vector3.Zero, Quaternion.Identity, MotionType.Static, (ObjectLayer)0);
        Owns(body, true);
        if (!s_spare.TryTake(out var system))
            lock (s_making)
                system = new(new PhysicsSystemSettings
                {
                    MaxBodies = 8, NumBodyMutexes = 1, MaxBodyPairs = 8, MaxContactConstraints = 8, ObjectLayerPairFilter = s_pairs,
                    BroadPhaseLayerInterface = s_broad, ObjectVsBroadPhaseLayerFilter = s_against,
                });
        var id = system.BodyInterface.CreateAndAddBody(body, Activation.DontActivate);
        system.OptimizeBroadPhase();
        return new() { System = system, Mesh = mesh, Body = id };
    }

    public void Dispose()
    {
        System.BodyInterface.RemoveAndDestroyBody(Body);
        Mesh.Dispose();
        s_spare.Add(System);
    }

    static readonly ShapeCastSettings s_cast = new() { BackFaceModeTriangles = BackFaceMode.IgnoreBackFaces };
    static readonly CollideShapeSettings s_collide = new() { BackFaceMode = BackFaceMode.IgnoreBackFaces };

    /// <summary>The capsules in use, by radius and height. Bodies come in a handful of sizes, so this stays tiny.</summary>
    [ThreadStatic] static Dictionary<(float, float), JoltShape>? s_capsules;

    /// <summary>An upright capsule; <paramref name="height"/> lies between the centres of its round ends.</summary>
    public static JoltShape Capsule(float radius, float height)
    {
        var all = s_capsules ??= [];
        if (!all.TryGetValue((radius, height), out var s)) all[(radius, height)] = s = height > 1e-4f ? new CapsuleShape(height / 2, radius) : new SphereShape(radius);
        return s;
    }

    struct Found<T> where T : unmanaged { public T Hit; public bool Any; }

    // Jolt calls these with ever nearer (deeper) hits; what they return is how near the next one has to be.
    [UnmanagedCallersOnly]
    static float Nearest(IntPtr best, ShapeCastResult* r) { *(Found<ShapeCastResult>*)best = new() { Hit = *r, Any = true }; return r->Fraction > 0 ? r->Fraction : -r->PenetrationDepth; }
    [UnmanagedCallersOnly]
    static float Deepest(IntPtr best, CollideShapeResult* r) { *(Found<CollideShapeResult>*)best = new() { Hit = *r, Any = true }; return -r->PenetrationDepth; }

    // The library reads matrices by column, System.Numerics keeps them by row.
    static Matrix4x4 At(Vector3 p) => Matrix4x4.Transpose(Matrix4x4.CreateTranslation(p));

    /// <summary>Is something met before <paramref name="best"/>, a share of <paramref name="move"/>? Then it moves nearer; <see cref="Touch.Far"/> is left to the caller.</summary>
    public bool Cast(JoltShape shape, Vector3 at, Vector3 move, ref float best, out Touch hit)
    {
        Found<ShapeCastResult> found = default;
        System.NarrowPhaseQueryNoLock.CastShape(shape, At(at), move, s_cast, at, &Nearest, (IntPtr)(&found), null!, null!, null!, null!);
        ref var r = ref found.Hit;
        hit = default;
        if (!found.Any || r.Fraction >= best) return false;
        best = r.Fraction;
        hit = new() { Normal = -Vector3.Normalize(r.PenetrationAxis), Point = at + r.ContactPointOn2, Surface = (Surface)Mesh.GetTriangleUserData((uint)r.SubShapeID2) };
        return true;
    }

    public bool Overlap(JoltShape shape, Vector3 at, out Push push)
    {
        Found<CollideShapeResult> found = default;
        System.NarrowPhaseQueryNoLock.CollideShape(shape, Vector3.One, At(at), s_collide, at, &Deepest, (IntPtr)(&found), null!, null!, null!, null!);
        ref var r = ref found.Hit;
        push = default;
        if (!found.Any || r.PenetrationDepth <= 0) return false;
        push = new() { Way = -Vector3.Normalize(r.PenetrationAxis), Depth = r.PenetrationDepth };
        return true;
    }
}
