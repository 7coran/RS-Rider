using System.Security.Cryptography;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// What the driver made of our shaders, kept in a file, so that the next start doesn't wait for it again. Every pipeline is made with <see cref="Cache"/>, from any thread.
/// The file is only used if it is whole: a driver may crash on a damaged one. One for each card and driver.
/// </summary>
sealed unsafe class Programs
{
    /// <summary>For tests (-new-programs): as on the first start, and nothing is written.</summary>
    public static bool Anew = Environment.GetCommandLineArgs().Contains("-new-programs");
    const uint Mark = 0x31504153;       // "SAP1"
    const int Head = 4 + 32, Most = 64 << 20;
    readonly Gpu _g;
    readonly string _file;
    readonly nuint _had;
    public readonly PipelineCache Cache;

    public Programs(Gpu gpu)
    {
        _g = gpu;
        PhysicalDeviceProperties p;
        gpu.Vk.GetPhysicalDeviceProperties(gpu.Card, &p);
        string name = $"{p.VendorID:x}-{p.DeviceID:x}-{p.DriverVersion:x}-{Convert.ToHexStringLower(new ReadOnlySpan<byte>(p.PipelineCacheUuid, 16))}";
        _file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RS Rider", "programs", name + ".bin");
        byte[] kept = Read();
        _had = (nuint)kept.Length;
        fixed (byte* data = kept)
        {
            var info = new PipelineCacheCreateInfo { SType = StructureType.PipelineCacheCreateInfo, InitialDataSize = _had, PInitialData = data };
            if (gpu.Vk.CreatePipelineCache(gpu.Device, &info, null, out Cache) == Result.Success) return;
            info = new() { SType = StructureType.PipelineCacheCreateInfo };
            Gpu.Check(gpu.Vk.CreatePipelineCache(gpu.Device, &info, null, out Cache));
        }
    }

    byte[] Read()
    {
        if (Anew) return [];
        try
        {
            if (!File.Exists(_file) || new FileInfo(_file).Length is < Head or > Most) return [];
            byte[] all = File.ReadAllBytes(_file);
            return BitConverter.ToUInt32(all) == Mark && SHA256.HashData(all.AsSpan(Head)).AsSpan().SequenceEqual(all.AsSpan(4, 32)) ? all[Head..] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Writes the file if something was added, on another thread. Call it when loading is done.</summary>
    public Task Keep() => Anew ? Task.CompletedTask : Task.Run(() =>
    {
        try
        {
            nuint n = 0;
            if (_g.Vk.GetPipelineCacheData(_g.Device, Cache, &n, null) != Result.Success || n == _had || n == 0 || n > Most - Head) return;
            byte[] all = new byte[Head + (int)n];
            fixed (byte* to = &all[Head]) if (_g.Vk.GetPipelineCacheData(_g.Device, Cache, &n, to) != Result.Success) return;
            all = all[..(Head + (int)n)];
            BitConverter.TryWriteBytes(all, Mark);
            SHA256.HashData(all.AsSpan(Head), all.AsSpan(4));
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string half = $"{_file}.{Environment.ProcessId}";
            File.WriteAllBytes(half, all);
            File.Move(half, _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Core.Log.Warn("What the driver made of the shaders was not kept: " + e.Message); }
    });
}
