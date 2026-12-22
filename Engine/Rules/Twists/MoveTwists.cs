using System;
using System.Numerics;
using Sapien.Net;
using Sapien.Player;

namespace Sapien.Twists
{
    public enum TwistPose : byte { None, Climbing, OnRail, Skimming }

    /// <summary>
    /// What the movement rules carry from tick to tick, next to <see cref="MotorState"/>. Predicted and rolled back with it.
    /// 40 bytes at most; all zero is a fresh start.
    /// </summary>
    public struct MoveTwistState
    {
        public const int NoRail = ushort.MaxValue;
        /// <summary>For drawing: others see this and nothing else of the state.</summary>
        public TwistPose Pose;
        /// <summary>A jump was pressed in time during a climb.</summary>
        public bool Kick;
        /// <summary>The rail being ridden, or the last one left (see <see cref="Until"/>).</summary>
        public ushort Rail;
        /// <summary>Climbing: the tick it ends. Off a rail: the tick the same rail may be taken again.</summary>
        public int Until;
        /// <summary>Climbing: the speed brought along. On a rail: speed along it, negative towards its first point.</summary>
        public float Speed;
        /// <summary>Climbing: where the feet end up. On a rail: X is how far along it is.</summary>
        public Vector3 Goal;
        /// <summary>Speed won downhill still carries until this tick.</summary>
        public int CarryEnd;
        /// <summary>In somebody's wake until this tick (set by the server).</summary>
        public int WakeEnd;
        /// <summary>Right above a friend until this tick (set by the server): a jump now goes off their shoulders.</summary>
        public int LiftEnd;
    }

    /// <summary>What happened in a tick, beyond the motor's own events. For sound and pictures, on the first run of a tick only.</summary>
    [Flags]
    public enum TwistEvents : ushort
    {
        None = 0, ClimbStarted = 1, ClimbEnded = 2, LedgeKicked = 4, DashJumped = 8, RailTaken = 16, RailLeft = 32,
        SkimStarted = 64, SkimEnded = 128, Rolled = 256, LiftedOff = 512,
    }

    /// <summary>
    /// The switchable movement rules around <see cref="MotorSimulation.Step"/>. <see cref="Step"/> takes its place: with every rule off
    /// it does exactly the same, to the last bit. Like the motor it is a pure function of state, input, level and tick, so the
    /// server and a predicting client agree and a tick can be played again. No allocations.
    ///
    /// Speed never runs away: the one speed gain without an end (hopping) stays under the motor's own cap, and everything won here
    /// fades by itself within a second or two.
    /// </summary>
    public static class MoveTwists
    {
        // Climbing. Heights in metres above the feet.
        public const float ClimbLow = 0.5f, ClimbHigh = 1.4f, ClimbReach = 0.3f, ClimbMaxRise = 3.5f, KickSpeed = 11.5f;
        public const int KickTicks = 7;
        // Dash jump: the last ticks of a dash in which a jump keeps this much of it.
        public const int DashJumpTicks = 6; public const float DashJumpSpeed = 13f;
        // Downhill: gravity's share along the slope, ground friction meanwhile, how long it carries, the most it gives.
        public const float SlopeShare = 0.9f, SlopeFriction = 0.03f, SlopeLeast = 0.08f, SlopeTop = 16f; public const int CarryTicks = 75;
        // Rails.
        public const float RailCatch = 0.65f, RailLeast = 7f, RailTop = 18f, RailNeeds = 3f, RailJump = 6.8f; public const int RailRestTicks = 24;
        // Skimming: speed needed to start, where you sink, loss a second, loss for a jump off the water.
        public const float SkimStart = 7.5f, SkimEnd = 6f, SkimDrag = 1.1f, SkimJumpCost = 1f, SkimMaxFall = 21f;
        // A fall faster than this costs speed on the water: the city's quays stand five metres over it and must still carry a runner.
        public const float SkimSoftFall = 14f, SkimFallCost = 0.25f;
        // Drop roll: falls faster than this count, share turned into speed, most it gives, how early the press may come.
        public const float RollFall = 9f, RollShare = 0.45f, RollMost = 5f, RollTop = 14f; public const int RollTicks = 9;
        // Wake.
        public const float WakeSpeed = 1.1f, WakeNear = 1.5f, WakeFar = 7f, WakeWidth = 1.3f; public const int WakeTicks = 30;
        // Off a friend's shoulders: how far aside, how far below, how much stronger than a jump, how long the server's word holds.
        public const float LiftAside = 1.6f, LiftBelow = 3.2f, LiftUp = 1.5f; public const int LiftTicks = 14;

