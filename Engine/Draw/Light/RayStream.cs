using System.Numerics;
using Sapien.Core;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Sapien.Engine;

/// <summary>
/// Rays for a level that loads round the camera: its things come and go here in the same frame as in the lists the card draws from. The trees of new shapes are
/// made on the way, some each frame, and the tree over everything again whenever something in it changed.
/// </summary>
sealed unsafe class RayStream
{
    public readonly AccelerationStructureKHR World;
    readonly Gpu _g; readonly Scene _scene; readonly KhrAccelerationStructure _rays; readonly ulong _vertices, _triangles; readonly uint _own;

    const uint More = 1 << 18;                      // places
    const ulong Block = 64 << 20, Unit = 256;       // trees are cut from large pieces of memory, in these steps
    /// <summary>Triangles whose trees are made in one frame at most, unless one shape alone has more.</summary>
    const uint Work = 200_000;
    sealed class Tree { public ulong Address; public AccelerationStructureKHR Handle; public int In; public uint At, Units, Count; public readonly List<Place> Places = []; }
    /// <summary>One thing that stands somewhere; At: where it is in the list the card gets, or -1 while its tree isn't made.</summary>
    sealed class Place { public AccelerationStructureInstanceKHR What; public uint Shape; public int At = -1; }
    readonly Dictionary<uint, Tree> _trees = [];                    // by the shape's first triangle
    readonly Queue<uint> _wanted = [];
    readonly List<(Memory memory, Room room)> _blocks = [];
    readonly Dictionary<uint, Place[]> _standing = [];              // by the first object
    readonly Queue<(ulong frame, Tree tree)> _leaving = [];
    // the card's list has no gaps: the last one moves into the place of one that goes
    readonly List<Place> _list = []; readonly SortedSet<int> _changed = [];
    int _sent; uint _bodies; readonly uint _most;
    Memory _instances, _scratch, _worldScratch; ulong _frame;
    /// <summary>Where the tree's list is, for RayBodies.</summary>
    public ulong Listed => _instances.Address;
    public int LiveTrees => _trees.Count(t => t.Value.Address != 0);
    public int LivePlaces => _list.Count;
    /// <summary>Shapes whose trees are still to be made.</summary>
    public int Wanted => _wanted.Count;
    public long TreeBytes { get; private set; }
    public long LiveTriangles => _trees.Sum(t => (long)t.Value.Count);

    /// <param name="still">What always stands.</param>
    /// <param name="own">Where the numbers of the scene's objects start in RayScene.Parts, each standing for itself.</param>
    public RayStream(Gpu gpu, Scene scene, KhrAccelerationStructure rays, ulong vertices, ulong triangles, List<AccelerationStructureInstanceKHR> still, uint own)
    {
        (_g, _scene, _rays, _vertices, _triangles, _own) = (gpu, scene, rays, vertices, triangles, own);
        _most = scene.Stream != null ? More : (uint)still.Count + RayBodies.Most * RayBodies.Blocks;
        _instances = gpu.Room(_most * (ulong)sizeof(AccelerationStructureInstanceKHR));
        foreach (var i in still) List(new() { What = i });
        _scratch = gpu.Room(32 << 20);
        if (scene.Stream is { } stream)
        {
            foreach (var (first, places) in stream.Standing) Come(first, places);
            stream.News.Clear(); stream.Heard = true;
        }

        var (all, info) = Everything(default, default);
        info.PGeometries = &all;
        var size = new AccelerationStructureBuildSizesInfoKHR { SType = StructureType.AccelerationStructureBuildSizesInfoKhr };
        uint most = _most;
        rays.GetAccelerationStructureBuildSizes(gpu.Device, AccelerationStructureBuildTypeKHR.DeviceKhr, &info, &most, &size);
        var make = new AccelerationStructureCreateInfoKHR { SType = StructureType.AccelerationStructureCreateInfoKhr, Buffer = gpu.Room(size.AccelerationStructureSize).Buffer, Size = size.AccelerationStructureSize, Type = AccelerationStructureTypeKHR.TopLevelKhr };
        Gpu.Check(rays.CreateAccelerationStructure(gpu.Device, &make, null, out World));
        _worldScratch = gpu.Room(size.BuildScratchSize + Unit);
        _sent = -1;         // made in the first frame, whatever is in it
    }

