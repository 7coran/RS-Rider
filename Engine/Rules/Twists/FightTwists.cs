using System;
using Sapien.Combat;

namespace Sapien.Twists
{
    /// <summary>What the combat rules remember of one fighter, player or creature. Server only, all zero is a fresh start.</summary>
    public struct FightTwistState
    {
        /// <summary>Health that can still be won back, until <see cref="LostEnd"/>. The owner's health bar shows it.</summary>
        public float Lost;
        public int LostEnd;
        /// <summary>After a close call the next hit counts as a weak spot hit, until this tick.</summary>
        public int SharpEnd;
        public int CallRest;
        /// <summary>The airtime the bounces were counted in, by the tick it began.</summary>
        public int BounceAir;
        public int MeetRest;
        /// <summary>Down, and dead at this tick unless something happens. 0 = standing.</summary>
        public int DownEnd;
        public int DownRest;
        // a creature under a group chain
        public int ChainEnd, ChainRest, SlamRest;
        /// <summary>Wide open: every hit counts as a weak spot hit until this tick. Everybody sees it.</summary>
        public int OpenEnd;
        public ushort ChainBy, ChainSkill, ChainSkillBefore;
        public byte ChainLinks, Bounces, HelpTicks;

        public readonly bool Down => DownEnd != 0;
        public readonly bool WideOpen(int tick) => tick < OpenEnd;
    }

    /// <summary>What <c>Fight.Rounds</c> remembers of one fighter. Server only, all zero is a fresh start.</summary>
    public struct RoundState
    {
        /// <summary>A creature: struck by a player's skill, and somebody else's bullet sets it off until this tick. Everybody sees it.</summary>
        public int PrimeEnd, PrimeRest, PrimeBy;
        /// <summary>What the rounds in the gun do and how many of them are left; what the next magazine will be, if it is in by then.</summary>
        public MagazineKind Magazine, NextMagazine;
        public byte MagazineRounds, MagazineSet;
        public bool Reloading;
        public int NextMagazineEnd, MagazineRest;
        public readonly bool Primed(int tick) => tick < PrimeEnd;
    }

    /// <summary>What a magazine does, by the class of the last skill before it was loaded. In the order of the marks from <see cref="FightMarks.Slowing"/>.</summary>
    public enum MagazineKind : byte { Plain, Slowing, Breaking, Mending, Blinding }

    /// <summary>One hit as the place that settles hits knows it.</summary>
    public struct HitFacts
    {
        public int Tick;
        /// <summary>The attacker's number, not 0; the skill, or the basic attack.</summary>
        public ushort Attacker, Skill;
        /// <summary>Metres between them, and how far the attacker's feet are above the victim's.</summary>
        public float Distance, Above;
        public bool Melee;
        /// <summary>It had to fly there: an arrow or a grenade, not a bullet or a beam.</summary>
        public bool Flew;
        /// <summary>The tick the attacker left the ground, 0 = standing; its speed up or down; metres fallen from the top of this airtime.</summary>
        public int AttackerAirSince; public float AttackerRise, AttackerFell;
        /// <summary>The tick the victim left the ground, 0 = standing or a creature that always flies.</summary>
        public int VictimAirSince;
        public bool VictimIsPlayer;
        /// <summary>This is damage spilt over from another kill: it sets off nothing more.</summary>
        public bool Spilt;
        // for Landed only
        /// <summary>Damage as worked out, the victim's health before it, and the attacker's full health.</summary>
        public float Damage, VictimHealth, AttackerFull;
    }

    [Flags]
    public enum FightMarks : uint
    {
        None = 0, WonBack = 1, Sharp = 2, SkyShot = 4, DropStrike = 8, Bounce = 16, ChainLink = 32, ChainOpen = 64, CloseFinish = 128, GotUp = 256, Kill = 512, CloseCall = 1024,
        ShotDown = 2048, Airburst = 4096, Slam = 8192, Bowled = 16384,
        SetOff = 1 << 15, Slowing = 1 << 16, Breaking = 1 << 17, Mending = 1 << 18, Blinding = 1 << 19,
    }

    /// <summary>What a hit gives besides its damage. The caller hands it out.</summary>
    public struct FightResult
    {
        /// <summary>For the attacker.</summary>
        public float Health, Mana;
        /// <summary>Damage for the nearest other enemy within <see cref="FightTwists.SpillReach"/> metres of the victim (0 = none).</summary>
        public float Spill;
        /// <summary>For the attacker's movement: <see cref="MoveTwists.Reward"/>.</summary>
        public bool Bounce, FreshLegs;
        /// <summary>Points against a wind-up, see <see cref="BreakRules"/>.</summary>
        public int BreakPoints;
        public FightMarks Marks;
    }

    public enum DownStep : byte { Standing, Down, Up, Dead }

