using System.Globalization;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Game;
using Sapien.Loot;
using Sapien.Motion;
using Sapien.Net;
using Sapien.Player;
using Sapien.World;

namespace Sapien.Engine;

/// <summary>
/// Every movement of a person with a rifle, one after the other, seen from close by at normal speed. Keys are pressed and the game's own movement
/// rules carry them out, so starts, stops, jumps and falls are the real ones.
/// <c>Sapien moves OUT -data DATA [-race redorc_m,redorc_f] [-only run,stop] [-fps 30] [-moments 0.5,1] [-turn 40] [-back 4.2] [-fov 48] [-look 0] [-above 0] [-street 30,-9] [-wear gear/paladin/torso]</c>
/// With <c>-street</c> it happens in the slice's high street, running up it from there (not the wall run, which needs its wall).
/// Pictures are NAME_0000.png; <c>-list</c> says the names.
/// </summary>
sealed class MoveFilm(Gpu gpu, string data, Action<string, byte[]> save)
{
    /// <summary>One tick of a movement: the keys, and what the server would do to him.</summary>
    sealed class Now
    {
        public float T;
        public PlayerInput Keys;
        public MotorState Motor = MotorState.Initial;
        public Vector3 At;
        public BodyNews News;
        public Vector3 HitFrom;
        public float Reload;
        public int Tick;
        /// <summary>True on the tick that <paramref name="t"/> falls into.</summary>
        public bool On(float t) => T >= t - 1e-4f && T < t + 1 / 60f - 1e-4f;
        public bool In(float a, float b) => T >= a && T < b;
        public void Go(float x, float z) => Keys.SetMove(new(x, z));
        public void Hold(uint key) => Keys.Held |= key;
        public void Shoot(float a, float b) { if (In(a, b) && Tick % 6 == 0) News.Rounds++; if (In(a, b)) Hold(Buttons.Fire); }
        public void Blow(Vector3 from, int harm) { News.Health = Math.Max(0, News.Health - harm); HitFrom = from; }
    }

    /// <param name="Turn">Where the camera stands about him: 0 behind, 90 on his right, 180 before him.</param>
    sealed record Part(string Name, float Seconds, Action<Now> Do, float Turn = 60f, float Back = 4.4f, float High = 0f, bool Wall = false);

    const float WallAt = 25f;
    static void Look(Now n, float yaw, float pitch = 0f) { n.Keys.SetYaw(yaw); n.Keys.SetPitch(pitch); }
    static readonly Vector3 Ahead = Vector3.UnitZ, Right = Vector3.UnitX;

