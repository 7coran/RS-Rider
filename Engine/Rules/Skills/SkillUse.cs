using System;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Player;

namespace Sapien.Skills
{
    /// <summary>One use of one skill: who, with what, and where they aim. Movement skills change <see cref="Me"/>.</summary>
    public ref struct SkillUse
    {
        public ISkillWorld World;
        public ISolids Solids;
        /// <summary>The caster. Only what the owner can predict may be changed here.</summary>
        public ref PlayerState Me;
        public int Who, Tick;
        public SkillEntry Skill;
        public Hand Hand;
        public WeaponKind Weapon;
        /// <summary>0.7 at the unlock level to 1.0 ten levels later.</summary>
        public float Potency;
        /// <summary>The hand, about chest height.</summary>
        public Vector3 From;
        public Vector3 Aim;
        /// <summary>What the crosshair is on, or a point far along the aim.</summary>
        public Vector3 Point, Normal;
        public bool OnSomething;
        /// <summary>The locked target, when this use goes to it. Movement and placed things always follow the camera.</summary>
        public LockAim Lock;
        /// <summary>How many summons follow the caster.</summary>
        public int Minions;
        /// <summary>Ticks the key was held (grenades).</summary>
        public int HeldTicks;
        public ref readonly AbilityLoadout Loadout;

        public readonly ushort Id => Skill.Id;
        public readonly WeaponInfo WeaponInfo => WeaponCatalog.Get(Weapon);
        public readonly float WeaponDamage => WeaponCatalog.Get(Weapon).Damage * Potency;
        public readonly bool Has(ushort passive) => Loadout.HasPassive(passive);

        /// <summary>Which way the caster moves, or faces when still.</summary>
        public readonly Vector3 Moving
        {
            get
            {
                var v = Me.Motor.Velocity; v.Y = 0f;
                return v.LengthSquared() > 0.25f ? Maths.Unit(v) : Facing;
            }
        }
        public readonly Vector3 Facing => Maths.Look(Me.Motor.FacingYaw, 0f);
        public readonly Vector3 FlatAim => Maths.Unit(new Vector3(Aim.X, 0f, Aim.Z), Facing);
    }

    /// <summary>What skills do to the caster's own movement. Predicted by the owner, so nothing else may be read or changed.</summary>
    public static class Forces
    {
        public static void Add(ref MotorState s, Vector3 v)
        {
            s.Velocity += v;
            if (v.Y > 0f) { s.Grounded = false; s.Jumping = true; } // no snapping to the ground until the fall begins
        }

        public static void Set(ref MotorState s, Vector3 v) => Add(ref s, v - s.Velocity);

        public static void Move(ref PlayerState p, Vector3 to, bool keepVelocity)
        {
            if (!keepVelocity) p.Motor.Velocity = Vector3.Zero;
            p.Motor.Grounded = p.Motor.Jumping = p.Motor.OnWall = false;
            p.Position = MotorSimulation.Quantize(to);
        }

        public static void Mode(ref MotorState s, MotorMode mode, Vector3 a, Vector3 b, float sign, int endTick)
        {
            s.Mode = mode;
            s.AnchorA = MotorSimulation.Quantize(a);
            s.AnchorB = MotorSimulation.Quantize(b);
            s.ZipSign = sign >= 0f ? 1f : -1f;
            s.ModeEndTick = endTick;
            s.Grounded = false;
            s.Jumping = mode == MotorMode.Grapple;
            if (mode == MotorMode.Hang) s.Velocity = Vector3.Zero;
        }

        // ---- by others, on the server only: the owner hears of it with the next news

        public static void Slow(ref MotorState s, float fraction, float seconds, int tick)
        {
            int permille = Maths.Clamp((int)MathF.Round(fraction * 1000f), 50, 1000);
            if (tick >= s.SlowEndTick || permille <= s.SlowPermille) s.SlowPermille = permille;
            s.SlowEndTick = Math.Max(s.SlowEndTick, tick + AbilityTime.ToTicks(seconds));
        }

        public static void Pin(ref MotorState s, float seconds, int tick)
        {
            s.PinEndTick = Math.Max(s.PinEndTick, tick + AbilityTime.ToTicks(seconds));
            s.Mode = MotorMode.Normal;
            s.Velocity = Vector3.Zero;
        }

        /// <summary>Off a perch or a rope.</summary>
        public static void KnockOff(ref MotorState s, int tick)
        {
            if (s.Mode is not (MotorMode.Hang or MotorMode.Zip or MotorMode.Rise)) return;
            s.Mode = MotorMode.Normal;
            s.ZipBlockedUntil = tick + 30;
        }
    }

    public static class Ballistics
    {
        /// <summary>Launch velocity that lands on a point in a low arc; out of reach, the 45 degree throw towards it.</summary>
        public static Vector3 Solve(Vector3 from, Vector3 to, float speed, float gravity)
        {
            var d = to - from;
            var flat = new Vector3(d.X, 0f, d.Z);
            float x = flat.Length(), y = d.Y;
            if (x < 0.01f) return Vector3.UnitY * speed;
            if (gravity <= 0.01f) return Maths.Unit(d) * speed;
            float v2 = speed * speed, inside = v2 * v2 - gravity * (gravity * x * x + 2f * y * v2);
            float angle = inside < 0f ? MathF.PI / 4f : MathF.Atan((v2 - MathF.Sqrt(inside)) / (gravity * x));
            return flat / x * (MathF.Cos(angle) * speed) + Vector3.UnitY * (MathF.Sin(angle) * speed);
        }

        /// <summary>Where the aim lands, or the ground under its far end.</summary>
        public static Vector3 GroundUnder(in SkillUse u)
        {
            var p = u.Point;
            if (u.OnSomething && u.Normal.Y > 0.5f) return p;
            return u.Solids.Ray(p + u.Normal * 0.2f + Vector3.UnitY * 0.5f, -Vector3.UnitY, 200f, out var hit) ? hit.Point : p;
        }

        /// <summary>The ground under the locked target, or where the aim lands without one.</summary>
        public static Vector3 GroundUnderTarget(in SkillUse u)
        {
            if (!u.Lock.Active) return GroundUnder(in u);
            var p = u.Lock.After(0f);
            return u.Solids.Ray(p, -Vector3.UnitY, 20f, out var hit) ? hit.Point : p;
        }
    }
}
