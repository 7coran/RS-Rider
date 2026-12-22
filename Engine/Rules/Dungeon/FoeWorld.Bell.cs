using System;
using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    // The one long fight down here: its stages, and the bell.
    public sealed partial class FoeWorld
    {
        /// <summary>Most of the dead one toll wakes.</summary>
        const int TollRaises = 4;

        /// <summary>Hurt enough, it reels, and fights another way from then on. Its bell is the first thing that comes.</summary>
        void Turns(Foe f)
        {
            var at = f.Traits.Turns;
            if (f.Dead || f.Stage >= at.Length || f.Health > at[f.Stage]) return;
            while (f.Stage < at.Length && f.Health <= at[f.Stage]) f.Stage++;
            MobBrain.Stagger(ref f.Brain, Tick, Ticks(FoeCast.Reels));
            for (int i = 0; i < f.Profile.Attacks.Length; i++) if (f.Profile.Attacks[i].First) f.Brain.SetCooldown(i, 0);
        }

        /// <summary>It can ring its bell now.</summary>
        bool Rings(Foe f)
        {
            if (f.Mood is not (FoeMood.Fighting or FoeMood.Hunting)) return false;
            var p = f.Profile;
            for (int i = 0; i < p.Attacks.Length; i++)
                if (p.Attacks[i].First && p.Attacks[i].Shape == AttackShape.Summon && f.Health <= p.Attacks[i].HealthBelow && Tick >= f.Brain.GetCooldown(i)) return true;
            return false;
        }

        /// <summary>The bell rings: the dead nearby get up and come, and for a while it hears nothing itself.</summary>
        public void Toll(Foe f)
        {
            f.DeafUntil = Tick + Ticks(FoeCast.TollDeafens);
            f.NoiseStrength = 0f;
            Say(f, Bark.Toll, 0f);
            for (int n = 0; n < TollRaises; n++)
            {
                Foe near = null;
                float best = FoeCast.TollWakes * FoeCast.TollWakes;
                for (int i = 0; i < Foes.Count; i++)
                {
                    var o = Foes[i];
                    if (o.Dead || o.Mood != FoeMood.Asleep || o.Traits.Ways.Dry < 0f) continue;      // the drowned stay in their water
                    float d = Vec.DistanceSquared(o.Pos, f.Pos) + 8f * (o.Pos.Y - f.Pos.Y) * (o.Pos.Y - f.Pos.Y);
                    if (d < best) { best = d; near = o; }
                }
                if (near == null) return;
                Wake(near, f.Target);
            }
        }
    }
}
