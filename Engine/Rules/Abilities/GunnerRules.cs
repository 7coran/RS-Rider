using System;

// Pure C#: nothing under Abilities/Core may reference UnityEngine.
namespace Sapien.Abilities
{
    /// <summary>
    /// The numbers of the Gunner's skills, in one place: effects start from them, the assets are checked against
    /// them, and the simulated fights in Tests/CombatCore were tuned on them. Damage is in shots of the weapon
    /// in hand, times are seconds, lengths metres.
    ///
    /// What the class is about: explosives that also move you, and using the time a reload takes. None of it
    /// needs a gun: every skill fires, throws or sets off whatever the weapon in hand gives it.
    /// </summary>
    public static class GunnerRules
    {
        // ---- movement
        /// <summary>Slide: speed it starts at (a faster runner keeps theirs), how long, and the share of ground friction left.</summary>
        public const float SlideSpeed = 10.5f, SlideSeconds = 0.8f, SlideFriction = 0.12f;
        /// <summary>How much of a standing body is left to hit while sliding.</summary>
        public const float SlideHeight = 0.6f;
        public const float BlastJumpDamage = 0.8f, BlastJumpRadius = 3.5f;

        // ---- offence
        public const float FragDamage = 1.25f, FragRadius = 4f, FragFuse = 2.5f;
        /// <summary>How a thrown grenade bounces: its own size, how often, and the speed a bounce leaves it. Everyone's machine plays the same bounces.</summary>
        public const float FragSize = 0.12f, FragBounce = 0.6f;
        public const int FragBounces = 3;
        public const float KegDamage = 3.2f, KegRadius = 5f, KegSeconds = 30f;
        /// <summary>How near a shot must pass to a keg to set it off, measured from the middle of the keg.</summary>
        public const float KegSize = 0.5f, KegMiddle = 0.45f;
        public const int MaxKegs = 3;
        /// <summary>Ticks between a keg going off and the one beside it.</summary>
        public const int KegChainTicks = 6;
        public const float PierceDamage = 5.4f, PierceLength = 60f, PierceWidth = 0.6f;
        public const float SuppressDamage = 0.65f, SuppressEvery = 0.15f, SuppressSeconds = 3f;
        public const float SuppressSlow = 0.4f, SuppressSlowSeconds = 1.2f, SuppressHoldEvery = 1f;

        // ---- defence
        public const float CoverSeconds = 8f, CoverHalfWidth = 1.3f, CoverHeight = 1.25f, CoverAhead = 1.4f;
        /// <summary>Seconds a point of stopped damage takes off a cover's life: its time is its health.</summary>
        public const float CoverSecondsPerDamage = 0.12f;
        public const float ConcussionDamage = 0.8f, ConcussionLength = 6f, ConcussionRadius = 1.9f;
        public const float ConcussionPush = 9f, ConcussionLift = 3f, ConcussionRecoil = 8f;

        // ---- utility
        /// <summary>Kill Confirm: mana a finishing blow at full bonus gives back.</summary>
        public const float KillConfirmMana = 12f;

        /// <summary>
        /// Does a shot from (ax, ay, az) to (bx, by, bz) run into a cover that stands at (cx, cy, cz) and faces
        /// <paramref name="yaw"/> degrees? <paramref name="t"/> is how far along it is stopped (0 to 1). A cover
        /// stops shots from both sides; whose shots it lets through is the caller's business.
        /// </summary>
        public static bool CoverStops(float ax, float ay, float az, float bx, float by, float bz,
            float cx, float cy, float cz, float halfWidth, float height, float yaw, out float t)
        {
            double r = yaw * Math.PI / 180;
            float fx = (float)Math.Sin(r), fz = (float)Math.Cos(r); // the way it faces
            float da = (ax - cx) * fx + (az - cz) * fz, db = (bx - cx) * fx + (bz - cz) * fz;
            t = 0f;
            if (da > 0f == db > 0f) return false;
            t = da / (da - db);
            float x = ax + (bx - ax) * t - cx, y = ay + (by - ay) * t - cy, z = az + (bz - az) * t - cz;
            return Math.Abs(x * fz - z * fx) <= halfWidth && y >= -0.3f && y <= height;
        }

        /// <summary>Does a shot along a segment pass a keg standing at (kx, ky, kz) closely enough to set it off?</summary>
        public static bool KegStruck(float ax, float ay, float az, float bx, float by, float bz,
            float kx, float ky, float kz, float shotRadius, out float t)
        {
            ky += KegMiddle;
            float dx = bx - ax, dy = by - ay, dz = bz - az;
            float len2 = dx * dx + dy * dy + dz * dz;
            t = len2 < 1e-8f ? 0f : ((kx - ax) * dx + (ky - ay) * dy + (kz - az) * dz) / len2;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float x = ax + dx * t - kx, y = ay + dy * t - ky, z = az + dz * t - kz, r = KegSize + shotRadius;
            return x * x + y * y + z * z <= r * r;
        }
    }

