using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>
/// Poses no clip covers, made from angles: wall runs, slides, ropes, ledges, backflips, and the arms of every skill that isn't a swing.
/// Everything turns about the character's own axes, a bone taking along all that hangs from it.
/// </summary>
static partial class ByCode
{
    /// <summary>What the pose is made from; the shares are 0 to 1.</summary>
    public struct Wish
    {
        public float Phase, Move, Run, Sprint, Air, Aim, Dash, Slide, LeanAhead, LeanSide, Landing, Rising, Pitch, Flip, Time, Rope;
        public Vector3 Way;       // of travel, in his own axes
        public Is Is;
        public Trick Trick;
        public float TrickAge;
        public float RopeUp;      // degrees up to where the rope is tied
        public Doing Main, Off;
        public float MainShare, OffShare;
        public Work Work;
        public float WorkTime;    // 0 to 1 through its loop
    }

    /// <summary>How long a trick shows at most.</summary>
    const float RollSeconds = 0.62f;
    public static float Seconds(Trick t) => t switch { Trick.Roll => RollSeconds, Trick.DashJump => 0.7f, Trick.LedgeKick => 0.55f, Trick.Bounce => 0.45f, Trick.Blasted => 4f, Trick.Strike => 0.3f, _ => 0f };

    static void Rot(Span<Quaternion> turns, int bone, Quaternion q)
    {
        for (uint below = Bone.Below[bone]; below != 0; below &= below - 1) { int i = BitOperations.TrailingZeroCount(below); turns[i] = q * turns[i]; }
    }

    /// <summary>The whole pose, from the stance with hanging arms in <paramref name="turns"/>. Returns how far the hips move up.</summary>
    public static float Pose(in Wish w, Span<Quaternion> turns)
    {
        float crouch = Math.Clamp(-w.Landing, 0f, 0.35f), step = w.Phase * Tau;
        float legSwing = Lerp(Lerp(24f, 44f, w.Run), 54f, w.Sprint) * w.Move, bob = Lerp(0.025f, 0.06f, w.Run) * w.Move * (1f - w.Air);
        float up = bob * (0.5f - (1f - MathF.Cos(step * 2f))) - crouch * 0.55f - w.Slide * 0.66f;

        float twist = MathF.Sin(step) * 7f * w.Move * (1f - w.Air) * (1f - w.Aim * 0.7f);
        Rot(turns, Bone.Hips, X(w.LeanAhead * 0.35f - 38f * w.Slide) * Z(w.LeanSide * 0.6f) * Y(twist));
        Rot(turns, Bone.Spine, X(w.LeanAhead * 0.35f + crouch * 25f + 6f * w.Slide));
        Rot(turns, Bone.Chest, Y(-twist * 1.6f) * X(w.LeanAhead * 0.3f + MathF.Sin(w.Time * 1.8f) * 1.2f * (1f - w.Move) + 5f * w.Slide));
        Rot(turns, Bone.Spine, Z(w.LeanSide * 0.4f));
        Rot(turns, Bone.Neck, X(-w.LeanAhead * 0.5f - crouch * 15f + w.Pitch * 0.2f + w.Aim * w.Pitch * 0.25f + 14f * w.Slide));
        Rot(turns, Bone.Head, X(-w.LeanAhead * 0.25f));
        if (w.Aim > 0.01f) Rot(turns, Bone.Chest, X(w.Pitch * 0.35f * w.Aim));

        // legs swing along the way of travel, so sideways and backward read right
        var axis = Vector3.Cross(Vector3.UnitY, w.Way);
        axis = axis.LengthSquared() < 0.25f ? Vector3.UnitX : Vector3.Normalize(axis);
        float kneeMost = Lerp(35f, 95f, w.Run) * w.Move;
        for (int i = 0; i < 2; i++)
        {
            var (s, c) = MathF.SinCos(step + (i == 0 ? 0f : MathF.PI));
            float thigh = s * legSwing + crouch * 40f, knee = MathF.Max(0f, c) * kneeMost + 6f * w.Move + crouch * 80f;
            // in the air one knee is up and one trails; both tuck while rising and in a dash
            float tuck = MathF.Max(w.Rising, w.Dash);
            thigh = Lerp(thigh, i == 0 ? Lerp(20f, 55f, tuck) : Lerp(-12f, 20f, tuck), w.Air);
            knee = Lerp(knee, i == 0 ? Lerp(40f, 95f, tuck) : Lerp(25f, 70f, tuck), w.Air);
            thigh = Lerp(thigh, i == 0 ? 41f : 40f, w.Slide);        // close to the ground: the left leg ahead, the right one folded under, its knee out to the side
            knee = Lerp(knee, i == 0 ? 10f : 132f, w.Slide);
            int leg = Bone.Leg(i);
            Rot(turns, leg, About(axis, -thigh));
            Rot(turns, leg + 1, About(axis, knee));
            Rot(turns, leg + 2, About(axis, Lerp(thigh - knee + MathF.Max(0f, -s) * 25f * w.Run * (1f - w.Air), i == 0 ? 0f : 55f, w.Slide)));
            if (i == 1 && w.Slide > 0f) Rot(turns, leg, Y(48f * w.Slide));
        }

        Span<Arm> arms = stackalloc Arm[2];
        // poses with legs of their own start over from the stance with straight legs
        if (Own(w, turns, arms, ref up)) return Arms(w, turns, arms, up);
        float armSwing = Lerp(18f, 42f, w.Run) * w.Move * (1f - w.Air), bend = Lerp(12f, 75f, w.Run * w.Move);
        for (int i = 0; i < 2; i++)
        {
            float swing = MathF.Sin(step + (i == 0 ? MathF.PI : 0f)) * armSwing;     // against the leg of the same side
            var a = new Arm(swing, 6f + 30f * w.Air + 10f * w.Dash, bend + MathF.Max(0f, swing) * 0.6f, 0f);
            a.Swing = Lerp(Lerp(a.Swing, -35f, w.Dash), -10f + 25f * (i == 0 ? 1f : 0.3f), w.Air * (1f - w.Dash));
            a = Arm.Mix(a, i == 0 ? new(-48f, 26f, 18f, 0f) : new(38f, 30f, 40f, 0f), w.Slide);
            // both arms ahead, as if a weapon lay at the shoulder
            arms[i] = Arm.Mix(a, new((i == 1 ? 80f : 66f) - w.Pitch * 0.3f, i == 1 ? 8f : -8f, i == 1 ? 30f : 55f, 25f), w.Aim);
        }
        if (w.Rope > 0.001f)
            for (int i = 0; i < 2; i++)
                arms[i] = Arm.Mix(arms[i], (w.Is & Is.Hanging) != 0 ? i == 1 ? new(172f, -8f, 6f, 0f) : new(30f, 14f, 35f, 0f)
                    : (w.Is & Is.Riding) != 0 ? new(168f, -14f, 24f, 0f)
                    : i == 1 ? new(Math.Clamp(90f + w.RopeUp, 20f, 178f), 4f, 4f, 0f) : new(40f, 18f, 45f, 0f), w.Rope);

        return Arms(w, turns, arms, up);
    }

