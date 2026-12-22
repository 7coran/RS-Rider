using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Interface;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// Draws the map (M) under the interface: paper, the shapes of one floor, and icons. Each floor lies on the card once; moving and zooming change
/// three numbers. The picture is only drawn again when the view or a mark changed, otherwise it is copied. Shaders: shaders/map*.
/// </summary>
sealed unsafe class MapPainter : IMapPainter
{
    const int Most = 2048;
    const SampleCountFlags Fine = SampleCountFlags.Count4Bit;
    struct Mark { public float X, Z, Size, Turn, From, Until; public uint Icon, Rgba; }
    struct Push { public ulong List; public float X, Z, Ppm, Ui, W, H; public uint Paper, Edge; }
    struct Land { public Memory Corners, Triangles; public uint Count; }

    readonly Gpu _g; readonly Vk _vk;
    readonly Stage _stage;
    readonly Picture _fine, _whole;
    readonly PipelineLayout _layout;
    readonly DescriptorSet _set;
    readonly Pipeline _paper, _shape, _icon;
    readonly Memory[] _marks;
    readonly Mark[] _next = new Mark[Most];
    readonly Dictionary<MapMesh[], Land[]> _lands = [];
    Land[] _land = [];
    MapTheme _theme = MapTheme.Slate();
    Push _look;
    int _count, _floor, _n;
    bool _old = true, _marksOld = true;

    public bool Shown { get; set; }

