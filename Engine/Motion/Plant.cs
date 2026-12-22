using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Whoever stands and turns keeps his feet where they are: hips and trunk go round over them, and once the feet are too far behind, one after the
/// other steps after. What is kept is how far each foot is behind the pose, so a stance that moves its feet by itself still may.
/// </summary>
static class Plant
{
    /// <summary>Degrees the feet let the body turn before they follow, and the most they are ever behind; when he has stopped turning they tidy up what is over the last.</summary>
    const float Late = 38f, Most = 72f, Tidy = 14f;
    const float StepSeconds = 0.27f, Rest = 0.16f;

    internal struct Foot
    {
        /// <summary>Behind the pose: degrees, and metres in the world.</summary>
        public float Turn; public Vector3 Off;
        /// <summary>0 to 1 through a step, below 0 for none, and what it started from.</summary>
        public float Step, FromTurn; public Vector3 From;
        /// <summary>A step begins at nothing, so that a fresh memory is a standing one.</summary>
        public bool Steps;
    }
    internal struct Memory { public bool On; public float Yaw, Weight, Calm; public Vector3 At; public Foot Left, Right; }

    /// <summary>Returns the foot that came down in this frame, or -1.</summary>
    /// <param name="stands">He stands on both feet and nothing else moves them.</param>
    public static int Keep(Body body, ref Memory m, in State s, bool stands, Span<Quaternion> turns, Span<Vector3> at, float dt)
    {
        float turned = m.On ? Turned(m.Yaw, s.Yaw) : 0f;
        var moved = m.On ? (s.At - m.At) with { Y = 0f } : default;
        // put somewhere else
        if (moved.LengthSquared() > 1f) m = default;
        (m.Yaw, m.At) = (s.Yaw, s.At);
        m.Weight = Towards(m.Weight, stands ? 1f : 0f, dt / (stands ? 0.1f : 0.13f));
        if (m.Weight <= 0f) { (m.Left, m.Right, m.On, m.Calm) = (default, default, true, 0f); return -1; }
        m.On = true;
        m.Calm = MathF.Abs(turned) > 20f * dt ? 0f : m.Calm + dt;

        var facing = Y(s.Yaw);
        int landed = -1;
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref f == 0 ? ref m.Left : ref m.Right;
            if (foot.Steps)
            {
                foot.Step += dt / StepSeconds;
                float left = 1f - Smooth(foot.Step);
                (foot.Turn, foot.Off) = (foot.FromTurn * left, foot.From * left);
                if (foot.Step >= 1f) { foot.Steps = false; landed = f; }
                continue;
            }
            if (!stands) continue;
            var here = at[Bone.Leg(f) + 2] with { Y = 0f };
            foot.Off -= moved + Turn(facing, here) - Turn(Y(s.Yaw - turned), here);
            foot.Turn = Math.Clamp(foot.Turn - turned, -Most, Most);
            float far = foot.Off.Length(), limit = 0.42f * body.Leg;
            if (far > limit) foot.Off *= limit / far;
        }
        if (stands)
        {
            // the foot on the side he turns to goes first, the other when that one is nearly down
            int first = MathF.Abs(m.Left.Turn) + MathF.Abs(m.Right.Turn) > 1f ? (m.Left.Turn + m.Right.Turn < 0f ? 1 : 0) : m.Left.Off.LengthSquared() > m.Right.Off.LengthSquared() ? 0 : 1;
            for (int k = 0; k < 2; k++)
            {
                int f = k == 0 ? first : 1 - first;
                ref var foot = ref f == 0 ? ref m.Left : ref m.Right;
                ref var other = ref f == 0 ? ref m.Right : ref m.Left;
                if (foot.Steps || other.Steps && other.Step < 0.72f) continue;
                float behind = MathF.Max(MathF.Abs(foot.Turn), foot.Off.Length() / body.Leg * 130f);
                if (behind < (m.Calm > Rest || MathF.Abs(other.Turn) < 4f && m.Calm > 0f ? Tidy : Late)) continue;
                (foot.Steps, foot.Step, foot.FromTurn, foot.From) = (true, 0f, foot.Turn, foot.Off);
            }
        }

        float w = m.Weight;
        if (MathF.Abs(m.Left.Turn) + MathF.Abs(m.Right.Turn) < 0.3f && m.Left.Off.LengthSquared() + m.Right.Off.LengthSquared() < 1e-6f && !m.Left.Steps && !m.Right.Steps) return landed;

        // where the feet of the pose are, before the hips move
        Span<Vector3> to = stackalloc Vector3[2];
        Span<float> yaw = stackalloc float[2];
        Span<Quaternion> soles = stackalloc Quaternion[4];
        var local = Quaternion.Conjugate(facing);
        float lifted = 0f;
        for (int f = 0; f < 2; f++)
        {
            ref var foot = ref f == 0 ? ref m.Left : ref m.Right;
            int ankle = Bone.Leg(f) + 2;
            yaw[f] = foot.Turn * w;
            float up = foot.Steps ? MathF.Sin(MathF.PI * Clamp01(foot.Step)) : 0f, wide = MathF.Min(1f, (MathF.Abs(foot.FromTurn) + foot.From.Length() / body.Leg * 90f) / 45f);
            lifted += up * wide * (f == 0 ? -1f : 1f);
            to[f] = at[ankle] + Turn(local, foot.Off) * w + Vector3.UnitY * (0.13f * body.Leg * up * (0.35f + 0.65f * wide) * w);
            // the heel comes up first and the toes last
            var tip = X(24f * up * wide * (1f - foot.Step) * w);
            var turn = Y(yaw[f]) * tip;
            (soles[2 * f], soles[2 * f + 1]) = (turn * turns[ankle], turn * turns[ankle + 1]);
        }
        // the hips stay with the feet for a good part, lean over the one that stands, and give a little
        float with = (yaw[0] + yaw[1]) * 0.5f * 0.62f;
        var hips = at[0] + new Vector3(-lifted * 0.035f * body.Leg * w, -0.03f * body.Leg * MathF.Abs(lifted) * w - 0.04f * body.Leg * MathF.Min(1f, MathF.Abs(with) / 40f), 0f);
        // the middle between the feet carries him
        hips += Turn(local, (m.Left.Off + m.Right.Off) * 0.3f) * w;
        turns[0] = Y(with) * turns[0];
        turns[Bone.Spine] = Y(with * 0.45f) * turns[Bone.Spine];
        for (int f = 0; f < 2; f++) { int up = Bone.Leg(f); var q = Y((with + yaw[f]) * 0.5f); (turns[up], turns[up + 1]) = (q * turns[up], q * turns[up + 1]); }
        Fit.Place(body, turns, hips, at);
        for (int f = 0; f < 2; f++)
        {
            int up = Bone.Leg(f), ankle = up + 2;
            Fit.Limb(body, turns, at, up, to[f], Turn(turns[up], Vector3.UnitZ) * 0.12f);
            (turns[ankle], turns[ankle + 1]) = (soles[2 * f], soles[2 * f + 1]);
            at[ankle + 1] = at[ankle] + Turn(turns[ankle], body.Rest[ankle + 1] - body.Rest[ankle]);
        }
        return landed;
    }
}
