using System.Numerics;
using Sapien.Abilities;

namespace Sapien.Skills
{
    /// <summary>How a shot looks and what it does at the end of its flight. Numbers travel over the network: only append.</summary>
    public enum ShotStyle : byte { Plain, Heavy, Ricochet, Smoke, Rope, Flask, Trap, Lob, Orb, Keg, Frag }

    /// <summary>What a shot leaves behind where it stops.</summary>
    public enum ImpactAction : byte { None, Smoke, Zipline, HailstormWall, Trap, Keg }

    /// <summary>Things skills leave standing in the world. What A and B mean is said beside each.</summary>
    public enum PlacedKind : byte
    {
        None,
        /// <summary>A rope from A to B anyone can ride.</summary>
        Zipline,
        /// <summary>A wall of molten glass centred on A, B = (half width, height, yaw).</summary>
        HailstormWall,
        /// <summary>Dart trap at A.</summary>
        SnareTrap,
        /// <summary>Smoke at A, B.X = radius.</summary>
        Smoke,
        /// <summary>A still copy of the caster at A, facing B.X degrees.</summary>
        Decoy,
        /// <summary>A ring of shots that follows the caster and knocks projectiles down.</summary>
        Deflector,
        /// <summary>A missed shot stuck at A, pointing along B (Retrieval).</summary>
        Pickup,
        /// <summary>Rain at A, B.X = radius, B.Y = shots.</summary>
        Rain,
        /// <summary>An eye at A on a surface facing B.</summary>
        WatchingEye,
        /// <summary>Powder keg at A. B.X = blast radius, B.Z = its damage; B.Y = ticks after the start it goes off (0 = not lit), negative once it has.</summary>
        Keg,
        /// <summary>A plate that stops enemy shots at A, B = (half width, height, yaw).</summary>
        Cover,
        /// <summary>A patch of ground round A that does something to whoever is in it, B.X = radius. The skill says what.</summary>
        Field,
    }

    public enum CombatStatus : byte { None, Parrying, Staggered, Stealthed, Invulnerable }

    /// <summary>
    /// The world a skill acts on. The server's makes shots fly and hits count; a client's draws the caster's own shots and
    /// placements at once and decides nothing. <c>who</c> is a character's number in that world.
    /// </summary>
    public interface ISkillWorld
    {
        /// <summary>True where results are decided.</summary>
        bool Decides { get; }
        /// <summary>How far along a ray the first other character stands, or <paramref name="far"/>. The server looks at where the caster saw them.</summary>
        float FirstBody(int who, Vector3 from, Vector3 way, float far);
        /// <summary>May this use go to the locked target, and where is it? The server checks reach, sight and friend or foe again.</summary>
        bool TryLock(int who, ushort target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed);

        void Shoot(in ShotLaunch launch);
        void Hit(in AreaHit hit);
        void Place(in PlaceRequest request);
        void Rain(in RainRequest request);
        void Channel(in ChannelStrike strike);
        void Status(int who, CombatStatus status, int ticks);
        void Summon(int who, string kind, int count, float seconds, Vector3 at);
        void Command(int who, Vector3 to);
        /// <summary>A skill that acts on others at once, or on thralls.</summary>
        void Special(int who, ushort skill, Vector3 at, Vector3 way) { }
        /// <summary>A tracking skill (rules in Sapien.Senses).</summary>
        void Sense(int who, ushort skill, in SkillUse use);
        /// <summary>For eyes and ears only.</summary>
        void Cue(string cue, Vector3 at, Vector3 way);
    }

    /// <summary>Replays and players nobody draws: movement skills still work, everything else goes nowhere.</summary>
    public sealed class NoSkillWorld : ISkillWorld
    {
        public static readonly NoSkillWorld Instance = new NoSkillWorld();
        public bool Decides => false;
        public float FirstBody(int who, Vector3 from, Vector3 way, float far) => far;
        public bool TryLock(int who, ushort target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed) { aimed = default; return false; }
        public void Shoot(in ShotLaunch launch) { }
        public void Hit(in AreaHit hit) { }
        public void Place(in PlaceRequest request) { }
        public void Rain(in RainRequest request) { }
        public void Channel(in ChannelStrike strike) { }
        public void Status(int who, CombatStatus status, int ticks) { }
        public void Summon(int who, string kind, int count, float seconds, Vector3 at) { }
        public void Command(int who, Vector3 to) { }
        public void Sense(int who, ushort skill, in SkillUse use) { }
        public void Cue(string cue, Vector3 at, Vector3 way) { }
    }

