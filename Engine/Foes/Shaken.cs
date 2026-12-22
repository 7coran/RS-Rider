using System.Numerics;
using static System.MathF;

namespace Sapien.Foes;

/// <summary>
/// What hits do to a body that stays on its feet: the shoulder that was shot goes back, the head snaps, a struck arm swings away with what it
/// holds, a knee gives for a moment. Springs that come back by themselves; many hits in a row add up to no more than a body can give.
/// </summary>
struct Shaken
{
    /// <summary>One spring. <see cref="Kick"/> makes it reach about as far as it is told, never beyond its limit however often.</summary>
    struct Spring
    {
        public float At; float _speed;
        public void Kick(float far, float hz, float limit) => _speed += far * hz * 13f * Math.Clamp(1f - At * Sign(far) / limit, 0f, 1f);
        public void Step(float dt, float hz, float limit)
        {
            float w = hz * 2f * PI;
            for (float left = dt; left > 1e-5f; left -= 1f / 120f)
            {
                float h = Math.Min(left, 1f / 120f);
                _speed += (-w * w * At - 1.1f * w * _speed) * h; At += _speed * h;
            }
            if (Abs(At) > limit) { At = limit * Sign(At); _speed *= 0.5f; }
        }
    }

    Spring _twist, _lean, _side, _nod, _shake, _tip, _kneeL, _kneeR, _goX, _goZ, _rx, _ry, _rz, _lx, _ly, _lz;
    const float Trunk = 2.3f, Head = 2.8f, Knee = 1.9f, Hand = 2.2f;

    /// <summary>The chest in degrees: to the right, forward, tipped to its right.</summary>
    public readonly float Twist => _twist.At;
    public readonly float Lean => _lean.At;
    public readonly float Side => _side.At;
    /// <summary>The head on top of that.</summary>
    public readonly float Nod => _nod.At;
    public readonly float Shake => _shake.At;
    public readonly float Tip => _tip.At;
    /// <summary>The hips go down by this share of a leg.</summary>
    public readonly float Sink => Math.Max(0f, _kneeL.At) + Math.Max(0f, _kneeR.At);
    /// <summary>The hips go over the weak leg.</summary>
    public readonly float Over => Math.Max(0f, _kneeR.At) - Math.Max(0f, _kneeL.At);
    /// <summary>The hips are pushed off their feet: to the right and ahead, in shares of a leg.</summary>
    public readonly Vector2 Gives => new(_goX.At, _goZ.At);
    /// <summary>The hands, in arm lengths.</summary>
    public readonly Vector3 Right => new(_rx.At, _ry.At, _rz.At);
    public readonly Vector3 Left => new(_lx.At, _ly.At, _lz.At);

    public void Step(float dt)
    {
        _twist.Step(dt, Trunk, 28f); _lean.Step(dt, Trunk, 18f); _side.Step(dt, Trunk, 14f);
        _nod.Step(dt, Head, 40f); _shake.Step(dt, Head, 34f); _tip.Step(dt, Head, 24f);
        _kneeL.Step(dt, Knee, 0.2f); _kneeR.Step(dt, Knee, 0.2f);
        _goX.Step(dt, Knee, 0.12f); _goZ.Step(dt, Knee, 0.12f);
        _rx.Step(dt, Hand, 0.3f); _ry.Step(dt, Hand, 0.3f); _rz.Step(dt, Hand, 0.3f); _lx.Step(dt, Hand, 0.35f); _ly.Step(dt, Hand, 0.35f); _lz.Step(dt, Hand, 0.35f);
    }

    /// <param name="part">The bone the hit is nearest to.</param>
    /// <param name="at">Where, from the middle of the chest, in body heights: right, up, ahead.</param>
    /// <param name="way">Which way it goes, in the body's own space.</param>
    /// <param name="hard">0 a scratch to 1 as much as this body stands without falling.</param>
    /// <param name="loose">Less than 1 for a body that holds itself stiff.</param>
    public void Hit(Bone part, Vector3 at, Vector3 way, float hard, float loose)
    {
        float k = (0.45f + 0.55f * hard) * loose;
        // a push off the middle turns the chest; one high up bends it back, one in the belly folds it over
        float turns = at.Z * way.X - at.X * way.Z, high = Math.Clamp(0.75f + at.Y * 8f, -0.6f, 1.2f);
        float trunk = part is Bone.Head or Bone.Neck ? 0.45f : part >= Bone.UpperLegL ? 0.35f : part is >= Bone.ShoulderL and <= Bone.HandR ? 0.8f : 1f;
        _twist.Kick(Math.Clamp(turns * 200f, -19f, 19f) * k * trunk, Trunk, 28f);
        _lean.Kick((way.Z * 12f * high + 5f * (high < 0f ? 1f : 0f)) * k * trunk, Trunk, 18f);
        _side.Kick(way.X * 9f * k * trunk, Trunk, 14f);
        _goX.Kick(way.X * 0.07f * k, Knee, 0.12f); _goZ.Kick(way.Z * 0.08f * k, Knee, 0.12f);
        // the head stays behind when the chest goes, and snaps when it is hit itself
        float head = part is Bone.Head or Bone.Neck ? 1f : -0.3f * trunk;
        _nod.Kick(way.Z * 30f * k * head, Head, 40f); _tip.Kick(way.X * 22f * k * head, Head, 24f);
        if (head > 0f) _shake.Kick(Math.Clamp(turns * 300f, -22f, 22f) * k, Head, 34f);
        switch (part)
        {
            case Bone.ShoulderR or Bone.UpperArmR or Bone.LowerArmR or Bone.HandR: Swing(ref _rx, ref _ry, ref _rz, way * (part == Bone.ShoulderR ? 0.14f : 0.3f) * k); break;
            case Bone.ShoulderL or Bone.UpperArmL or Bone.LowerArmL or Bone.HandL: Swing(ref _lx, ref _ly, ref _lz, way * (part == Bone.ShoulderL ? 0.15f : 0.34f) * k); break;
            case >= Bone.UpperLegL and <= Bone.ToeL: _kneeL.Kick(0.12f * k, Knee, 0.2f); break;
            case >= Bone.UpperLegR: _kneeR.Kick(0.12f * k, Knee, 0.2f); break;
            default: Swing(ref _rx, ref _ry, ref _rz, way * 0.05f * k); Swing(ref _lx, ref _ly, ref _lz, way * 0.06f * k); break;
        }
    }

    static void Swing(ref Spring x, ref Spring y, ref Spring z, Vector3 by) { x.Kick(by.X, Hand, 0.3f); y.Kick(by.Y - 0.25f * by.Length(), Hand, 0.3f); z.Kick(by.Z, Hand, 0.3f); }
}
