using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Rider.Body.Eyes;

/// <summary>The computer's own camera, through SDL, which the game's window uses already. It shows up in Windows' list of programs that use the camera, and Windows can forbid it.</summary>
public sealed unsafe class SdlCamera : ICamera
{
    SDL_Camera* camera; readonly double opened; double lastPicture; int state;
    /// <summary>Somebody still has to say that the camera may be used.</summary>
    public bool Waits => camera != null && state == 0;
    string Taken => $"{Name} gives no picture. If a stream or a call has it: in OBS, press Start Virtual Camera and I'll use that. If not, is its cover open?";
    public string Name { get; private set; } = "";
    public string? Trouble { get; private set; }
    public double Now => SDL_GetTicksNS() * 1e-9;

    /// <summary>Names of all cameras. Looking at the list turns none of them on.</summary>
    public static string[] List() { if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_CAMERA)) return []; using var ids = SDL_GetCameras(); var all = new List<string>(); if (ids != null) for (var i = 0; i < ids.Count; i++) all.Add(SDL_GetCameraName(ids[i]) ?? "Camera"); SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_CAMERA); return [.. all]; }

    /// <param name="wanted">A name from <see cref="List"/>, or empty for the first.</param>
    public SdlCamera(string wanted = "")
    {
        opened = lastPicture = Now;
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_CAMERA)) { Trouble = "This computer gives no access to cameras."; return; }
        using var ids = SDL_GetCameras();
        if (ids == null || ids.Count == 0) { Trouble = "No camera found. Plug one in, or open the laptop's camera cover."; return; }
        var pick = ids[0]; for (var i = 0; i < ids.Count; i++) if (wanted != "" && SDL_GetCameraName(ids[i]) == wanted) pick = ids[i];
        Name = SDL_GetCameraName(pick) ?? "Camera";
        var want = Best(pick); camera = SDL_OpenCamera(pick, &want);
        if (camera == null) Trouble = Taken;
    }

    /// <summary>The smallest picture that is large enough, at thirty a second or more: the nets look at 256 rows, and small pictures come over the cable faster.</summary>
    static SDL_CameraSpec Best(SDL_CameraID id)
    {
        SDL_CameraSpec best = new() { format = SDL_PixelFormat.SDL_PIXELFORMAT_NV12, width = 640, height = 480, framerate_numerator = 30, framerate_denominator = 1 }; var top = float.MinValue;
        int n; var all = SDL_GetCameraSupportedFormats(id, &n); if (all == null) return best;
        for (var i = 0; i < n; i++)
        {
            var s = all[i]; if (s == null || s->framerate_denominator == 0) continue;
            var fps = s->framerate_numerator / (float)s->framerate_denominator;
            var v = -MathF.Abs(MathF.Log2(s->height / 480f)) * 2 - (s->height < 360 ? 10 : 0) - (fps < 29 ? 6 : fps > 31 ? .3f : 0) - (s->format == SDL_PixelFormat.SDL_PIXELFORMAT_MJPG ? .5f : 0);
            if (v > top) (top, best) = (v, *s);
        }
        SDL_free(all); return best;
    }

    public bool Read(Picture into)
    {
        if (camera == null) return false;
        if (state <= 0)
        {
            state = (int)SDL_GetCameraPermissionState(camera);
            if (state < 0) Trouble = "Windows doesn't let the game use the camera. Open Settings, Privacy and security, Camera, and allow desktop apps.";
            else if (state == 0 && Now - opened > 4) Trouble = "Waiting for the camera to be allowed.";
            if (state <= 0) return false; Trouble = null; lastPicture = Now;
        }
        ulong stamp; SDL_Surface* got = null;
        // only the newest one matters: older ones that have piled up are given back unread
        while (true) { ulong t; var next = SDL_AcquireCameraFrame(camera, &t); if (next == null) break; if (got != null) SDL_ReleaseCameraFrame(camera, got); got = next; stamp = t; into.Time = stamp * 1e-9; }
        if (got == null) { if (Now - lastPicture > 3) Trouble = Taken; return false; }
        into.Size(got->w, got->h); bool ok;
        fixed (byte* to = into.Rgb) ok = SDL_ConvertPixels(got->w, got->h, got->format, got->pixels, got->pitch, SDL_PixelFormat.SDL_PIXELFORMAT_RGB24, (nint)to, got->w * 3);
        SDL_ReleaseCameraFrame(camera, got);
        if (into.Time <= 0) into.Time = Now;
        if (ok) { lastPicture = Now; Trouble = null; } else Trouble = $"{Name} sends pictures that can't be read.";
        return ok;
    }

    public void Dispose() { if (camera != null) { SDL_CloseCamera(camera); camera = null; } SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_CAMERA); }
}
