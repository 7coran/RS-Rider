using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Sapien.Engine;

/// <summary>
/// What stands still, in the form the card's ray units search: one tree for every shape, and one over all placed things. The parts of a thing (one for
/// each material) share one tree: as things of their own they would lie in the same box, and every ray through it would have to search them all.
/// </summary>
sealed unsafe class RayScene
{
    public readonly AccelerationStructureKHR World;
    public readonly int Shapes, Placed;
    /// <summary>How much memory the trees take.</summary>
    public ulong Bytes { get; private set; }
    /// <summary>The object of each part: a hit's own number of its thing plus the part's number in it.</summary>
    public readonly ulong Parts;

    /// <summary>What loads round the camera, in a scene that does.</summary>
    public readonly RayStream? Coming;
    public readonly RayBodies? Bodies;

    readonly Gpu _g; readonly Vk _vk; readonly KhrAccelerationStructure _rays;

    /// <param name="level">The level of detail that rays meet, or the nearest there is.</param>
    /// <param name="trees">False: nobody will send a ray, for the bounced light was worked out ahead. Then no tree is made, and only the blocks for people's bones are kept.</param>
    public RayScene(Gpu gpu, Scene scene, ulong vertices, ulong triangles, int level, bool trees = true)
    {
        (_g, _vk) = (gpu, gpu.Vk); _rays = null!;
        if (!trees) { if (scene.Moving.Length > 0 && scene.BodyObjects > 0) Bodies = new(gpu, scene, gpu.Room(RayBodies.Most * RayBodies.Blocks * 64).Address, 0); return; }
        if (!_vk.TryGetDeviceExtension(gpu.Instance, gpu.Device, out _rays)) throw new InvalidOperationException("No ray tracing");
        var deepest = new Dictionary<uint, int>();
        for (int i = 0; i < scene.Still; i++)
        {
            var b = scene.BoundsList[i];
            if (b.Group == Scene.None) continue;
            int l = BitOperations.TrailingZeroCount(b.Levels);
            // the wanted one, else the next finer, else the finest there is
            if (!deepest.TryGetValue(b.Group, out int best) || (l <= level ? best > level || l > best : l < best)) deepest[b.Group] = l;
        }
        var things = new Dictionary<(Vector4, Vector4, Vector4, uint Mask), List<uint>>();
        for (int i = 0; i < scene.Still; i++)
        {
            var o = scene.Objects[i]; var b = scene.BoundsList[i];
            if ((o.Flags & Scene.OnlyShadow) != 0 || o.TriangleCount == 0 || scene.NoRays.Contains(i) || b.Group != Scene.None && BitOperations.TrailingZeroCount(b.Levels) != deepest[b.Group]) continue;
            // a window is two sheets, one for each side: light passes one of them
            var look = scene.Materials[(int)o.Material];
            if (look.Kind == Scene.WindowGlass && scene.Finished is { } house && (house.Paints[(int)look.Extra].Flags & Scene.OutOfDoors) != 0) continue;
            var key = (o.X, o.Y, o.Z, look.Pad0 == 1 ? 2u : 1u);        // glass apart: rays may ask for walls alone
            if (!things.TryGetValue(key, out var parts)) things[key] = parts = [];
            parts.Add((uint)i);
        }

        var made = new Dictionary<string, ulong>();
        var instances = new List<AccelerationStructureInstanceKHR>();
        var objects = new List<uint>();
        foreach (var (key, parts) in things)
        {
            parts.Sort((a, b) => scene.Objects[(int)a].Triangles.CompareTo(scene.Objects[(int)b].Triangles));
            string kind = string.Join(' ', parts.Select(i => scene.Objects[(int)i].Triangles));
            if (!made.TryGetValue(kind, out ulong shape)) made[kind] = shape = Shape(scene, parts, vertices, triangles);
            var instance = new AccelerationStructureInstanceKHR { InstanceCustomIndex = (uint)objects.Count, Mask = key.Mask, AccelerationStructureReference = shape };
            var rows = instance.Transform.Matrix;
            for (int k = 0; k < 4; k++) (rows[k], rows[4 + k], rows[8 + k]) = (key.Item1[k], key.Item2[k], key.Item3[k]);
            instances.Add(instance);
            objects.AddRange(parts);
        }
        uint own = (uint)objects.Count;
        if (scene.Stream is { } stream) for (uint i = 0; i < scene.Objects.Count + stream.ObjectRoom; i++) objects.Add(i);     // these come one by one
        if (objects.Count >= 1 << 23) throw new InvalidOperationException("More parts than a ray can tell apart");
        (Shapes, Placed, Parts) = (made.Count, instances.Count, gpu.Put(objects).Address);
        bool people = scene.Moving.Length > 0 && scene.BodyObjects > 0;
        if (scene.Stream != null || people)
        {
            World = (Coming = new(gpu, scene, _rays, vertices, triangles, instances, own)).World;
            if (people)
            {
                var (at, tris) = RayBodies.Rounded();
                Bodies = new(gpu, scene, Coming.Listed, Tree([Triangles(gpu.Put<Vector3>(at).Address, 12, (uint)at.Length, gpu.Put<uint>(tris).Address)], [(uint)tris.Length / 3]));
            }
            return;
        }
        var placed = gpu.Put(instances);
        var all = new AccelerationStructureGeometryKHR { SType = StructureType.AccelerationStructureGeometryKhr, GeometryType = GeometryTypeKHR.InstancesKhr };
        all.Geometry.Instances = new() { SType = StructureType.AccelerationStructureGeometryInstancesDataKhr, Data = new() { DeviceAddress = placed.Address } };
        (World, var room) = Build([all], [(uint)instances.Count], AccelerationStructureTypeKHR.TopLevelKhr, false);
        Bytes += room.Size;
        gpu.Free(placed);
    }