        public static TwistEvents Step(ref MoveTwistState t, ref MotorState s, ref Vector3 position, in PlayerInput input, in MotorSettings set,
            int tick, float dt, ISolids world, MoveScene scene, Twist on, out MotorEvents motor)
        {
            const Twist moves = Twist.LedgeClimb | Twist.DashJump | Twist.DownhillRun | Twist.RailRide | Twist.WaterSkim | Twist.DropRoll | Twist.Slipstream | Twist.LegUp;
            var ev = TwistEvents.None;
            if ((on & moves) == 0 && t.Pose == TwistPose.None)
            {
                motor = MotorSimulation.Step(ref s, ref position, in input, in set, tick, dt, world);
                return ev;
            }
            scene ??= MoveScene.Empty;
            bool free = s.Mode == MotorMode.Normal && !s.IsPinned(tick) && !s.IsRooted(tick);

            if (t.Pose == TwistPose.Climbing)
            {
                if (free && Climb(ref t, ref s, ref position, in input, in set, tick, dt, world, on, ref ev, out motor)) return ev;
                End(ref t, ref ev);
            }
            else if (t.Pose == TwistPose.OnRail)
            {
                if (free && t.Rail < scene.Rails && Ride(ref t, ref s, ref position, in input, in set, tick, dt, world, scene, ref ev, out motor)) return ev;
                if (t.Pose == TwistPose.OnRail) { t.Until = tick + RailRestTicks; End(ref t, ref ev); }
            }

            // ---- before the motor: this tick's settings
            var now = set;
            bool wasGrounded = s.Grounded;
            Vector3 from = position;
            Vector3 fall = s.Velocity;
            bool dashing = s.IsDashing(tick);
            // The motor forgets the press when it jumps, so look now.
            int pressed = input.Jump.IsSet ? tick : s.LastJumpPressTick;
            if (free && on.Has(Twist.DownhillRun)) Downhill(ref t, ref s, ref now, in input, position, tick, dt, world);
            if (on.Has(Twist.Slipstream) && tick < t.WakeEnd) now.sprintSpeed *= WakeSpeed;
            // A press for a roll comes too early for the motor's own buffer at speed; hand it over on the tick of the landing.
            if (free && on.Has(Twist.DropRoll) && !wasGrounded && fall.Y < -RollFall && pressed != tick && tick - pressed <= RollTicks
                && MotorCollision.ProbeGround(position, now.groundProbeDistance, now, world, out _)) s.LastJumpPressTick = tick;

            if (free && on.Has(Twist.LegUp) && !wasGrounded && !s.OnWall && tick < t.LiftEnd && input.Jump.IsSet && t.Pose == TwistPose.None)
            {
                // instead of the air jump, which is still there afterwards
                t.LiftEnd = 0;
                s.Velocity.Y = MathF.Sqrt(2f * set.gravity * set.jumpHeight) * LiftUp;
                Leap(ref s, in set);
                s.DashEndTick = Math.Min(s.DashEndTick, tick);
                var held = input;
                held.Jump = default;
                motor = MotorSimulation.Step(ref s, ref position, in held, in now, tick, dt, world);
                motor.Jumped = true;
                ev |= TwistEvents.LiftedOff;
                return ev;
            }

            motor = MotorSimulation.Step(ref s, ref position, in input, in now, tick, dt, world);

            // ---- after it: what the tick's events are worth
            if (!free || s.Mode != MotorMode.Normal || motor.FellOutOfWorld) { if (t.Pose == TwistPose.Skimming) End(ref t, ref ev); return ev; }

            bool groundJump = motor.Jumped && !motor.AirJumped && !motor.WallJumped;
            if (groundJump && on.Has(Twist.DashJump) && dashing && s.DashEndTick - tick <= DashJumpTicks)
            {
                s.DashEndTick = tick;
                s.Velocity.X = s.DashDir.X * DashJumpSpeed; s.Velocity.Z = s.DashDir.Y * DashJumpSpeed;
                ev |= TwistEvents.DashJumped;
            }
            if (groundJump && motor.Landed && on.Has(Twist.DropRoll) && motor.LandingSpeed > RollFall && tick - pressed <= RollTicks)
                Roll(ref s, motor.LandingSpeed, fall, in input, ref ev);

            if (on.Has(Twist.WaterSkim) && scene.Waters != null) Skim(ref t, ref s, ref position, from, tick, dt, scene.Waters, groundJump, ref ev);
            if (s.Grounded || s.IsDashing(tick)) return ev;

            if (on.Has(Twist.RailRide) && s.Velocity.Y <= 0.5f) TakeRail(ref t, ref s, ref position, in set, tick, world, scene, ref ev);
            if (t.Pose == TwistPose.None && on.Has(Twist.LedgeClimb)) StartClimb(ref t, ref s, position, in input, in set, tick, dt, world, ref ev);
            return ev;
        }