    /// <summary>
    /// A dash from the stance in <paramref name="turns"/>: the body thrown the way it goes, one leg stretched out behind that has pushed off, the other
    /// reaching for the ground. <paramref name="way"/> in his own axes, <paramref name="land"/> 0 as he pushes off and 1 as he comes down.
    /// </summary>
    public static void Lunge(Span<Quaternion> turns, Vector3 way, int push, float land)
    {
        var axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
        float to = MathF.Atan2(way.X, way.Z) * Deg, hips = to * 0.45f * Smooth((170f - MathF.Abs(to)) / 70f), lean = Lerp(24f, 12f, land);
        Rot(turns, Bone.Hips, About(axis, lean) * Y(hips));
        Rot(turns, Bone.Spine, About(axis, 8f) * Y(-hips * 0.5f));
        Rot(turns, Bone.Chest, About(axis, 6f) * Y(-hips * 0.4f));
        Rot(turns, Bone.Neck, About(axis, -lean * 0.6f));
        Rot(turns, Bone.Head, About(axis, -lean * 0.5f));
        for (int i = 0; i < 2; i++)
        {
            var (ahead, knee, foot) = i == push ? (Lerp(-34f, -26f, land), Lerp(8f, 30f, land), 34f) : (Lerp(80f, 62f, land), Lerp(78f, 34f, land), -6f);
            int leg = Bone.Leg(i);
            Rot(turns, leg, About(axis, -ahead));
            Rot(turns, leg + 1, About(axis, knee));
            Rot(turns, leg + 2, About(axis, foot));
            // arms thrown against the legs, the sword arm back
            int arm = Bone.Arm(i) + 1;
            Rot(turns, arm, X(i == 1 ? 34f : -58f) * Z((i == 0 ? -1f : 1f) * (i == 1 ? 24f : 12f)));
            Rot(turns, arm + 1, X(i == 1 ? -34f : -62f));
        }
    }

