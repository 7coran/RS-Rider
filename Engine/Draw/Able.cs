using Silk.NET.Core;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>This computer can't draw the game, said in words for whoever sits in front of it.</summary>
public sealed class CardUnfit(string why) : Exception(why);

/// <summary>What a card must be able to do, in one place: asked of each before one is picked, and then switched on.</summary>
sealed unsafe partial class Gpu
{
    static (PhysicalDeviceFeatures, PhysicalDeviceVulkan11Features, PhysicalDeviceVulkan12Features, PhysicalDeviceVulkan13Features) Wanted() =>
    (
        // gl_PrimitiveID in a pixel shader counts as a geometry shader feature
        new() { SamplerAnisotropy = true, TextureCompressionBC = true, DepthClamp = true, GeometryShader = true, DrawIndirectFirstInstance = true, MultiDrawIndirect = true, VertexPipelineStoresAndAtomics = true, MultiViewport = true, ShaderStorageImageWriteWithoutFormat = true, ShaderStorageImageReadWithoutFormat = true, ShaderStorageImageExtendedFormats = true, ShaderInt64 = true },
        new() { SType = StructureType.PhysicalDeviceVulkan11Features },
        new()
        {
            SType = StructureType.PhysicalDeviceVulkan12Features, BufferDeviceAddress = true, ScalarBlockLayout = true, ShaderInt8 = true, StorageBuffer8BitAccess = true,
            DescriptorIndexing = true, TimelineSemaphore = true, ShaderSampledImageArrayNonUniformIndexing = true, DescriptorBindingPartiallyBound = true, DescriptorBindingUpdateUnusedWhilePending = true, RuntimeDescriptorArray = true, HostQueryReset = true, ShaderOutputViewportIndex = true,
        },
        new() { SType = StructureType.PhysicalDeviceVulkan13Features, DynamicRendering = true, Synchronization2 = true, Maintenance4 = true }
    );

    /// <summary>For trials (-lacks NAME): the cards count as without this feature.</summary>
    public static string? Without;

    /// <summary>The names of what this card or its driver can't do and the game needs.</summary>
    string[] Lacks(PhysicalDevice d)
    {
        Vk.GetPhysicalDeviceProperties(d, out var p);
        if (p.ApiVersion < (uint)Vk.Version13) return [$"Vulkan 1.3 (it has {p.ApiVersion >> 22 & 127}.{p.ApiVersion >> 12 & 1023})"];
        var f13 = new PhysicalDeviceVulkan13Features { SType = StructureType.PhysicalDeviceVulkan13Features }; var f12 = new PhysicalDeviceVulkan12Features { SType = StructureType.PhysicalDeviceVulkan12Features, PNext = &f13 };
        var f11 = new PhysicalDeviceVulkan11Features { SType = StructureType.PhysicalDeviceVulkan11Features, PNext = &f12 }; var all = new PhysicalDeviceFeatures2 { SType = StructureType.PhysicalDeviceFeatures2, PNext = &f11 };
        Vk.GetPhysicalDeviceFeatures2(d, &all); var (w10, w11, w12, w13) = Wanted();
        return [.. Missing(w10, all.Features), .. Missing(w11, f11), .. Missing(w12, f12), .. Missing(w13, f13)];

        static IEnumerable<string> Missing<T>(T want, T has) where T : unmanaged => typeof(T).GetFields().Where(f => f.FieldType == typeof(Bool32) && (Bool32)f.GetValue(want)! && (!(Bool32)f.GetValue(has)! || f.Name == Without)).Select(f => f.Name);
    }

    /// <summary>One line a card, for the log: what it is, how much memory, and what it lacks.</summary>
    string About(PhysicalDevice d)
    {
        Vk.GetPhysicalDeviceProperties(d, out var p); Vk.GetPhysicalDeviceMemoryProperties(d, out var m); ulong most = 0; for (int i = 0; i < m.MemoryHeapCount; i++) if (m.MemoryHeaps[i].Flags.HasFlag(MemoryHeapFlags.DeviceLocalBit)) most = Math.Max(most, m.MemoryHeaps[i].Size);
        var lacks = Lacks(d); return $"{SilkMarshal.PtrToString((nint)p.DeviceName)} ({p.DeviceType}, {most >> 20} MB, Vulkan {p.ApiVersion >> 22 & 127}.{p.ApiVersion >> 12 & 1023}.{p.ApiVersion & 4095}, driver {p.DriverVersion:x}){(lacks.Length > 0 ? ", lacks " + string.Join(", ", lacks) : "")}";
    }

    const string Newest = "Install the newest driver from NVIDIA, AMD or Intel, restart the computer and try again.";
    static CardUnfit NoVulkan(string why) => new($"This computer can't start Vulkan, which the game draws with. The graphics driver is probably missing or old.\n\n{Newest}\n\n({why})");
}
