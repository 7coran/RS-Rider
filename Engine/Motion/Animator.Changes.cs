using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Out of one kind of movement into another. A new kind starts at once and whole, and what was showing in the frame before is laid over it and
/// fades, bone by bone: so nothing jumps and nothing passes through a plain stance on the way.
/// </summary>
public sealed partial class Animator
{
    const Is NoClip = Is.OnWall | Is.Sliding | Is.Grappling | Is.Riding | Is.Hanging | Is.Flipping | Is.Climbing | Is.OnRail | Is.Downed | Is.WindingUp | Is.Coiled;
    /// <summary>Seconds the hands take to where the old weapon goes, and back with the new one.</summary>
    const float SwapOut = 0.2f, SwapBack = 0.32f;

    /// <summary>Notices another kind of movement and starts carrying the last pose over into it.</summary>
    bool Change(ref Actor.Memory m, Is kind)
    {
        bool dash = _f.Dashing && !m.WasDashing, other = kind != m.Kind || _f.Trick != m.Trick;
        if (other || dash)
            // into something sudden quickly, back into running with time; down on a knee and up from it is heavy
            Over(ref m, dash ? 0.12f : (kind & Is.Downed) != 0 ? 0.32f : (m.Kind & Is.Downed) != 0 && m.Move < 0.5f ? 0.55f : (m.Kind & Is.Sliding) != 0 && kind == 0 ? 0.36f : _f.Trick is Trick.Strike or Trick.Bounce ? 0.08f : _f.Trick != Trick.None ? 0.17f : kind != 0 ? 0.16f : 0.24f);
        // a roll ends low over the left foot with the right one pushing off: the run goes on from there
        if (m.Trick == Trick.Roll && _f.Trick == Trick.None && _f.Grounded) _a.Phase = 0.08f;
        // out of a slide he rises over the bent leg, the stretched one in front
        if ((m.Kind & Is.Sliding) != 0 && kind == 0 && _f.Grounded) _a.Phase = 0f;
        (m.Kind, m.Trick) = (kind, _f.Trick);
        return other;
    }

    static void Over(ref Actor.Memory m, float seconds) { if (m.Posed) (m.Changed, m.OverSeconds) = (true, seconds); }

    /// <summary>What is left of the last kind of movement, over the pose made for this one.</summary>
    void Carry(ref Actor.Memory m, Span<Quaternion> turns, Span<Vector3> at)
    {
        if (m.Changed)
        {
            for (int i = 0; i < Bone.Count; i++) _a.Over[i] = Quaternion.Conjugate(turns[i]) * _a.Last[i];
            (m.OverHips, m.OverAge, m.Changed) = (m.LastHips - at[0], 0f, false);
        }
        if (m.OverAge < m.OverSeconds)
        {
            float left = 1f - Smooth(m.OverAge / m.OverSeconds);
            for (int i = 0; i < Bone.Count; i++) turns[i] = Quaternion.Normalize(turns[i] * Part(_a.Over[i], left));
            Fit.Place(_body, turns, at[0] + m.OverHips * left, at);
            m.OverAge += _f.Dt;
        }
        turns[..Bone.Count].CopyTo(_a.Last);
        m.Posed = true;
    }

    /// <summary>
    /// Another weapon: the hands put the old one away low at the side and come up with the new one. The game doesn't wait for it, so neither does he:
    /// when a hand acts with the new weapon it is there at once.
    /// </summary>
    void Rearm(ref Actor.Memory m, ref State s, float dt)
    {
        if (!m.Armed) (m.Main, m.Off, m.Armed, m.SwapAge) = (s.Main, s.Off, true, 10f);
        m.SwapAge += dt;
        if (s.Main == m.Main && s.Off == m.Off) return;
        if (m.SwapAge > SwapOut + SwapBack) m.SwapAge = 0f;
        if (m.SwapAge < SwapOut && s.MainHand.Act == Act.None && s.OffHand.Act == Act.None && (s.Is & Is.Dead) == 0)
        {
            (s.Main, s.Off) = (m.Main, m.Off);
            s.Is &= ~Is.Aiming;
            return;
        }
        (m.Main, m.Off, m.SwapAge) = (s.Main, s.Off, s.MainHand.Act == Act.None && s.OffHand.Act == Act.None ? SwapOut : 10f);
        _a.Strokes.Stop();
        _a.Holding = Hold.Memory.Fresh;
        m.Swapped = m.Posed;
        Over(ref m, 0.13f);
    }

    /// <summary>The hands on their way down to the side and up again.</summary>
    void Stow(ref Actor.Memory m, Span<Quaternion> turns, Span<Vector3> at, float live)
    {
        Reachback(ref m, turns, at, live);
        const float Rest = 0.16f;
        var arms = turns.Slice(Bone.ShoulderL, 8);
        if (m.Swapped)
        {
            for (int i = 0; i < 8; i++) _a.OverArms[i] = Quaternion.Conjugate(arms[i]) * _a.LastArms[i];
            (m.Swapped, m.ArmsAge) = (false, 0f);
        }
        if (m.ArmsAge < Rest)
        {
            float left = 1f - Smooth(m.ArmsAge / Rest);
            for (int i = 0; i < 8; i++) arms[i] = Quaternion.Normalize(arms[i] * Part(_a.OverArms[i], left));
            Fit.Place(_body, turns, at[0], at);
            m.ArmsAge += _f.Dt;
        }
        arms.CopyTo(_a.LastArms);
    }

    void Reachback(ref Actor.Memory m, Span<Quaternion> turns, Span<Vector3> at, float live)
    {
        if (m.SwapAge >= SwapOut + SwapBack || live <= 0f) return;
        float w = (m.SwapAge < SwapOut ? Smooth(m.SwapAge / SwapOut) : 1f - Smooth((m.SwapAge - SwapOut) / SwapBack)) * live;
        if (w <= 0.001f) return;
        // both arms go down to the sides, the weapon behind the thigh, where one is put away and the other taken
        float share = MathF.Min(1f, w * 1.1f);
        for (int side = 0; side < 2; side++)
        {
            bool holds = side == (m.Main == Held.Bow ? 0 : 1);
            float sign = side == 0 ? -1f : 1f;
            int arm = Bone.Arm(side) + 1;
            var up = turns[Bone.Chest] * X((holds ? 26f : -8f) * w) * Z(sign * 15f * w);
            var fore = up * X((holds ? -34f : -22f) * w);
            for (int i = 0; i < 3; i++) turns[arm + i] = Mix(turns[arm + i], (i == 0 ? up : fore) * _neutral.Turns[arm + i] * _body.Align[arm + i], share);
        }
        Fit.Place(_body, turns, at[0], at);
    }
}
