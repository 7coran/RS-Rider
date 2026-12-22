using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>Where a hand sits and how its fingers close, in the frame of what it holds.</summary>
    public struct Hold
    {
        public Rigid At;
        public FingerPose Fingers;
        public Hold(Rigid at, FingerPose fingers) { At = at; Fingers = fingers; }
    }

    /// <summary>Everything that makes one gun move the way it does. Metres and degrees, in view space unless said otherwise.</summary>
    public sealed class GunPose
    {
        public string Model = "";
        public Rigid Hip, Sights, Sprint, Lowered;
        /// <summary>The point the eye looks through, in the gun's frame.</summary>
        public Vector3 Eye;
        /// <summary>Right hand on the grip, left on the gun, round the magazine, flat under it, and hooked over the handle of the action.</summary>
        public Hold Right, Left, OnMagazine, UnderMagazine, OnHandle;
        /// <summary>The trigger finger on the trigger and resting along the gun: its bends, and how far it is spread.</summary>
        public Vector3 IndexOn, IndexOff;
        public float SpreadOn, SpreadOff;
        /// <summary>Where the elbows are at the hip.</summary>
        public Vector3 ElbowRight, ElbowLeft;
        /// <summary>Kick of one shot at the hip and at the sights, and how fast it hits and comes back (1/s).</summary>
        public Vector3 KickMove, KickTurn, AimKickMove, AimKickTurn;
        public float KickUp, KickBack;
        /// <summary>1 for a rifle: how slow it swings and how far.</summary>
        public float Weight = 1f;
        /// <summary>The part that runs back with a shot: its bone, its travel, and the time of the whole cycle.</summary>
        public string Action = "";
        public float Travel, Cycle;
        public float TriggerPull;
        public Vector3 Muzzle, Port;
        public Clip Tactical = new(), Empty = new(), Raise = new(), Inspect = new();
        public float LowerSeconds = 0.26f;
        /// <summary>Size of the muzzle flash at the sights against the hip: small, so that whoever is shot at stays in sight.</summary>
        public float FlashAimed = 0.42f;
        /// <summary>Length of a spent case against a rifle's.</summary>
        public float CaseLength = 1f, CaseWidth = 1f;

        internal GunPose Changed(System.Action<GunPose> how) { how(this); return this; }

        /// <summary>This gun held as <paramref name="hands"/> says, everything else the same.</summary>
        internal GunPose With(GunPose hands)
        {
            var g = (GunPose)MemberwiseClone();
            (g.Right, g.Left, g.OnMagazine, g.UnderMagazine, g.OnHandle) = (hands.Right, hands.Left, hands.OnMagazine, hands.UnderMagazine, hands.OnHandle);
            (g.IndexOn, g.SpreadOn, g.IndexOff, g.SpreadOff) = (hands.IndexOn, hands.SpreadOn, hands.IndexOff, hands.SpreadOff);
            return g;
        }
    }

    /// <summary>
    /// The numbers behind the first person animations. Look at them with Tests/ViewModelPreview, which draws these very
    /// poses in Blender; the game plays them through <see cref="ViewModelPose"/>.
    /// </summary>
    public static class GunPoses
    {
        static Rigid Palm(float x, float y, float z, Vector3 fingers, Vector3 back) => new Rigid(new Vector3(x, y, z), Rigid.Look(fingers, back));
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        public static readonly FingerPose Open = new FingerPose
        {
            Index = V(14, 18, 12), Middle = V(18, 22, 14), Ring = V(22, 26, 16), Little = V(26, 28, 18), Spread = new Vector4(8, 1, -5, -11), Thumb = new Vector4(5, 0, 0, 12),
        };

        public static readonly GunPose Rifle = new GunPose
        {
            Model = "Rifle",
            Hip = new Rigid(0.104f, -0.168f, 0.232f, -1.2f, -2.6f, 2.0f),
            Sights = new Rigid(0f, -0.1090f, 0.188f),
            Sprint = new Rigid(0.070f, -0.185f, 0.225f, -16f, -50f, 24f),
            Lowered = new Rigid(0.120f, -0.420f, 0.120f, 38f, -22f, 14f),
            Eye = V(0f, 0.1090f, -0.046f),
            Right = new Hold(Palm(0.0376f, -0.0304f, -0.1090f, V(0.067f, -0.151f, 0.986f), V(0.995f, 0.078f, -0.056f)), new FingerPose
            {
                Index = V(6.6f, 46.6f, 31.9f), Middle = V(57.0f, 71.2f, 48.0f), Ring = V(51.0f, 63.8f, 52.8f), Little = V(33.0f, 56.2f, 36.0f),
                Spread = new Vector4(23.9f, 1.0f, -1.0f, -3.0f), Thumb = new Vector4(56.0f, -39.2f, 68.4f, 54.2f),
            }),
            IndexOn = V(6.6f, 46.6f, 31.9f), SpreadOn = 23.9f, IndexOff = V(3.5f, 5f, 4f), SpreadOff = 34f,
            Left = new Hold(Palm(-0.0679f, 0.0001f, 0.1967f, V(0.599f, 0.001f, 0.800f), V(-0.326f, -0.913f, 0.245f)), new FingerPose
            {
                Index = V(-14.0f, 16.5f, 28.8f), Middle = V(13.0f, 46.2f, 60.0f), Ring = V(42.0f, 69.3f, 50.4f), Little = V(51.0f, 56.1f, 40.8f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -7.0f), Thumb = new Vector4(-9.6f, -3.7f, 46.6f, 42.1f),
            }),
            OnMagazine = new Hold(Palm(-0.0496f, -0.0712f, -0.0417f, V(0.115f, 0.479f, 0.870f), V(-0.993f, 0.045f, 0.107f)), new FingerPose
            {
                Index = V(18.0f, 75.9f, 55.2f), Middle = V(45.0f, 75.9f, 60.0f), Ring = V(42.0f, 75.9f, 55.2f), Little = V(12.0f, 69.3f, 50.4f),
                Spread = new Vector4(2.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-49.9f, -29.0f, 60.7f, 49.5f),
            }),
            UnderMagazine = new Hold(Palm(-0.0207f, -0.1174f, -0.0649f, V(0.314f, 0.055f, 0.948f), V(-0.078f, -0.993f, 0.083f)), new FingerPose
            {
                Index = V(4.0f, 12.0f, 9.0f), Middle = V(5.0f, 13.0f, 9.0f), Ring = V(7.0f, 15.0f, 10.0f), Little = V(9.0f, 18.0f, 12.0f),
                Spread = new Vector4(2.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-4.0f, -12.0f, 24.0f, 26.0f),
            }),
            OnHandle = new Hold(Palm(-0.0850f, -0.0125f, -0.0700f, V(0.100f, 0.160f, 0.982f), V(-0.972f, -0.196f, 0.131f)), new FingerPose
            {
                Index = V(35f, 100f, 40f), Middle = V(35.4f, 118f, 30f), Ring = V(62.0f, 88.0f, 46.0f), Little = V(66.0f, 88.0f, 46.0f),
                Spread = new Vector4(0f, -3f, -2.0f, -4.0f), Thumb = new Vector4(17.9f, 1.7f, 45.8f, 60f),
            }),
            ElbowRight = V(0.250f, -0.400f, -0.130f), ElbowLeft = V(-0.200f, -0.400f, 0.100f),
            KickMove = V(0.0012f, 0.0022f, -0.0330f), KickTurn = V(-2.1f, 0.8f, 1.9f),
            AimKickMove = V(0.0004f, 0.0010f, -0.0240f), AimKickTurn = V(-0.38f, 0.14f, 1.1f), KickUp = 130f, KickBack = 18f,
            Action = "Bolt", Travel = 0.062f, Cycle = 0.068f, TriggerPull = 16f,
            Muzzle = V(0f, 0.050f, 0.645f), Port = V(0.020f, 0.060f, 0.075f), LowerSeconds = 0.38f,
            Tactical = RifleReload(false), Empty = RifleReload(true), Raise = RifleRaise(), Inspect = RifleInspect(),
        };

        /// <summary>The same rifle in the thick hands of an orc (the models OrcR and OrcL): only where each hand sits differs.</summary>
        public static readonly GunPose RifleOrc = Rifle.With(new GunPose
        {
            Right = new Hold(Palm(0.0381f, -0.0541f, -0.1290f, V(0.053f, 0.041f, 0.998f), V(0.995f, 0.082f, -0.056f)), new FingerPose
            {
                Index = V(2.5f, 35.1f, 30.2f), Middle = V(42.0f, 78.8f, 50.4f), Ring = V(45.0f, 75.0f, 48.0f), Little = V(27.0f, 71.2f, 45.6f),
                Spread = new Vector4(9.1f, 0.0f, -1.0f, -3.0f), Thumb = new Vector4(48.1f, -10.1f, 68.3f, 42.6f),
            }),
            IndexOn = V(2.5f, 35.1f, 30.2f), SpreadOn = 9.1f, IndexOff = V(-2.4f, 3.9f, 2.0f), SpreadOff = 21.3f,
            Left = new Hold(Palm(-0.0703f, -0.0198f, 0.1650f, V(0.626f, 0.069f, 0.777f), V(-0.280f, -0.910f, 0.306f)), new FingerPose
            {
                Index = V(-8.0f, 13.2f, 45.6f), Middle = V(30.0f, 66.0f, 60.0f), Ring = V(60.0f, 66.0f, 48.0f), Little = V(72.0f, 79.2f, 57.6f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(-30.8f, 33.3f, 32.9f, 3.0f),
            }),
            OnMagazine = new Hold(Palm(-0.0641f, -0.0899f, -0.0565f, V(0.199f, 0.513f, 0.835f), V(-0.977f, 0.041f, 0.208f)), new FingerPose
            {
                Index = V(3.0f, 56.1f, 55.2f), Middle = V(18.0f, 75.9f, 55.2f), Ring = V(15.0f, 72.6f, 52.8f), Little = V(0.0f, 95.0f, 60.0f),
                Spread = new Vector4(2.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-57.7f, -15.8f, 65.0f, 60.8f),
            }),
            UnderMagazine = new Hold(Palm(-0.0256f, -0.1263f, -0.0657f, V(0.353f, 0.079f, 0.932f), V(-0.051f, -0.993f, 0.104f)), new FingerPose
            {
                Index = V(4.0f, 12.0f, 9.0f), Middle = V(5.0f, 13.0f, 9.0f), Ring = V(7.0f, 15.0f, 10.0f), Little = V(9.0f, 18.0f, 12.0f),
                Spread = new Vector4(2.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-4.0f, -12.0f, 24.0f, 26.0f),
            }),
            OnHandle = new Hold(Palm(-0.1471f, -0.0371f, -0.0884f, V(0.510f, 0.195f, 0.838f), V(-0.845f, 0.295f, 0.446f)), new FingerPose
            {
                Index = V(-15.3f, 72.8f, 33.3f), Middle = V(55.5f, 66.6f, 33.3f), Ring = V(66.1f, 76.0f, 39.7f), Little = V(71.6f, 78.8f, 43.0f),
                Spread = new Vector4(-4.3f, -1.0f, -3.0f, -6.0f), Thumb = new Vector4(20.2f, 37.7f, 16.9f, 1.3f),
            }),
        });

        /// <summary>
        /// The slug gun one fights for: the rifle's grip, trigger and sights, and more than twice the blow. The body gives way with each
        /// shot and the bolt is seen going back and coming home.
        /// </summary>
        public static readonly GunPose Prize = Rifle.With(Rifle).Changed(g =>
        {
            g.Model = "Prize";
            g.Hip = new Rigid(0.112f, -0.170f, 0.236f, -1.4f, -2.8f, 2.4f);
            g.Sprint = new Rigid(0.062f, -0.205f, 0.215f, -10f, -46f, 26f);
            g.KickMove = V(0.0020f, 0.0060f, -0.0620f); g.KickTurn = V(-5.6f, 1.3f, 3.6f);
            g.AimKickMove = V(0.0006f, 0.0030f, -0.0460f); g.AimKickTurn = V(-1.7f, 0.35f, 2.2f); g.KickUp = 95f; g.KickBack = 10f;
            g.Weight = 1.45f; g.Travel = 0.082f; g.Cycle = 0.235f; g.FlashAimed = 0.45f; g.CaseLength = 1.05f; g.CaseWidth = 1.75f;
            g.Muzzle = V(0f, 0.0455f, 0.480f); g.Port = V(0.024f, 0.060f, 0.080f); g.LowerSeconds = 0.44f;
            g.Tactical = PrizeReload(false); g.Empty = PrizeReload(true); g.Raise = PrizeRaise();
            g.Left = new Hold(Palm(-0.0665f, -0.0166f, 0.1857f, V(0.408f, 0.085f, 0.909f), V(-0.491f, -0.819f, 0.297f)), new FingerPose
            {
                Index = V(-20.0f, 3.3f, 12.0f), Middle = V(-9.0f, 3.3f, 33.6f), Ring = V(15.0f, 36.3f, 60.0f), Little = V(48.0f, 52.8f, 60.0f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(-25.8f, 30.0f, 44.1f, 10.4f),
            });
            g.OnHandle = new Hold(Palm(-0.0864f, 0.0014f, -0.0970f, V(0.221f, 0.201f, 0.954f), V(-0.309f, 0.943f, -0.127f)), new FingerPose
            {
                Index = V(76.0f, 30.0f, 18.0f), Middle = V(84.0f, 30.0f, 18.0f), Ring = V(60.0f, 80.0f, 48.0f), Little = V(60.0f, 80.0f, 48.0f),
                Spread = new Vector4(3.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(40.9f, 38.7f, -11.1f, 12.4f),
            });
            g.OnMagazine = new Hold(Palm(-0.1066f, -0.0078f, -0.0497f, V(0.498f, -0.489f, 0.716f), V(-0.783f, -0.609f, 0.129f)), new FingerPose
            {
                Index = V(33.0f, 57.0f, 45.6f), Middle = V(24.0f, 36.0f, 28.8f), Ring = V(24.0f, 24.0f, 19.2f), Little = V(24.0f, 30.0f, 24.0f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(38.5f, -54.8f, 42.5f, 23.1f),
            });
        });
        public static readonly GunPose PrizeOrc = Prize.With(RifleOrc).Changed(g =>
        {
            g.Left = new Hold(Palm(-0.0801f, -0.0370f, 0.1845f, V(0.665f, 0.218f, 0.715f), V(-0.200f, -0.870f, 0.451f)), new FingerPose
            {
                Index = V(-20.0f, 0.0f, 0.0f), Middle = V(-12.0f, 59.4f, 60.0f), Ring = V(30.0f, 62.7f, 45.6f), Little = V(54.0f, 59.4f, 43.2f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(-34.2f, 31.1f, 58.4f, 14.7f),
            });
            g.OnMagazine = new Hold(Palm(-0.1010f, -0.0360f, -0.0694f, V(0.414f, -0.320f, 0.852f), V(-0.718f, -0.690f, 0.090f)), new FingerPose
            {
                Index = V(45.0f, 48.0f, 38.4f), Middle = V(33.0f, 42.0f, 33.6f), Ring = V(33.0f, 33.0f, 50.4f), Little = V(48.0f, 48.0f, 55.0f),
                Spread = new Vector4(4.0f, 0.0f, -3.0f, -6.0f), Thumb = new Vector4(36.8f, -45.7f, 40.4f, 28.1f),
            });
            g.OnHandle = new Hold(Palm(-0.1714f, -0.0725f, -0.0320f, V(0.705f, 0.395f, 0.589f), V(-0.708f, 0.443f, 0.551f)), new FingerPose
            {
                Index = V(-16.7f, 74.3f, 30.9f), Middle = V(26.1f, 31.3f, 15.7f), Ring = V(41.3f, 47.5f, 24.8f), Little = V(52.4f, 57.6f, 31.4f),
                Spread = new Vector4(9.6f, -1.0f, -3.0f, -6.0f), Thumb = new Vector4(-14.6f, 41.0f, 7.3f, -11.4f),
            });
        });

        /// <summary>
        /// The drum hangs across the gun, so it comes off downwards and goes on with a push from below. Then the bolt, whether it was empty
        /// or not: hauled back, held for a breath, and let go with the gun nearly level. That one beat sets off every slug that is stuck.
        /// </summary>
        static Clip PrizeReload(bool empty)
        {
            const Pass Rest = Pass.Rest, Hit = Pass.Hit, Flow = Pass.Flow;
            return new Clip
            {
                Length = 2.1f, Taken = 0.399f, Fresh = 0.7f, Seated = 1.03f, Dropped = -1f, Home = 1.533f,
                Gun = new[]
                {
                    new Key(0f, 0, 0, 0), new Key(0.09f, 0.003f, -0.014f, -0.008f, 3.0f, 1.5f, 3f), new Key(0.33f, 0.000f, 0.104f, 0.078f, -15f, -18f, -26f, Rest), new Key(0.453f, 0.003f, 0.118f, 0.074f, -20f, -19f, -29f),
                    new Key(0.648f, 0.002f, 0.100f, 0.076f, -13f, -17f, -24f), new Key(0.92f, 0.002f, 0.092f, 0.076f, -12f, -17f, -25f), new Key(1.03f, 0.001f, 0.122f, 0.070f, -21f, -19f, -28f), new Key(1.14f, 0.000f, 0.100f, 0.080f, -12f, -17f, -12f),
                    new Key(1.259f, -0.018f, 0.074f, 0.104f, -8f, -12f, 20f, Rest), new Key(1.42f, -0.014f, 0.070f, 0.050f, -11f, -17f, 25f), new Key(1.493f, -0.014f, 0.069f, 0.048f, -11f, -17f, 25f, Rest),
                    new Key(1.61f, -0.010f, 0.044f, 0.112f, 3f, -5f, 12f), new Key(1.921f, 0.001f, -0.012f, -0.006f, 2.4f, 0.8f, -2.4f), new Key(2.1f, 0, 0, 0),
                },
                Magazine = new[]
                {
                    new MagazineKey(0.399f, 0, 0, 0, pass: Rest), new MagazineKey(0.466f, -0.002f, -0.030f, 0.004f, -3f, 0f, 3f), new MagazineKey(0.557f, -0.050f, -0.130f, 0.010f, -8f, 8f, 22f),
                    new MagazineKey(0.7f, 0f, 0f, 0f, -8f, 0f, 24f, Rest, true), new MagazineKey(0.741f, 0f, 0f, 0f, -8f, 0f, 24f, Rest, true), new MagazineKey(0.879f, -0.034f, -0.125f, 0.012f, -10f, 6f, 16f),
                    new MagazineKey(0.961f, -0.002f, -0.036f, 0.003f, -3f, 0f, 3f), new MagazineKey(0.989f, 0f, -0.026f, 0f, 0f, 0f, 1f, Rest), new MagazineKey(1.03f, 0, 0, 0, pass: Hit),
                },
                Left = new[]
                {
                    new GrabKey(0f, Grab.Support), new GrabKey(0.065f, Grab.Support), new GrabKey(0.175f, Grab.Support, Flow, 0.7f, -0.036f, -0.040f, -0.030f), new GrabKey(0.307f, Grab.Magazine, Flow, 0.75f, -0.034f, -0.040f, 0f),
                    new GrabKey(0.378f, Grab.Magazine, Hit), new GrabKey(1.052f, Grab.Magazine), new GrabKey(1.102f, Grab.Magazine, Flow, 0.7f, -0.050f, -0.036f, -0.010f),
                    new GrabKey(1.19f, Grab.Handle, Flow, 0.55f, -0.050f, -0.024f, 0.026f), new GrabKey(1.265f, Grab.Handle, Hit), new GrabKey(1.5f, Grab.Handle),
                    new GrabKey(1.571f, Grab.Handle, Flow, 0.75f, -0.056f, 0.010f, -0.105f), new GrabKey(1.777f, Grab.Support, Flow, 0.6f, -0.034f, -0.045f, 0.004f), new GrabKey(1.897f, Grab.Support, Hit),
                },
                Action = new[] { new PartKey(1.28f, empty ? 1f : 0f), new PartKey(1.42f, 1.12f), new PartKey(1.5f, 1.12f), new PartKey(1.533f, 0f, Hit) },
                Jolts = new[]
                {
                    new Jolt(0.025f, "Cloth"), new Jolt(0.378f, "", 0, 0.0030f, 0, -0.9f, 0, -1.0f), new Jolt(0.44f, "PrizeMagOut", 0, 0.0090f, 0.001f, -2.6f, 0, -1.8f), new Jolt(0.989f, "", 0, 0.0030f, 0, -0.8f, 0, 0.6f),
                    new Jolt(1.03f, "PrizeMagIn", 0.001f, 0.0160f, 0.002f, -3.8f, 0.5f, -2.0f), new Jolt(1.265f, "", -0.002f, 0, -0.002f, 0, 1.0f, 0.6f), new Jolt(1.42f, "PrizeBoltBack", 0, -0.0020f, -0.0070f, 0.6f, -1.2f, 1.4f),
                    new Jolt(1.533f, "PrizeBoltHome", 0.004f, -0.004f, 0.0230f, 3.2f, -1.8f, 4.6f), new Jolt(1.897f, "", 0.001f, 0.0034f, 0, -0.8f, 0, -1.0f),
                },
            };
        }

        /// <summary>Too heavy to be swung up: it is lifted, sinks into the left hand and settles.</summary>
        static Clip PrizeRaise() => new Clip
        {
            Length = 1.00f,
            Gun = new[]
            {
                new Key(0f, 0.018f, -0.310f, -0.080f, 30f, -20f, 26f), new Key(0.24f, 0.010f, -0.070f, -0.034f, 9f, -11f, 17f), new Key(0.42f, -0.003f, 0.007f, -0.008f, -5f, 2f, -4f),
                new Key(0.60f, 0.001f, -0.014f, -0.008f, 2.8f, 0.8f, 3.0f), new Key(0.80f, 0f, 0.0020f, 0f, -0.5f, 0f, -0.6f), new Key(1.00f, 0, 0, 0),
            },
            Left = new[]
            {
                new GrabKey(0f, Grab.Support, Pass.Rest, 0.8f, -0.140f, -0.150f, -0.060f), new GrabKey(0.12f, Grab.Support, Pass.Flow, 0.8f, -0.120f, -0.130f, -0.050f),
                new GrabKey(0.38f, Grab.Support, Pass.Flow, 0.7f, -0.034f, -0.050f, 0.006f), new GrabKey(0.50f, Grab.Support, Pass.Hit),
            },
            Jolts = new[] { new Jolt(0.02f, "Draw"), new Jolt(0.50f, "", 0.001f, -0.0080f, 0f, 1.6f, 0.3f, 1.6f) },
        };

        /// <summary>
        /// Out of the hold and into the light: the gun rolls over to show its magazine well, the hand rocks the magazine
        /// out, brings a full one up, hooks its front edge in and rocks it home, slaps it, and goes back to the wood.
        /// Empty, it lets the old one fall and finishes by hauling on the handle of the bolt.
        /// </summary>
        static Clip RifleReload(bool empty)
        {
            const Pass Rest = Pass.Rest, Hit = Pass.Hit, Flow = Pass.Flow;
            var clip = new Clip { Length = empty ? 2.53f : 2.03f, Taken = 0.44f, Seated = 1.33f, Fresh = empty ? 0.86f : 0.80f, Dropped = empty ? 0.60f : -1f, Home = empty ? 2.02f : -1f };
            clip.Gun = empty
                ? new[]
                {
                    new Key(0f, 0, 0, 0), new Key(0.09f, 0.003f, -0.011f, -0.007f, 2.6f, 1.5f, 3f), new Key(0.36f, 0.002f, 0.116f, 0.070f, -18f, -20f, -29f, Rest), new Key(0.50f, 0.004f, 0.100f, 0.070f, -13f, -18f, -25f),
                    new Key(0.64f, 0.000f, 0.121f, 0.066f, -21f, -22f, -35f), new Key(0.98f, 0.002f, 0.106f, 0.070f, -15.5f, -19f, -27f), new Key(1.20f, 0.002f, 0.109f, 0.070f, -16f, -19f, -28f),
                    new Key(1.33f, 0.001f, 0.124f, 0.067f, -20f, -20f, -30f), new Key(1.52f, 0.004f, 0.108f, 0.070f, -14f, -20f, -26f), new Key(1.79f, -0.022f, 0.086f, 0.116f, -12f, -15f, 27f, Rest),
                    new Key(1.92f, -0.016f, 0.082f, 0.066f, -15f, -21f, 31f), new Key(1.985f, -0.016f, 0.081f, 0.064f, -15f, -21f, 31f, Rest), new Key(2.10f, -0.016f, 0.064f, 0.118f, -2f, -9f, 19f), new Key(2.37f, 0.001f, -0.010f, -0.005f, 2f, 0.8f, -2.4f), new Key(2.53f, 0, 0, 0),
                }
                : new[]
                {
                    new Key(0f, 0, 0, 0), new Key(0.09f, 0.003f, -0.011f, -0.007f, 2.6f, 1.5f, 3f), new Key(0.36f, 0.002f, 0.114f, 0.070f, -17f, -19f, -28f, Rest), new Key(0.52f, 0.004f, 0.097f, 0.071f, -11.5f, -17f, -24f),
                    new Key(0.86f, 0.001f, 0.112f, 0.068f, -17f, -20f, -29f), new Key(1.18f, 0.002f, 0.107f, 0.070f, -15.5f, -19f, -27f), new Key(1.33f, 0.001f, 0.122f, 0.067f, -20f, -20f, -30f),
                    new Key(1.52f, 0.003f, 0.098f, 0.068f, -13f, -17f, -24f), new Key(1.84f, 0.001f, -0.009f, -0.006f, 2f, 0.8f, 2.2f), new Key(2.03f, 0, 0, 0),
                };
            // Front edge caught on its lug, bottom swung forward; the hand that carries it lags and swings.
            clip.Magazine = empty
                ? new[]
                {
                    new MagazineKey(0.44f, 0, 0, 0, pass: Rest), new MagazineKey(0.52f, 0f, -0.010f, 0.010f, -15f), new MagazineKey(0.60f, -0.014f, -0.075f, 0.016f, -14f, 0f, 4f),
                    new MagazineKey(0.70f, -0.05f, -0.20f, 0.03f, -10f), new MagazineKey(0.86f, 0f, 0f, 0f, -8f, 0f, 10f, Rest, true), new MagazineKey(1.06f, -0.030f, -0.120f, 0.030f, -28f, 10f, 14f),
                    new MagazineKey(1.18f, -0.002f, -0.022f, 0.016f, -19f), new MagazineKey(1.23f, 0f, -0.006f, 0.008f, -14f, pass: Rest), new MagazineKey(1.33f, 0, 0, 0, pass: Hit),
                }
                : new[]
                {
                    new MagazineKey(0.44f, 0, 0, 0, pass: Rest), new MagazineKey(0.53f, 0f, -0.010f, 0.010f, -15f), new MagazineKey(0.64f, -0.020f, -0.095f, 0.018f, -18f, 4f, 8f),
                    new MagazineKey(0.80f, 0f, 0f, 0f, -8f, 0f, 10f, Rest, true), new MagazineKey(0.88f, 0f, 0f, 0f, -8f, 0f, 10f, Rest, true), new MagazineKey(1.07f, -0.030f, -0.120f, 0.030f, -28f, 10f, 14f),
                    new MagazineKey(1.18f, -0.002f, -0.022f, 0.016f, -19f), new MagazineKey(1.23f, 0f, -0.006f, 0.008f, -14f, pass: Rest), new MagazineKey(1.33f, 0, 0, 0, pass: Hit),
                };
            var left = new System.Collections.Generic.List<GrabKey>
            {
                new GrabKey(0f, Grab.Support), new GrabKey(0.07f, Grab.Support), new GrabKey(0.18f, Grab.Support, Flow, 0.7f, -0.030f, -0.030f, -0.030f),
                new GrabKey(0.33f, Grab.Magazine, Flow, 0.75f, -0.034f, -0.018f, -0.010f), new GrabKey(0.42f, Grab.Magazine, Hit),
            };
            if (empty)
            {
                // Lets go with a push, dips for the full one
                left.Add(new GrabKey(0.60f, Grab.Magazine));
                left.Add(new GrabKey(0.68f, Grab.Pouch, Flow, 0.7f, 0.060f, 0.170f, 0.060f));
                left.Add(new GrabKey(0.86f, Grab.Pouch));
                left.Add(new GrabKey(0.90f, Grab.Magazine));
            }
            // Opens and slides off to the side before it comes up underneath
            left.Add(new GrabKey(1.33f, Grab.Magazine));
            left.Add(new GrabKey(1.385f, Grab.Magazine, Flow, 0.55f, -0.028f, -0.030f, -0.006f));
            left.Add(new GrabKey(1.45f, Grab.UnderMagazine, Flow, 0f, -0.006f, -0.040f, 0f));
            left.Add(new GrabKey(1.50f, Grab.UnderMagazine, Hit));
            left.Add(new GrabKey(1.53f, Grab.UnderMagazine));
            if (empty)
            {
                left.Add(new GrabKey(1.68f, Grab.Handle, Flow, 0.55f, -0.045f, -0.030f, 0.030f));
                left.Add(new GrabKey(1.80f, Grab.Handle, Hit));
                left.Add(new GrabKey(1.985f, Grab.Handle));
                left.Add(new GrabKey(2.06f, Grab.Handle, Flow, 0.7f, -0.050f, 0.004f, -0.105f));
                left.Add(new GrabKey(2.24f, Grab.Support, Flow, 0.6f, -0.030f, -0.040f, 0.010f));
                left.Add(new GrabKey(2.34f, Grab.Support, Hit));
                clip.Action = new[] { new PartKey(1.82f, 1f), new PartKey(1.91f, 1.28f), new PartKey(1.985f, 1.28f), new PartKey(2.02f, 0f, Hit) };
            }
            else
            {
                left.Add(new GrabKey(1.72f, Grab.Support, Flow, 0.6f, -0.034f, -0.040f, 0.004f));
                left.Add(new GrabKey(1.82f, Grab.Support, Hit));
            }
            clip.Left = left.ToArray();
            var jolts = new System.Collections.Generic.List<Jolt>
            {
                new Jolt(0.03f, "Cloth"), new Jolt(0.42f, "", 0, 0.0022f, 0, -0.7f, 0, -0.8f), new Jolt(0.50f, "MagOut", 0, -0.0050f, 0.001f, 1.8f, 0, 1.6f),
                new Jolt(1.23f, "", 0, 0.0024f, 0, -0.6f, 0, 0.5f), new Jolt(1.33f, "MagIn", 0.001f, 0.0100f, 0.002f, -2.6f, 0.4f, -1.8f), new Jolt(1.50f, "MagTap", 0, 0.0085f, 0, -2.0f, 0, -1.0f),
            };
            if (empty)
            {
                jolts.Add(new Jolt(1.80f, "", -0.0015f, 0, -0.002f, 0, 0.8f, 0.5f));
                jolts.Add(new Jolt(2.02f, "BoltHome", 0.003f, -0.001f, 0.0110f, 1.5f, -1.2f, 2.6f));
                jolts.Add(new Jolt(2.34f, "", 0.001f, 0.0020f, 0, -0.4f, 0, -0.8f));
            }
            else jolts.Add(new Jolt(1.82f, "", 0.001f, 0.0024f, 0, -0.5f, 0, -0.9f));
            clip.Jolts = jolts.ToArray();
            return clip;
        }

        /// <summary>Swung up by the right hand alone; the left catches it.</summary>
        static Clip RifleRaise() => new Clip
        {
            Length = 0.86f,
            Gun = new[]
            {
                new Key(0f, 0.020f, -0.300f, -0.090f, 36f, -26f, 24f), new Key(0.20f, 0.012f, -0.060f, -0.030f, 6f, -14f, 16f), new Key(0.34f, -0.004f, 0.012f, -0.006f, -7f, 2f, -4f),
                new Key(0.50f, 0.001f, -0.006f, -0.006f, 1.6f, 0.6f, 2.2f), new Key(0.68f, 0f, 0.0010f, 0f, -0.3f, 0f, -0.4f), new Key(0.86f, 0, 0, 0),
            },
            Left = new[]
            {
                new GrabKey(0f, Grab.Support, Pass.Rest, 0.8f, -0.140f, -0.150f, -0.060f), new GrabKey(0.10f, Grab.Support, Pass.Flow, 0.8f, -0.120f, -0.130f, -0.050f),
                new GrabKey(0.32f, Grab.Support, Pass.Flow, 0.7f, -0.030f, -0.045f, 0.006f), new GrabKey(0.43f, Grab.Support, Pass.Hit),
            },
            Jolts = new[] { new Jolt(0.02f, "Draw"), new Jolt(0.43f, "", 0.001f, 0.0046f, 0f, -1.1f, 0.3f, -1.2f) },
        };

        /// <summary>One side, the chamber, the other side.</summary>
        static Clip RifleInspect()
        {
            const Pass Rest = Pass.Rest, Hit = Pass.Hit, Flow = Pass.Flow;
            return new Clip
            {
                Length = 4.70f,
                Gun = new[]
                {
                    new Key(0f, 0, 0, 0), new Key(0.14f, 0.003f, -0.011f, -0.006f, 2f, 1.5f, 3f), new Key(0.62f, 0.014f, 0.112f, 0.106f, -17f, -38f, -20f), new Key(0.96f, 0.018f, 0.122f, 0.112f, -20f, -43f, -24f), new Key(1.26f, 0.017f, 0.117f, 0.113f, -18f, -44f, -19f),
                    new Key(1.56f, 0.016f, 0.116f, 0.110f, -17f, -41f, -14f), new Key(1.98f, -0.040f, 0.044f, 0.118f, 1f, 10f, 5f), new Key(2.40f, -0.100f, 0.106f, 0.128f, -13f, 50f, -8f, Rest),
                    new Key(2.66f, -0.103f, 0.103f, 0.112f, -12f, 51f, -9f), new Key(3.10f, -0.101f, 0.109f, 0.118f, -14f, 54f, -12f), new Key(3.34f, -0.090f, 0.098f, 0.128f, -10f, 46f, -8f),
                    new Key(4.02f, 0.001f, -0.012f, -0.007f, 2.2f, -0.8f, 2.6f), new Key(4.36f, 0f, 0.0015f, 0f, -0.4f, 0f, -0.5f), new Key(4.70f, 0, 0, 0),
                },
                Left = new[]
                {
                    new GrabKey(0f, Grab.Support), new GrabKey(1.94f, Grab.Support), new GrabKey(2.06f, Grab.Support, Flow, 0.6f, -0.034f, -0.018f, -0.020f), new GrabKey(2.28f, Grab.Handle, Flow, 0.5f, -0.034f, -0.014f, 0.024f),
                    new GrabKey(2.38f, Grab.Handle, Hit), new GrabKey(3.24f, Grab.Handle), new GrabKey(3.34f, Grab.Handle, Flow, 0.6f, -0.045f, -0.010f, -0.030f),
                    new GrabKey(3.50f, Grab.Support, Flow, 0.5f, -0.030f, -0.036f, 0.004f), new GrabKey(3.62f, Grab.Support, Hit),
                },
                Action = new[] { new PartKey(2.44f, 0f), new PartKey(2.66f, 0.62f), new PartKey(3.10f, 0.66f), new PartKey(3.20f, 0.58f), new PartKey(3.255f, 0f, Hit) },
                Jolts = new[]
                {
                    new Jolt(0.03f, "Cloth"), new Jolt(1.90f, "Cloth"), new Jolt(2.38f, "", -0.001f, 0, 0, 0, 0.6f, 0.5f), new Jolt(2.66f, "BoltBack", 0, 0, -0.003f, 0.4f),
                    new Jolt(3.255f, "BoltHome", 0.002f, -0.001f, 0.0080f, 1.2f, -0.8f, 1.8f), new Jolt(3.62f, "", 0.001f, 0.0030f, 0, -0.6f, 0, -1f),
                },
            };
        }

        public static readonly GunPose Pistol = new GunPose
        {
            Model = "Pistol",
            Hip = new Rigid(0.064f, -0.084f, 0.320f, -1f, -2.8f, 1f),
            Sights = new Rigid(0f, -0.0536f, 0.345f),
            Sprint = new Rigid(0.088f, -0.118f, 0.300f, -40f, -16f, 12f),
            Lowered = new Rigid(0.080f, -0.330f, 0.200f, 50f, -8f, 6f),
            Eye = V(0, 0.0536f, -0.042f),
            Right = new Hold(Palm(0.0372f, -0.0269f, -0.1042f, V(-0.028f, -0.109f, 0.994f), V(0.991f, 0.129f, 0.042f)), new FingerPose
            {
                Index = V(-8.6f, 64.0f, 49.5f), Middle = V(54.0f, 78.8f, 50.4f), Ring = V(42.0f, 75.0f, 48.0f), Little = V(12.0f, 71.2f, 45.6f),
                Spread = new Vector4(10.3f, 1.0f, -1.0f, -3.0f), Thumb = new Vector4(-73.0f, 105.0f, 58.0f, -38.0f),
            }),
            IndexOn = V(-8.6f, 64.0f, 49.5f), SpreadOn = 10.3f, IndexOff = V(-8.4f, 6.2f, 8.4f), SpreadOff = 28.1f,
            Left = new Hold(Palm(-0.0745f, -0.0671f, -0.0688f, V(0.331f, -0.084f, 0.940f), V(-0.939f, -0.123f, 0.320f)), new FingerPose
            {
                Index = V(45.0f, 52.8f, 38.4f), Middle = V(58.0f, 46.2f, 36.0f), Ring = V(53.0f, 36.3f, 60.0f), Little = V(51.0f, 95.0f, 60.0f),
                Spread = new Vector4(3.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-75.9f, 23.2f, 57.7f, 23.8f),
            }),
            UnderMagazine = new Hold(Palm(-0.0271f, -0.0867f, -0.0579f, V(0.460f, 0.091f, 0.883f), V(0.103f, -0.993f, 0.049f)), new FingerPose
            {
                Index = V(10.0f, 22.0f, 14.0f), Middle = V(12.0f, 24.0f, 14.0f), Ring = V(14.0f, 26.0f, 15.0f), Little = V(17.0f, 30.0f, 18.0f),
                Spread = new Vector4(2.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(-4.0f, -12.0f, 24.0f, 26.0f),
            }),
            OnMagazine = new Hold(Palm(-0.0324f, -0.0799f, -0.0673f, V(0.053f, 0.436f, 0.898f), V(-0.946f, -0.267f, 0.185f)), new FingerPose
            {
                Index = V(30.0f, 79.2f, 65.0f), Middle = V(66.0f, 92.4f, 65.0f), Ring = V(51.0f, 100.0f, 65.0f), Little = V(88.0f, 100.0f, 65.0f),
                Spread = new Vector4(3.0f, 0.0f, -2.0f, -4.0f), Thumb = new Vector4(25.7f, -21.9f, 58.2f, 62.7f),
            }),
            ElbowRight = V(0.225f, -0.330f, 0.020f), ElbowLeft = V(-0.235f, -0.330f, 0.030f),
            KickMove = V(0.0006f, 0.0125f, -0.0300f), KickTurn = V(-10.0f, 1.0f, 2.0f),
            AimKickMove = V(0f, 0.0030f, -0.0180f), AimKickTurn = V(-4.2f, 0.3f, 0.9f), KickUp = 110f, KickBack = 10.5f, Weight = 0.45f,
            Action = "Slide", Travel = 0.034f, Cycle = 0.060f, TriggerPull = 18f,
            Muzzle = V(0, 0.030f, 0.146f), Port = V(0.014f, 0.036f, 0.030f), LowerSeconds = 0.20f, FlashAimed = 0.60f, CaseLength = 0.60f,
            Tactical = PistolReload(false), Empty = PistolReload(true), Raise = PistolRaise(), Inspect = PistolInspect(),
        };

        /// <summary>
        /// Lifted beside the face and rolled over so the open grip looks at you; the old magazine drops out by itself, the
        /// new one goes up and is driven home with the palm. Empty, the slide runs forward as the hands close again.
        /// </summary>
        static Clip PistolReload(bool empty)
        {
            const Pass Rest = Pass.Rest, Hit = Pass.Hit, Flow = Pass.Flow;
            var clip = new Clip { Length = empty ? 1.67f : 1.37f, Taken = 0.12f, Dropped = 0.18f, Fresh = 0.48f, Seated = 0.88f, Home = empty ? 1.16f : -1f };
            var gun = new System.Collections.Generic.List<Key>
            {
                new Key(0f, 0, 0, 0), new Key(0.05f, 0.002f, -0.007f, -0.004f, 3f, 0f, 2f), new Key(0.24f, 0.020f, 0.098f, 0.010f, -30f, -34f, -30f), new Key(0.42f, 0.021f, 0.088f, 0.012f, -25f, -31f, -25f),
                new Key(0.68f, 0.020f, 0.094f, 0.010f, -27f, -32f, -28f), new Key(0.80f, 0.020f, 0.088f, 0.010f, -24f, -31f, -25f), new Key(0.88f, 0.019f, 0.104f, 0.008f, -31f, -33f, -30f),
            };
            gun.AddRange(empty
                ? new[] { new Key(1.02f, 0.014f, 0.062f, 0.016f, -14f, -18f, -14f), new Key(1.16f, 0.006f, 0.026f, 0.008f, -5f, -7f, -4f), new Key(1.40f, 0, -0.006f, -0.004f, 1.8f, 0.5f, 1.4f), new Key(1.67f, 0, 0, 0) }
                : new[] { new Key(1.00f, 0.013f, 0.056f, 0.012f, -12f, -16f, -12f), new Key(1.20f, 0, -0.006f, -0.004f, 1.8f, 0.5f, 1.4f), new Key(1.37f, 0, 0, 0) });
            clip.Gun = gun.ToArray();
            clip.Magazine = new[]
            {
                new MagazineKey(0.12f, 0, 0, 0, pass: Rest), new MagazineKey(0.18f, 0f, -0.030f, -0.0081f), new MagazineKey(0.30f, 0f, -0.12f, -0.0324f), new MagazineKey(0.48f, 0, 0, 0, 0, 0, 0, Rest, true),
                new MagazineKey(0.64f, -0.006f, -0.125f, -0.030f, 8f, 0f, 4f), new MagazineKey(0.72f, 0f, -0.058f, -0.0157f, 0.4f), new MagazineKey(0.845f, 0f, -0.054f, -0.0146f), new MagazineKey(0.88f, 0, 0, 0, pass: Hit),
            };
            clip.Left = new[]
            {
                new GrabKey(0f, Grab.Support), new GrabKey(0.05f, Grab.Support), new GrabKey(0.26f, Grab.Pouch, Flow, 0.5f, 0.03f, 0.13f, 0f), new GrabKey(0.48f, Grab.Pouch), new GrabKey(0.52f, Grab.Magazine), new GrabKey(0.72f, Grab.Magazine),
                new GrabKey(0.775f, Grab.Magazine, Flow, 0.9f, -0.030f, -0.012f, -0.004f), new GrabKey(0.845f, Grab.UnderMagazine), new GrabKey(0.91f, Grab.UnderMagazine),
                new GrabKey(1.06f, Grab.Support, Flow, 0.8f, -0.055f, -0.030f, 0.045f), new GrabKey(1.15f, Grab.Support, Flow, 0.5f, -0.018f, -0.006f, 0.016f), new GrabKey(1.22f, Grab.Support, Hit),
            };
            var jolts = new System.Collections.Generic.List<Jolt> { new Jolt(0.03f, "Cloth"), new Jolt(0.14f, "PistolMagOut", 0, 0.003f, 0, -1.6f, 0, 1f), new Jolt(0.88f, "PistolMagIn", 0, 0.010f, 0, -3.4f, 0, -1.4f) };
            if (empty) jolts.Add(new Jolt(1.16f, "SlideHome", 0, -0.002f, 0.006f, 2.6f, 0, 1f));
            clip.Jolts = jolts.ToArray();
            return clip;
        }

        static Clip PistolRaise() => new Clip
        {
            Length = 0.56f,
            Gun = new[] { new Key(0f, 0.020f, -0.240f, -0.080f, 46f, -10f, 10f), new Key(0.16f, 0.006f, -0.030f, -0.020f, -4f, -4f, 6f), new Key(0.26f, -0.002f, 0.006f, 0f, -5f, 1f, -2f), new Key(0.40f, 0, -0.002f, 0, 0.8f, 0, 0.6f), new Key(0.56f, 0, 0, 0) },
            Left = new[] { new GrabKey(0f, Grab.Support, Pass.Rest, 0.7f, -0.080f, -0.120f, -0.030f), new GrabKey(0.20f, Grab.Support, Pass.Flow, 0.6f, -0.030f, -0.030f, 0f), new GrabKey(0.30f, Grab.Support, Pass.Hit) },
            Jolts = new[] { new Jolt(0.02f, "Draw"), new Jolt(0.30f, "", 0, 0.002f, 0, -0.8f, 0, -0.6f) },
        };

        /// <summary>In one hand: rolled over to one side, then the other, with a small toss of the wrist between.</summary>
        static Clip PistolInspect()
        {
            const Pass Rest = Pass.Rest, Hit = Pass.Hit, Flow = Pass.Flow;
            return new Clip
            {
                Length = 3.30f,
                Gun = new[]
                {
                    new Key(0f, 0, 0, 0), new Key(0.12f, 0f, -0.008f, -0.004f, 3f, 0f, 2f), new Key(0.50f, 0.012f, 0.050f, 0.030f, -14f, -58f, -14f), new Key(0.90f, 0.014f, 0.056f, 0.032f, -17f, -63f, -18f), new Key(1.30f, 0.013f, 0.052f, 0.033f, -14f, -60f, -10f),
                    new Key(1.50f, 0.006f, 0.040f, 0.030f, -4f, -36f, 4f), new Key(1.86f, -0.050f, 0.056f, 0.040f, -20f, 58f, 10f), new Key(2.20f, -0.053f, 0.060f, 0.042f, -23f, 63f, 14f), new Key(2.48f, -0.050f, 0.056f, 0.040f, -19f, 60f, 6f),
                    new Key(2.88f, 0f, -0.007f, -0.004f, 2.4f, -1f, 1.6f), new Key(3.08f, 0f, 0.001f, 0f, -0.5f, 0f, -0.4f), new Key(3.30f, 0, 0, 0),
                },
                Left = new[]
                {
                    new GrabKey(0f, Grab.Support), new GrabKey(0.06f, Grab.Support), new GrabKey(0.20f, Grab.Support, Flow, 0.6f, -0.050f, -0.030f, 0f), new GrabKey(0.50f, Grab.Support, Rest, 0.6f, -0.110f, -0.230f, -0.060f),
                    new GrabKey(2.48f, Grab.Support, Rest, 0.6f, -0.110f, -0.230f, -0.060f), new GrabKey(2.82f, Grab.Support, Flow, 0.6f, -0.036f, -0.026f, 0f), new GrabKey(2.94f, Grab.Support, Hit),
                },
                Jolts = new[] { new Jolt(0.03f, "Cloth"), new Jolt(1.52f, "Cloth"), new Jolt(2.94f, "", 0, 0.002f, 0, -0.9f, 0, -0.6f) },
            };
        }

        /// <summary>Where a full magazine waits at the belt: below the picture, on the left.</summary>
        public static readonly Rigid Pouch = new Rigid(-0.150f, -0.440f, 0.210f, -20f, 30f, 8f);
        /// <summary>The left hand round a grenade, seen from the grenade: gloves, and an orc's thick fingers.</summary>
        public static readonly Hold Ball = new Hold(Palm(-0.0584f, 0.0186f, -0.0880f, V(0.000f, 0.000f, 1.000f), V(-0.978f, 0.208f, 0.000f)), new FingerPose
        {
            Index = V(40.0f, 40.0f, 26.0f), Middle = V(32.0f, 40.0f, 26.0f), Ring = V(24.0f, 50.0f, 32.5f), Little = V(40.0f, 60.0f, 39.0f),
            Spread = new Vector4(6.0f, 1.0f, -4.0f, -9.0f), Thumb = new Vector4(1.7f, 11.6f, 1.9f, 41.6f),
        }), BallOrc = new Hold(Palm(-0.0662f, 0.0202f, -0.0820f, V(0.000f, 0.000f, 1.000f), V(-0.978f, 0.208f, 0.000f)), new FingerPose
        {
            Index = V(64.0f, 30.0f, 19.5f), Middle = V(48.0f, 40.0f, 26.0f), Ring = V(48.0f, 50.0f, 32.5f), Little = V(72.0f, 40.0f, 26.0f),
            Spread = new Vector4(6.0f, 1.0f, -4.0f, -9.0f), Thumb = new Vector4(39.6f, -18.4f, -3.5f, 40.5f),
        });
        /// <summary>A grenade held up beside the head for as long as the key is down; the hand as it lets go; and where the arm swings to.</summary>
        public static readonly Rigid Cocked = new Rigid(new Vector3(-0.235f, -0.150f, 0.370f), Rigid.Look(V(0.10f, 1f, -0.10f), V(-0.98f, 0.10f, -0.16f))),
            LetGo = new Rigid(new Vector3(-0.105f, 0.010f, 0.560f), Rigid.Look(V(0.12f, 0.62f, 0.78f), V(-0.10f, 0.78f, -0.62f))),
            Thrown = new Rigid(new Vector3(-0.085f, -0.235f, 0.500f), Rigid.Look(V(0.30f, -0.55f, 0.80f), V(0.05f, 0.82f, 0.56f)));
        /// <summary>The left hand raised to cast a skill, palm to the target.</summary>
        public static readonly Rigid Cast = new Rigid(new Vector3(-0.135f, -0.105f, 0.340f), Rigid.Look(V(0.14f, 1f, 0.42f), V(-0.10f, 0.40f, -1f)));
    }
}