    public struct ShotLaunch
    {
        public int Who;
        public ushort Skill;
        public WeaponKind Weapon;
        public ShotStyle Style;
        public ImpactAction Impact;
        public Vector3 From, Velocity;
        /// <summary>m/s² downward.</summary>
        public float Gravity;
        public float Radius, Seconds;
        /// <summary>Bounces off surfaces before it stops, and what each adds to the damage.</summary>
        public int Bounces;
        public float DamageGrowth;
        /// <summary>After an enemy, leap to the nearest other one within ChainRadius.</summary>
        public int ChainJumps;
        public float ChainRadius;
        /// <summary>Area where it ends. 0 = only what it touches.</summary>
        public float BlastRadius;
        public float Damage, KegDamage, Heal;
        public bool ExplodeOnContact;
        /// <summary>Pinned for this long when a surface is within PinDepth behind the target.</summary>
        public float PinSeconds, PinDepth;
        public float SlowFraction, SlowSeconds;
        /// <summary>Zipline: the rope's other end.</summary>
        public Vector3 RopeFrom;
        public string Cue;
        /// <summary>Sent at the locked target, not at the crosshair.</summary>
        public bool Locked;

        /// <summary>Bullets are too fast to knock down.</summary>
        public readonly bool Deflectable => WeaponCatalog.Get(Weapon).Form != ShotForm.Bullet || Style == ShotStyle.Flask;
    }

    /// <summary>A blow within a sphere, or a capsule when End differs from Centre.</summary>
    public struct AreaHit
    {
        public int Who;
        public ushort Skill;
        public bool Locked;
        public Vector3 Centre, End;
        public float Radius, Damage, Heal;
        /// <summary>Knocks shots down as well.</summary>
        public bool Deflects;
        /// <summary>A blow with a weapon in hand, not a burst of something.</summary>
        public bool Melee;
        /// <summary>m/s: outward, and up.</summary>
        public float Knockback, Launch;
        public float SlowFraction, SlowSeconds;
    }

    public struct PlaceRequest
    {
        public int Who;
        public ushort Skill;
        public PlacedKind Kind;
        public WeaponKind Weapon;
        public Vector3 A, B;
        public float Seconds;
    }

    public struct RainRequest
    {
        public int Who;
        public ushort Skill;
        public WeaponKind Weapon;
        public Vector3 Centre;
        public float Radius;
        /// <summary>Shots drawn falling, and how many of them land on each enemy.</summary>
        public int Shots, ShotsPerTarget;
        public float DamagePerShot;
        public bool Locked;
    }

    /// <summary>A channelled skill lands on its target.</summary>
    public struct ChannelStrike
    {
        public int Who, Target;
        public ushort Skill;
        public float Damage;
        public int Leaps;
        public float LeapRadius, LeapKeeps;
        /// <summary>This much every TickSeconds for Seconds.</summary>
        public float TickDamage, TickSeconds, Seconds;
        /// <summary>Lasts only while the caster keeps channelling with the target in sight.</summary>
        public bool WhileChanneling;
        public float PierceWidth, PierceLength;
        public float SlowFraction, SlowSeconds, SlowEvery;
    }

    /// <summary>The locked target as one use sees it: where it was on the player's screen and how it was moving.</summary>
    public struct LockAim
    {
        public bool Active;
        public int Target;
        /// <summary>Middle of the body, and its velocity, Lag seconds before the player's view.</summary>
        public Vector3 Position, Velocity;
        public float Lag;

        public readonly Vector3 After(float seconds) => Position + Velocity * (Lag + seconds);

        /// <summary>Launch velocity that meets the target, in a straight line or a low arc.</summary>
        public readonly Vector3 Launch(Vector3 from, float speed, float gravity)
        {
            var d = After(0f) - from;
            float t = Combat.LockRules.LeadTime(d.X, d.Y, d.Z, Velocity.X, Velocity.Y, Velocity.Z, speed);
            var v = Ballistics.Solve(from, After(t), speed, gravity);
            for (int i = 0; i < 2 && gravity > 0.01f; i++)
            {
                // An arc takes longer than the straight line it was led for.
                var to = After(t) - from;
                float flat = System.MathF.Sqrt(v.X * v.X + v.Z * v.Z);
                if (flat < 0.1f) break;
                t = System.MathF.Sqrt(to.X * to.X + to.Z * to.Z) / flat;
                v = Ballistics.Solve(from, After(t), speed, gravity);
            }
            return v;
        }
    }
}
