using System;

// Pure C#: nothing under Abilities/Core may reference UnityEngine. The same code runs
// in Netcode's PredictionUpdate (server and owning client), in the offline driver,
// and in the out-of-Unity test harness (Tests/AbilityCore).
namespace Sapien.Abilities
{
    public enum SkillClass : byte { Archer, Gunner, Melee, Magic, Healing, Summoner,
        /// <summary>Not a class: finding, following and hiding, for everybody (7xx).</summary>
        Tracking }

    public enum SkillColumn : byte { Movement, Offense, Defence, Utility }

    public enum AbilityKind : byte
    {
        Active,
        /// <summary>Always on while slotted in a passive slot. Never pressed.</summary>
        Passive,
        /// <summary>Press to turn on, press again to turn off (stances).</summary>
        Toggle,
    }

    /// <summary>
    /// Which part of the body an action uses. Decides what can overlap.
    ///  Movement: overlaps everything. Cancels the recovery of hand actions (unless NoCancel).
    ///  Hand:     uses the main (right, big) or off (left, small) hand. A hand does one thing at a
    ///            time; the two hands overlap, so a hammer swing and a dagger stab play together.
    ///            A two-handed weapon (bow, rifle, greatsword, staff) makes every hand skill use both.
    ///  Instant:  overlaps everything; only its own charges.
    /// Nothing ever roots the caster: you can always move.
    /// </summary>
    public enum ActionChannel : byte { Movement, Hand, Instant }

    /// <summary>The hand a Hand skill prefers. Main = right (larger motions), Off = left (quick ones).</summary>
    public enum Hand : byte { Main, Off }

    /// <summary>What a weapon can do. Skills read as weapon-based but work with any weapon.</summary>
    [Flags]
    public enum WeaponFamily : byte
    {
        None = 0,
        Melee = 1 << 0,
        Bow = 1 << 1,
        Gun = 1 << 2,
        Focus = 1 << 3, // staves, wands, tomes: casters (magic, healing and summons scale with them)
    }

    /// <summary>How the effect reaches the world. Maps 1:1 to netcode primitives (NETWORKING.md).</summary>
    public enum Delivery : byte
    {
        None,
        Self,        // runs inside the motor step or on the caster only (predicted)
        Hitscan,     // lag-compensated ray
        Melee,       // lag-compensated sweep / overlap
        Projectile,  // server projectile + predicted launch, replicated flight
        AreaAtPoint, // rewound overlap at a point (or persistent ground effect)
        Cone,
        Beam,        // lag-compensated line, may last several ticks
        Summon,      // server-spawned minion
        Placed,      // server-placed interactive object (trap, keg, wall, portal)
        Link,        // persistent link between two points or entities (zipline, tether)
        Zone,        // persistent area that changes rules inside it (smoke, dome)
    }

    public enum TargetMode : byte
    {
        /// <summary>Aimed: goes where the crosshair is.</summary>
        Aim,
        GroundPoint, Self, Ally, AnyEntity,
        /// <summary>Channeled: a cast bar, then it goes to the locked enemy. The key does nothing without one.</summary>
        Target,
    }

    [Flags]
    public enum AbilityFlags : ushort
    {
        None = 0,
        /// <summary>Active phase lasts while the key is held, up to HoldMaxTicks.</summary>
        Hold = 1 << 1,
        /// <summary>Hand action whose recovery cannot be cancelled, even by movement (committed swings).</summary>
        NoCancel = 1 << 2,
        /// <summary>Only usable while airborne (Ground Slam).</summary>
        AirborneOnly = 1 << 3,
        /// <summary>Needs at least one living minion (Detonate, Feed, Bone Stair).</summary>
        NeedsMinion = 1 << 4,
        /// <summary>Tier IV capstone of its column.</summary>
        Capstone = 1 << 5,
        /// <summary>Hand skill that always uses both hands, whatever is equipped.</summary>
        BothHands = 1 << 6,
        /// <summary>Doesn't break stealth (Snare Trap).</summary>
        Stealthy = 1 << 7,
    }

    /// <summary>Loadout-wide rules granted by passives that change how the simulation itself works.</summary>
    [Flags]
    public enum SimRules : byte
    {
        None = 0,
        /// <summary>Relentless: hand recovery can be cancelled straight into another hand skill.</summary>
        RecoveryCancelIntoWeapon = 1 << 0,
        /// <summary>Quick Hands: swapping weapon sets cuts the recovery of both hands.</summary>
        SwapCancelsRecovery = 1 << 1,
    }

    /// <summary>Facts about the caster the simulation needs but does not own (from the motor and summons).</summary>
    [Flags]
    public enum CasterConditions : byte
    {
        None = 0,
        Airborne = 1 << 0,
        HasMinion = 1 << 1,
        /// <summary>Stunned, frozen or possessed-away: no actions at all.</summary>
        Incapacitated = 1 << 2,
    }
}
