using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;

namespace Rider.Body.Eyes;

/// <summary>
/// The picture OBS gives out as its virtual camera, for whoever streams with the same webcam. Windows' list of cameras doesn't have it, since it is one of the old kind (DirectShow),
/// so it is read where OBS leaves it for its own filter: three pictures in turn in shared memory (OBS's shared-memory-queue.c, NV12).
/// OBS can't start its virtual camera again while anybody still holds that memory, so it is let go the moment OBS stops.
/// </summary>
public sealed unsafe class ObsCamera : ICamera
{
    const int Starting = 1, Ready = 2, Head = 32;
    readonly Func<MemoryMappedFile?> open; readonly Func<double> clock; MemoryMappedFile? file; MemoryMappedViewAccessor? view; byte* at; long size; uint last; double fresh, asked = double.MinValue;
    public string Name => "OBS";
    public string? Trouble { get; private set; }
    public double Now => clock();

    public ObsCamera() : this(OperatingSystem.IsWindows() ? Windows : static () => null, static () => SDL.SDL3.SDL_GetTicksNS() * 1e-9) { }
    /// <param name="open">Where the memory comes from: null while OBS doesn't give a picture out.</param>
    public ObsCamera(Func<MemoryMappedFile?> open, Func<double> clock) => (this.open, this.clock) = (open, clock);

    [SupportedOSPlatform("windows")]
    static MemoryMappedFile? Windows() { try { return MemoryMappedFile.OpenExisting("OBSVirtualCamVideo", MemoryMappedFileRights.Read); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }

    uint Field(int n) => Volatile.Read(ref ((uint*)at)[n]);

    bool Reach()
    {
        if (at != null) return true; if (Now - asked < .5) return false; asked = Now;
        if ((file = open()) == null) { Trouble = "OBS gives no picture. In OBS, press Start Virtual Camera."; return false; }
        view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read); size = view.Capacity; view.SafeMemoryMappedViewHandle.AcquirePointer(ref at); last = 0; fresh = Now; return true;
    }

    public bool Read(Picture into)
    {
        if (!Reach()) return false;
        // the head: write_idx, read_idx, state, offsets[3], type, cx, cy
        uint state = Field(2), turn = Field(1); int w = (int)Field(7), h = (int)Field(8);
        if (state is not (Starting or Ready)) { Close(); return false; }
        if (state == Starting || turn == last) { if (Now - fresh > 2) { Close(); Trouble = "OBS sends no picture. In OBS, stop the virtual camera and start it again."; } return false; }
        long from = Field(3 + (int)(turn % 3)) + (long)Head;
        if (w is < 16 or > 8192 || h is < 16 or > 8192 || from + (long)w * h * 3 / 2 > size) { Close(); Trouble = "OBS sends pictures that can't be read."; return false; }
        Convert(at + from, w, h, into); if (Field(1) - turn >= 2) return false; // OBS came round and wrote over it meanwhile
        last = turn; into.Time = fresh = Now; Trouble = null; return true;
    }

    /// <summary>To red, green, blue, at half or a third of the size when that still leaves enough: the nets look at 256 rows.</summary>
    static void Convert(byte* light, int w, int h, Picture into)
    {
        int step = Math.Max(1, h / 480), wide = w / step, high = h / step; var colour = light + (long)w * h; into.Size(wide, high);
        fixed (byte* to = into.Rgb)
            for (var y = 0; y < high; y++)
            {
                byte* row = light + (long)y * step * w, tint = colour + (long)(y * step / 2) * w, o = to + (long)y * wide * 3;
                for (var x = 0; x < wide; x++, o += 3)
                {
                    int sx = x * step, c = 298 * (row[sx] - 16) + 128, u = tint[sx & ~1] - 128, v = tint[sx | 1] - 128;
                    o[0] = (byte)Math.Clamp((c + 459 * v) >> 8, 0, 255); o[1] = (byte)Math.Clamp((c - 55 * u - 136 * v) >> 8, 0, 255); o[2] = (byte)Math.Clamp((c + 541 * u) >> 8, 0, 255);
                }
            }
    }

    void Close() { if (at != null) { view!.SafeMemoryMappedViewHandle.ReleasePointer(); at = null; } view?.Dispose(); file?.Dispose(); (view, file) = (null, null); Trouble = "OBS stopped its virtual camera."; }
    public void Dispose() => Close();
}
