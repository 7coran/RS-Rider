using System;
using System.Collections.Generic;
using Sapien.Combat;

namespace Sapien.Loot
{
    /// <summary>
    /// Where gear, level and traits meet a fight, on the server. Skills and creatures deal the numbers they were tuned with; every hit
    /// passes through here. Bodies without <see cref="Body.Goods"/> on either side are left alone. Whoever hurt a creature gets its
    /// experience and loot of their own.
    /// </summary>
    public sealed class LootFight
    {
        readonly Fight _fight;
        readonly List<Body> _all = new();
        /// <summary>A player went up so many levels.</summary>
        public Action<Body, int> LevelUp;

        public LootFight(Fight fight)
        {
            _fight = fight;
            fight.Scale = Scale;
            fight.ScaleHeal = Heal;
            fight.Settled = Settled;
        }

        /// <summary>After <see cref="Fight.Step"/>: requests, piles, rest.</summary>
        public void Step(int tick)
        {
            // what somebody does with their goods may bring a body into the world, or take one out of it
            _all.Clear();
            _all.AddRange(_fight.Bodies);
            foreach (var b in _all) if (b.Abroad == null && b.Goods != null && _fight.Find(b.Id) == b) b.Goods.Step(tick);
        }

        int Scale(Body by, Body who, int amount, HitInfo info)
        {
            if (amount <= 0) return amount;
            Belongings from = by?.Goods, to = who.Goods;
            if (from == null && to == null) return amount;

            var m = new HitMoment { TargetUnhurt = who.Health >= who.MaxHealth, TargetWindingUp = who.WindingUp };
            from?.Attacks(ref m);
            to?.Suffers(ref m);

            float damage;
            if (from != null && from.InRaid || to != null && to.InRaid)
            {
                // inside an extraction dungeon levels and main gear count for nothing: the tuned number, kit and traits
                damage = amount;
                if (from != null) damage *= TraitMath.Damage(in from.Stats.Traits, in m) * (from.InRaid ? from.Raid.Damage(by.Seat.State.Skills.DrawnSet == 1 ? 1 : 0) : 1f);
                if (from != null && from.InRaid && info.Skill != 0 && from.Raid.SpendRound(to?.Raid, out var round))
                {
                    damage *= round.Damage;
                    if (round.Bleeds) to?.Raid?.Bleed();
                }
                if (to != null) damage *= TraitMath.Guard(in to.Stats.Traits, in m);
            }
            else if (from != null)
            {
                ref readonly var a = ref from.Stats;
                float traits = TraitMath.Damage(in a.Traits, in m);
                if (to != null)
                {
                    ref readonly var b = ref to.Stats;
                    damage = WorldScaling.DamageInDuel(amount, WorldScaling.Strength(a.Level, a.Attack), WorldScaling.Strength(b.Level, b.Attack),
                        WorldScaling.Strength(a.Level, a.Armour), WorldScaling.Strength(b.Level, b.Armour), who.MaxHealth, traits * TraitMath.Guard(in b.Traits, in m));
                }
                else damage = amount * traits * WorldScaling.DamageToEnemy(a.Level, a.Attack, who.Side == Side.Monsters ? from.EnemyLevel(who.Level) : a.Level);
            }
            else
            {
                if (by == null || by.Side != Side.Monsters) return amount;
                damage = WorldScaling.DamageToPlayer(amount, by.Level, to.EnemyLevel(by.Level)) * TraitMath.Guard(in to.Stats.Traits, in m);
            }

            int result = Math.Max(1, (int)MathF.Round(damage));
            if (to != null && result >= who.Health && to.Survives(out int left)) (who.Health, result) = (left + 1, 1);
            return result;
        }

        float Heal(Body by, Body who, float amount) =>
            by?.Goods is { } from && who.Goods is { } to ? amount * (from.InRaid ? from.Raid.Damage(by.Seat.State.Skills.DrawnSet == 1 ? 1 : 0) : WorldScaling.Healing(from.Stats.Level, from.Stats.Attack, to.Stats.Level)) : amount;

        void Settled(Body by, Body who, int dealt, HitInfo info)
        {
            if (by?.Abroad != null) by.Abroad.Landed(by, info.Precise, info.Skill); else by?.Goods?.Landed(info.Precise, info.Skill);
            who.Goods?.WasHurt();
            who.Goods?.Raid?.WasHit(by?.Goods?.Raid, dealt);
            if (who.Side != Side.Monsters) return;
            if (by?.Goods != null)
            {
                who.HurtBy ??= new List<Body>();
                if (!who.HurtBy.Contains(by)) who.HurtBy.Add(by);
            }
            if (!who.Dead || who.HurtBy == null) return;
            if (!who.Unpaid) foreach (var b in who.HurtBy)
            {
                if (_fight.Find(b.Id) != b) continue;       // has left since
                if (b.Abroad != null) b.Abroad.Paid(b, who.Worth, who.Level, who.Feet); else Pay(b, who.Worth, who.Level, who.Feet);
            }
            who.HurtBy.Clear();
        }

        /// <summary>Their part of a kill.</summary>
        public void Pay(Body b, LootSource worth, int level, System.Numerics.Vector3 at)
        {
            if (b.Goods == null) return;
            int before = b.Goods.Goods.Level;
            b.Goods.Killed(worth, level, at);
            if (b.Goods.Goods.Level > before) LevelUp?.Invoke(b, b.Goods.Goods.Level);
        }

        /// <summary>
        /// An enemy's health or damage in the numbers this player sees. Everybody shares one pool of health; the shown size grows
        /// with the level the viewer meets the enemy at.
        /// </summary>
        public static int Shown(float exactLevel, int home, int points) => (int)MathF.Round((float)(points * WorldScaling.Toughness(WorldScaling.EnemyLevel(exactLevel, home))));
    }
}
