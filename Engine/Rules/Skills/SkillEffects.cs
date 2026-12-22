using System;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Player;

namespace Sapien.Skills
{
    /// <summary>
    /// A small piece of what a skill does at the moment it is delivered. <see cref="SkillTable"/> says which skill is made of which.
    /// Effects that only move the caster (<see cref="Predicted"/>) run on every replay; the rest once, where the world decides or,
    /// on the owner's machine, as pictures.
    /// </summary>
    public abstract class SkillEffect
    {
        public virtual bool Predicted => false;
        public abstract void Do(in SkillUse u);
    }

    /// <summary>Velocity change on the caster: Blast Jump, Vault Shot, leaps.</summary>
    public sealed class MotorImpulseEffect : SkillEffect
    {
        public enum Direction { Aim, AimFlat, Up, AwayFromAim, AwayFromAimFlat, MoveInput }

        public Direction direction = Direction.Aim;
        /// <summary>m/s added along the direction.</summary>
        public float speed = 12f;
        /// <summary>m/s added straight up on top of the direction.</summary>
        public float upward = 4f;
        /// <summary>Replace the current velocity instead of adding to it.</summary>
        public bool replaceVelocity;
        public string cue = "impulse";

        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            Vector3 dir;
            switch (direction)
            {
                case Direction.AimFlat: dir = u.FlatAim; break;
                case Direction.Up: dir = Vector3.UnitY; break;
                case Direction.AwayFromAim: dir = -u.Aim; break;
                case Direction.AwayFromAimFlat: dir = -u.FlatAim; break;
                case Direction.MoveInput: dir = u.Moving; break;
                default: dir = u.Aim; break;
            }
            Vector3 dv = dir * speed + Vector3.UnitY * upward;
            if (replaceVelocity) Forces.Set(ref u.Me.Motor, dv);
            else Forces.Add(ref u.Me.Motor, dv);
            u.World.Cue(cue, u.Me.Position, dir);
        }
    }

    /// <summary>Teleport along the aim up to a distance, stopping short of walls: Blink.</summary>
    public sealed class BlinkEffect : SkillEffect
    {
        public float distance = 10f;
        /// <summary>Capsule radius used to find a free spot.</summary>
        public float clearance = 0.35f;
        public bool keepVelocity = true;
        /// <summary>Ignore vertical aim, blink along the ground plane.</summary>
        public bool flat;
        /// <summary>On the ground, aiming below the horizon blinks along the ground instead of into it (the camera usually looks slightly down).</summary>
        public bool flattenDownwardOnGround = true;
        /// <summary>Height above the feet the free-path cast starts from.</summary>
        public float castHeight = 1f;

        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            Vector3 dir = u.Aim;
            if (flat || (flattenDownwardOnGround && u.Me.Motor.Grounded && dir.Y < 0f))
                dir = Maths.Unit(dir with { Y = 0f });
            if (dir.LengthSquared() < 1e-4f) dir = u.Facing;
            Vector3 up = Vector3.UnitY * castHeight;
            Vector3 from = u.Me.Position + up;
            float d = distance;
            if (u.Solids.Cast(from, from, clearance, dir, distance, out var hit)) d = MathF.Max(0f, hit.Far - 0.05f);
            // The free path is at cast height. Aiming down (in the air), the feet below its end can be
            // under the ground: stand them on it.
            Vector3 end = from + dir * d;
            Vector3 to = end - up;
            if (dir.Y < 0f && u.Solids.Ray(end, -Vector3.UnitY, castHeight, out var ground))
                to.Y = ground.Point.Y;
            u.World.Cue("blink-out", u.Me.Position, dir);
            Forces.Move(ref u.Me, to, keepVelocity);
            u.World.Cue("blink-in", to, dir);
        }
    }

    /// <summary>
    /// Ground Slam: drive straight down to the ground and hit around the landing point.
    /// Damage grows with the height fallen.
    /// </summary>
    public sealed class SlamEffect : SkillEffect
    {
        public float maxDrop = 40f;
        public float radius = 4f;
        public float baseDamage = 30f;
        /// <summary>Extra damage per metre fallen.</summary>
        public float damagePerMetre = 6f;
        public float launch = 9f;

        public override bool Predicted => true; // the drop is predicted; the hit below is for whoever decides

        public override void Do(in SkillUse u)
        {
            Vector3 p = u.Me.Position;
            float drop = 0f;
            Vector3 waist = p + Vector3.UnitY * 0.5f;
            if (u.Solids.Cast(waist, waist, 0.3f, -Vector3.UnitY, maxDrop, out var hit))
            {
                drop = MathF.Max(0f, hit.Far - 0.2f);
                Forces.Move(ref u.Me, p - Vector3.UnitY * drop, false);
                Forces.Set(ref u.Me.Motor, Vector3.Zero);
            }
            Vector3 at = u.Me.Position;
            u.World.Cue("slam", at, -Vector3.UnitY);
            if (!u.World.Decides) return;
            u.World.Hit(new AreaHit
            {
                Who = u.Who, Skill = u.Id, Centre = at, End = at, Radius = radius,
                Damage = (baseDamage + damagePerMetre * drop) * u.Potency, Launch = launch, Knockback = 2f,
            });
        }
    }

    /// <summary>Grenades and orbs: Frag Grenade (bouncing, fused), Mend (arcing heal orb), Fireball.</summary>
    public sealed class ProjectileEffect : SkillEffect
    {
        public float speed = 22f;
        /// <summary>m/s² downward. 0 = straight line.</summary>
        public float gravity = 0f;
        public float radius = 0.15f;
        /// <summary>Seconds before it bursts on its own.</summary>
        public float lifetime = 3f;
        /// <summary>Hold skills: seconds of cooking are taken off the lifetime (grenade cook).</summary>
        public bool cookReducesLifetime;
        public int bounces;
        public bool explodeOnContact = true;
        /// <summary>Area on burst. 0 = only what it touches.</summary>
        public float blastRadius;
        public float damage = 20f;
        /// <summary>Damage added on top = weapon damage x this.</summary>
        public float weaponScale;
        /// <summary>Heals allies it reaches instead of hurting them (Mend).</summary>
        public float heal;
        public string cue = "projectile";

        public override void Do(in SkillUse u)
        {
            float life = lifetime;
            if (cookReducesLifetime) life = MathF.Max(0.05f, life - AbilityTime.ToSeconds(u.HeldTicks));
            bool locked = heal <= 0f && u.Lock.Active;
            Vector3 dir = Maths.Unit(locked ? u.Lock.Launch(u.From, speed, gravity) : u.Point - u.From);
            if (dir.LengthSquared() < 1e-4f) dir = u.Aim;
            u.World.Shoot(new ShotLaunch
            {
                Who = u.Who, Skill = u.Id, Weapon = u.Weapon, Style = explodeOnContact ? ShotStyle.Orb : ShotStyle.Frag,
                From = u.From + dir * 0.4f, Velocity = dir * speed, Gravity = gravity,
                Radius = radius, Seconds = life, Bounces = bounces, BlastRadius = blastRadius, Damage = damage * u.Potency + u.WeaponDamage * weaponScale,
                Heal = heal * u.Potency, ExplodeOnContact = explodeOnContact, Cue = cue, Locked = locked,
            });
        }
    }

    /// <summary>Hit around a point: the caster, the aim point, or the ground under the aim.</summary>
    public sealed class AreaEffect : SkillEffect
    {
        public enum Where { Caster, AimPoint }

        public Where where = Where.Caster;
        public float radius = 3f;
        public float damage = 20f;
        /// <summary>Damage added on top = weapon damage x this.</summary>
        public float weaponScale;
        public float heal;
        public float knockback;
        public float launch;
        public string cue = "area";

        public override void Do(in SkillUse u)
        {
            bool locked = where == Where.AimPoint && heal <= 0f && u.Lock.Active;
            Vector3 c = where == Where.Caster ? u.Me.Position : locked ? u.Lock.After(0f) : u.Point;
            u.World.Cue(cue, c, Vector3.UnitY);
            if (!u.World.Decides) return;
            u.World.Hit(new AreaHit
            {
                Who = u.Who, Skill = u.Id, Locked = locked, Centre = c, End = c, Radius = radius,
                Damage = damage * u.Potency + u.WeaponDamage * weaponScale, Heal = heal * u.Potency,
                Knockback = knockback, Launch = launch, Melee = where == Where.Caster && weaponScale > 0f && u.WeaponInfo.Family == WeaponFamily.Melee,
            });
        }
    }

    /// <summary>A timed state on the caster: Parry window, Spirit Walk, Stasis on self.</summary>
    public sealed class SelfStatusEffect : SkillEffect
    {
        public CombatStatus status = CombatStatus.Parrying;
        /// <summary>0 = use the ability's active phase length.</summary>
        public float seconds;

        public override void Do(in SkillUse u)
        {
            if (!u.World.Decides) return;
            int ticks = seconds > 0f ? AbilityTime.ToTicks(seconds) : AbilityTime.ToTicks(u.Skill.Info.ActiveSeconds);
            u.World.Status(u.Who, status, ticks);
            u.World.Cue(status.ToString(), u.Me.Position, u.Aim);
        }
    }

    public sealed class SummonEffect : SkillEffect
    {
        public string kind = "Hound";
        public int count = 2;
        public float lifetime = 30f;

        public override void Do(in SkillUse u)
        {
            if (!u.World.Decides) return;
            u.World.Summon(u.Who, kind, count, lifetime, u.Me.Position + u.Facing * 1.5f);
        }
    }

    /// <summary>Sic: every minion rushes the aim point.</summary>
    public sealed class CommandMinionsEffect : SkillEffect
    {
        public override void Do(in SkillUse u)
        {
            if (!u.World.Decides) return;
            Vector3 to = u.Lock.Active ? u.Lock.After(0f) : u.Point;
            u.World.Command(u.Who, to);
            u.World.Cue("command", to, Vector3.UnitY);
        }
    }

    /// <summary>A skill of which everything is decided on the server: what each does is in <c>Fight.Art</c> and <c>Thralls.Use</c>.</summary>
    public sealed class SpecialEffect : SkillEffect
    {
        public override void Do(in SkillUse u)
        {
            if (u.World.Decides) u.World.Special(u.Who, u.Skill.Id, u.Point, u.Aim);
        }
    }

    /// <summary>Dash: the motor's own dash in the move direction (predicted).</summary>
    public sealed class DashEffect : SkillEffect
    {
        public string cue = "dash";

        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            u.Me.Motor.DashRequestTick = u.Tick;
            u.World.Cue(cue, u.Me.Position, u.Moving);
        }
    }

    /// <summary>
    /// Fire one or more shots of the weapon in the delivering hand: an arrow from a bow, a bullet from
    /// a gun, a spinning copy of a sword or hammer, a bolt from a staff, an ink stone from bare hands.
    /// Used by Attack (ranged), Vault Shot, Pinning Shot, Ricochet, Smoke Arrow, Zipline.
    /// With the Lob Shot passive, shots aimed high fall as artillery and burst.
    /// </summary>
    public sealed class ShotEffect : SkillEffect
    {
        /// <summary>Damage = weapon damage x this x potency.</summary>
        public float damageScale = 1f;
        /// <summary>Shot speed = weapon speed x this.</summary>
        public float speedScale = 1f;
        /// <summary>Shot gravity = weapon gravity x this.</summary>
        public float gravityScale = 1f;
        public float radius = 0.08f;
        public float lifetime = 4f;
        public ShotStyle style = ShotStyle.Plain;
        public ImpactAction impact = ImpactAction.None;
        public int bounces;
        public float damageGrowth;
        public int chainJumps;
        public float chainRadius = 8f;
        public float pinSeconds;
        public float pinDepth = 3f;
        public float slowFraction;
        public float slowSeconds;
        public int count = 1;
        public float spreadDegrees;
        /// <summary>Lob Shot passive: aim this many degrees above the horizon to fire artillery.</summary>
        public float lobPitch = 18f;
        public string cue = "shot";

        public override void Do(in SkillUse u)
        {
            WeaponInfo w = u.WeaponInfo;
            float speed = w.ShotSpeed * speedScale;
            float gravity = w.ShotGravity * 9.81f * gravityScale;
            ShotStyle st = style;
            float blast = 0f;
            Vector3 dir = Maths.Unit(u.Point - u.From);
            if (dir.LengthSquared() < 1e-4f) dir = u.Aim;

            // Shots that leave something behind (ropes, smoke) go where the player looks, lock or not.
            bool locked = impact == ImpactAction.None && u.Lock.Active;
            bool lob = !locked && impact == ImpactAction.None && u.Has(SkillIds.LobShot)
                       && MathF.Asin(Maths.Clamp(u.Aim.Y, -1f, 1f)) * Maths.ToDegrees > lobPitch;
            if (lob)
            {
                // Artillery: slow, heavy arcs that burst where they land.
                speed = MathF.Min(speed, 42f);
                gravity = MathF.Max(gravity, 14f);
                dir = u.Aim;
                st = ShotStyle.Lob;
                blast = 2.5f;
            }
            else if (locked) dir = Maths.Unit(u.Lock.Launch(u.From, speed, gravity));
            else if (gravity > 0.01f && u.OnSomething)
            {
                // Aim true: arc onto the crosshair point when it is in reach.
                Vector3 v = Ballistics.Solve(u.From, u.Point, speed, gravity);
                dir = Maths.Unit(v);
            }

            for (int i = 0; i < Math.Max(1, count); i++)
            {
                Vector3 d = dir;
                if (count > 1 && spreadDegrees > 0f)
                {
                    float t = count == 1 ? 0f : i / (float)(count - 1) - 0.5f;
                    d = Maths.Turn(t * spreadDegrees, dir);
                }
                u.World.Shoot(new ShotLaunch
                {
                    Who = u.Who, Skill = u.Id, Weapon = u.Weapon, Style = st, Impact = impact,
                    From = u.From + d * 0.5f, Velocity = d * speed, Gravity = gravity, Radius = radius,
                    Seconds = lifetime, Bounces = bounces, DamageGrowth = damageGrowth, ChainJumps = chainJumps,
                    ChainRadius = chainRadius, BlastRadius = blast, Damage = u.WeaponDamage * damageScale,
                    ExplodeOnContact = true, PinSeconds = pinSeconds, PinDepth = pinDepth,
                    SlowFraction = slowFraction, SlowSeconds = slowSeconds,
                    RopeFrom = u.Me.Position + Vector3.UnitY * 2.35f, Cue = cue,
                    Locked = locked,
                });
            }
            u.World.Cue(cue, u.From, dir);
        }
    }

    /// <summary>
    /// The basic attack with whatever is in hand: ranged weapons shoot (<see cref="ShotEffect"/>),
    /// melee weapons swing an arc in front (rewound to what the player saw). Guns fire by their own trigger, in <see cref="PlayerSim"/>.
    /// </summary>
    public sealed class WeaponAttackEffect : SkillEffect
    {
        public ShotEffect shot = new ShotEffect { cue = "attack" };
        /// <summary>Melee reach in front of the chest.</summary>
        public float reach = 2.4f;
        public float swingRadius = 0.9f;
        public float meleeDamageScale = 1f;

        public override void Do(in SkillUse u)
        {
            WeaponInfo w = u.WeaponInfo;
            switch (w.Family)
            {
                case WeaponFamily.Gun:
                    return; // the gun's own trigger fires; avoid a double shot
                case WeaponFamily.Melee:
                {
                    Vector3 look = u.Lock.Active ? Maths.Unit(u.Lock.After(0f) - u.From) : u.Aim;
                    Vector3 fwd = Maths.Unit(look with { Y = 0f });
                    if (fwd.LengthSquared() < 1e-4f) fwd = u.Facing;
                    Vector3 a = u.From + fwd * 0.4f, b = u.From + fwd * reach + Vector3.UnitY * look.Y;
                    u.World.Cue(u.Hand == Hand.Off ? "stab" : "slash", u.From, fwd);
                    if (!u.World.Decides) return;
                    u.World.Hit(new AreaHit
                    {
                        Who = u.Who, Skill = u.Id, Locked = u.Lock.Active, Centre = a, End = b, Radius = swingRadius,
                        Damage = u.WeaponDamage * WeaponCatalog.SwingDamage * meleeDamageScale, Knockback = 1.5f, Melee = true,
                    });
                    return;
                }
                default:
                    shot.Do(in u);
                    return;
            }
        }
    }

    /// <summary>Grapple Arrow: rope to the surface under the crosshair, however far; press again to let go.</summary>
    public sealed class GrappleEffect : SkillEffect
    {
        /// <summary>Longest a single grapple lasts.</summary>
        public float maxSeconds = 8f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            if (u.Me.Motor.Mode == MotorMode.Grapple) { u.Me.Motor.Mode = MotorMode.Normal; u.World.Cue("release", u.Me.Position, u.Aim); return; }
            if (!u.OnSomething) { u.World.Cue("miss", u.From, u.Aim); return; }
            Forces.Mode(ref u.Me.Motor, MotorMode.Grapple, u.Point, default, 1f, u.Tick + AbilityTime.ToTicks(maxSeconds));
            u.World.Cue("grapple", u.Point, u.Aim);
        }
    }

    /// <summary>Perch: drive a shot into the air beside you and hang from it; press again or jump to drop.</summary>
    public sealed class PerchEffect : SkillEffect
    {
        public float maxSeconds = 60f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            if (u.Me.Motor.Mode == MotorMode.Hang) { u.Me.Motor.Mode = MotorMode.Normal; return; }
            Forces.Mode(ref u.Me.Motor, MotorMode.Hang, u.Me.Position, default, 1f, u.Tick + AbilityTime.ToTicks(maxSeconds));
            u.World.Cue("perch", u.Me.Position + Vector3.UnitY * 2.3f, u.Aim);
        }
    }

    /// <summary>Spirit Steed: into the saddle, or out of it.</summary>
    public sealed class RideEffect : SkillEffect
    {
        public float seconds = 6f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            ref var m = ref u.Me.Motor;
            if (m.Mode == MotorMode.Ride) { m.Mode = MotorMode.Normal; return; }
            bool stands = m.Grounded;
            Forces.Mode(ref m, MotorMode.Ride, default, default, 1f, u.Tick + AbilityTime.ToTicks(seconds));
            m.Grounded = stands;
            // off at once, the way they were going
            var v = u.Moving * MathF.Max(9f, new Vector2(m.Velocity.X, m.Velocity.Z).Length());
            m.Velocity = new Vector3(v.X, m.Velocity.Y, v.Z);
            u.World.Cue("steed", u.Me.Position, u.Moving);
        }
    }

    /// <summary>Carrion Wings: up, then a glide. On the server the crows are counted, too.</summary>
    public sealed class WingsEffect : SkillEffect
    {
        public float seconds = 8f, lift = 11f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            ref var m = ref u.Me.Motor;
            Forces.Mode(ref m, MotorMode.Glide, default, default, 1f, u.Tick + AbilityTime.ToTicks(seconds));
            m.Velocity.Y = MathF.Max(m.Velocity.Y, lift);
            m.Jumping = true;
            if (u.World.Decides) u.World.Special(u.Who, u.Id, u.Point, u.Aim);
            u.World.Cue("crows", u.Me.Position + Vector3.UnitY * 2f, u.Aim);
        }
    }

    /// <summary>Bone Stair: lifted as high as there are minions to stand on, or as the ceiling allows.</summary>
    public sealed class StairEffect : SkillEffect
    {
        public float seconds = 8f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            float high = ThrallRules.StairHeight(u.Minions);
            var middle = u.Me.Position + Vector3.UnitY * 0.9f;
            if (u.Solids.Cast(middle, middle, 0.34f, Vector3.UnitY, high + 0.9f, out var roof)) high = MathF.Max(0f, roof.Far - 0.6f);
            if (high < 0.5f) return;
            Forces.Mode(ref u.Me.Motor, MotorMode.Rise, u.Me.Position + Vector3.UnitY * high, default, 1f, u.Tick + AbilityTime.ToTicks(seconds));
            u.Me.Motor.Velocity = default;
            if (u.World.Decides) u.World.Special(u.Who, u.Id, u.Point, u.Aim);
            u.World.Cue("bones", u.Me.Position, Vector3.UnitY);
        }
    }

    /// <summary>Rain of Arrows: the storm falls at once where you aim, using whatever the weapon shoots.</summary>
    public sealed class RainEffect : SkillEffect
    {
        public float radius = 4.5f;
        public int shots = 18;
        public int shotsPerTarget = 3;
        /// <summary>Each shot = weapon damage x this x potency.</summary>
        public float damageScale = 0.55f;

        public override void Do(in SkillUse u)
        {
            Vector3 c = Ballistics.GroundUnderTarget(in u);
            u.World.Rain(new RainRequest
            {
                Who = u.Who, Skill = u.Id, Weapon = u.Weapon, Centre = c,
                Radius = radius, Shots = shots, ShotsPerTarget = shotsPerTarget, DamagePerShot = u.WeaponDamage * damageScale,
                Locked = u.Lock.Active,
            });
            u.World.Cue("rain", c, -Vector3.UnitY);
        }
    }

    /// <summary>A lobbed thing that turns into something where it lands (Hailstorm Flask, thrown traps).</summary>
    public sealed class LobEffect : SkillEffect
    {
        public ShotStyle style = ShotStyle.Flask;
        public ImpactAction impact = ImpactAction.HailstormWall;
        public float speed = 19f;
        public float gravity = 16f;
        public float radius = 0.14f;
        /// <summary>Powder keg: what its blast does = weapon damage x this.</summary>
        public float kegScale;
        public string cue = "lob";

        public override void Do(in SkillUse u)
        {
            Vector3 target = Ballistics.GroundUnder(in u);
            Vector3 origin = u.From + Vector3.UnitY * 0.2f;
            Vector3 v = Ballistics.Solve(origin, target, speed, gravity);
            u.World.Shoot(new ShotLaunch
            {
                Who = u.Who, Skill = u.Id, Weapon = u.Weapon, Style = style,
                Impact = impact, From = origin, Velocity = v, Gravity = gravity, Radius = radius, Seconds = 6f,
                ExplodeOnContact = true, KegDamage = u.WeaponDamage * kegScale, Cue = cue,
            });
            u.World.Cue(cue, origin, v);
        }
    }

    /// <summary>Snare Trap: point, and a ghosted dart trap appears where you look (thrown in an arc with Trapper's Kit).</summary>
    public sealed class TrapEffect : SkillEffect
    {
        public float seconds = 60f;
        public LobEffect thrown = new LobEffect { style = ShotStyle.Trap, impact = ImpactAction.Trap, speed = 17f, gravity = 16f, cue = "trap-throw" };

        public override void Do(in SkillUse u)
        {
            if (u.Has(SkillIds.TrappersKit)) { thrown.Do(in u); return; }
            Vector3 at = Ballistics.GroundUnder(in u);
            u.World.Place(new PlaceRequest
            {
                Who = u.Who, Skill = u.Id, Kind = PlacedKind.SnareTrap,
                Weapon = u.Weapon, A = at, B = Vector3.Zero, Seconds = seconds,
            });
            u.World.Cue("point", at, u.Aim);
        }
    }

    /// <summary>Decoy Cloak: a still copy of you stays behind and you vanish (stealth is predicted).</summary>
    public sealed class DecoyEffect : SkillEffect
    {
        public float decoySeconds = 6f;
        public float stealthSeconds = 3f;
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            u.Me.Skills.StealthEnd = Math.Max(u.Me.Skills.StealthEnd, u.Tick + AbilityTime.ToTicks(stealthSeconds));
            u.World.Place(new PlaceRequest
            {
                Who = u.Who, Skill = u.Id, Kind = PlacedKind.Decoy, Weapon = u.Weapon,
                A = u.Me.Position, B = new Vector3(u.Me.Motor.FacingYaw, 0f, 0f), Seconds = decoySeconds,
            });
            u.World.Cue("decoy", u.Me.Position, u.Facing);
        }
    }

    /// <summary>Deflecting Volley: a ring of shots around you knocks down projectiles (not bullets) for the active phase.</summary>
    public sealed class DeflectEffect : SkillEffect
    {
        /// <summary>0 = the ability's active phase.</summary>
        public float seconds;

        public override void Do(in SkillUse u)
        {
            float s = seconds > 0f ? seconds : u.Skill.Info.ActiveSeconds;
            u.World.Place(new PlaceRequest
            {
                Who = u.Who, Skill = u.Id, Kind = PlacedKind.Deflector,
                Weapon = u.Weapon, A = u.Me.Position, B = Vector3.Zero, Seconds = s,
            });
            u.World.Cue("deflect", u.Me.Position, u.Aim);
        }
    }

    /// <summary>Slide: low and fast the way you are moving (predicted). The motor does the sliding.</summary>
    public sealed class SlideEffect : SkillEffect
    {
        public float seconds = GunnerRules.SlideSeconds;
        public string cue = "slide";

        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            if (u.Me.Motor.Mode != MotorMode.Normal) u.Me.Motor.Mode = MotorMode.Normal;
            u.Me.Motor.SlideEndTick = u.Tick + AbilityTime.ToTicks(seconds); u.Me.Motor.SlideWaits = true;
            u.World.Cue(cue, u.Me.Position, u.Moving);
        }
    }

    /// <summary>The gun in hand is loaded at once (Combat Roll). Predicted; other weapons have nothing to load.</summary>
    public sealed class LoadGunEffect : SkillEffect
    {
        public override bool Predicted => true;

        public override void Do(in SkillUse u)
        {
            GunRules.Load(ref u.Me.Gun, u.Me.Skills.DrawnSet);
        }
    }

    /// <summary>Deploy Cover: a waist-high plate in front of you that stops enemy shots.</summary>
    public sealed class CoverEffect : SkillEffect
    {
        public float seconds = GunnerRules.CoverSeconds;
        public float ahead = GunnerRules.CoverAhead;

        public override void Do(in SkillUse u)
        {
            Vector3 flat = new Vector3(u.Aim.X, 0f, u.Aim.Z);
            flat = flat.LengthSquared() > 1e-4f ? Maths.Unit(flat) : u.Facing;
            Vector3 at = u.Me.Position + flat * ahead;
            if (u.Solids.Ray(at + Vector3.UnitY, -Vector3.UnitY, 6f, out var hit)) at = hit.Point;
            u.World.Place(new PlaceRequest
            {
                Who = u.Who, Skill = u.Id, Kind = PlacedKind.Cover, Weapon = u.Weapon, A = at,
                B = new Vector3(GunnerRules.CoverHalfWidth, GunnerRules.CoverHeight, MathF.Atan2(flat.X, flat.Z) * Maths.ToDegrees), Seconds = seconds,
            });
            u.World.Cue("cover", at, flat);
        }
    }

    /// <summary>Concussion Shell: a short, wide blast that throws enemies and shots back. The recoil is a <see cref="MotorImpulseEffect"/> beside it.</summary>
    public sealed class ConeBlastEffect : SkillEffect
    {
        public float damageScale = GunnerRules.ConcussionDamage;
        public float length = GunnerRules.ConcussionLength;
        public float radius = GunnerRules.ConcussionRadius;
        /// <summary>m/s enemies are thrown away from you. 3 and more also breaks a wind-up.</summary>
        public float push = GunnerRules.ConcussionPush;
        public float lift = GunnerRules.ConcussionLift;
        public string cue = "concussion";

        public override void Do(in SkillUse u)
        {
            u.World.Cue(cue, u.From, u.Aim);
            if (!u.World.Decides) return;
            u.World.Hit(new AreaHit
            {
                Who = u.Who, Skill = u.Id, Centre = u.From + u.Aim * (radius * 0.5f),
                End = u.From + u.Aim * (length - radius), Radius = radius, Damage = u.WeaponDamage * damageScale,
                Knockback = push, Launch = lift, Deflects = true,
            });
        }
    }

    /// <summary>
    /// A channeled skill: goes to the locked target when its cast bar is full. It can hit at once, leap on to
    /// others, leave damage over time, or hold a beam on the target for as long as the key is held.
    /// Without a locked target the key does nothing (<see cref="PlayerSim"/> holds it back).
    /// </summary>
    public sealed class ChannelEffect : SkillEffect
    {
        /// <summary>Damage as it lands = weapon damage x this x potency.</summary>
        public float damageScale = 1f;
        public int leaps;
        public float leapRadius = 9f;
        public float leapKeeps = 0.65f;
        public float tickScale;
        public float tickSeconds = 1f;
        public float seconds;
        /// <summary>A held beam: ends when the key is let go or the target is out of sight.</summary>
        public bool whileChanneling;
        public float pierceWidth;
        public float pierceLength;
        public float slowFraction;
        public float slowSeconds;
        /// <summary>Held beam: seconds between one slow and the next. Each also counts towards breaking a wind-up.</summary>
        public float slowEvery;
        public string cue = "channel";

        public override void Do(in SkillUse u)
        {
            if (!u.Lock.Active) return;
            u.World.Channel(new ChannelStrike
            {
                Who = u.Who, Skill = u.Id, Target = u.Lock.Target, Damage = u.WeaponDamage * damageScale,
                Leaps = leaps, LeapRadius = leapRadius, LeapKeeps = leapKeeps,
                TickDamage = u.WeaponDamage * tickScale, TickSeconds = tickSeconds, Seconds = seconds, WhileChanneling = whileChanneling,
                PierceWidth = pierceWidth, PierceLength = pierceLength, SlowFraction = slowFraction, SlowSeconds = slowSeconds, SlowEvery = slowEvery,
            });
            u.World.Cue(cue, u.From, Maths.Unit(u.Lock.After(0f) - u.From));
        }
    }

    /// <summary>A tracking skill: what it shows is worked out by Sapien.Senses.</summary>
    public sealed class SenseEffect : SkillEffect
    {
        public override void Do(in SkillUse u)
        {
            u.World.Sense(u.Who, u.Id, in u);
            u.World.Cue(u.Id == SkillIds.Glimmer ? "glimmer" : "point", u.Me.Position, u.Aim);
        }
    }

    /// <summary>Watching Eye: an eye on the surface aimed at, or at the caster's feet when that is too far. Everybody sees it, so it can be broken or slipped past.</summary>
    public sealed class WatchingEyeEffect : SkillEffect
    {
        public float reach = Senses.SenseRules.EyeReach;

        public override void Do(in SkillUse u)
        {
            var feet = u.Me.Position;
            bool there = u.OnSomething && Vector3.DistanceSquared(u.Point, feet) < reach * reach;
            Vector3 at = there ? u.Point : feet, normal = there ? u.Normal : Vector3.UnitY;
            u.World.Place(new PlaceRequest { Who = u.Who, Skill = u.Id, Kind = PlacedKind.WatchingEye, Weapon = u.Weapon, A = at, B = normal, Seconds = Senses.SenseRules.EyeSeconds });
            u.World.Cue("point", at, normal);
        }
    }
}