    /// <summary>One tree over several parts, squeezed to the room it really needs.</summary>
    ulong Shape(Scene scene, List<uint> parts, ulong vertices, ulong triangles)
    {
        var geometry = new AccelerationStructureGeometryKHR[parts.Count];
        var counts = new uint[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            var o = scene.Objects[(int)parts[i]];
            counts[i] = o.TriangleCount;
            geometry[i] = Triangles(vertices, (ulong)sizeof(Vertex), (uint)scene.Vertices.Count, triangles + o.Triangles * 12ul);
        }
        return Tree(geometry, counts);
    }

    static AccelerationStructureGeometryKHR Triangles(ulong corners, ulong stride, uint count, ulong indices)
    {
        var g = new AccelerationStructureGeometryKHR { SType = StructureType.AccelerationStructureGeometryKhr, GeometryType = GeometryTypeKHR.TrianglesKhr, Flags = GeometryFlagsKHR.OpaqueBitKhr };
        g.Geometry.Triangles = new()
        {
            SType = StructureType.AccelerationStructureGeometryTrianglesDataKhr, VertexFormat = Format.R32G32B32Sfloat, VertexData = new() { DeviceAddress = corners }, VertexStride = stride,
            MaxVertex = count - 1, IndexType = IndexType.Uint32, IndexData = new() { DeviceAddress = indices },
        };
        return g;
    }

    ulong Tree(AccelerationStructureGeometryKHR[] geometry, uint[] counts)
    {
        var (tree, room) = Build(geometry, counts, AccelerationStructureTypeKHR.BottomLevelKhr, true);
        Bytes += room.Size;
        var where = new AccelerationStructureDeviceAddressInfoKHR { SType = StructureType.AccelerationStructureDeviceAddressInfoKhr, AccelerationStructure = tree };
        return _rays.GetAccelerationStructureDeviceAddress(_g.Device, &where);
    }

