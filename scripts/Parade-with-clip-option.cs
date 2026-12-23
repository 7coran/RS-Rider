using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>
/// Everybody on one floor, each busy with something: for looking at how races move, and for what a crowd costs.
/// <c>Sapien parade OUT -data DATA [-count 2000] [-near 200] [-race a,b] [-wear gear/paladin/torso] [-doing run,sword] [-gap 2.5] [-fine [-parts 95] [-frames 24] [-mood Hour=20,Clouds=0] [-lamp]] [-moments 1,2 | -film SECONDS | -measure [-seconds 20 -rest 0]]</c>
/// </summary>
sealed class Parade(Gpu gpu, string data, Action<string, byte[]> save)
{
    static readonly string[] Everything = ["run", "walk", "sword", "aim", "idle", "sprint", "jump", "bow", "shoot", "great", "back", "slide", "staff", "death"];

    public int Run(string[] args, string dir)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        int Number(string key, int other) => int.TryParse(Option(key), out int v) ? v : other;
        float Part(string key, float other) => float.TryParse(Option(key), CultureInfo.InvariantCulture, out float v) ? v : other;
        int count = Number("-count", 2000), wide = Number("-wide", (int)MathF.Ceiling(MathF.Sqrt(count)));
        float gap = Part("-gap", 2.5f);
        var clock = Stopwatch.StartNew();
        string packs = Path.Combine(data, "packs");
        var scene = Scene.Floor(Directory.Exists(packs) ? packs : Path.Combine(data, "maps"), 400f, Option("-doing") == "reel" ? 80 : 0);
        var people = new People(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), count, Number("-near", 200), Part("-reach", 30f));
        string[] races = args.Contains("-alone") ? [] : Option("-race")?.Split(',') ?? [.. Directory.GetFiles(Path.Combine(packs, "people"), "*.pack").Select(f => Path.GetFileNameWithoutExtension(f)!).Where(n => n.EndsWith("_f") || n.EndsWith("_m")).Order()];
        // -outfits paladin,none: out of a wardrobe, for each a mix of these sets by chance, or -alike each set whole; -room so many megabytes of it
        string[]? sets = Option("-outfits")?.Split(',');
        var models = races.Select(r => sets != null ? people.Bare(packs, r) : people.Race(packs, r, Option("-wear")?.Split(',') ?? [])).ToArray();
        using var wardrobe = sets == null ? null : people.Wardrobe = new(gpu, scene, packs, races.Zip(models), (long)Number("-room", 600) << 20) { Named = (kind, number) => Sapien.Player.Pieces.File((Sapien.Player.PieceKind)kind, number) };
        // -animals creatures/hen,creatures/dog: a herd of them among the people, or -alone
        var beasts = Option("-animals")?.Split(',').Select(a => people.Animal(packs, a)).ToArray() ?? [];
        bool alone = args.Contains("-alone"); Asked = Option("-clip")?.Split(',');
        people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.12f, 0.12f, 0.13f), Scene.None, Scene.None, 0.3f, Scene.None), packs);
        for (int i = 0; i < count; i++) if (beasts.Length > 0 && (alone || i % 2 == 1)) people.Dress(i, beasts[i % beasts.Length], 1f); else people.Dress(i, models[i % models.Length]);
        void Clothe(int turn)
        {
            var luck = new Random(turn);
            for (int i = 0; i < count; i++)
            {
                var c = new Clothes();
                string all = sets![(i / models.Length + turn) % sets.Length];
                for (int slot = 0; slot < Wardrobe.Slots.Length; slot++) c = c.With(slot, wardrobe!.Set(args.Contains("-alike") ? all : sets[luck.Next(sets.Length)]));
                // -hairs: everybody another one, bald and shaven included
                if (args.Contains("-hairs")) c = c with { Picks = (uint)(luck.Next(12) is 11 ? 255 : luck.Next(1, 12)) | (uint)(luck.Next(4) == 0 ? 255 : 0) << 8 };
                people.Wear(i, c);
            }
        }
        if (sets != null) Clothe(0);
        Console.WriteLine($"{count} people of {models.Length} bodies in {clock.Elapsed.TotalSeconds:0.0} s; {scene.Triangles.Count / 3} triangles, {people.Frames.Count * 16 / 1e6:0.0} MB of movements, {scene.BodyObjects} objects a person");
        var way = new Way { Sun = true, Corners = true, Mesh = !args.Contains("-nomesh"), KeepSun = true, Interface = false, Fine = args.Contains("-fine"), Parts = (uint)Number("-parts", (int)Fine.Everything) };
        string[] doing = Option("-doing")?.Split(',') ?? Everything;
        float back = Part("-back", 5f), high = Part("-high", 2.2f), side = Part("-side", 0f);
        // -doing reel: a row of people goes through everything one after the other, and the camera goes with them
        bool reel = doing[0] == "reel";
        Eye Camera(float t) => Renderer.Camera(new(side, high, -back - (reel ? Reel.Gone(t) : 0f)), Vector3.Normalize(new Vector3(-side * 0.8f, Part("-look", 0.9f) - high, back + Part("-deep", 3f))), Part("-fov", 60f), 0.1f, t);
        Vector3 Home(int i) => new(((i % wide) - (wide - 1) / 2f) * gap, 0f, i / wide * gap);
        void Step(float t, float dt)
        {
            if (reel) for (int i = 0; i < count; i++) people.Show(i, Reel.At(t - i * 0.03f, new((i - (count - 1) / 2f) * gap, 0f, 0f)));
            else for (int i = 0; i < count; i++) if (beasts.Length > 0 && (alone || i % 2 == 1)) people.ShowAnimal(i, Herd(beasts[i % beasts.Length].Beast!, i, Home(i), t)); else people.Show(i, Now(doing[(i / Math.Max(models.Length, 1) + i) % doing.Length], i, Home(i), t, args.Contains("-spot")));
            people.Update(Camera(t).At, dt);
        }

        Step(-2f, 1 / 120f);
        people.Settle();
        var renderer = new Renderer(gpu, scene, args.Contains("-measure") ? 2 : 1);
        if (way.Fine) renderer.UseFine();
        if (way.Fine && Option("-mood") is { } mood) renderer.Fine!.Mood = renderer.Fine.Mood.With(mood);
        // -lamp: one hangs among them
        if (args.Contains("-lamp")) { renderer.Lamps.Add(new() { At = new(0.4f, 2.6f, 1f), Range = 14, Colour = new Vector3(1, 0.62f, 0.3f) * 30, Closest = 0.2f }); way = way with { Lamps = true }; }
        if (args.Contains("-measure")) return Measure(renderer, people, way, Camera, Step, Path.Combine(dir, "parade.csv"), Part("-seconds", 20f), Number("-rest", 0));
        bool film = Option("-film") != null;
        double[] moments = film ? [.. Enumerable.Range(0, (int)(Part("-film", 2f) * 30f)).Select(i => i / 30.0)] : (Option("-moments") ?? "1").Split(',').Select(double.Parse).ToArray();
        int next = 0;
        for (int i = -120; next < moments.Length; i++)
        {
            Step(i / 120f, 1 / 120f);
            if (i / 120.0 < moments[next] - 1e-6) continue;
            if (wardrobe != null)
            {
                var wait = Stopwatch.StartNew();
                bool there = !args.Contains("-hurry") && renderer.Load(Camera(i / 120f), way, Part("-patience", 60f));
                Console.WriteLine($"{wait.Elapsed.TotalSeconds:0.0} s to dress{(there ? "" : ", not done")}: {wardrobe.State}");
            }
            renderer.Cut();
            // hiding needs a picture before to go by
            for (int k = way.Fine ? Number("-frames", 24) : 2; k > 0; k--) renderer.Draw(Camera(i / 120f), way);
            var work = renderer.Finish();
            if (!film) Console.WriteLine($"{work.Counts.Triangles} triangles sent to the card, shadows included; clusters {Street.Patches(work.Counts)}");
            save(film ? $"f{next:0000}.png" : $"parade{next + 1}.png", renderer.Read());
            next++;
        }
        return 0;
    }

    /// <summary>Standing, a walk, a run, a dash and the jump out of it, a roll, a stop, three cuts, a rifle, a bow.</summary>
    static class Reel
    {
        public const float Seconds = 13f;
        const float Tick = 1f / 240f;
        static readonly float[] s_speed = new float[(int)(Seconds / Tick) + 2], s_gone = new float[s_speed.Length];

        // speeding up and braking as the game does it, so that a stop is a real stop
        static Reel()
        {
            float speed = 0f, gone = 0f;
            for (int i = 0; i < s_speed.Length; i++)
            {
                float t = i * Tick, want = t < 0.8f ? 0f : t < 2.4f ? 1.5f : t < 4.2f ? 6.2f : t < 4.37f ? 16f : t < 5.07f ? 12f : t < 6.4f ? 6.2f : 0f;
                if (t is >= 4.2f and < 5.07f) speed = want;
                else if (speed > want) speed = MathF.Max(want, speed - 4f * MathF.Max(speed, 1.905f) * Tick);
                else speed = MathF.Min(want, speed + 30f * Tick);
                (s_speed[i], s_gone[i]) = (speed, gone);
                gone += speed * Tick;
            }
        }

        static float Speed(float t) => s_speed[(int)(Math.Clamp(t, 0f, Seconds) / Tick)];
        public static float Gone(float t) { float at = Math.Clamp(t, 0f, Seconds) / Tick; int i = (int)at; return s_gone[i] + (s_gone[i + 1] - s_gone[i]) * (at - i); }

        public static State At(float t, Vector3 home)
        {
            var s = new State { At = home - Vector3.UnitZ * Gone(t), Is = Is.Grounded, Yaw = 180f, Health = 1f, RunSpeed = 6.2f, SprintSpeed = 9.5f, Main = Held.Blade, Velocity = new(0f, 0f, -Speed(t)) };
            static Doing Hand(Act act, float t, float windup, float active, float recovery, bool both = false) => t < windup ? new() { Act = act, Phase = Phase.Windup, T = t / windup, BothHands = both }
                : t < windup + active ? new() { Act = act, Phase = Phase.Active, T = (t - windup) / active, BothHands = both } : new() { Act = act, Phase = Phase.Recovery, T = MathF.Min((t - windup - active) / recovery, 1f), BothHands = both };
            if (t is >= 4.2f and < 4.37f) s.Is |= Is.Dashing;
            if (t is >= 4.37f and < 5.07f) { float a = t - 4.37f; (s.Is, s.Trick, s.TrickAge, s.Velocity.Y, s.At.Y) = (0, Trick.DashJump, a, 6.3f - 18f * a, MathF.Max(0f, 6.3f * a - 9f * a * a)); }
            if (t is >= 5.07f and < 5.77f) (s.Trick, s.TrickAge) = (Trick.Roll, t - 5.07f);
            if (t is >= 7.4f and < 8.9f) s.MainHand = Hand(Act.Swing, (t - 7.4f) % 0.5f, 0.2f, 0.07f, 0.23f);
            if (t is >= 9.4f and < 10.9f) { s.Main = Held.Rifle; s.Is |= Is.Aiming; s.Pitch = -12f * MathF.Sin((t - 9.4f) * 4f); if (t > 9.9f) s.MainHand = Hand(Act.Fire, t % 0.12f, 0f, 0.05f, 0.07f, true); }
            if (t >= 10.9f) { s.Main = Held.Bow; float b = (t - 11.5f) % 1.1f; if (t is > 11.5f and < 12.6f) s.MainHand = Hand(Act.BowDraw, b, 0.7f, 0.1f, 0.3f, true); }
            return s;
        }
    }

    static int Measure(Renderer renderer, People people, Way way, Func<float, Eye> camera, Action<float, float> step, string file, float seconds, int rest)
    {
        Thread.Sleep(rest * 1000);
        var frames = new List<double>(200000);
        double moving = 0, drawing = 0, card = 0; int timed = 0;
        long begin = Stopwatch.GetTimestamp(), before = begin;
        GC.Collect();
        int cleaned = GC.CollectionCount(0);
        while (true)
        {
            float t = (float)Stopwatch.GetElapsedTime(begin).TotalSeconds;
            if (t > seconds + 3f) break;
            var ready = renderer.Ready();
            long start = Stopwatch.GetTimestamp();
            step(t, (float)Stopwatch.GetElapsedTime(before, start).TotalSeconds);
            long stood = Stopwatch.GetTimestamp();
            renderer.Draw(camera(t), way);
            if (t > 3f)
            {
                frames.Add(Stopwatch.GetElapsedTime(before, start).TotalSeconds);
                (moving, drawing) = (moving + Stopwatch.GetElapsedTime(start, stood).TotalSeconds, drawing + Stopwatch.GetElapsedTime(stood).TotalSeconds);
                if (ready is { } k) { card += k.Gpu; timed++; }
            }
            before = start;
        }
        renderer.Finish();
        frames.Sort();
        int n = Math.Max(frames.Count, 1);
        string row = $"{people.Count},{people.Near.Count},{n / frames.Sum():0},{Street.Slowest(frames):0},{n / moving:0},{n / drawing:0},{1000 * timed / Math.Max(card, 1e-9):0},{GC.CollectionCount(0) - cleaned}";
        if (!File.Exists(file)) File.WriteAllText(file, "people,near,fps,fps_1pct_low,moving_people_alone_fps,processor_drawing_fps,card_fps,memory_cleaned\n");
        File.AppendAllText(file, row + "\n");
        Console.WriteLine("people,near,fps,fps_1pct_low,moving_people_alone_fps,processor_drawing_fps,card_fps,memory_cleaned\n" + row);
        return 0;
    }

    /// <summary>Standing, walking and running round a small circle, and what else it knows to do.</summary>
    static string[]? Asked;
    static Beast.State Herd(Beast beast, int i, Vector3 home, float t)
    {
        float own = t + i * 0.77f, turn = own % 12f, speed = turn < 4f ? 0f : turn < 8f ? 0.9f : 3.2f;
        // the way so far, so that it never jumps
        float gone = MathF.Floor(own / 12f) * (4f * 0.9f + 4f * 3.2f) + (turn < 4f ? 0f : turn < 8f ? (turn - 4f) * 0.9f : 3.6f + (turn - 8f) * 3.2f), a = gone / 1.2f;
        if (Asked != null) { var one = Asked[i % Asked.Length]; return new() { At = home, Yaw = 215f, Speed = one == "walk" ? 1.5f : one == "run" ? 3.6f : 0f, Doing = beast.Find(one) }; }
        string[] more = ["eat", "lie", "fright"];
        return new() { At = home + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * 1.2f, Yaw = MathF.Atan2(-MathF.Sin(a), MathF.Cos(a)) * 180f / MathF.PI, Speed = speed, Doing = turn > 1.5f ? beast.Find(more[i / 2 % 3]) : -1 };
    }

    /// <summary>What number <paramref name="i"/> is doing: those who walk go round a small circle, or stay on the spot of a moving floor.</summary>
    static State Now(string doing, int i, Vector3 home, float t, bool spot)
    {
        var s = new State { At = home, Is = Is.Grounded, Yaw = 180f, Health = 1f, RunSpeed = 6.2f, SprintSpeed = 9.5f, Main = Held.Blade };
        float own = t + i * 0.37f, speed = 0f;
        static Doing Hand(Act act, float t, float windup, float active, float recovery, bool both = false) => t < windup ? new() { Act = act, Phase = Phase.Windup, T = t / windup, BothHands = both }
            : t < windup + active ? new() { Act = act, Phase = Phase.Active, T = (t - windup) / active, BothHands = both } : t < windup + active + recovery ? new() { Act = act, Phase = Phase.Recovery, T = (t - windup - active) / recovery, BothHands = both } : default;
        switch (doing)
        {
            case "run": speed = 6.2f; break;
            case "walk": speed = 1.5f; break;
            case "sprint": speed = 9.5f; break;
            case "back": speed = -4f; break;
            case "slide": speed = 8f; if (own % 2f < 0.8f) s.Is |= Is.Sliding; break;
            case "sword": if (own % 3f < 2f) s.MainHand = Hand(Act.Swing, own % 0.5f, 0.2f, 0.07f, 0.23f); break;
            case "great": s.Main = Held.GreatBlade; speed = 3f; if (own % 3f < 2f) s.MainHand = Hand(Act.Swing, own % 0.5f, 0.2f, 0.07f, 0.23f, true); break;
            case "aim": (s.Main, s.Pitch) = (Held.Rifle, 20f * MathF.Sin(own)); s.Is |= Is.Aiming; break;
            case "prize": (s.Main, s.Prize) = (Held.Rifle, true); s.Is |= Is.Aiming; break;
            case "pistol": s.Main = Held.Pistol; s.Is |= Is.Aiming; break;
            case "shoot": s.Main = Held.Rifle; s.Is |= Is.Aiming; speed = 3f; s.MainHand = Hand(Act.Fire, own % 0.12f, 0f, 0.05f, 0.07f, true); break;
            case "bow": s.Main = Held.Bow; s.MainHand = Hand(Act.BowDraw, own % 1.4f, 0.6f, 0.1f, 0.3f, true); break;
            case "staff": s.Main = Held.Staff; speed = 1.5f; if (own % 3f < 1f) s.MainHand = Hand(Act.Cast, own % 3f, 0.5f, 0.2f, 0.3f); break;
            case "jump": speed = 6.2f; float air = own % 1.4f; if (air < 0.75f) { s.Is = 0; s.Velocity.Y = 6.8f - 18f * air; s.At.Y = MathF.Max(0f, 6.8f * air - 9f * air * air); } break;
            case "death": if (own % 6f > 2f) { s.Is |= Is.Dead; (s.Health, s.Hits) = (0f, 1); } break;
        }
        if (speed == 0f) return s;
        if (spot) { s.Velocity += Vector3.UnitZ * -speed; return s; }
        const float Round = 4f;
        float a = own * speed / Round;
        s.At += new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * Round;
        s.Velocity += new Vector3(-MathF.Sin(a), 0f, MathF.Cos(a)) * speed;
        s.Yaw = MathF.Atan2(s.Velocity.X, s.Velocity.Z) * 180f / MathF.PI + (speed < 0f ? 180f : 0f);
        return s;
    }
}