        static void End(ref MoveTwistState t, ref TwistEvents ev)
        {
            ev |= t.Pose switch { TwistPose.Climbing => TwistEvents.ClimbEnded, TwistPose.OnRail => TwistEvents.RailLeft, TwistPose.Skimming => TwistEvents.SkimEnded, _ => TwistEvents.None };
            t.Pose = TwistPose.None;
        }

        static Vector3 Wish(in PlayerInput input, out float size)
        {
            Vector2 mv = input.Move;
            Vector3 w = Maths.Turn(input.Yaw, new Vector3(mv.X, 0f, mv.Y));
            float l = w.Length();
            size = Maths.Clamp01(l);
            return l > 0.001f ? w / l : Vector3.Zero;
        }

        static Vector3 Flat(in Vector3 v) => new(v.X, 0f, v.Z);

        /// <summary>The motor did not run this tick; keep what it would have kept of the input.</summary>
        static void Look(ref MotorState s, in PlayerInput input)
        {
            s.ViewYaw = input.Yaw; s.ViewPitch = input.Pitch;
            s.Shooter = input.IsHeld(Buttons.Shooter);
            s.Aiming = input.IsHeld(Buttons.Aim) || (input.IsHeld(Buttons.Fire) && !s.Shooter);
            s.Sprinting = false;
        }

        static void Face(ref MotorState s, in PlayerInput input, in Vector3 way)
        {
            if (s.Aiming || s.Shooter) s.FacingYaw = input.Yaw;
            else if (way.X * way.X + way.Z * way.Z > 1e-4f) s.FacingYaw = Maths.Repeat(MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, 360f);
        }

        /// <summary>Off the ground with the air jumps and dash of a fresh ground jump.</summary>
        static void Leap(ref MotorState s, in MotorSettings set)
        {
            s.Grounded = false; s.Jumping = true; s.JumpsUsed = 1; s.AirDashesLeft = set.airDashes;
            s.LastGroundedTick = s.LastJumpPressTick = int.MinValue / 2;
            s.HasPrevWall = s.HasJumpWall = false;
        }

        // =====================================================================
        // Ledges
        // =====================================================================

