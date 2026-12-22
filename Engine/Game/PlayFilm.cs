using System.Globalization;
using System.Numerics;
using Sapien.Engine;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>
/// Films the running game without a window, played by a script of presses, every picture drawn as it is played and with its sound:
/// <c>Sapien game OUT -headless ... -play FILE [-fps 60] [-from 2 -to 4]</c>. Writes frames.rgb (its size and speed stand in frames.txt) and game.wav; a slow
/// machine gives the same film as a fast one. A line is a time in seconds and what is pressed then:
/// <c>move X Y | sprint 0/1 | aim 0/1 | fire SECONDS | key PLACE SECONDS | jump | reload | swap | dash | turn RIGHT DOWN SECONDS</c> (degrees, eased) <c>| track 0/1</c> (the view
/// follows whoever is nearest, as a hand would) <c>| end</c>.
/// </summary>
static class PlayFilm
{
    const float Dt = 1 / 120f, Tap = 0.1f;

    sealed record Line(double At, string What, float[] N);

    public static int Play(Renderer renderer, GameView view, Func<Eye, Way> way, string file, SoundEngine? sound, string dir, int fps, double from, double to, Action<double>? meanwhile)
    {
        var lines = Read(file);
        double end = Math.Min(to, lines[^1].At);
        int every = Math.Max(1, (int)MathF.Round(1 / (fps * Dt))), pictures = 0;
        var film = sound == null ? null : new SoundFilm(sound, Dt);
        using var frames = File.Create(Path.Combine(dir, "frames.rgb"));
        for (int i = 0; i * Dt < end; i++)
        {
            double t = i * Dt;
            meanwhile?.Invoke(Dt);
            var wish = At(lines, t, out bool tracks);
            if (tracks && view.Nearest() is { } who) { var free = wish; Script.Turn(ref wish, view, who); (wish.Right, wish.Down) = (Math.Clamp(wish.Right * 0.35f, -1.6f, 1.6f) + free.Right, Math.Clamp(wish.Down * 0.35f, -1f, 1f) + free.Down); }
            view.Controls.Take(wish);
            renderer.Quads.Clear();
            var eye = view.Frame(Dt, renderer.Quads);
            if (t < from) { sound?.Mixer.Render(new float[(int)MathF.Round(Mixer.Rate * Dt) * 2]); continue; }
            film?.Take();
            if (i % every != 0) continue;
            if (pictures == 0)
            {
                var (quads, sparks) = (renderer.Quads.ToArray(), renderer.Sparks.ToArray());        // loading uses them up
                if (!renderer.Load(eye, way(eye), 600)) Console.WriteLine("Not all of the level is there");
                for (int k = 0; k < 14 || view.Dressing; k++) { Again(); renderer.Draw(eye, way(eye)); }
                Again();
                void Again() { renderer.Quads.Clear(); renderer.Quads.AddRange(quads); renderer.Sparks.Clear(); renderer.Sparks.AddRange(sparks); }
            }
            renderer.Draw(eye, way(eye));
            renderer.Finish();
            byte[] picture = renderer.Read();
            if (pictures++ == 0) File.WriteAllText(Path.Combine(dir, "frames.txt"), $"{Renderer.Width}x{Renderer.Height} {120 / every}");
            var rgb = new byte[picture.Length / 4 * 3];
            for (int p = 0, q = 0; p < picture.Length; p += 4, q += 3) (rgb[q], rgb[q + 1], rgb[q + 2]) = (picture[p], picture[p + 1], picture[p + 2]);
            frames.Write(rgb);
            if (pictures % 60 == 0) Console.WriteLine($"{t:0.0} s, {pictures} pictures");
        }
        film?.Save(Path.Combine(dir, "game.wav"));
        Console.WriteLine($"{pictures} pictures, {view.Hits} hits, {view.Kills} kills");
        return 0;
    }

    static List<Line> Read(string file)
    {
        var lines = new List<Line>();
        foreach (string text in File.ReadLines(file))
        {
            string[] w = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || w[0].StartsWith('#')) continue;
            lines.Add(new(Number(w[0]), w[1], [.. w[2..].Select(Number)]));
        }
        lines.Sort((a, b) => a.At.CompareTo(b.At));
        return lines;
        static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>What is held at a moment. Written afresh each time, so a film can begin anywhere.</summary>
    static Wish At(List<Line> lines, double t, out bool tracks)
    {
        tracks = false;
        var w = new Wish();
        foreach (var l in lines)
        {
            float since = (float)(t - l.At);
            if (since < 0) break;
            bool For(float seconds) => since < MathF.Max(seconds, Tap);
            switch (l.What)
            {
                case "move": w.Move = new(l.N[0], l.N[1]); break;
                case "sprint": w.Sprint = l.N[0] > 0; break;
                case "aim": w.Aim = l.N[0] > 0; break;
                case "fire": w.Fire |= For(l.N[0]); break;
                case "key": if (For(l.N[1])) w.Keys |= 1u << (int)l.N[0]; break;
                case "track": tracks = l.N[0] > 0; break;
                case "jump": w.Jump |= For(0); break;
                case "reload": w.Reload |= For(0); break;
                case "swap": w.Swap |= For(0); break;
                case "dash": w.Dash |= For(0); break;
                case "turn":
                    float part = Eased((since + Dt) / l.N[2]) - Eased(since / l.N[2]);
                    w.Right += l.N[0] * part; w.Down += l.N[1] * part;
                    break;
                case "end": break;
                default: throw new ArgumentException("a play has no " + l.What);
            }
        }
        return w;
    }

    static float Eased(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
}
