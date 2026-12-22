using System.Numerics;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.Foes;
using Sapien.Mobs;
using Sapien.Skills;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>Creatures of <see cref="FoeStage"/> as a player sees them, in the dungeon or on a street: each in its pose, with a finished body or in plain shapes.</summary>
sealed class FoeView((uint dark, uint pale, uint wood, uint glow) tones, ISolids solids)
{
    /// <summary>Farther than this nothing of them is drawn.</summary>
    const float Far = 90f;

    /// <summary>How often creatures did each thing, by <see cref="FoeEventKind"/>: what a scripted run reports.</summary>
    public readonly int[] Heard = new int[32];
    /// <summary>Finished bodies. None: plain shapes.</summary>
    public FoeBodies? Bodies { get; init; }

    readonly Dictionary<int, FoeFigure> _figures = [];
    readonly List<int> _left = [];
    int _held;
    float _hold;

    /// <summary>This one stays as it is for a moment: the blow that killed it is seen before it falls.</summary>
    public void Hold(int body, float seconds) => (_held, _hold) = (body, seconds);

    /// <summary>A blow or a round that hurt one: it gives there, and the last one decides how it falls.</summary>
    public void Struck(int foe, in Note n) { if (_figures.TryGetValue(foe, out var f)) f.Struck(n.At, n.Way, n.Amount, n.Skill); }

    /// <summary>Which bone a point on a creature goes along with, and where from it.</summary>
    public bool Pin(int foe, Vector3 at, out int bone, out Vector3 from)
    {
        (bone, from) = (-1, default);
        if (!_figures.TryGetValue(foe, out var f)) return false;
        var local = Maths.Turn(-f.Yaw, at - f.Place);
        float near = float.MaxValue;
        for (int b = 0; b < FoeRig.Bones; b++) if (Vector3.DistanceSquared(f.At[b], local) is var d && d < near) (near, bone) = (d, b);
        if (bone < 0) return false;
        from = local - f.At[bone];
        return true;
    }
    public bool Where(int foe, int bone, Vector3 from, out Vector3 at)
    {
        at = default;
        if (!_figures.TryGetValue(foe, out var f)) return false;
        at = f.Place + Maths.Turn(f.Yaw, f.At[bone] + from);
        return true;
    }

    /// <summary>Every creature near, bone by bone, in the pose its blows and hits are reckoned with.</summary>
    /// <param name="eye">Where the picture is taken from.</param>
    public void Draw(Boxes boxes, IReadOnlyList<BodyNews> others, Vector3 eye, double shown, float dt)
    {
        _hold -= dt;
        _left.Clear();
        _left.AddRange(_figures.Keys);
        Bodies?.Begin();
        foreach (var o in others)
        {
            if (o.Foe.Id == 0) continue;
            _left.Remove(o.Foe.Id);
            if (!_figures.TryGetValue(o.Foe.Id, out var f)) _figures[o.Foe.Id] = f = new(FoeRig.All[o.Foe.Kind], o.Foe.Id) { Solids = solids };
            if (o.Id == _held && _hold > 0f) { }
            else f.Update(in o.Foe, (float)shown, dt, o.Feet, o.Yaw);
            if (Vector3.DistanceSquared(o.Feet, eye) > Far * Far) continue;
            if (o.Foe is { State: MobState.Windup, Shape: AttackShape.Bolt } && f.Rig.Weapon == "rifle") Glint(boxes, f, eye, (float)(o.Foe.Strike - shown) / FoeWorld.Hz);
            if (Bodies != null && Bodies.Show(o.Foe.Id, f)) continue;
            Vector3 Out(int bone) => f.Place + Maths.Turn(f.Yaw, f.At[bone]);
            float wide = FoeShape.Build(o.Foe.Kind).wide;
            uint tone = FoeCast.Of(o.Foe.Kind).Faction == Faction.Smugglers ? tones.wood : tones.pale;
            for (int b = 0; b < FoeRig.Bones; b++)
            {
                int p = f.Rig.Parent[b];
                if (p < 0) continue;
                bool trunk = (Bone)b is Bone.Spine or Bone.Chest or Bone.Neck;
                boxes.Stick(Out(p), Out(b), trunk ? wide * 1.3f : wide * 0.42f, tone);
            }
            var head = Out((int)Bone.Head);
            boxes.Put(Pose.Yaw(f.Yaw, head + Vector3.UnitY * 0.1f), new(0.19f, 0.25f, 0.21f), tone);
            if (f.Rig.Weapon != null) boxes.Stick(f.OnWeapon(-0.15f, 0f), f.OnWeapon(0.75f, 0f), 0.05f, tones.dark);
        }
        Bodies?.End();
        foreach (int id in _left) _figures.Remove(id);
    }

    /// <summary>The sun on the glass of a long rifle, for whoever stands before it: a glimmer while it is aimed, a star in the last half second before the shot.</summary>
    /// <param name="left">Seconds to the shot.</param>
    void Glint(Boxes boxes, FoeFigure f, Vector3 eye, float left)
    {
        Vector3 at = f.OnWeapon(GlassAhead, GlassUp), to = eye - at;
        float far = to.Length();
        if (far < 0.5f) return;
        to /= far;
        float faces = Vector3.Dot(Maths.Unit(f.OnWeapon(1f, 0f) - f.OnWeapon(0f, 0f)), to);
        if (faces < 0.7f) return;
        float star = left < StarFor ? MathF.Sin(MathF.Min(1f, (StarFor - left) / 0.16f) * MathF.PI / 2f) : 0.22f + 0.08f * MathF.Sin(left * 40f);
        // As large in the picture from far off as from near: it is a warning.
        float size = star * (0.1f + 0.016f * far), thin = 0.012f + 0.0022f * far * star;
        Vector3 right = Maths.Unit(Vector3.Cross(Vector3.UnitY, to)), up = Vector3.Cross(to, right);
        at += to * 0.06f;
        boxes.Stick(at - right * size, at + right * size, thin, tones.glow);
        boxes.Stick(at - up * size * 0.7f, at + up * size * 0.7f, thin, tones.glow);
        Vector3 one = (right + up) * size * 0.3f, other = (right - up) * size * 0.3f;
        boxes.Stick(at - one, at + one, thin * 1.6f, tones.glow);
        boxes.Stick(at - other, at + other, thin * 1.6f, tones.glow);
    }

    /// <summary>Where the glass sits on the rifle, metres along it and over it, and how long before the shot it blazes.</summary>
    const float GlassAhead = 0.3f, GlassUp = 0.09f, StarFor = 0.5f;
}
