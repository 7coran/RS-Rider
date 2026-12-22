using System.Diagnostics;
using System.Numerics;

namespace Sapien.Engine;

/// <summary>
/// Is the finer lighting steady? light OUT [-stand] [-people N] [-still N] [-walk N] [-parts BITS] [-mood ...]. The camera walks and turns to a spot
/// while bodies run; the last picture is compared with the one the same moment gives once everything has settled (trails, lag), and
/// settled pictures with each other (flicker). Numbers are steps of 255, so lower is better.
/// </summary>
static class LightTrial
{
    public static int Run(Gpu gpu, string[] args, string data, Action<string, byte[]> save)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        int Number(string key, int fallback) => int.TryParse(Option(key), out int v) ? v : fallback;
        int count = Number("-people", 40), walk = Number("-walk", 16), still = Number("-still", 20);
        var scene = new Scene(Path.Combine(data, "kit"), Path.Combine(data, "maps"));
        var people = count > 0 ? new Characters(scene, Path.Combine(data, "kit", "char_bone_new_one"), count, onCard: true) : null;      // as in the game: only these say where they were a frame ago
        people?.Crowd(0); people?.Update();
        var renderer = new Renderer(gpu, scene, 0);
        renderer.UseFine();
        var fine = renderer.Fine!;
        fine.Mood = fine.Own.With(Option("-mood"));
        var way = new Way { Fine = true, Sun = true, Lamps = true, Corners = true, Fill = false, Parts = (uint)Number("-parts", (int)Fine.Everything) };
        void At(float time)
        {
            // 5 metres a second and a quick look to the side, at 60 pictures a second
            people?.Crowd(time + 2); people?.Update();
            if (args.Contains("-stand")) time = 0;      // only the people move
            float turn = time * 0.9f;
            renderer.Draw(Renderer.Camera(new(0.9f + time * 0.5f, 1.6f, 7.2f + time * 5), new(MathF.Sin(turn) * 0.6f, -0.08f, 1), 58, 0.3f, time + 2), way);
        }
        // the probes first, so that only what the eye sees is measured
        (fine.ProbesNow, fine.ProbeRays) = (6912, 32);
        for (int i = 0; i < 8; i++) At(-walk / 60f);
        (fine.ProbesNow, fine.ProbeRays) = ((uint)Number("-probes", 1728), 32);
        for (int i = -walk; i <= 0; i++) At(i / 60f);
        byte[] moved = renderer.Read();
        save("moving.png", moved);
        for (int i = 0; i < still; i++) At(0);
        byte[] a = renderer.Read();
        At(0);
        byte[] b = renderer.Read();
        save("settled.png", a);
        var trail = Apart(moved, a); var flicker = Apart(a, b);
        Console.WriteLine($"moving against settled: {trail.mean:0.00} on average, {trail.most:0} in the worst thousandth\nflicker when still: {flicker.mean:0.00} on average, {flicker.most:0} in the worst thousandth");
        // a shot goes off for two hundredths of a second: how much of it shows in its first and last frame, and how much is left behind
        int lamps = renderer.Lamps.Count;
        double Bright(byte[] p) { long n = 0; for (int i = 0; i < p.Length; i += 4) n += Math.Max(0, p[i] - b[i]); return n / (p.Length / 4.0); }
        var line = new System.Text.StringBuilder("a shot, frame by frame:");
        for (int i = 0; i < 9; i++)
        {
            if (i < 4) renderer.Lamps.Add(new() { At = new(1.2f, 1.5f, 9.5f), Range = 7, Colour = new Vector3(1, 0.48f, 0.15f) * 9, Closest = 0.15f });
            At(0); if (i < 4) renderer.Lamps.RemoveRange(lamps, renderer.Lamps.Count - lamps);
            var p = renderer.Read(); line.Append($" {Bright(p):0.0}"); if (i is 0 or 3 or 5) save($"shot{i}.png", p);
        }
        Console.WriteLine(line);
        save("trail.png", trail.map); save("flicker.png", flicker.map);
        return 0;
    }

    static (double mean, double most, byte[] map) Apart(byte[] a, byte[] b)
    {
        var map = new byte[a.Length]; var counts = new long[256]; long sum = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int d = Math.Max(Math.Abs(a[i] - b[i]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
            sum += d; counts[d]++;
            map[i] = map[i + 1] = map[i + 2] = (byte)Math.Min(d * 4, 255);
        }
        long top = a.Length / 4 / 1000; int most = 255;
        for (long seen = 0; most > 0 && (seen += counts[most]) < top; most--) { }
        return (sum / (a.Length / 4.0), most, map);
    }
}