    static readonly Part[] s_parts =
    [
        new("stand", 5f, n => { }, 150f, 3.4f),
        new("aim", 4f, n => { n.Hold(Buttons.Aim); Look(n, 0f, n.T < 1f ? 0f : 40f * MathF.Sin((n.T - 1f) * 2.1f)); }, 110f, 3.4f),
        new("walk", 3.4f, n => { if (n.T > 0.4f) n.Go(0f, 0.36f); }, 75f, 3.8f),
        new("run", 4f, n => { if (n.In(0.5f, 2.9f)) n.Go(0f, 1f); }, 75f),
        new("sprint", 4f, n => { if (n.In(0.4f, 2.8f)) { n.Go(0f, 1f); n.Hold(Buttons.Sprint); } }, 75f, 5f),
        new("runback", 3.4f, n => { if (n.In(0.4f, 2.4f)) n.Go(0f, 1f); }, 0f),
        new("starts", 4.4f, n => { float t = n.T % 1.1f; if (t is > 0.3f and < 0.75f) n.Go(0f, 1f); }, 75f),
        new("strafe", 5f, n => { if (n.In(0.4f, 1.7f)) n.Go(1f, 0f); else if (n.In(1.7f, 3.2f)) n.Go(-1f, 0f); else if (n.In(3.2f, 4.2f)) n.Go(1f, 1f); }, 165f, 5f),
        new("back", 3f, n => { if (n.In(0.4f, 2.2f)) n.Go(0f, -1f); }, 75f),
        new("aimwalk", 5f, n => { n.Hold(Buttons.Aim); if (n.In(0.4f, 1.6f)) n.Go(0f, 1f); else if (n.In(1.6f, 2.8f)) n.Go(1f, 0f); else if (n.In(2.8f, 4f)) n.Go(0f, -1f); n.Shoot(1f, 3.6f); }, 120f),
        new("turn", 5.4f, n => Look(n, n.T < 0.6f ? 0f : n.T < 1.6f ? 90f : n.T < 2.6f ? 0f : n.T < 3.4f ? 180f : 180f + 70f * (n.T - 3.4f)), 150f, 3.8f),
        new("corners", 4.4f, n => { n.Go(0f, 1f); Look(n, n.T < 1f ? 0f : n.T < 1.9f ? 90f : n.T < 2.8f ? 0f : -120f); }, 75f, 6f),
        new("jump", 1.8f, n => { if (n.On(0.4f)) n.Keys.Jump.Set(); }, 110f),
        new("runjump", 3f, n => { n.Go(0f, 1f); if (n.On(1f)) n.Keys.Jump.Set(); }, 75f, 5f),
        new("triple", 3.6f, n => { n.Go(0f, 1f); if (n.On(0.9f) || n.On(1.4f) || n.On(1.85f)) n.Keys.Jump.Set(); }, 75f, 6f),
        new("fall2", 1.9f, n => { }, 110f, 4.4f, 2f),
        new("fall5", 2.6f, n => { }, 110f, 4.4f, 5f),
        new("fall9", 3f, n => { }, 110f, 4.4f, 9f),
        new("fallrun", 3f, n => n.Go(0f, 1f), 75f, 5.5f, 7f),
        new("slide", 3f, n => { n.Go(0f, 1f); if (n.On(0.9f)) (n.Motor.SlideEndTick, n.Motor.SlideWaits) = (n.Tick + 48, true); }, 75f, 5f),
        new("wallrun", 3f, n => { n.Go(0f, 1f); if (n.T < 0.55f) n.Hold(Buttons.Sprint); if (n.On(0.5f)) n.Keys.Jump.Set(); if (n.In(0.4f, 0.8f)) n.Go(0.35f, 1f); if (n.On(1.9f)) n.Keys.Jump.Set(); }, -75f, 5.5f, 0f, true),
        new("fire", 3.4f, n => n.Shoot(0.4f, 1.6f), 130f, 3.4f),
        new("runfire", 4.4f, n => { n.Go(n.T < 2f ? 0f : n.T < 3.2f ? 1f : -1f, n.T < 2f ? 1f : 0f); n.Hold(Buttons.Shooter); Look(n, 0f, 25f * MathF.Sin(n.T * 2.5f)); n.Shoot(0.8f, 4f); }, 120f),
        new("reload", 3.2f, n => n.Reload = Math.Clamp((n.T - 0.4f) / 2.2f, 0f, 1f) % 1f, 140f, 3.2f),
        new("runreload", 3.2f, n => { n.Go(0f, 1f); n.Reload = Math.Clamp((n.T - 0.4f) / 2.2f, 0f, 1f) % 1f; }, 110f),
        new("throw", 2.4f, n => { if (n.On(0.5f)) (n.News.Main, n.News.MainStart) = (SkillIds.FragGrenade, n.Tick); if (n.On(0.95f)) n.News.Main = 0; }, 130f, 3.6f),
        new("runthrow", 2.6f, n => { n.Go(0f, 1f); if (n.On(0.9f)) (n.News.Main, n.News.MainStart) = (SkillIds.FragGrenade, n.Tick); if (n.On(1.3f)) n.News.Main = 0; }, 110f),
        new("hits", 6.4f, n => { if (n.On(0.5f)) n.Blow(Ahead, 5); if (n.On(1.3f)) n.Blow(-Ahead, 5); if (n.On(2.1f)) n.Blow(Right, 5); if (n.On(2.9f)) n.Blow(-Right, 5); if (n.On(3.8f)) n.Blow(Ahead, 30); if (n.On(5.1f)) n.Blow(-Ahead, 30); }, 120f, 3.8f),
        new("runhits", 3.6f, n => { n.Go(0f, 1f); if (n.On(1f)) n.Blow(Ahead, 5); if (n.On(1.8f)) n.Blow(Right, 5); if (n.On(2.5f)) n.Blow(-Right, 30); }, 100f),
        new("stagger", 3f, n => n.News.WideOpen = n.In(0.5f, 2.1f), 120f, 3.8f),
        new("deathfront", 3f, n => { if (n.On(0.5f)) n.Blow(Ahead, 100); }, 110f),
        new("deathback", 3f, n => { if (n.On(0.5f)) n.Blow(-Ahead, 100); }, 110f),
        new("deathside", 3f, n => { if (n.On(0.5f)) n.Blow(Right, 100); }, 160f),
        new("deathrun", 3f, n => { if (n.T < 1f) n.Go(0f, 1f); if (n.On(1f)) n.Blow(Ahead, 100); }, 75f, 5f),
        new("downed", 4.4f, n => n.News.Down = n.In(0.6f, 2.8f), 120f, 3.8f),
        new("blast", 3.4f, n => { if (n.On(0.5f)) { n.Motor.Velocity = new(0f, 7.5f, -8f); n.Motor.Grounded = false; n.Motor.Jumping = true; n.Motor.LastGroundedTick -= 1000; n.Blow(Ahead, 25); } }, 75f, 6f),
    ];

