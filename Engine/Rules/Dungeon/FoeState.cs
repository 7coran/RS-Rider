using System;
using System.Buffers.Binary;
using Sapien.Mobs;
using Sapien.Zone;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    /// <summary>
    /// All that others need to know of one creature: enough to draw it, voice it and to work out what a shot at it hits.
    /// <see cref="Size"/> bytes on the wire. Client and server hold the same values, because the server rounds before it uses them.
    /// </summary>
    public struct FoeState : IEquatable<FoeState>
    {
        public const int Size = 24;

        public ushort Id;
        public MobKind Kind;
        public MobState State;
        public FoeMood Mood;
        public FoePastime Pastime;
        public Vec Pos;
        public float Yaw;
        /// <summary>The attack it is about, the tick that began and the tick it strikes.</summary>
        public byte Attack;
        public int Start, Strike;
        /// <summary>Behind its cover, under fire or reloading: a smaller mark.</summary>
        public bool Ducks;
        public bool Reloads;
        /// <summary>Way it aims up or down while it winds up (degrees, up is positive).</summary>
        public float Pitch;
        /// <summary>Metres a second it goes ahead (back: below 0).</summary>
        public float Ahead;
        /// <summary>A leap or a charge carries it now.</summary>
        public bool Carried;
        public Bark Bark;
        /// <summary>Counts its barks, so that the same one twice is heard twice.</summary>
        public byte Barks;
        /// <summary>0..<see cref="Whole"/>: health, for the bar above a target.</summary>
        public byte Health;
        /// <summary>How far players have got with breaking its wind-up, in 1/<see cref="Whole"/>; <see cref="Unbreakable"/> when it can't be broken.</summary>
        public byte Break;

        public const byte Whole = 200, Unbreakable = 255;

        public readonly AttackShape Shape => FoeCast.Of(Kind)?.Profile.Attacks is { } a && Attack < a.Length ? a[Attack].Shape : AttackShape.Melee;

        /// <summary>How far on a long fight is (0 = the first stage): <see cref="FoeTraits.Turns"/> it has been hurt past.</summary>
        public readonly int Stage
        {
            get
            {
                int n = 0;
                if (Health != 0 && FoeCast.Of(Kind) is { } t) while (n < t.Turns.Length && Health <= t.Turns[n] * Whole) n++;
                return n;
            }
        }

        /// <summary>To the grid the wire has: a centimetre, a fraction of a degree.</summary>
        public void Round()
        {
            Pos = new Vec(Cm(Pos.X) / 100f, Cm(Pos.Y) / 100f, Cm(Pos.Z) / 100f);
            Yaw = Turn(Yaw) * (360f / 65536f);
            Pitch = Math.Clamp((int)MathF.Round(Pitch), -90, 90);
            Ahead = Math.Clamp((int)MathF.Round(Ahead * 8f), -127, 127) / 8f;
        }

        static short Cm(float metres) => (short)Math.Clamp(MathF.Round(metres * 100f), short.MinValue, short.MaxValue);
        static ushort Turn(float degrees) => (ushort)(int)MathF.Round(degrees * (65536f / 360f));

        /// <param name="tick">The tick this is sent for: times are stored as distances from it.</param>
        public readonly void Write(Span<byte> to, int tick)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(to, Id);
            to[2] = (byte)((int)Kind);
            to[3] = (byte)((int)State | (int)Mood << 4);
            to[4] = (byte)((int)Pastime | (Attack & 3) << 3 | (Ducks ? 32 : 0) | (Reloads ? 64 : 0) | (Carried ? 128 : 0));
            BinaryPrimitives.WriteInt16LittleEndian(to[5..], Cm(Pos.X));
            BinaryPrimitives.WriteInt16LittleEndian(to[7..], Cm(Pos.Y));
            BinaryPrimitives.WriteInt16LittleEndian(to[9..], Cm(Pos.Z));
            BinaryPrimitives.WriteUInt16LittleEndian(to[11..], Turn(Yaw));
            BinaryPrimitives.WriteInt16LittleEndian(to[13..], (short)Math.Clamp(Start - tick, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(to[15..], (short)Math.Clamp(Strike - tick, short.MinValue, short.MaxValue));
            to[17] = (byte)(sbyte)Pitch;
            to[18] = (byte)Bark; to[19] = Barks; to[20] = Health; to[21] = Break;
            to[22] = (byte)(sbyte)(Ahead * 8f); to[23] = 0;
        }

        public static FoeState Read(ReadOnlySpan<byte> from, int tick) => new FoeState
        {
            Id = BinaryPrimitives.ReadUInt16LittleEndian(from), Kind = (MobKind)from[2], State = (MobState)(from[3] & 15), Mood = (FoeMood)(from[3] >> 4),
            Pastime = (FoePastime)(from[4] & 7), Attack = (byte)(from[4] >> 3 & 3), Ducks = (from[4] & 32) != 0, Reloads = (from[4] & 64) != 0, Carried = (from[4] & 128) != 0, Ahead = (sbyte)from[22] / 8f,
            Pos = new Vec(BinaryPrimitives.ReadInt16LittleEndian(from[5..]) / 100f, BinaryPrimitives.ReadInt16LittleEndian(from[7..]) / 100f, BinaryPrimitives.ReadInt16LittleEndian(from[9..]) / 100f),
            Yaw = BinaryPrimitives.ReadUInt16LittleEndian(from[11..]) * (360f / 65536f),
            Start = tick + BinaryPrimitives.ReadInt16LittleEndian(from[13..]), Strike = tick + BinaryPrimitives.ReadInt16LittleEndian(from[15..]),
            Pitch = (sbyte)from[17], Bark = (Bark)from[18], Barks = from[19], Health = from[20], Break = from[21],
        };

        public readonly bool Equals(FoeState o) => Id == o.Id && Kind == o.Kind && State == o.State && Mood == o.Mood && Pastime == o.Pastime && Pos == o.Pos && Yaw == o.Yaw && Attack == o.Attack
            && Start == o.Start && Strike == o.Strike && Ducks == o.Ducks && Reloads == o.Reloads && Pitch == o.Pitch && Ahead == o.Ahead && Carried == o.Carried && Bark == o.Bark && Barks == o.Barks && Health == o.Health && Break == o.Break;
        public override readonly bool Equals(object other) => other is FoeState o && Equals(o);
        public override readonly int GetHashCode() => Id;
    }

    /// <summary>
    /// What a shot at a creature can hit, from its <see cref="FoeState"/> alone: legs, trunk, and the weak spot
    /// (<see cref="WeakSpots"/>). The poses keep to these, so what is seen is what is hit.
    /// </summary>
    public struct FoeShape
    {
        /// <summary>The middles of the round ends, and the radius.</summary>
        public Vec LegsA, LegsB, TrunkA, TrunkB, SpotA, SpotB;
        public float LegsRadius, TrunkRadius, SpotRadius;
        /// <summary>The way the weak spot faces, or zero when it is open from every side; a shot counts when it comes from within <see cref="SpotMinCos"/>.</summary>
        public Vec SpotFacing;
        public float SpotMinCos;
        /// <summary>0 = none open now.</summary>
        public byte Spot;
        /// <summary>Everything lies within this of <see cref="Middle"/>: the first, cheap test.</summary>
        public Vec Middle;
        public float Around;

        /// <summary>Height, shoulder width halved, and how far it bends down to hide.</summary>
        public static (float tall, float wide, float duck) Build(MobKind kind) => kind switch
        {
            MobKind.SmugglerHand => (1.8f, 0.30f, 0.42f),
            MobKind.SmugglerLookout => (1.78f, 0.29f, 0.45f),
            MobKind.SmugglerBruiser => (1.95f, 0.40f, 0.30f),
            MobKind.Bonewalker => (1.72f, 0.25f, 0.3f),
            MobKind.Drowned => (1.72f, 0.33f, 0.3f),
            MobKind.Mourner => (1.95f, 0.28f, 0.3f),
            MobKind.BellWarden => (2.7f, 0.62f, 0.2f),
            _ => (1.8f, 0.3f, 0.3f),
        };

        /// <param name="now">The moment, in ticks: a blow bends the body it comes from.</param>
        public static FoeShape Of(in FoeState s, float now)
        {
            var (tall, wide, duck) = Build(s.Kind);
            Vec place = s.Pos;
            float a = s.Yaw * (MathF.PI / 180f), sin = MathF.Sin(a), cos = MathF.Cos(a);
            Vec Way(Vec v) => new Vec(v.X * cos + v.Z * sin, v.Y, v.Z * cos - v.X * sin);
            Vec At(Vec v) => place + Way(v);
            var h = new FoeShape { LegsRadius = wide * 0.72f, TrunkRadius = wide, Middle = place + new Vec(0f, tall * 0.5f, 0f), Around = tall * 0.5f + wide + 0.6f };
            if (s.Mood == FoeMood.Asleep)
            {
                // A heap of bones, a back just above the water.
                h.LegsA = h.LegsB = At(new Vec(0f, 0.2f, 0f));
                h.TrunkA = At(new Vec(0f, 0.25f, -0.35f)); h.TrunkB = At(new Vec(0f, 0.25f, 0.45f));
                return h;
            }
            ref readonly var f = ref FoePosture.Of(s.Kind);
            var p = FoePosture.Of(in s, now);
            h.LegsA = At(new Vec(0f, h.LegsRadius, 0f)); h.LegsB = At(p.Where(in f, duck, 0, f.Hips));
            h.TrunkA = h.LegsB; h.TrunkB = At(p.Where(in f, duck, 4, new Vec(0f, tall - wide * 0.75f, f.Head.Z)));
            var w = WeakSpots.For(s.Kind, s.State, s.Shape);
            if (w.Exists)
            {
                int on = SpotBone(s.Kind);
                h.SpotA = At(p.Where(in f, duck, on, w.A)); h.SpotB = At(p.Where(in f, duck, on, w.B));
                h.SpotRadius = w.Radius; h.Spot = w.Id; h.SpotFacing = Way(p.Way(on, w.Facing)); h.SpotMinCos = w.MinCos;
            }
            return h;
        }

        /// <summary>What carries the weak spot: hips 0, chest 2, neck 3, head 4.</summary>
        public static int SpotBone(MobKind kind) => kind switch { MobKind.SmugglerHand => 0, MobKind.Drowned => 3, MobKind.SmugglerLookout or MobKind.Mourner => 4, _ => 2 };

        /// <summary>Knees bent: under fire, behind cover, busy with a chest or a wound.</summary>
        public static bool Lowered(in FoeState s) => s.State is not (MobState.Windup or MobState.Recover) &&
            (s.Ducks || s.Mood == FoeMood.Calm && s.Pastime == FoePastime.Searching);

        /// <summary>
        /// Where a shot first meets it. <paramref name="way"/> has unit length; <paramref name="slack"/> widens everything
        /// (a thrown thing, an arrow). A weak spot counts when the shot passes through it, even if the body around it is met first.
        /// </summary>
        public readonly bool Hit(Vec from, Vec way, float far, float slack, out float at, out bool weak)
        {
            at = float.MaxValue; weak = false;
            Vec to = Middle - from;
            float along = Math.Clamp(Vec.Dot(to, way), 0f, far), reach = Around + slack;
            if ((to - way * along).LengthSquared() > reach * reach) return false;
            if (Capsule(from, way, TrunkA, TrunkB, TrunkRadius + slack, out float t)) at = t;
            if (Capsule(from, way, LegsA, LegsB, LegsRadius + slack, out t) && t < at) at = t;
            if (Spot != 0 && (SpotFacing == default || -Vec.Dot(way, SpotFacing) >= SpotMinCos) && Capsule(from, way, SpotA, SpotB, SpotRadius + slack * 0.5f, out t) && t <= far) { weak = true; at = Math.Min(at, t); }
            if (at <= far) return true;
            at = float.MaxValue; weak = false;
            return false;
        }

        /// <summary>First meeting of a ray with a capsule; 0 when it starts inside.</summary>
        public static bool Capsule(Vec from, Vec way, Vec a, Vec b, float r, out float at)
        {
            at = 0f;
            Vec ab = b - a, ao = from - a;
            float len = ab.LengthSquared(), k = len > 1e-9f ? Math.Clamp(Vec.Dot(ao, ab) / len, 0f, 1f) : 0f;
            if ((ao - ab * k).LengthSquared() <= r * r) return true;
            float best = float.MaxValue;
            if (len > 1e-9f)
            {
                float dAb = Vec.Dot(way, ab), oAb = Vec.Dot(ao, ab);
                float qa = len - dAb * dAb, qb = len * Vec.Dot(ao, way) - oAb * dAb, qc = len * ao.LengthSquared() - oAb * oAb - r * r * len, h = qb * qb - qa * qc;
                if (qa > 1e-9f && h >= 0f)
                {
                    float t = (-qb - MathF.Sqrt(h)) / qa, y = oAb + t * dAb;
                    if (t >= 0f && y >= 0f && y <= len) best = t;
                }
            }
            for (int i = 0; i < 2; i++)
            {
                Vec o = i == 0 ? ao : from - b;
                float q = Vec.Dot(o, way), h = q * q - (o.LengthSquared() - r * r);
                if (h < 0f) continue;
                float t = -q - MathF.Sqrt(h);
                if (t >= 0f && t < best) best = t;
            }
            at = best;
            return best < float.MaxValue;
        }
    }
}
