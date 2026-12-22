using System;
using Sapien.Mobs;
using Sapien.Zone;
using static System.MathF;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>
    /// How a creature's trunk is held at a moment: worked out from its <see cref="FoeState"/> alone, so that the server, which
    /// decides what a shot hits, and the client, which draws the body (Engine/Foes), agree on where its head is.
    /// Angles in degrees, lengths as shares of its leg.
    /// </summary>
    public struct FoePosture
    {
        /// <summary>The chest: bent forward, turned to the right.</summary>
        public float Lean, Twist;
        /// <summary>The hips: down, and ahead of the feet.</summary>
        public float Sink, Step;
        /// <summary>0 upright to 1 down behind cover.</summary>
        public float Crouch;
        /// <summary>0 walks to 1 runs; the head hanging.</summary>
        public float Run, Hangs;

        /// <summary>A moment of a blow: before it lands a share of the wind-up (-1 to 0), after it seconds.</summary>
        readonly struct Beat
        {
            public readonly float At, Twist, Lean, Sink, Step;
            public Beat(float at, float twist, float lean, float sink, float step) { At = at; Twist = twist; Lean = lean; Sink = sink; Step = step; }
        }

        // Lifted as high as it goes and brought down on the flagstones: they jump.
        static readonly Beat[] s_slam = { new(-1f, 0, 0, 0, 0), new(-0.55f, 0, -14, -0.01f, -0.06f), new(-0.2f, 0, -18, -0.01f, -0.08f), new(0f, 0, 34, 0.2f, 0.26f), new(0.5f, 0, 32, 0.2f, 0.24f), new(0.95f, 0, 4, 0, 0) };
        // Wound up low behind the right leg, held there, and swung up and over with the whole body.
        static readonly Beat[] s_long = { new(-1f, 0, 0, 0, 0), new(-0.62f, -50, 14, 0.12f, -0.1f), new(-0.38f, -58, 16, 0.14f, -0.12f), new(-0.2f, -34, -8, 0.04f, -0.04f), new(0f, 14, 34, 0.2f, 0.3f), new(0.45f, 18, 34, 0.2f, 0.28f), new(1f, 0, 4, 0, 0) };
        static readonly Beat[] s_fell = { new(-1f, 0, 0, 0, 0), new(-0.45f, -42, -8, 0.03f, -0.1f), new(-0.2f, -46, -9, 0.03f, -0.1f), new(0f, 18, 18, 0.08f, 0.3f), new(0.14f, 38, 20, 0.08f, 0.3f), new(0.34f, 36, 18, 0.08f, 0.24f), new(0.75f, 0, 4, 0, 0) };
        static readonly Beat[] s_stab = { new(-1f, -8, 0, 0, 0), new(-0.35f, -32, 2, 0.04f, -0.05f), new(0f, 28, 15, 0.07f, 0.26f), new(0.12f, 30, 15, 0.07f, 0.26f), new(0.42f, 0, 3, 0, 0) };
        static readonly Beat[] s_butt = { new(-1f, 0, 0, 0, 0), new(-0.4f, -30, -3, 0, 0), new(0f, 26, 12, 0.04f, 0.2f), new(0.45f, 0, 0, 0, 0) };
        static readonly Beat[] s_cuts = { new(-1f, 0, 0, 0, 0), new(-0.35f, -36, -6, 0, 0), new(0f, 26, 14, 0.05f, 0.24f), new(0.13f, 42, 16, 0.05f, 0.24f), new(0.28f, -14, 14, 0.05f, 0.26f), new(0.42f, -34, 8, 0.03f, 0.2f), new(0.7f, 0, 0, 0, 0) };
        static readonly Beat[] s_claws = { new(-1f, 0, 0, 0, 0), new(-0.4f, 0, -12, 0, -0.06f), new(0f, 0, 26, 0.06f, 0.24f), new(0.25f, 0, 22, 0.08f, 0.2f), new(0.6f, 0, 0, 0, 0) };
        static readonly Beat[] s_sweep = { new(-1f, 0, 0, 0, 0), new(-0.5f, -40, 0, 0.03f, -0.08f), new(-0.2f, -48, -2, 0.03f, -0.08f), new(0f, 16, 12, 0.07f, 0.2f), new(0.13f, 44, 14, 0.07f, 0.2f), new(0.34f, 46, 10, 0.05f, 0.16f), new(0.5f, -4, 14, 0.07f, 0.24f), new(0.68f, -38, 8, 0.05f, 0.2f), new(1.05f, 0, 0, 0, 0) };
        static readonly Beat[] s_sweeps = { new(-1f, 0, 0, 0, 0), new(-0.5f, -40, 0, 0.03f, -0.08f), new(-0.2f, -48, -2, 0.03f, -0.08f), new(0f, 16, 12, 0.07f, 0.2f), new(0.13f, 44, 14, 0.07f, 0.2f), new(0.34f, 46, 10, 0.05f, 0.16f), new(0.5f, -4, 14, 0.07f, 0.24f), new(0.68f, -40, 6, 0.05f, 0.2f), new(0.8f, -44, 4, 0.05f, 0.2f), new(1f, 16, 14, 0.08f, 0.26f), new(1.13f, 44, 16, 0.08f, 0.26f), new(1.6f, 0, 0, 0, 0) };

        // It goes down under its bell, heaves itself up and throws its back against it, twice, and stays bent when it rings.
        static readonly Beat[] s_toll = { new(-1f, 0, 0, 0, 0), new(-0.72f, 0, 40, 0.16f, 0.04f), new(-0.5f, 0, -20, -0.01f, -0.06f), new(-0.3f, 0, 34, 0.13f, 0.04f), new(-0.08f, 0, -26, -0.01f, -0.1f), new(0f, 0, 20, 0.2f, 0.1f), new(0.9f, 0, 34, 0.24f, 0.1f), new(1.6f, 0, 6, 0.03f, 0) };

        static Beat[] Blow(MobKind kind, int attack, int stage) => kind switch
        {
            MobKind.SmugglerHand => attack == 0 ? s_stab : null,
            MobKind.SmugglerLookout => attack == 0 ? s_butt : null,
            MobKind.SmugglerBruiser => attack == 0 ? s_fell : attack == 1 ? s_slam : attack == 3 ? s_long : null,
            MobKind.Bonewalker => attack == 0 ? s_cuts : null,
            MobKind.Drowned => attack == 1 ? s_claws : null,
            MobKind.Mourner => attack == 0 ? s_stab : null,
            MobKind.BellWarden => attack == 2 ? stage >= 2 ? s_sweeps : s_sweep : attack == 3 ? s_toll : null,
            _ => null,
        };

        /// <summary>One kind's trunk at rest: heights and depths of its joints over the floor, its leg, how it carries itself.</summary>
        public readonly struct Frame
        {
            public readonly float Leg, Stoop, Hangs, Sink, RunLean;
            public readonly Vec Hips, Spine, Chest, Neck, Head;
            public Frame(float leg, float stoop, float hangs, float sink, float runLean, float hipsY, float hipsZ, float spineY, float spineZ, float chestY, float chestZ, float neckY, float neckZ, float headY, float headZ)
            {
                Leg = leg; Stoop = stoop; Hangs = hangs; Sink = sink; RunLean = runLean;
                Hips = new Vec(0f, hipsY, hipsZ); Spine = new Vec(0f, spineY, spineZ); Chest = new Vec(0f, chestY, chestZ); Neck = new Vec(0f, neckY, neckZ); Head = new Vec(0f, headY, headZ);
            }
        }

        // The joints are those of Engine/Foes/rigs.json; Engine/Tests/Foes checks that they agree.
        static readonly Frame
            s_hand = new(0.816f, 0f, 0f, 0.035f, 17f, 0.977f, 0.019f, 1.083f, 0.008f, 1.251f, -0.009f, 1.496f, -0.018f, 1.581f, 0.005f),
            s_lookout = new(0.807f, 4f, 0f, 0.05f, 17f, 0.967f, 0.019f, 1.071f, 0.008f, 1.237f, -0.009f, 1.479f, -0.018f, 1.564f, 0.004f),
            s_bruiser = new(0.884f, 5f, 0f, 0.03f, 17f, 1.080f, 0.021f, 1.194f, 0.009f, 1.376f, -0.010f, 1.641f, -0.020f, 1.734f, 0.005f),
            s_bones = new(0.780f, 8f, 8f, 0.05f, 16f, 0.948f, 0.018f, 1.049f, 0.008f, 1.209f, -0.009f, 1.443f, -0.017f, 1.525f, 0.004f),
            s_drowned = new(0.780f, 14f, 16f, 0.07f, 14f, 0.935f, 0.018f, 1.035f, 0.008f, 1.196f, -0.009f, 1.430f, -0.017f, 1.512f, 0.004f),
            s_mourner = new(0.884f, 6f, 12f, 0.03f, 9f, 1.051f, 0.021f, 1.165f, 0.009f, 1.348f, -0.010f, 1.613f, -0.020f, 1.705f, 0.005f),
            s_warden = new(1.163f, 0f, 0f, 0.05f, 12f, 1.449f, -0.069f, 1.632f, -0.097f, 1.964f, -0.069f, 2.353f, 0.229f, 2.399f, 0.378f);

        public static ref readonly Frame Of(MobKind kind)
        {
            switch (kind)
            {
                case MobKind.SmugglerLookout: return ref s_lookout;
                case MobKind.SmugglerBruiser: return ref s_bruiser;
                case MobKind.Bonewalker: return ref s_bones;
                case MobKind.Drowned: return ref s_drowned;
                case MobKind.Mourner: return ref s_mourner;
                case MobKind.BellWarden: return ref s_warden;
                default: return ref s_hand;
            }
        }

        /// <param name="now">The moment, in ticks.</param>
        public static FoePosture Of(in FoeState s, float now)
        {
            ref readonly var f = ref Of(s.Kind);
            var p = new FoePosture { Lean = f.Stoop, Sink = f.Sink, Hangs = f.Hangs };
            if (s.State == MobState.Dead || s.Mood is FoeMood.Dead or FoeMood.Asleep) return p;
            // Every stage of a long fight stands another way: upright, bent under the bell, and at last like something that runs on all it has left.
            if (s.Kind == MobKind.BellWarden && s.Stage is var stage and > 0) { p.Lean += stage == 1 ? 11f : 24f; p.Sink += stage == 1 ? 0.04f : 0.13f; p.Hangs += stage == 1 ? 14f : -20f; }
            float ahead = s.Ahead, speed = Abs(ahead), pace = speed / Sqrt(f.Leg / 0.9f), go = Smooth(speed / 0.7f), wind = Math.Clamp((now - s.Start) / Math.Max(1f, s.Strike - s.Start), 0f, 1f), after = (now - s.Strike) / FoeWorld.Hz;
            p.Run = Smooth((pace - 2.2f) / 1.8f);
            bool strikes = s.State is MobState.Windup or MobState.Recover;
            p.Crouch = FoeShape.Lowered(in s) || s.Mood == FoeMood.Withdrawing && speed < 0.5f ? 1f : s.Mood == FoeMood.Stalking && !strikes ? 0.35f : 0f;
            p.Lean += (f.RunLean * p.Run + 2.5f * Math.Min(1f, pace)) * go * Sign(ahead) + 22f * p.Crouch;
            p.Sink += 0.035f * p.Run * go;
            if (strikes)
            {
                p.Hangs *= 0.3f;
                var shape = s.Shape;
                if (Blow(s.Kind, s.Attack, s.Stage) is { } beats)
                {
                    float t = s.State == MobState.Windup ? wind - 1f : after;
                    int i = 0;
                    while (i < beats.Length - 2 && t >= beats[i + 1].At) i++;
                    ref readonly var x = ref beats[i]; ref readonly var y = ref beats[i + 1];
                    float k = Math.Clamp((t - x.At) / (y.At - x.At), 0f, 1f);
                    k = y.At == 0f ? k * k : Smooth(k); // a blow gathers speed until it lands
                    p.Twist += x.Twist + (y.Twist - x.Twist) * k; p.Lean += x.Lean + (y.Lean - x.Lean) * k; p.Sink += x.Sink + (y.Sink - x.Sink) * k; p.Step += x.Step + (y.Step - x.Step) * k;
                }
                else if (shape == AttackShape.Charge)
                {
                    bool goes = s.State == MobState.Windup || s.Carried;
                    if (goes) { p.Lean += 22f * wind; p.Twist = -34f * wind; p.Sink += 0.1f * wind; }
                }
                else if (shape == AttackShape.Leap)
                {
                    if (s.State == MobState.Windup) { p.Sink += 0.26f * Smooth(wind * 1.6f); p.Lean += 24f * wind; }
                    else if (s.Carried) p.Lean += 14f;
                    else { float land = Exp(-Math.Max(0f, after - 0.35f) * 4f); p.Sink += 0.24f * land; p.Lean += 20f * land; }
                }
            }
            else if (s.State == MobState.Staggered)
            {
                // Stopped in the middle of its blow: thrown back on its heels, then bent double until it has its breath again. Start and Strike are this state's first and last tick.
                float t = (now - s.Start) / FoeWorld.Hz, left = (s.Strike - now) / FoeWorld.Hz, up = Smooth(left / 0.4f);
                float back = Smooth(t / 0.09f) * (1f - Smooth((t - 0.12f) / 0.3f)), bent = Smooth((t - 0.14f) / 0.32f) * up;
                p.Lean += -24f * back + (30f + 3f * Sin(t * 5f)) * bent; p.Twist += 20f * back + 5f * Sin(t * 3.1f) * bent; p.Sink += 0.03f * back + 0.15f * bent; p.Step -= 0.12f * back + 0.05f * bent; p.Hangs += -14f * back + 16f * bent;
            }
            return p;
        }

        /// <summary>The turns of the trunk's bones, bottom to top: to the right and forward, in degrees.</summary>
        public readonly (float yaw, float lean) Turn(int bone) => bone switch
        {
            0 => (Twist * 0.25f, Lean * 0.3f), 1 => (Twist * 0.55f, Lean * 0.6f), 2 => (Twist, Lean),
            3 => (Twist * 0.35f, Lean * 0.45f + Hangs * 0.4f), _ => (Twist * 0.08f, Lean * 0.18f + Hangs),
        };

        /// <summary>Where a point of the body at rest is now, when it is part of the hips (0), spine, chest, neck or head (4); in the body's own space.</summary>
        public readonly Vec Where(in Frame f, float duck, int bone, Vec rest)
        {
            Vec at = new(0f, f.Hips.Y - f.Leg * Sink - Crouch * duck * 0.9f, f.Hips.Z + Step * f.Leg - Crouch * duck * 0.18f);
            if (bone == 0) return at + Turned(Turn(0), rest - f.Hips);
            at += Turned(Turn(0), f.Spine - f.Hips);
            if (bone == 1) return at + Turned(Turn(1), rest - f.Spine);
            at += Turned(Turn(1), f.Chest - f.Spine);
            if (bone == 2) return at + Turned(Turn(2), rest - f.Chest);
            at += Turned(Turn(2), f.Neck - f.Chest);
            if (bone == 3) return at + Turned(Turn(3), rest - f.Neck);
            at += Turned(Turn(3), f.Head - f.Neck);
            return at + Turned(Turn(4), rest - f.Head);
        }

        /// <summary>A way turned with a bone.</summary>
        public readonly Vec Way(int bone, Vec way) => Turned(Turn(bone), way);

        static Vec Turned((float yaw, float lean) t, Vec v)
        {
            float a = t.lean * (PI / 180f), sin = Sin(a), cos = Cos(a);
            Vec b = new(v.X, v.Y * cos - v.Z * sin, v.Z * cos + v.Y * sin);
            a = t.yaw * (PI / 180f); sin = Sin(a); cos = Cos(a);
            return new Vec(b.X * cos + b.Z * sin, b.Y, b.Z * cos - b.X * sin);
        }

        static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
    }
}