    (AccelerationStructureKHR, Memory) Build(AccelerationStructureGeometryKHR[] geometry, uint[] counts, AccelerationStructureTypeKHR type, bool squeeze)
    {
        fixed (AccelerationStructureGeometryKHR* g = geometry)
        fixed (uint* n = counts)
        {
            var info = new AccelerationStructureBuildGeometryInfoKHR
            {
                SType = StructureType.AccelerationStructureBuildGeometryInfoKhr, Type = type, Mode = BuildAccelerationStructureModeKHR.BuildKhr, GeometryCount = (uint)geometry.Length, PGeometries = g,
                Flags = BuildAccelerationStructureFlagsKHR.PreferFastTraceBitKhr | (squeeze ? BuildAccelerationStructureFlagsKHR.AllowCompactionBitKhr : 0),
            };
            var size = new AccelerationStructureBuildSizesInfoKHR { SType = StructureType.AccelerationStructureBuildSizesInfoKhr };
            _rays.GetAccelerationStructureBuildSizes(_g.Device, AccelerationStructureBuildTypeKHR.DeviceKhr, &info, n, &size);
            var (tree, room) = Make(size.AccelerationStructureSize, type);
            const ulong Even = 256;
            var scratch = _g.Room(size.BuildScratchSize + Even);
            info.DstAccelerationStructure = tree;
            info.ScratchData.DeviceAddress = (scratch.Address + Even - 1) & ~(Even - 1);
            var ranges = new AccelerationStructureBuildRangeInfoKHR[counts.Length];
            for (int i = 0; i < counts.Length; i++) ranges[i].PrimitiveCount = counts[i];
            QueryPool pool = default;
            if (squeeze)
            {
                var ask = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = QueryType.AccelerationStructureCompactedSizeKhr, QueryCount = 1 };
                Gpu.Check(_vk.CreateQueryPool(_g.Device, &ask, null, out pool));
            }
            fixed (AccelerationStructureBuildRangeInfoKHR* r = ranges)
            {
                var pointer = r; var i = info;
                _g.Once(c =>
                {
                    var j = i; var p = pointer; var t = tree;
                    _rays.CmdBuildAccelerationStructures(c, 1, &j, &p);
                    _g.Wait(c);
                    if (!squeeze) return;
                    _vk.ResetQueryPool(_g.Device, pool, 0, 1);
                    _rays.CmdWriteAccelerationStructuresProperties(c, 1, &t, QueryType.AccelerationStructureCompactedSizeKhr, pool, 0);
                });
            }
            _g.Free(scratch);
            if (!squeeze) return (tree, room);

            ulong small = 0;
            Gpu.Check(_vk.GetQueryPoolResults(_g.Device, pool, 0, 1, 8, &small, 8, QueryResultFlags.Result64Bit | QueryResultFlags.ResultWaitBit));
            _vk.DestroyQueryPool(_g.Device, pool, null);
            if (small == 0 || small >= size.AccelerationStructureSize) return (tree, room);
            var (less, little) = Make(small, type);
            _g.Once(c =>
            {
                var copy = new CopyAccelerationStructureInfoKHR { SType = StructureType.CopyAccelerationStructureInfoKhr, Src = tree, Dst = less, Mode = CopyAccelerationStructureModeKHR.CompactKhr };
                _rays.CmdCopyAccelerationStructure(c, &copy);
                _g.Wait(c);
            });
            _rays.DestroyAccelerationStructure(_g.Device, tree, null);
            _g.Free(room);
            return (less, little);
        }
    }

    (AccelerationStructureKHR, Memory) Make(ulong size, AccelerationStructureTypeKHR type)
    {
        var room = _g.Room(size);
        var make = new AccelerationStructureCreateInfoKHR { SType = StructureType.AccelerationStructureCreateInfoKhr, Buffer = room.Buffer, Size = size, Type = type };
        Gpu.Check(_rays.CreateAccelerationStructure(_g.Device, &make, null, out var tree));
        return (tree, room);
    }
}
