using Sapien.Engine;
using Silk.NET.Vulkan;

namespace Rider.Game;

/// <summary>
/// The finished picture as it is before the interface is laid over it. It is copied on the card along with the frame it belongs to, read some frames later, when that one is long done, and all of it by
/// another thread: the ride waits for nothing. Everything of the interface, the picture of the jogging camera too, is painted afterwards and never comes into it.
/// </summary>
sealed unsafe class Snap
{
    readonly Gpu _gpu; readonly Memory _room; readonly byte[] _pixels; Action<byte[], int, int>? _for; int _since; volatile bool _reads;
    /// <summary>Its memory is taken here, while loading.</summary>
    public Snap(Gpu gpu, Flats interface_) { _gpu = gpu; _room = gpu.Room(Renderer.Width * Renderer.Height * 4, true); _pixels = new byte[Renderer.Width * Renderer.Height * 4]; interface_.Under += Copy; }
    public bool Busy => _for != null || _reads;
    /// <summary>Asks for the next picture; <paramref name="then"/> gets its pixels on another thread, and they are its own only until it comes back. False while the last one is still on its way.</summary>
    public bool Take(Action<byte[], int, int> then) { if (Busy) return false; (_since, _for) = (0, then); return true; }
    void Copy(CommandBuffer c, Picture onto)
    {
        if (_for is not { } then) return;
        if (_since++ == 0)
        {
            var part = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(Renderer.Width, Renderer.Height, 1) };
            _gpu.Wait(c); _gpu.Vk.CmdCopyImageToBuffer(c, onto.Image, ImageLayout.General, _room.Buffer, 1, &part); _gpu.Wait(c); return;
        }
        // a frame is known to be done when the one after the next begins
        if (_since < 4) return; (_reads, _for) = (true, null);
        Task.Run(() => { try { new Span<byte>((void*)_room.Mapped, _pixels.Length).CopyTo(_pixels); then(_pixels, (int)Renderer.Width, (int)Renderer.Height); } catch (Exception e) { Sapien.Core.Log.Warn("A photo came to nothing: " + e.Message); } finally { _reads = false; } });
    }
}
