using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Interface;
using Silk.NET.Vulkan;

namespace Rider.Game.Old;

/// <summary>
/// Brings a <see cref="Canvas"/> onto the picture, as large as the picture itself: each of its pixels becomes a hard square, and where a square ends within a pixel
/// of the screen that one is mixed, so letters keep their shape at one and a half times too. The whole lies in the stage as one of its pictures, so other screens
/// can lie over and under it. Only rows that changed are worked out and sent. Nothing waits for the card, and the frame doesn't wait
/// for the working out: a helper does it, and the next frame sends it.
/// </summary>
sealed unsafe class Glass
{
    readonly Gpu _gpu; readonly Canvas _canvas; readonly Flats _flats; readonly int _page, _w, _h; readonly Memory[] _rooms; readonly uint[] _there; int _n; bool _whole = true; Task<(Memory Room, List<BufferImageCopy> Parts)?>? _helps;
    readonly (int From, int Share)[] _across, _down; readonly (int From, int To)[] _rows; readonly Screen _on;

    public Glass(Gpu gpu, Stage stage, Flats flats, Canvas canvas, int order, int inFlight)
    {
        (_gpu, _canvas, _flats, _w, _h) = (gpu, canvas, flats, (int)Renderer.Width, (int)Renderer.Height);
        var picture = stage.Pictures.Make($"canvas{canvas.H}", _w, _h, new byte[_w * _h * 4]); _page = picture.Page; _there = new uint[canvas.Pixels.Length];
        (_across, _down) = (Share(canvas.W, _w), Share(canvas.H, _h));
        // which rows of the screen a row of the canvas has a part in
        _rows = new (int, int)[canvas.H]; Array.Fill(_rows, (_h, 0));
        for (int y = 0; y < _h; y++) for (int k = 0; k <= (_down[y].Share > 0 ? 1 : 0); k++) { ref var r = ref _rows[_down[y].From + k]; r = (Math.Min(r.From, y), Math.Max(r.To, y + 1)); }
        _rooms = [.. Enumerable.Range(0, inFlight + 2).Select(_ => gpu.Room((ulong)(_w * _h * 4), true))];
        _on = stage.Screen(order, "Rider"); _on.Add(new Element("glass") { Image = picture });
        flats.Under += Send;
    }
    /// <summary>For each pixel of the screen the pixel of the canvas it lies in, and how much of it (of 256) already belongs to the next one.</summary>
    static (int, int)[] Share(int from, int to)
    {
        var all = new (int, int)[to]; double each = from / (double)to;
        for (int i = 0; i < to; i++)
        {
            double a = i * each, b = a + each; int first = Math.Min(from - 1, (int)(a + 1e-6)); double next = b - (first + 1);
            all[i] = (first, next > 1e-6 && first + 1 < from ? (int)(256 * next / each) : 0);
        }
        return all;
    }
    static uint Mix(uint a, uint b, uint share)
    {
        if (share == 0 || a == b) return a;
        uint left = 256 - share; return ((a & 0xFF00FF) * left + (b & 0xFF00FF) * share >> 8 & 0xFF00FF) | ((a >> 8 & 0xFF00FF) * left + (b >> 8 & 0xFF00FF) * share & 0xFF00FF00);
    }

    /// <summary>Whether this is the one that is looked at: a canvas of another size may have taken over.</summary>
    public bool Shown { set { _on.Shown = value; if (value) { _helps?.Wait(); _helps = null; Array.Fill(_there, 0xDEADBEEF); _whole = true; } } }
    /// <summary>The last picture isn't sent yet, so there is no room for another.</summary>
    public bool Busy => _helps != null;
    /// <summary>The canvas is painted. It is empty again when this comes back.</summary>
    public void Changed() { var all = _canvas.Give(); _helps = Task.Run(() => { var work = Work(all); Canvas.Back(all); return work; }); }

    void Send(CommandBuffer c, Sapien.Engine.Picture onto)
    {
        // the first picture has to be there at once
        if (!_on.Shown || _helps == null || !_whole && !_helps.IsCompleted) return;
        _whole = false; var work = _helps.GetAwaiter().GetResult(); _helps = null; Copy(c, work);
    }

    void Copy(CommandBuffer c, (Memory Room, List<BufferImageCopy> Parts)? work)
    {
        if (work is not var (room, parts)) return;
        _gpu.Wait(c); fixed (BufferImageCopy* all = CollectionsMarshal.AsSpan(parts)) _gpu.Vk.CmdCopyBufferToImage(c, room.Buffer, _flats.Page(_page).Image, ImageLayout.General, (uint)parts.Count, all); _gpu.Wait(c);
    }

    /// <summary>The changed rows in the size of the screen, in a room the card has long done with. Nothing when none changed.</summary>
    (Memory, List<BufferImageCopy>)? Work(uint[] pixels)
    {
        int w = _canvas.W, done = 0; List<BufferImageCopy> parts = []; Memory? room = null;
        for (int y = 0; y < _canvas.H; y++)
        {
            var line = pixels.AsSpan(y * w, w); var was = _there.AsSpan(y * w, w); if (line.SequenceEqual(was)) continue; line.CopyTo(was);
            room ??= _rooms[_n++ % _rooms.Length];
            for (int v = Math.Max(done, _rows[y].From); v < _rows[y].To; v++)
            {
                var (from, share) = _down[v]; var to = new Span<uint>((uint*)room.Value.Mapped + v * _w, _w); var one = pixels.AsSpan(from * w, w); var two = share > 0 ? pixels.AsSpan((from + 1) * w, w) : one;
                for (int x = 0; x < to.Length; x++)
                {
                    var (at, part) = _across[x]; uint p = share > 0 ? Mix(one[at], two[at], (uint)share) : one[at];
                    to[x] = part == 0 ? p : Mix(p, share > 0 ? Mix(one[at + 1], two[at + 1], (uint)share) : one[at + 1], (uint)part);
                }
                // rows that follow each other go together
                if (parts.Count > 0 && parts[^1].ImageOffset.Y + (int)parts[^1].ImageExtent.Height == v) { var last = parts[^1]; last.ImageExtent.Height++; parts[^1] = last; }
                else parts.Add(new() { BufferOffset = (ulong)(v * _w * 4), ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageOffset = new(0, v, 0), ImageExtent = new((uint)_w, 1, 1) });
            }
            done = Math.Max(done, _rows[y].To);
        }
        return parts.Count == 0 ? null : (room!.Value, parts);
    }
}
