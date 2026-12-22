using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Interface;
using Silk.NET.Vulkan;

namespace Rider.Game.Old;

/// <summary>
/// Brings a <see cref="Canvas"/> onto the picture with hard pixels: each becomes a square of whole pixels on the way to the card, and the whole lies in the
/// stage as one of its pictures, so other screens can lie over and under it. Only rows that changed are sent. Nothing waits for the card.
/// </summary>
sealed unsafe class Glass
{
    readonly Gpu _gpu; readonly Canvas _canvas; readonly Flats _flats; readonly int _page, _times; readonly Memory[] _rooms; readonly uint[] _there, _row; int _n; bool _fresh = true;
    readonly Screen _on;

    public Glass(Gpu gpu, Stage stage, Flats flats, Canvas canvas, int order, int inFlight)
    {
        (_gpu, _canvas, _flats) = (gpu, canvas, flats); _times = Math.Max(1, (int)MathF.Ceiling(Renderer.Height / (float)canvas.H - 0.01f));
        int w = canvas.W * _times, h = canvas.H * _times; var picture = stage.Pictures.Make("canvas", w, h, new byte[w * h * 4]); _page = picture.Page; (_there, _row) = (new uint[canvas.Pixels.Length], new uint[w]);
        _rooms = [.. Enumerable.Range(0, inFlight + 2).Select(_ => gpu.Room((ulong)(w * h * 4), true))];
        _on = stage.Screen(order, "Rider"); _on.Add(new Element("glass") { Image = picture });
        flats.Under += Send;
    }
    /// <summary>The canvas holds something new.</summary>
    public void Changed() => _fresh = true;

    void Send(CommandBuffer c, Sapien.Engine.Picture onto)
    {
        if (!_fresh || !_on.Shown) return;
        var page = _flats.Page(_page); _fresh = false; int w = _canvas.W, wide = w * _times; var room = _rooms[_n++ % _rooms.Length]; var to = new Span<uint>((void*)room.Mapped, wide * _canvas.H * _times); List<BufferImageCopy> parts = [];
        for (int y = 0; y < _canvas.H; y++)
        {
            var line = _canvas.Pixels.AsSpan(y * w, w); var was = _there.AsSpan(y * w, w); if (line.SequenceEqual(was)) continue; line.CopyTo(was);
            for (int x = 0, k = 0; x < w; x++) { uint p = line[x]; for (int i = 0; i < _times; i++) _row[k++] = p; }
            for (int i = 0; i < _times; i++) _row.CopyTo(to[((y * _times + i) * wide)..]);
            // rows that follow each other go together
            if (parts.Count > 0 && parts[^1].ImageOffset.Y + (int)parts[^1].ImageExtent.Height == y * _times) { var last = parts[^1]; last.ImageExtent.Height += (uint)_times; parts[^1] = last; }
            else parts.Add(new() { BufferOffset = (ulong)(y * _times * wide * 4), ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageOffset = new(0, y * _times, 0), ImageExtent = new((uint)wide, (uint)_times, 1) });
        }
        if (parts.Count == 0) return;
        _gpu.Wait(c); fixed (BufferImageCopy* all = CollectionsMarshal.AsSpan(parts)) _gpu.Vk.CmdCopyBufferToImage(c, room.Buffer, page.Image, ImageLayout.General, (uint)parts.Count, all); _gpu.Wait(c);
    }
}