    static float Arms(in Wish w, Span<Quaternion> turns, Span<Arm> arms, float up)
    {
        float chest = 0f, spine = 0f;
        if (w.Flip > 0f)
        {
            // a bow shot at the top of the flip
            var shot = new Doing { Act = Act.BowDraw, BothHands = true, Phase = w.Flip < 0.5f ? Phase.Windup : Phase.Active, T = w.Flip < 0.5f ? w.Flip * 2f : w.Flip * 2f - 1f };
            for (int i = 0; i < 2; i++) arms[i] = Arm.Mix(arms[i], For(shot, i, w.Pitch, out _), MathF.Sin(w.Flip * MathF.PI));
        }
        for (int h = 0; h < 2; h++)
        {
            var a = h == 1 ? w.Main : w.Off;
            float share = h == 1 ? w.MainShare : w.OffShare;
            if (a.Act == Act.None || share <= 0.001f) continue;
            for (int i = 0; i < 2; i++)
            {
                if (i != h && !a.BothHands) continue;
                arms[i] = Arm.Mix(arms[i], For(a, i, w.Pitch, out float turn), share);
                if (i != h) continue;
                chest += turn * share * (h == 1 ? 1f : -1f);
                if (a.Act == Act.SkyShot) spine -= 14f * share;
            }
        }
        if (chest != 0f) Rot(turns, Bone.Chest, Y(chest));
        if (spine != 0f) Rot(turns, Bone.Spine, X(spine));
        if (w.Flip > 0f) Rot(turns, Bone.Hips, X(-360f * Smooth(w.Flip)));
        if (w.Trick == Trick.Roll) Rot(turns, Bone.Hips, X(360f * Smooth((w.TrickAge - 0.03f) / 0.55f)));
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            int arm = Bone.Arm(i) + 1;
            Rot(turns, arm, X(-arms[i].Swing) * Z(side * arms[i].Out));
            Rot(turns, arm + 1, X(-arms[i].Elbow));
            // an arm going up past the shoulder rolls about its own length, or the skin of the armpit pinches
            float roll = arms[i].Twist + 100f * Smooth((arms[i].Swing - 105f) / 55f);
            if (roll != 0f) Rot(turns, arm, Y(-side * roll));
        }
        return up;
    }

    // thigh ahead, thigh out, knee, degrees; left and right
    static void Legs(Span<Quaternion> t, (float Ahead, float Out, float Knee, float Foot) l, (float Ahead, float Out, float Knee, float Foot) r)
    {
        for (int i = 0; i < 2; i++)
        {
            var (ahead, out_, knee, foot) = i == 0 ? l : r;
            int leg = Bone.Leg(i);
            Rot(t, leg, X(-ahead) * Z(i == 0 ? -out_ : out_));
            Rot(t, leg + 1, X(knee));
            Rot(t, leg + 2, X(foot));
        }
    }
    /// <summary>The legs round a horse, the rest as it is.</summary>
    public static void Astride(Body body, Span<Quaternion> turns, Span<Vector3> at)
    {
        Bare(turns);
        Legs(turns, (58f, 30f, 74f, -14f), (58f, 30f, 74f, -14f));
        for (int i = 0; i < 2; i++)
            for (int k = 0, leg = Bone.Leg(i); k < 4; k++) { int b = leg + k, p = Bone.Parent[b]; at[b] = at[p] + Turn(turns[p], body.Rest[b] - body.Rest[p]); }
    }

    static void Bare(Span<Quaternion> t)
    {
        for (int i = 0; i < 2; i++) { int leg = Bone.Leg(i); for (int k = 0; k < 4; k++) t[leg + k] = t[Bone.Hips]; }
    }
    static void Bend(Span<Quaternion> t, float hips, float spine, float chest, float head)
    {
        Rot(t, Bone.Hips, X(hips)); Rot(t, Bone.Spine, X(spine)); Rot(t, Bone.Chest, X(chest)); Rot(t, Bone.Neck, X(head));
    }

    /// <summary>Climbing, rails, tricks and wind-ups: legs, trunk and resting arms.</summary>
    static bool Own(in Wish w, Span<Quaternion> turns, Span<Arm> arms, ref float up)
    {
        if (w.Work != Work.None) { Working(w.Work, w.WorkTime, turns, arms); return true; }
        float age = w.TrickAge;
        switch (w.Trick)
        {
            case Trick.Roll:
            {
                // small as a ball while he turns over, coming up low over the left foot with the right one pushing off
                float ball = Smooth(age / 0.2f) * (1f - Smooth((age - 0.45f) / 0.16f)), rise = Smooth((age - 0.44f) / 0.18f);
                up = -0.55f * ball - 0.28f * rise * (1f - ball);
                Bare(turns);
                Bend(turns, 10f * ball + 22f * rise * (1f - ball), Lerp(10f, 38f, ball), Lerp(6f, 34f, ball), Lerp(-14f * rise, 40f, ball));
                Legs(turns, (Lerp(20f + 62f * rise, 118f, ball), 4f, Lerp(20f + 62f * rise, 128f, ball), 20f * ball), (Lerp(-10f - 10f * rise, 100f, ball), 4f, Lerp(20f + 50f * rise, 118f, ball), 20f * ball + 30f * rise * (1f - ball)));
                arms[0] = new(Lerp(-34f, 70f, ball), 14f, Lerp(60f, 95f, ball), 0f); arms[1] = new(Lerp(40f, 60f, ball), 14f, Lerp(75f, 105f, ball), 0f);
                return true;
            }
            case Trick.DashJump or Trick.LedgeKick:
            {
                bool dash = w.Trick == Trick.DashJump;
                float whip = Smooth(age / 0.12f), gather = Smooth((age - 0.22f) / 0.42f);
                Bare(turns);
                Bend(turns, dash ? 24f : 8f, 6f, dash ? -8f : 2f, dash ? -18f : -6f);
                // one leg reaches ahead, the other still points at what he pushed off
                Legs(turns, (Lerp(20f, dash ? 78f : 62f, whip) - 34f * gather, 3f, Lerp(60f, 14f, whip) + 16f * gather, -8f), (Lerp(-10f, dash ? -52f : -34f, whip) + 62f * gather, 3f, Lerp(20f, dash ? 22f : 10f, whip) + 40f * gather, 45f));
                arms[0] = new((dash ? -55f : -30f) + 60f * gather, 24f + 14f * gather, 22f + 20f * gather, 0f); arms[1] = new((dash ? 95f : 130f) - 60f * gather, 16f + 22f * gather, 25f + 20f * gather, 0f);
                return true;
            }
            case Trick.Bounce:
            {
                float kick = Smooth(age / 0.07f) * (1f - Smooth((age - 0.14f) / 0.14f)), tuck = 1f - kick;
                Bare(turns);
                Bend(turns, -6f * kick, 4f + 10f * tuck, 6f, -4f);
                Legs(turns, (Lerp(74f, 8f, kick), 5f, Lerp(98f, 2f, kick), 10f), (Lerp(48f, -4f, kick), 5f, Lerp(80f, 4f, kick), 10f));
                arms[0] = new(20f + 60f * kick, 45f + 25f * kick, 30f, 0f); arms[1] = arms[0];
                return true;
            }
            case Trick.Blasted:
            {
                // loose: everything trails and swings at its own pace
                float a = MathF.Sin(age * 9f), b = MathF.Sin(age * 7.3f + 1.7f), c = MathF.Sin(age * 6.1f + 0.6f);
                Bare(turns);
                Bend(turns, -28f + 8f * c, -12f, -10f, 14f);
                Legs(turns, (32f + 26f * a, 14f, 42f + 22f * b, 25f), (8f + 26f * b, 14f, 48f - 22f * a, 25f));
                arms[0] = new(70f + 45f * b, 62f, 30f + 20f * a, 0f); arms[1] = new(90f - 45f * a, 62f, 34f + 20f * c, 0f);
                return true;
            }
            case Trick.Strike:
            {
                float hit = Smooth(age / 0.08f);
                Bare(turns);
                Bend(turns, Lerp(-3f, 22f, hit), Lerp(-8f, 22f, hit), Lerp(-8f, 20f, hit), Lerp(14f, -22f, hit));
                Legs(turns, (Lerp(28f, 74f, hit), 10f, Lerp(36f, 62f, hit), 0f), (Lerp(8f, 2f, hit), 12f, Lerp(46f, 30f, hit), 0f));
                arms[0] = new(Lerp(142f, 42f, hit), 10f, Lerp(62f, 12f, hit), 0f); arms[1] = arms[0];
                return true;
            }
        }
        if ((w.Is & Is.Climbing) != 0)
        {
            // one hand presses down on the edge, one knee comes over it; the other arm stays free
            Bare(turns);
            Bend(turns, 22f, 16f, 8f, -26f);
            Legs(turns, (104f, 12f, 112f, 10f), (2f, 4f, 24f, 35f));
            arms[0] = new(58f, 12f, 34f, 0f); arms[1] = new(35f, 12f, 60f, 0f);
            return true;
        }
        if ((w.Is & Is.OnRail) != 0)
        {
            // side on, feet along the rail, knees soft, arms out for balance; the chest stays with the aim
            float sway = MathF.Sin(w.Time * 2.6f) * 3f;
            Bare(turns);
            Rot(turns, Bone.Hips, Z(w.LeanSide * 0.9f) * Y(68f));
            Rot(turns, Bone.Spine, X(12f) * Y(-24f));
            Rot(turns, Bone.Chest, X(8f) * Y(-30f));
            Rot(turns, Bone.Neck, X(-12f) * Y(-14f));
            for (int i = 0; i < 2; i++)
            {
                int leg = Bone.Leg(i);
                var side = turns[Bone.Hips];
                float knee = 46f + (i == 0 ? sway : -sway);
                turns[leg] = side * Z(i == 0 ? -20f : 20f) * X(-knee * 0.55f);
                turns[leg + 1] = side * Z(i == 0 ? -20f : 20f) * X(knee * 0.5f);
                turns[leg + 2] = side; turns[leg + 3] = side;
            }
            arms[0] = new(28f - sway * 2f, 58f, 24f, 0f); arms[1] = new(-12f + sway * 2f, 52f, 28f, 0f);
            return true;
        }
        if ((w.Is & Is.Downed) != 0)
        {
            float breath = MathF.Sin(w.Time * 3.4f) * 3f;
            Bare(turns);
            Bend(turns, 8f, 18f + breath, 14f, -12f);
            Legs(turns, (88f, 10f, 88f, 0f), (4f, 6f, 94f, 40f));
            arms[0] = new(48f, 6f, 62f, 0f); arms[1] = new(22f, 14f, 40f, 0f);
            return true;
        }
        if ((w.Is & Is.Coiled) != 0)
        {
            // a cat before a jump: folded over both legs, arms far back, eyes on the prey
            float shake = MathF.Sin(w.Time * 39f) * 1.3f;
            Bare(turns);
            Bend(turns, 30f, 16f + shake, 6f, -46f);
            Legs(turns, (92f, 14f, 104f, 22f), (40f, 14f, 96f, 38f));
            arms[0] = new(-52f + shake, 26f, 30f, 0f); arms[1] = new(-58f - shake, 30f, 34f, 0f);
            return true;
        }
        if ((w.Is & Is.WindingUp) != 0)
        {
            // big and unmistakable from any side: sunk on the back leg, both arms drawn up behind the head, shaking with it
            float shake = MathF.Sin(w.Time * 47f) * 1.6f;
            Bare(turns);
            Bend(turns, -3f, -8f + shake, -8f, 14f);
            Legs(turns, (34f, 12f, 40f, 0f), (18f, 14f, 58f, 0f));
            arms[0] = new(142f + shake, 24f, 62f, 0f); arms[1] = new(142f - shake, 24f, 62f, 0f);
            return true;
        }
        return false;
    }

    /// <summary>How much of a hand's action shows: all of it until it comes back.</summary>
    public static float Shown(in Doing a) => a.Act == Act.None ? 0f : a.Phase == Phase.Recovery ? 1f - Smooth(a.T) : 1f;

    /// <summary>Degrees of an arm: ahead and up, away from the body, bent, turned about its own length.</summary>
    record struct Arm(float Swing, float Out, float Elbow, float Twist)
    {
        public static Arm Mix(in Arm a, in Arm b, float t) => new(Lerp(a.Swing, b.Swing, t), Lerp(a.Out, b.Out, t), Lerp(a.Elbow, b.Elbow, t), Lerp(a.Twist, b.Twist, t));
    }

    /// <summary>How far the chest turns with what each hand does, degrees, while the rest of him goes on standing or running.</summary>
    public static float Turning(in Doing main, float mainShare, in Doing off, float offShare)
    {
        float turn = 0f;
        if (main.Act == Act.Throw) { For(main, 1, 0f, out float c); turn += c * mainShare; }
        if (off.Act == Act.Throw) { For(off, 0, 0f, out float c); turn -= c * offShare; }
        return turn;
    }

    /// <summary>Where an arm (0 left, 1 right) is in an action, and how far the chest turns with it.</summary>
    static Arm For(in Doing a, int arm, float pitch, out float chest)
    {
        float aim = 86f - pitch * 0.85f, t = a.T, e = a.Phase == Phase.Windup ? Smooth(t) : 1f;
        chest = 0f;
        switch (a.Act)
        {
            case Act.BowDraw or Act.SkyShot:
                float up = a.Act == Act.SkyShot ? 160f : aim;
                chest = 26f;
                if (arm == 0) return new(up, -4f, 4f, 8f);
                float draw = a.Phase == Phase.Windup ? e : a.Phase == Phase.Active ? 1f - t * 0.6f : 0.4f * (1f - t);
                return new(up - 4f, Lerp(10f, 32f, draw), Lerp(30f, 150f, draw), 20f);
            case Act.Throw:
                // drawn back past the ear, whipped over, and through past the hip; what is thrown leaves as the arm is still coming over
                float over = Smooth(t / 0.3f), through = Smooth((t - 0.3f) / 0.7f);
                chest = a.Phase switch { Phase.Windup => 36f * e, Phase.Active => 36f, _ => Lerp(Lerp(36f, -30f, over), 0f, through) };
                return a.Phase switch
                {
                    Phase.Windup => new(Lerp(20f, 128f, e), Lerp(10f, 58f, e), Lerp(40f, 92f, e), 0f),
                    Phase.Active => new(128f, 58f, 92f, 0f),      // held back for as long as he waits
                    _ => new(Lerp(Lerp(128f, 48f, over), 20f, through), Lerp(Lerp(58f, -14f, over), 6f, through), Lerp(MathF.Max(Lerp(92f, 8f, Smooth(t / 0.24f)), 8f), 40f, through), 0f),
                };
            case Act.Lob:
                chest = arm == 0 ? 12f : -12f;
                return a.Phase switch { Phase.Windup => new(Lerp(0f, -50f, e), 12f, 18f, 0f), Phase.Active => new(75f, 6f, 15f, 0f), _ => new(Lerp(70f, 20f, t), 0f, 18f, 0f) };
            case Act.Point:
                return new(aim + 4f, 6f, 4f, -6f);
            case Act.Guard:
                chest = 8f;
                return new(95f, -20f, 80f, 0f);
            case Act.Swing or Act.Heavy:
                chest = a.Phase switch { Phase.Windup => -34f * e, Phase.Active => 36f, _ => 30f * (1f - t) };
                Arm swing = a.Phase switch { Phase.Windup => new(Lerp(60f, 115f, e), Lerp(20f, 70f, e), 70f, 0f), Phase.Active => new(55f, -35f, 18f, 0f), _ => new(Lerp(45f, 20f, t), Lerp(-30f, 6f, t), 25f, 0f) };
                return a.BothHands && arm == 0 ? swing with { Out = swing.Out * -0.3f, Elbow = swing.Elbow + 25f } : swing;
            case Act.Stab:
                if (a.Phase == Phase.Active) chest = arm == 0 ? 14f : -14f;
                return a.Phase switch { Phase.Windup => new(Lerp(30f, 20f, e), 10f, Lerp(40f, 120f, e), 0f), Phase.Active => new(82f, -6f, 4f, 0f), _ => new(Lerp(70f, 25f, t), 0f, 30f, 0f) };
            case Act.Cast:
                return a.Phase == Phase.Windup ? new(Lerp(40f, 120f, e), 8f, 50f, 0f) : new(aim + 10f, 8f, 10f, 0f);
            case Act.Fire:
                return a.Phase == Phase.Active ? new(aim + 14f * (1f - t), 0f, 22f, arm == 1 ? 10f : 0f) : new(aim, 0f, 8f, arm == 1 ? 10f : 0f);
            case Act.Volley:
                return new(25f, 82f, 12f, 0f);
            default:
                return new(aim, 0f, 8f, 0f);
        }
    }
}
