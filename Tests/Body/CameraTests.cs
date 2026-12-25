using System.IO.MemoryMappedFiles;
using Rider.Body.Eyes;
using static Rider.Body.Tests.Check;

namespace Rider.Body.Tests;

/// <summary>A camera that a stream or a call has already: OBS's picture read from memory laid out as OBS does it, and the ways to a picture one after the other.</summary>
public static class CameraTests
{
    /// <summary>OBS's side of its virtual camera, as in its shared-memory-queue.c.</summary>
    sealed class Obs(int w, int h)
    {
        public readonly MemoryMappedFile File = MemoryMappedFile.CreateNew(null, Size(w, h)); uint turn;
        static int Each(int w, int h) => (w * h * 3 / 2 + 32 + 31) & ~31; static int Size(int w, int h) => 96 + Each(w, h) * 3;
        public void Start() { using var v = File.CreateViewAccessor(); for (var i = 0; i < 3; i++) v.Write(12 + i * 4, 96 + Each(w, h) * i); v.Write(28, w); v.Write(32, h); v.Write(8, 1); }
        public void Give(byte y, byte u, byte r)
        {
            using var v = File.CreateViewAccessor(); var at = 96 + Each(w, h) * (int)(++turn % 3) + 32; v.Write(0, turn); var light = new byte[w * h]; Array.Fill(light, y); v.WriteArray(at, light, 0, light.Length);
            var tint = new byte[w * h / 2]; for (var i = 0; i < tint.Length; i += 2) (tint[i], tint[i + 1]) = (u, r); v.WriteArray(at + light.Length, tint, 0, tint.Length); v.Write(4, turn); v.Write(8, 2);
        }
        public void Stop() { using var v = File.CreateViewAccessor(); v.Write(8, 3); }
    }

    public static void ThePictureOfObsIsRead()
    {
        double t = 0; Obs? obs = null; using var cam = new ObsCamera(() => obs?.File, () => t); var p = new Picture();
        That(!cam.Read(p) && cam.Trouble != null, "no OBS, no picture, and it says so"); obs = new(1920, 1080); obs.Start(); t = 1; That(!cam.Read(p), "nothing before the first picture");
        obs.Give(63, 102, 240); That(cam.Read(p) && cam.Trouble == null, "the first picture"); That(p.Wide == 960 && p.High == 540, $"half the size, {p.Wide} x {p.High}");
        That(p.Rgb[0] > 240 && p.Rgb[1] < 15 && p.Rgb[2] < 15 && p.Rgb[^3] > 240, $"red stays red: {p.Rgb[0]} {p.Rgb[1]} {p.Rgb[2]}"); That(!cam.Read(p), "the same one isn't given twice");
        for (var i = 0; i < 7; i++) { t += .033; obs.Give((byte)(20 + i * 30), 128, 128); That(cam.Read(p) && Math.Abs(p.Rgb[0] - (4 + i * 30) * 298 / 256) < 3 && p.Time == t, $"picture {i}: {p.Rgb[0]}"); }
        obs.Stop(); That(!cam.Read(p) && cam.Trouble != null, "OBS stopped"); obs = new(1280, 720); obs.Start(); obs.Give(100, 128, 128); t += 1; That(cam.Read(p) && p.Wide == 1280, "and is found again, in another size");
        t += 3; That(!cam.Read(p) && cam.Trouble != null, "an OBS that hangs is let go");
    }

    sealed class Made(string name, Func<bool> works, Func<double> clock, Action shut) : ICamera
    {
        public string Name => name; public string? Trouble => works() ? null : name + " is taken"; public double Now => clock();
        public bool Read(Picture p) { if (!works()) return false; p.Size(4, 4); p.Time = clock(); return true; }
        public void Dispose() => shut();
    }

    /// <summary>A camera with real pictures, all black, or standing still.</summary>
    sealed class Lens(string name, Func<int> what, Func<double> clock) : ICamera
    {
        readonly Random grain = new(3); public string Name => name; public string? Trouble => null; public double Now => clock();
        public bool Read(Picture p) { p.Size(320, 240); p.Time = clock(); if (what() == 0) Array.Clear(p.Rgb); else if (what() == 1) Array.Fill(p.Rgb, (byte)90); else for (var i = 0; i < p.Rgb.Length; i++) p.Rgb[i] = (byte)grain.Next(what() == 2 ? 9 : 200); return true; }
        public void Dispose() { }
    }

    public static void ABlackPictureIsNoPicture()
    {
        // what SDL gives once another program has the camera: black, thirty times a second, for ever
        double t = 0; int own = 0, obs = -1; using var cam = new AnyCamera([() => new Lens("Webcam", () => own, () => t), () => obs < 0 ? null : new Lens("OBS", () => obs, () => t)], () => t); var p = new Picture();
        int Run(double secs) { var n = 0; for (var end = t + secs; t < end; t += .033) if (cam.Read(p)) n++; return n; }
        That(Run(8) == 0 && cam.Trouble?.Contains("only black pictures") == true, "black is no picture, and it says why: " + cam.Trouble);
        obs = 3; var from = t; while (!cam.Read(p) && t < from + 9) t += .033; That(t - from < 6 && cam.Name == "OBS", $"OBS is found by itself once it is started, {t - from:0.0} s"); That(Run(5) > 145 && cam.Trouble == null, "and goes on");
        obs = 1; Run(4.5); That(Run(1) == 0 && cam.Trouble != null, "a picture that stands still is none"); obs = -1; own = 2; Run(5); That(Run(1) > 28 && cam.Name == "Webcam", "a very dark room is a picture all the same");
    }

    public static void ATakenCameraIsGotAnotherWay()
    {
        double t = 0; bool own = true, obs = false, shared = false; int open = 0; Made M(string n, Func<bool> w) { open++; return new(n, w, () => t, () => open--); }
        using var cam = new AnyCamera([() => M("Webcam", () => own), () => M("OBS", () => obs), () => shared ? M("Shared", () => shared) : null], () => t); var p = new Picture();
        int Run(double secs) { var n = 0; for (var end = t + secs; t < end; t += .033) { if (cam.Read(p)) n++; That(open <= 1, "never two at once"); } return n; }
        That(Run(1) > 28 && cam.Name == "Webcam" && cam.Way == 0, "the camera itself comes first");
        own = false; obs = true; Run(6); That(Run(1) > 28 && cam.Name == "OBS" && cam.Trouble == null, "a stream took it: OBS's picture, " + cam.Name);
        obs = false; Run(8); That(Run(1) == 0 && cam.Trouble == "Webcam is taken", "nothing left: it says what is wrong with the camera itself: " + cam.Trouble);
        shared = true; Run(9); That(Run(1) > 28 && cam.Name == "Shared", "a call that lets others look along"); shared = false; own = true; Run(9); That(Run(1) > 28 && cam.Name == "Webcam" && cam.Trouble == null, "and back by itself when it is free");
    }
}
