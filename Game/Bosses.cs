using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// The eight at the gates. Their bodies (Content/models/people/gate1 ... gate8, made by tools/models/bosses.py) stand on the same named bones as the rider's and are moved from here rather than by clips, because a blow is
/// called four seconds ahead and has to be read off them all that time: they wind up, hold it trembling, strike in the last third of a second, and need a moment after.
/// </summary>
sealed class Bosses
{
    /// <summary>What a fight tells whoever is in it. Until: seconds to the blow, below zero while it is being stood up to.</summary>
    public readonly record struct Moment(Blow Next, float Until, float Health, bool Hurt)
    {
        public static readonly Moment Peace = new(Blow.Ease, 99, 1, false);
        public static Moment Of(Fight f, bool hurt) => new(f.Next, f.Until, f.FoeHealth / f.Foe.Health, hurt);
    }
    const float Falls = 1.1f, Strike = 0.35f, After = 0.75f;
    /// <summary>How much bigger than they were made, and how they get about.</summary>
    static readonly Dictionary<string, (float Size, string[] Bodies, int Tier)> s_all = new()
    {
        ["gate1"] = (1.38f, ["gate1"], -1), ["gate2"] = (1.24f, ["gate2"], 6), ["gate3"] = (1.42f, ["gate3"], -1), ["gate4"] = (1.36f, ["gate4"], -1), ["gate5"] = (1.45f, ["gate5"], -1), ["gate6"] = (1.62f, ["gate6"], -1), ["gate7"] = (1.18f, ["gate7a", "gate7b", "gate7c"], 0), ["gate8"] = (1.75f, ["gate8"], -1),
        // and those of the wild who go on two legs (tools/models/monsters.py): no bosses, but they call their blows the same way
        ["lesser_demon"] = (1.40f, ["lesser_demon"], -1), ["greater_demon"] = (1.65f, ["greater_demon"], -1), ["moss_giant"] = (1.75f, ["moss_giant"], -1), ["ice_giant"] = (1.75f, ["ice_giant"], -1), ["ankou"] = (1.10f, ["ankou"], -1),
    };
    sealed class One { public required string Id; public required Puppet[] Bodies; public float Size; public int Tier; public Bicycle? Bike; public float Turn, Wheel, Hurt, Rage, Since = 9, Until = 99, Tilt, Spin; public Blow Was; public bool Angry; }
    readonly Dictionary<string, One> _all = []; readonly Dictionary<string, One> _here = [];
    /// <summary>Bodies one of them needs at most.</summary>
    public const int Most = 3;

    public Bosses(Dresser dresser)
    {
        foreach (var (id, (size, bodies, tier)) in s_all) if (bodies.All(Dresser.Has))
            _all[id] = new() { Id = id, Size = size, Tier = tier, Bodies = [.. bodies.Select(b => new Puppet(dresser.Wearing(b)))] };
    }
    /// <summary>Their bikes, once every body in the scene has been read.</summary>
    public void Bikes(Scene scene) { foreach (var o in _all.Values) if (o.Tier >= 0) o.Bike = new(scene, o.Bodies.Length); }
    public bool Has(string id) => _all.ContainsKey(id);
    public int Bodies(string id) => _all[id].Bodies.Length;
    public static bool Rides(string id) => s_all[id].Tier >= 0;
    public static float Tall(string id) => s_all.TryGetValue(id, out var a) ? a.Size * (id == "gate7" ? 1.45f : id == "gate8" ? 1.95f : 1.72f) : 0;
    public PersonModel Model(string id, int body) => _all[id].Bodies[body].Model;
    /// <summary>Bikes of whoever wasn't seen in the last picture go.</summary>
    public void Begin() { foreach (var o in _all.Values) if (o.Bike != null && !_here.ContainsKey(o.Id)) o.Bike.Hide(); _here.Clear(); }

    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static Quaternion X(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, a); static Quaternion Y(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, a); static Quaternion Z(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, a);

