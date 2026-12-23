using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Silk.NET.Core;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.EXT;
using Silk.NET.Vulkan.Extensions.KHR;
using Sapien.Core;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace Sapien.Engine;

readonly record struct Memory(VkBuffer Buffer, ulong Address, ulong Size, nint Mapped);
readonly record struct Picture(Image Image, ImageView View, ImageView[] Levels, uint Width, uint Height);

/// <summary>The graphics card through Vulkan 1.3: the few things the renderer needs. Taken from ../CityRenderer, plus packed maps, layers and a window to show pictures in.</summary>
sealed unsafe partial class Gpu : IDisposable
{
    public readonly Vk Vk = Start();
    static Vk Start() { try { return Nvidia.Api(); } catch (FileNotFoundException e) { throw NoVulkan(e.Message); } }
    public readonly string Name;
    public readonly float TickMs;
    public readonly ExtMeshShader? Mesh;
    /// <summary>Whether the card can follow rays itself (Light/).</summary>
    public readonly bool Rays;
    public readonly Queue Queue;
    public Device Device;
    public readonly Instance Instance;
    public readonly PhysicalDevice Card;
    readonly PhysicalDeviceMemoryProperties _memory;
    readonly CommandPool _pool;
    public readonly uint Family;
    /// <summary>The queue that only copies, on cards that have one: loading then runs beside the picture. Otherwise the same as Family.</summary>
    public readonly uint CopyFamily;
    readonly Queue _copyQueue;
    /// <summary>Held by whoever uses the main queue: loading may do so from its own thread.</summary>
    public readonly Lock QueueLock = new();
    long _used;
    /// <summary>What the driver made of the shaders, from the last start on.</summary>
    public readonly Programs Programs;
    /// <summary>How much memory the card has of its own.</summary>
    public long Whole { get { long most = 0; for (int i = 0; i < _memory.MemoryHeapCount; i++) if (_memory.MemoryHeaps[i].Flags.HasFlag(MemoryHeapFlags.DeviceLocalBit)) most = Math.Max(most, (long)_memory.MemoryHeaps[i].Size); return s_asked.Memory > 0 ? Math.Min(most, s_asked.Memory) : most; } }
    /// <summary>To try what an older card gets, whatever the program: `-no-rays`, `-no-mesh`, `-memory 4` (GB).</summary>
    static readonly (bool Rays, bool Mesh, long Memory) s_asked = Asked(Environment.GetCommandLineArgs());
    static (bool, bool, long) Asked(string[] args) { int m = Array.IndexOf(args, "-memory"); return (!args.Contains("-no-rays"), !args.Contains("-no-mesh"), m > 0 && m + 1 < args.Length && double.TryParse(args[m + 1], System.Globalization.CultureInfo.InvariantCulture, out double gb) ? (long)(gb * (1L << 30)) : 0); }
    public ulong Used => (ulong)Interlocked.Read(ref _used);

    public static void Check(Result r) 
    {
        if (r == Result.Success) return;
        throw r == Result.ErrorDeviceLost ? new Core.CardLost("while drawing") : new InvalidOperationException("Vulkan: " + r);
    }

    /// <summary>What every card has to be able to do, beside Vulkan 1.3. Mesh shaders and rays are used where they are, and not missed where they aren't.</summary>
    static (PhysicalDeviceFeatures2, PhysicalDeviceVulkan11Features, PhysicalDeviceVulkan12Features, PhysicalDeviceVulkan13Features) Needs() => (
        // gl_PrimitiveID in a pixel shader counts as a geometry shader feature
        new() { SType = StructureType.PhysicalDeviceFeatures2, Features = new PhysicalDeviceFeatures { SamplerAnisotropy = true, TextureCompressionBC = true, DepthClamp = true, GeometryShader = true, DrawIndirectFirstInstance = true, MultiDrawIndirect = true, VertexPipelineStoresAndAtomics = true, MultiViewport = true, ShaderStorageImageWriteWithoutFormat = true, ShaderStorageImageReadWithoutFormat = true, ShaderStorageImageExtendedFormats = true, ShaderInt64 = true } },
        new() { SType = StructureType.PhysicalDeviceVulkan11Features },
        new()
        {
            SType = StructureType.PhysicalDeviceVulkan12Features, BufferDeviceAddress = true, ScalarBlockLayout = true, ShaderInt8 = true, StorageBuffer8BitAccess = true,
            DescriptorIndexing = true, TimelineSemaphore = true, ShaderSampledImageArrayNonUniformIndexing = true, DescriptorBindingPartiallyBound = true, DescriptorBindingUpdateUnusedWhilePending = true, RuntimeDescriptorArray = true, HostQueryReset = true, ShaderOutputViewportIndex = true,
        },
        new() { SType = StructureType.PhysicalDeviceVulkan13Features, DynamicRendering = true, Synchronization2 = true, Maintenance4 = true });

