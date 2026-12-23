using System.Numerics;
using Sapien.Core;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// A person whose bones have no names and who only knows how to stand, made to move: where elbows and knees are is read off the body, every bone goes with
/// the limb it lies in, and limbs are set to where hands and feet should be. Rough beside a real animation, and gives way to one the day there is one.
/// </summary>
sealed class Puppet
{
    enum Limb : byte { Hips, Chest, Head, ArmL, ForeL, HandL, ArmR, ForeR, HandR, ThighL, ShinL, FootL, ThighR, ShinR, FootR }
    const int Limbs = 15;
    /// <summary>The body as this moves it: it is one of <see cref="People"/>, but posed from here.</summary>
    public PersonModel Model { get; private set; }
    /// <summary>Its bones have names, and with them exact joints; .R is where x grows.</summary>
    public readonly bool Named; readonly Skeleton? _bones;
    public readonly float Tall;
    /// <summary>Left is where x grows. Shoulder, elbow, wrist; hip, knee, ankle: at rest.</summary>
    readonly Vector3[,] _arm = new Vector3[2, 3], _leg = new Vector3[2, 3]; readonly Vector3 _waist, _neck;
    readonly Limb[] _of; readonly Rows[] _rows;
    public float Thigh => (_leg[0, 1] - _leg[0, 0]).Length(); public float Shin => (_leg[0, 2] - _leg[0, 1]).Length(); public float Sole => _leg[0, 2].Y;
    /// <summary>How far ahead of the ankle the ball of the foot is, the part that pushes a pedal.</summary>
    public float Ball => _bones != null ? _bones.Joints[Bone.ToeR].Z - _bones.Joints[Bone.FootR].Z : 0.075f;

    /// <summary>The hip on the side where x grows, from the middle that <see cref="Pose.Hips"/> places.</summary>
    public Vector3 Hip => _leg[0, 0] - _waist; public float Arm => Vector3.Distance(_arm[0, 0], _arm[0, 1]) + Vector3.Distance(_arm[0, 1], _arm[0, 2]);

    public Puppet(People people, string packs, string name)
    {
        var animal = people.Animal(packs, name);
        // the same shapes without its clips: whoever has none is posed from outside
        Model = new() { Made = Skeleton.Human, Detail = animal.Detail, Errors = animal.Errors, InHand = animal.InHand, Steps = animal.Steps };
        Model.Parts.AddRange(animal.Parts);
        people.Models.Add(Model);
        using var pack = Pack.Open($"{packs}/{name}.pack", out string? why) ?? throw new InvalidDataException($"{name}: {why}");
        var model = new Model(pack);
        var joints = Array.ConvertAll(model.Bones().rest, r => new Vector3(r.X.W, r.Y.W, r.Z.W));
        var skin = Enumerable.Range(0, model.Steps).SelectMany(model.Step).Where(l => l is { Skin.Length: > 0 }).SelectMany(l => l!.Corners.Select((c, i) => (c.At, Bones: l.Skin[2 * i], Weights: l.Skin[2 * i + 1]))).ToArray();
        // hats and raised staffs are no part of how tall somebody is
        float h = Tall = MathF.Min(skin.Max(s => s.At.Y), 1.15f * Head(skin.Select(s => s.At)));

        // legs by where the body is at the height of a knee and an ankle; arms by the joints nearest to where they should be
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? 1 : -1;
            Vector3 Slice(float y, float wide) { var there = skin.Where(v => MathF.Abs(v.At.Y - y * h) < 0.035f * h && v.At.X * side > 0.005f && v.At.X * side < wide * h).Select(v => v.At).ToArray(); return there.Length > 0 ? there.Aggregate(Vector3.Add) / there.Length : new(side * 0.065f * h, y * h, 0); }
            Vector3 Joint(Vector3 about, float within) { about *= h; about.X *= side; var j = joints.MinBy(p => Vector3.DistanceSquared(p with { Z = p.Z * 0.5f }, about)); return Vector3.Distance(j with { Z = 0 }, about with { Z = 0 }) < within * h ? j : about; }
            _leg[s, 2] = Slice(0.055f, 0.2f); _leg[s, 1] = Slice(0.28f, 0.17f); _leg[s, 0] = new(side * 0.058f * h, 0.51f * h, 0.3f * _leg[s, 1].Z);
            _arm[s, 0] = Joint(new(0.105f, 0.755f, 0), 0.05f); _arm[s, 1] = Joint(new(0.14f, 0.61f, 0), 0.07f); _arm[s, 2] = Joint(new(0.155f, 0.48f, 0), 0.08f);
        }
        _waist = new(0, 0.53f * h, (_leg[0, 0].Z + _leg[1, 0].Z) / 2); _neck = new(0, 0.815f * h, 0);

