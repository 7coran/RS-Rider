using Sapien.Engine;
using Sapien.Interface;
using Silk.NET.Vulkan;

namespace Rider.Game.Old;

/// <summary>
/// Brings a <see cref="Canvas"/> onto the picture with hard pixels: it goes to the card as small as it is, is blown up there by a whole number, and lies in
/// the stage as one of its pictures, so other screens can lie over and under it. Nothing waits for the card.
/// </summary>
sealed unsafe class Glass
{
    readonly Gpu _gpu; readonly Canvas _canvas; readonly Flats _flats; readonly int _page; readonly uint _times; readonly Memory[] _rooms; readonly Sapien.Engine.Picture _small; int _n; bool _fresh = true;
    public readonly Screen On;

    public Glass(Gpu gpu, Stage stage, Flats flats, Canvas canvas, int order, int inFlight)
    {
        (_gpu, _canvas, _flats) = (gpu, canvas, flats); _times = Math.Max(1, (uint)MathF.Ceiling(Renderer.Height / (float)canvas.H - 0.01f));
        int w = canvas.W * (int)_times, h = canvas.H * (int)_times; var picture = stage.Pictures.Make("canvas", w, h, new byte[w * h * 4]); _page = picture.Page;
        _rooms = [.. Enumerable.Range(0, inFlight + 2).Select(_ => gpu.Room((ulong)(canvas.Pixels.Length * 4), true))];
        _small = gpu.Canvas((uint)canvas.W, (uint)canvas.H, Format.R8G8B8A8Unorm, ImageUsageFlags.TransferDstBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.SampledBit);
        On = stage.Screen(order, "Rider"); var box = new Element("glass") { Image = picture }; On.Add(box);
        flats.Under += Send;
    }
    /// <summary>The canvas holds something new.</summary>
    public void Changed() => _fresh = true;

    void Send(CommandBuffer c, Sapien.Engine.Picture onto)
    {
        if (!_fresh || !On.Shown) return;
        var page = _flats.Page(_page); _fresh = false; var vk = _gpu.Vk;
        var room = _rooms[_n++ % _rooms.Length]; _canvas.Pixels.AsSpan().CopyTo(new Span<uint>((void*)room.Mapped, _canvas.Pixels.Length));
        _gpu.Wait(c);
        var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(_small.Width, _small.Height, 1) };
        vk.CmdCopyBufferToImage(c, room.Buffer, _small.Image, ImageLayout.General, 1, &copy);
        _gpu.Wait(c);
        var blit = new ImageBlit { SrcSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1) };
        blit.SrcOffsets[1] = new((int)_small.Width, (int)_small.Height, 1); blit.DstOffsets[1] = new((int)page.Width, (int)page.Height, 1);
        vk.CmdBlitImage(c, _small.Image, ImageLayout.General, page.Image, ImageLayout.General, 1, &blit, Filter.Nearest);
        _gpu.Wait(c);
    }
}
