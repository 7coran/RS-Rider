using System;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Combat
{
    /// <summary>
    /// Where guns and class skills meet: a creature struck by one player's skill is set off by another's bullet, and the last skill
    /// before a reload decides what that magazine does. Both only ever change what a creature can do, never the damage of a round.
    /// </summary>
    public sealed partial class Fight
    {
        // ---------------------------------------------------------------- struck by a skill, set off by a friend's bullet

        /// <summary>Ticks a creature stays primed, stands open afterwards, and rests; metres it reaches others; how near somebody else must be for it to begin.</summary>
        const int PrimeTicks = 240, SetOffOpen = 72, PrimeRestTicks = 480; const float SetOffReach = 4f, CompanyReach = 40f;

        void Prime(Body by, Body who, in HitInfo info)
        {
            if (!Twists.Has(Twist.Primer) || info.Skill <= SkillIds.Attack || info.Periodic || info.Spilt || who.Mind == null || who.Side == Side.Props || who.Dead) return;
            ref var t = ref who.Rounds;
            if (Tick < t.PrimeRest || Tick < t.PrimeEnd || !Company(by)) return;
            (t.PrimeEnd, t.PrimeBy) = (Tick + PrimeTicks, by.Id);
        }

        /// <summary>Alone nobody can set it off, so nobody is shown the sign.</summary>
        bool Company(Body by)
        {
            var near = new Along(this, by.Centre, Vector3.Zero, 0f, CompanyReach);
            while (near.Next()) if (near.Now is { Seat: not null, Dead: false } o && o != by && !Enemies(by, o)) return true;
            return false;
        }

        void SetOff(Body by, Body who)
        {
            ref var t = ref who.Rounds;
            if (!t.Primed(Tick) || t.PrimeBy == by.Id || !Twists.Has(Twist.Primer) || Find(t.PrimeBy) is { } first && Enemies(first, by)) return;
            Watcher.Twisted(by, who, FightMarks.SetOff, Tick);
            var near = new Along(this, who.Centre, Vector3.Zero, 0f, SetOffReach);
            while (near.Next())
            {
                var b = near.Now;
                if (b == who || b.Mind == null || b.Dead || b.Side == Side.Props || Tick < b.Rounds.PrimeRest || !Enemies(by, b)) continue;
                if (Vector3.DistanceSquared(b.Centre, who.Centre) < SetOffReach * SetOffReach && Clear(who.Centre, b.Centre)) Opened(b);
            }
            Opened(who);
        }

        void Opened(Body who)
        {
            ref var t = ref who.Rounds;
            (t.PrimeEnd, t.PrimeRest) = (0, Tick + PrimeRestTicks);
            if (who.Dead) return;
            who.Twist.OpenEnd = Math.Max(who.Twist.OpenEnd, Tick + SetOffOpen);
            who.Mind.Break(BreakRules.ControlPoints);
        }

        // ---------------------------------------------------------------- the last skill loads the magazine

        /// <summary>A skill counts for a magazine this long.</summary>
        const int SkillKeeps = 600;
        const float RoundSlow = 0.25f, RoundSlowFor = 1f, RoundMend = 0.015f, RoundMendReach = 15f, RoundBlind = 0.8f;
        /// <summary>Ticks between two rounds that mend, and between two that blind the same creature.</summary>
        const int RoundMendEvery = 8, RoundBlindEvery = 300;

        public static MagazineKind Loads(SkillClass c) => c switch
        {
            SkillClass.Archer or SkillClass.Magic => MagazineKind.Slowing,
            SkillClass.Gunner or SkillClass.Melee => MagazineKind.Breaking,
            SkillClass.Healing => MagazineKind.Mending,
            SkillClass.Summoner => MagazineKind.Blinding,
            _ => MagazineKind.Plain,
        };

        /// <summary>Every tick of every player: has a reload just come to its end?</summary>
        void WatchMagazine(Body by, Seat seat)
        {
            if (!Twists.Has(Twist.Rounds)) return;
            ref var t = ref by.Rounds;
            ref var gun = ref seat.State.Gun;
            for (int i = 0; i < seat.Events.Skills.Count; i++)
            {
                var e = seat.Events.Skills[i];
                if (e.Type != AbilityEventType.Delivered || e.AbilityId <= SkillIds.Attack || SkillTable.Get(e.AbilityId) is not { } skill || Loads(skill.Info.Class) is var kind && kind == MagazineKind.Plain) continue;
                (t.NextMagazine, t.NextMagazineEnd) = (kind, Tick + SkillKeeps);
            }
            bool reloading = gun.ReloadEnd != 0;
            bool done = t.Reloading && !reloading && gun.Set == t.MagazineSet && gun.Used(gun.Set) == 0;
            if (reloading && !t.Reloading) t.MagazineSet = gun.Set;
            t.Reloading = reloading;
            if (!done) return;
            var spec = GunRules.Spec(seat.Kit.Loadout.WeaponFor(gun.Set, Hand.Main));
            t.Magazine = Tick < t.NextMagazineEnd ? t.NextMagazine : MagazineKind.Plain;
            // counted by itself: rounds that skills put back later are plain ones, or one magazine would never end
            t.MagazineRounds = (byte)(t.Magazine == MagazineKind.Plain || spec == null ? 0 : spec.Magazine);
            t.NextMagazineEnd = 0;
            if (t.MagazineRounds > 0) Watcher.Twisted(by, null, (FightMarks)((uint)FightMarks.Slowing << (int)t.Magazine - 1), Tick);
        }

        /// <summary>One round has left the gun: what is it?</summary>
        MagazineKind TakeRound(Body by, Seat seat)
        {
            ref var t = ref by.Rounds;
            if (t.MagazineRounds == 0 || seat.State.Gun.Set != t.MagazineSet || !Twists.Has(Twist.Rounds)) return MagazineKind.Plain;
            t.MagazineRounds--;
            return t.Magazine;
        }

        void RoundHits(Body by, Body who, MagazineKind kind)
        {
            if (who.Mind == null || who.Side == Side.Props) return;
            if (kind == MagazineKind.Mending)
            {
                if (Tick < by.Rounds.MagazineRest || Neediest(by) is not { } friend) return;
                by.Rounds.MagazineRest = Tick + RoundMendEvery;
                Mend(friend, friend.MaxHealth * RoundMend, by);
            }
            if (who.Dead) return;
            if (kind == MagazineKind.Slowing) who.Slow(RoundSlow, RoundSlowFor, Tick);
            else if (kind == MagazineKind.Breaking) { if (Tick >= by.NextBreak) { by.NextBreak = Tick + GunRules.BreakTicks; who.Mind.Break(BreakRules.PeakPoints); } }
            else if (kind == MagazineKind.Blinding && Tick >= who.Rounds.MagazineRest) { who.Rounds.MagazineRest = Tick + RoundBlindEvery; who.Mind.Blind(RoundBlind); }
        }

        /// <summary>Of oneself and the friends near by, whoever has lost the largest share. Null when nobody has lost any.</summary>
        Body Neediest(Body by)
        {
            Body best = null;
            float least = 1f;
            var near = new Along(this, by.Centre, Vector3.Zero, 0f, RoundMendReach);
            while (near.Next())
            {
                var b = near.Now;
                if (b.Seat == null || b.Dead || b.Abroad != null || !Allies(by, b)) continue;
                float share = b.Health / (float)Math.Max(1, b.MaxHealth);
                if (share < least && Vector3.DistanceSquared(b.Centre, by.Centre) < RoundMendReach * RoundMendReach) (least, best) = (share, b);
            }
            return best;
        }
    }
}