    /// <summary>What a card lacks of it, by Vulkan's names; empty: it will do.</summary>
    public static string[] Lacks(Vk vk, PhysicalDevice card)
    {
        vk.GetPhysicalDeviceProperties(card, out var about); uint version = about.ApiVersion; if (version < Vk.Version13) return [$"Vulkan 1.3 (it has {version >> 22 & 127}.{version >> 12 & 1023})"];
        var can13 = new PhysicalDeviceVulkan13Features { SType = StructureType.PhysicalDeviceVulkan13Features }; var can12 = new PhysicalDeviceVulkan12Features { SType = StructureType.PhysicalDeviceVulkan12Features, PNext = &can13 };
        var can11 = new PhysicalDeviceVulkan11Features { SType = StructureType.PhysicalDeviceVulkan11Features, PNext = &can12 }; var can = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2, PNext = &can11 }; vk.GetPhysicalDeviceFeatures2(card, &can);
        var (f, f11, f12, f13) = Needs(); return [.. Of(f.Features, can.Features), .. Of(f11, can11), .. Of(f12, can12), .. Of(f13, can13)];
        static IEnumerable<string> Of<T>(T need, T has) where T : struct => typeof(T).GetFields().Where(x => x.FieldType == typeof(Bool32) && (Bool32)x.GetValue(need)! && (!(Bool32)x.GetValue(has)! || x.Name == Without)).Select(x => x.Name);
    }

    /// <summary>For tests: after so many submissions the card counts as lost. 0: never.</summary>
    public static int LoseAfter;

    /// <param name="window">The instance extensions a window needs, or none to draw without one.</param>
    public Gpu(bool validate, string? want, nint window = 0, uint windowCount = 0)
    {
        var app = new ApplicationInfo { SType = StructureType.ApplicationInfo, ApiVersion = Vk.Version13 };
        var layer = (byte*)SilkMarshal.StringToPtr("VK_LAYER_KHRONOS_validation");
        var make = new InstanceCreateInfo { SType = StructureType.InstanceCreateInfo, PApplicationInfo = &app, EnabledLayerCount = validate ? 1u : 0, PpEnabledLayerNames = &layer, EnabledExtensionCount = windowCount, PpEnabledExtensionNames = (byte**)window };
        if (Vk.CreateInstance(&make, null, out Instance) is var began && began != Result.Success) throw NoVulkan(began.ToString());
        Vk.CurrentInstance = Instance;

        uint n = 0;
        Vk.EnumeratePhysicalDevices(Instance, &n, null);
        var cards = new PhysicalDevice[n];
        fixed (PhysicalDevice* p = cards) Vk.EnumeratePhysicalDevices(Instance, &n, p);
        PhysicalDeviceProperties Of(PhysicalDevice d) { Vk.GetPhysicalDeviceProperties(d, out var p); return p; }
        string Called(PhysicalDevice d) { var p = Of(d); return SilkMarshal.PtrToString((nint)p.DeviceName)!; }
        foreach (var d in cards) Log.Say("Card: " + About(d));
        cards = [.. cards.Where(d => want == null || Called(d).Contains(want, StringComparison.OrdinalIgnoreCase))]; if (cards.Length == 0) throw NoVulkan(want == null ? "no graphics card answers" : "no card is called " + want);
        // a laptop has two: the separate card, unless only the other one can do it
        Card = cards.OrderByDescending(d => Lacks(Vk, d).Length == 0).ThenByDescending(d => Of(d).DeviceType == PhysicalDeviceType.DiscreteGpu).First();
        var props = Of(Card);
        Name = Called(Card);
        if (Lacks(Vk, Card) is { Length: > 0 } lacks) throw new CardUnfit($"The graphics card, {Name}, or its driver lacks something the game needs.\n\n{Newest} If the driver is the newest already, the card is too old for this game.\n\n(It lacks {string.Join(", ", lacks)}.)");
        TickMs = props.Limits.TimestampPeriod * 1e-6f;
        Vk.GetPhysicalDeviceMemoryProperties(Card, out _memory);

        uint count = 0;
        Vk.EnumerateDeviceExtensionProperties(Card, (byte*)null, &count, null);
        var extensions = new ExtensionProperties[count];
        fixed (ExtensionProperties* p = extensions) Vk.EnumerateDeviceExtensionProperties(Card, (byte*)null, &count, p);
        var canMesh = new PhysicalDeviceMeshShaderFeaturesEXT { SType = StructureType.PhysicalDeviceMeshShaderFeaturesExt }; var can = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2, PNext = &canMesh }; Vk.GetPhysicalDeviceFeatures2(Card, &can);
        bool mesh = s_asked.Mesh && canMesh.MeshShader && extensions.Any(e => SilkMarshal.PtrToString((nint)e.ExtensionName) == ExtMeshShader.ExtensionName);

        string[] rays = [KhrAccelerationStructure.ExtensionName, "VK_KHR_ray_query", "VK_KHR_deferred_host_operations"];
        Rays = s_asked.Rays && rays.All(r => extensions.Any(e => SilkMarshal.PtrToString((nint)e.ExtensionName) == r));

        Vk.GetPhysicalDeviceQueueFamilyProperties(Card, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* p = families) Vk.GetPhysicalDeviceQueueFamilyProperties(Card, &count, p);
        Family = (uint)Array.FindIndex(families, f => f.QueueFlags.HasFlag(QueueFlags.GraphicsBit | QueueFlags.ComputeBit));

        int copies = Array.FindIndex(families, f => f.QueueFlags.HasFlag(QueueFlags.TransferBit) && (f.QueueFlags & (QueueFlags.GraphicsBit | QueueFlags.ComputeBit)) == 0);
        CopyFamily = copies < 0 ? Family : (uint)copies;

        float one = 1;
        var queue = stackalloc DeviceQueueCreateInfo[2];
        queue[0] = new() { SType = StructureType.DeviceQueueCreateInfo, QueueFamilyIndex = Family, QueueCount = 1, PQueuePriorities = &one };
        queue[1] = queue[0] with { QueueFamilyIndex = CopyFamily };
        var meshes = new PhysicalDeviceMeshShaderFeaturesEXT { SType = StructureType.PhysicalDeviceMeshShaderFeaturesExt, MeshShader = true };
        var trees = new PhysicalDeviceAccelerationStructureFeaturesKHR { SType = StructureType.PhysicalDeviceAccelerationStructureFeaturesKhr, AccelerationStructure = true };
        var queries = new PhysicalDeviceRayQueryFeaturesKHR { SType = StructureType.PhysicalDeviceRayQueryFeaturesKhr, RayQuery = true, PNext = &trees };
        void* next = mesh ? &meshes : null;
        // when memory runs short, Windows moves something of ours into ordinary memory, and what every frame draws into must not be it: that made one step take three times as long, for good
        const string Ranking = "VK_EXT_memory_priority"; var ranks = new PhysicalDeviceMemoryPriorityFeaturesEXT { SType = StructureType.PhysicalDeviceMemoryPriorityFeaturesExt, MemoryPriority = true };
        if (_ranks = extensions.Any(e => SilkMarshal.PtrToString((nint)e.ExtensionName) == Ranking)) { ranks.PNext = next; next = &ranks; }
        if (Rays) { trees.PNext = next; next = &queries; }
        var (f, f11, f12, f13) = Needs(); f.PNext = &f11; f11.PNext = &f12; f12.PNext = &f13; f13.PNext = next;
        var names = new List<string>();
        if (mesh) names.Add(ExtMeshShader.ExtensionName);
        if (Rays) names.AddRange(rays);
        if (_ranks) names.Add(Ranking);
        if (windowCount > 0) names.Add(KhrSwapchain.ExtensionName);
        var extension = (byte**)SilkMarshal.StringArrayToPtr(names);
        var create = new DeviceCreateInfo { SType = StructureType.DeviceCreateInfo, PNext = &f, QueueCreateInfoCount = CopyFamily == Family ? 1u : 2, PQueueCreateInfos = queue, EnabledExtensionCount = (uint)names.Count, PpEnabledExtensionNames = extension };
        Check(Vk.CreateDevice(Card, &create, null, out Device));
        Vk.CurrentDevice = Device;
        Nvidia.Open(Card);
        Vk.GetDeviceQueue(Device, Family, 0, out Queue);
        Vk.GetDeviceQueue(Device, CopyFamily, 0, out _copyQueue);
        if (mesh && Vk.TryGetDeviceExtension(Instance, Device, out ExtMeshShader m)) Mesh = m;
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = Family, Flags = CommandPoolCreateFlags.ResetCommandBufferBit };
        Check(Vk.CreateCommandPool(Device, &pool, null, out _pool));
        Programs = new(this);
    }

    /// <summary>Every send to the main queue goes through here: loading may use the same one from its own thread.</summary>
    int _submitted;
    readonly Lock _copyLock = new();
    public void Submit(in SubmitInfo s, Fence fence) { if (LoseAfter > 0 && Interlocked.Increment(ref _submitted) >= LoseAfter) Check(Result.ErrorDeviceLost); lock (QueueLock) fixed (SubmitInfo* p = &s) Check(Vk.QueueSubmit(Queue, 1, p, fence)); }
    public void SubmitCopy(in SubmitInfo s) { if (CopyFamily == Family) Submit(s, default); else lock (_copyLock) fixed (SubmitInfo* p = &s) Check(Vk.QueueSubmit(_copyQueue, 1, p, default)); }

    bool Has(uint allowed, MemoryPropertyFlags need)
    {
        for (int i = 0; i < _memory.MemoryTypeCount; i++) if ((allowed >> i & 1) != 0 && _memory.MemoryTypes[i].PropertyFlags.HasFlag(need)) return true;
        return false;
    }

    uint Kind(uint allowed, MemoryPropertyFlags need)
    {
        for (int i = 0; i < _memory.MemoryTypeCount; i++)
            if ((allowed >> i & 1) != 0 && _memory.MemoryTypes[i].PropertyFlags.HasFlag(need)) return (uint)i;
        throw new InvalidOperationException("No memory of kind " + need);
    }

    readonly bool _ranks;
    /// <summary>What stays on the card when there isn't room for all: what frames draw into, then shapes and lists, then what was made ahead, last the pictures.</summary>
    public const float Drawn = 1, Listed = 0.75f, Made = 0.6f, Pictured = 0.25f;

    public DeviceMemory Allocate(MemoryRequirements r, MemoryPropertyFlags need, bool address, float rank)
    {
        var ranked = new MemoryPriorityAllocateInfoEXT { SType = StructureType.MemoryPriorityAllocateInfoExt, Priority = rank };
        var flags = new MemoryAllocateFlagsInfo { SType = StructureType.MemoryAllocateFlagsInfo, Flags = MemoryAllocateFlags.DeviceAddressBit, PNext = _ranks ? &ranked : null };
        var info = new MemoryAllocateInfo { SType = StructureType.MemoryAllocateInfo, PNext = address ? &flags : _ranks ? &ranked : null, AllocationSize = r.Size, MemoryTypeIndex = Kind(r.MemoryTypeBits, need) };
        Check(Vk.AllocateMemory(Device, &info, null, out var m));
        if (need == MemoryPropertyFlags.DeviceLocalBit) Interlocked.Add(ref _used, (long)r.Size);
        _given[m.Handle] = need == MemoryPropertyFlags.DeviceLocalBit ? (long)r.Size : 0;
        return m;
    }

    /// <param name="back">Read by the processor: from ordinary memory, which is many times faster to read.</param>
    /// <param name="shared">Written by the copy queue while the main queue reads other parts of it.</param>
    public Memory Room(ulong size, bool host = false, bool shared = false, bool back = false)
    {
        BufferUsageFlags use = BufferUsageFlags.StorageBufferBit | BufferUsageFlags.TransferDstBit | BufferUsageFlags.TransferSrcBit | BufferUsageFlags.ShaderDeviceAddressBit | BufferUsageFlags.IndirectBufferBit | BufferUsageFlags.IndexBufferBit;
        if (Rays) use |= BufferUsageFlags.AccelerationStructureStorageBitKhr | BufferUsageFlags.AccelerationStructureBuildInputReadOnlyBitKhr;
        var info = new BufferCreateInfo { SType = StructureType.BufferCreateInfo, Size = Math.Max(size, 16), Usage = use };
        var both = stackalloc uint[] { Family, CopyFamily };
        if ((shared || host) && Family != CopyFamily) { info.SharingMode = SharingMode.Concurrent; info.QueueFamilyIndexCount = 2; info.PQueueFamilyIndices = both; }
        Check(Vk.CreateBuffer(Device, &info, null, out var b));
        Vk.GetBufferMemoryRequirements(Device, b, out var r);
        // The cloud's card in software reads one element past a full list, in loops that have just ended (it throws the value away), and died where the list ended with its page:
        // 256 lamps in sight did it. No element is longer.
        r.Size += 1024;
        const MemoryPropertyFlags Host = MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit;
        var m = Allocate(r, !host ? MemoryPropertyFlags.DeviceLocalBit : back && Has(r.MemoryTypeBits, Host | MemoryPropertyFlags.HostCachedBit) ? Host | MemoryPropertyFlags.HostCachedBit : Host, true, Listed);
        Check(Vk.BindBufferMemory(Device, b, m, 0));
        var a = new BufferDeviceAddressInfo { SType = StructureType.BufferDeviceAddressInfo, Buffer = b };
        void* mapped = null;
        if (host) Check(Vk.MapMemory(Device, m, 0, Vk.WholeSize, 0, &mapped));
        _owned[b.Handle] = m;
        if (Dirty) { if (host) new Span<byte>(mapped, (int)info.Size).Fill(0xCD); else Once(c => Vk.CmdFillBuffer(c, b, 0, Vk.WholeSize, 0xCDCDCDCD)); }
        return new(b, Vk.GetBufferDeviceAddress(Device, &a), info.Size, (nint)mapped);
    }

    /// <summary>For tests (-dirty): new memory begins full of rubbish, as it can on any computer. What reads it before writing it shows at once.</summary>
    public static bool Dirty;

    readonly Dictionary<ulong, DeviceMemory> _owned = [];
    /// <summary>What each piece of memory that <see cref="Allocate"/> gave and nobody returned counts among the used.</summary>
    readonly System.Collections.Concurrent.ConcurrentDictionary<ulong, long> _given = [];
    /// <summary>Gives a buffer's memory back, for what is only needed while loading.</summary>
    public void Free(Memory m)
    {
        Vk.DestroyBuffer(Device, m.Buffer, null);
        if (_owned.Remove(m.Buffer.Handle, out var memory)) { if (_given.TryRemove(memory.Handle, out long was)) Interlocked.Add(ref _used, -was); Vk.FreeMemory(Device, memory, null); }
    }

    public Memory Put<T>(List<T> data, uint more = 0) where T : unmanaged => Put<T>(CollectionsMarshal.AsSpan(data), more);

    /// <param name="more">Places left free behind the data, for loading to fill.</param>
    public Memory Put<T>(ReadOnlySpan<T> data, uint more = 0) where T : unmanaged
    {
        ulong size = (ulong)data.Length * (ulong)sizeof(T);
        var to = Room(size + more * (ulong)sizeof(T), shared: more > 0);
        if (size == 0) return to;
        const ulong Part = 64 << 20;
        var from = Room(Math.Min(size, Part), true);
        fixed (T* p = data)
            for (ulong at = 0; at < size; at += Part)
            {
                ulong n = Math.Min(Part, size - at);
                System.Buffer.MemoryCopy((byte*)p + at, (void*)from.Mapped, n, n);
                ulong start = at;
                Once(c => { var copy = new BufferCopy(0, start, n); Vk.CmdCopyBuffer(c, from.Buffer, to.Buffer, 1, &copy); });
            }
        Free(from);
        return to;
    }

    public CommandBuffer Commands()
    {
        var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = _pool, Level = CommandBufferLevel.Primary, CommandBufferCount = 1 };
        CommandBuffer c;
        Check(Vk.AllocateCommandBuffers(Device, &info, &c));
        return c;
    }

    /// <summary>Records, runs and waits: for loading and saving only.</summary>
    public void Once(Action<CommandBuffer> record, [CallerMemberName] string who = "")
    {
        Halted(who);
        var c = Commands();
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        Check(Vk.BeginCommandBuffer(c, &begin));
        record(c);
        Check(Vk.EndCommandBuffer(c));
        var s = new SubmitInfo { SType = StructureType.SubmitInfo, CommandBufferCount = 1, PCommandBuffers = &c };
        lock (QueueLock) { Check(Vk.QueueSubmit(Queue, 1, &s, default)); Check(Vk.QueueWaitIdle(Queue)); }
        Vk.FreeCommandBuffers(Device, _pool, 1, &c);
    }

    /// <summary>Waits until the card has done everything that was sent. A picture hangs meanwhile, so only while loading.</summary>
    public void Idle([CallerMemberName] string who = "") { Halted(who); lock (QueueLock) lock (_copyLock) Check(Vk.DeviceWaitIdle(Device)); }

    /// <summary>Set while somebody plays: whatever stands still for the card then is a hitch, and is written down.</summary>
    public bool Playing;
    public int Halts { get; private set; }
    void Halted(string who) { if (Playing && Halts++ < 8) Core.Log.Warn($"The game stood still for the card ({who}): this belongs in loading"); }

    /// <summary>Everything before is finished and visible to everything after.</summary>
    public void Wait(CommandBuffer c)
    {
        var m = new MemoryBarrier2
        {
            SType = StructureType.MemoryBarrier2, SrcStageMask = PipelineStageFlags2.AllCommandsBit, DstStageMask = PipelineStageFlags2.AllCommandsBit,
            SrcAccessMask = AccessFlags2.MemoryWriteBit, DstAccessMask = AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit,
        };
        var d = new DependencyInfo { SType = StructureType.DependencyInfo, MemoryBarrierCount = 1, PMemoryBarriers = &m };
        Vk.CmdPipelineBarrier2(c, &d);
    }

    public void Ready(CommandBuffer c, Image image, ImageAspectFlags aspect, ImageLayout from = ImageLayout.Undefined, ImageLayout to = ImageLayout.General)
    {
        var b = new ImageMemoryBarrier2
        {
            SType = StructureType.ImageMemoryBarrier2, SrcStageMask = PipelineStageFlags2.AllCommandsBit, DstStageMask = PipelineStageFlags2.AllCommandsBit, DstAccessMask = AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit,
            SrcAccessMask = AccessFlags2.MemoryWriteBit, OldLayout = from, NewLayout = to, Image = image, SubresourceRange = new(aspect, 0, Vk.RemainingMipLevels, 0, Vk.RemainingArrayLayers),
        };
        var d = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &b };
        Vk.CmdPipelineBarrier2(c, &d);
    }

    public Picture Canvas(uint width, uint height, Format format, ImageUsageFlags use, uint levels = 1, uint layers = 1, SampleCountFlags samples = SampleCountFlags.Count1Bit)
    {
        var info = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type2D, Format = format, Extent = new(width, height, 1), MipLevels = levels, ArrayLayers = layers,
            Samples = samples, Tiling = ImageTiling.Optimal, Usage = use, InitialLayout = ImageLayout.Undefined,
        };
        Check(Vk.CreateImage(Device, &info, null, out var image));
        Vk.GetImageMemoryRequirements(Device, image, out var r);
        Check(Vk.BindImageMemory(Device, image, Allocate(r, MemoryPropertyFlags.DeviceLocalBit, false, Drawn), 0));
        var aspect = format == Format.D32Sfloat ? ImageAspectFlags.DepthBit : ImageAspectFlags.ColorBit;
        ImageView Look(uint first, uint count, uint layer = 0, uint deep = 1)
        {
            var v = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = image, ViewType = layers > 1 ? ImageViewType.Type2DArray : ImageViewType.Type2D, Format = format, SubresourceRange = new(aspect, first, count, layer, deep) };
            Check(Vk.CreateImageView(Device, &v, null, out var view));
            return view;
        }
        Once(c => Ready(c, image, aspect));
        // of a picture with layers, Levels holds a view of each layer
        return new(image, Look(0, levels, 0, layers), layers > 1 ? Enumerable.Range(0, (int)layers).Select(l => Look(0, 1, (uint)l)).ToArray() : Enumerable.Range(0, (int)levels).Select(l => Look((uint)l, 1)).ToArray(), width, height);
    }

    // where the blocks start: our own small head, or a DDS file with BC7 inside
    static (int start, uint width, uint height, uint levels) Packed(byte[] d, string file)
    {
        uint U(int at) => BitConverter.ToUInt32(d, at);
        if (U(0) is 0x20374342 or 0x20354342) return (16, U(4), U(8), U(12));
        if (U(0) == 0x20534444 && U(84) == 0x30315844 && U(128) is (98 or 99)) return (148, U(16), U(12), Math.Max(U(28), 1));
        throw new InvalidDataException("Not a packed map: " + file);
    }

    /// <summary>A picture with depth, for the air.</summary>
    public (Image image, ImageView view) Cloud(uint width, uint height, uint depth, Format format)
    {
        var info = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type3D, Format = format, Extent = new(width, height, depth), MipLevels = 1, ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit, Tiling = ImageTiling.Optimal, Usage = ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, InitialLayout = ImageLayout.Undefined,
        };
        Check(Vk.CreateImage(Device, &info, null, out var image));
        Vk.GetImageMemoryRequirements(Device, image, out var r);
        Check(Vk.BindImageMemory(Device, image, Allocate(r, MemoryPropertyFlags.DeviceLocalBit, false, Drawn), 0));
        var v = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = image, ViewType = ImageViewType.Type3D, Format = format, SubresourceRange = new(ImageAspectFlags.ColorBit, 0, 1, 0, 1) };
        Check(Vk.CreateImageView(Device, &v, null, out var view));
        Once(c => Ready(c, image, ImageAspectFlags.ColorBit));
        return (image, view);
    }

    /// <summary>A map packed by tools/bake_maps.py a baked picture's pack or a ready DDS: blocks with every level ready. Several share one upload buffer.</summary>
    public Picture[] Load(IReadOnlyList<(string file, bool colour)> maps)
    {
        var made = new Picture[maps.Count];
        const ulong Room1 = 96 << 20;
        var from = Room(Room1, true);
        for (int i = 0; i < maps.Count;)
        {
            // as many as fit, read side by side
            var batch = new List<(int map, ulong at, byte[] data)>();
            var files = Enumerable.Range(i, Math.Min(8, maps.Count - i)).AsParallel().AsOrdered().Select(k => Blocks(maps[k].file)).ToArray();
            ulong used = 0;
            foreach (byte[] data in files)
            {
                if ((ulong)data.Length > Room1) throw new InvalidDataException("Map too large: " + maps[i].file);
                if (used + (ulong)data.Length > Room1) break;
                batch.Add((i++, used, data));
                int start = Packed(data, maps[i - 1].file).start;
                Marshal.Copy(data, start, from.Mapped + (nint)used, data.Length - start);
                used += (ulong)data.Length + 15 & ~15ul;
            }
            foreach (var (map, _, data) in batch)
            {
                var (_, w, h, levels) = Packed(data, maps[map].file);
                made[map] = Canvas(w, h, BitConverter.ToUInt32(data, 0) == 0x20354342 ? Format.BC5UnormBlock : maps[map].colour ? Format.BC7SrgbBlock : Format.BC7UnormBlock, ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, levels);
            }
            Once(c =>
            {
                foreach (var (map, at, _) in batch)
                {
                    var p = made[map];
                    ulong offset = at;
                    for (uint l = 0; l < p.Levels.Length; l++)
                    {
                        uint w = Math.Max(p.Width >> (int)l, 1), h = Math.Max(p.Height >> (int)l, 1);
                        var copy = new BufferImageCopy { BufferOffset = offset, ImageSubresource = new(ImageAspectFlags.ColorBit, l, 0, 1), ImageExtent = new(w, h, 1) };
                        Vk.CmdCopyBufferToImage(c, from.Buffer, p.Image, ImageLayout.General, 1, &copy);
                        offset += (ulong)((w + 3) / 4) * ((h + 3) / 4) * 16;
                    }
                }
            });
        }
        Free(from);
        return made;
    }

    /// <summary>A picture with a third side, such as the light in a building's air.</summary>
    /// <param name="texels">None: filled later by the copy queue (<see cref="Sending"/>).</param>
    public Picture Solid(ReadOnlySpan<byte> texels, uint width, uint height, uint depth, Format format)
    {
        var both = stackalloc uint[] { Family, CopyFamily };
        var info = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type3D, Format = format, Extent = new(width, height, depth), MipLevels = 1, ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit, Tiling = ImageTiling.Optimal, Usage = ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, InitialLayout = ImageLayout.Undefined,
        };
        if (texels.Length == 0 && Family != CopyFamily) { info.SharingMode = SharingMode.Concurrent; info.QueueFamilyIndexCount = 2; info.PQueueFamilyIndices = both; }
        Check(Vk.CreateImage(Device, &info, null, out var image));
        Vk.GetImageMemoryRequirements(Device, image, out var r);
        Check(Vk.BindImageMemory(Device, image, Allocate(r, MemoryPropertyFlags.DeviceLocalBit, false, Made), 0));
        var look = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = image, ViewType = ImageViewType.Type3D, Format = format, SubresourceRange = new(ImageAspectFlags.ColorBit, 0, 1, 0, 1) };
        Check(Vk.CreateImageView(Device, &look, null, out var view));
        if (texels.Length == 0) { Once(c => Ready(c, image, ImageAspectFlags.ColorBit)); return new(image, view, [view], width, height); }
        var from = Room((ulong)texels.Length, true);
        texels.CopyTo(new((void*)from.Mapped, texels.Length));
        Once(c =>
        {
            Ready(c, image, ImageAspectFlags.ColorBit);
            var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(width, height, depth) };
            Vk.CmdCopyBufferToImage(c, from.Buffer, image, ImageLayout.General, 1, &copy);
        });
        Free(from);
        return new(image, view, [view], width, height);
    }

    /// <summary>A .bc7 file as it is, or a baked picture's pack laid out the same way: a mark, width, height, levels, then every level.</summary>
    static byte[] Blocks(string file)
    {
        if (!file.EndsWith(".pack")) return File.ReadAllBytes(file);
        using var pack = Pack.Open(file, out string? why) ?? throw new InvalidDataException($"{file}: {why}");
        var note = pack.Note<PictureNote>();
        string[] sections = [.. Enumerable.Range(0, note.TailFrom).Select(l => $"m{l}"), "tail"];
        var data = new byte[16 + sections.Sum(s => pack.Sections[s].Length)];
        BitConverter.TryWriteBytes(data, note.Format == "bc5" ? 0x20354342u : 0x20374342u);
        BitConverter.TryWriteBytes(data.AsSpan(4), note.Width); BitConverter.TryWriteBytes(data.AsSpan(8), note.Height); BitConverter.TryWriteBytes(data.AsSpan(12), note.Levels);
        int at = 16;
        foreach (string s in sections) { pack.Read(s, data.AsSpan(at)); at += pack.Sections[s].Length; }
        return data;
    }

    /// <summary>One plain grey picture, such as the letters.</summary>
    public Picture Grey(byte[] pixels, uint width, uint height)
    {
        var to = Canvas(width, height, Format.R8Unorm, ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit);
        var from = Room((ulong)pixels.Length, true);
        Marshal.Copy(pixels, 0, from.Mapped, pixels.Length);
        Once(c => { var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(width, height, 1) }; Vk.CmdCopyBufferToImage(c, from.Buffer, to.Image, ImageLayout.General, 1, &copy); });
        Free(from);
        return to;
    }

    /// <summary>Shaders compiled again while running, by name.</summary>
    public readonly Dictionary<string, byte[]> Fresh = [];

    public ShaderModule Shader(string name)
    {
        byte[] code = Fresh.TryGetValue(name, out var fresh) ? fresh : File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "shaders", name + ".spv"));
        fixed (byte* p = code)
        {
            var info = new ShaderModuleCreateInfo { SType = StructureType.ShaderModuleCreateInfo, CodeSize = (nuint)code.Length, PCode = (uint*)p };
            Check(Vk.CreateShaderModule(Device, &info, null, out var m));
            return m;
        }
    }

    /// <summary>What still works beside the frames stops here, before the card goes.</summary>
    public event Action? Closing;

    public void Dispose()
    {
        // threads that still load would write into memory that is going; the process ends right after, and the driver takes the rest back
        Closing?.Invoke();
        Vk.DeviceWaitIdle(Device);
        Nvidia.Close();
    }
}