sealed partial class Scene
{
    /// <summary>Nothing but a grey floor, with a line at each metre ahead when asked for, and a wall so far to the right.</summary>
    public static Scene Floor(string packs, float wide, int lines = 0, float wall = 0f)
    {
        var s = new Scene(packs) { SunMap = 2048, ShadowLevels = 2, ShadowLift = 2, Split = 20, ShadowFar = 120 };
        s.Place(s.Add(Box(new(wide, 0.2f, wide))), s.Material(Plain, Srgb(0.42f, 0.42f, 0.42f), None, None, 0.1f, None), Pose.Still with { At = new(0, -0.1f, 0) }, None, 0);
        if (lines > 0)
        {
            var line = s.Add(Box(new(60f, 0.004f, 0.025f)));
            uint dark = s.Material(Plain, Srgb(0.3f, 0.3f, 0.31f), None, None, 0.1f, None);
            for (int m = -lines; m < 20; m++) s.Place(line, dark, Pose.Still with { At = new(0, 0, m) }, None, 0);
        }
        if (wall > 0f) s.Place(s.Add(Box(new(0.2f, 6f, 160f))), s.Material(Plain, Srgb(0.36f, 0.36f, 0.37f), None, None, 0.1f, None), Pose.Still with { At = new(wall + 0.1f, 3f, 0f) }, None, 0);
        s.Skinned = s.Vertices.Count;
        (s.Still, s.StillGroups) = (s.Objects.Count, s.Groups.Count);
        return s;
    }
}
