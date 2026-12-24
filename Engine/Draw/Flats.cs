using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Interface;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// Puts the interface on the picture: one draw for everything a <see cref="Stage"/> shows, whatever pictures it uses. While nothing on it changes,
/// nothing is sent to the card. Shaders: shaders/flat.vert, flat.frag.
/// </summary>
sealed unsafe class Flats
{
    const int Most = 16384;
    struct Slot { public Memory Shapes, Letters; }
    struct Push { public ulong Shapes; public float W, H; }

    readonly Gpu _g; readonly Vk _vk;
    readonly Stage _stage;
    readonly Slot[] _slots;
    readonly Memory _shapes;
    readonly Picture _letters;
    readonly Picture?[] _pages = new Picture?[Album.Most];
    readonly int[] _versions = new int[Album.Most];
    readonly PipelineLayout _layout;
    readonly DescriptorSet _set;
    readonly Pipeline _pipe;
    readonly Sampler _smooth;
    int _sent = -1, _n;
    uint _count;

    public Flats(Gpu gpu, Stage stage, int inFlight)
    {
        (_g, _vk, _stage) = (gpu, gpu.Vk, stage);
        ulong size = Most * (ulong)sizeof(Flat);
        _shapes = gpu.Room(size);
        int side = stage.LetterSheet.side;
        _slots = Enumerable.Range(0, inFlight + 1).Select(_ => new Slot { Shapes = gpu.Room(size, true), Letters = gpu.Room((ulong)(side * side), true) }).ToArray();
        _letters = gpu.Grey(new byte[side * side], (uint)side, (uint)side);

        var smooth = new SamplerCreateInfo { SType = StructureType.SamplerCreateInfo, MagFilter = Filter.Linear, MinFilter = Filter.Linear, MipmapMode = SamplerMipmapMode.Linear, MaxLod = 12, MipLodBias = -0.3f, AddressModeU = SamplerAddressMode.Repeat, AddressModeV = SamplerAddressMode.Repeat, AddressModeW = SamplerAddressMode.Repeat };
        Gpu.Check(_vk.CreateSampler(gpu.Device, &smooth, null, out _smooth));

        var parts = stackalloc DescriptorSetLayoutBinding[2];
        parts[0] = new(0, DescriptorType.CombinedImageSampler, 1, ShaderStageFlags.FragmentBit);
        parts[1] = new(1, DescriptorType.CombinedImageSampler, Album.Most, ShaderStageFlags.FragmentBit);
        var flags = stackalloc DescriptorBindingFlags[2] { 0, DescriptorBindingFlags.PartiallyBoundBit };
        var some = new DescriptorSetLayoutBindingFlagsCreateInfo { SType = StructureType.DescriptorSetLayoutBindingFlagsCreateInfo, BindingCount = 2, PBindingFlags = flags };
        var layout = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, PNext = &some, BindingCount = 2, PBindings = parts };
        DescriptorSetLayout sets;
        Gpu.Check(_vk.CreateDescriptorSetLayout(gpu.Device, &layout, null, &sets));
        var room = new DescriptorPoolSize(DescriptorType.CombinedImageSampler, Album.Most + 1);
        var pool = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = 1, PPoolSizes = &room };
        Gpu.Check(_vk.CreateDescriptorPool(gpu.Device, &pool, null, out var pools));
        var take = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = pools, DescriptorSetCount = 1, PSetLayouts = &sets };
        Gpu.Check(_vk.AllocateDescriptorSets(gpu.Device, &take, out _set));
        var push = new PushConstantRange(ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, (uint)sizeof(Push));
        var all = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 1, PSetLayouts = &sets, PushConstantRangeCount = 1, PPushConstantRanges = &push };
        Gpu.Check(_vk.CreatePipelineLayout(gpu.Device, &all, null, out _layout));
        Write(0, 0, _letters);
        _pipe = Pipe();
        Pages();
    }

    void Write(uint binding, int at, Picture p)
    {
        var image = new DescriptorImageInfo(_smooth, p.View, ImageLayout.General);
        var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = _set, DstBinding = binding, DstArrayElement = (uint)at, DescriptorCount = 1, DescriptorType = DescriptorType.CombinedImageSampler, PImageInfo = &image };
        _vk.UpdateDescriptorSets(_g.Device, 1, &write, 0, null);
    }

    Pipeline Pipe()
    {
        var main = (byte*)SilkMarshal.StringToPtr("main");
        var stages = stackalloc PipelineShaderStageCreateInfo[2];
        stages[0] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.VertexBit, Module = _g.Shader("flat.vert"), PName = main };
        stages[1] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.FragmentBit, Module = _g.Shader("flat.frag"), PName = main };
        var vertex = new PipelineVertexInputStateCreateInfo { SType = StructureType.PipelineVertexInputStateCreateInfo };
        var assembly = new PipelineInputAssemblyStateCreateInfo { SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleList };
        var states = stackalloc DynamicState[2] { DynamicState.Viewport, DynamicState.Scissor };
        var dynamic = new PipelineDynamicStateCreateInfo { SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 2, PDynamicStates = states };
        var view = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = 1, ScissorCount = 1 };
        var raster = new PipelineRasterizationStateCreateInfo { SType = StructureType.PipelineRasterizationStateCreateInfo, LineWidth = 1 };
        var samples = new PipelineMultisampleStateCreateInfo { SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = SampleCountFlags.Count1Bit };
        // colours come out already multiplied by how much they cover
        var write = new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit, BlendEnable = true, SrcColorBlendFactor = BlendFactor.One, DstColorBlendFactor = BlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = BlendFactor.One, DstAlphaBlendFactor = BlendFactor.One };
        var blend = new PipelineColorBlendStateCreateInfo { SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = 1, PAttachments = &write };
        var format = Format.R8G8B8A8Unorm;
        var into = new PipelineRenderingCreateInfo { SType = StructureType.PipelineRenderingCreateInfo, ColorAttachmentCount = 1, PColorAttachmentFormats = &format };
        var info = new GraphicsPipelineCreateInfo
        {
            SType = StructureType.GraphicsPipelineCreateInfo, PNext = &into, StageCount = 2, PStages = stages, PVertexInputState = &vertex, PInputAssemblyState = &assembly, PViewportState = &view,
            PRasterizationState = &raster, PMultisampleState = &samples, PColorBlendState = &blend, PDynamicState = &dynamic, Layout = _layout,
        };
        Gpu.Check(_vk.CreateGraphicsPipelines(_g.Device, _g.Programs.Cache, 1, &info, null, out var p));
        return p;
    }

    /// <summary>Pictures that are new or have changed go to the card. Waits for the card, so ask for pictures before the game runs (Stage does for its sheets').</summary>
    void Pages()
    {
        var all = _stage.Pictures.Pages;
        for (int i = 0; i < all.Count; i++)
        {
            var page = all[i];
            if (_versions[i] == page.Version || page.Pixels == null) continue;
            _versions[i] = page.Version;
            Upload(i, page);
        }
    }

    // on its own: a method with a lambda takes memory each time its variables come into being, used or not, and this ran for every page of every frame
    void Upload(int i, Interface.Album.Page page)
    {
        if (_pages[i] is not { } p)
        {
            uint levels = (uint)Math.Log2(Math.Max(page.Width, page.Height)) + 1;
            p = _g.Canvas((uint)page.Width, (uint)page.Height, Format.R8G8B8A8Unorm, ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit | ImageUsageFlags.TransferSrcBit, levels);
            _pages[i] = p;
            _g.Idle();
            Write(1, i, p);
        }
        var from = _g.Room((ulong)page.Pixels!.Length, true);
        var to = new Span<byte>((void*)from.Mapped, page.Pixels.Length);
        for (int k = 0; k < to.Length; k += 4)
        {
            int a = page.Pixels[k + 3];
            to[k] = (byte)((page.Pixels[k] * a + 127) / 255); to[k + 1] = (byte)((page.Pixels[k + 1] * a + 127) / 255); to[k + 2] = (byte)((page.Pixels[k + 2] * a + 127) / 255); to[k + 3] = (byte)a;
        }
        _g.Once(c =>
        {
            var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(p.Width, p.Height, 1) };
            _vk.CmdCopyBufferToImage(c, from.Buffer, p.Image, ImageLayout.General, 1, &copy);
            for (uint l = 1; l < p.Levels.Length; l++)
            {
                _g.Wait(c);
                var b = new ImageBlit { SrcSubresource = new(ImageAspectFlags.ColorBit, l - 1, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, l, 0, 1) };
                b.SrcOffsets[1] = new((int)Math.Max(p.Width >> (int)l - 1, 1), (int)Math.Max(p.Height >> (int)l - 1, 1), 1);
                b.DstOffsets[1] = new((int)Math.Max(p.Width >> (int)l, 1), (int)Math.Max(p.Height >> (int)l, 1), 1);
                _vk.CmdBlitImage(c, p.Image, ImageLayout.General, p.Image, ImageLayout.General, 1, &b, Filter.Linear);
            }
            _g.Wait(c);
        });
        _g.Free(from);
        if (page.Version == 1) page.Pixels = null;       // came from a file and will not change
    }

    /// <summary>Drawn onto the picture just before the interface: the map.</summary>
    public Action<CommandBuffer, Picture>? Under;
    /// <summary>A page of the stage's pictures on the card.</summary>
    public Picture Page(int page) { Pages(); return _pages[page] ?? throw new InvalidOperationException("No such page"); }

    /// <summary>Records what the stage shows now, onto a finished picture in General layout.</summary>
    public void Draw(CommandBuffer c, in Picture onto)
    {
        Under?.Invoke(c, onto);
        Pages();
        ref var slot = ref _slots[_n++ % _slots.Length];
        bool sent = false;
        var (side, pixels, from, to) = _stage.LetterSheet;
        if (to > from)
        {
            pixels.AsSpan(from * side, (to - from) * side).CopyTo(new Span<byte>((byte*)slot.Letters.Mapped + from * side, (to - from) * side));
            var copy = new BufferImageCopy { BufferOffset = (ulong)(from * side), ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageOffset = new(0, from, 0), ImageExtent = new((uint)side, (uint)(to - from), 1) };
            _g.Wait(c);
            _vk.CmdCopyBufferToImage(c, slot.Letters.Buffer, _letters.Image, ImageLayout.General, 1, &copy);
            _stage.LettersTaken();
            sent = true;
        }
        if (_sent != _stage.Version)
        {
            _sent = _stage.Version;
            _count = (uint)Math.Min(_stage.Count, Most);
            _stage.Flats.AsSpan(0, (int)_count).CopyTo(new Span<Flat>((void*)slot.Shapes.Mapped, Most));
            var copy = new BufferCopy(0, 0, _count * (ulong)sizeof(Flat));
            if (!sent) _g.Wait(c);
            if (_count > 0) _vk.CmdCopyBuffer(c, slot.Shapes.Buffer, _shapes.Buffer, 1, &copy);
            sent = true;
        }
        if (_count == 0) return;
        if (sent) _g.Wait(c);
        var at = new RenderingAttachmentInfo { SType = StructureType.RenderingAttachmentInfo, ImageView = onto.View, ImageLayout = ImageLayout.General, LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store };
        var area = new Rect2D(new(0, 0), new(onto.Width, onto.Height));
        var info = new RenderingInfo { SType = StructureType.RenderingInfo, RenderArea = area, LayerCount = 1, ColorAttachmentCount = 1, PColorAttachments = &at };
        _vk.CmdBeginRendering(c, &info);
        _vk.CmdBindPipeline(c, PipelineBindPoint.Graphics, _pipe);
        var set = _set;
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Graphics, _layout, 0, 1, &set, 0, null);
        var port = new Viewport(0, 0, onto.Width, onto.Height, 0, 1);
        _vk.CmdSetViewport(c, 0, 1, &port);
        _vk.CmdSetScissor(c, 0, 1, &area);
        var push = new Push { Shapes = _shapes.Address, W = onto.Width, H = onto.Height };
        _vk.CmdPushConstants(c, _layout, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit, 0, (uint)sizeof(Push), &push);
        _vk.CmdDraw(c, 6, _count, 0, 0);
        _vk.CmdEndRendering(c);
        _g.Wait(c);
    }
}