    /// <summary>Where the weapon's hand and the other one are, from their shoulders in heights of the body; x is away from the middle for the first and along the same way for the second.</summary>
    readonly record struct Key(Vector3 Hand, Vector3 Aim, Vector3 Other, float Twist, float Back, float Bow, float Low);
    static readonly Key s_ready = new(new(0.05f, -0.16f, 0.17f), new(0.12f, 0.9f, 0.30f), new(-0.02f, -0.20f, 0.14f), 0.10f, 0, 0.03f, 0.02f), s_carry = new(new(0.05f, -0.15f, 0.12f), new(0.30f, 0.8f, -0.45f), new(-0.03f, -0.28f, 0.05f), 0, 0, 0, 0);
    static (Key Up, Key Down) Keys(Blow b) => b switch
    {
        // over its own right shoulder, and down on that side
        Blow.SweepLeft => (new(new(0.17f, 0.14f, -0.11f), new(0.65f, 0.55f, -0.5f), new(0.02f, -0.06f, 0.23f), 0.65f, -0.10f, 0, 0.03f), new(new(0.10f, -0.23f, 0.24f), new(0.30f, -0.35f, 0.9f), new(-0.12f, -0.14f, -0.02f), -0.25f, 0.28f, 0.16f, 0.08f)),
        Blow.SweepRight => (new(new(-0.20f, 0.10f, 0.13f), new(-0.75f, 0.60f, -0.25f), new(-0.10f, -0.05f, 0.10f), -0.70f, -0.06f, 0, 0.03f), new(new(-0.10f, -0.22f, 0.25f), new(-0.45f, -0.35f, 0.85f), new(-0.10f, -0.12f, -0.04f), 0.05f, 0.28f, 0.16f, 0.08f)),
        // both hands high over the head, straight down
        Blow.Ease => (new(new(-0.03f, 0.27f, 0), new(0, 0.55f, -0.85f), new(0.07f, 0.24f, 0.02f), 0, -0.24f, -0.05f, 0), new(new(-0.06f, -0.22f, 0.28f), new(0, -0.22f, 0.97f), new(0.07f, -0.23f, 0.24f), 0, 0.42f, 0.30f, 0.11f)),
        // arms wide, then round whoever it is
        Blow.Break => (new(new(0.21f, 0.07f, 0.10f), new(0.6f, 0.75f, 0.1f), new(-0.21f, 0.07f, 0.10f), 0, -0.12f, 0.05f, 0.05f), new(new(-0.03f, -0.03f, 0.30f), new(-0.5f, 0.8f, 0.2f), new(0.03f, -0.05f, 0.30f), 0, 0.14f, 0.16f, 0.04f)),
        // the weapon held crosswise and pushed against
        Blow.Brace => (new(new(0.02f, -0.05f, 0.10f), new(-0.85f, 0.5f, 0.1f), new(-0.02f, -0.02f, 0.12f), 0.20f, -0.10f, 0.05f, 0.09f), new(new(0.03f, -0.02f, 0.29f), new(-0.90f, 0.40f, 0.05f), new(-0.03f, 0, 0.29f), 0, 0.10f, 0.30f, 0.08f)),
        // lifted as if it weighed a house, then leaned on
        Blow.Grind => (new(new(0.06f, 0.29f, 0.03f), new(-0.8f, 0.6f, 0), new(-0.06f, 0.29f, 0.03f), 0, -0.16f, -0.03f, 0.03f), new(new(0.01f, -0.12f, 0.25f), new(-0.85f, 0.15f, 0.3f), new(-0.01f, -0.12f, 0.25f), 0, 0.30f, 0.28f, 0.13f)),
        // round and round over the head
        Blow.Spin => (new(new(0.03f, 0.28f, 0.05f), new(1, 0.1f, 0), new(-0.19f, -0.05f, 0.08f), 0, -0.10f, 0, 0.02f), new(new(0.15f, 0.02f, 0.18f), new(1, 0, 0.3f), new(-0.21f, 0.02f, 0.02f), 0, 0.05f, 0.08f, 0.05f)),
        // a deep breath, and out with it
        _ => (new(new(0.17f, 0.18f, -0.06f), new(0.3f, 0.8f, -0.5f), new(-0.17f, 0.18f, -0.06f), 0, -0.30f, -0.05f, 0), new(new(0.05f, 0.02f, 0.31f), new(0.2f, 0.9f, 0.3f), new(-0.05f, 0.02f, 0.31f), 0, 0.22f, 0.25f, 0.06f)),
    };
    static Key Mix(in Key a, in Key b, float t) => new(Vector3.Lerp(a.Hand, b.Hand, t), Vector3.Normalize(Vector3.Lerp(a.Aim, b.Aim, t)), Vector3.Lerp(a.Other, b.Other, t), float.Lerp(a.Twist, b.Twist, t), float.Lerp(a.Back, b.Back, t), float.Lerp(a.Bow, b.Bow, t), float.Lerp(a.Low, b.Low, t));

