using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>What is switched on in a picture.</summary>
sealed record Way
{
    public bool Sun, Lamps, Corners;
    /// <summary>Under the ground: no sun and no sky, only <see cref="Scene.Underground"/> and lamps. For worlds that have both; a scene that is all below sets Scene.Below.</summary>
    public bool Under;
    /// <summary>The finer lighting (Light/Fine.cs), and which of its parts.</summary>
    public bool Fine; public uint Parts = Engine.Fine.Everything;
    /// <summary>Corner shading at half size; the street crowd's sparks and smoke, and its interface.</summary>
    public bool HalfCorners, Effects, Interface;
    /// <summary>Off: draw every object and cluster of the right level of detail, seen or not (the correct picture to compare with).</summary>
    public bool Cull = true, Occlusion = true, Mesh = true, FullDetail;
    /// <summary>The sun's maps of what stands still are kept from frame to frame: only strips that come into sight, and what moves, are drawn.</summary>
    public bool KeepSun;
    /// <summary>0 the lit picture, 1 a colour for each triangle, 2 a colour for each cluster.</summary>
    public uint Show;
    /// <summary>The broad light from the windows that Unity's scene has for its characters.</summary>
    public bool Fill = true;
    /// <summary>The style street: its own materials, sky, fog, glow and tone (town.glsl, glow.comp).</summary>
    public bool Style;
}

[StructLayout(LayoutKind.Sequential)] struct Eye { public Vector3 At; public float Near; public Vector3 Right; public float Fx; public Vector3 Up; public float Fy; public Vector3 Ahead; public float Time; }
[StructLayout(LayoutKind.Sequential)] struct Cascade { public Vector4 X, Y, Z, Sphere; public float Push, Shrink, PerMetre, Pad; }
[System.Runtime.CompilerServices.InlineArray(Renderer.Maps)] struct Cascades { Cascade _first; }
[StructLayout(LayoutKind.Sequential)] struct Quad { public Vector4 Box, Uv, Colour; }

[StructLayout(LayoutKind.Sequential, Pack = 4)]
unsafe struct Frame
{
    public ulong Vertices, Skins, Bones, Clusters, ClusterVertices, LocalTriangles, Triangles, Bounds, Objects, Groups, Materials, Lamps, Quads, Jobs, Visible, LaterObjects, LaterClusters, Tiles, Counts, Sparks, Poses, Rest, Moving;
    public Eye Now, Before;
    public Cascades Cascades;
    public Vector3 Sun; public float LodBias; public Vector3 SunColour; public uint Skinned; public Vector3 Fill; public uint LampCount; public Vector3 FillColour; public float AoStrength;
    public Vector3 Ambient; public float AoRadius; public Vector3 Clear; public uint ShowMode;
    public uint Width, Height, ObjectCount, Room, JobRoom, Occlusion, FullDetail, HzbLevels, Backfaces, ShadowLevels, HalfCorners, BoneCount; public float ShadowFade, ShadowFadeOver, ShadowLift;
    public uint KeepSun, Still; public fixed uint RegionCount[2 * Renderer.Maps]; public fixed float Regions[8 * 16 * Renderer.Maps];
    public uint Even;        // addresses sit at multiples of eight on the card
    public ulong BonesBefore, MovingBefore; public uint FirstBody, FirstBodyGroup, BodyObjects, PlainBodies;
    public ulong Casts, Layers, Fx, Order; public uint CastFirst, CastCount, CastNow; public float FxBudget; public ulong Colours, Building; public ulong Shade; public uint ShadeOn; public float ShadeSoft; public ulong LampCells; public Vector3 LampLo; public uint Arena, SeenEvery; public float LampsEnd;
    public ulong Seen, FarLamps; public float FarPower; public float Blow; public Vector3 Kept; public float Keep, Bare, White;
    public ulong ObjectsBefore, Grass;
    public ulong What; public StyleLook Look;        // Trials/Style only
}

/// <summary>Counts in common.glsl.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
unsafe struct Counts
{
    public fixed uint Jobs[Renderer.Looks], Hard[Renderer.Looks];
    public uint LaterObjects, LaterClusters, Triangles, Overflow, Asked;
    public fixed uint RunJobs[3 * Renderer.Looks], RunMesh[3 * Renderer.Looks], RunLaterObjects[3], RunLaterClusters[3], Draw[4 * Renderer.Looks];
    public fixed uint Holes[Renderer.Looks], RunHoles[3 * Renderer.Looks], DrawHoles[4 * Renderer.Looks];
}

/// <summary>Painted: what the sparks covered, in whole pictures; Share: how many of an effect's particles are kept to stay within Effects.Budget.</summary>
/// Of the processor's time (Cpu), Submit is what handing the frame over took; Waited is how long <see cref="Renderer.Ready"/> stood still for this one. From and To are the card's own clock. All in ms.
struct Timing { public ulong Frame; public uint Sparks; public float Painted, Share; public double Cpu, Gpu, Submit, Waited, From, To; public double[] Steps; public Counts Counts; }

/// <summary>
/// Draws the scene so that the graphics card decides what is seen (see ../CityRenderer): test every object, then every cluster of about a
/// hundred triangles, against the screen's edges and the last picture's depth; draw what passes; test the rest again against that. On top of
/// it: the sun's two shadow maps, chosen the same way, a list of lamps for each square of the screen, soft shading in corners, and one
/// pass that colours each pixel once.
/// </summary>
sealed unsafe class Renderer
{
    /// <summary>MAPS and LOOKS in common.glsl.</summary>
    public const int Maps = 4, Looks = 2 + 2 * Maps;

    /// <summary>The picture's size; only changed before the first renderer is made.</summary>
    public static uint Width = 1920, Height = 1080;
    /// <summary>The share of the picture's width and height that is really drawn; the finer lighting's last step rebuilds the rest from the frames before (steady.comp).</summary>
    public static float Drawn = 1;
    /// <summary>The size everything is drawn at; Width and Height are the finished picture and the interface.</summary>
    public static uint DrawnWidth => Math.Max((uint)(Width * Drawn + 1) & ~1u, 2);
    public static uint DrawnHeight => Math.Max((uint)(Height * Drawn + 1) & ~1u, 2);
    const uint MaxQuads = 8192, MaxLamps = 256, LampWords = MaxLamps / 32, MaxSparks = 32768;         // MOST_SPARKS
    readonly uint SunSize;
    public static readonly string[] Steps = ["pick", "draw", "depth pyramid", "second pick and draw", "second pyramid", "shade looked for", "sun pick", "sun maps", "corners and lamps", "colour", "effects", "flat"];
    readonly uint HzbLevels = Halvings();

    readonly Gpu _g;
    readonly Vk _vk;
    readonly Scene _scene;
    /// <summary>Room on the card for baked pictures in bytes; 0: all of them whole. Below 0: 1.5 GB where a level is loaded round the camera, whole otherwise.</summary>
    public static long PictureRoom = -1;
    /// <summary>Loads the pictures of baked models at the size the screen needs, when there is a budget.</summary>
    public readonly PictureStream? Pictures;
    readonly Memory _materials;
    readonly Memory _frame, _counts, _bounds, _objects, _groups, _lamps, _quads, _sparks;
    readonly Memory _shade;         // shade.comp
    readonly Memory _lampCells;     // lampgrid.comp
    Memory _farLamps; LevelLamps? _farOf;
    const int LampsX = 64, LampsY = 16, LampsZ = 64; const float LampCell = 4;      // LAMP_CELLS and LAMP_CELL
    readonly Memory _blocks;        // the bodies of scene.People
    Memory _objectsBefore, _bones, _bonesBefore, _moving, _movingBefore;        // the two of each change places every frame
    readonly Picture _ids, _depth, _hzb, _sunMap, _kept, _corners0, _corners1, _light, _shine;
    public readonly Picture Target;
    /// <summary>The picture before the interface goes over it: only made-up frames need it (Nvidia.cs).</summary>
    readonly Picture _plain; const ImageUsageFlags PlainUse = ImageUsageFlags.TransferDstBit | ImageUsageFlags.SampledBit;
    public const ImageUsageFlags LightUse = ImageUsageFlags.StorageBit | ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit;
    /// <summary>Somebody who must be seen, and how many metres round the line from them to the eye are kept free of leaves and twigs (clusters.comp).</summary>
    public (Vector3 At, float Round) MustSee;
    /// <summary>The finer lighting, made when it is first asked for.</summary>
    /// <summary>How hard the wind moves what grows (Scene.Blows), 0 to 1.</summary>
    public float Blow = 1;
    public Fine? Fine;
    DescriptorSetLayout _sets; readonly ulong _vertices, _triangles; Vector3 _plainSun, _plainSunColour;
    readonly PipelineLayout _layout;
    readonly DescriptorSet _set;
    readonly Dictionary<string, Pipeline> _steps = [];
    readonly Pipeline[] _resolve = new Pipeline[16];
    readonly uint _kinds;
    readonly Pipeline _styled, _styledCorners, _styleGlow;
    readonly Pipeline _hard, _hardMesh, _sun, _sunMesh, _keep, _keepMesh, _flat, _spark;
    /// <summary>Whether short grass is drawn, where the scene has any; only the finer lighting knows how.</summary>
    public bool Grass = true; Pipeline _grass; readonly Memory _visible; readonly uint[] _pieces = []; int _grassCount;
    readonly Pipeline[] _holes = new Pipeline[6];        // for the camera, a map of the sun, a kept one; then the same with mesh shaders
    readonly Slot[] _slots;
    readonly Vector3 _fill;
    (Vector3, Vector3) _sky;
    Frame _f;
    ulong _n;
    bool _fresh = true, _cut = true;

    /// <summary>What to draw flat on top of the picture; the game fills it, and it is emptied after every frame.</summary>
    public readonly List<Quad> Quads = [];
    /// <summary>The interface, over everything.</summary>
    public Flats? Over;
    public readonly List<Lamp> Lamps = [];
    readonly Lamp[] _lit = new Lamp[MaxLamps];
    /// <summary>Sparks, flashes and smoke (with <see cref="Way.Effects"/>); the game fills it, and it is emptied after every frame.</summary>
    public readonly List<StreetCrowd.Spark> Sparks = [];
    /// <summary>the street crowd, when that is what is drawn: its lights, sparks and interface are sent as they are.</summary>
    public StreetCrowd? Fight;

    sealed class Slot { public CommandBuffer Commands; public Fence Fence; public QueryPool Times; public Memory Counts, Live, Seen; public ulong Frame; public bool Busy; public Timing Timing; public readonly double[] Taken = new double[Steps.Length]; }

    static uint Halvings() { uint n = 0, w = DrawnWidth, h = DrawnHeight; do { w = (w + 1) / 2; h = (h + 1) / 2; n++; } while (w > 1 || h > 1); return n; }

    static Renderer() { if (Marshal.OffsetOf<Frame>(nameof(Frame.BonesBefore)) % 8 != 0) throw new InvalidOperationException("Frame does not line up with common.glsl"); }

