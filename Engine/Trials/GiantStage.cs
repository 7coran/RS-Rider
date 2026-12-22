using System.Globalization;
using System.Numerics;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Game;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>
/// The giant of the open events with its chains and bells, moved by the game's own EventBodies through a short life, on an empty floor with a raider beside
/// it for size: for looking at how it is drawn. It turns and strikes at 4 s, stamps at 8 s, a bell is hit at 9 s and breaks at 10 s, it kneels and opens at 11 s,
/// strikes from its knees at 15 s, gets up at 18 s, kneels again at 20 s and falls at 22 s.
/// <c>Sapien giant OUT -packs PACKS [-moments 1,3.6,4] [-round 2] [-far 17] [-high 3] [-look 4.5] [-side 0] [-from 20] [-fov 40]</c>; -from: where the camera stands, degrees round it; -turn: the whole scene, for other light.
/// </summary>
sealed class GiantStage(Gpu gpu, string data, Action<string, byte[]> save)
{
    public int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        float Part(string key, float other) => float.TryParse(Option(key), CultureInfo.InvariantCulture, out float v) ? v : other;
        string packs = Option("-packs") ?? Path.Combine(data, "packs");
        if (!EventBodies.Packed(packs)) { Console.WriteLine($"No giant in {packs}"); return 1; }
        var scene = Scene.Floor(packs, 60f);
        var people = new People(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), 1 + EventBodies.Most);
        var raiders = new Raiders(people, packs);
        var bodies = EventBodies.Load(people, packs, 1);
        people.Ready(scene.Material(Scene.Plain, Vector4.One, Scene.None, Scene.None, 0.3f, Scene.None));
        bodies.Dress();
        bodies.Ground = _ => 0f;

        float turn = Part("-turn", 180f), around = turn + Part("-from", 20f), far = Part("-far", 17f), high = Part("-high", 3f);
        var at = Maths.Turn(around, new Vector3(Part("-side", 0f), high, far));
        var eye = Renderer.Camera(at, Vector3.Normalize(Maths.Turn(around, new Vector3(Part("-side", 0f), Part("-look", 4.5f), 0f)) - at), Part("-fov", 40f), 0.05f, 0f);
        var way = new Way { Sun = true, Corners = true, Interface = false, Mesh = !args.Contains("-nomesh") };
        float[] moments = [.. (Option("-moments") ?? "1,3.6,4,7.8,10.6,13,14.7,24").Split(',').Select(m => float.Parse(m, CultureInfo.InvariantCulture))];
        byte round = (byte)Part("-round", 0f);
        Renderer? renderer = null;
        var all = new List<BodyNews>();
        const float dt = 1f / 60f;
        for (int f = 0, next = 0; next < moments.Length; f++)
        {
            float t = f * dt;
            all.Clear();
            bool open = t is > 11f and < 18f or > 20f;
            var here = new EventNews { Id = 1, Stage = (byte)(round * 2 + (open ? 1 : 0)) };
            ref var g = ref here.Giant;
            (g.Body, g.Open) = (1, open);
            for (int i = 0; i < RingPlaces.Size; i++) g.Rings[i] = Maths.Turn(turn + i * 120f + 14f * i, new Vector3(0f, 0f, 13f));
            if (t is > 5f and < 9.5f) g.Hands[0] = 1;
            if (t is > 2.8f and < 4.3f) g.Slams[0] = new() { At = Maths.Turn(turn + 30f, new Vector3(0f, 0f, 9f)), Lands = 240 };
            if (t is > 6.9f and < 10f) g.Wave = 480;
            if (t is > 13.8f and < 15.3f) g.Slams[0] = new() { At = Maths.Turn(turn + 80f, new Vector3(0f, 0f, 9f)), Lands = 900 };
            all.Add(new() { Id = 1, Kind = BodyKind.Giant, Yaw = turn + (t > 2.8f ? 30f : 0f), MaxHealth = 1000, Health = t > 22f ? 0 : 1000 });
            for (int i = 0; i < 3; i++) if (i != 0 || t < 10f) all.Add(new() { Id = 2 + i, Kind = BodyKind.Bell, Feet = Maths.Turn(turn + 60f + 120f * i, new Vector3(0f, 3f + 2.2f * i, 11f)), MaxHealth = 120, Health = i == 0 && t > 9f ? 60 : 120 });
            bodies.Frame(all, in here, f, dt);
            raiders.Show(people, 0, Events.RaiderLook.Captain, new() { At = Maths.Turn(around + 32f, new Vector3(0f, 0f, 5.5f)), Yaw = around + 200f, Is = Is.Grounded, Health = 1f, RunSpeed = 6f, SprintSpeed = 8f });
            people.Update(eye.At, dt);
            if (renderer == null) { people.Settle(); renderer = new(gpu, scene, 1); }
            if (t < moments[next] - 1e-4f) continue;
            renderer.Cut();
            for (int k = 0; k < 3; k++) renderer.Draw(eye, way);
            renderer.Finish();
            save($"giant_{next++}.png", renderer.Read());
        }
        return 0;
    }
}