    /// <summary>What arms and back do at this moment, and how much of it is a blow (0 to 1).</summary>
    static (Key Key, float Busy) Does(One o, in Moment m, float time, bool fights)
    {
        var rest = fights ? s_ready : s_carry;
        if (m.Until < Fight.Warned)
        {
            var (up, down) = Keys(m.Next); float winds = Ease((Fight.Warned - m.Until) / 1.1f), hits = MathF.Pow(Math.Clamp((Strike - m.Until) / Strike, 0, 1), 2), late = Math.Clamp((Fight.Warned - m.Until) / Fight.Warned, 0, 1);
            var k = Mix(Mix(rest, up, winds), down, hits);
            // it can hardly wait: the longer the more
            if (hits <= 0) k = k with { Hand = k.Hand + new Vector3(MathF.Sin(time * 31), MathF.Sin(time * 37), 0) * 0.0045f * late * late, Back = k.Back - 0.06f * late, Low = k.Low + 0.02f * late };
            if (m.Next == Blow.Spin) k = k with { Aim = new Vector3(MathF.Sin(o.Spin), 0.12f, MathF.Cos(o.Spin)) };
            // stood up to for as long as it takes: it leans in, again and again
            if (m.Until < 0 && Fight.Test(m.Next) != null) { float push = 0.5f + 0.5f * MathF.Sin(time * 5.5f); k = k with { Bow = k.Bow + 0.09f * push, Hand = k.Hand + new Vector3(0, 0, 0.03f * push), Other = k.Other + new Vector3(0, 0, 0.03f * push) }; }
            return (k, winds);
        }
        if (o.Since < After) { var (_, down) = Keys(o.Was); float back = Ease((o.Since - 0.12f) / (After - 0.12f)); return (Mix(down, rest, back), 1 - back); }
        // shaking the weapon at the sky when half of it is gone, and now and then from there on
        if (o.Rage > 0) { float up = Ease(MathF.Min(o.Rage, 1.8f - o.Rage) * 4); return (Mix(rest, new(new(0.12f, 0.26f + 0.03f * MathF.Sin(time * 17), 0.03f), new(0.25f, 0.95f, 0.1f), new(-0.15f, 0.20f + 0.03f * MathF.Sin(time * 17 + 1), 0.05f), 0, -0.26f, 0, 0.02f), up), up); }
        return (rest, 0);
    }

