using System;
using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

namespace Sapien.Dungeon
{
    // Being shot at, running dry, and burning somebody out who will not move.
    public sealed partial class FoeWorld
    {
        /// <summary>A shot that passes this close to somebody is felt (metres).</summary>
        public const float NearMiss = 1.4f;
        /// <summary><see cref="Foe.Pressed"/> above this: it stays down and does not shoot.</summary>
        const float Pinned = 0.55f;
        /// <summary>Nearer than this it draws its knife instead of reloading (metres).</summary>
        const float KnifeReach = 2.4f;
        /// <summary>A fire flask is thrown at somebody between so and so far off (metres), who has kept to one place this long (seconds).</summary>
        static readonly Vec s_foot = new Vec(0f, 0.4f, 0f);
        const float FlaskNear = 7f, FlaskFar = 19f, FlaskAfter = 5f;

        /// <summary>
        /// A player's shot flew from here, this way (unit length), and stopped after so many metres. Whoever it passed
        /// closely keeps its head down, and knows about where it came from. <paramref name="hit"/> is the one it struck, or null.
        /// </summary>
        public void Shot(int player, Vec from, Vec way, float far, Foe hit = null)
        {
            for (int i = 0; i < Foes.Count; i++)
            {
                var f = Foes[i];
                if (f.Dead || f == hit || f.Traits.Fears <= 0f || f.Mood == FoeMood.Asleep || Spares(f, player)) continue;
                Vec to = f.Pos + s_chest - from;
                float along = Vec.Dot(to, way);
                if (along < 1f || along > far + 1f) continue;
                float beside = (to - way * along).Length();
                if (beside > NearMiss) continue;
                bool fresh = f.Pressed < Pinned;
                f.Pressed = Math.Min(1f, f.Pressed + f.Traits.Fears * (0.5f - 0.2f * beside / NearMiss));
                if (fresh && f.Pressed >= Pinned) Say(f, Bark.Pinned, 5f);
                f.Nervous = 1f;
                if (player < 0 || !Players[player].Here || Tick - f.Squad.Traces[player].Tick < Ticks(0.5f)) continue;
                float blur = Math.Min(9f, along * 0.2f);
                Learn(f.Squad, player, from + new Vec(Between(-blur, blur), -from.Y + Players[player].Pos.Y, Between(-blur, blur)), default, false);
                if (f.Mood is not (FoeMood.Fighting or FoeMood.Withdrawing or FoeMood.Stalking)) Engage(f, player, true);
            }
        }

        /// <summary>What its hands and nerves do every tick, whatever it thinks.</summary>
        void Handle(Foe f)
        {
            if (f.Pressed > 0f) f.Pressed = Math.Max(0f, f.Pressed - 0.5f / Hz);
            f.Ducks = !f.Dead && (f.Tactic == Tactic.Down && f.Mood == FoeMood.Fighting || f.Pressed > Pinned && !f.Going || f.ReloadEnds > 0 && !f.Going);
            if (f.ReloadEnds > 0 && Tick >= f.ReloadEnds) { f.ReloadEnds = 0; f.Rounds = f.Traits.Magazine; }
            // Tops up when nobody is about.
            if (f.Mood == FoeMood.Calm && f.Rounds < f.Traits.Magazine) f.Rounds = f.Traits.Magazine;
        }

        void Spend(Foe f, int attack)
        {
            if (f.Traits.Magazine == 0 || f.Traits.Profile.Attacks[attack].Shape != AttackShape.Bolt) return;
            if (--f.Rounds > 0) return;
            f.Rounds = 0;
            f.ReloadEnds = Tick + Ticks(f.Traits.ReloadSeconds);
            Say(f, Bark.Reloading, 0f);
            // Out of the open with it.
            if (f.Tactic is Tactic.Peek or Tactic.Strike) f.Until = Tick;
        }

        /// <summary>Somebody sits tight behind something: a flask of burning oil gets them out.</summary>
        bool Burn(Foe f, ref Trace trace, int quiet, float far)
        {
            if (f.Flasks <= 0 || Tick < f.NextFlask || f.Throws || f.ReloadEnds > 0 || f.Pressed > 0.4f || far < FlaskNear || far > FlaskFar) return false;
            if (Tick - trace.Sat < Ticks(FlaskAfter) || quiet > Ticks(6f) || f.MayStrike) return false;
            f.NextFlask = Tick + Ticks(2f);
            foreach (var m in f.Squad.Members) if (!m.Dead && Vec.DistanceSquared(m.Pos, trace.Pos) < 25f) return false;
            // In a high curve, under the ceiling, to where they sit or to one side of whatever they sit behind: it spreads.
            Vec to = trace.Pos - f.Pos; to.Y = 0f; to /= Math.Max(0.1f, to.Length());
            Vec side = new Vec(to.Z, 0f, -to.X), at = default;
            bool any = false;
            for (int k = 0; k < 7 && !any; k++)
            {
                at = trace.Pos + (k switch { 0 => default, 1 => side, 2 => -side, 3 => side - to, 4 => -side - to, 5 => side + to, _ => to - side }) * 1.3f;
                Vec top = Vec.Lerp(f.Pos, at, 0.5f) + new Vec(0f, 1.6f + far * 0.12f, 0f);
                any = Map.Clear(at + s_foot, trace.Pos + s_foot) && Map.Clear(f.Pos + s_eye, top) && Map.Clear(top, at + s_foot);
            }
            if (!any) return false;
            f.Flasks--;
            f.Throws = true; f.ThrowAt = at;
            f.LookAt = trace.Pos; f.Looks = true;
            Halt(f);
            Say(f, Bark.Flask, 0f);
            return true;
        }
    }
}
