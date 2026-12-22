using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>The world under somebody's feet, as the animation asks for it. Without one everybody stands on a plain floor at <see cref="State.At"/>.</summary>
public interface IGround
{
    /// <summary>The highest ground on the way straight down from <paramref name="from"/>, at most <paramref name="deep"/> metres below it.</summary>
    bool Under(Vector3 from, float deep, out float height, out Vector3 normal);
}

/// <summary>
/// Puts the feet of a finished pose on the real ground: each foot at the height and slope of what is under it, the hips as low as the lower foot
/// needs, and the body up a step in a short moment instead of at once. A planted foot stays where it is in the world, so its ground is asked for once.
/// </summary>
static class Footing
{
    /// <summary>How far above and below the soles ground is looked for, and the steepest a foot leans, as shares of the leg and as the normal's height.</summary>
    const float Most = 0.45f, Steepest = 0.72f;
    /// <summary>What sticks out this far over the slope under a foot is a step.</summary>
    const float Step = 0.035f;

    internal struct Foot { public Vector3 Asked, Normal, Tilt; public float Found, Late; }
    internal struct Memory { public bool On; public float Was, Height, Climb, Drop, Grade; public Foot Left, Right; }

    public static void Stand(Body body, ref Memory m, IGround ground, in State s, float weight, Span<Quaternion> turns, Span<Vector3> at, float dt)
    {
        if (weight <= 0.01f) { m = default; return; }
        if (!m.On) { m = default; (m.Was, m.Height) = (s.At.Y, s.At.Y); }
        // the game takes steps at once: the body follows in a moment, but doesn't fall behind on a long climb
        const float Quick = 14f;
        if (dt * Quick > 0.5f) (m.Height, m.Climb) = (s.At.Y, 0f);
        else
        {
            m.Height += m.Climb * dt;
            float off = s.At.Y - m.Height;
            m.Height += off * 2f * Quick * dt;
            m.Climb += off * Quick * Quick * dt;
        }
        m.Height = Math.Clamp(m.Height, s.At.Y - 0.3f * body.Leg, s.At.Y + 0.3f * body.Leg);
        float late = m.Height - s.At.Y;
        bool rode = MathF.Abs(m.Was - s.At.Y) > 0.004f;
        m.Was = s.At.Y;

        var facing = Y(s.Yaw);
        float most = Most * body.Leg, need = 0f, grade = 0f;
        Span<Vector3> to = stackalloc Vector3[2];
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref f == 0 ? ref m.Left : ref m.Right;
            int up = Bone.Leg(f), ankle = up + 2, toe = up + 3;
            float clear = MathF.Min(at[ankle].Y - body.Rest[ankle].Y, at[toe].Y - body.Rest[toe].Y), planted = Clamp01(1.5f - clear / (0.06f * body.Leg));
            var place = s.At + Turn(facing, at[ankle]);
            place.Y = s.At.Y;
            float x = place.X - foot.Asked.X, z = place.Z - foot.Asked.Z;
            if (!m.On || rode || x * x + z * z > 0.015f * 0.015f)
            {
                float expected = foot.Found - (foot.Normal.X * x + foot.Normal.Z * z) / MathF.Max(foot.Normal.Y, 0.5f);
                foot.Asked = place;
                Ask(ground, place, most, out foot.Found, out foot.Normal);
                // the ball may be over the next step already
                var ahead = Turn(facing, at[toe] - at[ankle]) * 1.25f;
                Ask(ground, place + ahead with { Y = 0f }, most, out float there, out _);
                float slope = -(foot.Normal.X * ahead.X + foot.Normal.Z * ahead.Z) / foot.Normal.Y;
                if (there > foot.Found + slope + Step) (foot.Found, foot.Normal) = (there, Vector3.UnitY);
                // a slope is followed as it is, an edge in a moment
                if (m.On && MathF.Abs(foot.Found - expected) > Step * 0.5f) foot.Late += expected - foot.Found;
            }
            if (!m.On) (foot.Late, foot.Tilt) = (0f, foot.Normal);
            // quickly up, so that the toes clear the step; down only as fast as a leg stretches
            foot.Late = Math.Clamp(foot.Late * MathF.Exp((foot.Late < 0f ? -38f : -20f) * dt), -most, most);
            foot.Tilt = Lerp(foot.Tilt, foot.Normal, Ease(16f, dt));

            float raise = Math.Clamp(foot.Found + foot.Late - s.At.Y, -most, most) * weight;
            to[f] = at[ankle] + new Vector3(0f, raise, 0f);
            var v = at[up] + new Vector3(0f, late * weight, 0f) - to[f];
            float flat = v.X * v.X + v.Z * v.Z, reach = body.LegReach;
            // only what the ground asks for: a clip that stretches a leg further on the plain floor may
            float was = MathF.Max(0f, at[up].Y - at[ankle].Y - MathF.Sqrt(MathF.Max(0f, reach * reach - flat)));
            // the foot he pushes off with comes up on its toes rather than holding the body down
            var going = Turn(Quaternion.Conjugate(facing), new Vector3(s.Velocity.X, 0f, s.Velocity.Z));
            float speed = going.Length(), behind = speed > 0.3f ? (v.X * going.X + v.Z * going.Z) / (speed * body.Leg) : 0f;
            planted *= 1f - 0.8f * Smooth(behind / 0.3f);
            need = MathF.Max(need, planted * (v.Y - MathF.Sqrt(MathF.Max(0.2f * reach * reach, reach * reach - flat)) - was));
            var own = Turn(Quaternion.Conjugate(facing), foot.Normal);
            grade -= own.Z / own.Y * 0.5f;
        }
        // down at once would be seen; up again slowly, so that he goes downhill low instead of bobbing
        m.Drop = !m.On ? need : m.Drop + (need - m.Drop) * Ease(need > m.Drop ? 30f : 3.5f, dt);
        m.Grade = m.On ? Lerp(m.Grade, grade, Ease(6f, dt)) : grade;
        m.On = true;

        float shift = (late - m.Drop) * weight;
        if (MathF.Abs(shift) + MathF.Abs(to[0].Y - at[Bone.Leg(0) + 2].Y) + MathF.Abs(to[1].Y - at[Bone.Leg(1) + 2].Y) < 0.004f && m.Left.Tilt.Y + m.Right.Tilt.Y > 1.9995f) return;
        for (int i = 0; i < Bone.Count; i++) at[i].Y += shift;
        for (int f = 0; f < 2; f++)
        {
            int up = Bone.Leg(f), ankle = up + 2, toe = up + 3;
            var tilt = Turn(Quaternion.Conjugate(facing), Vector3.Normalize(f == 0 ? m.Left.Tilt : m.Right.Tilt));
            // never closer to the hip than a knee bends
            to[f].Y = MathF.Min(to[f].Y, at[up].Y - 0.4f * body.LegReach);
            Fit.Limb(body, turns, at, up, to[f], Turn(turns[up], Vector3.UnitZ) * 0.12f);
            var lean = Part(FromTo(Vector3.UnitY, tilt), weight);
            turns[ankle] = lean * turns[ankle];
            turns[toe] = lean * turns[toe];
            at[toe] = at[ankle] + Turn(turns[ankle], body.Rest[toe] - body.Rest[ankle]);
        }
    }

    static void Ask(IGround ground, Vector3 place, float most, out float height, out Vector3 normal)
    {
        if (!ground.Under(place + new Vector3(0f, most, 0f), 2f * most, out height, out normal)) (height, normal) = (place.Y, Vector3.UnitY);
        if (normal.Y < Steepest) normal = Vector3.UnitY;
    }
}
