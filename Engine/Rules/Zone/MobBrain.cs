using System;

namespace Sapien.Mobs
{
    public enum MobState : byte
    {
        Idle = 0,
        Wander = 1,
        Chase = 2,
        /// <summary>Telegraphing an attack: rooted, the strike lands at the end.</summary>
        Windup = 3,
        /// <summary>After a strike (charges and leaps move here; multi-hit attacks strike again).</summary>
        Recover = 4,
        /// <summary>Leashed: running home, ignoring everything; health resets on arrival.</summary>
        Return = 5,
        Dead = 6,
        /// <summary>Its wind-up was broken: helpless for a moment.</summary>
        Staggered = 7,
    }

    public enum AttackShape : byte
    {
        /// <summary>Hits the target if it is still in range and in front when the windup ends.</summary>
        Melee = 0,
        /// <summary>Front arc (boss bite): everyone inside the cone.</summary>
        Cone = 1,
        /// <summary>Rushes along a locked line; hits everyone it passes.</summary>
        Charge = 2,
        /// <summary>Jumps to a locked point; hits everyone near the landing.</summary>
        Leap = 3,
        /// <summary>Slow projectile to the target's position at the strike; dodgeable.</summary>
        Bolt = 4,
        /// <summary>Calls adds.</summary>
        Summon = 5,
    }

    [Serializable]
    public struct MobAttackSpec
    {
        public AttackShape Shape;
        public float Range;
        public float MinRange;
        public int WindupTicks;
        public int RecoverTicks;
        public int CooldownTicks;
        /// <summary>Strikes per use (1 = one hit). Extra strikes land every <see cref="HitIntervalTicks"/> after the first.</summary>
        public int Hits;
        public int HitIntervalTicks;
        /// <summary>Usable only at or below this health fraction (1 = always).</summary>
        public float HealthBelow;
        /// <summary>At most once per life (health-threshold summons).</summary>
        public bool OncePerLife;
        /// <summary>Only against somebody moving at least this fast over the ground (m/s; 0 = anybody), or closing in at least this fast.</summary>
        public float LeastSpeed, LeastClosing;
        /// <summary>Comes before every other attack as soon as it may be used.</summary>
        public bool First;
    }

    /// <summary>A mob type's decision tunables (from MobDefinition, or built by tests).</summary>
    public sealed class MobProfile
    {
        public float AggroRadius = 10f;
        public float LeashRadius = 35f;
        public bool Wanders = true;
        public float WanderRadius = 6f;
        public int IdleMinTicks = 120, IdleMaxTicks = 360;
        public int WanderTimeoutTicks = 600;
        /// <summary>Ticks the corpse stays visible after death.</summary>
        public int CorpseTicks = 300;
        /// <summary>Ticks from death to respawn (45 s at 60 Hz; boss 5 min).</summary>
        public int RespawnTicks = 45 * 60;
        /// <summary>Ranged kiters back away from targets closer than this (0 = never).</summary>
        public float KiteDistance;
        /// <summary>Distance to home that counts as "home" when returning.</summary>
        public float HomeTolerance = 1f;
        /// <summary>Targets farther than this are dropped.</summary>
        public float LoseTargetDistance = 60f;
        /// <summary>Ticks it stands helpless after a broken wind-up.</summary>
        public int StaggerTicks = 96;
        /// <summary>Something else decides where it goes, whom it fights and when it gives up (Sapien.Dungeon): no wandering, leash or evading.</summary>
        public bool Minded;
        public MobAttackSpec[] Attacks = Array.Empty<MobAttackSpec>();

        public const int MaxAttacks = 4;
    }

    /// <summary>Everything one mob knows on a tick (filled by the Unity side, or by tests).</summary>
    public struct MobSenses
    {
        public int Tick;
        public float X, Z, HomeX, HomeZ;
        public float HealthFraction;
        public bool Dead;
        /// <summary>Current target is alive and tracked (id = <see cref="MobBrainState.TargetId"/>).</summary>
        public bool TargetValid;
        public float TargetDistance;
        /// <summary>How fast the target moves over the ground, and how fast it comes nearer (m/s). Only minded creatures need them.</summary>
        public float TargetSpeed, TargetClosing;
        /// <summary>Nearest visible living player inside the aggro radius (0 = none).</summary>
        public int CandidateId;
        public float CandidateDistance;
        /// <summary>Who damaged this mob this tick (0 = nobody).</summary>
        public int AttackerId;
        public float AttackerDistance;
        /// <summary>The movement goal of the last decision was reached.</summary>
        public bool ReachedMoveGoal;
        /// <summary>Players broke the current wind-up (Sapien.Combat.BreakRules).</summary>
        public bool Broken;
        /// <summary>Held in place: it can still fight, but not charge or leap.</summary>
        public bool Pinned;
        /// <summary>It may not start an attack now (no clear line, behind cover, on a ladder).</summary>
        public bool HoldFire;
    }

