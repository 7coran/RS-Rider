using System.Numerics;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider things OUT NAME,NAME... [-each 2.5] [-row 6] [-tier 0] [-size 1920x1080] [-look yaw,up]`: models of Content/models on bare ground in rows, in the engine's own light, with a pole of 1.55 m, a person's height.</summary>
static class Shelf
{
    public static int Show(string[] args)
    {
        string to = args[1]; string[] names = args[2].Split(','); float each = Start.Number(args, "-each", 2.5f); int row = (int)Start.Number(args, "-row", 6), tier = (int)Start.Number(args, "-tier", 0);
        var size = (Start.Option(args, "-size") ?? "1920x1080").Split('x').Select(uint.Parse).ToArray(); (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(false, Start.Option(args, "-card"), 0, 0); var scene = Scene.Empty(""); scene.Close(); var things = Things.Of(scene) ?? throw new DirectoryNotFoundException("No Content/models here");
        uint floor = scene.Material(Scene.Plain, Scene.Srgb(0.42f, 0.45f, 0.33f), Scene.None, Scene.None, 0.1f, Scene.None), pole = scene.Material(Scene.Plain, Scene.Srgb(0.9f, 0.9f, 0.9f), Scene.None, Scene.None, 0.1f, Scene.None);
        var made = names.Select(things.Get).ToArray(); var places = made.Select(m => things.Place(m)).ToArray(); var boxes = new Boxes(scene, 4); int rows = (names.Length + row - 1) / row, wide = Math.Min(row, names.Length);
        var renderer = new Renderer(gpu, scene, 0) { PlainSun = Town.Sun }; var way = new Way { Sun = true, Corners = true, Fill = true }; var look = (Start.Option(args, "-look") ?? "20,18").Split(',').Select(float.Parse).ToArray();
        float yaw = look[0] * MathF.PI / 180, up = look[1] * MathF.PI / 180, high = made.Max(m => m.Hi.Y), span = MathF.Max(wide * each, ((rows - 1) * each * MathF.Sin(up) + high * MathF.Cos(up) + each * 0.3f) * size[0] / size[1]);
        var middle = new Vector3(0, high * 0.45f, 0); var from = middle + new Vector3(MathF.Sin(yaw) * MathF.Cos(up), MathF.Sin(up), MathF.Cos(yaw) * MathF.Cos(up)) * (span * 1.45f + rows * each * 0.5f);
        things.Eye = from; things.Tall = 0.5f; var eye = Renderer.Camera(from, middle - from, 24, 0.1f, 3); renderer.Cut();
        for (int i = 0; i < 6; i++)
        {
            for (int k = 0; k < made.Length; k++) places[k].Put(made[k], Pose.Yaw(0, new(((wide - 1) / 2f - k % row) * each, 0, (k / row - (rows - 1) / 2f) * each)), tier);
            boxes.Begin(); boxes.Put(Pose.Yaw(0, new(0, -0.05f, 0)), new(80, 0.1f, 80), floor); boxes.Put(Pose.Yaw(0, new((wide / 2f) * each, 0.775f, 0)), new(0.05f, 1.55f, 0.05f), pole); boxes.End(); renderer.Draw(eye, way);
        }
        renderer.Finish(); Rides.Save(to, renderer.Read()); return 0;
    }
}