    /// <summary>The tree over all that stands. The caller sets the pointer to the geometry, which has to stay where it is.</summary>
    (AccelerationStructureGeometryKHR, AccelerationStructureBuildGeometryInfoKHR) Everything(AccelerationStructureKHR world, ulong scratch)
    {
        var all = new AccelerationStructureGeometryKHR { SType = StructureType.AccelerationStructureGeometryKhr, GeometryType = GeometryTypeKHR.InstancesKhr };
        all.Geometry.Instances = new() { SType = StructureType.AccelerationStructureGeometryInstancesDataKhr, Data = new() { DeviceAddress = _instances.Address } };
        return (all, new()
        {
            SType = StructureType.AccelerationStructureBuildGeometryInfoKhr, Type = AccelerationStructureTypeKHR.TopLevelKhr, Flags = BuildAccelerationStructureFlagsKHR.PreferFastTraceBitKhr, Mode = BuildAccelerationStructureModeKHR.BuildKhr,
            GeometryCount = 1, DstAccelerationStructure = world, ScratchData = new() { DeviceAddress = scratch },
        });
    }

    void List(Place p)
    {
        if (_list.Count >= More - RayBodies.Most * RayBodies.Blocks) return;            // more things than anybody can see: these do without bounced light
        p.At = _list.Count; _list.Add(p); _changed.Add(p.At);
    }

    void Come(uint first, RayPlace[] rays)
    {
        var places = _standing[first] = new Place[rays.Length];
        for (int i = 0; i < rays.Length; i++)
        {
            ref readonly var r = ref rays[i];
            if (!_trees.TryGetValue(r.Triangles, out var tree)) { _trees[r.Triangles] = tree = new() { Count = r.TriangleCount }; _wanted.Enqueue(r.Triangles); }
            var o = Scene.Rows(r.At);
            var what = new AccelerationStructureInstanceKHR { InstanceCustomIndex = _own + r.Object, Mask = _scene.Materials[(int)r.Material].Pad0 == 1 ? 2u : 1u, AccelerationStructureReference = tree.Address };
            var rows = what.Transform.Matrix;
            (rows[0], rows[1], rows[2], rows[3]) = (o.X.X, o.X.Y, o.X.Z, o.X.W);
            (rows[4], rows[5], rows[6], rows[7]) = (o.Y.X, o.Y.Y, o.Y.Z, o.Y.W);
            (rows[8], rows[9], rows[10], rows[11]) = (o.Z.X, o.Z.Y, o.Z.Z, o.Z.W);
            var place = places[i] = new() { What = what, Shape = r.Triangles };
            tree.Places.Add(place);
            if (tree.Address != 0) List(place);
        }
    }

    void Go(uint first)
    {
        if (!_standing.Remove(first, out var places)) return;
        foreach (var p in places)
        {
            // a shape nothing stands for needs no tree; its triangles may leave the card from now on
            var tree = _trees[p.Shape];
            tree.Places.Remove(p);
            if (tree.Places.Count == 0) { _trees.Remove(p.Shape); if (tree.Address != 0) _leaving.Enqueue((_frame, tree)); }
            if (p.At < 0) continue;
            var last = _list[^1];
            _list.RemoveAt(_list.Count - 1);
            if (last == p) continue;
            _list[p.At] = last; last.At = p.At; _changed.Add(p.At);
        }
    }

    /// <summary>Before any ray of this frame: takes over what the level has switched since the last one.</summary>
    /// <param name="inFlight">Frames the card may still be working on.</param>
    public void Frame(CommandBuffer c, uint inFlight, RayBodies? bodies, Vector3 eye, Action<uint> place)
    {
        _frame++;
        while (_leaving.TryPeek(out var old) && old.frame + inFlight < _frame)
        {
            _leaving.Dequeue();
            _rays.DestroyAccelerationStructure(_g.Device, old.tree.Handle, null);
            _blocks[old.tree.In].room.Give(old.tree.At, old.tree.Units); TreeBytes -= old.tree.Units * (long)Unit;
        }
        foreach (var n in _scene.Stream?.News ?? [])
        {
            if (n.Off != Scene.None) Go(n.Off);
            if (n.Rays.Length > 0) Come(n.On, n.Rays);
        }
        _scene.Stream?.News.Clear();

        uint work = 0; ulong scratch = 0;
        while (_wanted.TryPeek(out uint shape))
        {
            if (!_trees.TryGetValue(shape, out var tree) || tree.Address != 0) { _wanted.Dequeue(); continue; }
            if (work > 0 && work + tree.Count > Work) break;
            if (!Make(c, shape, tree, ref scratch)) break;
            _wanted.Dequeue(); work += tree.Count;
            if (tree.Address != 0) foreach (var one in tree.Places) { one.What.AccelerationStructureReference = tree.Address; List(one); }
        }
        uint n0 = bodies?.Pick(c, eye, (uint)_list.Count) ?? 0;
        if (_changed.Count == 0 && _sent == _list.Count && _bodies + n0 == 0) return;

        // only what changed goes over, in runs
        const int Run = 65536 / 64;         // what one command takes
        var run = stackalloc AccelerationStructureInstanceKHR[Run];
        int from = -1, to = -1;
        foreach (int i in _changed)
        {
            if (i >= _list.Count) break;
            if (from >= 0 && i <= to + 8 && i - from < Run) { to = i; continue; }
            Send(); from = to = i;
        }
        Send();
        _changed.Clear(); _sent = _list.Count; _bodies = n0;
        _g.Wait(c);
        if (n0 > 0) { place(bodies!.Count); }
        var (all, info) = Everything(World, Even(_worldScratch.Address));
        info.PGeometries = &all;
        var range = new AccelerationStructureBuildRangeInfoKHR { PrimitiveCount = (uint)_list.Count + n0 }; var p = &range;
        _rays.CmdBuildAccelerationStructures(c, 1, &info, &p);
        _g.Wait(c);

        void Send()
        {
            if (from < 0) return;
            int n = to - from + 1;
            for (int k = 0; k < n; k++) run[k] = _list[from + k].What;
            _g.Vk.CmdUpdateBuffer(c, _instances.Buffer, (ulong)from * (ulong)sizeof(AccelerationStructureInstanceKHR), (ulong)n * (ulong)sizeof(AccelerationStructureInstanceKHR), run);
        }
    }