        static void StartClimb(ref MoveTwistState t, ref MotorState s, in Vector3 position, in PlayerInput input, in MotorSettings set, int tick, float dt, ISolids world, ref TwistEvents ev)
        {
            // Rising fast means a jump may still clear it by itself.
            if (s.Velocity.Y > ClimbMaxRise) return;
            Vector3 wish = Wish(in input, out float size);
            if (size < 0.5f) return;
            if (!MotorCollision.Cast(position, wish, ClimbReach, in set, world, out _, out var wall) || MathF.Abs(wall.Normal.Y) > 0.3f) return;
            Vector3 into = Maths.Unit(-Flat(wall.Normal));
            if (Vector3.Dot(wish, into) < 0.7f) return;

            // The top, looked for a little behind the face.
            Vector3 over = new(wall.Point.X + into.X * 0.12f, position.Y + ClimbHigh + 0.1f, wall.Point.Z + into.Z * 0.12f);
            if (!world.Ray(over, -Vector3.UnitY, ClimbHigh + 0.1f - ClimbLow, out var top) || top.Far < 0.02f || top.Normal.Y < set.MinWalkNormalY) return;
            float height = top.Point.Y - position.Y;
            if (height < ClimbLow || height > ClimbHigh) return;

            // Room to rise, to step over and to stand.
            float rise = height + set.skinWidth * 2f;
            if (MotorCollision.Cast(position, Vector3.UnitY, rise, in set, world, out _, out _)) return;
            float ahead = Vector3.Dot(wall.Point - position, into) + set.radius * 0.6f;
            if (MotorCollision.Cast(position + Vector3.UnitY * rise, into, ahead, in set, world, out _, out _)) return;

            t.Pose = TwistPose.Climbing;
            t.Kick = false;
            t.Goal = MotorSimulation.Quantize(position + Vector3.UnitY * rise + into * ahead);
            t.Speed = Flat(s.Velocity).Length();
            t.Until = tick + 1 + MotorSettings.Ticks(0.14f + 0.12f * height, dt);
            ev |= TwistEvents.ClimbStarted;
        }

        static bool Climb(ref MoveTwistState t, ref MotorState s, ref Vector3 position, in PlayerInput input, in MotorSettings set, int tick, float dt, ISolids world, Twist on, ref TwistEvents ev, out MotorEvents motor)
        {
            motor = default;
            if (input.Dash.IsSet || s.DashRequestTick == tick) return false; // a dash lets go
            Look(ref s, in input);
            if (input.Jump.IsSet && t.Until - tick <= KickTicks) t.Kick = true;

            // What is left of the way, evenly over the ticks left: up first, then over the edge.
            Vector3 to = t.Goal - position;
            float up = MathF.Max(0f, to.Y), over = Flat(to).Length();
            int left = Math.Max(1, t.Until - tick);
            float step = (up + over) / left, rise = MathF.Min(up, step), slide = MathF.Min(over, step - rise);
            Vector3 way = over > 1e-4f ? Flat(to) / over : Vector3.Zero, before = position;
            if (rise > 0f) { if (MotorCollision.Cast(position, Vector3.UnitY, rise, in set, world, out _, out _)) return false; position.Y += rise; }
            if (slide > 0f) { if (MotorCollision.Cast(position, way, slide, in set, world, out _, out _)) { position = before; return false; } position += way * slide; }
            s.Velocity = (position - before) / dt;
            s.Grounded = false;
            if (s.OnWall) { s.OnWall = false; motor.WallrunEnded = true; }
            Face(ref s, in input, way);
            position = MotorSimulation.Quantize(position);
            if (left > 1) return true;

            Vector3 wish = Wish(in input, out float size);
            if (size < 0.1f) wish = way;
            if (t.Kick && on.Has(Twist.LedgeKick))
            {
                Leap(ref s, in set);
                float speed = MathF.Max(t.Speed, KickSpeed);
                s.Velocity = new Vector3(wish.X * speed, MathF.Sqrt(2f * set.gravity * set.jumpHeight) * 0.75f, wish.Z * speed);
                motor.Jumped = true;
                ev |= TwistEvents.LedgeKicked;
            }
            else
            {
                float speed = MathF.Min(MathF.Max(t.Speed, set.runSpeed), set.sprintSpeed) * size;
                s.Velocity = wish * speed;
                s.Grounded = true; s.Jumping = false; s.JumpsUsed = 0; s.LastGroundedTick = tick; s.AirDashesLeft = set.airDashes;
                if (t.Kick) s.LastJumpPressTick = tick;
            }
            End(ref t, ref ev);
            return true;
        }

        // =====================================================================
        // Slopes, falls, wakes, blasts
        // =====================================================================

