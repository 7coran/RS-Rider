using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Engine;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>`Rider people OUT -level DIR [-who rs_man,rs_woman] [-foes]`: the rider on the bike and on foot, and the foes as they walk and strike, close up on bare ground. For whoever changes how they move.</summary>
static class Look
{
    sealed class Flat : Ground { public override float Height(float x, float z) => 0; public override (Vector3 At, float Yaw) Beside(Spot spot) => (spot.At, 0); }

    public static int People(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir);
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]); else (Renderer.Width, Renderer.Height) = (1280, 720);
        string packs = Path.Combine(Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), "packs");
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        foreach (string who in (Start.Option(args, "-who") ?? "rs_man").Split(','))
        {
            var scene = Scene.Empty(packs); scene.Close();
            uint floor = scene.Material(Scene.Plain, Scene.Srgb(0.55f, 0.53f, 0.50f), Scene.None, Scene.None, 0.1f, Scene.None);
            var dolls = new Dolls(scene); using var none = JsonDocument.Parse("[]"); var folk = new Folk(scene, packs, none.RootElement, new Flat(), who);
            var bike = new Bicycle(scene, new(scene), dolls.Tiers); var boxes = new Boxes(scene, 4);
            var renderer = new Renderer(gpu, scene, 0) { PlainSun = Town.Sun }; var way = new Way { Sun = true, Corners = true, Fill = true };
            var hero = new Hero(); float time = 3;
            void Take(string name, Vector3 from, Vector3 at, Action put)
            {
                var eye = Renderer.Camera(from, at - from, 40, 0.1f, time); renderer.Cut();
                for (int i = 0; i < 26; i++) { folk.Begin(); put(); folk.End(from, 1 / 60f); }
                for (int i = 0; i < 4; i++) { boxes.Begin(); folk.Begin(); put(); boxes.Put(Pose.Yaw(0, new(0, -0.05f, 0)), new(30, 0.1f, 30), floor); boxes.End(); folk.End(from, 1 / 60f); renderer.Draw(eye, way); }
                renderer.Finish(); Rides.Save(Path.Combine(dir, $"{who}-{name}.png"), renderer.Read());
            }
            void Ride(float turn, float push, float x = 0) { bike.Put(Pose.Yaw(0, default), turn, turn, hero); folk.Rides(Bicycle.Sit(folk.Body, turn, push, time), default, 0, Quaternion.Identity); }
            if (args.Contains("-foes"))
            {
                bike.Hide(); string[] foes = [.. Folk.Foes];
                for (int k = 0; k * 6 < foes.Length; k++) { int n = k; Take("foes" + k, new(0, 2.2f, 9.5f), new(0, 1.1f, 0), () => { for (int i = 0; i < 6 && n * 6 + i < foes.Length; i++) folk.Foe(foes[n * 6 + i], i, new(i * 1.7f - 4.2f, 0, 0), i % 2 == 0 ? 0.6f : 0, i < 2 ? 1.5f + 3 * i : 0, i is 2 or 3 ? 0.5f : 0, i == 4, time, i == 5 ? 1.4f : -1); }); }
                continue;
            }
            Take("side", new(3.0f, 1.2f, 0.4f), new(0, 0.85f, 0.05f), () => Ride(1.57f, 0.3f));
            Take("top", new(2.2f, 1.5f, 2.2f), new(0, 0.85f, 0.05f), () => Ride(0, 0.3f));
            for (int k = 0; k < 4; k++) { float a = k * MathF.PI / 2; Take("turn" + k, new(-2.4f, 0.9f, 0.05f), new(0, 0.75f, 0.05f), () => Ride(a, 0.3f)); }
            Take("back", new(-1.2f, 1.9f, -2.9f), new(0, 0.85f, 0.05f), () => Ride(0.8f, 1));
            Take("run", new(2.6f, 1.2f, 1.6f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Walk(1.1f, 0.8f, time), default, 0, Quaternion.Identity); });
            Take("walk", new(2.6f, 1.2f, 1.6f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Walk(1.1f, 0.35f, time), default, 0, Quaternion.Identity); });
            Take("still", new(1.2f, 1.2f, 2.9f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Still(time), default, 0, Quaternion.Identity); });
        }
        return 0;
    }
}