    static Puppet.Pose Arms(Puppet who, Puppet.Pose p, in Key k, float all, float side, bool holds, bool behind)
    {
        // a rider in front strikes over the shoulder: the same blow, turned round
        float turned = behind ? 1.15f : 0; Vector3 T(Vector3 v) => behind ? new(-v.X * 0.6f, v.Y + 0.05f, -v.Z) : v;
        var (a, b) = who.Shoulders(p); p.Twist = (k.Twist * (behind ? 0.4f : 1) + turned) * all; p.Back += k.Back * (behind ? -0.3f : 1) * all; p.Bow += (behind ? -0.25f : k.Bow) * all; p.Hips.Y -= holds ? 0 : k.Low * who.Tall * all; p.Nod -= (behind ? -0.1f : 0.75f * (k.Back + k.Bow)) * all;
        if (behind) (a, b) = who.Shoulders(p);
        p.HandL = Vector3.Lerp(p.HandL, a + T(k.Hand) * who.Tall, all); p.AimL = Vector3.Normalize(T(k.Aim)); if (!holds) p.HandR = Vector3.Lerp(p.HandR, b + T(k.Other) * who.Tall, all); p.Elbow = Vector3.Lerp(p.Elbow, new(0.85f, -0.45f, -0.4f), all * 0.8f);
        return p;
    }

    /// <summary>One of them as they are now.</summary>
    /// <param name="show">Takes each body's rows, turned and sized, for the place in the world.</param>
    public delegate void Show(int body, Puppet who, ReadOnlySpan<Rows> rows);
    /// <param name="yaw">Radians it looks; <paramref name="heading"/>: radians it moves.</param>
    public void Put(string id, Vector3 at, float yaw, float heading, float speed, float slope, in Moment m, float fallen, float time, float dt, Show show)
    {
        var o = _all[id]; _here[id] = o; bool fights = m.Until < 90;
        // a blow has landed when the next one is suddenly far away
        if (m.Until > o.Until + 1 && o.Until < 1) o.Since = 0; else o.Since += dt; if (m.Until <= Fight.Warned) o.Was = m.Next; o.Until = m.Until;
        if (m.Health < 0.5f && !o.Angry && fights) (o.Angry, o.Rage) = (true, 1.8f); if (!fights || m.Health > 0.9f) o.Angry = false; o.Rage = MathF.Max(0, o.Rage - dt); o.Hurt += ((m.Hurt ? 1 : 0) - o.Hurt) * MathF.Min(1, dt * (m.Hurt ? 25 : 6)); o.Spin += dt * (m.Next == Blow.Spin && m.Until < Fight.Warned ? 13 : 2);
        float wild = o.Angry ? 1.35f : 1; float away = MathF.Cos(yaw - heading); var (key, busy) = Does(o, m, time, fights); if (fallen >= 0) (key, busy) = (s_carry, 0);
        float drop = fallen >= 0 ? MathF.Min(1, fallen / Falls) : 0; drop *= drop;
        if (o.Id == "gate8") { Wind(o, at, key, busy, speed, wild, time, dt, drop, show); return; }
        if (o.Bike is { } bike)
        {
            // riders keep their way and strike back over the shoulder
            float roll = speed * dt / (0.31f * o.Size); o.Wheel = (o.Wheel + roll) % MathF.Tau; o.Turn = (o.Turn + (speed > 0.3f ? MathF.Max(roll * 0.42f, 5 * dt) : 0) * wild) % MathF.Tau; o.Tilt += (0.05f * MathF.Sin(o.Turn) * (speed > 0.3f ? 1 : 0) - o.Tilt) * MathF.Min(1, dt * 8);
            var stands = X(-slope) * Z(o.Tilt + 1.42f * drop); var facing = Y(heading) * stands; Vector3 A(Vector3 v) => Vector3.Transform(v, facing) * o.Size; bike.Put(new(A(Vector3.UnitX), A(Vector3.UnitY), A(Vector3.UnitZ), at + Vector3.UnitY * 0.05f * drop), o.Turn, o.Wheel, o.Tier, o.Tier, o.Tier);
            for (int i = 0; i < o.Bodies.Length; i++)
            {
                var who = o.Bodies[i]; var p = Bicycle.Sit(who, o.Turn, 0.1f, time + i, false); p.Back -= 0.10f; p.Bow -= 0.12f; p.Nod *= 0.75f; if (speed <= 0.3f) p.Roll = 0;
                // of three brothers only the last can reach; the others wave what they have
                var k = i == 0 ? key : key with { Hand = new(0.10f, 0.20f + 0.05f * MathF.Sin(time * 9 + i * 2), 0.06f), Aim = Vector3.Normalize(new Vector3(0.3f, 1, 0.3f * MathF.Sin(time * 9 + i * 2))) }; float all = i == 0 ? MathF.Max(busy, 0.0f) : busy * 0.95f;
                if (fallen < 0) p = Arms(who, p, k, all, 1, true, i == 0); if (all < 0.4f) p.AimL = new(0.45f, 0.9f, 0.1f);
                p.Back -= 0.3f * o.Hurt; p.Nod += 0.35f * o.Hurt; p.Hips.Z += Bicycle.Step * i; p.HandL.Z += Bicycle.Step * i; p.HandR.Z += Bicycle.Step * i; p.FootL.Z += Bicycle.Step * i; p.FootR.Z += Bicycle.Step * i;
                Lay(o, i, p, stands, default, show);
            }
            return;
        }
        // on foot: ahead of the rider, and backwards from the moment a blow is called
        o.Turn += speed * dt / (o.Size * 0.78f * o.Bodies[0].Tall) * MathF.PI * (away >= 0 ? 1 : -1); float stride = Math.Clamp(speed / (4.2f * o.Size), 0, 0.9f); if (speed > 0.1f) stride = MathF.Max(stride, 0.28f);
        var body = o.Bodies[0]; var pose = body.Walk(o.Turn, stride, time); float arms = fallen >= 0 ? 0 : fights ? 1 : 0.75f; if (speed <= 0.1f && fights) pose.Hips.Y -= (0.012f + 0.010f * MathF.Sin(time * 3.2f * wild)) * body.Tall;
        pose = Arms(body, pose, key, arms, 1, false, false); pose.Back -= 0.42f * o.Hurt; pose.Nod += 0.25f * o.Hurt; pose.Hips.Z -= 0.03f * o.Hurt * body.Tall; if (o.Angry) pose.Back += 0.03f * MathF.Sin(time * 9);
        if (m.Next == Blow.Spin && m.Until < 0.1f && m.Until > -6 && fights) pose.Turn = o.Spin * 0.7f;
        if (fallen >= 0)
        {
            // the knees go first, then all of it, over backwards
            float knees = Ease(fallen / 0.6f); pose.Hips.Y -= 0.12f * knees * (1 - drop) * body.Tall; pose.AimL = new(0.9f, 0.3f, 0.2f); for (int s = 0; s < 2; s++) { ref var h = ref s == 0 ? ref pose.HandL : ref pose.HandR; h += new Vector3((s == 0 ? 1 : -1) * 0.20f, 0.22f, 0.02f) * knees * body.Tall; }
            pose.Nod = 0.25f * drop; pose.Back = 0.1f - 0.2f * knees * (1 - drop);
        }
        Lay(o, 0, pose, X(-1.50f * drop), new(0, 0.13f * drop, 0), show);
    }