    /// <summary>
    /// The switchable combat rules. They never multiply damage by themselves: what they open counts as a weak spot hit, and
    /// <see cref="HitRules"/> still takes the better of the two, so no pile of rules makes anybody hit harder than a good aim does.
    ///
    /// Where hits are settled:
    /// <code>
    /// float rhythm = Math.Max(Rhythm.Bonus(...), FightTwists.Bonus(in attacker, in victim, in facts, on));
    /// facts.Damage = damage * HitRules.Multiplier(weak, locked, toPlayer, rhythm);
    /// FightResult r = FightTwists.Landed(ref attacker, ref victim, in facts, on);
    /// </code>
    /// Each call is a handful of comparisons, whatever the size of the fight.
    /// </summary>
    public static class FightTwists
    {
        // Winning back health: share of a hit that can be won back, most at once (share of full health), for how long; a hit worth
        // WinFull of the attacker's own full health takes the full share, near or far.
        public const float WinShare = 0.5f, WinMost = 0.4f, WinFull = 0.12f, WinNear = 0.4f, WinFar = 0.2f, NearMetres = 6f; public const int WinTicks = 300;
        // Close call: how fresh the dash must be, how long the reward keeps, rest between two.
        public const int CallTicks = 12, SharpTicks = 120, CallRestTicks = 90; public const float CallMana = 12f;
        public const float SkyMetres = 12f; public const int SkyTicks = 12;
        public const float DropMetres = 3f;
        // Bounce.
        public const float BounceAbove = 0.8f; public const int BouncesInARow = 3;
        public const float SpillShare = 0.6f, SpillReach = 8f;
        public const float FinishMetres = 4f, FinishHealth = 0.08f, FinishMana = 8f;
        // Chain.
        public const int ChainTicks = 150, ChainLength = 3, OpenTicks = 180, ChainRestTicks = 900;
        // Last stand.
        public const int DownTicks = 480, HelpNeeded = 150, DownRestTicks = 3600; public const float UpHealth = 0.3f; const int DownHitTicks = 60;

        /// <summary>The bonus these rules give a hit, to be compared with Rhythm's: 0 or the full one. Changes nothing.</summary>
        public static float Bonus(in FightTwistState attacker, in FightTwistState victim, in HitFacts f, Twist on) =>
            Why(in attacker, in victim, in f, on) != FightMarks.None ? HitRules.BestBonus : 0f;

        static FightMarks Why(in FightTwistState attacker, in FightTwistState victim, in HitFacts f, Twist on)
        {
            if (f.Spilt) return FightMarks.None;
            if ((on & (Twist.GroupChain | Twist.WallSlam | Twist.Primer)) != 0 && !f.VictimIsPlayer && f.Tick < victim.OpenEnd) return FightMarks.ChainOpen;
            if (on.Has(Twist.CloseCall) && f.Tick < attacker.SharpEnd) return FightMarks.Sharp;
            if (on.Has(Twist.SkyShot) && f.Flew && f.VictimAirSince != 0 && f.Tick - f.VictimAirSince >= SkyTicks && f.Distance >= SkyMetres) return FightMarks.SkyShot;
            if (on.Has(Twist.DropStrike) && f.Melee && f.AttackerAirSince != 0 && f.AttackerFell >= DropMetres) return FightMarks.DropStrike;
            return FightMarks.None;
        }

        /// <summary>A hit has been settled. Call once a hit, after its damage is known and before the victim's health changes.</summary>
        public static FightResult Landed(ref FightTwistState attacker, ref FightTwistState victim, in HitFacts f, Twist on)
        {
            var r = new FightResult { Marks = Why(in attacker, in victim, in f, on) };
            if (r.Marks == FightMarks.Sharp) attacker.SharpEnd = 0;
            bool kill = f.Damage >= f.VictimHealth;

            if (on.Has(Twist.WinBack) && attacker.Lost > 0f)
            {
                if (f.Tick >= attacker.LostEnd) attacker.Lost = 0f;
                else if (f.AttackerFull > 0f)
                {
                    // Overkill wins back no more than the kill itself.
                    float weight = MathF.Min(1f, MathF.Min(f.Damage, f.VictimHealth) / (f.AttackerFull * WinFull));
                    float back = attacker.Lost * weight * (f.Distance <= NearMetres ? WinNear : WinFar);
                    // The last crumbs come at once.
                    if (attacker.Lost - back < f.AttackerFull * 0.005f) back = attacker.Lost;
                    attacker.Lost -= back; r.Health += back;
                    if (back > 0f) r.Marks |= FightMarks.WonBack;
                }
            }

            if (on.Has(Twist.HeadBounce) && f.Melee && !f.Spilt && f.AttackerAirSince != 0 && f.AttackerRise <= 0f && f.Above >= BounceAbove)
            {
                if (attacker.BounceAir != f.AttackerAirSince) { attacker.BounceAir = f.AttackerAirSince; attacker.Bounces = 0; }
                if (attacker.Bounces < BouncesInARow) { attacker.Bounces++; r.Bounce = true; r.Marks |= FightMarks.Bounce; }
            }

            if (on.Has(Twist.GroupChain) && !f.VictimIsPlayer && !f.Spilt && !kill) Chain(ref victim, in f, ref r);

            if (!kill) return r;
            r.Marks |= FightMarks.Kill;
            if (on.Has(Twist.FreshLegs)) r.FreshLegs = true;
            if (on.Has(Twist.LastStand) && attacker.Down && !f.Spilt) { Rise(ref attacker, f.Tick); r.Health += f.AttackerFull * UpHealth; r.Marks |= FightMarks.GotUp; }
            else if (on.Has(Twist.CloseFinish) && !f.Spilt && f.Distance <= FinishMetres)
            {
                r.Health += f.AttackerFull * FinishHealth; r.Mana += FinishMana; r.Marks |= FightMarks.CloseFinish;
            }
            if (on.Has(Twist.Spill) && !f.Spilt) r.Spill = MathF.Min(f.Damage - f.VictimHealth, f.Damage * SpillShare);
            return r;
        }