    public enum MobMove : byte
    {
        None = 0,
        Wander = 1,
        Target = 2,
        AwayFromTarget = 3,
        Home = 4,
    }

    [Flags]
    public enum MobEvents : ushort
    {
        None = 0,
        Aggro = 1 << 0,
        AttackStarted = 1 << 1,
        Strike = 1 << 2,
        Died = 1 << 3,
        Respawned = 1 << 4,
        Leashed = 1 << 5,
        ReachedHome = 1 << 6,
        HideCorpse = 1 << 7,
        /// <summary>The target died, left or got too far: the mob gives up and walks home.</summary>
        TargetLost = 1 << 8,
        /// <summary>The wind-up was broken: the strike does not happen.</summary>
        Broken = 1 << 9,
    }

    public struct MobDecision
    {
        public MobMove Move;
        public bool Run;
        public bool FaceTarget;
        public MobEvents Events;
        /// <summary>Attack index for AttackStarted / Strike events (and during Windup / Recover).</summary>
        public int Attack;
        /// <summary>Strike number (0-based) for multi-hit attacks.</summary>
        public int StrikeIndex;
        public float WanderX, WanderZ;
        public bool Has(MobEvents e) => (Events & e) != 0;
    }

    /// <summary>A mob's decision state between ticks (plain integers, so it is replay-exact).</summary>
    public struct MobBrainState
    {
        public MobState State;
        public int StateStart;
        public int StateEnd;
        public int Attack;
        public int HitsDone;
        public int Cooldown0, Cooldown1, Cooldown2, Cooldown3;
        public uint Rng;
        public float WanderX, WanderZ;
        /// <summary>Bit per attack index already used this life (<see cref="MobAttackSpec.OncePerLife"/>).</summary>
        public int OnceUsed;
        public int TargetId;
        public int DeathTick;
        public bool CorpseHidden;

        public int GetCooldown(int i) => i switch { 0 => Cooldown0, 1 => Cooldown1, 2 => Cooldown2, _ => Cooldown3 };

        public void SetCooldown(int i, int endTick)
        {
            switch (i)
            {
                case 0: Cooldown0 = endTick; break;
                case 1: Cooldown1 = endTick; break;
                case 2: Cooldown2 = endTick; break;
                default: Cooldown3 = endTick; break;
            }
        }
    }

    /// <summary>
    /// Mob decision logic, engine-free and deterministic: the same senses and state give the same
    /// decision on every machine and every run (random choices come from a xorshift in the state).
    /// The Unity side (<c>Mob</c>) turns decisions into NavMesh movement, telegraphs and damage on the server.
    ///
    /// Idle and wander near home; aggro on sight (aggro radius) or when hit; chase; pick the first attack
    /// that is off cooldown and in range, telegraph it (windup), strike, recover; leash home past
    /// <see cref="MobProfile.LeashRadius"/> from home (health resets there); die, then respawn.
    /// </summary>
    public static class MobBrain
    {
        public static MobBrainState Create(uint seed, int tick)
        {
            var s = new MobBrainState { State = MobState.Idle, StateStart = tick, Rng = seed == 0 ? 0x9E3779B9u : seed };
            s.StateEnd = tick + 30 + (int)(Next(ref s.Rng) % 120u);
            return s;
        }

        static uint Next(ref uint x)
        {
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return x;
        }

        static float Next01(ref uint x) => (Next(ref x) & 0xFFFFFF) / 16777216f;

        static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return MathF.Sqrt(dx * dx + dz * dz);
        }