    readonly Rows[] _rows = new Rows[64];
    void Lay(One o, int body, in Puppet.Pose pose, Quaternion tilt, Vector3 off, Show show)
    {
        var rows = o.Bodies[body].Set(pose); var m = Matrix4x4.CreateFromQuaternion(tilt); Vector4 x = new Vector4(m.M11, m.M21, m.M31, 0) * o.Size, y = new Vector4(m.M12, m.M22, m.M32, 0) * o.Size, z = new Vector4(m.M13, m.M23, m.M33, 0) * o.Size;
        for (int k = 0; k < rows.Length; k++) { var r = rows[k]; _rows[k] = new() { X = r.X * x.X + r.Y * x.Y + r.Z * x.Z + new Vector4(0, 0, 0, off.X), Y = r.X * y.X + r.Y * y.Y + r.Z * y.Z + new Vector4(0, 0, 0, off.Y), Z = r.X * z.X + r.Y * z.Y + r.Z * z.Z + new Vector4(0, 0, 0, off.Z) }; }
        show(body, o.Bodies[body], _rows.AsSpan(0, rows.Length));
    }

    // ---- the last one has no legs: its left leg's bones are floors of a whirl, each turning at its own pace
    static readonly (int Bone, float Pace)[] s_floors = [(Bone.ToeL, 9.5f), (Bone.FootL, 8f), (Bone.LowerLegL, 6.4f), (Bone.UpperLegL, 5.2f), (Bone.Hips, 4.2f), (Bone.Spine, 3.4f)];
    void Wind(One o, Vector3 at, in Key key, float busy, float speed, float wild, float time, float dt, float drop, Show show)
    {
        var body = o.Bodies[0]; o.Turn += dt * wild * (1 + 0.8f * busy); float lean = MathF.Min(0.25f, speed * 0.02f), size = o.Size * (1 - 0.9f * drop);
        var p = body.Still(time); p.Hips = body.Waist + new Vector3(0.05f * MathF.Sin(time * 1.9f), 0.03f * MathF.Sin(time * 2.6f), 0); p = Arms(body, p, key, 1, 1, false, false); p.Back -= 0.35f * o.Hurt; p.Nod = -p.Back * 0.8f - p.Bow; p.AimL = p.AimR = default;
        // idle arms drift like weed
        if (busy < 1) { float free = 1 - busy; var (a, b) = body.Shoulders(p); p.HandL = Vector3.Lerp(p.HandL, a + new Vector3(0.17f, -0.10f + 0.05f * MathF.Sin(time * 2.1f), 0.12f + 0.04f * MathF.Cos(time * 1.7f)) * body.Tall, free); p.HandR = Vector3.Lerp(p.HandR, b + new Vector3(-0.17f, -0.10f + 0.05f * MathF.Sin(time * 1.8f + 2), 0.12f + 0.04f * MathF.Cos(time * 2.2f)) * body.Tall, free); }
        var rows = body.Set(p); rows.CopyTo(_rows); var top = body.Moves(rows[Bone.Chest], new(0, 1.2f, 0));
        for (int i = 0; i < s_floors.Length; i++)
        {
            var (bone, pace) = s_floors[i]; float y = body.Joint(bone).Y, h = Math.Clamp(y / 1.2f, 0, 1); var sway = new Vector3(top.X * h * h + 0.07f * MathF.Sin(time * 3.1f - h * 4) * h * (1 - h) * 4, y + (top.Y - 1.2f) * h, top.Z * h * h - lean * (1 - h) + 0.05f * MathF.Cos(time * 2.7f - h * 4) * h * (1 - h) * 4); float a = o.Turn * pace, c = MathF.Cos(a), s = MathF.Sin(a);
            // no floor leaves its place more than the one above it: turned about the middle line
            _rows[bone] = new() { X = new(c, 0, s, sway.X), Y = new(0, 1, 0, sway.Y - y), Z = new(-s, 0, c, sway.Z) };
        }
        foreach (int bone in new[] { Bone.ToeR, Bone.FootR, Bone.LowerLegR, Bone.UpperLegR }) _rows[bone] = _rows[bone - 1 >= 0 ? Bone.Hips : 0];
        var fade = Y(drop * 9); var m = Matrix4x4.CreateFromQuaternion(fade); Vector4 x = new Vector4(m.M11, m.M21, m.M31, 0) * size, z = new Vector4(m.M13, m.M23, m.M33, 0) * size; float tall = size * (1 + 0.8f * drop);
        for (int k = 0; k < rows.Length; k++) { var r = _rows[k]; _rows[k] = new() { X = r.X * x.X + r.Y * x.Y + r.Z * x.Z, Y = r.Y * tall, Z = r.X * z.X + r.Y * z.Y + r.Z * z.Z }; }
        show(0, body, _rows.AsSpan(0, rows.Length));
    }
}