        static void Chain(ref FightTwistState victim, in HitFacts f, ref FightResult r)
        {
            if (f.Skill <= Abilities.SkillIds.Attack || f.Tick < victim.ChainRest) return; // the basic attack and the plain dash are no skills
            if (f.Tick >= victim.ChainEnd) { victim.ChainLinks = 0; victim.ChainSkill = victim.ChainSkillBefore = 0; victim.ChainBy = 0; }
            if (f.Attacker == victim.ChainBy || f.Skill == victim.ChainSkill || f.Skill == victim.ChainSkillBefore) return;
            victim.ChainBy = f.Attacker;
            victim.ChainSkillBefore = victim.ChainSkill;
            victim.ChainSkill = f.Skill;
            victim.ChainEnd = f.Tick + ChainTicks;
            victim.ChainLinks++;
            r.Marks |= FightMarks.ChainLink;
            if (victim.ChainLinks < ChainLength) return;
            victim.ChainLinks = 0; victim.ChainEnd = 0;
            victim.OpenEnd = f.Tick + OpenTicks;
            victim.ChainRest = f.Tick + ChainRestTicks;
            r.BreakPoints = BreakRules.ControlPoints;
            r.Marks |= FightMarks.ChainOpen;
        }

        /// <summary>Somebody took damage. Call for players after <see cref="Landed"/>, and for damage from anything else.</summary>
        public static void Hurt(ref FightTwistState victim, float damage, float full, int tick, Twist on)
        {
            if (damage <= 0f) return;
            if (on.Has(Twist.LastStand) && victim.Down) { victim.DownEnd = Math.Max(tick + 1, victim.DownEnd - DownHitTicks); return; }
            if (!on.Has(Twist.WinBack)) return;
            float before = tick < victim.LostEnd ? victim.Lost : 0f;
            victim.Lost = MathF.Min(full * WinMost, before + damage * WinShare);
            victim.LostEnd = tick + WinTicks;
        }

        /// <summary>
        /// An attack went by. <paramref name="wouldHaveHit"/>: it covers the place this player was in <see cref="CallTicks"/> ticks ago
        /// (the server keeps that history for shots anyway). Returns the mana it gives, 0 when it was no close call.
        /// </summary>
        public static float Missed(ref FightTwistState f, bool wouldHaveHit, int dashStarted, int tick, Twist on)
        {
            if (!wouldHaveHit || !on.Has(Twist.CloseCall) || tick < f.CallRest || dashStarted > tick || tick - dashStarted > CallTicks) return 0f;
            f.CallRest = tick + CallRestTicks;
            f.SharpEnd = tick + SharpTicks;
            return CallMana;
        }

        // =====================================================================
        // Last stand
        // =====================================================================

        /// <summary>A hit would kill this player. True: they go down with one health instead. Once a minute at most.</summary>
        public static bool GoDown(ref FightTwistState f, int tick, Twist on)
        {
            if (!on.Has(Twist.LastStand) || f.Down || tick < f.DownRest) return false;
            f.DownEnd = tick + DownTicks;
            f.HelpTicks = 0;
            f.Lost = 0f;
            return true;
        }

        /// <summary>One tick of being down. <see cref="DownStep.Up"/> means back on the feet with <see cref="UpHealth"/> of full health.</summary>
        public static DownStep StepDown(ref FightTwistState f, bool helped, int tick)
        {
            if (!f.Down) return DownStep.Standing;
            // A hand that lets go for a moment loses a little, not all.
            f.HelpTicks = (byte)(helped ? f.HelpTicks + 1 : Math.Max(0, f.HelpTicks - 1));
            if (f.HelpTicks >= HelpNeeded) { Rise(ref f, tick); return DownStep.Up; }
            if (helped) { f.DownEnd++; return DownStep.Down; } // nobody dies in a friend's hands
            if (tick < f.DownEnd) return DownStep.Down;
            f.DownEnd = 0;
            return DownStep.Dead;
        }

        static void Rise(ref FightTwistState f, int tick) { f.DownEnd = 0; f.HelpTicks = 0; f.DownRest = tick + DownRestTicks; }
    }
}
