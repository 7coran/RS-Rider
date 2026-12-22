using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>What a dead hand held falls out of it, tips over on the way down and stays lying on its side where it landed, whatever the body still does.</summary>
static class Dropped
{
    /// <summary>Seconds after the last blow until the fingers open.</summary>
    const float Opens = 0.28f;
    const float Fastest = 4f;

    internal struct Memory
    {
        /// <summary>In the world, not beside the body.</summary>
        public Vector3 At, Speed;
        public Quaternion Turn;
        public bool Known, Loose, Lies;
        public Held What;
    }

    /// <summary>Follows the weapon while it is held and moves <paramref name="place"/> to where it falls once <paramref name="dead"/> (seconds, 0 for the living) has gone on long enough.</summary>
    public static void Fall(ref Memory m, Held what, bool right, float dead, float size, Vector3 body, Quaternion facing, IGround? ground, float dt, ref Place place)
    {
        if (what == Held.Nothing || dead <= 0f) { m = default; return; }
        if (what != m.What) m = new() { What = what };
        if (!m.Loose)
        {
            var (at, turn) = (body + Turn(facing, place.At), facing * place.Turn);
            if (m.Known && dt > 0f) m.Speed = (at - m.At) / dt;
            bool first = !m.Known;
            (m.At, m.Turn, m.Known) = (at, turn, true);
            if (first || dead < Opens) return;
            if (m.Speed.LengthSquared() > Fastest * Fastest) m.Speed *= Fastest / m.Speed.Length();
            // open fingers push it off the body, to the side it was held on
            m.Speed += Turn(facing, new Vector3(right ? 1.1f : -1.1f, 0f, 0.5f));
            m.Loose = true;
        }
        if (!m.Lies)
        {
            dt = MathF.Min(dt, 0.05f);
            m.Speed.Y -= 9.81f * dt;
            m.At += m.Speed * dt;
            // it comes to lie on its side: rifles, blades and bows on the flat of it, a shield on its face
            var side = Turn(m.Turn, what == Held.Shield ? Vector3.UnitZ : Vector3.UnitX);
            var flat = FromTo(side, side.Y < 0f ? -Vector3.UnitY : Vector3.UnitY) * m.Turn;
            float height = body.Y;
            if (ground != null && ground.Under(m.At + new Vector3(0f, 0.3f, 0f), 2.5f, out float found, out _)) height = found;
            float low = height + Low(what, m.Turn) * size;
            bool lands = m.At.Y <= low;
            m.Turn = Quaternion.Normalize(Mix(m.Turn, flat, Ease(lands ? 16f : 4f, dt)));
            if (lands)
            {
                float still = MathF.Exp(-9f * dt);
                m.At.Y = height + Low(what, m.Turn) * size;
                m.Speed = new(m.Speed.X * still, 0f, m.Speed.Z * still);
                m.Lies = m.Speed.LengthSquared() < 0.001f && MathF.Abs(Quaternion.Dot(m.Turn, flat)) > 0.99999f;
            }
        }
        var back = Quaternion.Conjugate(facing);
        place = new(Turn(back, m.At - body), back * m.Turn);
    }

    /// <summary>How far a weapon turned this way reaches below its grip.</summary>
    static float Low(Held what, Quaternion turn)
    {
        var (ahead, behind, over, under) = what switch
        {
            Held.Rifle => (0.60f, 0.30f, 0.14f, 0.16f), Held.Pistol => (0.17f, 0.04f, 0.08f, 0.10f), Held.Bow => (0.02f, 0.24f, 0.72f, 0.72f),
            Held.Staff => (0.87f, 0.95f, 0.05f, 0.05f), Held.Wand => (0.30f, 0.05f, 0.01f, 0.01f), Held.Shield => (0.08f, 0f, 0.32f, 0.32f),
            Held.Dagger => (0.32f, 0.06f, 0.05f, 0.05f), Held.Blade => (0.85f, 0.10f, 0.10f, 0.10f), _ => (1.20f, 0.26f, 0.14f, 0.14f),
        };
        float z = Turn(turn, Vector3.UnitZ).Y, y = Turn(turn, Vector3.UnitY).Y;
        return MathF.Max(-z * ahead, z * behind) + MathF.Max(-y * over, y * under) + 0.025f;
    }
}
