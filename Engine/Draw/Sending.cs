using System.Runtime.InteropServices;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// Copies to the card beside the frame, on its copy queue where it has one. One thread writes (<see cref="Send"/>, <see cref="Submit"/>); every load gets
/// a number, and the frame asks whether it <see cref="Arrived"/> before it uses what was in it.
/// </summary>
sealed unsafe class Sending
{
    /// <summary>What one copy carries at most, and how many are on their way at once.</summary>
    const ulong Load = 4 << 20;
    const int Under = 4;

    readonly Gpu _g;
    readonly Vk _vk;
    readonly Memory _staging;
    readonly Silk.NET.Vulkan.Semaphore _clock;
    readonly CommandBuffer[] _commands = new CommandBuffer[Under];
    readonly ulong[] _sent = new ulong[Under];
    ulong _filled, _waited;
    int _half;
    bool _open;

    /// <summary>The number of the last load that is on its way.</summary>
    public ulong Time { get; private set; }

    public Sending(Gpu gpu)
    {
        (_g, _vk) = (gpu, gpu.Vk);
        _staging = gpu.Room(Load * Under, true);
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var make = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        Gpu.Check(_vk.CreateSemaphore(gpu.Device, &make, null, out _clock));
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = gpu.CopyFamily, Flags = CommandPoolCreateFlags.ResetCommandBufferBit };
        Gpu.Check(_vk.CreateCommandPool(gpu.Device, &pool, null, out var from));
        fixed (CommandBuffer* c = _commands)
        {
            var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = from, Level = CommandBufferLevel.Primary, CommandBufferCount = Under };
            Gpu.Check(_vk.AllocateCommandBuffers(gpu.Device, &info, c));
        }
    }

    public void Send<T>(Memory to, ulong first, ReadOnlySpan<T> what) where T : unmanaged
    {
        var data = MemoryMarshal.AsBytes(what);
        ulong at = first * (ulong)sizeof(T);
        while (data.Length > 0)
        {
            if (_filled == Load) Submit();
            if (!_open) Begin();
            int n = (int)Math.Min((ulong)data.Length, Load - _filled);
            ulong from = (ulong)_half * Load + _filled;
            data[..n].CopyTo(new Span<byte>((byte*)_staging.Mapped + from, n));
            var copy = new BufferCopy(from, at, (ulong)n);
            _vk.CmdCopyBuffer(_commands[_half], _staging.Buffer, to.Buffer, 1, &copy);
            _filled = Math.Min(_filled + (ulong)n + 15 & ~15ul, Load);
            data = data[n..]; at += (ulong)n;
        }
    }

    void Begin()
    {
        if (_sent[_half] is var time and > 0)
        {
            var clock = _clock;
            var wait = new SemaphoreWaitInfo { SType = StructureType.SemaphoreWaitInfo, SemaphoreCount = 1, PSemaphores = &clock, PValues = &time };
            // a card that is busy with something else may take its time; only one that never comes back is a fault
            var r = Result.Timeout;
            for (int tries = 0; r == Result.Timeout && tries < 12; tries++) r = _vk.WaitSemaphores(_g.Device, &wait, 10_000_000_000);
            Gpu.Check(r);
        }
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        Gpu.Check(_vk.BeginCommandBuffer(_commands[_half], &begin));
        (_open, _filled) = (true, 0);
    }

    /// <summary>Sends off what is written. What was in it is there once <see cref="Time"/> has arrived.</summary>
    public void Submit()
    {
        if (!_open) return;
        var c = _commands[_half]; var clock = _clock; ulong time = Time + 1;
        Gpu.Check(_vk.EndCommandBuffer(c));
        var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, SignalSemaphoreValueCount = 1, PSignalSemaphoreValues = &time };
        var s = new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, CommandBufferCount = 1, PCommandBuffers = &c, SignalSemaphoreCount = 1, PSignalSemaphores = &clock };
        _g.SubmitCopy(s);
        (_sent[_half], Time) = (time, time);
        _half = (_half + 1) % Under;
        (_open, _filled) = (false, 0);
    }

    // ---- the frame's side

    /// <summary>The number of the last load that is wholly on the card.</summary>
    public ulong Arrived { get { ulong there; Gpu.Check(_vk.GetSemaphoreCounterValue(_g.Device, _clock, &there)); return there; } }

    /// <summary>Makes what has arrived visible to the frames that are drawn from now on. It has been signalled already, so nothing waits.</summary>
    public void Use(ulong time)
    {
        if (time <= _waited) return;
        _waited = time;
        var clock = _clock; var stage = PipelineStageFlags.AllCommandsBit;
        var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, WaitSemaphoreValueCount = 1, PWaitSemaphoreValues = &time };
        var wait = new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, WaitSemaphoreCount = 1, PWaitSemaphores = &clock, PWaitDstStageMask = &stage };
        _g.Submit(wait, default);
    }
}