        _of = new Limb[joints.Length]; _rows = new Rows[Math.Max(joints.Length, Model.Made.Bones.Length)];
        var middle = new Vector3[joints.Length]; var weight = new float[joints.Length];
        foreach (var (at, bones, weights) in skin) for (int k = 0; k < 32; k += 8) { int b = (int)(bones >> k & 255); float w = weights >> k & 255; if (w > 0 && b < middle.Length) { middle[b] += at * w; weight[b] += w; } }
        for (int b = 0; b < joints.Length; b++) _of[b] = Nearest(weight[b] > 0 ? middle[b] / weight[b] : joints[b], h);
        if (Environment.GetEnvironmentVariable("BONES") == name) for (int b = 0; b < joints.Length; b++) Console.WriteLine($"{b,3} joint {joints[b]:0.00} middle {(weight[b] > 0 ? middle[b] / weight[b] : default):0.00} weight {weight[b],6:0} {_of[b]}");
        for (int i = 0; i < _rows.Length; i++) _rows[i] = new() { X = Vector4.UnitX, Y = Vector4.UnitY, Z = Vector4.UnitZ };
    }
    /// <summary>One of our own bodies, on the 21 named bones.</summary>
    public Puppet(PersonModel model)
    {
        (Model, Named, _bones) = (model, true, model.Made); var j = _bones.Joints; Tall = j[Bone.Head].Y * 1.145f;
        for (int s = 0; s < 2; s++) { int a = Bone.Arm(1 - s), l = Bone.Leg(1 - s); for (int k = 0; k < 3; k++) { _arm[s, k] = j[a + 1 + k]; _leg[s, k] = j[l + k]; } }
        _waist = new(0, (_leg[0, 0].Y + _leg[1, 0].Y) / 2 + 0.02f * Tall, j[Bone.Hips].Z); _neck = j[Bone.Neck];
        _of = new Limb[_bones.Bones.Length]; _rows = new Rows[_of.Length];
        for (int b = 0; b < _of.Length; b++)
        {
            int own = b; while (own >= Bone.Count) own = _bones.Parent[own];
            _of[b] = own switch
            {
                Bone.Hips or Bone.Spine => Limb.Hips, Bone.Chest or Bone.Neck or Bone.ShoulderL or Bone.ShoulderR => Limb.Chest, Bone.Head => Limb.Head,
                Bone.UpperArmR => Limb.ArmL, Bone.LowerArmR => Limb.ForeL, Bone.HandR => Limb.HandL, Bone.UpperArmL => Limb.ArmR, Bone.LowerArmL => Limb.ForeR, Bone.HandL => Limb.HandR,
                Bone.UpperLegR => Limb.ThighL, Bone.LowerLegR => Limb.ShinL, Bone.FootR or Bone.ToeR => Limb.FootL, Bone.UpperLegL => Limb.ThighR, Bone.LowerLegL => Limb.ShinR, _ => Limb.FootR,
            };
        }
    }
    /// <summary>The same body in other clothes.</summary>
    public void Wear(PersonModel model) => Model = model;
    static float Head(IEnumerable<Vector3> skin) { var all = skin.Select(v => v.Y).Order().ToArray(); return all[(int)(all.Length * 0.97f)]; }

    Limb Nearest(Vector3 p, float h)
    {
        (Limb, float) best = (Limb.Hips, float.MaxValue);
        void Try(Limb l, Vector3 a, Vector3 b, float thick)
        {
            var d = b - a; float t = Math.Clamp(Vector3.Dot(p - a, d) / MathF.Max(d.LengthSquared(), 1e-6f), 0, 1), far = Vector3.Distance(p, a + d * t) - thick * h;
            if (far < best.Item2) best = (l, far);
        }
        Try(Limb.Hips, _waist - new Vector3(0, 0.02f * h, 0), _waist + new Vector3(0, 0.05f * h, 0), 0.075f); Try(Limb.Chest, _waist + new Vector3(0, 0.08f * h, 0), _neck, 0.085f); Try(Limb.Head, _neck + new Vector3(0, 0.05f * h, 0.01f * h), new(0, 1.05f * h, 0), 0.07f);
        for (int s = 0; s < 2; s++)
        {
            int a = (int)(s == 0 ? Limb.ArmL : Limb.ArmR), l = (int)(s == 0 ? Limb.ThighL : Limb.ThighR); var hand = _arm[s, 2] + Vector3.Normalize(_arm[s, 2] - _arm[s, 1]) * 0.1f * h;
            Try((Limb)a, _arm[s, 0], _arm[s, 1], 0.03f); Try((Limb)(a + 1), _arm[s, 1], _arm[s, 2], 0.025f); Try((Limb)(a + 2), _arm[s, 2], hand, 0.03f);
            Try((Limb)l, _leg[s, 0], _leg[s, 1], 0.045f); Try((Limb)(l + 1), _leg[s, 1], _leg[s, 2], 0.04f); Try((Limb)(l + 2), _leg[s, 2], _leg[s, 2] + new Vector3(0, -0.02f, 0.08f) * h, 0.05f);
        }
        return best.Item1;
    }

    /// <summary>One moment of a body, in its own axes: x to its left, y up, z ahead.</summary>
    public struct Pose
    {
        public Vector3 Hips; /// <summary>Radians forward.</summary>
        public float Bow, Back, Nod; public float Turn, Roll; /// <summary>The shoulders against the hips: positive takes the side where x grows back.</summary>
        public float Twist; /// <summary>The upper body leant aside against the hips, positive to the side where x is below 0; the head besides, and the head turned to where x grows.</summary>
        public float Side, Level, Look;
        public Vector3 HandL, HandR, FootL, FootR; public float ToeL, ToeR; /// <summary>How far the knees point outwards, besides.</summary>
        public float KneeL, KneeR;
        /// <summary>Which way elbows point.</summary>
        public Vector3 Elbow;
        /// <summary>Fists follow the forearm, or hang down over a bar.</summary>
        public float Grip;
        /// <summary>Which way what is held in a hand points, thumb upwards; nothing: the hand follows the arm.</summary>
        public Vector3 AimL, AimR;
        /// <summary>Whether toes bend, as on the ground; in the shoes on a pedal they don't, and feet don't lean with the body.</summary>
        public bool Flat;
    }

    static Quaternion Between(Vector3 a, Vector3 b)
    {
        a = Vector3.Normalize(a); b = Vector3.Normalize(b); float d = Vector3.Dot(a, b);
        if (d < -0.9999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        var c = Vector3.Cross(a, b); return Quaternion.Normalize(new(c, 1 + d));
    }
    static Vector3 Bend(Vector3 a, Vector3 c, float ab, float bc, Vector3 towards, out Vector3 end)
    {
        var d = c - a; float l = Math.Clamp(d.Length(), 0.05f, (ab + bc) * 0.998f); d = Vector3.Normalize(d); end = a + d * l;
        float x = (ab * ab - bc * bc + l * l) / (2 * l), y = MathF.Sqrt(MathF.Max(0, ab * ab - x * x)); var side = towards - d * Vector3.Dot(towards, d);
        return a + d * x + (side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.UnitZ) * y;
    }

    readonly (Quaternion Turn, Vector3 From, Vector3 To)[] _limb = new (Quaternion, Vector3, Vector3)[Limbs];
    /// <summary>How the body's middle lies in a pose, and where its pieces hang on.</summary>
    readonly record struct Trunk(Quaternion All, Quaternion Hips, Quaternion Half, Quaternion Chest, Quaternion Nape, Quaternion Head, Vector3 Low, Vector3 Above, Vector3 Spine);
    Trunk Middle(in Pose p)
    {
        var all = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Turn) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Roll);
        Quaternion hips = all * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Bow), twist = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Twist), side = all * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Side), chest = side * twist * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Bow + p.Back), head = side * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Level) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Twist * 0.15f + p.Look) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Bow + p.Back + p.Nod);
        var above = _waist + new Vector3(0, 0.08f * Tall, 0); Vector3 spine = p.Hips + Vector3.Transform(above - _waist, hips); Quaternion half = default, nape = default; Vector3 low = default;
        if (_bones != null)
        {
            // with bones of its own the back bends in the small of it and between the shoulders, and the neck shares the head's turn
            half = Quaternion.Slerp(hips, chest, 0.5f); nape = Quaternion.Slerp(chest, head, 0.5f); var j = _bones.Joints;
            low = p.Hips + Vector3.Transform(j[Bone.Spine] - _waist, hips); above = j[Bone.Chest]; spine = low + Vector3.Transform(above - j[Bone.Spine], half);
        }
        return new(all, hips, half, chest, nape, head, low, above, spine);
    }
    public ReadOnlySpan<Rows> Set(in Pose p)
    {
        var (all, hips, half, chest, nape, head, low, above, spine) = Middle(p); var shoes = p.Flat ? all : Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Turn);
        var neck = spine + Vector3.Transform(_neck - above, chest);
        _limb[(int)Limb.Hips] = (hips, _waist, p.Hips); _limb[(int)Limb.Chest] = (chest, above, spine); _limb[(int)Limb.Head] = (head, _neck, neck);
        for (int s = 0; s < 2; s++)
        {
            int a = (int)(s == 0 ? Limb.ArmL : Limb.ArmR), l = (int)(s == 0 ? Limb.ThighL : Limb.ThighR);
            Vector3 A(int k) => _arm[s, k]; Vector3 L(int k) => _leg[s, k];
            var shoulder = spine + Vector3.Transform(A(0) - above, chest); var out_ = p.Elbow; out_.X *= s == 0 ? 1 : -1;
            var elbow = Bend(shoulder, s == 0 ? p.HandL : p.HandR, Vector3.Distance(A(0), A(1)), Vector3.Distance(A(1), A(2)), Vector3.Transform(out_, all), out var wrist);
            var arm = Between(Vector3.Transform(A(1) - A(0), chest), elbow - shoulder) * chest; var fore = Between(Vector3.Transform(A(2) - A(1), arm), wrist - elbow) * arm;
            _limb[a] = (arm, A(0), shoulder); _limb[a + 1] = (fore, A(1), elbow); var aim = s == 0 ? p.AimL : p.AimR; _limb[a + 2] = (aim != default ? Held(s, Vector3.Transform(aim, all), wrist - elbow) : Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitX, all), p.Grip) * fore, A(2), wrist);
            var hip = p.Hips + Vector3.Transform(L(0) - _waist, hips);
            var knee = Bend(hip, s == 0 ? p.FootL : p.FootR, Vector3.Distance(L(0), L(1)), Vector3.Distance(L(1), L(2)), Vector3.Transform(new((s == 0 ? 1 : -1) * (0.08f + (s == 0 ? p.KneeL : p.KneeR)), 0, 1), all), out var ankle);
            var thigh = Between(Vector3.Transform(L(1) - L(0), all), knee - hip) * all; var shin = Between(Vector3.Transform(L(2) - L(1), all), ankle - knee) * all;
            _limb[l] = (thigh, L(0), hip); _limb[l + 1] = (shin, L(1), knee); _limb[l + 2] = (shoes * Quaternion.CreateFromAxisAngle(Vector3.UnitX, s == 0 ? p.ToeL : p.ToeR), L(2), ankle);
        }
        for (int b = 0; b < _of.Length; b++)
        {
            var (turn, from, to) = _limb[(int)_of[b]];
            if (_bones != null)
            {
                var j = _bones.Joints;
                if (b == Bone.Spine) (turn, from, to) = (half, j[b], low); else if (b == Bone.Neck) (turn, from, to) = (nape, _neck, neck); else if (b == Bone.Head) (from, to) = (j[b], neck + Vector3.Transform(j[b] - _neck, nape));
                else if (b is Bone.ToeL or Bone.ToeR)
                {
                    // toes stay flat for as long as the heel comes up
                    int foot = b == Bone.ToeR ? 0 : 1; var ankle = _limb[(int)(foot == 0 ? Limb.FootL : Limb.FootR)]; float up = foot == 0 ? p.ToeL : p.ToeR; (from, to) = (j[b], ankle.To + Vector3.Transform(j[b] - ankle.From, ankle.Turn)); turn = shoes * Quaternion.CreateFromAxisAngle(Vector3.UnitX, p.Flat ? up * 0.35f : up);
                }
            } Vector3 x = Vector3.Transform(Vector3.UnitX, turn), y = Vector3.Transform(Vector3.UnitY, turn), z = Vector3.Transform(Vector3.UnitZ, turn), at = to - Vector3.Transform(from, turn);
            _rows[b] = new() { X = new(x.X, y.X, z.X, at.X), Y = new(x.Y, y.Y, z.Y, at.Y), Z = new(x.Z, y.Z, z.Z, at.Z) };
        }
        return _rows;
    }

    /// <summary>How a fist has to turn for what it holds to point somewhere, with the knuckles as near to the forearm's way as that lets them. At rest a handle runs towards the thumb and the knuckles look along the arm (tools/models/gear.py, grip).</summary>
    static Quaternion Held(int side, Vector3 aim, Vector3 fore)
    {
        float x = side == 0 ? 1 : -1; Vector3 thumb = Vector3.Normalize(new(-0.38f * x, 0.42f, 0.82f)), ahead = new(0.435f * x, -0.5f, 0.75f);
        aim = Vector3.Normalize(aim); fore = Vector3.Normalize(fore);
        // a wrist gives only so much: what points along the arm is held back
        float along = Vector3.Dot(aim, fore); if (MathF.Abs(along) > 0.82f) { var off = aim - fore * along; if (off.LengthSquared() < 1e-4f) off = Vector3.UnitY - fore * fore.Y; aim = Vector3.Normalize(fore * MathF.Sign(along) * 0.82f + Vector3.Normalize(off) * 0.57f); }
        return Quaternion.Normalize(Frame(aim, fore) * Quaternion.Conjugate(Frame(thumb, ahead)));
        static Quaternion Frame(Vector3 y, Vector3 z) { z = Vector3.Normalize(z - y * Vector3.Dot(z, y)); var x = Vector3.Cross(y, z); return Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)); }
    }

    /// <summary>Where an arrow comes onto the string, as a share of a shot.</summary>
    public const float Nocked = 0.30f;
    readonly record struct Key(float T, Vector3 Hand, Vector3 Aim, float Twist, float Back);
    // hands from the shoulder at rest, in heights of the body: x away from the middle, y up, z ahead
    static readonly Key[] s_down = [new(0, new(0.05f, -0.15f, 0.20f), new(-0.15f, 0.9f, 0.35f), 0.05f, 0), new(0.24f, new(0.09f, 0.13f, -0.03f), new(0.25f, 0.6f, -0.75f), 0.42f, -0.12f), new(0.37f, new(0.03f, 0.07f, 0.27f), new(0.25f, 0.5f, 0.85f), 0, 0.06f), new(0.47f, new(-0.16f, -0.15f, 0.23f), new(-0.75f, -0.1f, 0.65f), -0.42f, 0.16f), new(0.62f, new(-0.20f, -0.19f, 0.17f), new(-0.9f, -0.3f, 0.2f), -0.46f, 0.14f), new(1, new(-0.16f, -0.02f, 0.18f), new(-0.7f, 0.65f, 0.2f), -0.25f, 0.02f)];
    static readonly Key[] s_across = [new(0, new(-0.16f, -0.02f, 0.18f), new(-0.7f, 0.65f, 0.2f), -0.25f, 0.02f), new(0.24f, new(-0.20f, 0.05f, 0.14f), new(-0.8f, 0.5f, -0.25f), -0.50f, 0), new(0.37f, new(0, 0.01f, 0.28f), new(-0.1f, 0.3f, 0.95f), 0, 0.06f), new(0.47f, new(0.15f, -0.03f, 0.21f), new(0.9f, 0.1f, 0.4f), 0.36f, 0.04f), new(0.62f, new(0.20f, -0.05f, 0.11f), new(0.9f, 0, -0.35f), 0.42f, 0), new(1, new(0.05f, -0.15f, 0.20f), new(-0.15f, 0.9f, 0.35f), 0.05f, 0)];
    static readonly Key[] s_cast = [new(0, new(0, 0.03f, 0.27f), new(0, 0.55f, 0.85f), -0.35f, 0.12f), new(0.10f, new(0, 0.02f, 0.27f), new(0, 0.6f, 0.8f), -0.33f, 0.12f), new(0.32f, new(0.06f, -0.12f, 0.19f), new(0.05f, 1, 0.1f), 0, 0), new(0.75f, new(0.08f, 0.05f, 0.13f), new(0.10f, 1, -0.05f), 0.18f, -0.06f), new(1, new(0.09f, 0.12f, 0.06f), new(0.15f, 0.9f, -0.35f), 0.35f, -0.12f)];

    /// <summary>A rider who fights: the same legs, with the arms and the back at something else.</summary>
    /// <param name="t">0 to 1: how far the stroke or the shot is.</param>
    /// <param name="up">0 to 1: how much of it is shown, while a weapon comes into the hand.</param>
    /// <param name="holds">Whether the other hand has a bar to hold on to.</param>
    public Pose Fights(Pose p, Rules.Style style, float t, bool back, float up, bool holds, float time)
    {
        if (up <= 0) return p; float all = Ease(up);
        // out of the low crouch, to have room for the arms
        if (holds) { p.Back -= (style == Rules.Style.Ranged ? 0.42f : 0.20f) * all; p.Bow -= (style == Rules.Style.Ranged ? 0.26f : 0.10f) * all; p.Nod *= 1 - 0.45f * all; }
        if (style == Rules.Style.Ranged) { p.Twist = 0.95f * all; Vector3 l = Shoulder(p, 0), r = Shoulder(p, 1); return Draws(p, l, r, t, all); }
        var keys = style == Rules.Style.Magic ? s_cast : back ? s_across : s_down; int k = 0; while (k < keys.Length - 2 && t > keys[k + 1].T) k++;
        float f = Ease((t - keys[k].T) / (keys[k + 1].T - keys[k].T)); Key a = keys[k], b = keys[k + 1]; Vector3 hand = Vector3.Lerp(a.Hand, b.Hand, f), aim = Vector3.Normalize(Vector3.Lerp(a.Aim, b.Aim, f));
        if (style == Rules.Style.Magic) { float stir = Math.Clamp((t - 0.3f) * 4, 0, 1); aim += new Vector3(MathF.Sin(time * 7), 0, MathF.Cos(time * 7)) * 0.10f * stir; }
        // targets are measured from where the shoulder is without the turn of this blow, or every turn would count twice
        var shoulder = Shoulder(p, 0); p.Twist = float.Lerp(a.Twist, b.Twist, f) * all; p.Back += float.Lerp(a.Back, b.Back, f) * all;
        p.HandL = Vector3.Lerp(p.HandL, shoulder + hand * Tall, all); p.AimL = aim; p.Elbow = Vector3.Lerp(p.Elbow, new(0.8f, -0.6f, -0.35f), all);
        if (!holds) p.HandR = Vector3.Lerp(p.HandR, Shoulder(p, 1) + new Vector3(style == Rules.Style.Magic ? -0.05f : -0.03f, style == Rules.Style.Magic ? -0.06f : -0.15f, 0.19f) * Tall, all);
        return p;
    }
    public Vector3 Waist => _waist; public Vector3 Joint(int bone) => _bones!.Joints[bone];
    public Vector3 Moves(in Rows r, Vector3 v) { var w = new Vector4(v, 1); return new(Vector4.Dot(r.X, w), Vector4.Dot(r.Y, w), Vector4.Dot(r.Z, w)); }
    /// <summary>Where the shoulders are in a pose.</summary>
    public (Vector3 L, Vector3 R) Shoulders(in Pose p) { var m = Middle(p); return (m.Spine + Vector3.Transform(_arm[0, 0] - m.Above, m.Chest), m.Spine + Vector3.Transform(_arm[1, 0] - m.Above, m.Chest)); }
    Vector3 Shoulder(in Pose p, int side) { var (l, r) = Shoulders(p); return side == 0 ? l : r; }
    Pose Draws(Pose p, Vector3 draws, Vector3 bows, float t, float all)
    {
        // the string's hand: from the last shot past the ear, to the quiver, onto the string, and back to the cheek
        float lift = Ease(t / 0.35f); var grip = new Vector3(bows.X * 0.5f, bows.Y + (-0.06f + 0.075f * lift) * Tall, bows.Z + 0.262f * Tall); Vector3 cheek = new(grip.X + 0.012f, grip.Y + 0.008f, draws.Z + 0.11f * Tall), rest = grip - new Vector3(-0.01f, 0, 0.115f), quiver = draws + new Vector3(-0.02f, 0.10f, -0.05f) * Tall;
        var past = cheek + new Vector3(0.05f, -0.01f, -0.06f) * Tall; float a = Ease(t / 0.16f), b = Ease((t - 0.16f) / (Nocked - 0.17f)), c = Ease((t - Nocked - 0.03f) / 0.42f);
        var hand = t < 0.16f ? Vector3.Lerp(past, quiver, a) : t < Nocked ? Vector3.Lerp(quiver, rest, b) : Vector3.Lerp(rest, cheek, c);
        p.HandL = Vector3.Lerp(p.HandL, hand, all); p.HandR = Vector3.Lerp(p.HandR, grip, all); p.AimR = new(0.16f, 1, 0.02f); p.AimL = t > Nocked ? new(0.1f, 1, 0) : default; p.Elbow = Vector3.Lerp(p.Elbow, new(0.9f, 0.12f, -0.5f), all);
        return p;
    }

    /// <summary>Standing as it was made, but for a sway.</summary>
    public Pose Still(float time)
    {
        var p = new Pose { Hips = _waist + new Vector3(0.008f * MathF.Sin(time * 1.1f), -0.01f, 0), Back = 0.02f * MathF.Sin(time * 1.7f), HandL = _arm[0, 2], HandR = _arm[1, 2], FootL = _leg[0, 2], FootR = _leg[1, 2], Elbow = new(0.4f, 0, -1) };
        // ours are made with their arms spread
        if (Named) for (int s = 0; s < 2; s++) { var hand = _arm[s, 0] + new Vector3((s == 0 ? 1 : -1) * 0.055f, -0.305f, 0.035f) * Tall; if (s == 0) p.HandL = hand; else p.HandR = hand; }
        return p;
    }

    /// <summary>Steps to a side, facing ahead: one foot out, the other after it.</summary>
    /// <param name="turn">Radians; two steps in a full turn. <paramref name="way"/>: 1 to where x grows, -1 the other way.</param>
    public Pose Aside(float turn, float way, float time)
    {
        var p = Still(time); p.Flat = true; float reach = Thigh + Shin, a = MathF.IEEERemainder(turn, MathF.Tau); if (a < 0) a += MathF.Tau;
        // the leading foot is in the air for the first half, the other for the second
        for (int s = 0; s < 2; s++)
        {
            bool leads = s == 0 == way > 0; float t = Math.Clamp((leads ? a : a - MathF.PI) / MathF.PI, 0, 1), go = t * t * (3 - 2 * t), back = Math.Clamp((leads ? a - MathF.PI : a) / MathF.PI, 0, 1);
            // on the ground it slides back under a body that moves on
            float x = leads ? go * 0.17f - back * 0.17f : go * 0.17f - (1 - go) * 0.0f - back * (1 - go) * 0.17f; float up = MathF.Sin(t * MathF.PI) * 0.07f;
            var foot = new Vector3((s == 0 ? 1 : -1) * 0.07f * Tall + way * x * reach, _leg[s, 2].Y + up * reach, _leg[s, 2].Z); if (s == 0) p.FootL = foot; else p.FootR = foot;
        }
        p.Hips += new Vector3(0, -0.045f + 0.02f * MathF.Abs(MathF.Sin(a)), 0.01f) * Tall; p.Bow = 0.10f; p.Roll = -way * 0.05f; Guard(ref p); return p;
    }
    /// <summary>Trips and catches itself. <paramref name="t"/>: 0 to 1 all the way through.</summary>
    public Pose Stumble(Pose p, float t)
    {
        float fall = MathF.Sin(MathF.Min(t * 1.6f, 1) * MathF.PI * 0.5f) * (1 - Ease(MathF.Max(0, t - 0.45f) / 0.55f)), flail = MathF.Sin(t * 19) * fall;
        p.Hips += new Vector3(0.02f * flail, -0.075f * fall, 0.03f * fall) * Tall; p.Bow += 0.42f * fall; p.Back += 0.30f * fall; p.Nod -= 0.45f * fall; p.Roll += 0.10f * flail; p.Elbow = new(1, 0.2f, -0.6f); p.Flat = true;
        for (int s = 0; s < 2; s++)
        {
            float x = s == 0 ? 1 : -1; var hand = _arm[s, 0] + new Vector3(x * (0.17f + 0.03f * flail), -0.12f + x * 0.10f * flail, 0.20f) * Tall; ref var h = ref s == 0 ? ref p.HandL : ref p.HandR; h = Vector3.Lerp(h, hand, fall);
            ref var f = ref s == 0 ? ref p.FootL : ref p.FootR; f = Vector3.Lerp(f, new(x * 0.06f * Tall, _leg[s, 2].Y + (s == 0 ? 0 : 0.05f * Tall), (s == 0 ? 0.19f : -0.20f) * Tall), fall); if (s == 1) p.ToeR += 0.9f * fall;
        }
        return p;
    }
    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    void Guard(ref Pose p) { p.HandL = _arm[0, 0] + new Vector3(0.01f, -0.17f, 0.17f) * Tall; p.HandR = _arm[1, 0] + new Vector3(-0.01f, -0.17f, 0.17f) * Tall; p.Elbow = new(0.5f, -0.6f, -0.6f); }

    /// <summary>On two feet.</summary>
    /// <param name="turn">Radians of the stride; <paramref name="stride"/>: 0 stands, 0.4 walks, 1 runs with the thighs level.</param>
    /// <param name="strike">0 to 1: the right arm back and up, then through.</param>
    public Pose Walk(float turn, float stride, float time, float strike = 0, float hit = 0)
    {
        var p = Still(time); p.Flat = true; if (stride <= 0.01f && strike <= 0 && hit <= 0) return p;
        float reach = Thigh + Shin, run = MathF.Max(0, stride - 0.45f) / 0.55f;
        Vector3 Foot(int s) { float a = turn + (s == 0 ? 0 : MathF.PI), lift = MathF.Max(0, MathF.Cos(a)); return new((s == 0 ? 1 : -1) * 0.05f * Tall, _leg[s, 2].Y + lift * (0.12f + 0.4f * run) * reach * stride, (MathF.Sin(a) * (0.42f + 0.12f * run) - lift * 0.16f * run) * reach * MathF.Min(1, stride * 1.4f)); }
        float Toe(int s) { float a = turn + (s == 0 ? 0 : MathF.PI); return MathF.Max(0, -MathF.Sin(a)) * 0.7f * stride; }
        Vector3 Hand(int s) { float a = turn + (s == 0 ? MathF.PI : 0); return _arm[s, 0] + new Vector3((s == 0 ? 1 : -1) * 0.02f, -0.27f + 0.12f * run, MathF.Sin(a) * 0.14f * MathF.Min(1, stride * 1.5f) + 0.03f + 0.08f * run) * Tall; }
        float move = MathF.Min(1, stride * 3);
        p.FootL = Vector3.Lerp(p.FootL, Foot(0), move); p.FootR = Vector3.Lerp(p.FootR, Foot(1), move); p.ToeL = Toe(0); p.ToeR = Toe(1); p.HandL = Vector3.Lerp(p.HandL, Hand(0), move); p.HandR = Vector3.Lerp(p.HandR, Hand(1), move);
        p.Hips = _waist with { Z = 0 } + new Vector3(0, (-0.035f * MathF.Min(1, stride * 1.5f) + 0.035f * run * MathF.Abs(MathF.Sin(turn))) * Tall, 0); p.Bow = 0.12f * run; p.Back = 0.05f * stride; p.Turn = 0; p.Elbow = new(0.25f, -0.2f, -1);
        if (strike > 0)
        {
            // half of it draws back, the other half goes through
            float up = MathF.Min(1, strike * 2), through = MathF.Max(0, strike * 2 - 1);
            var high = _arm[1, 0] + new Vector3(-0.06f, 0.20f, -0.10f) * Tall; var low = _arm[1, 0] + new Vector3(0.08f, -0.14f, 0.27f) * Tall;
            p.HandR = through > 0 ? Vector3.Lerp(high, low, through) : Vector3.Lerp(p.HandR, high, up); p.Back += -0.22f * up + 0.55f * through; p.HandL = Vector3.Lerp(p.HandL, _arm[0, 0] + new Vector3(0.02f, -0.12f, 0.2f) * Tall, up);
        }
        p.Back -= 0.5f * hit; p.Nod = -p.Back * 0.6f;
        return p;
    }
}
