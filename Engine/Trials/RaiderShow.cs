using System.Globalization;
using System.Numerics;
using Sapien.Events;
using Sapien.Game;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>
/// The raiders of open events side by side, going through what they do in the game (fed with what a server would say of them):
/// <c>Sapien raiders OUT -packs PACKS [-only climber] [-doing stands|runs|raises|strikes|coils|leaps|dies] [-moments 0.4,0.8] [-yaw 200] [-back 5] [-high 1.4] [-look 1.1]</c>
/// </summary>
sealed class RaiderShow(Gpu gpu, string packs, Action<string, byte[]> save)
{
    public int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        float Part(string key, float other) => float.TryParse(Option(key), CultureInfo.InvariantCulture, out float v) ? v : other;
        var scene = Scene.Floor(packs, 60f);
        RaiderLook[] looks = Option("-only")?.Split(',').Select(n => Enum.Parse<RaiderLook>(n, true)).ToArray() ?? [RaiderLook.Breaker, RaiderLook.Climber, RaiderLook.Boarder, RaiderLook.Captain];
        var people = new People(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), looks.Length);
        var raiders = new Raiders(people, packs);
        people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.12f, 0.12f, 0.13f), Scene.None, Scene.None, 0.3f, Scene.None));
        Console.WriteLine($"{scene.Triangles.Count / 3} triangles, {scene.BodyObjects} objects a person");
        var states = looks.Select(_ => new PersonState()).ToArray();
        string doing = Option("-doing") ?? "stands";
        float back = Part("-back", 6f), high = Part("-high", 1.5f), look = Part("-look", 1.15f), gap = Part("-gap", 2.2f), yaw = Part("-yaw", 180f);
        double[] moments = [.. (Option("-moments") ?? "1").Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
        var speeds = new Player.MotorSettings();
        void Step(float t, float dt)
        {
            for (int i = 0; i < looks.Length; i++)
            {
                float speed = doing == "runs" ? 6.2f : 0f, wind = doing is "coils" or "leaps" ? 0.8f : 0.7f, into = MathF.Max(0f, t) % 2.4f;
                bool leaps = doing is "coils" or "leaps", winds = t > 0f && (leaps || doing is "raises" or "strikes") && into < wind, flies = leaps && into >= wind && into < wind + Online.Sparrer.LeapSeconds;
                var news = new BodyNews
                {
                    Id = i + 1, Side = Combat.Side.Monsters, Feet = new((i - (looks.Length - 1) / 2f) * -gap, 0f, 0f), Yaw = yaw, Velocity = new(MathF.Sin(yaw * MathF.PI / 180f) * speed, 0f, MathF.Cos(yaw * MathF.PI / 180f) * speed), Grounded = true,
                    Health = doing == "dies" && t > 0.2f ? 0 : 100, MaxHealth = 100, WindingUp = winds, Raider = looks[i], Coils = winds && leaps, Flies = flies,
                };
                raiders.Show(people, i, looks[i], states[i].Of(in news, t * 60.0, in speeds));
            }
            people.Update(new(0f, high, -back), dt);
        }
        Step(-1f, 1 / 120f);
        people.Settle();
        var renderer = new Renderer(gpu, scene, 1);
        var way = new Way { Sun = true, Corners = true, Mesh = !args.Contains("-nomesh"), KeepSun = true, Interface = false };
        int next = 0;
        for (int i = -120; next < moments.Length; i++)
        {
            Step(i / 120f, 1 / 120f);
            if (i / 120.0 < moments[next] - 1e-6) continue;
            var eye = Renderer.Camera(new(Part("-side", 0f), high, -back), Vector3.Normalize(new Vector3(0f, look - high, back)), Part("-fov", 45f), 0.1f, 1f);
            renderer.Cut();
            for (int k = 3; k > 0; k--) renderer.Draw(eye, way);
            renderer.Finish();
            save($"raiders_{doing}_{++next}.png", renderer.Read());
        }
        return 0;
    }
}
