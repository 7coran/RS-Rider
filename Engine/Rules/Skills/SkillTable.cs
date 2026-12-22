using System.Collections.Generic;
using Sapien.Abilities;

namespace Sapien.Skills
{
    /// <summary>One skill: what the catalog says of it, and what it does.</summary>
    public sealed class SkillEntry
    {
        public readonly ushort Id;
        public readonly SkillInfo Info;
        public readonly SkillEffect[] Effects;
        /// <summary>Held skills that act when the key is let go (cook a grenade, then throw it).</summary>
        public readonly bool OnRelease;
        /// <summary>Has a cast bar and goes to the locked target, not to the crosshair.</summary>
        public bool Channeled => Info.Target == TargetMode.Target;

        internal SkillEntry(SkillInfo info)
        {
            Id = info.Id; Info = info;
            SkillTable.Make(info.Id, out Effects, out OnRelease);
        }
    }

    /// <summary>Every skill of the game by number. A skill with no effects yet is only its timing.</summary>
    public static class SkillTable
    {
        public static readonly SpecTable Specs = SpecTable.FromCatalog();
        static readonly SkillEntry[] ById = Build();

        public static SkillEntry Get(ushort id) => id < ById.Length ? ById[id] : null;

        static SkillEntry[] Build()
        {
            var all = new SkillEntry[SpecTable.MaxId];
            foreach (var info in SkillCatalog.All) all[info.Id] = new SkillEntry(info);
            return all;
        }

