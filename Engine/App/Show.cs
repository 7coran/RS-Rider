using System.Numerics;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// `Sapien show OUT -packs PACKS -model city/tavern[,gear/x/helm,...] [-body redorc_m] [-mood "Hour=17,Clouds=0.3" [-frames N]] [-only front,near]`: pictures of baked models as the engine draws them:
/// front, back, from above, near, and from three times as far, where the coarser levels stand in.
/// </summary>
static class Show
{
    public static int Run(Gpu gpu, string packs, string[] names, string? body, bool mesh, uint colours, Action<string, byte[]> save, string? mood = null, int frames = 3, string? only = null)
    {
        var scene = Scene.Show(packs, names, body, out var lo, out var hi);
        var renderer = new Renderer(gpu, scene, 0);
        Vector3 middle = (lo + hi) / 2, half = (hi - lo) / 2;
        // the shadows and the levels are chosen in metres, so the camera goes to where a player would see the whole thing
        float reach = half.Length() / MathF.Tan(25 * MathF.PI / 180) * 1.05f, near = MathF.Max(reach / 400, 0.02f);
        Log.Say($"{string.Join(", ", names)}: {scene.Objects.Count} objects, {scene.Triangles.Count / 3} stored triangles, {scene.Maps.Count} pictures, {gpu.Used >> 20} MB on the card");
        var views = new (string name, Vector3 from, float far)[] { ("front", new(0.35f, 0.18f, 1), 1), ("back", new(-0.5f, 0.3f, -1), 1), ("above", new(0.6f, 0.9f, 0.7f), 1), ("near", new(0.25f, 0.05f, 1), 0.45f), ("far", new(0.35f, 0.18f, 1), 4), ("farther", new(0.35f, 0.18f, 1), 12), ("farthest", new(0.35f, 0.18f, 1), 30) };
        foreach (var (name, from, far) in views)
        {
            if (only != null && !only.Split(',').Contains(name)) continue;
            renderer.Cut();
            if (mood != null) { renderer.UseFine(); renderer.Fine!.Mood = renderer.Fine.Own.With(mood); renderer.Fine.ProbesNow = 6912; }
            // what stands in a level has its front towards -z, what walks looks towards +z
            float turn = names[0].Split('/')[0] is "people" or "creatures" or "gear" or "held" ? 1 : -1;
            var eye = middle + Vector3.Normalize(from * new Vector3(turn, 1, turn)) * reach * far;
            eye.Y = MathF.Max(eye.Y, lo.Y + half.Length() * 0.05f);
            var way = new Way { Sun = true, Corners = true, Fill = true, Mesh = mesh, Show = colours, Fine = mood != null };
            var camera = Renderer.Camera(eye, middle - eye, 50, near, 0);
            if (!renderer.Load(camera, way, 300)) Log.Warn($"{name}: not all pictures are there");
            for (int i = 0; i < frames; i++) renderer.Draw(camera, way);
            var t = renderer.Finish();
            save(name + ".png", renderer.Read());
            Log.Say($"{name}: {t.Counts.Triangles} triangles sent{(t.Counts.Overflow != 0 ? ", LISTS WERE FULL" : "")}{(renderer.Pictures != null ? "; " + renderer.Pictures.State : "")}");
        }
        return 0;
    }
}