        public static MobDecision Step(ref MobBrainState s, MobProfile p, in MobSenses n)
        {
            var d = new MobDecision { Attack = s.Attack };
            int tick = n.Tick;

            if (s.State == MobState.Dead)
            {
                if (!s.CorpseHidden && tick >= s.DeathTick + p.CorpseTicks)
                {
                    s.CorpseHidden = true;
                    d.Events |= MobEvents.HideCorpse;
                }
                if (tick >= s.StateEnd)
                {
                    uint rng = s.Rng;
                    s = Create(rng, tick);
                    d.Events |= MobEvents.Respawned;
                }
                return d;
            }

            if (n.Dead)
            {
                s.State = MobState.Dead;
                s.StateStart = s.DeathTick = tick;
                s.StateEnd = tick + p.RespawnTicks;
                s.CorpseHidden = false;
                s.TargetId = 0;
                d.Events |= MobEvents.Died;
                return d;
            }

            float homeDist = Dist(n.X, n.Z, n.HomeX, n.HomeZ);

            switch (s.State)
            {
                case MobState.Idle:
                case MobState.Wander:
                {
                    int target = n.AttackerId != 0 ? n.AttackerId : n.CandidateId;
                    if (target != 0)
                    {
                        s.TargetId = target;
                        Enter(ref s, MobState.Chase, tick, tick);
                        d.Events |= MobEvents.Aggro;
                        float dist = n.AttackerId != 0 ? n.AttackerDistance : n.CandidateDistance;
                        ChaseStep(ref s, p, in n, dist, homeDist, ref d);
                        break;
                    }
                    if (s.State == MobState.Idle)
                    {
                        if (p.Wanders && tick >= s.StateEnd)
                        {
                            float a = Next01(ref s.Rng) * 6.2831853f;
                            float r = MathF.Sqrt(Next01(ref s.Rng)) * p.WanderRadius;
                            s.WanderX = n.HomeX + MathF.Cos(a) * r;
                            s.WanderZ = n.HomeZ + MathF.Sin(a) * r;
                            Enter(ref s, MobState.Wander, tick, tick + p.WanderTimeoutTicks);
                            d.Move = MobMove.Wander;
                        }
                    }
                    else
                    {
                        if (n.ReachedMoveGoal || tick >= s.StateEnd) EnterIdle(ref s, p, tick);
                        else d.Move = MobMove.Wander;
                    }
                    break;
                }

                case MobState.Chase:
                    ChaseStep(ref s, p, in n, n.TargetDistance, homeDist, ref d);
                    break;

                case MobState.Windup:
                    d.Attack = s.Attack;
                    if (n.Broken)
                    {
                        // The attack is spent; a once-per-life one comes back after its cooldown.
                        s.SetCooldown(s.Attack, tick + p.StaggerTicks + p.Attacks[s.Attack].CooldownTicks);
                        Enter(ref s, MobState.Staggered, tick, tick + Math.Max(1, p.StaggerTicks));
                        d.Events |= MobEvents.Broken;
                        break;
                    }
                    if (tick >= s.StateEnd)
                    {
                        var a = p.Attacks[s.Attack];
                        d.Events |= MobEvents.Strike;
                        d.StrikeIndex = 0;
                        s.HitsDone = 1;
                        s.SetCooldown(s.Attack, tick + a.CooldownTicks);
                        if (a.OncePerLife) s.OnceUsed |= 1 << s.Attack;
                        Enter(ref s, MobState.Recover, tick, tick + Math.Max(1, a.RecoverTicks));
                    }
                    else d.FaceTarget = s.StateEnd - tick > 6 && p.Attacks[s.Attack].Shape == AttackShape.Bolt; // aim tracks until just before a cast lands
                    break;

                case MobState.Recover:
                {
                    d.Attack = s.Attack;
                    var a = p.Attacks[s.Attack];
                    if (s.HitsDone < a.Hits && tick >= s.StateStart + s.HitsDone * Math.Max(1, a.HitIntervalTicks))
                    {
                        d.Events |= MobEvents.Strike;
                        d.StrikeIndex = s.HitsDone;
                        s.HitsDone++;
                    }
                    if (tick >= s.StateEnd)
                    {
                        if (!n.TargetValid) GiveUp(ref s, p, tick, ref d);
                        else Enter(ref s, MobState.Chase, tick, tick);
                    }
                    break;
                }

                case MobState.Staggered:
                    if (tick >= s.StateEnd)
                    {
                        if (!n.TargetValid) GiveUp(ref s, p, tick, ref d);
                        else Enter(ref s, MobState.Chase, tick, tick);
                    }
                    break;

                case MobState.Return:
                    if (homeDist <= p.HomeTolerance || n.ReachedMoveGoal && homeDist <= p.HomeTolerance * 3f)
                    {
                        EnterIdle(ref s, p, tick);
                        s.OnceUsed = 0;
                        d.Events |= MobEvents.ReachedHome;
                    }
                    else
                    {
                        d.Move = MobMove.Home;
                        d.Run = true;
                    }
                    break;
            }
            d.WanderX = s.WanderX;
            d.WanderZ = s.WanderZ;
            return d;
        }

