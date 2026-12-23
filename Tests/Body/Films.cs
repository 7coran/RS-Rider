using System.Diagnostics;
using Rider.Body.Eyes;

namespace Rider.Body.Tests;

/// <summary>`films OUT FILE[@from+seconds][:turn] ...`: the library's own eyes on real films, read with ffmpeg; the joints are saved for Tracks. Nothing else of the films is kept.</summary>
static class Films
{
    public static IEnumerable<Picture> Read(string file, string part, string filter, int wide, int high, double fps = 30)
    {
        var p = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -threads 1 {part} -i \"{file}\" -vf \"{filter}\" -f rawvideo -pix_fmt rgb24 -") { RedirectStandardOutput = true })!;
        var pic = new Picture(); pic.Size(wide, high); var s = p.StandardOutput.BaseStream;
        for (var n = 0; ; n++) { if (s.ReadAtLeast(pic.Rgb, pic.Rgb.Length, false) < pic.Rgb.Length) break; pic.Time = n / fps; yield return pic; }
        p.WaitForExit();
    }
    public static int Run(string[] args)
    {
        using var w = new Watcher(Path.Combine(AppContext.BaseDirectory, "Content", "body"), 1); Directory.CreateDirectory(args[0]);
        foreach (var a in args[1..])
        {
            w.Forget(); var turn = a.EndsWith(":turn"); var f = turn ? a[..^5] : a; var cut = f.IndexOf('@'); var part = cut < 0 ? [] : f[(cut + 1)..].Split('+'); if (cut >= 0) f = f[..cut]; var name = Path.GetFileNameWithoutExtension(f) + (cut < 0 ? "" : "_" + part[0]); var t = Stopwatch.StartNew(); int n = 0, seen = 0; var note = "";
            using var o = new BinaryWriter(File.Create(Path.Combine(args[0], name + ".bin")));
            foreach (var p in Read(f, cut < 0 ? "" : $"-ss {part[0]} -t {part[1]}", (turn ? "transpose=1" : "null") + (Environment.GetEnvironmentVariable("DARK") is { } dark ? "," + dark : ""), turn ? 360 : 640, turn ? 640 : 360))
            {
                n++; if (w.Look(p, out var s)) seen++; else { s = default; if (w.Note != note) Console.WriteLine("  lost " + (note = w.Note)); }
                for (var i = 0; i < 17; i++) { o.Write(s.At[i].X); o.Write(s.At[i].Y); o.Write(s.At[i].Z); }
            }
            Console.WriteLine($"{name} seen {100.0 * seen / Math.Max(n, 1):0.0}% of {n}, {t.Elapsed.TotalMilliseconds / Math.Max(1, n):0.0} ms a picture");
        }
        return 0;
    }
}
