using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>How a movement goes through one of its keys.</summary>
    public enum Pass : byte
    {
        /// <summary>On through, no stop.</summary>
        Flow,
        /// <summary>Soft in, still for a moment, soft out.</summary>
        Rest,
        /// <summary>Arrives at speed and is stopped dead: something met something hard.</summary>
        Hit,
    }

    /// <summary>One key of the gun's own movement: by <see cref="Time"/> it is this far from where it would be held.</summary>
    public struct Key
    {
        public float Time;
        public Vector3 Move, Turn;
        public Pass Pass;
        public Key(float time, float x, float y, float z, float pitch = 0f, float yaw = 0f, float roll = 0f, Pass pass = Pass.Flow)
        {
            Time = time;
            Move = new Vector3(x, y, z);
            Turn = new Vector3(pitch, yaw, roll);
            Pass = pass;
        }
    }

    /// <summary>What a hand holds on to, or a magazine sits in, at a moment of a clip.</summary>
    public enum Grab : byte { Support, Magazine, UnderMagazine, Handle, Pouch }

    /// <summary>The left hand: by <see cref="Time"/> at this hold, or a little away from it with the fingers open.</summary>
    public struct GrabKey
    {
        public float Time;
        public Grab To;
        public Pass Pass;
        /// <summary>Away from the hold, along the axes of what is held.</summary>
        public Vector3 Off;
        /// <summary>0 closed as the hold says, 1 open hand.</summary>
        public float Open;
        public GrabKey(float time, Grab to, Pass pass = Pass.Rest, float open = 0f, float x = 0f, float y = 0f, float z = 0f)
        {
            Time = time;
            To = to;
            Pass = pass;
            Open = open;
            Off = new Vector3(x, y, z);
        }
    }

    /// <summary>The magazine on its way out of the gun and back, given from its seat in the gun or from the pouch at the belt.</summary>
    public struct MagazineKey
    {
        public float Time;
        public bool AtPouch;
        public Rigid Off;
        public Pass Pass;
        public MagazineKey(float time, float x, float y, float z, float pitch = 0f, float yaw = 0f, float roll = 0f, Pass pass = Pass.Flow, bool pouch = false)
        {
            Time = time;
            AtPouch = pouch;
            Off = new Rigid(x, y, z, pitch, yaw, roll);
            Pass = pass;
        }
    }

    /// <summary>How far back the bolt or slide is held by hand: 1 is its whole travel.</summary>
    public struct PartKey
    {
        public float Time, Back;
        public Pass Pass;
        public PartKey(float time, float back, Pass pass = Pass.Rest) { Time = time; Back = back; Pass = pass; }
    }

    /// <summary>A knock at a moment of a clip: something locks, seats or snaps. The same moments make its sounds.</summary>
    public struct Jolt
    {
        public float Time;
        public Vector3 Move, Turn;
        /// <summary>Name of the sound that goes with it ("" for none).</summary>
        public string Sound;
        /// <summary>How far into its recording the click of a sound lies (seconds): it starts that much before the knock.</summary>
        public readonly float Lead => Sound switch { "MagIn" => 0.072f, "BoltHome" => 0.062f, "BoltBack" => 0.058f, "PrizeBoltBack" => 0.15f, "PistolMagIn" => 0.052f, "SlideHome" => 0.030f, _ => 0f };
        public Jolt(float time, string sound, float x = 0f, float y = 0f, float z = 0f, float pitch = 0f, float yaw = 0f, float roll = 0f)
        {
            Time = time;
            Sound = sound;
            Move = new Vector3(x, y, z);
            Turn = new Vector3(pitch, yaw, roll);
        }
    }

    /// <summary>One hand-made movement with a gun: a reload, taking it up, looking it over.</summary>
    public sealed class Clip
    {
        public float Length;
        public Key[] Gun = [];
        /// <summary>Null: the left hand stays on the gun.</summary>
        public GrabKey[]? Left;
        /// <summary>Null: the magazine stays in the gun.</summary>
        public MagazineKey[]? Magazine;
        /// <summary>Null: the action is left alone.</summary>
        public PartKey[]? Action;
        public Jolt[] Jolts = System.Array.Empty<Jolt>();
        /// <summary>The magazine's keys count from the first of these; it is home again at the second.</summary>
        public float Taken = -1f, Seated = -1f;
        /// <summary>The hand lets the old magazine fall here (below 0: it goes back to the belt).</summary>
        public float Dropped = -1f;
        /// <summary>The new one is in the hand from here.</summary>
        public float Fresh = -1f;
        /// <summary>The bolt or slide, held back by an empty magazine, runs home.</summary>
        public float Home = -1f;
    }

    /// <summary>Smooth curves through keys (cubic Hermite, times as they come).</summary>
    public static class Curve
    {
        /// <summary>The key after <paramref name="t"/> (its index) and how far along the stretch before it t is.</summary>
        static float Into(float before, float after, float t) => after > before ? (t - before) / (after - before) : 1f;

        /// <summary>Weights of the two keys and of the two speeds, for a stretch <paramref name="dt"/> long.</summary>
        public static Vector4 Weights(float u, float dt)
        {
            float u2 = u * u, u3 = u2 * u;
            return new Vector4(2f * u3 - 3f * u2 + 1f, -2f * u3 + 3f * u2, (u3 - 2f * u2 + u) * dt, (u3 - u2) * dt);
        }

        /// <summary>Speed with which a curve leaves (or meets) a key, from the key's neighbours.</summary>
        public static Vector3 Speed(Pass pass, bool arriving, Vector3 before, Vector3 at, Vector3 after, float tb, float t, float ta, bool end)
        {
            if (pass == Pass.Hit && arriving) return (at - before) * (2.4f / System.MathF.Max(t - tb, 1e-3f));
            if (pass != Pass.Flow || end) return Vector3.Zero;
            return (after - before) / System.MathF.Max(ta - tb, 1e-3f);
        }

        public static void At(Key[] k, float t, out Vector3 move, out Vector3 turn)
        {
            int n = k.Length, i = 1;
            if (t <= k[0].Time) { move = k[0].Move; turn = k[0].Turn; return; }
            while (i < n && t >= k[i].Time) i++;
            if (i >= n) { move = k[n - 1].Move; turn = k[n - 1].Turn; return; }
            ref Key a = ref k[i - 1], b = ref k[i], z = ref k[i > 1 ? i - 2 : 0], c = ref k[i + 1 < n ? i + 1 : n - 1];
            float dt = b.Time - a.Time;
            Vector4 w = Weights(Into(a.Time, b.Time, t), dt);
            move = w.X * a.Move + w.Y * b.Move + w.Z * Speed(a.Pass, false, z.Move, a.Move, b.Move, z.Time, a.Time, b.Time, i < 2) + w.W * Speed(b.Pass, true, a.Move, b.Move, c.Move, a.Time, b.Time, c.Time, i + 1 >= n);
            turn = w.X * a.Turn + w.Y * b.Turn + w.Z * Speed(a.Pass, false, z.Turn, a.Turn, b.Turn, z.Time, a.Time, b.Time, i < 2) + w.W * Speed(b.Pass, true, a.Turn, b.Turn, c.Turn, a.Time, b.Time, c.Time, i + 1 >= n);
        }

        public static float At(PartKey[] k, float t)
        {
            if (t <= k[0].Time) return k[0].Back;
            for (int i = 1; i < k.Length; i++)
            {
                if (t >= k[i].Time) continue;
                float u = Into(k[i - 1].Time, k[i].Time, t);
                return k[i - 1].Back + (k[i].Back - k[i - 1].Back) * (k[i].Pass == Pass.Hit ? u * u : Ease.Smooth(u));
            }
            return k[k.Length - 1].Back;
        }

        /// <summary>Between b and c, on the way from a and on to d.</summary>
        public static Rigid Through(in Rigid a, in Rigid b, in Rigid c, in Rigid d, float ta, float tb, float tc, float td, Pass leave, Pass arrive, bool first, bool last, float t)
        {
            float dt = tc - tb, u = Into(tb, tc, t);
            Vector4 w = Weights(u, dt);
            Vector3 p = w.X * b.P + w.Y * c.P + w.Z * Speed(leave, false, a.P, b.P, c.P, ta, tb, tc, first) + w.W * Speed(arrive, true, b.P, c.P, d.P, tb, tc, td, last);
            // The turn keeps pace with the way: soft where the way is soft, at speed where it is not.
            float at = leave == Pass.Flow && !first ? arrive == Pass.Flow && !last ? u : 1f - (1f - u) * (1f - u) : arrive == Pass.Rest || last ? Ease.Smooth(u) : u * u * (arrive == Pass.Hit ? 1f : 1f + 0.5f * (1f - u));
            return new Rigid(p, Quaternion.Slerp(b.Q, c.Q, at));
        }
    }
}
