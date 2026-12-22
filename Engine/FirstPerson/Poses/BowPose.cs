using System;
using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>What the archer's right hand is doing this frame.</summary>
    public struct BowFrame
    {
        /// <summary>A shot is being drawn, and how far (0 to 1, already eased).</summary>
        public bool Drawing;
        public float Pull;
        /// <summary>An arrow left the string since the last frame.</summary>
        public bool Loosed;
        /// <summary>The shot goes up into the sky (Rain of Arrows).</summary>
        public bool Sky;
        /// <summary>The right hand throws, points or raises a ward instead: 0 to 1.</summary>
        public float Cast;
    }

    /// <summary>
    /// The first person bow. The draw follows the skill's own wind-up, the arrow is gone on the frame it is loosed, and
    /// the hand has the next one on the string within a quarter of a second, which is when the basic attack draws
    /// again. The limbs bend so far that the string keeps its length: nothing here stretches.
    /// </summary>
    public sealed class BowPose
    {
        // The model's joints (Blender/viewmodel/longbow.py): up, forward.
        const float HingeUp = 0.115f, HingeZ = 0.014f, KneeUp = 0.345f, KneeZ = 0.010f, TipUp = 0.600f, TipZ = -0.135f;
        const float NockUp = 0.055f, Draw = 0.335f;
        /// <summary>The arrow on its shelf, where the riser is.</summary>
        static readonly Vector3 Shelf = new Vector3(-0.0090f, 0.0705f, 0.020f);
        /// <summary>The next arrow: at an easy pace, and while the trigger is held.</summary>
        const float LoadSeconds = 0.50f, HeldSeconds = 0.24f;

        public readonly Rigid[] ArmRight = new Rigid[Hands.Bones], ArmLeft = new Rigid[Hands.Bones];
        public Vector3[] RestRight = [], RestLeft = [];
        /// <summary>Result, all in view space. Two joints to a limb, and the string's halves from the tips to the nock.</summary>
        public Rigid BowAt, Top1, Top2, StringTop, Bottom1, Bottom2, StringBottom, ArrowAt;
        public bool ArrowShown { get; private set; }
        /// <summary>How far the string is drawn, 0 to 1.</summary>
        public float Drawn { get; private set; }

        /// <summary>A sound to play: the bow bends, an arrow is laid on the string.</summary>
        public Action<string>? Sounded;

        Carry _carry;
        Recoil6 _kick;
        float _raised, _sprint, _up, _load = 1f, _since = 10f, _sky;
        bool _was;
        float _loosedAt, _look = -1f, _looking, _held;

        static Rigid R(float x, float y, float z, float pitch, float yaw, float roll) => new Rigid(x, y, z, pitch, yaw, roll);
        static readonly Rigid
            Idle = R(0.020f, -0.205f, 0.470f, 4f, -7f, -30f),
            Full = R(0.042f, -0.138f, 0.625f, -1.0f, -1.5f, -20f),
            Aimed = R(0.014f, -0.122f, 0.630f, -1.0f, -0.5f, -10f),
            Running = R(0.000f, -0.265f, 0.420f, 22f, -30f, -62f),
            Lowered = R(0.040f, -0.520f, 0.330f, 40f, -20f, -50f);

        // Closed on the bow by Blender/viewmodel/grips.py (BowGrip, BowString)
        static readonly Hold Grip = new Hold(new Rigid(new Vector3(-0.0463f, 0.0106f, -0.0687f), Rigid.Look(new Vector3(0.069f, -0.027f, 0.997f), new Vector3(-0.995f, 0.077f, 0.071f))), new FingerPose
        {
            Index = new Vector3(60.0f, 75.6f, 50.4f), Middle = new Vector3(60.0f, 72.0f, 48.0f), Ring = new Vector3(51.0f, 64.8f, 50.4f), Little = new Vector3(24.0f, 57.6f, 38.4f),
            Spread = new Vector4(3.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(46.0f, -52.3f, 60.1f, 66.9f),
        });
        /// <summary>Three fingers on the string, the arrow between the first two.</summary>
        static readonly FingerPose Hooked = new FingerPose
        {
            Index = new Vector3(23.1f, 99.3f, 30.4f), Middle = new Vector3(32.1f, 98.1f, 30.1f), Ring = new Vector3(14.8f, 73.0f, 29.3f), Little = new Vector3(34.0f, 82.0f, 48.0f),
            Spread = new Vector4(2.0f, -1.0f, -3.0f, -4.0f), Thumb = new Vector4(40.0f, 0.0f, 45.0f, 40.0f),
        };
        /// <summary>Just let go: the three fingers have sprung open, the rest stays as it was.</summary>
        static readonly FingerPose Sprung = new FingerPose
        {
            Index = new Vector3(4, 34, 22), Middle = new Vector3(8, 38, 24), Ring = new Vector3(10, 40, 26), Little = new Vector3(44, 66, 40),
            Spread = new Vector4(5, 1, -3, -6), Thumb = new Vector4(22.5f, -21.9f, 53.0f, 88.7f),
        };
        /// <summary>The right hand from the nock.</summary>
        static readonly Rigid Hook = new Rigid(new Vector3(0.0529f, -0.0104f, -0.0940f), Rigid.Look(new Vector3(-0.149f, 0.097f, 0.984f), new Vector3(0.983f, 0.126f, 0.136f)));
        /// <summary>Over the shoulder to the quiver, out of the picture.</summary>
        static readonly Rigid Quiver = R(0.250f, -0.640f, 0.080f, -40f, 6f, 24f);
        static readonly Rigid CastAt = new Rigid(new Vector3(0.150f, -0.105f, 0.340f), Rigid.Look(new Vector3(-0.14f, 1f, 0.42f), new Vector3(0.10f, 0.40f, -1f)));

        const float InspectSeconds = 3.0f;
        static readonly Rigid
            Shown = R(-0.010f, -0.120f, 0.500f, 6f, -30f, -74f),
            Turned = R(0.030f, -0.130f, 0.480f, -6f, 34f, 12f);

        /// <summary>Look the bow over: its face, a short try of the string, its back. Anything else ends it.</summary>
        public void Inspect()
        {
            if (_look < 0f && _load >= 1f && _raised >= 1f) _look = 0f;
        }

        /// <summary>Take the bow in hand: it comes up from below.</summary>
        public void Take()
        {
            _raised = 0f;
            _look = -1f;
            _looking = 0f;
            _held = 0f;
            _load = 1f;
            _since = 10f;
            _kick = default;
            Drawn = 0f;
        }

        public void Step(in ViewFrame f, in BowFrame b)
        {
            float dt = MathF.Min(f.Dt, 0.05f);
            _raised = MathF.Min(1f, _raised + dt / 0.30f);
            _since += dt;
            if (b.Loosed)
            {
                _since = 0f;
                _load = 0f;
                _loosedAt = MathF.Max(Drawn, 0.6f);
                _up = 1f;
                _kick.Hit(new Vector3(0.004f, -0.008f, 0.036f), new Vector3(7.5f, -2.0f, -6.0f), 80f, 7.5f);
            }
            if (b.Drawing && !_was) Sounded?.Invoke("BowDraw");
            _was = b.Drawing;

            // ---- the next arrow; a draw that starts early hurries it
            float before = _load;
            _load = MathF.Min(1f, _load + dt * (b.Drawing ? 3f / HeldSeconds : 1f / (f.TriggerHeld ? HeldSeconds : LoadSeconds)));
            if (before < 0.92f && _load >= 0.92f) Sounded?.Invoke("ArrowNock");
            // ---- looked over by its owner
            if (_look >= 0f && (b.Drawing || b.Loosed || b.Cast > 0f || f.Sprinting || f.Aim > 0f || (_look += dt) > InspectSeconds)) _look = -1f;
            bool looking = _look >= 0f && _look < InspectSeconds - 0.45f;
            _looking = ViewModelPose.Toward(_looking, looking ? 1f : 0f, dt / (_look >= 0f ? 0.42f : 0.14f));
            float tried = _look >= 0f ? 0.20f * Ease.Smooth((_look - 0.95f) / 0.35f) * (1f - Ease.Smooth((_look - 1.45f) / 0.22f)) : 0f;
            _held = ViewModelPose.Toward(_held, f.Aim > 0.5f && _load >= 1f && b.Cast <= 0f ? 0.24f : 0f, dt / 0.9f);
            Drawn = b.Drawing ? MathF.Max(MathF.Max(b.Pull, _held) * Ease.Clamp01(_load * 1.5f), 0f) : b.Loosed ? 0f : MathF.Max(tried, ViewModelPose.Toward(Drawn, 0f, dt / 0.09f)); // aimed, some of the draw is taken up already
            if (!b.Drawing) Drawn = MathF.Max(Drawn, _held);
            else _held = MathF.Min(_held, Drawn);
            if (b.Loosed) Drawn = _held = 0f;

            // ---- the bow
            bool busy = b.Drawing || _since < 0.45f;
            _up = ViewModelPose.Toward(_up, busy ? 1f : 0f, dt / (busy ? 0.10f : 0.38f));
            _sky = ViewModelPose.Toward(_sky, b.Sky && b.Drawing ? 1f : 0f, dt / 0.14f);
            _sprint = ViewModelPose.Toward(_sprint, f.Sprinting && !busy && f.Aim <= 0f && b.Cast <= 0f ? 1f : 0f, dt / (f.Sprinting ? 0.22f : 0.12f));
            float aim = Ease.Smooth(f.Aim), up = MathF.Max(Ease.Smooth(_up), aim * 0.85f), sprint = Ease.Smooth(_sprint);
            Rigid at = Rigid.Lerp(Idle, Rigid.Lerp(Full, Aimed, aim), up);
            at = Rigid.Lerp(at, R(0.03f, -0.040f, 0.580f, -34f, -4f, -16f), Ease.Smooth(_sky));
            at = Rigid.Lerp(at, Running, sprint);
            if (_looking > 0f) at = Rigid.Lerp(at, Rigid.Lerp(Shown, Turned, Ease.Smooth((_look < 0f ? 1f : _look - 1.65f) / 0.50f)), Ease.Smooth(_looking));
            at *= _carry.Step(in f, dt, 1f - 0.75f * MathF.Max(aim, Drawn), sprint, 0.6f);
            // Drawn, the arms strain a little; loosed, the bow jumps forward and tips.
            at *= new Rigid(0f, 0f, 0.012f * Drawn, 0f, 0f, 0f);
            Rigid still = at;
            _kick.Step(dt, 80f, 7.5f);
            at = new Rigid(at.P + _kick.Move, at.Q) * new Rigid(Vector3.Zero, Rigid.Turn(_kick.Turn.X, _kick.Turn.Y, _kick.Turn.Z));
            if (_raised < 1f) at = still = Rigid.Lerp(Lowered, at, Ease.Out(_raised));
            BowAt = at;

            // ---- string and limbs; a loosed string rings for a moment
            float ring = 0.026f * MathF.Exp(-13f * _since) * MathF.Cos(_since * 115f);
            var nock = new Vector3(0f, NockUp, TipZ - Draw * Drawn + ring);
            Limb(at, 1f, nock, out Top1, out Top2, out StringTop);
            Limb(at, -1f, nock, out Bottom1, out Bottom2, out StringBottom);

            // ---- arrow and right hand
            Rigid nocked = at * new Rigid(nock, Rigid.Look(Shelf - nock, Vector3.UnitY));
            Rigid carried = nocked;
            FingerPose fingers = Hooked;
            ArrowShown = _load >= 0.44f;
            if (_load < 1f)
            {
                // From the string back past the ear, down to the quiver, and forward again with the next one.
                // The bow jumps; the hand that let go does not go with it, it slides back and out past the cheek.
                Rigid let = still * new Rigid(0f, NockUp, TipZ - Draw * _loosedAt, 0f, 0f, 0f), follow = let * new Rigid(0.055f, -0.050f, -0.022f, 4f, 12f, -8f);
                float t = _load;
                Rigid beside = nocked * new Rigid(0.085f, -0.030f, -0.040f, -4f, 7f, -8f); // held ready next to the string
                if (t < 0.16f)
                {
                    carried = Rigid.Lerp(let, follow, Ease.Smooth(t / 0.16f));
                    fingers = FingerPose.Lerp(Hooked, Sprung, Ease.Smooth(t / 0.12f));
                }
                else if (t < 0.44f)
                {
                    float k = Ease.Smooth((t - 0.16f) / 0.28f);
                    carried = Rigid.Lerp(follow, Quiver, k);
                    fingers = FingerPose.Lerp(Sprung, Hooked, k);
                }
                else carried = Rigid.Lerp(Rigid.Lerp(Quiver, beside, Ease.Smooth((t - 0.44f) / 0.34f)), nocked, Ease.Smooth((t - 0.70f) / 0.24f));
            }
            ArrowAt = carried;
            Rigid right = carried * Hook;
            float cast = Ease.Smooth(b.Cast);
            if (cast > 0f)
            {
                right = Rigid.Lerp(right, CastAt, cast);
                fingers = FingerPose.Lerp(fingers, GunPoses.Open, cast);
                ArrowAt = nocked; // it stays on the string
            }
            Vector3 elbow = Vector3.Lerp(new Vector3(0.300f, -0.300f, 0.000f), new Vector3(0.330f, -0.170f, -0.260f), up);
            Hands.Pose(RestRight, true, right, Vector3.Lerp(elbow, new Vector3(0.28f, -0.40f, 0.06f), cast), in fingers, ArmRight);
            Hands.Pose(RestLeft, false, at * Grip.At, Vector3.Lerp(new Vector3(-0.170f, -0.380f, 0.100f), new Vector3(-0.400f, -0.300f, 0.200f), Ease.Smooth(_looking)), in Grip.Fingers, ArmLeft);
        }

        /// <summary>Bends one limb (up 1, down -1) until its tip is a string's length from the nock.</summary>
        static void Limb(in Rigid bow, float s, Vector3 nock, out Rigid first, out Rigid second, out Rigid half)
        {
            float length = MathF.Abs(TipUp * s - NockUp), low = 0f, high = 80f;
            var hinge = new Vector3(0f, HingeUp * s, HingeZ);
            for (int i = 0; i < 13; i++)
            {
                float mid = (low + high) * 0.5f;
                if ((Tip(s, mid) - nock).Length() > length) low = mid; else high = mid;
            }
            Rigid one = new Rigid(hinge, Rigid.Axis(Vector3.UnitX, -s * low));
            Rigid two = one * new Rigid(new Vector3(0f, (KneeUp - HingeUp) * s, KneeZ - HingeZ), Rigid.Axis(Vector3.UnitX, -s * low * Outer));
            Vector3 tip = two.Point(new Vector3(0f, (TipUp - KneeUp) * s, TipZ - KneeZ)), to = nock - tip;
            first = bow * one;
            second = bow * two;
            half = bow * new Rigid(tip, Rigid.Axis(Vector3.UnitX, MathF.Atan2(-s * to.Z, -s * to.Y) * 180f / MathF.PI));
        }

        /// <summary>The outer part of a limb is thinner and bends this much as far again.</summary>
        const float Outer = 0.8f;

        static Vector3 Tip(float s, float bend)
        {
            Rigid one = new Rigid(new Vector3(0f, HingeUp * s, HingeZ), Rigid.Axis(Vector3.UnitX, -s * bend));
            Rigid two = one * new Rigid(new Vector3(0f, (KneeUp - HingeUp) * s, KneeZ - HingeZ), Rigid.Axis(Vector3.UnitX, -s * bend * Outer));
            return two.Point(new Vector3(0f, (TipUp - KneeUp) * s, TipZ - KneeZ));
        }
    }
}