    public MapPainter(Gpu gpu, Stage stage, Flats flats, uint width, uint height, int inFlight)
    {
        (_g, _vk, _stage) = (gpu, gpu.Vk, stage);
        _fine = gpu.Canvas(width, height, Format.R8G8B8A8Unorm, ImageUsageFlags.ColorAttachmentBit, samples: Fine);
        _whole = gpu.Canvas(width, height, Format.R8G8B8A8Unorm, ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.TransferSrcBit);
        _marks = Enumerable.Range(0, inFlight + 1).Select(_ => gpu.Room(Most * (ulong)sizeof(Mark), true)).ToArray();

        var smooth = new SamplerCreateInfo { SType = StructureType.SamplerCreateInfo, MagFilter = Filter.Linear, MinFilter = Filter.Linear, MipmapMode = SamplerMipmapMode.Linear, MaxLod = 4, MipLodBias = -0.3f, AddressModeU = SamplerAddressMode.ClampToEdge, AddressModeV = SamplerAddressMode.ClampToEdge, AddressModeW = SamplerAddressMode.ClampToEdge };
        Gpu.Check(_vk.CreateSampler(gpu.Device, &smooth, null, out var sampler));
        var part = new DescriptorSetLayoutBinding(0, DescriptorType.CombinedImageSampler, 1, ShaderStageFlags.FragmentBit);
        var layout = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = 1, PBindings = &part };
        DescriptorSetLayout sets;
        Gpu.Check(_vk.CreateDescriptorSetLayout(gpu.Device, &layout, null, &sets));
        var room = new DescriptorPoolSize(DescriptorType.CombinedImageSampler, 1);
        var pool = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = 1, PPoolSizes = &room };
        Gpu.Check(_vk.CreateDescriptorPool(gpu.Device, &pool, null, out var pools));
        var take = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = pools, DescriptorSetCount = 1, PSetLayouts = &sets };
        Gpu.Check(_vk.AllocateDescriptorSets(gpu.Device, &take, out _set));
        var image = new DescriptorImageInfo(sampler, flats.Page(Art.Map(MapIcon.You).Page).View, ImageLayout.General);
        var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = _set, DescriptorCount = 1, DescriptorType = DescriptorType.CombinedImageSampler, PImageInfo = &image };
        _vk.UpdateDescriptorSets(gpu.Device, 1, &write, 0, null);

        var push = new PushConstantRange(ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, (uint)sizeof(Push));
        var all = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 1, PSetLayouts = &sets, PushConstantRangeCount = 1, PPushConstantRanges = &push };
        Gpu.Check(_vk.CreatePipelineLayout(gpu.Device, &all, null, out _layout));
        (_paper, _shape, _icon) = (Pipe("map_paper"), Pipe("map_shape"), Pipe("map_icon"));
        flats.Under = Draw;
    }

    Pipeline Pipe(string name)
    {
        var main = (byte*)SilkMarshal.StringToPtr("main");
        var stages = stackalloc PipelineShaderStageCreateInfo[2];
        stages[0] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.VertexBit, Module = _g.Shader(name + ".vert"), PName = main };
        stages[1] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.FragmentBit, Module = _g.Shader(name + ".frag"), PName = main };
        var vertex = new PipelineVertexInputStateCreateInfo { SType = StructureType.PipelineVertexInputStateCreateInfo };
        var assembly = new PipelineInputAssemblyStateCreateInfo { SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleList };
        var states = stackalloc DynamicState[2] { DynamicState.Viewport, DynamicState.Scissor };
        var dynamic = new PipelineDynamicStateCreateInfo { SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 2, PDynamicStates = states };
        var view = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = 1, ScissorCount = 1 };
        var raster = new PipelineRasterizationStateCreateInfo { SType = StructureType.PipelineRasterizationStateCreateInfo, LineWidth = 1 };
        var samples = new PipelineMultisampleStateCreateInfo { SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = Fine };
        // colours come out already multiplied by how much they cover
        var write = new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit, BlendEnable = true, SrcColorBlendFactor = BlendFactor.One, DstColorBlendFactor = BlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = BlendFactor.One, DstAlphaBlendFactor = BlendFactor.One };
        var blend = new PipelineColorBlendStateCreateInfo { SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = 1, PAttachments = &write };
        var format = Format.R8G8B8A8Unorm;
        var into = new PipelineRenderingCreateInfo { SType = StructureType.PipelineRenderingCreateInfo, ColorAttachmentCount = 1, PColorAttachmentFormats = &format };
        var info = new GraphicsPipelineCreateInfo
        {
            SType = StructureType.GraphicsPipelineCreateInfo, PNext = &into, StageCount = 2, PStages = stages, PVertexInputState = &vertex, PInputAssemblyState = &assembly, PViewportState = &view,
            PRasterizationState = &raster, PMultisampleState = &samples, PColorBlendState = &blend, PDynamicState = &dynamic, Layout = _layout,
        };
        Gpu.Check(_vk.CreateGraphicsPipelines(_g.Device, default, 1, &info, null, out var p));
        return p;
    }

    public void SetTheme(MapTheme theme) => (_theme, _old) = (theme, true);

    /// <summary>The first time these floors are shown it waits for the card, so show each map once while loading. After that it only turns to them.</summary>
    public void SetFloors(MapMesh[] floors)
    {
        if (!_lands.TryGetValue(floors, out _land!))
        {
            _vk.QueueWaitIdle(_g.Queue);
            _lands[floors] = _land = [.. floors.Select(f => new Land { Corners = _g.Put(f.Corners), Triangles = _g.Put(f.Triangles), Count = (uint)f.Triangles.Count })];
        }
        _old = true;
    }

    public void SetMarks(List<MapMark> marks, int floor, uint hidden)
    {
        _count = 0;
        foreach (ref readonly var m in CollectionsMarshal.AsSpan(marks))
        {
            if (m.Floor != floor || (hidden & 1u << (int)m.Group) != 0 || _count == Most) continue;
            _next[_count++] = new() { X = m.X, Z = m.Z, Size = m.Size, Turn = m.Turn * Maths.ToRadians, From = m.From, Until = m.Until, Icon = (uint)m.Icon, Rgba = m.Tint };
        }
        _old = _marksOld = true;
    }

    public void Paint(MapView view, int floor)
    {
        _floor = floor;
        _look = new() { X = view.X, Z = view.Z, Ppm = view.Scale * _stage.Scale, Ui = _stage.Scale, W = _whole.Width, H = _whole.Height, Paper = _theme.Paper, Edge = _theme.PaperEdge };
        _old = true;
    }

    void Draw(CommandBuffer c, Picture onto)
    {
        if (!Shown || _look.Ppm == 0f) return;
        if (_old) Again(c);
        var copy = new ImageCopy { SrcSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), Extent = new(Math.Min(onto.Width, _whole.Width), Math.Min(onto.Height, _whole.Height), 1) };
        _g.Wait(c);
        _vk.CmdCopyImage(c, _whole.Image, ImageLayout.General, onto.Image, ImageLayout.General, 1, &copy);
        _g.Wait(c);
    }

    void Again(CommandBuffer c)
    {
        _old = false;
        if (_marksOld)
        {
            _marksOld = false;
            _n = (_n + 1) % _marks.Length;
            _next.AsSpan(0, _count).CopyTo(new Span<Mark>((void*)_marks[_n].Mapped, Most));
        }
        _g.Wait(c);
        var at = new RenderingAttachmentInfo
        {
            SType = StructureType.RenderingAttachmentInfo, ImageView = _fine.View, ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.DontCare, StoreOp = AttachmentStoreOp.DontCare,
            ResolveMode = ResolveModeFlags.AverageBit, ResolveImageView = _whole.View, ResolveImageLayout = ImageLayout.General,
        };
        var area = new Rect2D(new(0, 0), new(_whole.Width, _whole.Height));
        var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = area, LayerCount = 1, ColorAttachmentCount = 1, PColorAttachments = &at };
        _vk.CmdBeginRendering(c, &info);
        var set = _set;
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Graphics, _layout, 0, 1, &set, 0, null);
        var port = new Viewport(0, 0, _whole.Width, _whole.Height, 0, 1);
        _vk.CmdSetViewport(c, 0, 1, &port);
        _vk.CmdSetScissor(c, 0, 1, &area);
        Say(c, 0);
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _paper);
        _vk.CmdDraw(c, 3, 1, 0, 0);
        if ((uint)_floor < (uint)_land.Length && _land[_floor].Count > 0)
        {
            Say(c, _land[_floor].Corners.Address);
            _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _shape);
            _vk.CmdBindIndexBuffer(c, _land[_floor].Triangles.Buffer, 0, IndexType.Uint32);
            _vk.CmdDrawIndexed(c, _land[_floor].Count, 1, 0, 0, 0);
        }
        if (_count > 0)
        {
            Say(c, _marks[_n].Address);
            _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _icon);
            _vk.CmdDraw(c, 6, (uint)_count, 0, 0);
        }
        _vk.CmdEndRendering(c);
    }

    void Say(CommandBuffer c, ulong list)
    {
        var push = _look with { List = list };
        _vk.CmdPushConstants(c, _layout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, (uint)sizeof(Push), &push);
    }
}