        static void Downhill(ref MoveTwistState t, ref MotorState s, ref MotorSettings now, in PlayerInput input, in Vector3 position, int tick, float dt, ISolids world)
        {
            bool carrying = tick < t.CarryEnd;
            if (!input.IsHeld(Buttons.Sprint) || s.Aiming) { t.CarryEnd = 0; return; }
            Vector3 flat = Flat(s.Velocity);
            float speed = flat.Length();
            // Only what is faster than a sprint needs carrying.
            if (speed < now.sprintSpeed * 0.8f) { t.CarryEnd = 0; return; }
            if (s.Grounded && !s.IsDashing(tick) && MotorCollision.ProbeGround(position, now.groundProbeDistance, in now, world, out Vector3 n))
            {
                Vector3 down = Flat(n); // points downhill, as long as the slope is steep
                if (down.LengthSquared() > SlopeLeast * SlopeLeast && Vector3.Dot(down, flat) > 0.4f * down.Length() * speed)
                {
                    if (speed < SlopeTop) flat += down * (now.gravity * n.Y * SlopeShare * dt);
                    s.Velocity.X = flat.X; s.Velocity.Z = flat.Z;
                    t.CarryEnd = tick + CarryTicks;
                    carrying = true;
                }
            }
            if (!carrying) return;
            // Friction comes back as the carrying runs out, and a hop is not cut down to running speed.
            float gone = 1f - Maths.Clamp01((t.CarryEnd - tick) / (float)CarryTicks);
            now.friction *= Maths.Mix(SlopeFriction, 1f, gone * gone);
            now.bunnyhopCap = false;
        }

        static void Roll(ref MotorState s, float landing, in Vector3 fall, in PlayerInput input, ref TwistEvents ev)
        {
            Vector3 way = Wish(in input, out float size);
            if (size < 0.1f) way = Maths.Unit(Flat(fall));
            if (way == Vector3.Zero) return;
            float speed = Flat(s.Velocity).Length();
            float after = MathF.Min(MathF.Max(speed, RollTop), speed + MathF.Min(RollMost, (landing - RollFall) * RollShare));
            s.Velocity.X = way.X * after; s.Velocity.Z = way.Z * after;
            ev |= TwistEvents.Rolled;
        }

        /// <summary>
        /// Is the first runner in the second one's wake? The server asks for neighbours it already knows, a few times a second, and
        /// then sets <see cref="MoveTwistState.WakeEnd"/> to <see cref="WakeTicks"/> from now.
        /// </summary>
        public static bool InWake(in Vector3 mine, in Vector3 velocity, in Vector3 theirs, in Vector3 theirVelocity)
        {
            Vector3 to = theirs - mine;
            float distance = to.LengthSquared();
            if (distance < WakeNear * WakeNear || distance > WakeFar * WakeFar || MathF.Abs(to.Y) > 2f) return false;
            Vector3 way = Flat(velocity), their = Flat(theirVelocity);
            float speed = way.Length(), theirSpeed = their.Length();
            if (speed < 6f || theirSpeed < 6f || Vector3.Dot(way, their) < 0.85f * speed * theirSpeed) return false;
            way /= speed;
            to.Y = 0f;
            float ahead = Vector3.Dot(to, way);
            return ahead > 0f && (to - way * ahead).LengthSquared() < WakeWidth * WakeWidth;
        }

        /// <summary>Is somebody in the air right above a friend who stands? Two in the air could climb each other to the sky, so one of them has to stand.</summary>
        public static bool OverShoulders(in Vector3 mine, bool grounded, in Vector3 theirs, bool theyStand)
        {
            Vector3 to = mine - theirs;
            return !grounded && theyStand && to.Y > 0.3f && to.Y < LiftBelow && to.X * to.X + to.Z * to.Z < LiftAside * LiftAside;
        }

