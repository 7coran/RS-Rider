using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Combat
{
    /// <summary>Where the switchable rules (Rules/Twists) meet the fight. With <see cref="Twists"/> at None nothing here does anything.</summary>
    public sealed partial class Fight
    {
        /// <summary>The rules this place plays by: usually <see cref="TwistCatalog.World"/> or <see cref="TwistCatalog.Dungeon"/>. Players' kits get it every tick.</summary>
        public Twist Twists;
        /// <summary>Rails and water of the level.</summary>
        public MoveScene Scene = MoveScene.Empty;
        /// <summary>What stops a shot on this tick: the still world and the carts and boats in it.</summary>
        ISolids Stops => Scene.Movers?.All(Solids, Tick) ?? Solids;

        /// <summary>A throw by one's own blast, and by a keg, in m/s right beside it; smaller blasts do not carry anybody.</summary>
        public const float OwnBlastThrow = 10f, KegThrow = 13f, LeastBlast = 2f;
        const int BurnEvery = 30, WakeEvery = 10;
        const float HelpReach = 2f;

        // ---------------------------------------------------------------- around a hit

        HitFacts Facts(Body by, Body who, in HitInfo info)
        {
            var f = new HitFacts
            {
                Tick = Tick, Attacker = (ushort)by.Id, Skill = info.Skill, Distance = Vector3.Distance(by.Feet, who.Feet), Above = by.Feet.Y - who.Feet.Y,
                Melee = info.Melee, Flew = info.Flew, AttackerAirSince = by.AirSince, AttackerFell = by.AirSince != 0 ? by.AirTop - by.Feet.Y : 0f,
                AttackerRise = by.Seat.State.Motor.Velocity.Y, VictimAirSince = who.AirSince, VictimIsPlayer = who.Seat != null,
                // damage over time sets off nothing of its own either
                Spilt = info.Spilt || info.Periodic, VictimHealth = who.Health, AttackerFull = by.MaxHealth,
            };
            return f;
        }

        /// <summary>Hands out what a player's hit earned. Before the victim is told apart from the living, after the damage is known.</summary>
        void Earn(Body by, Body who, ref HitFacts facts, float damage, out FightResult r)
        {
            facts.Damage = damage;
            r = FightTwists.Landed(ref by.Twist, ref who.Twist, in facts, Twists);
            if (r.Health > 0f && !by.Dead) Mend(by, r.Health);
            if (r.Mana > 0f) AddMana(by.Seat, r.Mana);
            if (r.Bounce || r.FreshLegs) MoveTwists.Reward(ref by.Seat.State.Motor, in by.Seat.Kit.Motor, in r, Tick);
            if (r.BreakPoints > 0) who.Mind?.Break(r.BreakPoints);
        }

        /// <summary>Health won by a rule: gear that strengthens healing has no part in it.</summary>
        void Mend(Body who, float amount, Body by = null)
        {
            int n = Math.Min(who.MaxHealth - who.Health, (int)MathF.Round(amount));
            if (n <= 0) return;
            who.Health += n;
            Watcher.Healed(by ?? who, who, n, Tick);
        }

        void SpillOver(Body by, Body from, float damage, in HitInfo info)
        {
            Body best = null;
            float d2 = FightTwists.SpillReach * FightTwists.SpillReach;
            var near = new Along(this, from.Centre, Vector3.Zero, 0f, FightTwists.SpillReach);
            while (near.Next())
            {
                var b = near.Now;
                if (b == from || b.Dead || b.Side == Side.Props || !Enemies(by, b)) continue;
                float d = Vector3.DistanceSquared(b.Centre, from.Centre);
                if (d >= d2 || !Clear(from.Centre, b.Centre)) continue;
                (d2, best) = (d, b);
            }
            if (best == null) return;
            Settle(by, best, damage, new HitInfo { Region = HitRegion.Torso, At = best.Centre, Way = Maths.Unit(best.Centre - from.Centre), Spilt = true, NoBreak = true });
        }

        // ---------------------------------------------------------------- close calls

        readonly List<Body> _dashers = new();

        static int DashStarted(Body b) => b.Seat.State.Motor.DashEndTick - MotorSettings.Ticks(b.Seat.Kit.Motor.dashDuration, Dt);

        /// <summary>Whoever dashed a moment ago; nobody else can have a close call, so attacks look at these alone.</summary>
        void FindDashers()
        {
            _dashers.Clear();
            if (!Twists.Has(Twist.CloseCall)) return;
            foreach (var b in Bodies)
                if (b.Seat != null && !b.Dead && Tick >= b.Twist.CallRest && Tick - DashStarted(b) is >= 0 and <= FightTwists.CallTicks) _dashers.Add(b);
        }

        /// <summary>An attack went along here: did it cover the place somebody just dashed out of?</summary>
        void Passed(Body by, Body hit, Vector3 from, Vector3 way, float far, float radius)
        {
            foreach (var b in _dashers)
            {
                if (b == by || b == hit || !Enemies(by, b)) continue;
                float reach = far;
                if (Vector3.DistanceSquared(b.Feet, from) > (far + 12f) * (far + 12f) || !b.Past.Sample(Tick - FightTwists.CallTicks, 1f, out var then)) continue;
                if (then.Sweep(from, way, radius, reach, out _) >= 0f) Called(b);
            }
        }

        void Passed(Body by, in AreaHit hit)
        {
            if (hit.Damage <= 0f) return;
            var area = new HitCapsule(hit.Centre, hit.End, hit.Radius);
            foreach (var b in _dashers)
            {
                if (b == by || !Enemies(by, b) || !b.Past.Sample(Tick - FightTwists.CallTicks, 1f, out var then)) continue;
                bool struck = false;
                foreach (var u in _under) struck |= u.who == b;
                var torso = then.Get(HitRegion.Torso);
                if (!struck && CapsuleMath.CapsulesOverlap(in area, in torso)) Called(b);
            }
        }

        void Called(Body b)
        {
            float mana = FightTwists.Missed(ref b.Twist, true, DashStarted(b), Tick, Twists);
            if (mana <= 0f) return;
            AddMana(b.Seat, mana);
            Watcher.CloseCall(b, Tick);
        }

        // ---------------------------------------------------------------- blasts that carry

        void Throw(Body b, Vector3 at, float radius, float speed)
        {
            if (Twists.Has(Twist.BlastRide) && radius >= LeastBlast && b.Seat != null && !b.Dead)
                MoveTwists.Blast(ref b.Seat.State.Motor, in b.Seat.Kit.Motor, b.Feet, at, radius, speed, Tick);
        }

        /// <summary>A keg throws its owner and the owner's friends as well; enemies are thrown by the blow itself.</summary>
        void ThrowFriends(Body by, Vector3 at, float radius)
        {
            if (!Twists.Has(Twist.BlastRide)) return;
            foreach (var b in Bodies) if (b.Seat != null && Allies(by, b)) Throw(b, at, radius, KegThrow);
        }

        // ---------------------------------------------------------------- skills that meet

        struct Burning { public Body By, Who; public ushort Skill; public float Each; public int Next, Left; }
        readonly List<Burning> _burns = new();

        /// <summary>A shot in the air went through a friend's (or one's own) fire or smoke: it takes it along to whom it hits.</summary>
        void Through(Shot s, Vector3 from, Vector3 to)
        {
            if (!Twists.Has(Twist.SkillMeeting) || s.Taken.Gift != Gift.None || s.By.Seat == null || s.L.Damage <= 0f) return;
            // both kinds are few; of two on the way in one tick the wall counts first
            List<int> walls = Of(PlacedKind.HailstormWall), clouds = Of(PlacedKind.Smoke);
            for (int i = 0; i < walls.Count + clouds.Count; i++)
            {
                var p = _placed[i < walls.Count ? walls[i] : clouds[i - walls.Count]];
                if (!p.Stands(Tick) || !Allies(s.By, p.By)) continue;
                bool through = p.Kind == PlacedKind.Smoke
                    ? Meetings.Crosses(in from, in to, p.A - Vector3.UnitY, p.B.X, p.B.X)
                    : Crosses(p, from, to);
                if (!through) continue;
                s.Taken = Meetings.Meet(ref s.By.Twist, p.Skill, p.By != s.By, Way.Shot, Tick, Twists);
                if (s.Taken.Gift != Gift.None) return;
            }
        }

        static bool Crosses(Placed wall, Vector3 from, Vector3 to)
        {
            // a fast shot passes the thin wall within one tick: look where it meets the wall's middle
            float a = Maths.Turn(-wall.B.Z, from - wall.A).Z, b = Maths.Turn(-wall.B.Z, to - wall.A).Z;
            if (a * b > 0f) return false;
            return InsideWall(wall, Vector3.Lerp(from, to, MathF.Abs(a) / MathF.Max(MathF.Abs(a) + MathF.Abs(b), 1e-6f)), 0f);
        }

        void Give(Shot s, Body who)
        {
            if (who.Dead) return;
            if (s.Taken.Gift == Gift.Burn)
            {
                int times = Math.Max(1, s.Taken.Ticks / BurnEvery);
                _burns.Add(new Burning { By = s.By, Who = who, Skill = s.L.Skill, Each = s.L.Damage * s.Times * s.Taken.Amount / times, Next = Tick + BurnEvery, Left = times });
            }
            else if (s.Taken.Gift == Gift.Blind) who.Mind?.Blind(s.Taken.Ticks / 60f);
        }

        void StepBurns()
        {
            for (int i = _burns.Count - 1; i >= 0; i--)
            {
                var b = _burns[i];
                if (b.Who.Dead || Find(b.Who.Id) != b.Who || b.Left <= 0) { _burns[i] = _burns[^1]; _burns.RemoveAt(_burns.Count - 1); continue; }
                if (Tick < b.Next) continue;
                (b.Next, b.Left) = (Tick + BurnEvery, b.Left - 1);
                _burns[i] = b;
                Settle(b.By, b.Who, b.Each, new HitInfo { Region = HitRegion.Torso, Skill = b.Skill, At = b.Who.Centre, Way = Vector3.UnitY, Periodic = true, NoBreak = true });
            }
        }

        // ---------------------------------------------------------------- down, but not out

        void StepDowned()
        {
            if (!Twists.Has(Twist.LastStand)) return;
            foreach (var b in Bodies)
            {
                if (b.Seat == null || !b.Twist.Down || b.Abroad != null) continue;
                bool helped = false;
                foreach (var o in Bodies)
                    helped |= o != b && o.Seat != null && !o.Dead && !o.Twist.Down && Allies(b, o) && Vector3.DistanceSquared(o.Feet, b.Feet) < HelpReach * HelpReach
                        && o.Seat.State.Motor.Velocity.LengthSquared() < 1f;
                Forces.Slow(ref b.Seat.State.Motor, 0.7f, 0.2f, Tick);
                switch (FightTwists.StepDown(ref b.Twist, helped, Tick))
                {
                    case DownStep.Up: Mend(b, b.MaxHealth * FightTwists.UpHealth); break;
                    case DownStep.Dead:
                        b.Health = 0;
                        Watcher.Hurt(null, b, 1, new HitInfo { Region = HitRegion.Torso, At = b.Centre, Way = Vector3.UnitY }, HitMarks.Kill, Tick);
                        break;
                }
            }
        }

        // ---------------------------------------------------------------- shots shot down

        /// <summary>Metres a bullet may pass a shot by and still meet it.</summary>
        const float ShotDownReach = 0.45f;

        /// <summary>
        /// A bullet meets something in the air: an enemy's shot falls, one's own or a friend's grenade goes off there. The shooter saw it
        /// some ticks ago, so anywhere on its way since then counts.
        /// </summary>
        bool ShotDown(Body by, Vector3 from, Vector3 to, float ago, out Vector3 at)
        {
            at = to;
            if (!Twists.Has(Twist.ShotDown)) return false;
            Shot best = null;
            float first = float.MaxValue;
            var way = to - from;
            float far = way.Length();
            if (far < 0.1f) return false;
            way /= far;
            foreach (var s in _shots)
            {
                if (!s.Active || s.L.Damage <= 0f && s.L.Impact == ImpactAction.None) continue;
                bool ours = Allies(by, s.By);
                if (ours ? !s.Fused : !s.L.Deflectable || !Enemies(by, s.By)) continue;
                var was = s.At - s.Velocity * (Math.Min(ago, Tick - s.Left) * Dt);
                float t = CapsuleMath.Raycast(from, way, far, new HitCapsule(was, s.At, ShotDownReach + s.L.Radius));
                // not the one that has just left the own hand
                if (t < 2f || t >= first) continue;
                (first, best, at) = (t, s, CapsuleMath.ClosestPointOnSegment(from + way * t, was, s.At));
            }
            if (best == null) return false;
            bool bursts = best.Fused && Allies(by, best.By);
            End(best, at, -way, bursts ? ShotEnd.Expired : ShotEnd.Deflected);
            Watcher.Twisted(by, best.By, bursts ? FightMarks.Airburst : FightMarks.ShotDown, Tick);
            return true;
        }

        // ---------------------------------------------------------------- gun and skill

        /// <summary>Mana for a weak spot hit with a gun, and the ticks between two that pay.</summary>
        const float AimMana = 1.5f; const int AimPayTicks = 20;
        void AimPays(Body by)
        {
            if (!Twists.Has(Twist.GunAndSkill) || Tick < by.NextAimPay) return;
            by.NextAimPay = Tick + AimPayTicks;
            AddMana(by.Seat, AimMana);
        }

        // ---------------------------------------------------------------- shoved into things

        /// <summary>A push this strong (m/s) counts; for how long it is watched; how near the wall must be at once, and later; how long it stands open; rest.</summary>
        const float SlamPush = 3f, SlamAtOnce = 1.2f, SlamNear = 0.65f; const int SlamWatch = 40, SlamOpen = 90, SlamRestTicks = 480;
        struct Push { public Body By, Who; public Vector3 Way; public int Until; public bool Fresh; }
        readonly List<Push> _pushes = new();

        void Shoved(Body by, Body who, Vector3 way, float speed)
        {
            if (!Twists.Has(Twist.WallSlam) || who.Mind == null || who.Side == Side.Props || who.Dead || speed < SlamPush || way == Vector3.Zero || Tick < who.Twist.SlamRest || by is { Seat: null }) return;
            for (int i = 0; i < _pushes.Count; i++) if (_pushes[i].Who == who) return;
            _pushes.Add(new Push { By = by, Who = who, Way = way, Until = Tick + SlamWatch, Fresh = true });
        }

        void StepShoved()
        {
            for (int i = _pushes.Count - 1; i >= 0; i--)
            {
                var p = _pushes[i];
                float near = p.Fresh ? SlamAtOnce : SlamNear;
                p.Fresh = false;
                _pushes[i] = p;
                bool over = p.Who.Dead || Find(p.Who.Id) != p.Who || Tick >= p.Until;
                if (!over)
                {
                    var from = p.Who.Centre;
                    if (LightKegs(from, from + p.Way * near, 0.4f, 1, out _)) over = true;
                    else if (Solids.Ray(from, p.Way, near, out var wall) && wall.Normal.Y < 0.4f) { Slam(p.By, p.Who, FightMarks.Slam); over = true; }
                    else if (Bowled(p.Who, from + p.Way * 0.6f) is { } other)
                    {
                        other.Shove(p.Way * 3f + Vector3.UnitY * 1.5f);
                        Slam(p.By, p.Who, FightMarks.Bowled);
                        Slam(p.By, other, FightMarks.None);
                        over = true;
                    }
                }
                if (over) { _pushes[i] = _pushes[^1]; _pushes.RemoveAt(_pushes.Count - 1); }
            }
        }

        Body Bowled(Body who, Vector3 at)
        {
            var near = new Along(this, at, Vector3.Zero, 0f, 0.9f);
            while (near.Next())
            {
                var b = near.Now;
                if (b != who && b.Mind != null && !b.Dead && b.Side == who.Side && Tick >= b.Twist.SlamRest && Vector3.DistanceSquared(b.Centre, at) < 0.9f * 0.9f) return b;
            }
            return null;
        }

        /// <summary>It stumbles: whatever it was winding up is broken, and it stands open for a moment. No damage of its own.</summary>
        void Slam(Body by, Body who, FightMarks mark)
        {
            who.Twist.SlamRest = Tick + SlamRestTicks;
            who.Twist.OpenEnd = Math.Max(who.Twist.OpenEnd, Tick + SlamOpen);
            who.Mind.Break(BreakRules.ControlPoints);
            if (by != null && mark != FightMarks.None) Watcher.Twisted(by, who, mark, Tick);
        }

        // ---------------------------------------------------------------- off a friend's shoulders

        /// <summary>Every fifth tick, for the few who are in the air and in a party: is a friend right below?</summary>
        void StepLifts()
        {
            if (Twists.Has(Twist.LegUp) && Tick % 5 == 0) Each(Bodies.Count, _lifting ??= i => Lift(Bodies[i]));
        }
        Action<int> _lifting;

        /// <summary>Looks at others and changes only this one.</summary>
        void Lift(Body b)
        {
            if (b.Seat == null || b.Dead || b.Abroad != null || b.Seat.State.Motor.Grounded) return;
            ref var s = ref b.Seat.State;
            var near = new Along(this, s.Position, Vector3.Zero, 0f, MoveTwists.LiftBelow + 1f);
            while (near.Next())
            {
                var o = near.Now;
                if (o == b || o.Seat == null || o.Dead || !Allies(b, o) || !MoveTwists.OverShoulders(in s.Position, false, in o.Seat.State.Position, o.Seat.State.Motor.Grounded)) continue;
                s.Twist.LiftEnd = Tick + MoveTwists.LiftTicks;
                break;
            }
        }

        // ---------------------------------------------------------------- in somebody's wake

        readonly Dictionary<long, int> _cells = new();
        readonly List<(Body who, int next)> _runners = new();

        static long Cell(int x, int z) => ((long)x << 32) | (uint)z;
        static int CellOf(float v) => (int)MathF.Floor(v / MoveTwists.WakeFar);

        /// <summary>Six times a second: sort the fast runners into squares, then each asks its own and the eight around it.</summary>
        void StepWakes()
        {
            if (!Twists.Has(Twist.Slipstream) || Tick % WakeEvery != 0) return;
            _cells.Clear(); _runners.Clear();
            foreach (var b in Bodies)
            {
                if (b.Seat == null || b.Dead) continue;
                var v = b.Seat.State.Motor.Velocity;
                if (v.X * v.X + v.Z * v.Z < 36f) continue;
                ref int first = ref CollectionsMarshal.GetValueRefOrAddDefault(_cells, Cell(CellOf(b.Feet.X), CellOf(b.Feet.Z)), out bool had);
                _runners.Add((b, had ? first : -1));
                first = _runners.Count - 1;
            }
            for (int i = 0; i < _runners.Count; i++)
            {
                var me = _runners[i].who;
                if (me.Abroad != null) continue;
                ref var s = ref me.Seat.State;
                int x = CellOf(s.Position.X), z = CellOf(s.Position.Z);
                bool found = false;
                for (int k = 0; k < 9 && !found; k++)
                    if (_cells.TryGetValue(Cell(x + k % 3 - 1, z + k / 3 - 1), out int at))
                        for (; at >= 0 && !found; at = _runners[at].next)
                        {
                            var o = _runners[at].who;
                            found = o != me && !Enemies(me, o) && MoveTwists.InWake(in s.Position, in s.Motor.Velocity, in o.Seat.State.Position, in o.Seat.State.Motor.Velocity);
                        }
                // told once for a while, so that nothing changes from tick to tick
                if (found && s.Twist.WakeEnd - Tick <= WakeEvery) s.Twist.WakeEnd = Tick + MoveTwists.WakeTicks;
            }
        }
    }
}