        static void ChaseStep(ref MobBrainState s, MobProfile p, in MobSenses n, float targetDist, float homeDist, ref MobDecision d)
        {
            int tick = n.Tick;
            bool valid = n.TargetValid || (n.AttackerId != 0 && s.TargetId == n.AttackerId) || (n.CandidateId != 0 && s.TargetId == n.CandidateId);
            if (!valid || targetDist > p.LoseTargetDistance && !p.Minded)
            {
                GiveUp(ref s, p, tick, ref d);
                return;
            }
            if (homeDist > p.LeashRadius && !p.Minded)
            {
                BeginReturn(ref s, tick, ref d, true);
                return;
            }
            d.FaceTarget = true;
            int pick = n.HoldFire ? -1 : PickAttack(in s, p, targetDist, n.HealthFraction, tick, n.Pinned, n.TargetSpeed, n.TargetClosing);
            if (pick >= 0)
            {
                s.Attack = pick;
                s.HitsDone = 0;
                Enter(ref s, MobState.Windup, tick, tick + Math.Max(1, p.Attacks[pick].WindupTicks));
                d.Attack = pick;
                d.Events |= MobEvents.AttackStarted;
                return;
            }
            if (p.KiteDistance > 0f && targetDist < p.KiteDistance)
            {
                d.Move = MobMove.AwayFromTarget;
                d.Run = true;
                return;
            }
            // Ranged mobs hold position inside their best range; melee mobs close in.
            float hold = HoldDistance(p);
            if (targetDist > hold) { d.Move = MobMove.Target; d.Run = true; }
        }

        /// <summary>Distance a chasing mob is happy to stand at: its longest-range attack that is not a gap closer.</summary>
        public static float HoldDistance(MobProfile p)
        {
            float best = 0f;
            for (int i = 0; i < p.Attacks.Length && i < MobProfile.MaxAttacks; i++)
            {
                var a = p.Attacks[i];
                if (a.Shape == AttackShape.Summon || a.Shape == AttackShape.Charge || a.Shape == AttackShape.Leap) continue;
                float r = a.Shape == AttackShape.Bolt ? a.Range * 0.8f : a.Range * 0.75f;
                if (r > best) best = r;
            }
            return best > 0f ? best : 1.5f;
        }

        /// <summary>First attack (in definition order, those marked <see cref="MobAttackSpec.First"/> before all others) that is usable now, or -1.</summary>
        public static int PickAttack(in MobBrainState s, MobProfile p, float targetDist, float health, int tick, bool pinned = false, float targetSpeed = 0f, float targetClosing = 0f)
        {
            int best = -1;
            for (int i = 0; i < p.Attacks.Length && i < MobProfile.MaxAttacks; i++)
            {
                var a = p.Attacks[i];
                if (best >= 0 && !a.First || tick < s.GetCooldown(i)) continue;
                if (pinned && a.Shape is (AttackShape.Charge or AttackShape.Leap)) continue;
                if (targetSpeed < a.LeastSpeed || a.LeastClosing > 0f && targetClosing < a.LeastClosing) continue;
                if (a.OncePerLife && (s.OnceUsed & (1 << i)) != 0) continue;
                if (a.HealthBelow > 0f && a.HealthBelow < 1f && health > a.HealthBelow) continue;
                if (a.Shape != AttackShape.Summon && (targetDist > a.Range || targetDist < a.MinRange)) continue;
                if (a.First) return i;
                best = i;
            }
            return best;
        }

        /// <summary>Knocks it out of whatever it is doing; it stands helpless for so long.</summary>
        public static void Stagger(ref MobBrainState s, int tick, int ticks)
        {
            if (s.State != MobState.Dead) Enter(ref s, MobState.Staggered, tick, tick + Math.Max(1, ticks));
        }

        static void GiveUp(ref MobBrainState s, MobProfile p, int tick, ref MobDecision d)
        {
            if (!p.Minded) { BeginReturn(ref s, tick, ref d, false); return; }
            s.TargetId = 0;
            EnterIdle(ref s, p, tick);
        }

        static void BeginReturn(ref MobBrainState s, int tick, ref MobDecision d, bool leashed)
        {
            s.TargetId = 0;
            Enter(ref s, MobState.Return, tick, tick);
            d.Move = MobMove.Home;
            d.Run = true;
            // Leashing and losing the target both reset the mob (WoW-style evade); TargetLost tells them apart.
            d.Events |= leashed ? MobEvents.Leashed : MobEvents.TargetLost;
        }

        static void EnterIdle(ref MobBrainState s, MobProfile p, int tick)
        {
            int span = Math.Max(1, p.IdleMaxTicks - p.IdleMinTicks);
            Enter(ref s, MobState.Idle, tick, tick + p.IdleMinTicks + (int)(Next(ref s.Rng) % (uint)span));
        }

        static void Enter(ref MobBrainState s, MobState state, int tick, int end)
        {
            s.State = state;
            s.StateStart = tick;
            s.StateEnd = end;
        }
    }
}
