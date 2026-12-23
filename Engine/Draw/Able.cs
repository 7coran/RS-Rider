using Silk.NET.Core.Native;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>This computer can't draw the game, said in words for whoever sits in front of it.</summary>
public sealed class CardUnfit(string why) : Exception(why);

/// <summary>What is said about the cards, in the log and to whoever has the wrong one.</summary>
sealed unsafe partial class Gpu
{
    /// <summary>For trials (-lacks NAME): the cards count as without this feature.</summary>
    public static string? Without;

    /// <summary>One line a card, for the log: what it is, how much memory, and what it lacks.</summary>
    string About(PhysicalDevice d)
    {
        Vk.GetPhysicalDeviceProperties(d, out var p); Vk.GetPhysicalDeviceMemoryProperties(d, out var m); ulong most = 0; for (int i = 0; i < m.MemoryHeapCount; i++) if (m.MemoryHeaps[i].Flags.HasFlag(MemoryHeapFlags.DeviceLocalBit)) most = Math.Max(most, m.MemoryHeaps[i].Size);
        var lacks = Lacks(Vk, d); return $"{SilkMarshal.PtrToString((nint)p.DeviceName)} ({p.DeviceType}, {most >> 20} MB, Vulkan {p.ApiVersion >> 22 & 127}.{p.ApiVersion >> 12 & 1023}.{p.ApiVersion & 4095}, driver {p.DriverVersion:x}){(lacks.Length > 0 ? ", lacks " + string.Join(", ", lacks) : "")}";
    }

    const string Newest = "Install the newest driver from NVIDIA, AMD or Intel, restart the computer and try again.";
    internal static CardUnfit NoVulkan(string why) => new($"This computer can't start Vulkan, which the game draws with. The graphics driver is probably missing or old.\n\n{Newest}\n\n({why})");
}
