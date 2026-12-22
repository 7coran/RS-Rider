using System;

// Pure C#: nothing under Combat/Core may reference UnityEngine (Tests/CombatCore runs it without Unity).
namespace Sapien.Combat
{
    /// <summary>
    /// How much a hit does, whichever way it was delivered. There is one combat system and two ways to
    /// send a skill at an enemy: aim it (the crosshair is on the enemy) or lock it (the skill goes to the
    /// locked target). Both reach the same best damage by different skills:
    ///
    ///  * Precision: an aimed hit to the weak spot (a different one on every creature, the head on people).
    ///  * Rhythm: playing different skills one after another (<see cref="Rhythm"/>), aimed or locked.
    ///
    /// A hit takes the better of the two, never both, so nobody has to do both to keep up and switching
    /// between them mid-fight loses nothing. Locked hits always count as body hits and do a little less,
    /// because they rarely miss. The numbers come from the simulated fights in Tests/CombatCore (balance).
    /// </summary>
    public static class HitRules
    {
        /// <summary>Extra damage of an aimed weak spot hit, and of a hit at full Rhythm.</summary>
        public const float BestBonus = 0.5f;
        /// <summary>Damage of a locked hit compared with the same hit aimed at the body.</summary>
        public const float LockedDamage = 0.9f;
        /// <summary>The same against another player. People dodge, and a lock follows them far better than a
        /// hand does, so without this locking would beat aiming in every duel.</summary>
        public const float LockedDamageToPlayers = 0.6f;
        /// <summary>
        /// Gun rounds and the Gunner's skills against another player. They arrive at once where an arrow has to be
        /// led, which decides duels (people dodge) but hardly matters against creatures: with this a duel of rifle
        /// against bow is close (Tests/CombatCore, <c>classes</c>).
        /// </summary>
        public const float PowderToPlayers = 0.7f;

        /// <summary>Is this one of the Gunner's own skills?</summary>
        public static bool IsPowder(ushort skill) => skill / 100 == 2;

        public static float Multiplier(bool weak, bool locked, bool toPlayer, float rhythm)
        {
            float precision = weak && !locked ? BestBonus : 0f;
            return (!locked ? 1f : toPlayer ? LockedDamageToPlayers : LockedDamage) * (1f + Math.Max(precision, rhythm));
        }

        /// <summary>A hit worth the full bonus. These hits break wind-ups (<see cref="BreakRules"/>).</summary>
        public static bool IsPeak(bool weak, bool locked, float rhythm) => (weak && !locked) || rhythm >= BestBonus - 1e-4f;
    }

    /// <summary>What was special about a hit, for the attacker's hit marker.</summary>
    [Flags]
    public enum HitMarks : byte
    {
        None = 0,
        /// <summary>Aimed at the weak spot.</summary>
        Precise = 1,
        /// <summary>Did the full bonus, by aim or by Rhythm.</summary>
        Peak = 2,
        Kill = 4,
        /// <summary>A slug of the Bellringer's: it stays in there, at the place of the hit.</summary>
        Slug = 8,
        /// <summary>Every slug of the attacker's in this body went off at once.</summary>
        Toll = 16,
    }

    /// <summary>Replicated part of a player's Rhythm.</summary>
    [Serializable]
    public struct RhythmState
    {
        public byte Stacks;
        /// <summary>The last two skills that landed.</summary>
        public ushort Last, Before;
        /// <summary>Tick the stacks run out.</summary>
        public int End;
    }

    /// <summary>
    /// Rhythm: each hit from a skill that is not one of your last two adds a stack; every stack adds
    /// damage. Repeating yourself neither adds nor keeps it alive. The basic attack counts as a skill, so
    /// two skills and an attack are enough to climb. When no fresh skill lands for a while the stacks fall
    /// away one at a time, so a pause costs some of it, not all. Moving with a skill holds them.
    /// Server only; the owner sees the stacks.
    /// </summary>
    public static class Rhythm
    {
        public const int MaxStacks = 5;
        /// <summary>Ticks without a fresh skill before the stacks start to fall (4 s at 60 Hz).</summary>
        public const int WindowTicks = 240;
        /// <summary>Ticks between one stack falling and the next.</summary>
        public const int FallTicks = 30;

        public static int Stacks(in RhythmState s, int tick) =>
            s.Stacks == 0 || tick < s.End ? s.Stacks : Math.Max(0, s.Stacks - 1 - (tick - s.End) / FallTicks);

        public static float Bonus(in RhythmState s, int tick) => HitRules.BestBonus * Stacks(in s, tick) / MaxStacks;

        /// <summary>A skill hit something. Call after the hit's own damage is worked out.</summary>
        public static void Land(ref RhythmState s, ushort skill, int tick)
        {
            if (skill == 0) return;
            int stacks = Stacks(in s, tick);
            if (stacks == 0) s = default;
            if (skill == s.Last || skill == s.Before) return;
            s.Before = s.Last;
            s.Last = skill;
            s.Stacks = (byte)Math.Min(MaxStacks, stacks + 1);
            s.End = tick + WindowTicks;
        }

        /// <summary>A movement skill was used: what is left stays for a full window. It adds nothing and does
        /// not count as one of the last two, so dodging never spoils the order of play.</summary>
        public static void Hold(ref RhythmState s, int tick)
        {
            int stacks = Stacks(in s, tick);
            if (stacks == 0) return;
            s.Stacks = (byte)stacks;
            s.End = Math.Max(s.End, tick + WindowTicks);
        }
    }

    /// <summary>
    /// Breaking a big wind-up stops the attack and staggers the enemy. Both styles can do it: peak hits
    /// (weak spots, or hits at full Rhythm) chip at it, a control skill (pin, slow, knock back) takes a big piece.
    /// </summary>
    public static class BreakRules
    {
        public const int PeakPoints = 1;
        public const int ControlPoints = 3;
        /// <summary>Points to break an ordinary enemy's wind-up, and an elite's or boss's.</summary>
        public const int Normal = 2, Elite = 6;
        /// <summary>Wind-ups shorter than this are quick strikes: dodge them, they cannot be broken.</summary>
        public const float MinWindupSeconds = 0.8f;
        /// <summary>Seconds an elite cannot be broken again.</summary>
        public const float EliteRestSeconds = 12f;
        public const float StaggerSeconds = 1.6f;
    }
}
