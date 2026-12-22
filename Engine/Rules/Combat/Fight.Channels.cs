using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Skills;

namespace Sapien.Combat
{
    /// <summary>
    /// Channelled skills: they land on the locked target itself, wherever it is by then. There is nothing to dodge once the bar is
    /// full, only a line of sight to break before.
    /// </summary>
    public sealed partial class Fight
    {
        const int MaxLeaps = 5, MaxPierced = 5;
        sealed class Lasting { public bool Active; public Body By, On; public ChannelStrike S; public int Next, NextSlow, End; }
        readonly List<Lasting> _lasting = new();
        readonly List<Body> _struck = new();

        void Strike(Body by, in ChannelStrike s)
        {
            if (Find(s.Target) is not { Dead: false } on) return;
            float damage = s.Damage;
            bool lasts = s.Seconds > 0f && s.TickDamage > 0f;
            Body from = by, at = on;
            _struck.Clear();
            for (int i = 0, leaps = Math.Min(s.Leaps, MaxLeaps); i <= leaps && at != null; i++)
            {
                _struck.Add(at);
                if (damage > 0f) Channelled(by, at, in s, damage, false);
                Watcher.Channelled(by, from, at, s.Skill, i == 0 && lasts ? Tick + AbilityTime.ToTicks(s.Seconds) : Tick, Tick);
                if (i == 0 && lasts) Begin(by, at, in s);
                damage *= s.LeapKeeps;
                from = at;
                at = i < leaps ? LeapTo(by, at.Centre, s.LeapRadius) : null;
            }
            if (s.SlowSeconds > 0f) on.Slow(s.SlowFraction, s.SlowSeconds, Tick);
            if (s.PierceWidth > 0f) Pierce(by, on, in s);
        }

        void Channelled(Body by, Body on, in ChannelStrike s, float damage, bool periodic) => Settle(by, on, MathF.Max(1f, MathF.Round(damage)), new HitInfo
        {
            Region = HitRegion.Torso, At = on.Centre, Way = Maths.Unit(on.Centre - by.Centre), Skill = s.Skill, Delivery = HitDelivery.Locked, Periodic = periodic,
        });

        Body LeapTo(Body by, Vector3 from, float radius)
        {
            Body best = null;
            float d2 = radius * radius;
            var near = new Along(this, from, Vector3.Zero, 0f, radius);
            while (near.Next())
            {
                var b = near.Now;
                if (b == by || b.Dead || !Enemies(by, b) || _struck.Contains(b)) continue;
                float d = Vector3.DistanceSquared(b.Centre, from);
                if (d < d2 && Clear(from, b.Centre)) (d2, best) = (d, b);
            }
            return best;
        }

        /// <summary>Everyone else on the line from the caster through the target, before and behind it.</summary>
        void Pierce(Body by, Body on, in ChannelStrike s)
        {
            Vector3 eye = Eye(by), way = Maths.Unit(on.Centre - eye);
            int left = MaxPierced;
            for (int i = 0; i < Bodies.Count && left > 0; i++)
            {
                var b = Bodies[i];
                if (b == on || b == by || b.Dead || !Enemies(by, b)) continue;
                var to = b.Centre - eye;
                float along = Vector3.Dot(to, way), wide = s.PierceWidth + b.Shape.TorsoRadius;
                if (along <= 0f || along > s.PierceLength || (to - way * along).LengthSquared() > wide * wide || !Clear(eye, b.Centre)) continue;
                left--;
                Channelled(by, b, in s, s.Damage, false);
                Watcher.Channelled(by, by, b, s.Skill, Tick, Tick);
            }
        }

        static Vector3 Eye(Body b) => b.Feet + Vector3.UnitY * 1.6f;

        void Begin(Body by, Body on, in ChannelStrike s)
        {
            // again on the same target starts it over; it never stacks
            Lasting l = null;
            foreach (var o in _lasting) if (o.Active && o.By == by && o.S.Skill == s.Skill && (o.On == on || s.WhileChanneling)) { l = o; break; }
            if (l == null) foreach (var o in _lasting) if (!o.Active) { l = o; break; }
            if (l == null) _lasting.Add(l = new Lasting());
            (l.Active, l.By, l.On, l.S) = (true, by, on, s);
            l.Next = Tick + AbilityTime.ToTicks(s.TickSeconds);
            l.NextSlow = s.SlowEvery > 0f ? Tick + AbilityTime.ToTicks(s.SlowEvery) : int.MaxValue;
            l.End = Tick + AbilityTime.ToTicks(s.Seconds);
        }

        void StepChannels()
        {
            foreach (var l in _lasting)
            {
                if (!l.Active) continue;
                bool holds = !l.On.Dead && !l.By.Dead && (!l.S.WhileChanneling || StillChannelling(l));
                if (holds && Tick >= l.Next && Tick <= l.End)
                {
                    l.Next += AbilityTime.ToTicks(l.S.TickSeconds);
                    if (l.S.WhileChanneling && !InSight(l)) holds = false;
                    else Channelled(l.By, l.On, in l.S, l.S.TickDamage, true);
                }
                if (holds && Tick >= l.NextSlow)
                {
                    l.NextSlow += AbilityTime.ToTicks(l.S.SlowEvery);
                    l.On.Slow(l.S.SlowFraction, l.S.SlowSeconds, Tick);
                }
                if (holds && Tick < l.End) continue;
                l.Active = false;
                if (Tick < l.End) Watcher.Channelled(l.By, l.By, l.On, l.S.Skill, Tick, Tick);
            }
        }

        bool StillChannelling(Lasting l)
        {
            if (l.By.Seat == null) return true;
            ref var s = ref l.By.Seat.State.Skills;
            return s.Main.Busy && s.Main.Ability == l.S.Skill && Tick < s.Main.Recovery || s.Off.Busy && s.Off.Ability == l.S.Skill && Tick < s.Off.Recovery;
        }

        bool InSight(Lasting l)
        {
            Vector3 eye = Eye(l.By), to = l.On.Centre;
            return Vector3.DistanceSquared(eye, to) <= LockRules.KeepDistance * LockRules.KeepDistance && Clear(eye, to);
        }
    }
}