    /// <summary>Keys and passives that make a playable set of one class: the skill book can lay them out at once.</summary>
    public sealed class ClassKit
    {
        public SkillClass Class;
        /// <summary>From the first key on (see PlayerInputReader for the default bindings). 0 = whatever is there stays.</summary>
        public ushort[] Keys;
        public ushort[] Passives;

        public static readonly ClassKit Archer = new ClassKit
        {
            Class = SkillClass.Archer,
            Keys = new ushort[] { SkillIds.Attack, SkillIds.PinningShot, SkillIds.RicochetArrow, SkillIds.RainOfArrows, SkillIds.SnareTrap,
                SkillIds.HailstormFlask, SkillIds.SmokeArrow, SkillIds.DeflectingVolley, SkillIds.DecoyCloak,
                SkillIds.VaultShot, SkillIds.GrappleArrow, SkillIds.Zipline, SkillIds.Perch },
            Passives = new ushort[] { SkillIds.TrackersEye, SkillIds.Retrieval, SkillIds.LobShot },
        };

        public static readonly ClassKit Gunner = new ClassKit
        {
            Class = SkillClass.Gunner,
            // Mouse, Q, E, (R reloads), F, 1, 2, 3, (4, 5, 6), then the movement skills under the left hand: Z, C, V.
            Keys = new ushort[] { SkillIds.Attack, SkillIds.FragGrenade, SkillIds.PiercingRound, 0, SkillIds.PowderKeg,
                SkillIds.ConcussionShell, SkillIds.SuppressingFire, SkillIds.DeployCover, 0, 0, 0,
                SkillIds.CombatRoll, SkillIds.Slide, SkillIds.BlastJump },
            Passives = new ushort[] { SkillIds.QuickHands, SkillIds.KillConfirm, SkillIds.ActiveReload, SkillIds.SoundMap },
        };

        public static readonly ClassKit Summoner = new ClassKit
        {
            Class = SkillClass.Summoner,
            // Mouse, Q, E, (R), F, 1 to 6, then the horse, the wings and the stair under the left hand: Z, C, V
            Keys = new ushort[] { SkillIds.Attack, SkillIds.Hounds, SkillIds.Sic, 0, SkillIds.Detonate,
                SkillIds.ShieldWall, SkillIds.Colossus, SkillIds.PetrifyThrall, SkillIds.Phylactery, SkillIds.Feed, SkillIds.Possess, SkillIds.SpiritSteed, SkillIds.CarrionWings, SkillIds.BoneStair },
            Passives = new ushort[] { SkillIds.SoulLink, SkillIds.Harvest, SkillIds.MirrorThralls },
        };

        public static readonly ClassKit Melee = new ClassKit
        {
            Class = SkillClass.Melee,
            Keys = new ushort[] { SkillIds.Attack, SkillIds.TetherChain, SkillIds.WhirlingEdge, SkillIds.Execution, SkillIds.Parry,
                SkillIds.WeaponThrow, SkillIds.Disarm, SkillIds.Intercept, SkillIds.IronStance, 0, 0, SkillIds.Lunge, SkillIds.PhaseStep },
            Passives = new ushort[] { SkillIds.Momentum, SkillIds.Grudge, SkillIds.ComboFlow, SkillIds.TwinGrip },
        };

        public static readonly ClassKit Magic = new ClassKit
        {
            Class = SkillClass.Magic,
            Keys = new ushort[] { SkillIds.Attack, SkillIds.Fireball, SkillIds.Telekinesis, SkillIds.Polymorph, SkillIds.Counterspell,
                SkillIds.GravityWell, SkillIds.Meteor, SkillIds.IceWall, SkillIds.SlowField, SkillIds.Stasis, SkillIds.Rewind,
                401, SkillIds.Levitate, SkillIds.Transposition },
            Passives = new ushort[] { SkillIds.Spellblade },
        };

        public static readonly ClassKit Healing = new ClassKit
        {
            Class = SkillClass.Healing,
            Keys = new ushort[] { SkillIds.Attack, 521, SkillIds.WrathOfDawn, SkillIds.Lifeline, SkillIds.Cleanse,
                SkillIds.BarrierDome, SkillIds.SanctifiedGround, SkillIds.Transfer, SkillIds.Miracle, 0, 0, SkillIds.GuardianLeap, SkillIds.SpiritWalk, SkillIds.Updraft },
            Passives = new ushort[] { SkillIds.Overflow, SkillIds.BattleMedic, SkillIds.TriageSight },
        };

        public static ClassKit Of(SkillClass c) => c switch { SkillClass.Archer => Archer, SkillClass.Gunner => Gunner, SkillClass.Summoner => Summoner, SkillClass.Melee => Melee, SkillClass.Magic => Magic, SkillClass.Healing => Healing, _ => null };
    }
}
