using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Feathered wings of eleven bones a side: the arm (Wing, Wing2, Wing3) and eight that fan the feathers out (Fan1 .. Fan8). Folded on the back standing
/// and walking, half open in a run, open in the air: they beat while he rises and spread out to carry him while he falls. Folded and opening come
/// from the model (Blender/races/wing_table.py), the beat is made here.
/// </summary>
sealed class Wings
{
    const int Each = 11, Both = 2 * Each;

    /// <summary>One movement: the seconds of its frames, and each bone's turn against the one it hangs from, frame after frame.</summary>
    sealed record Movement(float[] Times, Quaternion[] Turns)
    {
        public float Length => Times[^1];
        public Quaternion At(int bone, float time)
        {
            int a = 0;
            while (a < Times.Length - 2 && time >= Times[a + 1]) a++;
            return Mix(Turns[a * Both + bone], Turns[(a + 1) * Both + bone], Smooth((time - Times[a]) / (Times[a + 1] - Times[a])));
        }
    }

    static readonly Movement s_folded, s_open;
    static Wings()
    {
        using var r = new BinaryReader(typeof(Wings).Assembly.GetManifestResourceStream("wings.bytes")!);
        Movement Next()
        {
            var times = new float[r.ReadInt32()];
            for (int i = 0; i < times.Length; i++) times[i] = r.ReadSingle();
            var turns = new Quaternion[times.Length * Both];
            for (int i = 0; i < turns.Length; i++) turns[i] = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            return new(times, turns);
        }
        (s_folded, s_open) = (Next(), Next());
    }

    public struct Memory
    {
        /// <summary>How far they are open, how fast that changes, how much of the beat shows, and where in it they are (seconds).</summary>
        public float Open, Opening, Beat, Time, Breath;
        public bool Aloft;
    }

    readonly int[] _bones, _parents;
    Wings(int[] bones, int[] parents) => (_bones, _parents) = (bones, parents);

    /// <summary>The wings of a body that has all their bones, or null.</summary>
    public static Wings? On(Skeleton made)
    {
        var bones = new int[Both];
        for (int i = 0; i < Both; i++)
        {
            int k = i % Each;
            bones[i] = made.Find((k == 0 ? "Wing" : k < 3 ? $"Wing{k + 1}" : $"Fan{k - 2}") + (i < Each ? ".L" : ".R"));
            if (bones[i] < 0) return null;
        }
        return new(bones, [.. bones.Select(b => made.Parent[b])]);
    }

    /// <summary>Beats a second while rising; half as many while falling, and those hardly show.</summary>
    const float Beats = 1.9f;
    // degrees the arm, the forearm and the hand of a wing go up and down with a beat, and how much of a beat each comes later
    static readonly (float Lift, float Late)[] s_joints = [(36f, 0f), (11f, 0.09f), (15f, 0.17f)];
    // degrees they are held up while they carry him, and swept: back at the top of a beat, ahead at the bottom
    const float Held = 16f, Sweep = 20f;

    public void Spread(ref Memory m, in Worn.Moment now, float pace, Body body, Span<Quaternion> turns, Span<Vector3> at)
    {
        if (now.Dt > 0f)
        {
            float dt = MathF.Min(now.Dt, 0.05f), run = 0.46f * Smooth((pace - 0.5f) / 0.45f);
            bool aloft = now.Air > 0.3f && !now.Tucked;
            float want = aloft ? 1f : now.Tucked ? 0f : run + 0.05f * run * MathF.Sin(2f * now.Step * Tau);
            // a spring that never overshoots: quick to open, slower to fold
            float w = now.Tucked ? 34f : want > m.Open ? 24f : 8f, push = w * w * (want - m.Open) - 2f * w * m.Opening;
            m.Opening += push * dt;
            m.Open = Clamp01(m.Open + m.Opening * dt);
            // the first beat goes down as he leaves the ground
            if (aloft && !m.Aloft) m.Time = 0.9f;
            m.Aloft = aloft;
            float rising = Clamp01((now.Rising + 1.5f) / 4f);
            m.Beat = Lerp(m.Beat, aloft ? 0.2f + 0.8f * rising : 0f, Ease(14f, dt));
            m.Time = Wrap(m.Time + dt * Beats * (0.5f + 0.5f * rising));
            m.Breath = Wrap(m.Breath + dt / s_folded.Length);
        }
        float spread = Smooth((m.Open - 0.5f) / 0.45f), beat = m.Beat * spread, closed = 1f - Smooth(m.Open / 0.3f);
        // on their way up they are drawn in a little
        float open = m.Open * (1f - 0.2f * beat * MathF.Max(0f, -MathF.Sin(m.Time * Tau)));
        var back = turns[Bone.Chest];
        var from = Quaternion.Conjugate(back);
        // folded they reach nearly to the ground: sliding, sitting and lying they tip back so as not to go into it
        var root = body.Rest[_bones[0]];
        var hang = Turn(back, -Vector3.UnitY);
        float reach = root.Y - 0.08f * body.Leg, room = (at[Bone.Chest] + Turn(back, root - body.Rest[Bone.Chest])).Y - 0.05f;
        float behind = MathF.Atan2(-hang.Z, -hang.Y), least = MathF.Acos(Math.Clamp(room / reach, -1f, 1f));
        float tip = MathF.Max(0f, least - behind) * Deg * (1f - spread) * (MathF.Abs(behind) < 1.5f ? 1f : 0f);
        for (int i = 0; i < Both; i++)
        {
            var q = s_open.At(i, open * s_open.Length);
            if (closed > 0f) q = Mix(q, s_folded.At(i, m.Breath * s_folded.Length), closed);
            q = turns[_parents[i]] * q;
            int joint = i % Each;
            if (joint == 0 && tip > 0f) q = back * X(tip) * from * q;
            if (joint < 3 && spread > 0f)
            {
                var (lift, late) = s_joints[joint];
                float side = i < Each ? -1f : 1f, up = MathF.Cos((m.Time - late) * Tau) * beat;
                var swing = Z(side * (lift * up + (joint == 0 ? Held * spread : 0f)));
                if (joint == 0) swing = Y(side * Sweep * up) * swing;
                q = back * swing * from * q;
            }
            turns[_bones[i]] = q;
        }
    }
}