        /// <summary>
        /// A blast throws somebody: away from it, always a little upwards, on top of the speed they have, so a run or a jump into it
        /// goes further. <paramref name="speed"/> is the throw right beside it.
        /// </summary>
        public static bool Blast(ref MotorState s, in MotorSettings set, in Vector3 position, in Vector3 blast, float radius, float speed, int tick)
        {
            if (s.IsPinned(tick) || radius <= 0f) return false;
            Vector3 to = position + Vector3.UnitY * (set.height * 0.5f) - blast;
            float far = to.Length();
            if (far >= radius) return false;
            Vector3 way = Maths.Unit(to, Vector3.UnitY);
            way = Maths.Unit(new Vector3(way.X, MathF.Max(way.Y, 0.6f), way.Z));
            s.Velocity += way * (speed * (1f - 0.5f * far / radius));
            s.Velocity.Y = MathF.Min(s.Velocity.Y, speed);
            Leap(ref s, in set);
            s.DashEndTick = Math.Min(s.DashEndTick, tick);
            return true;
        }

        /// <summary>Thrown up off somebody's head (<see cref="FightResult.Bounce"/>), or freed by a kill (<see cref="FightResult.FreshLegs"/>).</summary>
        public static void Reward(ref MotorState s, in MotorSettings set, in FightResult r, int tick)
        {
            if (r.Bounce && !s.Grounded && s.Mode == MotorMode.Normal && !s.IsPinned(tick))
            {
                s.Velocity.Y = MathF.Sqrt(2f * set.gravity * set.jumpHeight) * 1.1f;
                Leap(ref s, in set);
                s.DashEndTick = Math.Min(s.DashEndTick, tick);
            }
            if (r.FreshLegs)
            {
                s.DashCooldownEndTick = Math.Min(s.DashCooldownEndTick, tick);
                s.AirDashesLeft = Math.Max(s.AirDashesLeft, set.airDashes);
                if (!s.Grounded) s.JumpsUsed = Math.Max(1, s.JumpsUsed - 1);
            }
        }

        // =====================================================================
        // Water
        // =====================================================================

        static void Skim(ref MoveTwistState t, ref MotorState s, ref Vector3 position, in Vector3 from, int tick, float dt, IWaters waters, bool jumped, ref TwistEvents ev)
        {
            bool skimming = t.Pose == TwistPose.Skimming;
            Vector3 flat = Flat(s.Velocity);
            float speed = flat.Length();
            if (s.Grounded || !waters.Top(position.X, position.Z, out float top)) { if (skimming) End(ref t, ref ev); return; }
            if (skimming && jumped)
            {
                // Off the water: it takes a little each time, so nobody hops across a lake for ever.
                float k = MathF.Max(0f, speed - SkimJumpCost) / MathF.Max(speed, 0.01f);
                s.Velocity.X *= k; s.Velocity.Z *= k;
                End(ref t, ref ev);
                return;
            }
            if (position.Y >= top || s.Velocity.Y > 0f) { if (skimming && position.Y > top + 0.05f) End(ref t, ref ev); return; }
            // Only from above, and not out of a long fall.
            if (from.Y < top - 0.02f || speed < (skimming ? SkimEnd : SkimStart) || s.Velocity.Y < -SkimMaxFall) { if (skimming) End(ref t, ref ev); return; }

            float hard = -s.Velocity.Y - SkimSoftFall;
            if (hard > 0f) { float k = MathF.Max(0f, speed - hard * SkimFallCost) / speed; s.Velocity.X *= k; s.Velocity.Z *= k; speed *= k; }
            position.Y = MotorSimulation.Quantize(new Vector3(0f, top, 0f)).Y;
            if (!s.IsDashing(tick)) speed = MathF.Max(0f, speed - SkimDrag * dt) / speed; else speed = 1f;
            s.Velocity = new Vector3(s.Velocity.X * speed, 0f, s.Velocity.Z * speed);
            // Good for a jump as the ground is.
            s.LastGroundedTick = tick; s.Jumping = false; s.JumpsUsed = 0;
            if (skimming) return;
            t.Pose = TwistPose.Skimming;
            ev |= TwistEvents.SkimStarted;
        }

        // =====================================================================
        // Rails
        // =====================================================================

