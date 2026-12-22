using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Combat
{
    /// <summary>What the skills of the Melee, Magic and Healing classes leave on somebody. Everything that lasts is the tick it ends.</summary>
    public struct ArtState
    {
        /// <summary>Nothing hurts them; nothing holds them.</summary>
        public int SafeUntil, FreeUntil;
        public int ParryUntil, GuardUntil, LungeUntil, WhirlUntil, LeapFrom, SanctUntil, CritterUntil;
        /// <summary>Held or thrown off balance: Execution's moment.</summary>
        public int HeldUntil;
        /// <summary>Last Mag: at one health until then, and when it may save them again.</summary>
        public int LastMagUntil, LastMagRest;
        public int Streak, StreakUntil, PortalRest, NextLift;
        /// <summary>Overflow's shield.</summary>
        public int Ward;
        public byte Imbued;
        /// <summary>Carrion Wings: how many still carry them.</summary>
        public byte Crows;
        /// <summary>Iron Stance is on: nobody pushes them.</summary>
        public bool Iron;
        /// <summary>Intercept: who takes the next hit for them. Grudge: who hurt them last.</summary>
        public Body Guard, Grudge;
        /// <summary>How much Grudge may still win back from them.</summary>
        public int GrudgeLeft;
    }

    /// <summary>The numbers of those skills. Damage and healing are before levels and gear.</summary>
    public static class ArtRules
    {
        public const float ChainReach = 18f, ChainSpeed = 16f, ChainDamage = 10f;
        public const float MomentumFrom = 6f, MomentumFull = 16f, MomentumMost = 0.6f, LungeTimes = 1.4f;
        public const float PhaseReach = 7f, PhaseBehind = 1.5f;
        public const float WhirlSeconds = 2.5f, WhirlEvery = 0.25f, WhirlRadius = 2.8f, WhirlShare = 0.45f;
        public const float ExecutionReach = 3f, ExecutionDamage = 110f;
        public const float ThrowReach = 18f, ThrowWidth = 0.7f, ThrowShare = 1.7f, ThrowBack = 0.6f;
        public const float ParryMana = 10f, ParryThrow = 5f;
        public const float AllyReach = 25f, GuardSeconds = 3f;
        public const float GrudgeShare = 0.3f, StreakSeconds = 2f, StreakMana = 10f;
        public const float DisarmReach = 2.8f, DisarmDamage = 10f, DisarmSeconds = 1.5f;
        public const float FireRadius = 2.5f, FireSeconds = 4f, FireDamage = 5f;
        public const float WellRadius = 7f, WellSeconds = 3f, MeteorSeconds = 2.5f, MeteorRadius = 6f, MeteorDamage = 120f;
        public const float IceSeconds = 12f, IceHalf = 3f, IceHigh = 3f;
        public const float CounterReach = 14f, CounterAngle = 35f, CounterMana = 15f;
        public const float RewindSeconds = 3f, StasisSeconds = 2f;
        public const float GrabReach = 22f, GrabThrow = 17f, GrabDamage = 12f;
        public const float SlowRadius = 6f, SlowSeconds = 5f, SlowTo = 0.4f;
        public const float CritterSeconds = 3f, SpellbladeDamage = 12f;
        public const float SwapReach = 40f, PortalSeconds = 8f, PortalReach = 40f;
        public const float LeapHeal = 30f, LeapRadius = 5f;
        public const float WalkSeconds = 2f, TrailSeconds = 3f, TrailHeal = 4f, TrailRadius = 2f;
        public const float LiftRadius = 2.5f, LiftSeconds = 6f, LiftSpeed = 14f, LiftHeal = 10f;
        public const float WardMost = 0.3f, WardBurst = 20f, WardRadius = 4f;
        public const int WrathSeconds = 10; public const float WrathMost = 160f, WrathLeast = 10f, WrathReach = 40f, WrathWidth = 0.6f;
        public const float DomeRadius = 5.5f, DomeSeconds = 8f, SanctRadius = 5f, SanctSeconds = 4f;
        public const float CleanseRadius = 8f, MedicShare = 0.3f, MedicReach = 12f, MiracleRadius = 20f, MiracleSeconds = 10f, MiracleShare = 0.4f;
        public const float LastMagSeconds = 4f, LastMagRest = 60f;
        public const float FlashRadius = 10f, FlashSeconds = 3f;
    }

    public sealed partial class Fight
    {
        /// <summary>A blow that comes later: the thrown weapon on its way back.</summary>
        struct Later { public int Tick; public Body By; public AreaHit Hit; }
        readonly List<Later> _later = new();

        /// <summary>Players: where they stood and how whole they were, for Rewind; and what they healed, second by second, for Wrath of Dawn.</summary>
        sealed class Trace
        {
            public readonly Vector3[] At = new Vector3[AbilityTime.ToTicks(ArtRules.RewindSeconds)];
            public readonly int[] Health = new int[AbilityTime.ToTicks(ArtRules.RewindSeconds)];
            public readonly int[] Healed = new int[ArtRules.WrathSeconds];
            public int Since, Second;
        }
        readonly Dictionary<Body, Trace> _traces = new();

        // ---------------------------------------------------------------- the skills, at the moment they are delivered

        /// <summary>Too big to be thrown about, swapped or turned into something else.</summary>
        static bool Mighty(Body b) => b.Worth == Loot.LootSource.Boss || b.Kind == BodyKind.Colossus;

        /// <summary>Whom a skill that takes one body means: the locked one if it fits, else the one nearest the crosshair.</summary>
        Body Pick(Body by, Vector3 way, float reach, bool friends, bool enemies)
        {
            Vector3 eye = Eye(by);
            bool Fits(Body b) => b != null && b != by && !b.Dead && b.Side != Side.Props && (friends && Allies(by, b) || enemies && Enemies(by, b)) && Vector3.DistanceSquared(eye, b.Centre) < reach * reach && Clear(eye, b.Centre);
            if (Find(by.Seat.Input.Target) is { } locked && Fits(locked)) return locked;
            Body best = null;
            float most = MathF.Cos(9f * Maths.ToRadians);
            foreach (var b in Bodies)
            {
                float cos = Vector3.Dot(Maths.Unit(b.Centre - eye), way);
                if (cos > most && Fits(b)) (most, best) = (cos, b);
            }
            return best;
        }

        /// <summary>The nearest enemy an arm reaches.</summary>
        Body Before(Body by, Vector3 way, float reach, Func<Body, bool> fits = null)
        {
            Body best = null;
            float least = reach;
            foreach (var b in Bodies)
            {
                if (b.Dead || !Enemies(by, b) || fits != null && !fits(b)) continue;
                var d = b.Centre - by.Centre;
                float far = d.Length() - b.Shape.TorsoRadius;
                if (far < least && (far < 0.5f || Vector3.Dot(Maths.Unit(Level(d)), Maths.Unit(Level(way))) > 0.5f) && Clear(by.Centre, b.Centre)) (least, best) = (far, b);
            }
            return best;
        }

        static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);

        void Leap(Body who, Vector3 to, float speed)
        {
            var v = Ballistics.Solve(who.Feet, to, MathF.Max(speed, MathF.Sqrt(22f * Vector3.Distance(who.Feet, to)) * 1.05f), 20f);
            if (who.Seat != null) Forces.Set(ref who.Seat.State.Motor, v + Vector3.UnitY); else { who.Shove(v); Shoved(null, who, Maths.Unit(Level(v)), Level(v).Length()); }
        }

        static void Put(Body b, Vector3 at)
        {
            if (b.Seat != null) Forces.Move(ref b.Seat.State, at + Vector3.UnitY * 0.05f, false); else b.Place = at;
        }

        void Field(Body by, ushort skill, Vector3 at, float radius, float seconds) => Place(by, new PlaceRequest { Skill = skill, Kind = PlacedKind.Field, A = at, B = new(radius, 0f, 0f), Seconds = seconds });

        void Art(Body by, ushort skill, Vector3 at, Vector3 way)
        {
            ref var mine = ref by.Arts;
            var seat = by.Seat;
            float potency = TierRules.Potency(SkillTable.Get(skill).Info.RequiredLevel, seat.Kit.Loadout.Level);
            float weapon = WeaponCatalog.Get(seat.Kit.Loadout.MainWeapon(seat.State.Skills.DrawnSet)).Damage * potency;
            HitInfo One(Body b, bool melee = false) => new() { Region = HitRegion.Torso, Skill = skill, At = b.Centre, Way = Maths.Unit(b.Centre - by.Centre), Delivery = HitDelivery.Area, Melee = melee };
            switch (skill)
            {
                // ---- Melee
                case SkillIds.Lunge: mine.LungeUntil = Tick + 30; break;
                case SkillIds.TetherChain:
                    if (Pick(by, way, ArtRules.ChainReach, false, true) is not { } caught) return;
                    Settle(by, caught, ArtRules.ChainDamage * potency, One(caught));
                    if (Mighty(caught)) Leap(by, caught.Feet - Maths.Unit(Level(caught.Feet - by.Feet)) * 1.8f, ArtRules.ChainSpeed);
                    else { Leap(caught, by.Feet + Maths.Unit(Level(caught.Feet - by.Feet)) * 1.8f, ArtRules.ChainSpeed); caught.Arts.HeldUntil = Tick + 60; }
                    break;
                case SkillIds.PhaseStep:
                    if (Pick(by, way, ArtRules.PhaseReach, false, true) is not { } past) return;
                    var behind = past.Feet + Maths.Unit(Level(past.Feet - by.Feet)) * (ArtRules.PhaseBehind + past.Shape.TorsoRadius);
                    var waist = Vector3.UnitY;
                    if (Clear(past.Feet + waist, behind + waist)) Put(by, Floor(behind));
                    break;
                case SkillIds.WhirlingEdge: mine.WhirlUntil = Tick + AbilityTime.ToTicks(ArtRules.WhirlSeconds); break;
                case SkillIds.Execution:
                    if (Before(by, way, ArtRules.ExecutionReach, b => Tick < b.Arts.HeldUntil || b.Twist.WideOpen(Tick) || b.Twist.Down) is { } helpless) Settle(by, helpless, ArtRules.ExecutionDamage * potency, One(helpless, true));
                    else AddMana(seat, SkillTable.Get(skill).Info.ManaCost);
                    break;
                case SkillIds.WeaponThrow:
                    var end = by.Centre + way * ArtRules.ThrowReach;
                    if (Solids.Ray(by.Centre, way, ArtRules.ThrowReach, out var stop)) end = stop.Point;
                    var flight = new AreaHit { Skill = skill, Centre = by.Centre, End = end, Radius = ArtRules.ThrowWidth, Damage = weapon * ArtRules.ThrowShare, Melee = true };
                    Area(by, flight, true);
                    _later.Add(new Later { Tick = Tick + AbilityTime.ToTicks(ArtRules.ThrowBack), By = by, Hit = flight with { Centre = end, Damage = flight.Damage * 0.5f } });
                    Watcher.Round(by, end, null, Tick);
                    break;
                case SkillIds.Intercept:
                    if (Pick(by, way, ArtRules.AllyReach, true, false) is not { } friend) return;
                    (friend.Arts.Guard, friend.Arts.GuardUntil) = (by, Tick + AbilityTime.ToTicks(ArtRules.GuardSeconds));
                    Leap(by, friend.Feet - Maths.Unit(Level(friend.Feet - by.Feet)) * 1.2f, 18f);
                    break;
                case SkillIds.Disarm:
                    if (Before(by, way, ArtRules.DisarmReach) is not { } armed) return;
                    Settle(by, armed, ArtRules.DisarmDamage * potency, One(armed, true));
                    if (armed.Seat != null) { AbilitySimulation.Interrupt(ref armed.Seat.State.Skills, Tick, ref armed.Seat.Events.Skills); armed.Seat.State.Skills.DrawnSet ^= 1; }
                    else { armed.Mind?.Break(BreakRules.ControlPoints); armed.Pin(ArtRules.DisarmSeconds, Tick); }
                    break;

                // ---- Magic
                case SkillIds.Transposition:
                    if (Pick(by, way, ArtRules.SwapReach, true, true) is not { } other || Mighty(other) || other.Untouchable) return;
                    (Vector3 here, Vector3 there) = (by.Feet, other.Feet);
                    Put(by, there); Put(other, here);
                    break;
                case SkillIds.Portal:
                    var into = Floor(by.Feet + Maths.Unit(Level(way)) * 2f);
                    var outOf = Vector3.Distance(by.Feet, at) > ArtRules.PortalReach ? by.Feet + Maths.Unit(at - by.Feet) * ArtRules.PortalReach : at - Maths.Unit(Level(way)) * 0.6f;
                    Field(by, skill, into, 1.2f, ArtRules.PortalSeconds);
                    Field(by, skill, Floor(outOf), 1.2f, ArtRules.PortalSeconds);
                    break;
                case SkillIds.GravityWell: Field(by, skill, Ground(at) + Vector3.UnitY, ArtRules.WellRadius, ArtRules.WellSeconds); break;
                case SkillIds.Meteor: Field(by, skill, Ground(at), ArtRules.MeteorRadius, ArtRules.MeteorSeconds); break;
                case SkillIds.IceWall:
                    Place(by, new PlaceRequest { Skill = skill, Kind = PlacedKind.Cover, A = Ground(at), B = new(ArtRules.IceHalf, ArtRules.IceHigh, MathF.Atan2(way.X, way.Z) * Maths.ToDegrees), Seconds = ArtRules.IceSeconds });
                    break;
                case SkillIds.Counterspell:
                    bool stopped = false;
                    foreach (var b in Bodies)
                    {
                        if (b.Dead || !Enemies(by, b) || Vector3.Distance(b.Centre, by.Centre) > ArtRules.CounterReach) continue;
                        if (Vector3.Dot(Maths.Unit(b.Centre - Eye(by)), way) < MathF.Cos(ArtRules.CounterAngle * Maths.ToRadians) || !Clear(Eye(by), b.Centre)) continue;
                        if (b.Seat != null)
                        {
                            ref var s = ref b.Seat.State.Skills;
                            if (AbilitySimulation.GetPhase(in s.Main, Tick) != ActionPhase.Windup && AbilitySimulation.GetPhase(in s.Off, Tick) != ActionPhase.Windup) continue;
                            AbilitySimulation.Interrupt(ref s, Tick, ref b.Seat.Events.Skills);
                        }
                        else if (b.WindingUp) b.Mind?.Break(100);
                        else continue;
                        b.Arts.HeldUntil = Tick + 60;
                        stopped = true;
                    }
                    if (stopped) AddMana(seat, ArtRules.CounterMana);
                    break;
                case SkillIds.Rewind:
                    if (!_traces.TryGetValue(by, out var trace)) return;
                    // as far back as there is, up to three seconds
                    int then = (Tick - trace.Since >= trace.At.Length ? Tick : trace.Since) % trace.At.Length;
                    Put(by, trace.At[then]);
                    by.Health = Math.Max(by.Health, Math.Min(trace.Health[then], by.MaxHealth));
                    trace.Since = Tick;
                    break;
                case SkillIds.Stasis:
                    var frozen = Pick(by, way, ArtRules.AllyReach, true, false) ?? by;
                    int thaw = Tick + AbilityTime.ToTicks(ArtRules.StasisSeconds);
                    frozen.Pin(ArtRules.StasisSeconds, Tick);
                    (frozen.Arts.SafeUntil, frozen.Arts.HeldUntil) = (thaw, 0);
                    if (frozen.Seat != null) frozen.Seat.HeldUntil = thaw;
                    break;
                case SkillIds.Telekinesis:
                    if (Pick(by, way, ArtRules.GrabReach, false, true) is not { } grabbed) return;
                    Settle(by, grabbed, ArtRules.GrabDamage * potency, One(grabbed));
                    if (Mighty(grabbed)) return;
                    grabbed.Shove(Maths.Unit(Level(way)) * ArtRules.GrabThrow + Vector3.UnitY * 6f);
                    Shoved(by, grabbed, Maths.Unit(Level(way)), ArtRules.GrabThrow);
                    grabbed.Arts.HeldUntil = Tick + 60;
                    break;
                case SkillIds.SlowField: Field(by, skill, Ground(at), ArtRules.SlowRadius, ArtRules.SlowSeconds); break;

                // ---- Healing
                case SkillIds.GuardianLeap:
                    if (Pick(by, way, ArtRules.AllyReach, true, false) is { } ward) Leap(by, ward.Feet - Maths.Unit(Level(ward.Feet - by.Feet)), 16f);
                    else by.Shove(Maths.Unit(Level(way)) * 9f + Vector3.UnitY * 7f);
                    mine.LeapFrom = Tick;
                    break;
                case SkillIds.SpiritWalk: mine.SafeUntil = mine.FreeUntil = Tick + AbilityTime.ToTicks(ArtRules.WalkSeconds); break;
                case SkillIds.Lifeline:
                    if (Pick(by, way, ArtRules.AllyReach, true, false) is { } tied) Leap(tied, by.Feet + Maths.Unit(Level(tied.Feet - by.Feet)) * 1.5f, ArtRules.ChainSpeed);
                    break;
                case SkillIds.Updraft: Field(by, skill, Ground(at), ArtRules.LiftRadius, ArtRules.LiftSeconds); break;
                case SkillIds.WrathOfDawn:
                    float gathered = 0f;
                    if (_traces.TryGetValue(by, out var gave)) { foreach (int n in gave.Healed) gathered += n; Array.Clear(gave.Healed); }
                    var far = Eye(by) + way * ArtRules.WrathReach;
                    if (Solids.Ray(Eye(by), way, ArtRules.WrathReach, out var wall)) far = wall.Point;
                    Area(by, new AreaHit { Skill = skill, Centre = Eye(by), End = far, Radius = ArtRules.WrathWidth, Damage = ArtRules.WrathLeast + MathF.Min(gathered, ArtRules.WrathMost) }, true);
                    Watcher.Round(by, far, null, Tick);
                    break;
                case SkillIds.BarrierDome: Field(by, skill, Ground(at), ArtRules.DomeRadius, ArtRules.DomeSeconds); break;
                case SkillIds.SanctifiedGround: Field(by, skill, Ground(at), ArtRules.SanctRadius, ArtRules.SanctSeconds); break;
                case SkillIds.Cleanse:
                    foreach (var b in Bodies)
                        if (!b.Dead && Allies(by, b) && Vector3.Distance(b.Feet, by.Feet) < ArtRules.CleanseRadius) { Release(b); b.Arts.FreeUntil = Tick + 60; }
                    break;
                case SkillIds.Transfer:
                    if (Pick(by, way, ArtRules.GrabReach, true, true) is not { } traded || traded.Untouchable || Tick < traded.Arts.SafeUntil || traded.Worth is Loot.LootSource.Boss or Loot.LootSource.Elite) return;
                    float his = traded.Health / (float)traded.MaxHealth, own = by.Health / (float)by.MaxHealth;
                    by.Health = Math.Max(1, (int)MathF.Round(his * by.MaxHealth));
                    traded.Health = Math.Max(1, (int)MathF.Round(own * traded.MaxHealth));
                    if (Enemies(by, traded)) (traded.LastHurt, traded.Hurts) = (Tick, traded.Hurts + 1);
                    break;
                case SkillIds.Miracle:
                    foreach (var b in Bodies)
                    {
                        if (b.Seat == null || !b.Dead || !Allies(by, b) || Tick - b.LastHurt > AbilityTime.ToTicks(ArtRules.MiracleSeconds) || Vector3.Distance(b.Feet, by.Feet) > ArtRules.MiracleRadius) continue;
                        b.Health = Math.Max(1, (int)(b.MaxHealth * ArtRules.MiracleShare));
                        (b.Seat.Kit.Dead, b.Arts) = (false, default);
                        Watcher.Healed(by, b, b.Health, Tick);
                    }
                    break;
            }
        }

        /// <summary>Nothing holds them any more.</summary>
        void Release(Body b)
        {
            b.Arts.CritterUntil = b.Arts.HeldUntil = 0;
            if (b.Seat != null) (b.Seat.State.Motor.SlowEndTick, b.Seat.State.Motor.PinEndTick, b.Seat.HeldUntil) = (0, 0, 0);
            else { b.Mind?.Pin(0f); b.Mind?.Slow(0f, 0f); }
        }

        void Status(Body by, CombatStatus status, int ticks) { if (status == CombatStatus.Parrying) by.Arts.ParryUntil = Tick + ticks; }

        /// <summary>A spell was used: Spellblade puts it on the weapon.</summary>
        void Imbue(Body by, SkillInfo info) { if (!info.IsBasic && info.Class == SkillClass.Magic && by.Seat.Kit.Loadout.HasPassive(SkillIds.Spellblade)) by.Arts.Imbued = 3; }

        // ---------------------------------------------------------------- hits

        /// <summary>Is this blow stopped before it is even counted: stasis, a parry, somebody in between?</summary>
        bool Stopped(Body by, Body who, float damage, in HitInfo info)
        {
            ref var a = ref who.Arts;
            if (Tick < a.SafeUntil) return true;
            if (info.Periodic || by == null) return false;
            if (Tick < a.ParryUntil && (info.Melee || by.Seat == null && Vector3.Distance(by.Feet, who.Feet) < 4f))
            {
                a.ParryUntil = 0;
                by.Mind?.Break(BreakRules.ControlPoints);
                by.Shove(Maths.Unit(Level(by.Feet - who.Feet)) * ArtRules.ParryThrow);
                by.Arts.HeldUntil = Tick + 75;
                if (who.Seat != null) AddMana(who.Seat, ArtRules.ParryMana);
                return true;
            }
            if (Tick < a.GuardUntil && a.Guard is { Dead: false } guard && guard != by)
            {
                (a.GuardUntil, a.Guard) = (0, null);
                Settle(by, guard, damage, in info);
                return true;
            }
            return false;
        }

        /// <summary>What a player's own skills add to a hit.</summary>
        float ArtBonus(Body by, in HitInfo info)
        {
            float times = 1f;
            if (!info.Melee) return times;
            if (by.Seat.Kit.Loadout.HasPassive(SkillIds.Momentum))
                times += ArtRules.MomentumMost * Math.Clamp((by.Seat.State.Motor.Velocity.Length() - ArtRules.MomentumFrom) / (ArtRules.MomentumFull - ArtRules.MomentumFrom), 0f, 1f);
            if (Tick < by.Arts.LungeUntil) { by.Arts.LungeUntil = 0; times *= ArtRules.LungeTimes; }
            return times;
        }

        /// <summary>What is left of a hit once shields and last stands have had their part.</summary>
        int Guarded(Body who, int amount)
        {
            ref var a = ref who.Arts;
            if (a.Ward > 0)
            {
                int taken = Math.Min(a.Ward, amount);
                a.Ward -= taken;
                amount -= taken;
                if (a.Ward == 0) _later.Add(new Later { Tick = Tick + 1, By = who, Hit = new AreaHit { Skill = SkillIds.Overflow, Centre = who.Centre, End = who.Centre, Radius = ArtRules.WardRadius, Damage = ArtRules.WardBurst, Knockback = 4f } });
            }
            if (amount < who.Health) return amount;
            if (Tick < a.SanctUntil || Tick < a.LastMagUntil) return who.Health - 1;
            if (who.Seat != null && Tick >= a.LastMagRest && who.Seat.Kit.Loadout.HasPassive(SkillIds.LastMag))
            {
                (a.LastMagUntil, a.LastMagRest) = (Tick + AbilityTime.ToTicks(ArtRules.LastMagSeconds), Tick + AbilityTime.ToTicks(ArtRules.LastMagRest));
                return who.Health - 1;
            }
            return amount;
        }

        /// <summary>After a hit did damage.</summary>
        void ArtsAfter(Body by, Body who, int amount, in HitInfo info)
        {
            if (Tick < who.Arts.CritterUntil && !info.Periodic) Release(who);
            if (who.Seat != null && who.Seat.State.Motor.Mode == MotorMode.Glide && !info.Periodic)
            {
                who.Arts.Crows = (byte)Math.Max(0, who.Arts.Crows - ThrallRules.CrowsPerHit);
                if (who.Arts.Crows == 0) who.Seat.State.Motor.Mode = MotorMode.Normal;
            }
            if (who.Seat != null && by != null && by != who)
            {
                // a new face is a new score to settle
                who.Arts.GrudgeLeft = (who.Arts.Grudge == by ? who.Arts.GrudgeLeft : 0) + (int)MathF.Round(amount * ArtRules.GrudgeShare);
                who.Arts.Grudge = by;
            }
            if (by?.Seat is not { } seat || info.Skill == 0) return;
            ref var a = ref by.Arts;
            ref readonly var l = ref seat.Kit.Loadout;
            if (who.Dead && Tick < a.LastMagUntil) { a.LastMagUntil = 0; by.Health = Math.Max(by.Health, by.MaxHealth / 2); }
            if (a.Grudge == who && a.GrudgeLeft > 0 && l.HasPassive(SkillIds.Grudge))
            {
                int back = Math.Min(a.GrudgeLeft, (int)MathF.Round(amount * ArtRules.GrudgeShare));
                a.GrudgeLeft -= back;
                Heal(by, by, back);
            }
            if (info.Periodic) return;
            if (l.HasPassive(SkillIds.ComboFlow))
            {
                a.Streak = Tick < a.StreakUntil ? a.Streak + 1 : 1;
                a.StreakUntil = Tick + AbilityTime.ToTicks(ArtRules.StreakSeconds);
                if (a.Streak >= 3) { a.Streak = 0; AddMana(seat, ArtRules.StreakMana); }
            }
            if (info.Skill != SkillIds.Attack) return;
            if (l.HasPassive(SkillIds.BattleMedic) && MostHurt(by, who.Feet) is { } needs) Heal(by, needs, amount * ArtRules.MedicShare);
            if (a.Imbued > 0 && !who.Dead)
            {
                a.Imbued--;
                Settle(by, who, ArtRules.SpellbladeDamage, info with { Skill = SkillIds.Spellblade, Delivery = HitDelivery.Area, Periodic = true, Melee = false });
            }
        }

        Body MostHurt(Body by, Vector3 at)
        {
            Body best = null;
            float least = 1f;
            foreach (var b in Bodies)
                if (b != by && !b.Dead && b.Seat != null && Allies(by, b) && Vector3.Distance(b.Feet, at) < ArtRules.MedicReach && b.Health / (float)b.MaxHealth is var share && share < least) (least, best) = (share, b);
            return best;
        }

        /// <summary>A heal of which so much was needed and so much was over.</summary>
        void Healed(Body by, Body who, int needed, int over)
        {
            if (by?.Seat == null) return;
            if (needed > 0 && _traces.TryGetValue(by, out var t)) t.Healed[Tick / 60 % t.Healed.Length] += needed;
            if (over > 0 && by.Seat.Kit.Loadout.HasPassive(SkillIds.Overflow)) who.Arts.Ward = Math.Min(who.Arts.Ward + over, (int)(who.MaxHealth * ArtRules.WardMost));
        }

        // ---------------------------------------------------------------- shots

        /// <summary>A dome of the other side between a shot and where it goes: only shots from outside are stopped, on its skin.</summary>
        bool DomeStops(Body by, Vector3 a, Vector3 b, out Vector3 at)
        {
            at = b;
            var way = b - a;
            float length = way.Length(), first = length;
            if (length < 1e-4f) return false;
            way /= length;
            foreach (int i in Of(PlacedKind.Field))
            {
                var p = _placed[i];
                if (p.Skill != SkillIds.BarrierDome || !p.Stands(Tick) || by != null && Allies(by, p.By)) continue;
                var m = a - p.A;
                float outside = m.LengthSquared() - p.B.X * p.B.X, along = Vector3.Dot(m, way), under = along * along - outside;
                if (outside <= 0f || along > 0f || under < 0f) continue;
                first = MathF.Min(first, -along - MathF.Sqrt(under));
            }
            at = a + way * first;
            return first < length;
        }

        /// <summary>Fields a shot flies through: slowed, bent, sent through a portal.</summary>
        void Bend(Shot s)
        {
            bool slowed = false;
            foreach (int i in Of(PlacedKind.Field))
            {
                var p = _placed[i];
                if (!p.Stands(Tick)) continue;
                float far = Vector3.Distance(s.At, p.A);
                if (p.Skill == SkillIds.SlowField) slowed |= far < p.B.X;
                else if (p.Skill == SkillIds.GravityWell && far < p.B.X && far > 0.3f && Enemies(p.By, s.By)) s.Velocity += (p.A - s.At) / far * 1.5f;
                else if (p.Skill == SkillIds.Portal && Tick >= s.PortalRest && Vector3.Distance(s.At, p.A + Vector3.UnitY) < 1.3f && Twin(p) is { } twin)
                {
                    s.At = twin.A + Vector3.UnitY + Maths.Unit(s.Velocity) * 0.5f;
                    s.PortalRest = Tick + 30;
                    Tell(s);
                }
            }
            if (slowed == s.Slowed) return;
            s.Slowed = slowed;
            s.Velocity *= slowed ? ArtRules.SlowTo : 1f / ArtRules.SlowTo;
            Tell(s);
        }

        Placed Twin(Placed p)
        {
            foreach (int i in Of(PlacedKind.Field)) if (_placed[i] is var o && o != p && o.Skill == p.Skill && o.By == p.By && o.Start == p.Start && o.Stands(Tick)) return o;
            return null;
        }

        /// <summary>A shot of one of these skills has ended.</summary>
        void ArtEnds(Shot s, Vector3 at, Vector3 normal)
        {
            if (s.L.Skill == SkillIds.Fireball) Field(s.By, SkillIds.Fireball, Ground(at + normal * 0.2f), ArtRules.FireRadius, ArtRules.FireSeconds);
            if (s.L.Skill != SkillIds.Flashbang) return;
            foreach (var b in Bodies)
            {
                if (b.Dead || !Enemies(s.By, b) || Vector3.Distance(b.Centre, at) > ArtRules.FlashRadius || !Clear(at + normal * 0.1f, Eye(b))) continue;
                var look = b.Seat != null ? Maths.Look(b.Seat.State.Motor.ViewYaw, b.Seat.State.Motor.ViewPitch) : Maths.Look(b.Yaw, 0f);
                if (Vector3.Dot(look, Maths.Unit(at - Eye(b))) < 0.2f) continue;
                b.Mind?.Blind(ArtRules.FlashSeconds);
                b.Slow(0.5f, ArtRules.FlashSeconds, Tick);
                b.Arts.HeldUntil = Tick + 60;
            }
        }

        /// <summary>Polymorph touched somebody.</summary>
        void ArtTouches(Shot s, Body who)
        {
            if (s.L.Skill != SkillIds.Polymorph || Mighty(who) || who.Dead || Tick < who.Arts.FreeUntil) return;
            who.Pin(ArtRules.CritterSeconds, Tick);
            who.Arts.CritterUntil = Tick + AbilityTime.ToTicks(ArtRules.CritterSeconds);
            who.Mind?.Break(BreakRules.ControlPoints);
            if (who.Seat != null) { AbilitySimulation.Interrupt(ref who.Seat.State.Skills, Tick, ref who.Seat.Events.Skills); who.Seat.HeldUntil = who.Arts.CritterUntil; }
        }

        // ---------------------------------------------------------------- a tick

        void StepArts()
        {
            if (_calm.Length < Bodies.Count) _calm = new bool[Bodies.Count * 2];
            Each(Bodies.Count, _noting ??= i => _calm[i] = Note(Bodies[i]));
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (_calm[i] || Bodies[i] is not { Seat: { } seat } b) continue;
                if (!_traces.TryGetValue(b, out var t)) _traces[b] = t = new Trace { Since = Tick };
                if (b.Dead) { t.Since = Tick; b.Arts.WhirlUntil = b.Arts.LeapFrom = 0; b.Arts.Iron = false; }
                Note(b, t);
                ref var a = ref b.Arts;
                if (b.Dead || b.Abroad != null) continue;
                if (Tick < a.WhirlUntil)
                {
                    ref var hand = ref seat.State.Skills.Main;
                    if (!hand.Busy || hand.Ability != SkillIds.WhirlingEdge) a.WhirlUntil = 0;
                    else if (Tick % AbilityTime.ToTicks(ArtRules.WhirlEvery) == 0)
                        Area(b, new AreaHit { Skill = SkillIds.WhirlingEdge, Centre = b.Centre, End = b.Centre, Radius = ArtRules.WhirlRadius, Damage = WeaponCatalog.Get(seat.Kit.Loadout.MainWeapon(seat.State.Skills.DrawnSet)).Damage * ArtRules.WhirlShare, Melee = true, Deflects = true }, true);
                }
                if (a.LeapFrom != 0 && Tick > a.LeapFrom + 10 && (seat.State.Motor.Grounded || Tick > a.LeapFrom + 240))
                {
                    a.LeapFrom = 0;
                    Area(b, new AreaHit { Skill = SkillIds.GuardianLeap, Centre = b.Feet, End = b.Feet, Radius = ArtRules.LeapRadius, Heal = ArtRules.LeapHeal }, false);
                    Heal(b, b, ArtRules.LeapHeal);
                }
                if (Tick < a.SafeUntil && Tick < a.FreeUntil && Tick % 30 == 0) Field(b, SkillIds.SpiritWalk, b.Feet, ArtRules.TrailRadius, ArtRules.TrailSeconds);
                a.Iron = PlayerSim.Stands(in seat.State.Skills, in seat.Kit.Loadout, SkillIds.IronStance);
                if (a.Iron) a.FreeUntil = Tick + 2;
            }
            for (int i = _later.Count - 1; i >= 0; i--)
            {
                if (_later[i].Tick > Tick) continue;
                var l = _later[i];
                _later.RemoveAt(i);
                // the thrown weapon comes back to where its thrower is now
                if (l.Hit.Skill == SkillIds.WeaponThrow) l.Hit.End = l.By.Centre;
                Area(l.By, in l.Hit, false);
            }
            if (Tick % 600 == 0) foreach (var b in new List<Body>(_traces.Keys)) if (Find(b.Id) != b) _traces.Remove(b);
        }

        bool[] _calm = Array.Empty<bool>();
        Action<int> _noting;

        /// <summary>For nearly everybody this is all there is to do, and it touches nobody else. False = one after the other, please.</summary>
        bool Note(Body b)
        {
            if (b.Seat is not { } seat) return true;
            ref var a = ref b.Arts;
            if (b.Dead || b.Abroad != null || a.LeapFrom != 0 || Tick < a.WhirlUntil || Tick < a.SafeUntil || !_traces.TryGetValue(b, out var t)) return false;
            Note(b, t);
            a.Iron = PlayerSim.Stands(in seat.State.Skills, in seat.Kit.Loadout, SkillIds.IronStance);
            if (a.Iron) a.FreeUntil = Tick + 2;
            return true;
        }

        void Note(Body b, Trace t)
        {
            int k = Tick % t.At.Length;
            // it reads the oldest before it is written over
            (t.At[k], t.Health[k]) = (b.Feet, b.Health);
            if (t.Second != Tick / 60) { t.Second = Tick / 60; t.Healed[t.Second % t.Healed.Length] = 0; }
        }

        void StepField(Placed p)
        {
            int age = Tick - p.Start;
            if (p.Skill == SkillIds.Meteor)
            {
                if (Tick == p.End - 1) Area(p.By, new AreaHit { Skill = p.Skill, Centre = p.A, End = p.A, Radius = p.B.X, Damage = ArtRules.MeteorDamage, Knockback = 9f, Launch = 6f }, false);
                return;
            }
            foreach (var b in Bodies)
            {
                if (b.Dead || b.Side == Side.Props) continue;
                var d = p.A - b.Feet;
                float far = Level(d).Length();
                if (far > p.B.X || MathF.Abs(d.Y) > p.B.X + 2f) continue;
                bool ally = Allies(p.By, b), enemy = !ally && Enemies(p.By, b);
                switch (p.Skill)
                {
                    case SkillIds.Fireball:
                        if (enemy && age % 30 == 15 && MathF.Abs(d.Y) < 2f) Settle(p.By, b, ArtRules.FireDamage, new HitInfo { Region = HitRegion.Legs, Skill = p.Skill, At = b.Feet, Way = Vector3.UnitY, Periodic = true });
                        break;
                    case SkillIds.GravityWell:
                        if (enemy && age % 6 == 0 && !Mighty(b) && far > 0.8f) b.Shove(Maths.Unit(Level(d)) * 2.2f);
                        break;
                    case SkillIds.SlowField: if (age % 6 == 0) b.Slow(1f - ArtRules.SlowTo, 0.2f, Tick); break;
                    case SkillIds.SanctifiedGround: if (ally) b.Arts.SanctUntil = Tick + 2; break;
                    case SkillIds.SpiritWalk: if (ally && age % 30 == 15) Heal(p.By, b, ArtRules.TrailHeal); break;
                    case SkillIds.Updraft:
                        if (Tick < b.Arts.NextLift || Mighty(b)) break;
                        b.Arts.NextLift = Tick + 60;
                        b.Shove(Vector3.UnitY * ArtRules.LiftSpeed);
                        if (ally) Heal(p.By, b, ArtRules.LiftHeal);
                        break;
                    case SkillIds.Portal:
                        if (Tick < b.Arts.PortalRest || Mighty(b) || age < 20 || MathF.Abs(d.Y) > 1.5f || Twin(p) is not { } twin) break;
                        b.Arts.PortalRest = Tick + 60;
                        if (b.Seat != null) Forces.Move(ref b.Seat.State, twin.A + Vector3.UnitY * 0.05f, true); else b.Place = twin.A;
                        break;
                }
            }
        }
    }
}