    public Renderer(Gpu gpu, Scene scene, int inFlight, (byte[] pixels, uint width, uint height)? letters = null, bool finer = false)
    {
        (_g, _vk, _scene, SunSize) = (gpu, gpu.Vk, scene, scene.SunMap);
        scene.Sent = true;
        // a city has a hundred times the objects of the nave
        uint Room = scene.Objects.Count > 20000 || scene.Stream != null ? 1u << 21 : 1 << 20; if (SmallRoom > 0) Room = SmallRoom;
        uint JobRoom = Room >> 5;
        _frame = gpu.Room((ulong)sizeof(Frame));
        _counts = gpu.Room((ulong)sizeof(Counts));
        var more = scene.Stream;       // room behind the scene's own things, for what comes and goes
        uint moreObjects = more?.ObjectRoom ?? 0;
        _bounds = gpu.Put(scene.BoundsList, moreObjects); _objects = gpu.Put(scene.Objects, moreObjects); _objectsBefore = gpu.Room((ulong)(Math.Max(scene.Objects.Count - scene.Still, 1) * sizeof(Placed))); _groups = gpu.Put(scene.Groups, more?.GroupRoom ?? 0);
        var worn = scene.People?.Wardrobe;      // room for what people wear comes first: whatever hangs on bones lies near together
        uint vertexRoom = (more?.VertexRoom ?? 0) + (worn?.VertexRoom ?? 0), triangleRoom = (more?.TriangleRoom ?? 0) + (worn?.TriangleRoom ?? 0);
        Memory vertices = gpu.Put(scene.Vertices, vertexRoom), clusters = gpu.Put(scene.ClusterList, (more?.ClusterRoom ?? 0) + (worn?.ClusterRoom ?? 0)), corners = gpu.Put(scene.ClusterVertices, (more?.CornerRoom ?? 0) + (worn?.CornerRoom ?? 0));
        Memory local = gpu.Put(scene.LocalTriangles, triangleRoom), triangles = gpu.Put(scene.Triangles, triangleRoom * 3), colours = default;
        var skins = gpu.Put(scene.Skins, worn == null ? 0 : (uint)(2 * (scene.Vertices.Count - scene.Skinned) - scene.Skins.Count) + 2 * worn.VertexRoom);
        if (more is { Coloured: true } || worn != null) scene.Colours.AddRange(new uint[scene.Vertices.Count - scene.Colours.Count]);
        if (scene.Colours.Count > 0 || more is { Coloured: true } || worn != null) colours = gpu.Put(scene.Colours, vertexRoom);
        _bones = gpu.Room((ulong)(scene.Bones.Length * sizeof(Row3))); _bonesBefore = gpu.Room((ulong)(scene.Bones.Length * sizeof(Row3)));
        _lamps = gpu.Room(MaxLamps * (ulong)sizeof(Lamp)); _quads = gpu.Room(MaxQuads * (ulong)sizeof(Quad));
        _sparks = gpu.Room(MaxSparks * (ulong)sizeof(StreetCrowd.Spark)); _moving = gpu.Room((ulong)(Math.Max(scene.Moving.Length, 1) * sizeof(Moving))); _movingBefore = gpu.Room((ulong)(Math.Max(scene.Moving.Length, 1) * sizeof(Moving)));
        _casts = gpu.Room(Effects.MostCasts * (ulong)sizeof(Cast)); _layers = gpu.Room(Effects.MostLayers * (ulong)sizeof(Layer)); _fx = gpu.Room(FxHead + (2048 + 2049) * 4); _order = gpu.Room(MaxSparks * 4);
        static Vector3 L(float r, float g, float b, float much) { var c = Scene.Srgb(r, g, b); return new Vector3(c.X, c.Y, c.Z) * much; }
        const float Rise = 26 * MathF.PI / 180, Side = 30 * MathF.PI / 180;
        _blocks = gpu.Put<Motion.CardBone>(scene.People?.Blocks ?? new Motion.CardBone[1]);
        _f = new Frame
        {
            Vertices = vertices.Address, Skins = skins.Address, Bones = _bones.Address, Clusters = clusters.Address,
            ClusterVertices = corners.Address, LocalTriangles = local.Address, Triangles = triangles.Address, Bounds = _bounds.Address,
            Objects = _objects.Address, ObjectsBefore = _objectsBefore.Address, Groups = _groups.Address, Materials = (_materials = gpu.Put(scene.Materials)).Address, Lamps = _lamps.Address, Quads = _quads.Address,
            Jobs = gpu.Room(JobRoom * Looks * 12).Address, Visible = (_visible = gpu.Room((Room / 4 * Looks + (scene.Grass != null ? Engine.Grass.Most : 0u)) * 8)).Address, Grass = scene.Grass is { } lawn ? gpu.Put(lawn.Data).Address : 0, LaterObjects = gpu.Room(((ulong)scene.Objects.Count + moreObjects) * 4).Address, LaterClusters = gpu.Room(Room / 2 * 8).Address,
            Tiles = gpu.Room(((DrawnWidth + 15) / 16) * ((DrawnHeight + 15) / 16) * LampWords * 4).Address, Counts = _counts.Address,
            Sparks = _sparks.Address, Moving = _moving.Address, Poses = scene.People != null ? gpu.Put<Vector4>(CollectionsMarshal.AsSpan(scene.People.Frames)).Address : scene.Poses == null ? 0 : gpu.Put<float>(scene.Poses.Frames).Address, Rest = scene.People != null ? _blocks.Address : scene.Poses == null ? 0 : gpu.Put<Vector3>(scene.Poses.Rest).Address, BoneCount = (uint)(scene.Poses?.Rest.Length ?? 0),
            ShadowLevels = scene.ShadowLevels, ShadowLift = scene.ShadowLift,
            FirstBody = (uint)scene.FirstBody, FirstBodyGroup = (uint)scene.FirstBodyGroup, BodyObjects = (uint)scene.BodyObjects, PlainBodies = (uint)scene.FullBodies << 16 | (uint)scene.PlainObjects, Colours = colours.Address, Arena = (uint)scene.Objects.Count,
            Width = DrawnWidth, Height = DrawnHeight, ObjectCount = (uint)scene.Objects.Count, Room = Room, JobRoom = JobRoom, HzbLevels = HzbLevels, Skinned = (uint)scene.Skinned, LodBias = 2,
            Casts = _casts.Address, Layers = _layers.Address, Fx = _fx.Address, Order = _order.Address, Shade = (_shade = gpu.Room(2 * 87376 * 4)).Address, LampCells = (_lampCells = gpu.Room((LampsX * LampsY * LampsZ + 1) * LampWords * 4)).Address,
            // NaveBuilder.Sun, Fill and Tone
            Sun = -new Vector3(MathF.Cos(Rise) * MathF.Cos(Side), -MathF.Sin(Rise), MathF.Cos(Rise) * MathF.Sin(Side)), SunColour = L(1, 0.9f, 0.76f, 2), Fill = -Vector3.Normalize(new(0.65f, -0.6f, 0.5f)), FillColour = L(1, 0.96f, 0.9f, 1.6f),
            Ambient = L(0.62f, 0.60f, 0.57f, 1), Clear = L(0.55f, 0.62f, 0.72f, 1), AoStrength = 0.4f, AoRadius = 0.3f,
        };
        if (scene.StreetLamps.Length > 0)
        {
            static Vector3 V(float[] v) => new(v[0], v[1], v[2]);
            (_f.Sun, _f.SunColour, _f.FillColour) = (-Vector3.Normalize(V(StreetCrowd.SunWay)), L(StreetCrowd.SunColour[0], StreetCrowd.SunColour[1], StreetCrowd.SunColour[2], StreetCrowd.SunIntensity), default);
            (_f.Ambient, _f.Clear) = (L(StreetCrowd.Ambient[0], StreetCrowd.Ambient[1], StreetCrowd.Ambient[2], 1), L(StreetCrowd.SkyColour[0], StreetCrowd.SkyColour[1], StreetCrowd.SkyColour[2], 1));
        }
        if (scene.Below is { } below) (_f.SunColour, _f.FillColour, _f.Ambient, _f.Clear) = (default, default, below.Everywhere, below.Nothing);
        Picture[] air = [];
        if (scene.Finished is { } house)
        {
            (_f.Sun, _f.SunColour, _f.Clear, _f.FillColour) = (house.Sun, house.SunColour, house.Sky, default);
            var data = house.Data with { Corners = gpu.Put(house.Corners).Address, Paints = gpu.Put(house.Paints).Address };
            _f.Building = gpu.Put(new ReadOnlySpan<BuildingData>(in data)).Address;
            air = Array.ConvertAll(house.Air, a => gpu.Solid(a.Texels, (uint)a.X, (uint)a.Y, (uint)a.Z, a.Bright ? Format.R16G16B16A16Sfloat : Format.R8G8B8A8Unorm));
        }
        (_fill, _sky) = (_f.FillColour, (_f.Ambient, _f.Clear)); (_vertices, _triangles, _plainSun, _plainSunColour) = (_f.Vertices, _f.Triangles, _f.Sun, _f.SunColour);
        Lamps.AddRange(scene.Lamps);

        _ids = gpu.Canvas(DrawnWidth, DrawnHeight, Format.R32Uint, ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit);
        _depth = gpu.Canvas(DrawnWidth, DrawnHeight, Format.D32Sfloat, ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit);
        _hzb = gpu.Canvas(1u << (int)HzbLevels - 1, 1u << (int)HzbLevels - 1, Format.R32Sfloat, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit, HzbLevels);
        _sunMap = gpu.Canvas(SunSize, SunSize, Format.D32Sfloat, ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, 1, Maps);
        _kept = gpu.Canvas(SunSize, SunSize, Format.D32Sfloat, ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.TransferSrcBit, 1, 2);
        for (int i = 0; i < 2; i++) (_lastMoving[i], _touched[i]) = (new bool[Squares * Squares], new bool[Squares * Squares]);
        _corners0 = gpu.Canvas(DrawnWidth, DrawnHeight, Format.R8G8B8A8Unorm, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);
        _corners1 = gpu.Canvas(DrawnWidth, DrawnHeight, Format.R8G8B8A8Unorm, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);
        Target = gpu.Canvas(Width, Height, Format.R8G8B8A8Unorm, ImageUsageFlags.StorageBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.ColorAttachmentBit);
        if (Nvidia.Frames) _plain = gpu.Canvas(Width, Height, Format.R8G8B8A8Unorm, PlainUse);
        _light = gpu.Canvas(DrawnWidth, DrawnHeight, Format.R16G16B16A16Sfloat, LightUse);
        uint half = scene.What.Count > 0 ? 2u : 16u;         // a small stand-in where nothing uses it
        _shine = gpu.Canvas(DrawnWidth / half, DrawnHeight / half, Format.R16G16B16A16Sfloat, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit, 6);
        var sheet = letters ?? (new byte[] { 255 }, 1u, 1u);
        // with a budget, baked pictures come at the size the screen needs
        bool[] later = [.. scene.Maps.Select(m => (PictureRoom > 0 || PictureRoom < 0 && more != null) && m.file.EndsWith(".pack"))];
        var whole = new Picture?[scene.Maps.Count];
        int[] now = [.. Enumerable.Range(0, whole.Length).Where(i => !later[i])];
        foreach (var (i, picture) in now.Zip(gpu.Load([.. now.Select(i => scene.Maps[i])]))) whole[i] = picture;
        (_layout, _set) = Describe(whole, gpu.Grey(sheet.Item1, sheet.Item2, sheet.Item3), air);

        uint kinds = _kinds = scene.Surfaces & ~16u;
        string[] steps = ["objects", "clusters", "args", "hzb", "shade", "tiles", "lampgrid", "corners", "blur", "poses", "bodies", "people", "effects", "sparksort", "tone"];
        var made = new Pipeline[steps.Length];
        // the finer light has a picture of its own
        Parallel.For(0, finer ? steps.Length : steps.Length + _resolve.Length, i => { if (i < steps.Length) made[i] = Compute(steps[i] + ".comp", 0); else _resolve[i - steps.Length] = Compute("resolve.comp", (uint)(i - steps.Length) | kinds); });
        for (int i = 0; i < steps.Length; i++) _steps[steps[i]] = made[i];
        if (scene.What.Count > 0) (_styled, _styledCorners, _styleGlow, _f.What) = (Compute("resolve.comp", 27 | kinds), Compute("resolve.comp", 31 | kinds), Compute("styleglow.comp", 0), gpu.Put(scene.What).Address);
        _hard = Graphics("cluster.vert", "id.frag", Pass.Ids);
        _sun = Graphics("cluster.vert", null, Pass.Sun);
        _keep = Graphics("keep.vert", null, Pass.Sun, true);
        _flat = Graphics("quad.vert", "quad.frag", Pass.Flat);
        _spark = Graphics("spark.vert", "spark.frag", Pass.Sparks);
        if (gpu.Mesh != null) { _hardMesh = Graphics("cluster.mesh", "idmesh.frag", Pass.Ids); _sunMesh = Graphics("sun.mesh", null, Pass.Sun); _keepMesh = Graphics("keep.mesh", null, Pass.Sun, true); }
        for (uint i = 0; i < (gpu.Mesh != null ? 6 : 3); i++)
            _holes[i] = Graphics(i < 3 ? "holes.vert" : "holes.mesh", i % 3 > 0 ? "holesun.frag" : i < 3 ? "holes.frag" : "holesmesh.frag", i % 3 == 0 ? Pass.Ids : Pass.Sun, i % 3 == 2, i % 3);

        if (scene.Grass != null) (_grass, _pieces) = (GrassPipeline(), new uint[2 * Engine.Grass.Most]);

        _slots = new Slot[inFlight + 1];
        if (later.Contains(true))
        {
            Pictures = new(gpu, scene, [.. Enumerable.Range(0, later.Length).Where(i => later[i])], PictureRoom > 0 ? PictureRoom : (gpu.Whole >= 7L << 30 ? 1536L : gpu.Whole >= 5L << 30 ? 1024 : gpu.Whole >= 7L << 29 ? 768 : 512) << 20);
            Pictures.Start(_materials, _putMap, Enumerable.Range(scene.Maps.Count, (int)MostMaps - scene.Maps.Count).Select(i => (uint)i));
            _f.Seen = Pictures.Seen.Address;
        }
        worn?.Start(vertices, skins, colours, clusters, corners, local, triangles);
        more?.Start(vertices, colours, clusters, corners, local, triangles, _bounds, _objects, _groups, _slots.Length);
        ulong live = LiveSize();
        for (int i = 0; i < _slots.Length; i++)
        {
            var fence = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
            Gpu.Check(_vk.CreateFence(gpu.Device, &fence, null, out var fe));
            var query = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = QueryType.Timestamp, QueryCount = (uint)Steps.Length + 1 };
            Gpu.Check(_vk.CreateQueryPool(gpu.Device, &query, null, out var q));
            _slots[i] = new() { Commands = gpu.Commands(), Fence = fe, Times = q, Counts = gpu.Room((ulong)sizeof(Counts) + 16, true), Live = gpu.Room(live, true), Seen = Pictures != null ? gpu.Room(Pictures.Seen.Size, true, back: true) : default };
        }
    }

    // ---- set-up

    const uint MostMaps = 4096;
    Action<uint, ImageView> _putMap = null!;

    (PipelineLayout, DescriptorSet) Describe(Picture?[] maps, Picture letters, Picture[] air)
    {
        const ShaderStageFlags All = ShaderStageFlags.All;
        const uint Maps = MostMaps;
        if (maps.Length > Maps) throw new InvalidOperationException("Too many maps");
        const int N = 15;
        var bind = stackalloc DescriptorSetLayoutBinding[N]
        {
            new(0, DescriptorType.CombinedImageSampler, Maps, All), new(1, DescriptorType.CombinedImageSampler, 1, All), new(2, DescriptorType.CombinedImageSampler, 1, All),
            new(3, DescriptorType.CombinedImageSampler, 1, All), new(4, DescriptorType.StorageImage, 12, All), new(5, DescriptorType.StorageImage, 1, All),
            new(6, DescriptorType.CombinedImageSampler, 1, All), new(7, DescriptorType.CombinedImageSampler, 1, All), new(8, DescriptorType.StorageImage, 2, All),
            new(9, DescriptorType.CombinedImageSampler, 1, All), new(10, DescriptorType.CombinedImageSampler, 2, All), new(11, DescriptorType.StorageImage, 1, All),
            new(12, DescriptorType.CombinedImageSampler, 4, All),
            new(13, DescriptorType.StorageImage, 6, All), new(14, DescriptorType.CombinedImageSampler, 1, All),
        };
        var flags = stackalloc DescriptorBindingFlags[N];
        new Span<DescriptorBindingFlags>(flags, N).Clear();
        flags[0] = flags[4] = flags[12] = DescriptorBindingFlags.PartiallyBoundBit;
        flags[0] |= DescriptorBindingFlags.UpdateUnusedWhilePendingBit;       // pictures come and go: PictureStream.cs
        var partly = new DescriptorSetLayoutBindingFlagsCreateInfo { SType = StructureType.DescriptorSetLayoutBindingFlagsCreateInfo, BindingCount = N, PBindingFlags = flags };
        var li = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, PNext = &partly, BindingCount = N, PBindings = bind };
        Gpu.Check(_vk.CreateDescriptorSetLayout(_g.Device, &li, null, out _sets));
        var sets = _sets;
        var push = new PushConstantRange(All, 0, 16);
        var pi = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 1, PSetLayouts = &sets, PushConstantRangeCount = 1, PPushConstantRanges = &push };
        Gpu.Check(_vk.CreatePipelineLayout(_g.Device, &pi, null, out var layout));

        var sizes = stackalloc DescriptorPoolSize[] { new(DescriptorType.CombinedImageSampler, Maps + 13), new(DescriptorType.StorageImage, 24) };
        var po = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = 2, PPoolSizes = sizes };
        Gpu.Check(_vk.CreateDescriptorPool(_g.Device, &po, null, out var pool));
        var ai = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = pool, DescriptorSetCount = 1, PSetLayouts = &sets };
        DescriptorSet made;
        Gpu.Check(_vk.AllocateDescriptorSets(_g.Device, &ai, &made));
        var set = made;

        Sampler Sample(Filter filter, float aniso, bool compare = false, SamplerAddressMode over = SamplerAddressMode.ClampToEdge)
        {
            var si = new SamplerCreateInfo
            {
                SType = StructureType.SamplerCreateInfo, MagFilter = filter, MinFilter = filter, MipmapMode = filter == Filter.Linear ? SamplerMipmapMode.Linear : SamplerMipmapMode.Nearest, MaxLod = Vk.LodClampNone,
                AddressModeU = over, AddressModeV = over, AddressModeW = over, AnisotropyEnable = aniso > 1, MaxAnisotropy = aniso,
                CompareEnable = compare, CompareOp = CompareOp.LessOrEqual,
            };
            Gpu.Check(_vk.CreateSampler(_g.Device, &si, null, out var s));
            return s;
        }
        Sampler smooth = Sample(Filter.Linear, 9), tiled = Sample(Filter.Linear, 9, false, SamplerAddressMode.Repeat), exact = Sample(Filter.Nearest, 1), linear = Sample(Filter.Linear, 1), compare = Sample(Filter.Linear, 1, true, SamplerAddressMode.Repeat);       // 9: the least Unity uses when its quality setting forces it on, as the game does
        void Write(uint binding, uint at, DescriptorType type, Sampler s, ImageView view)
        {
            var ii = new DescriptorImageInfo(s, view, ImageLayout.General);
            var w = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = binding, DstArrayElement = at, DescriptorCount = 1, DescriptorType = type, PImageInfo = &ii };
            _vk.UpdateDescriptorSets(_g.Device, 1, &w, 0, null);
        }
        const DescriptorType Read = DescriptorType.CombinedImageSampler, Store = DescriptorType.StorageImage;
        _putMap = (at, view) => Write(0, at, Read, tiled, view);
        for (int i = 0; i < maps.Length; i++) if (maps[i] != null) Write(0, (uint)i, Read, _scene.Maps[i].file.EndsWith(".pack") || _scene.Endless.Contains((uint)i) || _scene.Repeats.Contains(i) ? tiled : smooth, maps[i]!.Value.View);        // packed models may repeat their pictures
        if (maps.Length == 0) Write(0, 0, Read, linear, letters.View);       // drivers want something there even when nothing reads it
        for (int i = 0; i < air.Length; i++) Write(12, (uint)i, Read, linear, air[i].View);
        Write(1, 0, Read, exact, _ids.View);
        Write(2, 0, Read, exact, _depth.View);
        Write(3, 0, Read, exact, _hzb.View);
        for (int l = 0; l < _hzb.Levels.Length; l++) Write(4, (uint)l, Store, default, _hzb.Levels[l]);
        Write(5, 0, Store, default, Target.View);
        Write(6, 0, Read, compare, _sunMap.View);
        Write(7, 0, Read, exact, _corners0.View);
        Write(8, 0, Store, default, _corners0.View); Write(8, 1, Store, default, _corners1.View);
        Write(9, 0, Read, linear, letters.View);
        Write(10, 0, Read, linear, _corners0.View); Write(10, 1, Read, linear, _corners1.View);
        Write(11, 0, Store, default, _light.View);
        for (int l = 0; l < 6; l++) Write(13, (uint)l, Store, default, _shine.Levels[l]);
        Write(14, 0, Read, linear, _shine.View);
        return (layout, set);
    }

    static readonly byte* Main = (byte*)SilkMarshal.StringToPtr("main");
    PipelineShaderStageCreateInfo Stage(string file, ShaderStageFlags stage) => new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = stage, Module = _g.Shader(file), PName = Main };

    Pipeline Compute(string file, uint constant)
    {
        var entry = new SpecializationMapEntry(0, 0, 4);
        var special = new SpecializationInfo { MapEntryCount = 1, PMapEntries = &entry, DataSize = 4, PData = &constant };
        var stage = Stage(file, ShaderStageFlags.ComputeBit);
        stage.PSpecializationInfo = &special;
        var info = new ComputePipelineCreateInfo { SType = StructureType.ComputePipelineCreateInfo, Layout = _layout, Stage = stage };
        Gpu.Check(_vk.CreateComputePipelines(_g.Device, _g.Programs.Cache, 1, &info, null, out var p));
        return p;
    }

    enum Pass { Ids, Sun, Flat, Sparks }

    Pipeline Graphics(string first, string? pixel, Pass pass, bool pieces = false, uint? holes = null)
    {
        bool mesh = first.EndsWith(".mesh");
        uint sun = holes ?? (pass == Pass.Sun ? 1u : 0);
        var entry = new SpecializationMapEntry(1, 0, 4);
        var special = new SpecializationInfo { MapEntryCount = 1, PMapEntries = &entry, DataSize = 4, PData = &sun };
        var stages = stackalloc PipelineShaderStageCreateInfo[2];
        stages[0] = Stage(first, mesh ? ShaderStageFlags.MeshBitExt : ShaderStageFlags.VertexBit);
        if (first == "cluster.vert" || holes != null) stages[0].PSpecializationInfo = &special;
        if (pixel != null) stages[1] = Stage(pixel, ShaderStageFlags.FragmentBit);
        var vertex = new PipelineVertexInputStateCreateInfo { SType = StructureType.PipelineVertexInputStateCreateInfo };
        var assembly = new PipelineInputAssemblyStateCreateInfo { SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleList };
        var size = pass switch { Pass.Sun => new Extent2D(SunSize, SunSize), Pass.Flat => new(Width, Height), _ => new(DrawnWidth, DrawnHeight) };
        Viewport* port = stackalloc Viewport[8];
        new Span<Viewport>(port, 8).Fill(new(0, 0, size.Width, size.Height, 0, 1));
        var cut = new Rect2D(new(0, 0), size);
        var moves = DynamicState.Scissor;
        var dynamic = new PipelineDynamicStateCreateInfo { SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 1, PDynamicStates = &moves };
        var view = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = pieces ? 8u : 1, PViewports = port, ScissorCount = pieces ? 8u : 1, PScissors = pieces ? null : &cut };
        // both sides throw a shadow, and what stands before the map's near end still does
        var raster = new PipelineRasterizationStateCreateInfo { SType = StructureType.PipelineRasterizationStateCreateInfo, CullMode = pass == Pass.Ids && holes == null ? CullModeFlags.BackBit : 0, FrontFace = FrontFace.Clockwise, LineWidth = 1, DepthClampEnable = pass == Pass.Sun };
        var samples = new PipelineMultisampleStateCreateInfo { SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = SampleCountFlags.Count1Bit };
        var depth = new PipelineDepthStencilStateCreateInfo { SType = StructureType.PipelineDepthStencilStateCreateInfo, DepthTestEnable = pass != Pass.Flat, DepthWriteEnable = pass < Pass.Flat, DepthCompareOp = pass == Pass.Sun ? CompareOp.LessOrEqual : CompareOp.Greater };
        var write = pass == Pass.Flat
            ? new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit, BlendEnable = true, SrcColorBlendFactor = BlendFactor.SrcAlpha, DstColorBlendFactor = BlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = BlendFactor.One, DstAlphaBlendFactor = BlendFactor.One }
            : pass == Pass.Sparks
            ? new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit, BlendEnable = true, SrcColorBlendFactor = BlendFactor.One, DstColorBlendFactor = BlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = BlendFactor.One, DstAlphaBlendFactor = BlendFactor.One }
            : new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit };
        var blend = new PipelineColorBlendStateCreateInfo { SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = pass == Pass.Sun ? 0u : 1, PAttachments = &write };
        var format = pass == Pass.Flat ? Format.R8G8B8A8Unorm : pass == Pass.Sparks ? Format.R16G16B16A16Sfloat : Format.R32Uint;
        var into = new PipelineRenderingCreateInfo { SType = StructureType.PipelineRenderingCreateInfo, ColorAttachmentCount = pass == Pass.Sun ? 0u : 1, PColorAttachmentFormats = &format, DepthAttachmentFormat = pass == Pass.Flat ? Format.Undefined : Format.D32Sfloat };
        var info = new GraphicsPipelineCreateInfo
        {
            SType = StructureType.GraphicsPipelineCreateInfo, PNext = &into, StageCount = pixel == null ? 1u : 2, PStages = stages, PVertexInputState = &vertex, PInputAssemblyState = &assembly, PViewportState = &view,
            PRasterizationState = &raster, PMultisampleState = &samples, PDepthStencilState = &depth, PColorBlendState = &blend, PDynamicState = pieces ? &dynamic : null, Layout = _layout,
        };
        Gpu.Check(_vk.CreateGraphicsPipelines(_g.Device, _g.Programs.Cache, 1, &info, null, out var p));
        return p;
    }

    // ---- effects

    /// <summary>Skill effects that live on the card, drawn when a way has Effects.</summary>
    public Effects? Casting;
    readonly Memory _casts, _layers, _fx, _order;
    Effects? _layersOf;
    bool _fxReady;
    const int FxHead = 44, FxDraw = 16, FxRun = 32;          // Fx in common.glsl

    int _calm;              // frames since there was anything that glows
    float _share = 1;       // what the card last said it was

    /// <summary>Among the fills at the start of a frame. The first step of <see cref="Glow"/> to go on with; <see cref="GlowSteps"/>: nothing glows, and there is nothing to put in order.</summary>
    int BeginGlow(CommandBuffer c, uint cpu)
    {
        if (!_fxReady) { _vk.CmdFillBuffer(c, _fx.Buffer, 8, 4, BitConverter.SingleToUInt32Bits(1)); _fxReady = true; }
        // the program's own come first in the list, then the card adds its particles
        _vk.CmdFillBuffer(c, _fx.Buffer, 0, 4, cpu); _vk.CmdFillBuffer(c, _fx.Buffer, 4, 4, 0);
        _calm = cpu == 0 && _f.CastCount == 0 ? _calm + 1 : 0;
        if (_calm > _slots.Length + 1 && _share == 1)
        {
            // as the steps would leave it
            var none = stackalloc uint[] { 6, 0, 0, 0, 0, 1, 1 };
            _vk.CmdUpdateBuffer(c, _fx.Buffer, FxDraw, 28, none);
            return GlowSteps;
        }
        _vk.CmdFillBuffer(c, _fx.Buffer, FxHead, 2048 * 4, 0);
        return _f.CastCount > 0 ? 0 : 1;
    }

    const int GlowSteps = 6;
    /// <summary>One step on the way to all particles in order, far to near. Each needs the one before to be finished.</summary>
    void Glow(CommandBuffer c, int step)
    {
        switch (step)
        {
            case 0: Run(c, _steps["effects"], 0, 0, _f.CastCount); break;
            case 1: Run(c, _steps["sparksort"], 0, 0, 1); break;
            case 2: RunCounted(c, "sparksort", 1, 0, FxRun, 0, _fx); break;
            case 3: Run(c, _steps["sparksort"], 2, 0, 1); break;
            case 4: RunCounted(c, "sparksort", 3, 0, FxRun, 0, _fx); break;
            case 5: Run(c, _steps["sparksort"], 4, 0, 2048 / 64); break;
        }
    }

    // ---- what moves

    ulong LiveSize() => (ulong)((_scene.Objects.Count - _scene.Still) * (sizeof(Placed) + sizeof(Bounds)) + (_scene.Groups.Count - _scene.StillGroups) * sizeof(Group) + _scene.Bones.Length * sizeof(Row3)) + MaxLamps * (ulong)sizeof(Lamp) + MaxQuads * (ulong)sizeof(Quad) + MaxSparks * (ulong)sizeof(StreetCrowd.Spark) + (ulong)(_scene.Moving.Length * sizeof(Moving)) + Effects.MostCasts * (ulong)sizeof(Cast) + Effects.MostLayers * (ulong)sizeof(Layer) + MostChanges * (ulong)(sizeof(Placed) + sizeof(Bounds) + 32) + 1024 + (_scene.People?.LiveSize ?? 0);

    // how many of the game's own sparks fit behind the crowd's
    int More() => Math.Min(Sparks.Count, (int)MaxSparks - (Fight?.SparkCount ?? 0));

    void Send(CommandBuffer c, Slot slot, Way way)
    {
        // where everything that moves stood, before it is told where it stands now
        void Keep(int from, int to) { if (to <= from) return; var copy = new BufferCopy((ulong)(from * sizeof(Placed)), (ulong)((from - _scene.Still) * sizeof(Placed)), (ulong)((to - from) * sizeof(Placed))); _vk.CmdCopyBuffer(c, _objects.Buffer, _objectsBefore.Buffer, 1, &copy); }
        int stood = _scene.Moving.Length * _scene.BodyObjects;
        if (stood == 0) Keep(_scene.Still, _scene.Objects.Count); else { Keep(_scene.Still, _scene.FirstBody); Keep(_scene.FirstBody + stood, _scene.Objects.Count); }
        _g.Wait(c);
        ulong used = 0;
        void Part<T>(ReadOnlySpan<T> from, Memory to, int first) where T : unmanaged
        {
            if (from.Length == 0) return;
            ulong size = (ulong)(from.Length * sizeof(T));
            from.CopyTo(new Span<T>((byte*)slot.Live.Mapped + used, from.Length));
            var copy = new BufferCopy(used, (ulong)(first * sizeof(T)), size);
            _vk.CmdCopyBuffer(c, slot.Live.Buffer, to.Buffer, 1, &copy);
            used += size + 15 & ~15ul;
        }
        // what moves, except for the bodies that bodies.comp stands up
        void Around<T>(List<T> all, Memory to, int still, int first, int count) where T : unmanaged
        {
            var span = CollectionsMarshal.AsSpan(all);
            if (count == 0) { Part<T>(span[still..], to, still); return; }
            Part<T>(span[still..first], to, still); Part<T>(span[(first + count)..], to, first + count);
        }
        if (way.Effects && Casting != null)
        {
            if (Casting.LayersChanged || _layersOf != Casting) { Part(Casting.Layers, _layers, 0); Casting.LayersChanged = false; _layersOf = Casting; }
            while (Casting.New(out int at, out int n)) Part<Cast>(Casting.Casts.AsSpan(at, n), _casts, at);
        }
        int now = Math.Min(_changed.Count, MostChanges);
        foreach (int i in CollectionsMarshal.AsSpan(_changed)[..now]) { Part<Placed>(CollectionsMarshal.AsSpan(_scene.Objects).Slice(i, 1), _objects, i); Part<Bounds>(CollectionsMarshal.AsSpan(_scene.BoundsList).Slice(i, 1), _bounds, i); }
        _changed.RemoveRange(0, now);
        int bodies = _scene.Moving.Length;
        Around(_scene.Objects, _objects, _scene.Still, _scene.FirstBody, _scene.BodyAt(bodies) - _scene.FirstBody);
        Around(_scene.BoundsList, _bounds, _scene.Still, _scene.FirstBody, _scene.BodyAt(bodies) - _scene.FirstBody);
        Around(_scene.Groups, _groups, _scene.StillGroups, _scene.FirstBodyGroup, bodies);
        if (_scene.People is { } people)
        {
            // whoever changed clothes, race or weapon since the last frame, and the bones of those near by
            while (people.Changed(out int who))
            {
                int first = _scene.BodyAt(who), room = _scene.BodyRoom(who);
                Part<Placed>(CollectionsMarshal.AsSpan(_scene.Objects).Slice(first, room), _objects, first);
                Part<Bounds>(CollectionsMarshal.AsSpan(_scene.BoundsList).Slice(first, room), _bounds, first);
                Part<Group>(CollectionsMarshal.AsSpan(_scene.Groups).Slice(_scene.FirstBodyGroup + who, 1), _groups, _scene.FirstBodyGroup + who);
                Part<Motion.CardBone>(people.Blocks.AsSpan(who * People.Bones, People.Bones), _blocks, who * People.Bones);
            }
            foreach (int who in people.Near) Part<Row3>(_scene.Bones.AsSpan((int)_scene.Moving[who].Bones, People.Bones), _bones, (int)_scene.Moving[who].Bones);
        }
        if (_scene.Moving.Length > 0)
        {
            Part<Moving>(_scene.Moving, _moving, 0);
            if (_scene.OwnBones < _scene.Bones.Length) Part<Row3>(_scene.Bones.AsSpan(_scene.OwnBones), _bones, _scene.OwnBones);
        }
        else Part<Row3>(_scene.Bones, _bones, 0);
        Part<Lamp>(_lit.AsSpan(0, (int)_f.LampCount), _lamps, 0);
        if (Fight != null)
        {
            if (way.Effects) Part<StreetCrowd.Spark>(Fight.Sparks.AsSpan(0, Fight.SparkCount), _sparks, 0);
            if (way.Effects && Sparks.Count > 0) Part<StreetCrowd.Spark>(CollectionsMarshal.AsSpan(Sparks)[..More()], _sparks, Fight.SparkCount);
            if (way.Interface) Part<Quad>(MemoryMarshal.Cast<StreetCrowd.Quad, Quad>(Fight.Quads.AsSpan(0, Fight.QuadCount)), _quads, 0);
        }
        else
        {
            if (way.Effects) Part<StreetCrowd.Spark>(CollectionsMarshal.AsSpan(Sparks)[..More()], _sparks, 0);
            Part<Quad>(CollectionsMarshal.AsSpan(Quads)[..Math.Min(Quads.Count, (int)MaxQuads)], _quads, 0);
        }
    }

    // URP's cascades: a ball round each slice of what the camera sees (up to 20 m and 80 m), and a square map round the ball that moves in whole texels
    Cascade Cover(Eye e, Vector3 sun, float near, float far, ref float size)
    {
        float k = 1 / (e.Fx * e.Fx) + 1 / (e.Fy * e.Fy), middle = MathF.Min((near + far) / 2 * (1 + k), far);
        float radius = MathF.Sqrt((far - middle) * (far - middle) + k * far * far);
        // the first ball always holds the player too, who asks it about the sun on their own hands: a narrow view, down the sights, would leave them outside
        const float Me = 1;
        if (near < Me && middle + Me > radius) { radius = (radius + middle + Me) / 2; middle = radius - Me; }
        // a kept map can't change its size, and the view widens and narrows all the time in play (sprint, slide, sights, every shot): so it has some to spare, and
        // stays as it is down the sights
        if (size > 0) { if (radius > size * Sure || radius * 1.7f < size) size = radius * 1.1f; radius = size; }
        var centre = e.At + e.Ahead * middle;
        Vector3 ahead = -sun, right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)), up = Vector3.Cross(ahead, right);
        float texel = 2 * radius / SunSize, x = MathF.Floor(Vector3.Dot(centre, right) / texel) * texel, y = MathF.Floor(Vector3.Dot(centre, up) / texel) * texel, z = Vector3.Dot(centre, ahead);
        const float Soft = 3.5f, Deep = 60;      // Soft: URP's factor for its softest filter
        float depth = 2 * radius + Deep;
        return new()
        {
            X = new(right / radius, -x / radius), Y = new(up / radius, -y / radius), Z = new(ahead / depth, (radius + Deep - z) / depth), Sphere = new(centre, radius * radius),
            Push = 0.1f * texel * Soft, Shrink = 0.5f * texel * Soft, PerMetre = 1 / radius,
        };
    }

    // a map round the camera whatever way it looks, so that turning draws nothing new; Keep fills in the rest
    Cascade Ring(Vector3 at, float radius)
    {
        float texel = 2 * radius / SunSize;
        return new() { Sphere = new(at, radius * radius), Push = 0.35f * texel, Shrink = 1.75f * texel, PerMetre = 1 / radius };
    }

    // ---- the sun's maps, kept from frame to frame (Mike Acton's scrolling cascades, 2012, on an endless map that wraps round)

    const int Squares = 32;                 // a map is mended in squares, this many each way
    const float Depth = 2048, FarDepth = 8192;      // metres of light depth, fixed to the world so that kept depths stay true
    const int Step = 16, NearStep = 64;     // texels
    float Sure => 1 - (NearStep / 2 + 5) * 2f / SunSize;       // of a map's half width: what is left of it when it lags a step behind (Keep)
    readonly bool[][] _lastMoving = new bool[2][], _touched = new bool[2][];         // only in the two near maps does anything move
    readonly (int x, int y, float texel, Vector3 sun)?[] _window = new (int, int, float, Vector3)?[Maps];
    readonly float[] _sizes = new float[2];         // half the width of the two near maps, in metres: see Cover
    readonly Rect2D[][] _cuts = Enumerable.Range(0, 2 * Maps).Select(_ => new Rect2D[8]).ToArray();
    readonly List<ClearRect>[] _wipes = [[], [], [], []];
    readonly List<ImageCopy>[] _mends = [[], []];
    /// <summary>Of the last frame: how many pieces the kept maps had drawn anew, and how much was copied back from them, in whole maps.</summary>
    public int SunPieces { get { int n = 0; for (int i = 0; i < Maps; i++) n += (int)_f.RegionCount[i]; return n; } }
    /// <summary>How much of the kept maps that was, in whole maps.</summary>
    public float SunDrawn { get { float n = 0; for (int i = 0; i < Maps; i++) for (int k = 0; k < _f.RegionCount[i]; k++) n += (float)_cuts[i][k].Extent.Width * _cuts[i][k].Extent.Height; return n / SunSize / SunSize; } }
    public float SunMended { get { float n = 0; foreach (var m in _mends) foreach (var c in m) n += (float)c.Extent.Width * c.Extent.Height; return n / SunSize / SunSize; } }

    /// <summary>Towards the sun in the plain light. It may wander: see Keep.</summary>
    public Vector3 PlainSun { get => _plainSun; set => _plainSun = Vector3.Normalize(value); }

    /// <summary>RS Rider's addition: the plain light of another hour. Follow it with SunChanged when the sun itself has moved.</summary>
    public void PlainLight(Vector3 sun, Vector3 colour, Vector3 around, Vector3 sky) => (_plainSun, _plainSunColour, _sky) = (Vector3.Normalize(sun), colour, (around, sky));

    /// <summary>Forgets the kept maps: everything that stands still has changed.</summary>
    public void SunChanged() { _rested = true; Array.Clear(_window); Array.Clear(_sizes); foreach (var s in _stale) s.Clear(); foreach (var w in _worn) w.Clear(); }

    /// <summary>Something that stands still came, went or changed inside this box: its part of the kept maps is drawn again, square by square over the next frames.</summary>
    /// <param name="by">How far its shape may have moved, in metres: a map whose texels are larger than that stays as it is.</param>
    public void SunChanged(Vector3 lo, Vector3 hi, float by = float.MaxValue)
    {
        for (int i = 0; i < (_scene.SunReach > 0 ? Maps : 2); i++)
            if (_window[i] is { } kept && by > kept.texel) _stale[i].Add((lo, hi));
    }
    /// <summary>RS Rider's addition: whether the second map rests every other frame.</summary>
    public bool TakeTurns = true; bool _rested; float _heldAt; Cascade _held; Vector4 _heldFor;
    readonly List<(Vector3 lo, Vector3 hi)>[] _stale = [[], [], [], []];         // told since the last frame
    /// <summary>The squares of each kept map that wait to be drawn again, by their place on the endless map.</summary>
    readonly Waiting[] _worn = [new(), new(), new(), new()];
    /// <summary>So many squares of one map a frame, a sixteenth of it; all of them while a place is loading.</summary>
    const int MostSquares = Squares * Squares / 16;
    int _mended;
    bool _hurry;
    bool _turned;                           // a map has been drawn for a new sun in this frame
    /// <summary>Whether some of the kept maps still wait for a change to be drawn.</summary>
    public bool SunWaits => _stale.Any(s => s.Count > 0) || _worn.Any(w => w.Count > 0);

    /// <summary>Squares of the endless map, as far as the window on it reaches: 33 each way, so that 64 never meet themselves.</summary>
    sealed class Waiting
    {
        const int Side = 2 * Squares;
        readonly bool[] _on = new bool[Side * Side];
        public int Count { get; private set; }
        static int At(int x, int y) => (y & Side - 1) * Side + (x & Side - 1);
        public bool Has(int x, int y) => _on[At(x, y)];
        public void Set(int x, int y, bool on) { ref bool now = ref _on[At(x, y)]; if (now != on) { now = on; Count += on ? 1 : -1; } }
        public void Clear() { Array.Clear(_on); Count = 0; }
        /// <summary>Drops what lies outside a window: it comes in new.</summary>
        public void Keep(int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y < y0 + Side; y++) for (int x = x0; x < x0 + Side; x++) if ((x > x1 || y > y1) && Has(x, y)) Set(x, y, false);
        }
    }

    /// <summary>Changes one thing that stands still, from the next picture on: a door that opened, a barrel that broke (no clusters left), a wall that came down.</summary>
    /// <param name="ball">Middle and reach of where it is now, in the world.</param>
    public void Change(int thing, in Placed to, Vector4 ball)
    {
        if (thing >= _scene.Still) throw new ArgumentOutOfRangeException(nameof(thing), "What moves is sent every frame anyway");
        ref var bounds = ref CollectionsMarshal.AsSpan(_scene.BoundsList)[thing];
        void Stale(Vector4 b) { var r = new Vector3(b.W); var at = new Vector3(b.X, b.Y, b.Z); SunChanged(at - r, at + r); }
        if ((_scene.Objects[thing].Flags & Scene.NoShadow) == 0) Stale(bounds.Sphere);
        if ((to.Flags & Scene.NoShadow) == 0 && ball != bounds.Sphere) Stale(ball);
        _scene.Objects[thing] = to; bounds.Sphere = ball;
        _changed.Add(thing);
    }
    const int MostChanges = 256;            // a frame; the rest go with the next
    readonly List<int> _changed = [];

    static int Wrap(int a, int n) => (a % n + n) % n;
    static int Turns(int a, int n) => (a - Wrap(a, n)) / n;

    // adds the box x0..x1, y0..y1 of the endless map to a look's pieces, cut where the real map wraps
    void AddPieces(int look, int x0, int y0, int x1, int y1, List<ClearRect>? wipe)
    {
        int s = (int)SunSize;
        for (int ty = Turns(y0, s); ty * s < y1; ty++)
            for (int tx = Turns(x0, s); tx * s < x1; tx++)
            {
                int ax = Math.Max(x0, tx * s), ay = Math.Max(y0, ty * s), bx = Math.Min(x1, (tx + 1) * s), by = Math.Min(y1, (ty + 1) * s);
                if (ax >= bx || ay >= by) continue;
                uint i = _f.RegionCount[look - 2]++;
                var cut = new Rect2D(new(ax - tx * s, ay - ty * s), new((uint)(bx - ax), (uint)(by - ay)));
                _cuts[look - 2][i] = cut;
                wipe?.Add(new(cut, 0, 1));
                int at = ((look - 2) * 8 + (int)i) * 8;
                float E(int v) => 2f * v / s - 1;
                (_f.Regions[at], _f.Regions[at + 1], _f.Regions[at + 2], _f.Regions[at + 3], _f.Regions[at + 4], _f.Regions[at + 5]) = (E(ax), E(ay), E(bx), E(by), 2 * tx, 2 * ty);
            }
    }

    // the same map as Cover's, but laid on an endless one that is fixed to the world
    Cascade Keep(int map, Cascade c, Vector3 sun)
    {
        int s = (int)SunSize, square = s / Squares, look = 2 + map;
        float radius = MathF.Sqrt(c.Sphere.W), texel = 2 * radius / s;
        // While the sun wanders over the sky a map goes on with the sun it was drawn for, until the shadow of something 20 m up is a texel and a half off.
        // Then it is drawn whole for the new one, and never two maps in one frame. After a jump all are drawn at once.
        if (_window[map] is { } kept && kept.sun != sun)
        {
            float off = Vector3.Distance(kept.sun, sun), may = 1.5f * texel / 20;
            if (off < 20 * may && (off < may || _turned)) sun = kept.sun; else _turned |= off < 20 * may;
        }
        Vector3 ahead = -sun, right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)), up = Vector3.Cross(ahead, right), centre = new(c.Sphere.X, c.Sphere.Y, c.Sphere.Z);
        // the maps move on in steps, so that most frames draw nothing into them. RS Rider: the near ones in larger steps and to the nearest, for here the eye rides on in every frame
        int step = map < 2 ? NearStep : Step; float half_ = map < 2 ? 0.5f : 0;
        int x = (int)MathF.Floor(Vector3.Dot(centre, right) / texel / step + half_) * step - s / 2, y = (int)MathF.Floor(Vector3.Dot(centre, up) / texel / step + half_) * step - s / 2;
        (c.X, c.Y, c.Z) = (new(right / radius, -1), new(up / radius, -1), new(ahead / (map < 2 ? Depth : FarDepth), 0.5f));

        // What changed since the map was drawn: noted as squares, so that many changes in one place are one, and drawn as a few rectangles of them a frame.
        // A map takes eight pieces in a frame, and what came into sight has gone first.
        void Mend()
        {
            var (stale, worn) = (_stale[map], _worn[map]);
            Vector3 u_ = Vector3.Abs(right), v_ = Vector3.Abs(up);
            int left = Turns(x, square), top = Turns(y, square), end = Turns(x + s - 1, square), foot = Turns(y + s - 1, square);
            foreach (var (lo, hi) in stale)
            {
                Vector3 middle = (lo + hi) / 2, half = (hi - lo) / 2;
                float u = Vector3.Dot(middle, right) / texel, v = Vector3.Dot(middle, up) / texel, ru = Vector3.Dot(half, u_) / texel + 2, rv = Vector3.Dot(half, v_) / texel + 2;
                int On(float a, int from, int to) => (int)Math.Clamp(MathF.Floor(a / square), from, to + 1);
                for (int j = On(v - rv, top, foot); j <= Math.Min(On(v + rv, top - 1, foot), foot); j++)
                    for (int i = On(u - ru, left, end); i <= Math.Min(On(u + ru, left - 1, end), end); i++) worn.Set(i, j, true);
            }
            stale.Clear();
            if (worn.Count == 0) return;
            worn.Keep(left, top, end, foot);
            if (map != _mended) return;
            int room = _hurry ? int.MaxValue : MostSquares;
            for (int j = top; j <= foot; j++)
                for (int i = left; i <= end; i++)
                {
                    if (!worn.Has(i, j)) continue;
                    if (room <= 0 || _f.RegionCount[map] >= 8) return;
                    // as wide as it goes, then as deep, and never over the edge where the real map wraps round
                    int wide = 1, deep = 1;
                    while (wide < room && i + wide <= end && Wrap(i + wide, Squares) != 0 && worn.Has(i + wide, j)) wide++;
                    bool Whole(int row) { for (int k = 0; k < wide; k++) if (!worn.Has(i + k, row)) return false; return true; }
                    while ((deep + 1) * wide <= room && j + deep <= foot && Wrap(j + deep, Squares) != 0 && Whole(j + deep)) deep++;
                    for (int q = 0; q < deep; q++) for (int k = 0; k < wide; k++) worn.Set(i + k, j + q, false);
                    room -= wide * deep;
                    Fill(Math.Max(i * square, x), Math.Max(j * square, y), Math.Min((i + wide) * square, x + s), Math.Min((j + deep) * square, y + s));
                }
        }

        bool[]? touched = map < 2 ? _touched[map] : null;
        if (touched != null) Array.Copy(_lastMoving[map], touched, touched.Length);
        void Mark(bool[] on, int x0, int y0, int x1, int y1)
        {
            (x0, y0, x1, y1) = (Math.Max(x0, x), Math.Max(y0, y), Math.Min(x1, x + s), Math.Min(y1, y + s));
            if (x0 >= x1 || y0 >= y1) return;
            for (int j = (int)MathF.Floor((float)y0 / square); j * square < y1; j++) for (int i = (int)MathF.Floor((float)x0 / square); i * square < x1; i++) on[Wrap(j, Squares) * Squares + Wrap(i, Squares)] = true;
        }

        _wipes[map].Clear();
        void Fill(int x0, int y0, int x1, int y1) { if (x0 >= x1 || y0 >= y1) return; AddPieces(look, x0, y0, x1, y1, _wipes[map]); if (touched != null) Mark(touched, x0, y0, x1, y1); }
        if (_window[map] is { } old && old.texel == texel && old.sun == sun && Math.Abs(old.x - x) < s && Math.Abs(old.y - y) < s)
        {
            int dx = x - old.x, dy = y - old.y;
            Fill(dx > 0 ? old.x + s : x, y, dx > 0 ? x + s : old.x, y + s);
            Fill(Math.Max(x, old.x), dy > 0 ? old.y + s : y, Math.Min(x, old.x) + s, dy > 0 ? y + s : old.y);
        }
        else { Fill(x, y, x + s, y + s); _stale[map].Clear(); _worn[map].Clear(); }
        Mend();
        _window[map] = (x, y, texel, sun);
        float sure = radius - ((map < 2 ? step / 2 : step) + 5) * texel;        // the step it may lag behind, and the filter's width
        c.Sphere.W = sure * sure;
        if (touched == null) return c;
        _mends[map].Clear();

        // mended: where something that moves threw its shadow in the last frame, and what has just come into sight
        for (int j = 0; j < Squares; j++)
            for (int i = 0; i < Squares; i++)
            {
                if (!touched[j * Squares + i]) continue;
                int from = i;
                while (i + 1 < Squares && touched[j * Squares + i + 1]) i++;
                var part = new ImageSubresourceLayers(ImageAspectFlags.DepthBit, 0, (uint)map, 1);
                var at = new Offset3D(from * square, j * square, 0);
                _mends[map].Add(new(part, at, part, at, new((uint)((i - from + 1) * square), (uint)square, 1)));
            }

        AddPieces(look + Maps, x, y, x + s, y + s, null);
        var moving = _lastMoving[map];
        Array.Clear(moving);
        foreach (ref var m in _scene.Moving.AsSpan()) MarkBall(m.Sphere);
        var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList);
        int first = _scene.Moving.Length > 0 ? _scene.FirstBody : bounds.Length, after = _scene.Moving.Length > 0 ? _scene.BodyAt(_scene.Moving.Length) : first;
        for (int i = _scene.Still; i < bounds.Length; i++) if (i < first || i >= after) MarkBall(bounds[i].Sphere);
        void MarkBall(Vector4 ball)
        {
            if (ball.W <= 0) return;
            var at = new Vector3(ball.X, ball.Y, ball.Z);
            float u = Vector3.Dot(at, right) / texel, v = Vector3.Dot(at, up) / texel, r = ball.W / texel + 4;
            Mark(moving, (int)MathF.Floor(u - r), (int)MathF.Floor(v - r), (int)MathF.Ceiling(u + r), (int)MathF.Ceiling(v + r));
        }
        return c;
    }

    void DrawKept(CommandBuffer c, uint look, bool mesh)
    {
        int map = ((int)look - 2) % Maps;
        bool still = look < 2 + Maps;
        var depth = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = (still && map < 2 ? _kept : _sunMap).Levels[map], ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store };
        var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = new(new(0, 0), new(SunSize, SunSize)), LayerCount = 1, PDepthAttachment = &depth };
        _vk.CmdBeginRendering(c, &info);
        if (still)
        {
            var wipe = new ClearAttachment { AspectMask = ImageAspectFlags.DepthBit };
            wipe.ClearValue.DepthStencil.Depth = 1;
            fixed (ClearRect* r = CollectionsMarshal.AsSpan(_wipes[map])) _vk.CmdClearAttachments(c, 1, &wipe, (uint)_wipes[map].Count, r);
        }
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, mesh ? _keepMesh : _keep);
        fixed (Rect2D* r = _cuts[look - 2]) _vk.CmdSetScissor(c, 0, 8, r);
        Say(c, look, 0);
        if (mesh) _g.Mesh!.CmdDrawMeshTasksIndirect(c, _counts.Buffer, (ulong)AtMesh + look * 12, 1, 12);
        else _vk.CmdDrawIndirect(c, _counts.Buffer, (ulong)AtDraw + look * 16, 1, 16);
        DrawHoles(c, look, mesh, 2);
        _vk.CmdEndRendering(c);
    }

    // ---- one frame

    /// <param name="ahead">Bounced light that was worked out ahead for this level.</param>
    /// <param name="rays">False: then nothing is made that rays would need; the light worked out ahead does.</param>
    public void UseFine(Settled? ahead = null, bool rays = true) => Fine ??= new Fine(_g, _scene, _sets, _vertices, _triangles, _sunMap.View, 0, ahead, rays) { SteadyLamps = _scene.Lamps.Count() };

    /// <summary>Forgets the last picture, as after a cut to another place.</summary>
    /// <summary>Frames so far.</summary>
    public ulong FrameCount => _n;

    public void Cut() => _fresh = _cut = true;
    bool _nothing;

    /// <summary>Seconds the last <see cref="Load"/> took until the level's shapes were there, before anything was drawn with them.</summary>
    public double ShapesAfter { get; private set; }

    /// <summary>Draws one place, for nobody to see, until all of the level that it needs has arrived: behind a loading screen or before a picture. False when that took too long.</summary>
    public bool Load(Eye eye, Way way, double seconds)
    {
        var (stream, worn, pictures) = (_scene.Stream, _scene.People?.Wardrobe, Pictures);
        if (stream == null && worn == null && pictures == null) return true;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Cut();
        Draw(eye, way);
        bool InTime() => System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalSeconds < seconds;
        stream?.Unsettle(); worn?.Unsettle();
        // nothing is drawn until the shapes are there: a processor that plays graphics card needs most of a second for each picture
        _nothing = true;
        while (stream is { Settled: false } && InTime()) Draw(eye, new Way { Under = way.Under });
        _nothing = false;
        ShapesAfter = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalSeconds;
        _hurry = true;
        while ((stream is { Settled: false } or { Switches.Count: > 0 } || worn is { Settled: false } || _scene.People is { Waiting: true } || way.KeepSun && SunWaits) && InTime()) Draw(eye, way);
        _hurry = false;
        if (pictures != null)
        {
            pictures.Hurry = true;
            Draw(eye, way);
            pictures.Unsettle(_n);
            while (!pictures.Settled && InTime()) Draw(eye, way);
            pictures.Hurry = false;
        }
        Cut();
        return stream is not { Settled: false } && worn is not { Settled: false } && pictures is not { Settled: false };
    }

    [StructLayout(LayoutKind.Sequential)] struct Push { public ulong Frame; public uint A, B; }

    void Say(CommandBuffer c, uint a, uint b)
    {
        var p = new Push { Frame = _frame.Address, A = a, B = b };
        _vk.CmdPushConstants(c, _layout, ShaderStageFlags.All, 0, 16, &p);
    }

    void Run(CommandBuffer c, Pipeline step, uint a, uint b, uint x, uint y = 1)
    {
        _vk.CmdBindPipeline(c, PipelineBindPoint.Compute, step);
        Say(c, a, b);
        _vk.CmdDispatch(c, x, y, 1);
    }

    void RunCounted(CommandBuffer c, string step, uint a, uint b, nint field, uint index = 0, Memory? from = null)
    {
        _vk.CmdBindPipeline(c, PipelineBindPoint.Compute, _steps[step]);
        Say(c, a, b);
        _vk.CmdDispatchIndirect(c, (from ?? _counts).Buffer, (ulong)field + index * 12);
    }

    static readonly nint AtJobs = Marshal.OffsetOf<Counts>(nameof(Counts.RunJobs)), AtMesh = Marshal.OffsetOf<Counts>(nameof(Counts.RunMesh)), AtDraw = Marshal.OffsetOf<Counts>(nameof(Counts.Draw)), AtHoleMesh = Marshal.OffsetOf<Counts>(nameof(Counts.RunHoles)), AtHoleDraw = Marshal.OffsetOf<Counts>(nameof(Counts.DrawHoles)),
        AtLaterObjects = Marshal.OffsetOf<Counts>(nameof(Counts.RunLaterObjects)), AtLaterClusters = Marshal.OffsetOf<Counts>(nameof(Counts.RunLaterClusters));

    // leaves, hair and sheets, after everything whole, so that what is hidden behind a wall costs no question
    void DrawHoles(CommandBuffer c, uint look, bool mesh, int to)
    {
        if (!_scene.AnyHoles && _scene.Stream == null) return;
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _holes[to + (mesh ? 3 : 0)]);
        Say(c, look, 0);          // lavapipe forgets it for the pixels' part otherwise
        if (mesh) _g.Mesh!.CmdDrawMeshTasksIndirect(c, _counts.Buffer, (ulong)AtHoleMesh + look * 12, 1, 12);
        else _vk.CmdDrawIndirect(c, _counts.Buffer, (ulong)AtHoleDraw + look * 16, 1, 16);
    }

    void DrawClusters(CommandBuffer c, uint look, bool mesh)
    {
        var colour = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = _ids.View, ImageLayout = ImageLayout.General, LoadOp = look == 0 ? AttachmentLoadOp.Clear : AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store };
        colour.ClearValue.Color.Uint32_0 = Scene.None;
        bool sun = look >= 2;
        var depth = colour with { ImageView = sun ? _sunMap.Levels[look - 2] : _depth.View, LoadOp = look == 1 ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear, ClearValue = default };      // the camera's 0 is infinitely far
        if (sun) depth.ClearValue.DepthStencil.Depth = 1;
        var area = sun ? new Extent2D(SunSize, SunSize) : new(DrawnWidth, DrawnHeight);
        var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = new(new(0, 0), area), LayerCount = 1, ColorAttachmentCount = sun ? 0u : 1, PColorAttachments = &colour, PDepthAttachment = &depth };
        _vk.CmdBeginRendering(c, &info);
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, sun ? mesh ? _sunMesh : _sun : mesh ? _hardMesh : _hard);
        Say(c, look, 0);
        if (mesh) _g.Mesh!.CmdDrawMeshTasksIndirect(c, _counts.Buffer, (ulong)AtMesh + look * 12, 1, 12);
        else _vk.CmdDrawIndirect(c, _counts.Buffer, (ulong)AtDraw + look * 16, 1, 16);
        DrawHoles(c, look, mesh, sun ? 1 : 0);
        _vk.CmdEndRendering(c);
    }

    Pipeline GrassPipeline() => _g.Mesh != null ? Graphics("grass.mesh", "idmesh.frag", Pass.Ids, false, 0) : Graphics("grass.vert", "id.frag", Pass.Ids, false, 0);
    // Grass after all else of the camera's, so that walls and people in front of it save its pixels; it hides nothing from anybody (Pyramid)
    void DrawGrass(CommandBuffer c)
    {
        if (_grassCount == 0) return; _g.Wait(c);
        var colour = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = _ids.View, ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }; var depth = colour with { ImageView = _depth.View };
        var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = new(new(0, 0), new Extent2D(DrawnWidth, DrawnHeight)), LayerCount = 1, ColorAttachmentCount = 1, PColorAttachments = &colour, PDepthAttachment = &depth };
        _vk.CmdBeginRendering(c, &info); _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _grass); Say(c, 0, _f.Room / 4 * Looks);
        if (_g.Mesh != null) _g.Mesh.CmdDrawMeshTask(c, (uint)_grassCount, 1, 1); else _vk.CmdDraw(c, 240, (uint)_grassCount, 0, 0);
        _vk.CmdEndRendering(c);
    }

    // what is bright shines over its surroundings: six halvings and back, then exposure and tone
    void Shine(CommandBuffer c)
    {
        void Step(uint level, uint way, uint w, uint h) { Run(c, _styleGlow, level, way, (w + 7) / 8, (h + 7) / 8); _g.Wait(c); }
        for (int l = 0; l < 6; l++) Step((uint)l, 0, DrawnWidth / 2 >> l, DrawnHeight / 2 >> l);
        for (int l = 4; l >= 0; l--) Step((uint)l, 1, DrawnWidth / 2 >> l, DrawnHeight / 2 >> l);
        Step(0, 2, DrawnWidth, DrawnHeight);
    }

    /// <summary>Light, sky, fog and tone of one style at one time of day.</summary>
    public void Show(StyleTime t)
    {
        (_f.Look, _plainSun, _plainSunColour) = (t.Look, t.Sun, t.SunColour);
        for (int i = 0; i < Math.Min(8, _scene.Burning.Count); i++) _f.Look.Fire[i] = _scene.Burning[i];
        if (Fine != null) Fine.Mood = t.Mood;
        Lamps.Clear();
        if (t.Lamp != Vector3.Zero) foreach (var l in _scene.Lights) Lamps.Add(new() { At = new(l.X, l.Y, l.Z), Range = 1 + 10 * MathF.Sqrt(l.W), Colour = t.Lamp * l.W, Closest = 0.7f });
        if (Fine != null) Fine.SteadyLamps = Lamps.Count;
        SunChanged();
    }

    // the style street's 24 feet nearest to the eye
    void Feet(Vector3 eye)
    {
        Span<float> far = stackalloc float[24];
        far.Fill(30 * 30);
        Span<Vector4> feet = stackalloc Vector4[24];
        feet.Clear();
        foreach (var foot in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.Feet))
        {
            float d = Vector3.DistanceSquared(new(foot.X, foot.Y, foot.Z), eye);
            if (d >= far[23]) continue;
            int at = 23;
            for (; at > 0 && far[at - 1] > d; at--) (far[at], feet[at]) = (far[at - 1], feet[at - 1]);
            (far[at], feet[at]) = (d, foot);
        }
        // the program takes four at a time: rows of x, of y, of z and of how wide
        for (int i = 0; i < 6; i++)
        {
            Vector4 a = feet[i * 4], b = feet[i * 4 + 1], c = feet[i * 4 + 2], e = feet[i * 4 + 3];
            (_f.Look.Feet[i], _f.Look.Feet[6 + i], _f.Look.Feet[12 + i], _f.Look.Feet[18 + i]) = (new(a.X, b.X, c.X, e.X), new(a.Y, b.Y, c.Y, e.Y), new(a.Z, b.Z, c.Z, e.Z), new(a.W, b.W, c.W, e.W));
        }
    }

    /// <summary>The camera of a frame, for anything that has to put a mark over a place in the world.</summary>
    public static Eye Camera(Vector3 at, Vector3 look, float fov, float near, float time, Vector3? up = null)
    {
        Vector3 ahead = Vector3.Normalize(look), right = Vector3.Normalize(Vector3.Cross(up ?? Vector3.UnitY, ahead));
        float fy = 1 / MathF.Tan(fov * MathF.PI / 360);
        return new Eye { At = at, Near = near, Right = right, Up = Vector3.Cross(ahead, right), Ahead = ahead, Fx = fy * Height / Width, Fy = fy, Time = time };
    }

    /// <summary>How many frames went to the card; <see cref="Timing.Frame"/> is this just after one was sent.</summary>
    public ulong Sent => _n;
    /// <summary>What handing the last frame over took, in ms.</summary>
    public double Sending { get; private set; }

    /// <summary>Waits until the card can take another frame, so that input read after this is as fresh as can be.</summary>
    public Timing? Ready() => Collect(_slots[_n % (ulong)_slots.Length]);

    // all are there from the start, except in a scene that is only for the finer light
    Pipeline Resolve(uint i) => _resolve[i].Handle != 0 ? _resolve[i] : _resolve[i] = Compute("resolve.comp", i | _kinds);

    /// <summary>Swaps in a compute shader that was compiled again while running.</summary>
    public void Reload(string name, byte[] code)
    {
        Finish();
        _g.Fresh[name] = code;
        name = name.Replace(".still.", ".");         // without rays the program has another file: fine.glsl
        if (name == "resolve.comp") for (int i = 0; i < _resolve.Length; i++) _resolve[i] = default;
        else if (Fine != null && (Fine.Has(name[..^5]) || Fine.Has(name[..^5] + " ahead"))) Fine.Load(name[..^5]);
        else if (_steps.ContainsKey(name[..^5])) _steps[name[..^5]] = Compute(name, 0);
        else if (name is "grass.mesh" or "grass.vert") _grass = GrassPipeline();
        else throw new ArgumentException($"No step is called {name}");
    }

    /// <summary>Sends one frame off, and returns the timing of the frame that had to be finished first, if there was one.</summary>
    /// <param name="show">Puts the finished picture in a window; it adds its commands, and sends them.</param>
    public Timing? Draw(Eye eye, Way way, IShow? show = null)
    {
        var slot = _slots[_n++ % (ulong)_slots.Length];
        Timing? old = Collect(slot);
        long start = Stopwatch.GetTimestamp();
        Nvidia.Sending();

        bool finer = way.Fine && (_g.Rays || Fine != null), first = _fresh;
        if (finer)
        {
            UseFine(); Fine.Below = way.Under;
            eye = Fine.Shift(eye, way.Parts, first);
            (_f.Sun, _f.SunColour) = Fine.Now.Shining();
        }
        else (_f.Sun, _f.SunColour) = (_plainSun, _plainSunColour);
        (_f.Ambient, _f.Clear) = way.Under ? Scene.Underground : _sky;
        if (way.Under) _f.SunColour = default;
        _f.Before = _fresh ? eye : _f.Now;
        _f.Now = eye;
        if (_scene.Feet.Count > 0) Feet(eye.At);
        if (_scene.Stream != null) _f.ObjectCount = Math.Max((uint)_scene.Objects.Count, _scene.Stream.ObjectTop);
        if (_scene.Stream is { } came) { foreach (var (lo, hi, by) in came.Switches) SunChanged(lo, hi, by); came.Switches.Clear(); }       // the kept shadows of what came or went in the last frame
        if (_nothing) _f.ObjectCount = 0;
        // leaves fall in small steps, and the kept shadows follow over the next frames; only a jump has them all drawn at once
        float bare = finer ? MathF.Ceiling(Fine!.Bare * 64) / 64 : 0;
        if (bare != _f.Bare) { if (MathF.Abs(bare - _f.Bare) > 0.03f) SunChanged(); else SunChanged(new(-5000), new(5000)); _f.Bare = bare; }
        _f.White = finer ? Fine!.White : 0;
        _f.LampCount = 0;
        if (way.Lamps)
        {
            int lit = Math.Min(Lamps.Count, (int)MaxLamps);
            CollectionsMarshal.AsSpan(Lamps)[..lit].CopyTo(_lit);
            if (_scene.LevelLamps != _farOf)
            {
                _farOf = _scene.LevelLamps;
                if (_farOf?.Far() is { } map) { _farLamps = _g.Put<uint>(map); _f.FarLamps = _farLamps.Address; }
            }
            _f.Blow = Blow;
            (_f.LampsEnd, _f.FarPower) = (_farOf?.End ?? 0, way.Fine && Fine != null ? Fine.Now.LampPower : 1);
            _f.LampCount = (uint)(_scene.LevelLamps?.Add(eye, _lit, lit, way.Fine ? 25 : 0) ?? lit);
            if (Fine != null) (Fine.LevelLampsFrom, Fine.Flashes) = (_scene.LevelLamps != null ? lit : int.MaxValue, lit > Fine.SteadyLamps);
            if (way.Fine && Fine != null && Fine.Now.LampPower != 1) foreach (ref var l in _lit.AsSpan(0, (int)_f.LampCount)) l.Colour *= Fine.Now.LampPower;
        }
        _f.FillColour = !way.Fill ? default : way.Under ? Scene.Glimmer : _fill;
        (_f.Kept, _f.Keep) = MustSee; _f.LodBias = 2 / Eased;
        _f.FullDetail = way.FullDetail ? 1u : 0;
        _f.ShowMode = way.Show;
        _f.LampLo = new((MathF.Floor(eye.At.X / LampCell) - LampsX / 2) * LampCell, (MathF.Floor(eye.At.Y / LampCell) - LampsY / 2) * LampCell, (MathF.Floor(eye.At.Z / LampCell) - LampsZ / 2) * LampCell);
        _f.Occlusion = way.Cull && way.Occlusion && !_fresh ? 1u : 0;
        _f.Backfaces = way.Cull ? 1u : 0;
        _f.Cascades = default;
        bool keep = way.KeepSun && way.Sun;
        for (int i = 0; i < 2; i++) _sizes[i] = keep ? MathF.Max(_sizes[i], 1e-6f) : 0;
        _f.Cascades[0] = Cover(eye, _f.Sun, eye.Near, _scene.Split, ref _sizes[0]);
        _f.Cascades[1] = Cover(eye, _f.Sun, _scene.Split, _scene.ShadowFar, ref _sizes[1]);
        float reach = way.KeepSun && _scene.SunReach > 0 ? _scene.SunReach * 0.97f : _scene.ShadowFar;
        (_f.ShadowFade, _f.ShadowFadeOver) = (0.64f * reach * reach, 0.36f * reach * reach);       // URP lets shadows go over the last fifth of the way
        bool halfCorners = way.HalfCorners || finer;       // the finer light has corners of its own from its rays
        _f.HalfCorners = halfCorners ? 1u : 0;
        (_f.KeepSun, _f.Still) = (keep ? 1u : 0, (uint)_scene.Still);
        for (int i = 0; i < 2 * Maps; i++) _f.RegionCount[i] = 0;
        if (keep)
        {
            for (int i = 0; i < Maps; i++) { _mended = (_mended + 1) % Maps; if (_stale[_mended].Count + _worn[_mended].Count > 0) break; }      // one map a frame
            _turned = false;
            _f.Cascades[0] = Keep(0, _f.Cascades[0], _f.Sun);
            // RS Rider: shadows more than 20 m away (Scene.Split) move every other frame, unless frames are slow or the eye jumped
            float since = eye.Time - _heldAt; _heldAt = eye.Time; Vector4 now1 = _f.Cascades[1].Sphere;
            _rested = TakeTurns && !_rested && (_mended != 1 || _worn[1].Count + _stale[1].Count == 0) && _window[1] != null && since is >= 0 and < 1 / 45f && Vector3.DistanceSquared(new(now1.X, now1.Y, now1.Z), new(_heldFor.X, _heldFor.Y, _heldFor.Z)) < 4;
            if (_rested) { _f.Cascades[1] = _held; _mends[1].Clear(); } else { _heldFor = now1; _held = _f.Cascades[1] = Keep(1, _f.Cascades[1], _f.Sun); }
            for (int i = 2; i < Maps && _scene.SunReach > 0; i++) _f.Cascades[i] = Keep(i, Ring(eye.At, i == 2 ? _scene.SunReach / 4 : _scene.SunReach), _f.Sun);
        }
        else if (way.Sun) SunChanged();     // the other way draws over the map
        _fresh = false;
        bool mesh = way.Mesh && _g.Mesh != null;
        // unless nothing moves: then every shadow is kept
        bool shade = way.Sun && way.Cull && (!keep || _scene.Objects.Count > _scene.Still);
        (_f.ShadeOn, _f.ShadeSoft) = (shade ? 1u : 0, finer ? 0.6f : 0);

        var c = slot.Commands;
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        Gpu.Check(_vk.BeginCommandBuffer(c, &begin));
        _vk.ResetQueryPool(_g.Device, slot.Times, 0, (uint)Steps.Length + 1);
        uint stamp = 0;
        void Stamp() => _vk.CmdWriteTimestamp2(c, stamp == 0 ? PipelineStageFlags2.TopOfPipeBit : PipelineStageFlags2.AllCommandsBit, slot.Times, stamp++);
        Stamp();
        var set = _set;
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 0, 1, &set, 0, null);
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Graphics, _layout, 0, 1, &set, 0, null);
        (_bones, _bonesBefore, _moving, _movingBefore) = (_bonesBefore, _bones, _movingBefore, _moving);
        (_f.Bones, _f.BonesBefore, _f.Moving, _f.MovingBefore) = (_bones.Address, _cut ? _bones.Address : _bonesBefore.Address, _moving.Address, _cut ? _moving.Address : _movingBefore.Address);
        _cut = false;
        var casting = way.Effects ? Casting : null;
        (_f.CastFirst, _f.CastCount, _f.CastNow, _f.FxBudget) = (casting?.First ?? 0, casting?.Count ?? 0, casting?.Ticks ?? 0, casting?.Budget ?? 8);
        _f.SeenEvery = Pictures == null ? 0 : Pictures.Hurry ? 17 : (uint)(_n & 15) * 7 % 16 + 1;
        fixed (Frame* f = &_f) _vk.CmdUpdateBuffer(c, _frame.Buffer, 0, (ulong)sizeof(Frame), f);
        // nothing counted yet; steps that run on a count are one wide in the other two directions
        Counts none = default;
        for (int l = 0; l < Looks; l++) none.RunJobs[l * 3 + 1] = none.RunJobs[l * 3 + 2] = 1;
        none.RunLaterClusters[1] = none.RunLaterClusters[2] = 1;
        _vk.CmdUpdateBuffer(c, _counts.Buffer, 0, (ulong)sizeof(Counts), &none);
        if (shade) _vk.CmdFillBuffer(c, _shade.Buffer, 0, Vk.WholeSize, 0);
        if (_f.LampCount > 0) _vk.CmdFillBuffer(c, _lampCells.Buffer, 0, (LampsX * LampsY * LampsZ + 1) * (ulong)((_f.LampCount + 31) / 32) * 4, 0);
        uint glows = way.Effects ? (uint)((Fight?.SparkCount ?? 0) + More()) : 0;
        int glow = way.Effects ? BeginGlow(c, glows) : GlowSteps, corner = 0;
        ulong finished = _n > (ulong)_slots.Length ? _n - (ulong)_slots.Length : 0;
        _scene.People?.Clothe(eye, _f.LodBias, _n - 1, finished);
        Send(c, slot, way);
        _grassCount = Grass && finer && !_nothing && _f.White < 0.5f && _scene.Grass is { } grass ? grass.Pick(eye, _pieces) : 0;
        if (_grassCount > 0) fixed (uint* p = _pieces) _vk.CmdUpdateBuffer(c, _visible.Buffer, (ulong)_f.Room / 4 * Looks * 8, (ulong)_grassCount * 8, p);
        slot.Frame = _n;
        if (Pictures is { } pictures) { _vk.CmdFillBuffer(c, pictures.Seen.Buffer, 0, Vk.WholeSize, 0); pictures.Frame(c, _n, finished); }
        if (_scene.Stream is { } stream) stream.Frame(c, _n - 1, (int)((_n - 1) % (ulong)_slots.Length), eye, finished);
        _g.Wait(c);

        if (_scene.Moving.Length > 0)
        {
            uint pieces = (uint)(_scene.BodyAt(_scene.Moving.Length) - _scene.FirstBody + 63) / 64;
            Run(c, _steps["bodies"], (uint)_scene.Moving.Length, 0, Math.Min(pieces, 32768), (pieces + 32767) / 32768);
        }
        if (_scene.People != null) Run(c, _steps["people"], 0, (uint)_scene.Moving.Length, (uint)(_scene.Moving.Length + 63) / 64);
        else if (_scene.Moving.Length > 0) Run(c, _steps["poses"], 0, (uint)_scene.Moving.Length, (uint)(_scene.Moving.Length * _f.BoneCount + 63) / 64);     
        _g.Wait(c);
        // Beside the steps that find out what to draw go others that need nothing of theirs: what glows from here on, shade in corners and lamps once the camera's depths are there.
        // The card stops for both together. None of them sends rays: those must not run beside anything big. What they take counts to whatever step they run beside.
        bool deep = false, more = false, pyramid = _f.Occlusion == 0 || _f.CastCount == 0;      // the card's particles hide behind this frame's depths
        uint W8 = (DrawnWidth + 7) / 8, H8 = (DrawnHeight + 7) / 8, w8 = halfCorners ? (W8 + 1) / 2 : W8, h8 = halfCorners ? (H8 + 1) / 2 : H8;
        void Beside()
        {
            more = false;
            if (glow < GlowSteps && pyramid) { Glow(c, glow++); more = true; }
            if (!deep || corner > 2) return;
            if (corner == 0)
            {
                if (way.Lamps) { Run(c, _steps["tiles"], 0, 0, (DrawnWidth + 15) / 16, (DrawnHeight + 15) / 16); more = true; }
                if (_f.LampCount > 0)
                {
                    float most = 0;
                    foreach (ref readonly var l in _lit.AsSpan(0, (int)_f.LampCount)) most = MathF.Max(most, l.Range);
                    uint blocks = Math.Min((uint)MathF.Ceiling(((most * 1.001f + 0.01f) * 2 / LampCell + 2) / 4), LampsX / 4);
                    Run(c, _steps["lampgrid"], blocks, 0, _f.LampCount, blocks * blocks * blocks);
                }
            }
            if (way.Corners) { if (corner == 0) Run(c, _steps["corners"], 0, 0, w8, h8); else Run(c, _steps["blur"], (uint)corner - 1, 0, w8, h8); more = true; }
            corner++;
        }
        void Next() { _g.Wait(c); Beside(); }
        void Pyramid()
        {
            // six levels at a time
            for (uint l = 0; l < _hzb.Levels.Length; l += 6)
            {
                uint texel = 64u << (int)l;
                Run(c, _steps["hzb"], l, 0, (DrawnWidth + texel - 1) / texel, (DrawnHeight + texel - 1) / texel);
                Next();
            }
        }
        // from every object to lists of what to draw, for several looks side by side
        void Pick(ReadOnlySpan<uint> looks)
        {
            foreach (uint l in looks) Run(c, _steps["objects"], l, 0, (_f.ObjectCount + 63) / 64);
            Next();
            foreach (uint l in looks) RunCounted(c, "clusters", l, 0, AtJobs, l);
            Next();
            foreach (uint l in looks) Run(c, _steps["args"], l, 0, 1);
            Next();
        }
        Beside();
        Pick([0]);
        Stamp();
        DrawClusters(c, 0, mesh);
        if (_f.Occlusion == 0) DrawGrass(c);
        deep = _f.Occlusion == 0;       // the camera's depths are whole after this
        Next();
        Stamp();
        if (_f.Occlusion != 0)
        {
            Pyramid();
            if (!pyramid) { pyramid = true; Beside(); }
            Stamp();
            RunCounted(c, "objects", 1, 0, AtLaterObjects);
            Next();
            RunCounted(c, "clusters", 1, 0, AtJobs, 1);
            RunCounted(c, "clusters", 1, 1, AtLaterClusters);
            Next();
            Run(c, _steps["args"], 1, 0, 1);
            Next();
            DrawClusters(c, 1, mesh);
            DrawGrass(c);
            deep = true;
            Next();
            Stamp();
        }
        else { Stamp(); Stamp(); }
        // the next picture hides things behind what the first look drew: a pyramid with less in it hides less, never too much
        if (way.Cull && way.Occlusion && _f.Occlusion == 0) Pyramid();
        Stamp();

        // the sun's maps come after the camera, which by now knows where shade is looked at
        if (shade)
        {
            Run(c, _steps["shade"], 0, 0, (DrawnWidth + 15) / 16, (DrawnHeight + 15) / 16);
            Next();
            Run(c, _steps["shade"], 1, 0, 16, 16);
            Next();
            Run(c, _steps["shade"], 1, 3, 2, 2);
            Next();
        }
        Stamp();
        if (keep)
        {
            Span<uint> which = stackalloc uint[Looks];
            int looks = 0;
            for (uint l = 2; l < Looks; l++) if (_f.RegionCount[l - 2] > 0 && (l < 2 + Maps || shade || !way.Cull)) which[looks++] = l;       // nothing new in sight: nothing to pick
            if (looks > 0) Pick(which[..looks]);
            Stamp();
            bool drew = false, mended = false;
            for (uint i = 0; i < Maps; i++) if (_f.RegionCount[(int)i] > 0) { DrawKept(c, 2 + i, mesh); drew = true; }
            if (drew) Next();
            foreach (var mend in _mends)
                if (mend.Count > 0) fixed (ImageCopy* p = CollectionsMarshal.AsSpan(mend)) { _vk.CmdCopyImage(c, _kept.Image, ImageLayout.General, _sunMap.Image, ImageLayout.General, (uint)mend.Count, p); mended = true; }
            if (mended) Next();
            for (uint i = 0; i < 2; i++) if (_f.RegionCount[(int)(Maps + i)] > 0) DrawKept(c, 2 + Maps + i, mesh);
        }
        else if (way.Sun) { Pick([2, 3]); Stamp(); DrawClusters(c, 2, mesh); DrawClusters(c, 3, mesh); }
        else Stamp();
        Next();
        Stamp();
        while (more) Next();
        Stamp();
        if (finer)
        {
            Fine!.Draw(c, set, _light, _depth, _frame.Address, way.Parts, first, way.Effects ? _glows ??= Glows : null, way.Effects ? _fx.Buffer : default, (ulong)FxRun);
            _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 0, 1, &set, 0, null);
            Stamp();
        }
        else
        {
            Run(c, way.Style ? way.Corners ? _styledCorners : _styled : Resolve((way.Sun ? 1u : 0) | (way.Lamps ? 2u : 0) | (way.Corners ? 4u : 0) | (way.Effects ? 8u : 0)), 0, 0, W8, H8);
            _g.Wait(c);
            Stamp();
            if (way.Style) { if (way.Effects) Glows(c); Shine(c); }
            else if (way.Effects)
            {
                Glows(c);
                Run(c, _steps["tone"], 0, 0, W8, H8);
                _g.Wait(c);
            }
        }
        Sparks.Clear();
        Stamp();
        uint flats = Fight != null ? way.Interface ? (uint)Fight.QuadCount : 0 : (uint)Math.Min(Quads.Count, MaxQuads);
        if (flats > 0)
        {
            var onto = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = Target.View, ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store };
            var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = new(new(0, 0), new(Width, Height)), LayerCount = 1, ColorAttachmentCount = 1, PColorAttachments = &onto };
            _vk.CmdBeginRendering(c, &info);
            _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _flat);
            Say(c, Width, Height);
            _vk.CmdDraw(c, 6, flats, 0, 0);
            _vk.CmdEndRendering(c);
            _g.Wait(c);
            Quads.Clear();
        }
        if (Nvidia.Frames && finer)
        {
            var all = new ImageCopy { SrcSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), Extent = new(Width, Height, 1) };
            _vk.CmdCopyImage(c, Target.Image, ImageLayout.General, _plain.Image, ImageLayout.General, 1, &all); _g.Wait(c);
            Nvidia.Plain(c, _plain, PlainUse);
        }
        if (way.Interface) Over?.Draw(c, Target);
        var copy = new BufferCopy(0, 0, (ulong)sizeof(Counts));
        _vk.CmdCopyBuffer(c, _counts.Buffer, slot.Counts.Buffer, 1, &copy);
        if (Pictures != null) { var seen = new BufferCopy(0, 0, Pictures.Seen.Size); _vk.CmdCopyBuffer(c, Pictures.Seen.Buffer, slot.Seen.Buffer, 1, &seen); }
        copy = new(0, (ulong)sizeof(Counts), 16);
        _vk.CmdCopyBuffer(c, _fx.Buffer, slot.Counts.Buffer, 1, &copy);
        _g.Wait(c);     // also keeps the next frame from clearing the counts before they are copied
        Stamp();
        var commands = slot.Commands;
        long sending = Stopwatch.GetTimestamp();
        if (show != null) show.Send(commands, Target.Image, slot.Fence, (int)(_n % (ulong)_slots.Length));
        else
        {
            Gpu.Check(_vk.EndCommandBuffer(c));
            var submit = new SubmitInfo { SType = StructureType.SubmitInfo, CommandBufferCount = 1, PCommandBuffers = &commands };
            _g.Submit(submit, slot.Fence); Nvidia.Mark(3); Nvidia.End();
        }
        slot.Busy = true;
        slot.Timing = new() { Frame = _n, Cpu = Stopwatch.GetElapsedTime(start).TotalMilliseconds, Submit = Sending = Stopwatch.GetElapsedTime(sending).TotalMilliseconds };
        return old;
    }

    Action<CommandBuffer>? _glows;       // kept, because making it takes memory every frame
    void Glows(CommandBuffer c)
    {
        // sparks and smoke add up in linear light, then the whole picture goes through the tone curve
        var lit = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = _light.View, ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store };
        var behind = lit with { ImageView = _depth.View, StoreOp = AttachmentStoreOp.None };       // only read, here and by the sparks themselves
        var pass = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = new(new(0, 0), new(DrawnWidth, DrawnHeight)), LayerCount = 1, ColorAttachmentCount = 1, PColorAttachments = &lit, PDepthAttachment = &behind };
        _vk.CmdBeginRendering(c, &pass);
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _spark);
        Say(c, 0, 0);
        _vk.CmdDrawIndirect(c, _fx.Buffer, FxDraw, 1, 16);
        _vk.CmdEndRendering(c);
        _g.Wait(c);
    }

    /// <summary>For checks and measurements: a full list is an error. Off in the game, which takes coarser shapes before a list is full.</summary>
    public static bool Strict = true;
    /// <summary>For tests: how many clusters all lists together have room for. 0: as many as the scene asks for.</summary>
    public static uint SmallRoom;
    /// <summary>1 with all the detail there should be, larger when there is more in sight than the lists have room for.</summary>
    public float Eased { get; private set; } = 1;
    bool _saidEased;
    ulong _easedAt;         // what was sent before this frame doesn't know of the last change yet

    void Ease(in Counts c)
    {
        if (Strict || _n < _easedAt + (ulong)_slots.Length + 1) return;
        if (c.Overflow != 0 || c.Asked > 900)
        {
            Eased = MathF.Min(Eased * (c.Overflow != 0 ? Math.Clamp(c.Asked / 800f, 1.3f, 4) : 1.05f), 64);
            if (c.Overflow != 0) SunChanged();          // what is kept of the shadows has holes now
            if (!_saidEased) { _saidEased = true; Core.Log.Warn($"More in sight than there is room for ({c.Asked / 10}% of a list): coarser shapes for now"); }
        }
        else if (Eased > 1 && c.Asked < 700)
        {
            Eased = MathF.Max(1, Eased * 0.95f);
            if (Eased == 1) SunChanged();           // the kept shadows were drawn from coarser shapes
        }
        else return;
        _easedAt = _n;
    }

    Timing? Collect(Slot s)
    {
        if (!s.Busy) return null;
        var fence = s.Fence;
        // asking again and again wakes up at once; a sleeping wait comes back up to a millisecond late, which shows as uneven frames
        long since = Stopwatch.GetTimestamp();
        for (; _vk.GetFenceStatus(_g.Device, fence) == Result.NotReady && Stopwatch.GetElapsedTime(since).TotalMilliseconds < 8;) Thread.SpinWait(50);
        Gpu.Check(_vk.WaitForFences(_g.Device, 1, &fence, true, 240_000_000_000));
        Gpu.Check(_vk.ResetFences(_g.Device, 1, &fence));
        s.Busy = false;
        var t = stackalloc ulong[Steps.Length + 1];
        Gpu.Check(_vk.GetQueryPoolResults(_g.Device, s.Times, 0, (uint)Steps.Length + 1, (nuint)((Steps.Length + 1) * 8), t, 8, QueryResultFlags.Result64Bit | QueryResultFlags.ResultWaitBit));
        double stood = Stopwatch.GetElapsedTime(since).TotalMilliseconds;       // the cloud's card calls a frame done before it is, and only its times come late
        if (stood < 0.05) stood = 0;        // only the asking
        var timing = s.Timing;
        timing.Steps = s.Taken;
        (timing.Waited, timing.From, timing.To) = (stood, t[0] * (double)_g.TickMs, t[Steps.Length] * (double)_g.TickMs);
        for (int i = 0; i < Steps.Length; i++) timing.Steps[i] = (t[i + 1] - t[i]) * (double)_g.TickMs;
        timing.Gpu = (t[Steps.Length] - t[0]) * (double)_g.TickMs;
        timing.Counts = *(Counts*)s.Counts.Mapped;
        var fx = (uint*)((byte*)s.Counts.Mapped + sizeof(Counts));
        (timing.Sparks, timing.Painted, timing.Share) = (fx[0], fx[1] * 64f / (DrawnWidth * DrawnHeight), BitConverter.UInt32BitsToSingle(fx[2]));
        _share = timing.Share;
        if (timing.Counts.Overflow != 0 && Strict) throw new InvalidOperationException($"A list is too short ({timing.Counts.Overflow})");
        Pictures?.Note(new((void*)s.Seen.Mapped, Pictures.Materials * 8), s.Frame);
        Ease(timing.Counts);
        return timing;
    }

    /// <summary>Waits for everything sent; the last frame's timing.</summary>
    public Timing Finish()
    {
        Timing? last = null;
        for (int i = 0; i < _slots.Length; i++) last = Collect(_slots[(_n + (ulong)i) % (ulong)_slots.Length]) ?? last;
        return last ?? default;
    }

    public byte[] Read()
    {
        Finish();
        var to = _g.Room(Width * Height * 4, true);
        _g.Once(c =>
        {
            var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(Width, Height, 1) };
            _vk.CmdCopyImageToBuffer(c, Target.Image, ImageLayout.General, to.Buffer, 1, &copy);
        });
        var pixels = new byte[Width * Height * 4];
        Marshal.Copy(to.Mapped, pixels, 0, pixels.Length);
        _g.Free(to);
        return pixels;
    }
}

/// <summary>Something that shows a finished picture: ends and sends the frame's commands.</summary>
interface IShow { void Send(CommandBuffer c, Image picture, Fence fence, int slot); }
