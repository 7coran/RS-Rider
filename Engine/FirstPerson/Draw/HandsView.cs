using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.FirstPerson;

namespace Sapien.Engine;

/// <summary>
/// Draws what <see cref="Rig"/> says: both hands, the weapon, cases in the air, the flash and its smoke. The models hang in front of the
/// eye, shrunk towards it: that changes nothing in the picture and keeps the barrel out of walls. Stretched sideways they keep a field of
/// view of their own while the world zooms. The colour pass works their light out at their true size (OWN_VIEW).
/// </summary>
sealed class HandsView
{
    const float OwnFov = 54, Shrink = 0.4f;       // also in common.glsl: OWN_FY, OWN_SHRINK

    sealed class Part { public Model Model = null!; public int First, Object; public bool Wanted; }

    readonly Scene _scene;
    readonly Func<string, string> _paint;
    readonly Part _right, _left;
    readonly Part? _orcRight, _orcLeft, _grenade;
    readonly Part[] _weapons = new Part[5], _cases, _arrows = new Part[6];
    readonly Arrow[] _flying = new Arrow[6];
    readonly Smoke[] _smoke = new Smoke[48];
    readonly Random _luck = new(5);
    int _nextSmoke, _nextArrow;
    float _hot;
    Vector3 _eye;

    /// <summary>From the eye, along the world's axes, at true size.</summary>
    struct Smoke { public Vector3 At, Speed; public float Age, Life, Size, Thick; }

    struct Arrow { public Vector3 At, Speed; public float Left; }

    public readonly Rig Rig;
    /// <summary>Where shots seem to leave from, in the world.</summary>
    public Vector3 Muzzle { get; private set; }

    /// <param name="scene">With its characters already in it.</param>
    /// <param name="folder">ArmR.bytes and the other models; their pictures are maps in firstperson/.</param>
    /// <param name="paint">Another map in place of firstperson/NAME, for a look on trial.</param>
    public HandsView(Scene scene, string folder, Func<string, string>? paint = null)
    {
        (_scene, Rig, _paint) = (scene, new Rig(folder, scene.Has("firstperson/Orc_col")), paint ?? (name => "firstperson/" + name));
        scene.OwnBones = scene.Bones.Length;
        uint arms = Pictures("Arm");
        (_right, _left) = (Add(Rig.Right, arms), Add(Rig.Left, arms));
        if (Rig.OrcRight != null)
        {
            uint orc = Pictures("Orc");
            (_orcRight, _orcLeft) = (Add(Rig.OrcRight, orc), Add(Rig.OrcLeft!, orc));
        }
        if (Rig.Grenade != null && scene.Has("firstperson/Grenade_col")) _grenade = Add(Rig.Grenade, Pictures("Grenade"));
        for (int i = 1; i < _weapons.Length; i++) if (Rig.Has((Held)i)) { var m = Rig.ModelOf((Held)i); _weapons[i] = Add(m, Pictures(m.Name)); }
        uint brass = scene.Material(Scene.Painted, Vector4.One, Scene.None, Scene.None, 0, Scene.None);
        _cases = new Part[Rig.Cases.Length];
        for (int i = 0; i < _cases.Length; i++) _cases[i] = Add(Rig.CaseModel, brass);
        var arrow = Rig.ModelOf(Held.Bow).Only("Arrow");
        uint wood = Pictures("Bow");
        for (int i = 0; i < _arrows.Length; i++) _arrows[i] = Add(arrow, wood, 0);
    }

    /// <summary>For looks only: an arrow leaves the bow at this speed and is gone after <paramref name="seconds"/>.</summary>
    public void Loose(in Eye eye, Vector3 speed, float seconds)
    {
        var p = Rig.WeaponBones[0].P;
        _flying[_nextArrow] = new() { At = eye.At + eye.Right * p.X + eye.Up * (p.Y + 0.07f) + eye.Ahead * p.Z, Speed = speed, Left = seconds };
        _nextArrow = (_nextArrow + 1) % _flying.Length;
    }

