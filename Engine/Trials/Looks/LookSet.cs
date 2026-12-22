using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// `Sapien looks OUT -packs PACKS -set SET.json [-only NAME] [-frames 24] [-mood "Hour=17"] [-small]`: pictures of one of the looks on trial for the whole game.
/// A set is one place with its own models, light and shaders (Draw/shaders/looks); its file names the models or the level, the light, and where the camera stands:
/// {"look": "worn", "models": ["looks/worn/set"], "level": null, "mood": "Hour=9,Clouds=0.9", "reach": 600, "views": [{"name": "wide", "eye": [0, 1.6, -4], "to": [0, 1.4, 8], "fov": 50, "mood": ""}]}
/// </summary>
static class LookSet
{
    sealed record View(string Name, float[] Eye, float[] To, float Fov = 50, string Mood = "");
    sealed record Set(string Look, string[] Models, View[] Views, string? Level = null, string Mood = "", float Reach = 600);

    public static int Run(Gpu gpu, string packs, string file, string[] args, string? only, int frames, string? mood, Action<string, byte[]> save)
    {
        var set = JsonSerializer.Deserialize<Set>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException(file);
        var clock = Stopwatch.StartNew();
        var scene = Scene.Empty(packs);
        var lit = new List<LevelLamp>();
        if (set.Level != null) scene.PutLevel(packs, set.Level);
        foreach (string name in set.Models)
        {
            using var pack = Pack.Open($"{packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
            var model = new Model(pack);
            scene.PutModel(model, packs, Pose.Still);
            lit.AddRange(model.About.Lamps.Select(l => new LevelLamp(l.At, l.Colour, 1, l.Range)));
        }
        if (lit.Count > 0 && set.Level == null) scene.LevelLamps = new(lit);
        if (scene.Colours.Count > 0) scene.Colours.AddRange(new uint[scene.Vertices.Count - scene.Colours.Count]);
        scene.Look = (uint)Math.Max(Array.IndexOf(Scene.Looks, set.Look), 0);
        (scene.SunMap, scene.SunReach) = (args.Contains("-small") ? 2048u : 4096u, set.Reach);
        scene.Close();
        var renderer = new Renderer(gpu, scene, 0);
        renderer.UseFine();
        Log.Say($"{set.Look}: {scene.Objects.Count} objects, {scene.Triangles.Count / 3} stored triangles, {scene.Maps.Count} pictures, {gpu.Used >> 20} MB on the card, ready after {clock.Elapsed.TotalSeconds:0.0} s");
        foreach (var v in set.Views)
        {
            if (only != null && !only.Split(',').Contains(v.Name)) continue;
            clock.Restart();
            renderer.Cut();
            var fine = renderer.Fine!;
            fine.Mood = fine.Own.With(string.Join(',', new[] { set.Mood, v.Mood, mood ?? "" }.Where(m => m.Length > 0)));
            fine.ProbesNow = 6912;
            var eye = new Vector3(v.Eye);
            var camera = Renderer.Camera(eye, new Vector3(v.To) - eye, v.Fov, 0.05f, 0);
            var way = new Way { Sun = true, Lamps = scene.LevelLamps != null, Corners = true, Fill = true, Mesh = gpu.Mesh != null, Fine = true, Parts = Fine.Everything };
            if (!renderer.Load(camera, way, 300)) Log.Warn($"{v.Name}: not all pictures are there");
            for (int i = 0; i < frames; i++) renderer.Draw(camera, way);
            var t = renderer.Finish();
            save(v.Name + ".png", renderer.Read());
            Log.Say($"{v.Name}: {t.Counts.Triangles} triangles sent{(t.Counts.Overflow != 0 ? ", LISTS WERE FULL" : "")}, {clock.Elapsed.TotalSeconds:0.0} s for {frames} frames");
        }
        return 0;
    }
}
