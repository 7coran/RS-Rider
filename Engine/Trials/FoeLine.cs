using System.Globalization;
using System.Numerics;
using Sapien.Dungeon;
using Sapien.Foes;
using Sapien.Mobs;
using Sapien.Motion;
using Sapien.Zone;

namespace Sapien.Engine;

/// <summary>
/// The undercroft's creatures side by side, moved as in the game by FoeFigure, each with its own weapon: for looking at how they are drawn.
/// <c>Sapien foes OUT -packs PACKS [-kind bruiser,drowned] [-doing "at ease,goes"] [-moments 1,1.5] [-far 5] [-yaw 200] [-fov 40] [-dark 0.02]</c>. Every row
/// of -doing is a picture of its own: the first of a creature's scenes (FoeScene.All) whose name holds that word.
/// </summary>
sealed class FoeLine(Gpu gpu, string data, Action<string, byte[]> save)
{
    public int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        float Part(string key, float other) => float.TryParse(Option(key), CultureInfo.InvariantCulture, out float v) ? v : other;
        string packs = Option("-packs") ?? Path.Combine(data, "packs");
        var rigs = FoeRig.All.Values.Where(r => File.Exists($"{packs}/creatures/{r.Name}.pack") && (Option("-kind")?.Split(',').Contains(r.Name) ?? true)).ToArray();
        if (rigs.Length == 0) { Console.WriteLine($"No creatures in {packs}"); return 1; }
        var scene = Scene.Floor(packs, 60f);
        var people = new People(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), rigs.Length);
        var models = rigs.Select(r => people.Creature(packs, "creatures/" + r.Name)).ToArray();
        people.Ready(scene.Material(Scene.Plain, Vector4.One, Scene.None, Scene.None, 0.3f, Scene.None));
        for (int i = 0; i < rigs.Length; i++) people.Dress(i, models[i]);
        float gap = Part("-gap", 1.7f), far = Part("-far", 5f), yaw = Part("-yaw", 180f), wide = gap * (rigs.Length - 1);
        var eye = Renderer.Camera(new(0f, Part("-high", 1.5f), -far), Vector3.Normalize(new Vector3(0f, Part("-look", 1.05f) - Part("-high", 1.5f), far)), Part("-fov", 40f), 0.05f, 0f);
        var way = new Way { Sun = true, Corners = true, Interface = false, Mesh = !args.Contains("-nomesh") };
        Renderer? renderer = null;
        Span<Rows> rows = stackalloc Rows[FoeRig.Bones];
        float[] moments = [.. (Option("-moments") ?? "1").Split(',').Select(m => float.Parse(m, CultureInfo.InvariantCulture))];
        int n = 0;
        foreach (string doing in (Option("-doing") ?? "at ease").Split(','))
        {
            var acts = rigs.Select(r => FoeScene.All(r.Kind).FirstOrDefault(s => s.Name.Contains(doing)) ?? FoeScene.All(r.Kind).First()).ToArray();
            var bodies = new FoeFigure[acts.Length];
            for (int i = 0; i < acts.Length; i++) bodies[i] = acts[i].Start(out _);
            int next = 0;
            for (int f = 0; next < moments.Length; f++)
            {
                float t = f * FoeScene.Dt;
                for (int i = 0; i < acts.Length; i++)
                {
                    var s = acts[i].Step(t);
                    acts[i].Shoot(bodies[i], t);
                    bodies[i].Update(s, t * 60f, FoeScene.Dt, s.Pos, s.Yaw);
                    bodies[i].Write(rows);
                    people.Show(i, rows, new(i * gap - wide / 2f, s.Pos.Y, 0f), yaw);
                }
                people.Update(eye.At, FoeScene.Dt);
                if (renderer == null) { people.Settle(); renderer = new(gpu, scene, 1); }
                if (t < moments[next] - 1e-4f) continue;
                renderer.Cut();
                for (int k = 0; k < 3; k++) renderer.Draw(eye, way);
                renderer.Finish();
                save($"foes_{n}_{next++}.png", renderer.Read());
            }
            n++;
        }
        return 0;
    }
}