    /// <summary>The grenade of these hands as a still shape with its pictures, for when it has left them.</summary>
    public (Raw shape, uint material)? Ball()
    {
        if (_grenade == null) return null;
        var m = Rig.Grenade!;
        return (new(m.At, m.Normal, [.. m.Uv.Select(uv => new Vector2(uv.X, 1 - uv.Y))], m.Triangles), Pictures("Grenade"));
    }

    uint Pictures(string name) => _scene.Material(Scene.Clothed, Vector4.One, _scene.Map(_paint(name + "_col"), true), _scene.Map(_paint(name + "_nrm"), false), 0, _scene.Map(_paint(name + "_mask"), false));

    readonly Dictionary<Model, Shape> _shapes = [];

    Part Add(Model m, uint material, uint flags = Scene.NoShadow | Scene.OwnView)
    {
        if (!_shapes.TryGetValue(m, out var shape))
        {
            var uv = new Vector2[m.At.Length];
            var skin = new (uint bones, uint weights)[uv.Length];
            for (int i = 0; i < uv.Length; i++)
            {
                // colour and masks as whole numbers in place of a spot on the maps: the kind Painted
                uv[i] = m.Pictures ? new(m.Uv[i].X, 1 - m.Uv[i].Y) : new(m.Colour[i] & 0xffffff, m.Surface[i] & 0xff | (m.Colour[i] >> 24) << 8 | (m.Surface[i] >> 8 & 0xff) << 16);
                uint w = m.Weights[i];
                skin[i] = (m.BoneOf[i], Characters.Weights(new(w & 255, w >> 8 & 255, w >> 16 & 255, w >> 24)));
            }
            _shapes[m] = shape = _scene.Hung(new(m.At, m.Normal, uv, m.Triangles), skin);
        }
        var p = new Part { Model = m, First = _scene.Bones.Length, Object = _scene.Objects.Count };
        Array.Resize(ref _scene.Bones, p.First + m.Bones.Length);
        for (int i = 0; i < m.Bones.Length; i++) _scene.Bones[p.First + i] = Scene.Rows(Pose.Still);
        _scene.Place(shape, material, Pose.Still, Scene.None, 0, flags, (uint)p.First);
        return p;
    }

    void Put(Part p, ReadOnlySpan<Rigid> bones)
    {
        p.Wanted = true;
        for (int i = 0; i < bones.Length; i++) Put(p, i, in bones[i]);
    }

    void Put(Part part, int bone, in Rigid r, float longer = 1, float wider = 1)
    {
        var p = Pose.Turned(r.Q, r.P);
        if (longer != 1 || wider != 1) p = p with { Right = p.Right * wider, Up = p.Up * wider, Ahead = p.Ahead * longer };
        _scene.Bones[part.First + bone] = Scene.Rows(p with { At = r.P - p.Turn(part.Model.Heads[bone]) });
    }

