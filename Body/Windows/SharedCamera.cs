using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.Graphics.Imaging;
using global::Windows.Media.Capture;
using global::Windows.Media.Capture.Frames;
using Rider.Body.Eyes;

namespace Rider.Body.Windows;

/// <summary>
/// A camera that a call or a browser uses already, looked along at: Windows hands every program that asks for "shared, read only" the pictures the leading one ordered.
/// Programs that take the camera the old way, as OBS does, can't be joined like this unless the player lets Windows share the camera; for them there is <see cref="ObsCamera"/>.
/// </summary>
public sealed class SharedCamera : ICamera
{
    readonly MediaCapture capture = new(); MediaFrameReader? reader; TimeSpan last = TimeSpan.MinValue; byte[] bytes = [];
    public string Name { get; private set; } = "Camera";
    public string? Trouble { get; private set; }
    public double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public static string[] List() => [.. Task.Run(async () => await MediaFrameSourceGroup.FindAllAsync()).GetAwaiter().GetResult().Where(Films).Select(g => g.DisplayName)];
    static bool Films(MediaFrameSourceGroup g) => g.SourceInfos.Any(Colour);
    static bool Colour(MediaFrameSourceInfo i) => i.SourceKind == MediaFrameSourceKind.Color && i.MediaStreamType is MediaStreamType.VideoPreview or MediaStreamType.VideoRecord;

    /// <param name="wanted">A name, or empty for the first.</param>
    public SharedCamera(string wanted)
    {
        try { if (!Task.Run(() => Open(wanted)).Wait(6000)) Trouble = "Windows takes too long to share the camera."; }
        catch (AggregateException e) { Trouble = "Windows can't share the camera: " + e.InnerException!.Message; }
    }

    async Task Open(string wanted)
    {
        var all = (await MediaFrameSourceGroup.FindAllAsync()).Where(Films).ToArray(); var group = all.FirstOrDefault(g => g.DisplayName == wanted) ?? all.FirstOrDefault();
        if (group == null) { Trouble = "No camera found."; return; }
        Name = group.DisplayName;
        await capture.InitializeAsync(new() { SourceGroup = group, SharingMode = MediaCaptureSharingMode.SharedReadOnly, StreamingCaptureMode = StreamingCaptureMode.Video, MemoryPreference = MediaCaptureMemoryPreference.Cpu });
        var source = capture.FrameSources.Values.First(s => Colour(s.Info)); reader = await capture.CreateFrameReaderAsync(source); reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
        if (await reader.StartAsync() is var how && how != MediaFrameReaderStartStatus.Success) { reader.Dispose(); reader = null; Trouble = "Windows can't share the camera: " + how; }
    }

    public bool Read(Picture into)
    {
        if (reader == null) return false;
        using var frame = reader.TryAcquireLatestFrame(); if (frame?.SystemRelativeTime is not { } when || when == last) return false;
        using var given = frame.VideoMediaFrame?.SoftwareBitmap; if (given == null) return false; last = when;
        using var map = SoftwareBitmap.Convert(given, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore); int w = map.PixelWidth, h = map.PixelHeight; if (bytes.Length != w * h * 4) bytes = new byte[w * h * 4];
        map.CopyToBuffer(bytes.AsBuffer()); int step = Math.Max(1, h / 480), wide = w / step, high = h / step; into.Size(wide, high); var to = into.Rgb;
        for (int y = 0, o = 0; y < high; y++) for (int x = 0, i = y * step * w * 4; x < wide; x++, i += step * 4, o += 3) (to[o], to[o + 1], to[o + 2]) = (bytes[i + 2], bytes[i + 1], bytes[i]);
        into.Time = when.TotalSeconds; return true;
    }

    public void Dispose() { reader?.Dispose(); capture.Dispose(); Array.Clear(bytes); }
}

static class Program
{
    static void Main() { var all = SharedCamera.List(); Console.WriteLine(all.Length == 0 ? "No camera that Windows could share." : string.Join('\n', all)); }
}