        internal static void Make(ushort id, out SkillEffect[] effects, out bool onRelease)
        {
            var yes = new List<SkillEffect>();
            onRelease = false;
            switch (id)
            {
                case SkillIds.Dash:
                    yes.Add(new DashEffect());
                    break;
                case SkillIds.Attack:
                    yes.Add(new WeaponAttackEffect());
                    break;

                // ---------------------------------------------------------------- Archer
                case SkillIds.VaultShot:
                    yes.Add(new MotorImpulseEffect
                    {
                        direction = MotorImpulseEffect.Direction.AwayFromAimFlat, speed = 9f, upward = 7.5f, cue = "vault",
                    });
                    yes.Add(new ShotEffect { damageScale = 1f, slowFraction = 0.4f, slowSeconds = 2f, cue = "shot" });
                    break;
                case SkillIds.GrappleArrow:
                    yes.Add(new GrappleEffect());
                    break;
                case SkillIds.Zipline:
                    yes.Add(new ShotEffect
                    {
                        style = ShotStyle.Rope, impact = ImpactAction.Zipline, speedScale = 2f, gravityScale = 0f, damageScale = 0.5f,
                        lifetime = 6f, cue = "shot",
                    });
                    break;
                case SkillIds.Perch:
                    yes.Add(new PerchEffect());
                    break;
                case SkillIds.PinningShot:
                    yes.Add(new ShotEffect
                    {
                        style = ShotStyle.Heavy, damageScale = 1.6f, radius = 0.1f, pinSeconds = 2f, pinDepth = 3f,
                        slowFraction = 0.5f, slowSeconds = 1f, cue = "shot",
                    });
                    break;
                case SkillIds.RainOfArrows:
                    yes.Add(new RainEffect());
                    break;
                case SkillIds.RicochetArrow:
                    yes.Add(new ShotEffect
                    {
                        style = ShotStyle.Ricochet, bounces = 3, damageGrowth = 0.25f, chainJumps = 4, chainRadius = 8f,
                        gravityScale = 0.3f, cue = "shot",
                    });
                    break;
                case SkillIds.HailstormFlask:
                    yes.Add(new LobEffect { style = ShotStyle.Flask, impact = ImpactAction.HailstormWall });
                    break;
                case SkillIds.SnareTrap:
                    yes.Add(new TrapEffect());
                    break;
                case SkillIds.SmokeArrow:
                    yes.Add(new ShotEffect { style = ShotStyle.Smoke, impact = ImpactAction.Smoke, damageScale = 0.4f, cue = "shot" });
                    break;
                case SkillIds.DecoyCloak:
                    yes.Add(new DecoyEffect());
                    break;
                case SkillIds.DeflectingVolley:
                    yes.Add(new DeflectEffect());
                    break;

                case 401: // Blink
                    yes.Add(new BlinkEffect { distance = 10f });
                    break;

                // ---------------------------------------------------------------- Gunner (numbers: GunnerRules)
                case SkillIds.Slide:
                    yes.Add(new SlideEffect());
                    break;
                case SkillIds.BlastJump:
                    yes.Add(new MotorImpulseEffect { direction = MotorImpulseEffect.Direction.Aim, speed = 14f, upward = 6f, cue = "blastjump" });
                    yes.Add(new AreaEffect
                    {
                        radius = GunnerRules.BlastJumpRadius, damage = 0f, weaponScale = GunnerRules.BlastJumpDamage, knockback = 6f, launch = 3f, cue = "",
                    });
                    break;
                case SkillIds.CombatRoll:
                    yes.Add(new DashEffect { cue = "roll" });
                    yes.Add(new LoadGunEffect());
                    break;
                case SkillIds.FragGrenade: // hold to cook, thrown on release
                    onRelease = true;
                    yes.Add(new ProjectileEffect
                    {
                        speed = 20f, gravity = 18f, radius = GunnerRules.FragSize, lifetime = GunnerRules.FragFuse, cookReducesLifetime = true,
                        bounces = GunnerRules.FragBounces, explodeOnContact = false, blastRadius = GunnerRules.FragRadius, damage = 0f,
                        weaponScale = GunnerRules.FragDamage, cue = "frag",
                    });
                    break;
                case SkillIds.PowderKeg:
                    yes.Add(new LobEffect
                    {
                        style = ShotStyle.Keg, impact = ImpactAction.Keg, speed = 17f, gravity = 17f, radius = 0.2f, kegScale = GunnerRules.KegDamage,
                    });
                    break;
                case SkillIds.PiercingRound:
                    yes.Add(new ChannelEffect
                    {
                        damageScale = GunnerRules.PierceDamage, pierceWidth = GunnerRules.PierceWidth, pierceLength = GunnerRules.PierceLength, cue = "pierce",
                    });
                    break;
                case SkillIds.SuppressingFire:
                    yes.Add(new ChannelEffect
                    {
                        damageScale = GunnerRules.SuppressDamage, tickScale = GunnerRules.SuppressDamage, tickSeconds = GunnerRules.SuppressEvery,
                        seconds = GunnerRules.SuppressSeconds, whileChanneling = true, slowFraction = GunnerRules.SuppressSlow,
                        slowSeconds = GunnerRules.SuppressSlowSeconds, slowEvery = GunnerRules.SuppressHoldEvery, cue = "suppress",
                    });
                    break;
                case SkillIds.DeployCover:
                    yes.Add(new CoverEffect());
                    break;
                case SkillIds.ConcussionShell:
                    yes.Add(new ConeBlastEffect());
                    yes.Add(new MotorImpulseEffect
                    {
                        direction = MotorImpulseEffect.Direction.AwayFromAim, speed = GunnerRules.ConcussionRecoil, upward = 0f, cue = "",
                    });
                    break;
                case 313: // Ground Slam
                    yes.Add(new SlamEffect());
                    break;
                case 321: // Parry
                    yes.Add(new SelfStatusEffect { status = CombatStatus.Parrying });
                    break;
                case SkillIds.ChainLightning:
                    yes.Add(new ChannelEffect { damageScale = 3.2f, leaps = 3, cue = "lightning" });
                    break;
                case SkillIds.RadiantLance:
                    yes.Add(new ChannelEffect { damageScale = 0.7f, tickScale = 0.7f, tickSeconds = 0.25f, seconds = 3f, whileChanneling = true, cue = "lance" });
                    break;
                case SkillIds.Penance:
                    yes.Add(new ChannelEffect { damageScale = 0.6f, tickScale = 0.45f, tickSeconds = 1f, seconds = 8f, cue = "brand" });
                    break;
                case 521: // Mend
                    yes.Add(new ProjectileEffect
                    {
                        speed = 16f, gravity = 12f, radius = 0.3f, lifetime = 3f, blastRadius = 3f,
                        damage = 0f, heal = 45f, explodeOnContact = true, cue = "mend",
                    });
                    break;
                case SkillIds.SpiritSteed: yes.Add(new RideEffect()); break;
                case SkillIds.CarrionWings: yes.Add(new WingsEffect()); break;
                case SkillIds.BoneStair: yes.Add(new StairEffect()); break;
                case 611: // Raise Hounds
                    yes.Add(new SummonEffect { kind = "Hound", count = 2, lifetime = 30f });
                    break;
                case 612: // Sic
                    yes.Add(new CommandMinionsEffect());
                    break;

                case SkillIds.Flashbang:
                    yes.Add(new ProjectileEffect { speed = 20f, gravity = 18f, radius = 0.1f, lifetime = 1.2f, bounces = 3, explodeOnContact = false, blastRadius = 0f, damage = 0.01f, cue = "flash" });
                    break;
                case SkillIds.Lunge:
                    yes.Add(new MotorImpulseEffect { direction = MotorImpulseEffect.Direction.Aim, speed = 15f, upward = 2f, cue = "lunge" });
                    yes.Add(new SpecialEffect());
                    break;
                case SkillIds.Levitate:
                    yes.Add(new PerchEffect { maxSeconds = 3f });
                    break;
                case SkillIds.Fireball:
                    yes.Add(new ProjectileEffect { speed = 26f, gravity = 4f, radius = 0.25f, lifetime = 3f, blastRadius = 3f, damage = 34f, cue = "fireball" });
                    break;
                case SkillIds.Polymorph:
                    yes.Add(new ProjectileEffect { speed = 24f, radius = 0.25f, lifetime = 2f, damage = 1f, cue = "polymorph" });
                    break;
                case SkillIds.TetherChain:
                case SkillIds.PhaseStep:
                case SkillIds.WhirlingEdge:
                case SkillIds.Execution:
                case SkillIds.WeaponThrow:
                case SkillIds.Intercept:
                case SkillIds.Disarm:
                case SkillIds.Portal:
                case SkillIds.Transposition:
                case SkillIds.GravityWell:
                case SkillIds.Meteor:
                case SkillIds.IceWall:
                case SkillIds.Counterspell:
                case SkillIds.Rewind:
                case SkillIds.Stasis:
                case SkillIds.Telekinesis:
                case SkillIds.SlowField:
                case SkillIds.GuardianLeap:
                case SkillIds.SpiritWalk:
                case SkillIds.Lifeline:
                case SkillIds.Updraft:
                case SkillIds.WrathOfDawn:
                case SkillIds.BarrierDome:
                case SkillIds.Cleanse:
                case SkillIds.SanctifiedGround:
                case SkillIds.Transfer:
                case SkillIds.Miracle:
                case SkillIds.Detonate:
                case SkillIds.Colossus:
                case SkillIds.ShieldWall:
                case SkillIds.PetrifyThrall:
                case SkillIds.Phylactery:
                case SkillIds.Feed:
                case SkillIds.Possess:
                    yes.Add(new SpecialEffect());
                    break;

                // ---------------------------------------------------------------- Tracking
                case SkillIds.CallOut:
                case SkillIds.Hark:
                case SkillIds.Bloodhound:
                case SkillIds.Veil:
                case SkillIds.Glimmer:
                case SkillIds.Dowse:
                    yes.Add(new SenseEffect());
                    break;
                case SkillIds.WatchingEye:
                    yes.Add(new WatchingEyeEffect());
                    break;
            }
            effects = yes.ToArray();
        }
    }
}