    /// <summary>One frame: moves the hands and puts everything in front of the eye. The renderer's lamps and sparks get the flash.</summary>
    public void Step(in ViewFrame frame, in BowFrame bow, in Eye eye, Renderer renderer)
    {
        Rig.Step(in frame, in bow, new Look { At = eye.At, Right = eye.Right, Up = eye.Up, Ahead = eye.Ahead });
        foreach (var p in _cases) p.Wanted = false;
        foreach (var p in _weapons) if (p != null) p.Wanted = false;
        _right.Wanted = _left.Wanted = false;
        if (_orcRight != null) _orcRight.Wanted = _orcLeft!.Wanted = false;
        if (_grenade != null && (_grenade.Wanted = Rig.GrenadeShown)) Put(_grenade, 0, Rig.GrenadeAt);
        if (Rig.Holding != Held.Nothing)
        {
            Put(Rig.Thick ? _orcRight! : _right, Rig.RightBones); Put(Rig.Thick ? _orcLeft! : _left, Rig.LeftBones);
            Put(_weapons[(int)Rig.Holding], Rig.WeaponBones);
        }
        float wide = 1 / eye.Fy / MathF.Tan(OwnFov * MathF.PI / 360);
        var root = new Pose(eye.Right * (wide * Shrink), eye.Up * (wide * Shrink), eye.Ahead * Shrink, eye.At);
        // things in the air keep to the world's axes: seen from the eye, they turn as it turns
        var turn = Quaternion.Conjugate(Rigid.Look(eye.Ahead, eye.Up));
        for (int i = 0; i < _cases.Length; i++)
        {
            ref readonly var c = ref Rig.Cases[i];
            if (!(_cases[i].Wanted = c.Left > 0)) continue;
            Put(_cases[i], 0, new Rigid(Vector3.Transform(c.At, turn), Quaternion.Normalize(turn * c.Turn)), c.Length, c.Width);
        }

        var rows = Scene.Rows(root);
        var objects = CollectionsMarshal.AsSpan(_scene.Objects);
        var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList);
        void Show(Part p, Span<Placed> objects, Span<Bounds> bounds, Vector3 at)
        {
            ref var o = ref objects[p.Object];
            (o.X, o.Y, o.Z) = (rows.X, rows.Y, rows.Z);
            bounds[p.Object].Sphere = new(at, p.Wanted ? 1.5f : -1e9f);
        }
        Show(_right, objects, bounds, eye.At); Show(_left, objects, bounds, eye.At);
        if (_orcRight != null) { Show(_orcRight, objects, bounds, eye.At); Show(_orcLeft!, objects, bounds, eye.At); }
        if (_grenade != null) Show(_grenade, objects, bounds, eye.At);
        foreach (var p in _weapons) if (p != null) Show(p, objects, bounds, eye.At);
        foreach (var p in _cases) Show(p, objects, bounds, eye.At);

        for (int i = 0; i < _arrows.Length; i++)
        {
            ref var a = ref _flying[i];
            a.Left -= frame.Dt;
            bool flies = a.Left > 0;
            if (flies)
            {
                a.Speed.Y -= 9.8f * frame.Dt; a.At += a.Speed * frame.Dt;
                _scene.Bones[_arrows[i].First] = Scene.Rows(Pose.Turned(Rigid.Look(a.Speed, Vector3.UnitY), a.At));
            }
            bounds[_arrows[i].Object].Sphere = new(flies ? a.At : eye.At, flies ? 1 : -1e9f);
        }