    public int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        float Number(string key, float other) => float.TryParse(Option(key), CultureInfo.InvariantCulture, out float v) ? v : other;
        if (args.Contains("-list")) { foreach (var p in s_parts) Console.WriteLine($"{p.Name} {p.Seconds.ToString(CultureInfo.InvariantCulture)}"); return 0; }
        string packs = Path.Combine(data, "packs");
        string[] races = (Option("-race") ?? "redorc_m,redorc_f").Split(',');
        var only = Option("-only")?.Split(',');
        var spot = Option("-street")?.Split(',').Select(m => float.Parse(m, CultureInfo.InvariantCulture)).ToArray();
        var painted = spot != null ? HighStreet.Look(data, Option("-style")) : null;
        var scene = painted != null ? HighStreet.Open(data, painted) : Scene.Floor(packs, 400f, 80, WallAt);
        if (spot != null)
        {
            using var level = new Level(Path.Combine(data, "levels", HighStreet.Name + ".level"));
            using var ground = new LevelSolids(level);
            ground.LoadAll();
            float floor = ground.Ray(new(spot[0], 3f, spot[1]), -Vector3.UnitY, 10f, out var hit) ? 3f - hit.Far : 0f;
            (_place, _turned) = (Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(spot[0], floor, spot[1]), 90f);
        }
        var people = new People(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), races.Length, races.Length, 60f);
        var models = races.Select(r => people.Race(packs, r, Option("-wear")?.Split(',') ?? [])).ToArray();
        people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.12f, 0.12f, 0.13f), Scene.None, Scene.None, 0.3f, Scene.None), packs);
        for (int i = 0; i < races.Length; i++) people.Dress(i, models[i]);
        var renderer = new Renderer(gpu, scene, 1);
        var way = new Way { Sun = true, Corners = true, Mesh = !args.Contains("-nomesh"), KeepSun = true, Interface = false };
        if (painted != null) { renderer.Show(painted); way = way with { Style = true, HalfCorners = true, Lamps = true }; }
        float fps = Number("-fps", 30f), gap = Number("-gap", 1.7f);
        var moments = Option("-moments")?.Split(',').Select(m => float.Parse(m, CultureInfo.InvariantCulture)).ToArray();
        (_angle, _look, _above) = (Number("-fov", 48f), Number("-look", 0f), Number("-above", 0f));
        foreach (var part in s_parts)
        {
            if (only != null && !only.Contains(part.Name)) continue;
            Film(part, people, models, renderer, way, gap, Number("-turn", part.Turn), Number("-back", part.Back), moments ?? [.. Enumerable.Range(0, (int)(part.Seconds * fps)).Select(i => i / fps)]);
        }
        return 0;
    }

    // where the film's own ground lies in the world, and how far it is turned there
    Matrix4x4 _place = Matrix4x4.Identity;
    float _turned;
    float _angle = 48f, _look, _above;      // for pictures from close by: how wide, how much higher it looks and stands

    void Film(Part part, People people, PersonModel[] models, Renderer renderer, Way way, float gap, float turn, float back, float[] moments)
    {
        const float Dt = 1 / 60f;
        // a second of standing before it begins
        const int Before = 60;
        var solids = new Plain(WallAt);
        var set = MotorSettings.Default;
        var seen = models.Select(_ => new PersonState()).ToArray();
        var n = new Now { At = new(part.Wall ? WallAt - 1f : 0f, part.High, 0f), News = new() { Id = 1, Health = 100, MaxHealth = 100, Weapon = WeaponKind.Rifle }, Tick = 1000 };
        for (int i = 0; i < models.Length; i++) people.Dress(i, models[i]);
        people.Settle();
        var (old, oldAt, oldYaw) = (n.News, n.At, 0f);
        var eye = new Vector3(n.At.X, 1.2f + part.High, 0f);
        int next = 0;
        // four pictures a tick at most: the pose is made 120 times a second, as on a fast screen
        for (int step = -Before * 2; next < moments.Length; step++)
        {
            float t = step * Dt / 2f;
            if ((step & 1) == 0)
            {
                (old, oldAt, oldYaw) = (n.News, n.At, n.Motor.FacingYaw);
                n.T = t;
                n.Keys = default;
                n.Hold(Buttons.Shooter);
                n.Tick++;
                bool falls = part.High > 0f;
                if (t >= 0f) part.Do(n);
                if (n.News.Health <= 0) n.Keys.SetMove(default);
                if (t >= 0f || !falls) MotorSimulation.Step(ref n.Motor, ref n.At, n.Keys, set, n.Tick, Dt, solids);
                ref var b = ref n.News;
                (b.Feet, b.Velocity, b.Yaw, b.Pitch, b.Grounded, b.OnWall, b.Sliding, b.Dashing, b.Aiming, b.Jumps) = (n.At, n.Motor.Velocity, n.Motor.FacingYaw, n.Motor.ViewPitch, n.Motor.Grounded, n.Motor.OnWall, n.Motor.IsSliding(n.Tick), n.Motor.IsDashing(n.Tick), n.Motor.Aiming, (byte)n.Motor.JumpsUsed);
                b.Wall = new(n.Motor.WallNormal.X, 0f, n.Motor.WallNormal.Y);
            }
            float share = (step & 1) == 0 ? 0.5f : 1f;
            var news = n.News;
            news.Feet = Vector3.Lerp(oldAt, n.At, share);
            news.Velocity = Vector3.Lerp(old.Velocity, news.Velocity, share);
            news.Yaw = oldYaw + MathF.IEEERemainder(news.Yaw - oldYaw, 360f) * share;
            // the camera stays beside him and follows up and down more slowly
            eye = new(news.Feet.X, eye.Y + (news.Feet.Y + 1.15f - eye.Y) * 0.12f, news.Feet.Z);
            float a = turn * Maths.ToRadians;
            var dir = new Vector3(MathF.Sin(a), 0f, -MathF.Cos(a));
            var from = eye + dir * (back + gap * 0.4f) + Vector3.UnitY * 0.45f;
            // side by side across the picture
            var across = part.Wall ? Vector3.UnitZ * 1.2f : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, dir));
            for (int i = 0; i < models.Length; i++)
            {
                var s = seen[i].Of(news, n.Tick - 1 + share, set);
                (s.HitFrom, s.Reload) = (n.HitFrom, n.Reload);
                s.At = Vector3.Transform(s.At + across * ((i - (models.Length - 1) / 2f) * gap), _place);
                (s.Velocity, s.HitFrom, s.Wall) = (Vector3.TransformNormal(s.Velocity, _place), Vector3.TransformNormal(s.HitFrom, _place), Vector3.TransformNormal(s.Wall, _place));
                s.Yaw += _turned;
                people.Show(i, s);
            }
            people.Update(Vector3.Transform(from, _place), Dt / 2f);
            if (t < moments[next] - 1e-4f) continue;
            var view = Renderer.Camera(Vector3.Transform(from + Vector3.UnitY * _above, _place), Vector3.TransformNormal(Vector3.Normalize(eye - Vector3.UnitY * (0.12f - _look) - from - Vector3.UnitY * _above), _place), _angle, 0.1f, 0f);
            renderer.Cut();
            for (int k = 0; k < 2; k++) renderer.Draw(view, way);
            renderer.Finish();
            save($"{part.Name}_{next:0000}.png", renderer.Read());
            next++;
        }
    }

    /// <summary>Flat ground, and a wall to the right if there is one.</summary>
    sealed class Plain(float wall) : ISolids
    {
        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit)
        {
            hit = new() { Far = far };
            bool any = Meet(MathF.Min(a.Y, b.Y) - radius, -way.Y, Vector3.UnitY, a, radius, ref hit);
            return Meet(wall - a.X - radius, way.X, -Vector3.UnitX, a, radius, ref hit) | any;
        }
        static bool Meet(float gap, float into, Vector3 normal, Vector3 from, float radius, ref Touch hit)
        {
            if (into <= 1e-6f || gap < -radius) return false;
            float far = MathF.Max(0f, gap / into);
            if (far > hit.Far) return false;
            hit = new() { Far = far, Normal = normal, Point = from - normal * (gap + radius) };
            return true;
        }
        public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => Cast(from, from, 0f, way, far, out hit);
        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into)
        {
            int n = 0;
            float low = radius - MathF.Min(a.Y, b.Y), side = a.X + radius - wall;
            if (low > 0f) into[n++] = new() { Way = Vector3.UnitY, Depth = low };
            if (side > 0f && n < into.Length) into[n++] = new() { Way = -Vector3.UnitX, Depth = side };
            return n;
        }
        public bool Ready(Vector3 at, float around) => true;
    }
}