        static void TakeRail(ref MoveTwistState t, ref MotorState s, ref Vector3 position, in MotorSettings set, int tick, ISolids world, MoveScene scene, ref TwistEvents ev)
        {
            if (!scene.Near(position, out int rail, out float along) || (rail == t.Rail && tick < t.Until)) return;
            scene.At(rail, along, out var place, out var way);
            float speed = Vector3.Dot(s.Velocity, way);
            if (MathF.Abs(speed) < RailNeeds) return;
            float length = scene.Length(rail);
            if (speed > 0f ? length - along < 0.5f : along < 0.5f) return;
            Vector3 to = place + Vector3.UnitY * set.skinWidth * 2f - position;
            float far = to.Length();
            if (far > 1e-3f && MotorCollision.Cast(position, to / far, far, in set, world, out _, out _)) return;
            if (t.Pose != TwistPose.None) End(ref t, ref ev);
            position = MotorSimulation.Quantize(position + to);
            t.Pose = TwistPose.OnRail;
            t.Rail = (ushort)rail;
            t.Goal = new Vector3(along, 0f, 0f);
            // All the speed goes along the rail, whatever the angle it was taken at.
            float brought = Flat(s.Velocity).Length();
            t.Speed = Maths.Clamp(MathF.Max(brought, RailLeast), RailLeast, RailTop) * Maths.Sign(speed);
            s.OnWall = false;
            ev |= TwistEvents.RailTaken;
        }

        static bool Ride(ref MoveTwistState t, ref MotorState s, ref Vector3 position, in PlayerInput input, in MotorSettings set, int tick, float dt, ISolids world, MoveScene scene, ref TwistEvents ev, out MotorEvents motor)
        {
            motor = default;
            scene.At(t.Rail, t.Goal.X, out _, out var way);
            Vector3 travel = way * Maths.Sign(t.Speed);
            Vector3 velocity = way * t.Speed;
            void Off(ref MoveTwistState t, ref MotorState s, ref TwistEvents ev, in MotorSettings set)
            {
                Leap(ref s, in set);
                t.Until = tick + RailRestTicks;
                End(ref t, ref ev);
            }
            if (input.Dash.IsSet || s.DashRequestTick == tick) { s.Velocity = velocity; Off(ref t, ref s, ref ev, in set); return false; }
            if (input.Jump.IsSet)
            {
                Look(ref s, in input);
                Vector3 wish = Wish(in input, out float size);
                s.Velocity = velocity + wish * (2.5f * size);
                s.Velocity.Y = MathF.Max(0f, velocity.Y) + RailJump;
                Off(ref t, ref s, ref ev, in set);
                motor.Jumped = true;
                // The jump itself moves you from this tick on.
                Vector3 leap = s.Velocity;
                MotorCollision.TryPlayerMove(ref position, ref leap, dt, in set, world);
                s.Velocity = leap;
                position = MotorSimulation.Quantize(position);
                return true;
            }
            Look(ref s, in input);
            // Down gives speed, up takes it, but nobody stops on a rail; looking and leaning ahead does the rest.
            float speed = Maths.Clamp(MathF.Abs(t.Speed) - travel.Y * set.gravity * 0.6f * dt, RailLeast, RailTop);
            t.Speed = speed * Maths.Sign(t.Speed);
            t.Goal.X += t.Speed * dt;
            bool done = t.Goal.X <= 0f || t.Goal.X >= scene.Length(t.Rail);
            scene.At(t.Rail, Maths.Clamp(t.Goal.X, 0f, scene.Length(t.Rail)), out var place, out way);
            Vector3 to = place + Vector3.UnitY * set.skinWidth * 2f - position;
            float far = to.Length();
            if (far > 1e-4f && MotorCollision.Cast(position, to / far, far, in set, world, out float allowed, out var hit) && Vector3.Dot(hit.Normal, travel) < -0.3f)
            {
                // Something stands on the rail.
                s.Velocity = Vector3.Zero;
                Off(ref t, ref s, ref ev, in set);
                return false;
            }
            position = MotorSimulation.Quantize(position + to);
            s.Velocity = way * t.Speed;
            s.Grounded = false; s.Jumping = false; s.JumpsUsed = 0; s.LastGroundedTick = int.MinValue / 2;
            Face(ref s, in input, s.Velocity);
            if (done) Off(ref t, ref s, ref ev, in set);
            return true;
        }
    }
}