    static ulong Even(ulong address) => (address + Unit - 1) & ~(Unit - 1);

    bool Make(CommandBuffer c, uint shape, Tree tree, ref ulong scratch)
    {
        var g = new AccelerationStructureGeometryKHR { SType = StructureType.AccelerationStructureGeometryKhr, GeometryType = GeometryTypeKHR.TrianglesKhr, Flags = GeometryFlagsKHR.OpaqueBitKhr };
        g.Geometry.Triangles = new()
        {
            SType = StructureType.AccelerationStructureGeometryTrianglesDataKhr, VertexFormat = Format.R32G32B32Sfloat, VertexData = new() { DeviceAddress = _vertices }, VertexStride = (ulong)sizeof(Vertex),
            MaxVertex = (uint)_scene.Vertices.Count + _scene.Stream!.VertexRoom - 1, IndexType = IndexType.Uint32, IndexData = new() { DeviceAddress = _triangles + shape * 12ul },
        };
        var info = new AccelerationStructureBuildGeometryInfoKHR
        {
            SType = StructureType.AccelerationStructureBuildGeometryInfoKhr, Type = AccelerationStructureTypeKHR.BottomLevelKhr, Flags = BuildAccelerationStructureFlagsKHR.PreferFastTraceBitKhr, Mode = BuildAccelerationStructureModeKHR.BuildKhr, GeometryCount = 1, PGeometries = &g,
        };
        var size = new AccelerationStructureBuildSizesInfoKHR { SType = StructureType.AccelerationStructureBuildSizesInfoKhr };
        uint count = tree.Count;
        _rays.GetAccelerationStructureBuildSizes(_g.Device, AccelerationStructureBuildTypeKHR.DeviceKhr, &info, &count, &size);
        ulong needs = Even(size.BuildScratchSize);
        if (scratch > 0 && scratch + needs + Unit > _scratch.Size) return false;         // next frame
        if (needs + Unit > _scratch.Size) { tree.Count = 0; needs = 0; }                 // far beyond anything we make; it stays without rays
        if (tree.Count == 0) return true;
        tree.Units = (uint)(Even(size.AccelerationStructureSize) / Unit);
        for (tree.In = 0; ; tree.In++)
        {
            if (tree.In == _blocks.Count) { ulong block = Math.Max(Block, tree.Units * Unit); _blocks.Add((_g.Room(block), new Room((uint)(block / Unit)))); }
            if ((tree.At = _blocks[tree.In].room.Take(tree.Units)) != Room.Full) break;
        }
        TreeBytes += tree.Units * (long)Unit;
        var make = new AccelerationStructureCreateInfoKHR { SType = StructureType.AccelerationStructureCreateInfoKhr, Buffer = _blocks[tree.In].memory.Buffer, Offset = tree.At * Unit, Size = size.AccelerationStructureSize, Type = AccelerationStructureTypeKHR.BottomLevelKhr };
        Gpu.Check(_rays.CreateAccelerationStructure(_g.Device, &make, null, out tree.Handle));
        info.DstAccelerationStructure = tree.Handle;
        info.ScratchData.DeviceAddress = Even(_scratch.Address) + scratch;
        scratch += needs;
        var range = new AccelerationStructureBuildRangeInfoKHR { PrimitiveCount = count }; var p = &range;
        _rays.CmdBuildAccelerationStructures(c, 1, &info, &p);
        var where = new AccelerationStructureDeviceAddressInfoKHR { SType = StructureType.AccelerationStructureDeviceAddressInfoKhr, AccelerationStructure = tree.Handle };
        tree.Address = _rays.GetAccelerationStructureDeviceAddress(_g.Device, &where);
        return true;
    }
}
