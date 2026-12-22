using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Player;
using Sapien.World;

namespace Sapien.Combat
{
    /// <summary>One slug of the Bellringer's in somebody. Its shooter owns it.</summary>
    public struct Slug
    {
        public Body Who;
        /// <summary>From their feet, in the way they faced.</summary>
        public Vector3 In;
        public bool Weak;
        public int Until;
    }

    public sealed partial class Fight
    {
        void Stick(Body by, Body who, in HitInfo info)
        {
            by.Slugs ??= new List<Slug>(8);
            by.Slugs.Add(new Slug { Who = who, In = Maths.Turn(-who.Yaw, info.At - who.Feet), Weak = info.Precise, Until = Tick + GunSpec.SlugTicks });
        }

        /// <summary>The bolt goes home: every slug this player has in anybody goes off, all of one body's as one blow.</summary>
        void Toll(Body by, Seat seat)
        {
            if (by.Slugs is not { Count: > 0 } slugs || PlayerSim.GunOf(in seat.Kit.Loadout, seat.State.Skills.DrawnSet, out var kind, out _) is not { Toll: > 0f } gun) return;
            float whole = WeaponCatalog.Get(kind).Damage * TierRules.Potency(1, seat.Kit.Loadout.Level);
            while (slugs.Count > 0)
            {
                var who = slugs[^1].Who;
                int count = 0, weak = 0;
                var at = Vector3.Zero;
                for (int i = slugs.Count - 1; i >= 0; i--)
                {
                    var s = slugs[i];
                    if (s.Who != who) continue;
                    slugs.RemoveAt(i);
                    if (Tick > s.Until) continue;
                    count++;
                    if (s.Weak) weak++;
                    at += s.In;
                }
                if (count == 0 || who.Dead || Find(who.Id) != who || !Enemies(by, who)) continue;
                at = who.Feet + Maths.Turn(who.Yaw, at / count);
                float damage = whole * gun.TollShare(count, weak);
                var info = new HitInfo { Skill = SkillIds.Attack, At = at, Way = Maths.Unit(who.Centre - by.Centre), NoBreak = true, Also = HitMarks.Toll };
                Settle(by, who, who.Seat != null ? MathF.Round(damage * HitRules.PowderToPlayers) : damage, in info);
                if (gun.TollBreaks(count) && !who.Dead) who.Mind?.Break(BreakRules.Elite);
                Watcher.Noise(by, at, Loudness.Gunshot);
            }
        }
    }
}