        Muzzle = root.Move(Rig.Muzzle.P);
        Shine(in frame, in eye, root, wide, turn, renderer);
    }

    float Any(float a, float b) => a + (b - a) * _luck.NextSingle();

    void Shine(in ViewFrame f, in Eye eye, Pose root, float wide, Quaternion turn, Renderer renderer)
    {
        Vector3 World(in Eye e, Vector3 v) => e.Right * v.X + e.Up * v.Y + e.Ahead * v.Z;
        var moved = eye.At - _eye;
        _eye = eye.At;
        bool gun = Rig.Holding is not (Held.Nothing or Held.Bow);
        Vector3 along = Rig.Muzzle.Direction(Vector3.UnitZ);

        // ---- smoke: a puff with each shot, a thread from the hot muzzle after a burst
        _hot = MathF.Max(0, MathF.Min(_hot + 0.16f * f.Shots, 1) - f.Dt * 0.22f);
        if (gun)
        {
            for (int s = 0; s < f.Shots; s++)
                for (int i = 0; i < 3; i++)
                    Puff(World(eye, Rig.Muzzle.P + along * Any(0, 0.05f)), World(eye, along * Any(0.5f, 2.4f)) + new Vector3(Any(-0.25f, 0.25f), Any(0.0f, 0.4f), Any(-0.25f, 0.25f)), Any(0.30f, 0.55f), 0.020f, 0.16f * (1 - 0.7f * Rig.Aimed));
            if (f.Shots == 0 && _hot > 0.25f && _luck.NextSingle() < f.Dt * 26) Puff(World(eye, Rig.Muzzle.P), new(Any(-0.03f, 0.03f), Any(0.16f, 0.26f), Any(-0.03f, 0.03f)), Any(0.6f, 1.0f), 0.004f, 0.17f * _hot);
        }
        foreach (ref var s in _smoke.AsSpan())
        {
            if (s.Age >= s.Life) continue;
            s.Age += f.Dt;
            s.Speed *= MathF.Exp(-5.5f * f.Dt); s.Speed.Y += 0.35f * f.Dt;
            s.At += s.Speed * f.Dt - moved;
            float k = s.Age / s.Life, thick = s.Thick * MathF.Min(1, k * 8) * (1 - k) * (1 - k);
            if (k >= 1) continue;
            float size = s.Size + 0.16f * MathF.Sqrt(s.Age) * (s.Size > 0.01f ? 1 : 0.32f);
            Spark(renderer, root.Move(Vector3.Transform(s.At, turn)), default, size * wide * Shrink, 1, new Vector3(0.30f, 0.28f, 0.26f) * thick, thick);
        }

        // ---- the flash: a white core, a tongue ahead and short ones to the sides, never the same twice
        if (!gun || Rig.Flash <= 0) return;
        float lit = Rig.Flash, big = Rig.FlashSize * (0.55f + 0.45f * lit), bright = lit * lit * (renderer.Fine != null ? 0.3f : 1) * (1 - 0.45f * Rig.Aimed);      // the finer lighting adds a glow of its own
        Vector3 at = Rig.Muzzle.P, up = Rig.Muzzle.Direction(Vector3.UnitY), side = Rig.Muzzle.Direction(Vector3.UnitX);
        void Tongue(Vector3 way, float length, float width, Vector3 colour)
        {
            Vector3 a = root.Move(at), b = root.Move(at + way * length);
            Spark(renderer, a, b - a, width * wide * Shrink, 1, colour * bright, 0);
        }
        Tongue(default, 0, big * 1.05f, new Vector3(1.5f, 0.60f, 0.15f));
        Tongue(along, big * 0.25f, big * 0.42f, new Vector3(15, 9, 3.8f));
        Tongue(along, big * 1.7f, big * 0.26f, new Vector3(12, 5.6f, 1.6f));
        // three or four licks through the slots of the brake: short, thick and uneven, so that it never looks like a star
        float spin = Rig.FlashSeed * MathF.Tau;
        for (int i = 0; i < 4; i++)
        {
            float a = spin + i * 1.7f + MathF.Sin(spin * 7 + i * 3.1f) * 0.5f, k = MathF.Abs(MathF.Sin(spin * 5 + i * 1.9f));
            if (k < 0.25f) continue;
            Tongue(side * MathF.Cos(a) + up * MathF.Sin(a) + along * 0.8f, big * (0.25f + 0.50f * k), big * (0.13f + 0.08f * k), new Vector3(8, 3.4f, 0.9f));
        }
        renderer.Lamps.Add(new() { At = eye.At + World(eye, at + along * 0.08f), Range = 7, Colour = new Vector3(1, 0.48f, 0.15f) * (9 * lit), Closest = 0.15f });
    }

    void Puff(Vector3 at, Vector3 speed, float life, float size, float thick)
    {
        _smoke[_nextSmoke] = new() { At = at, Speed = speed, Life = life, Size = size, Thick = thick };
        _nextSmoke = (_nextSmoke + 1) % _smoke.Length;
    }

    static void Spark(Renderer r, Vector3 at, Vector3 tail, float size, float soft, Vector3 colour, float cover) =>
        r.Sparks.Add(new() { X = at.X, Y = at.Y, Z = at.Z, DX = tail.X, DY = tail.Y, DZ = tail.Z, Size = size, Soft = soft, R = colour.X, G = colour.Y, B = colour.Z, A = cover });
}
