using System;
using Sapien.Net;
using System.Numerics;

namespace Sapien.Player
{
    /// <summary>
    /// One deterministic tick of GoldSrc / CS 1.6 movement (PM_Friction with edge friction,
    /// PM_Accelerate, PM_AirAccelerate, PM_PreventMegaBunnyJumping, optional CS jump stamina) plus
    /// coyote time, jump buffering, dash, Rooted, multi-jump, autohop and wallrunning.
    ///
    /// It is a pure function of (state, position, input, settings, tick, world geometry): the
    /// server runs it once per tick, the owning client runs it to predict, and Netcode replays it
    /// after every snapshot. All timers are end ticks. No allocations.
    ///
    /// Why it feels like old Source:
    ///  * Ground: friction with a stop-speed floor (doubled at ledges), then linear acceleration
    ///    toward the wish velocity (sv_friction / sv_stopspeed / sv_edgefriction / sv_accelerate).
    ///  * Air: the speed cap applies only to the component along the wish direction, clamped to
    ///    30 units (0.76 m/s). Strafing while turning the camera gains speed: air strafing.
    ///  * No friction on the tick you jump, so well-timed hops keep momentum (bunnyhopping),
    ///    with the CS 1.6 speed cap applied inside the jump, before that tick's air accelerate.
    ///  * Collision is Source's own hull movement (<see cref="MotorCollision"/>).
    ///
    /// Additions on top of Source (each switchable in <see cref="MotorSettings"/>):
    ///  * Multi-jump: up to maxJumps per airtime. Air jumps set vertical speed, keep planar speed.
    ///  * Autohop: with the toggle on, holding jump re-jumps on the first grounded tick.
    ///  * Wallrun: touch a wall in the air with speed and you run along it with no speed loss,
    ///    then slide off after the grip time unless you look at and/or push into the wall. A wall
    ///    jump is free, and each new wall refunds one used jump.
    ///  * Skill modes (set by abilities through PlayerMotor's Sim hooks, so they are predicted):
    ///    grapple (reeled toward an anchor, strafing steers the swing), zipline (ride a rope, jump
    ///    off), perch (hang still). Crowd control from the server: slow and pin.
    /// </summary>
    public static class MotorSimulation
    {
        /// <summary>
        /// Ziplines in the world (placed by the Zipline skill). Read inside the step to hook riders on.
        /// Set by the placed-object registry; null = none. Ropes are static once placed, so the server
        /// and a predicting client see the same lines (apart from the tick a rope appears).
        /// Each thread has its own: set it before stepping, a server and a player may live in one program.
        /// </summary>
        [System.ThreadStatic] public static IZiplineSet Ziplines;

        /// <summary>
        /// Advance one tick. <paramref name="position"/> is the feet; on return it is quantized to
        /// the 1 mm grid Netcode replicates positions on, so the server's snapshot and the client's
        /// prediction start the next tick from bit-identical values.
        /// </summary>
        public static MotorEvents Step(ref MotorState s, ref Vector3 position, in PlayerInput input, in MotorSettings set,
            int tick, float dt, ISolids world)
        {
            var ev = default(MotorEvents);
            bool rooted = s.IsRooted(tick);

            // ---------------- input → world direction ----------------
            Vector2 mv = rooted ? Vector2.Zero : input.Move;
            Vector3 wish = Maths.Turn(input.Yaw, new Vector3(mv.X, 0f, mv.Y));
            float wishMag = Maths.Clamp01(wish.Length());
            Vector3 wishDir = wishMag > 0.001f ? wish / wish.Length() : Vector3.Zero;

            s.ViewYaw = input.Yaw;
            s.ViewPitch = input.Pitch;
            s.Shooter = input.IsHeld(Buttons.Shooter);
            bool firing = input.IsHeld(Buttons.Fire);
            s.Aiming = input.IsHeld(Buttons.Aim) || (firing && !s.Shooter);
            bool pressed = input.Jump.IsSet && !rooted;
            if (pressed) s.LastJumpPressTick = tick;

            // ---------------- skill modes and crowd control ----------------
            if (s.IsPinned(tick) || s.Mode != MotorMode.Normal)
            {
                if (StepSpecialMode(ref s, ref position, in input, in set, tick, dt, world, ref pressed, wishDir, wishMag, ref ev))
                    return ev;
                rooted |= s.IsPinned(tick);
            }
            float slow = s.SpeedScale(tick);

            Vector3 planar = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
            float vertical = s.Velocity.Y;

            // ---------------- unstick, then ground probe ----------------
            MotorCollision.Depenetrate(ref position, set, world);
            bool wasGrounded = s.Grounded;
            float prevVertical = vertical;
            s.Grounded = MotorCollision.ProbeGround(position, set.groundProbeDistance, set, world, out _)
                         && !(s.Jumping && vertical > 0f);
            if (s.Grounded)
            {
                s.LastGroundedTick = tick;
                s.Jumping = false;
                s.AirDashesLeft = set.airDashes;
                s.JumpsUsed = 0;
                s.HasPrevWall = false;
                s.HasJumpWall = false;
                if (s.OnWall) EndWallrun(ref s, tick, ref ev);
                if (vertical < 0f) vertical = 0f;
                if (!wasGrounded)
                {
                    ev.Landed = true;
                    ev.LandingSpeed = MathF.Max(0f, -prevVertical);
                }
            }
            else if (s.Mode == MotorMode.Normal && tick >= s.ZipBlockedUntil && Ziplines != null && TryHookZipline(ref s, position, set, tick, ref ev))
            {
                StepSpecialMode(ref s, ref position, in input, in set, tick, dt, world, ref pressed, wishDir, wishMag, ref ev);
                return ev;
            }

            // ---------------- target speed ----------------
            bool rides = s.Mode is MotorMode.Ride or MotorMode.Beast, glides = s.Mode == MotorMode.Glide && !s.Grounded;
            float mount = s.Mode == MotorMode.Beast ? s.AnchorB.Y : RideSpeed;
            Vector3 facing = Maths.Turn(s.FacingYaw, Vector3.UnitZ);
            bool forwardish = Vector3.Dot(wishDir, facing) > 0.3f || !s.Aiming;
            s.Sprinting = input.IsHeld(Buttons.Sprint) && !s.Aiming && wishMag > 0.1f && forwardish
                && !(s.Shooter && (firing || Vector3.Dot(wishDir, Maths.Turn(input.Yaw, Vector3.UnitZ)) < 0.3f)); // shots stop a sprint, and nobody sprints backwards
            float speed = s.Aiming ? set.aimSpeed : (s.Sprinting ? set.sprintSpeed : set.runSpeed);
            if (rides) speed = s.Sprinting ? mount * 1.15f : mount;     // aiming does not hold the beast back
            if (s.Aiming && Vector3.Dot(wishDir, Maths.Turn(input.Yaw, Vector3.UnitZ)) < -0.2f)
                speed *= set.backpedalMultiplier;
            speed *= slow;
            float wishSpeed = speed * wishMag;
            // In the air GoldSrc's wish speed is the weapon's maxspeed: sprint does not exist there,
            // so it must not sharpen air strafes.
            float airWishSpeed = (s.Aiming ? set.aimSpeed : set.runSpeed) * wishMag * slow;

            // ---------------- which jump, if any ----------------
            // Decided before moving: like GoldSrc, the tick you jump skips ground friction, which
            // is what lets momentum carry through hops.
            float bufferTime = planar.Length() > set.runSpeed ? set.bhopBufferTime : set.jumpBufferTime;
            bool buffered = tick - s.LastJumpPressTick < MotorSettings.Ticks(bufferTime, dt) + 1;
            bool coyote = tick - s.LastGroundedTick < MotorSettings.Ticks(set.coyoteTime, dt) + 1;
            bool holdHop = set.autoHop && input.IsHeld(Buttons.AutoHop) && input.IsHeld(Buttons.Jump) && !rooted;
            bool groundJump = (buffered || holdHop) && coyote && !s.Jumping && !rooted;
            bool nearWall = s.OnWall || tick - s.LastOnWallTick < MotorSettings.Ticks(set.wallCoyoteTime, dt) + 1;
            bool onFoot = !rides && !glides; // beasts and crows do not run along walls
            bool wallJump = !groundJump && buffered && !s.Grounded && nearWall && set.wallrun && !rooted && onFoot;
            // Air jumps need a fresh press: never buffered, never held.
            int usedSoFar = Math.Max(s.JumpsUsed, 1); // walking off a ledge forfeits the ground jump
            bool airJump = !groundJump && !wallJump && pressed && !s.Grounded && !coyote && usedSoFar < set.maxJumps;

            // ---------------- dash ----------------
            bool dashRequested = s.DashRequestTick == tick; // a Dash skill (combos) asks for the motor's dash
            if ((input.Dash.IsSet || dashRequested) && !rooted && (tick >= s.DashCooldownEndTick || dashRequested)
                && (s.Grounded || s.AirDashesLeft > 0 || dashRequested))
            {
                if (!s.Grounded && s.AirDashesLeft > 0) s.AirDashesLeft--;
                Vector3 d = wishMag > 0.1f ? wishDir : facing;
                s.DashDir = new Vector2(d.X, d.Z);
                s.DashEndTick = tick + MotorSettings.Ticks(set.dashDuration, dt);
                s.DashCooldownEndTick = tick + MotorSettings.Ticks(set.dashCooldown, dt);
                if (vertical < 0f) vertical = 0f;
                ev.Dashed = true;
            }
            bool dashing = s.IsDashing(tick);
            Vector3 dashDir = new Vector3(s.DashDir.X, 0f, s.DashDir.Y);

            // ---------------- wallrun: keep, find or lose the wall ----------------
            if (s.OnWall && (dashing || rooted || !set.wallrun || !onFoot)) EndWallrun(ref s, tick, ref ev);
            if (set.wallrun && onFoot && !s.Grounded && !dashing && !rooted && !groundJump && !wallJump)
                UpdateWallrun(ref s, ref planar, ref vertical, position, wishDir, wishMag, set, tick, dt, world, ref ev);
            Vector3 wallN = new Vector3(s.WallNormal.X, 0f, s.WallNormal.Y);

            // ---------------- jumps (impulses before this tick's acceleration, as in PM_Jump) ----------------
            float jumpVelocity = MathF.Sqrt(2f * set.gravity * set.jumpHeight * (rides ? RideJump : 1f)), pace = rides ? MathF.Max(mount, set.runSpeed) : set.runSpeed;
            if (groundJump)
            {
                if (set.bunnyhopCap)
                {
                    // PM_PreventMegaBunnyJumping
                    float max = pace * set.bunnyhopMaxSpeedRatio;
                    float spd = planar.Length();
                    if (spd > max) planar *= pace * set.bunnyhopResetSpeedRatio / spd;
                }
                vertical = jumpVelocity * StaminaScale(s, set, tick, dt);
                if (set.csJumpStamina) s.StaminaEndTick = tick + MotorSettings.Ticks(set.jumpStaminaTime, dt);
                s.JumpsUsed = 1;
                ev.Jumped = true;
            }
            else if (wallJump)
            {
                planar += wallN * set.wallJumpPush;
                vertical = MathF.Max(vertical, MathF.Sqrt(2f * set.gravity * set.wallJumpHeight));
                s.HasJumpWall = true;
                s.JumpWallNormal = s.WallNormal;
                s.JumpWallD = s.WallD;
                if (s.OnWall) EndWallrun(ref s, tick, ref ev);
                s.LastOnWallTick = int.MinValue / 2; // the wall coyote window is spent
                ev.WallJumped = true;
                ev.Jumped = true;
            }
            else if (airJump)
            {
                s.JumpsUsed = usedSoFar + 1;
                vertical = MathF.Max(vertical, MathF.Sqrt(2f * set.gravity * set.airJumpHeight));
                float spd = planar.Length();
                if (set.airJumpRedirect > 0f && wishMag > 0.1f && spd > 0.01f)
                {
                    Vector3 dir = Maths.Mix(planar / spd, wishDir, set.airJumpRedirect);
                    float len = dir.Length();
                    if (len > 1e-3f) planar = dir * (spd / len);
                }
                ev.AirJumped = true;
                ev.Jumped = true;
            }
            if (groundJump || wallJump || airJump)
            {
                s.Jumping = true;
                s.Grounded = false;
                s.LastJumpPressTick = int.MinValue / 2;
                s.LastGroundedTick = int.MinValue / 2;
            }

            // ---------------- slide ----------------
            if (s.SlideWaits && s.Grounded && !rooted && !dashing)
            {
                // A burst the way you are going; whoever is faster already keeps their speed.
                float going = planar.Length();
                Vector3 dir = wishMag > 0.1f ? wishDir : going > 0.5f ? planar / going : facing;
                planar = dir * MathF.Max(going, Or(set.slideSpeed, 10.5f) * slow);
                s.SlideWaits = false;
            }
            else if (s.IsSliding(tick) && (dashing || rooted || !s.Grounded)) s.SlideEndTick = tick; // a jump or a ledge ends it, the speed stays
            if (tick >= s.SlideEndTick) s.SlideWaits = false;

            // ---------------- horizontal velocity ----------------
            if (dashing)
            {
                planar = dashDir * set.dashSpeed;
                if (tick == s.DashEndTick - 1)
                {
                    // last dash tick: carry momentum out of the dash into a run/sprint
                    float exit = MathF.Max(wishSpeed, set.runSpeed);
                    planar = (wishMag > 0.1f ? wishDir : dashDir) * exit;
                }
            }
            else if (s.Grounded)
            {
                if (set.csJumpStamina && tick < s.StaminaEndTick)
                {
                    // CS 1.6 PM_WalkMove scales velocity by the stamina ratio every frame at ~100 fps.
                    planar *= MathF.Pow(StaminaScale(s, set, tick, dt), dt * 100f);
                }
                if (s.IsSliding(tick))
                {
                    ApplyFriction(ref planar, position, set, dt, world, Or(set.slideFriction, 0.12f));
                    AirAccelerate(ref planar, wishDir, airWishSpeed, set, dt); // steer as in the air
                }
                else
                {
                    ApplyFriction(ref planar, position, set, dt, world);
                    Accelerate(ref planar, wishDir, wishSpeed, set.groundAccelerate, dt);
                }
            }
            else if (s.OnWall)
            {
                // Air strafing along the wall: the keys' component into/out of the wall is dropped.
                Vector3 along = wishDir - wallN * Vector3.Dot(wishDir, wallN);
                float alongLen = along.Length();
                if (alongLen > 1e-3f) AirAccelerate(ref planar, along / alongLen, airWishSpeed * alongLen, set, dt);
            }
            else if (glides)
            {
                // the way one looks: down for speed, up to slow down, the keys lean it to a side
                float dive = MathF.Sin(Maths.Clamp(input.Pitch, -50f, 60f) * Maths.ToRadians);
                Vector3 way = Maths.Unit(Maths.Turn(input.Yaw, new Vector3(mv.X * 0.5f, 0f, 1f)));
                float goal = (GlideSpeed + dive * (dive > 0f ? 9f : 6f)) * slow;
                Vector3 to = way * MathF.Max(goal, planar.Length() - 4f * dt);        // speed brought along is lost slowly
                planar += Maths.Unit(to - planar) * MathF.Min((to - planar).Length(), 26f * dt);
            }
            else
            {
                AirAccelerate(ref planar, wishDir, airWishSpeed, set, dt);
            }

            // ---------------- gravity ----------------
            // Gravity is applied half before the move and half after (GoldSrc PM_AddCorrectGravity /
            // PM_FixupGravityVelocity): the move then uses the tick's average vertical speed, so the
            // arc is the exact parabola and a jump peaks at jumpHeight instead of v·dt/2 short.
            // On a wall, UpdateWallrun already set this tick's vertical speed.
            float halfGravityStep = 0f;
            if (s.Grounded)
            {
                vertical = 0f;
            }
            else if (!dashing && !s.OnWall)
            {
                float g = set.gravity;
                if (vertical < 0f) g *= set.fallGravityMultiplier;
                else if (!input.IsHeld(Buttons.Jump)) g *= set.jumpCutGravityMultiplier;
                if (glides)
                {
                    float sink = GlideSink + 9f * MathF.Max(0f, MathF.Sin(Maths.Clamp(input.Pitch - 5f, 0f, 60f) * Maths.ToRadians));
                    // never faster than the wings let him fall, and a fall is caught within a moment
                    if (vertical <= -sink) { g = 0f; vertical = MathF.Min(-sink, vertical + 30f * dt); }
                    else g = MathF.Min(set.gravity, (vertical + sink) / dt);
                }
                halfGravityStep = 0.5f * g * dt;
                vertical = MathF.Max(vertical - halfGravityStep, -set.maxFallSpeed);
            }

            // ---------------- move ----------------
            if (s.Grounded)
            {
                Vector3 v = planar;
                MotorCollision.WalkMove(ref position, ref v, dt, set, world);
                planar = new Vector3(v.X, 0f, v.Z);
            }
            else
            {
                // On a wall, press gently into it so contact never flickers; the press is removed after.
                Vector3 stick = s.OnWall ? -wallN * set.wallrunStick : Vector3.Zero;
                Vector3 v = planar + stick + Vector3.UnitY * vertical;
                var blocked = MotorCollision.TryPlayerMove(ref position, ref v, dt, set, world);
                planar = new Vector3(v.X, 0f, v.Z);
                if (s.OnWall)
                {
                    float into = Vector3.Dot(planar, wallN);
                    if (into < 0f) planar -= wallN * into;
                }
                vertical = v.Y;
                if ((blocked & MotorCollision.Blocked.Ceiling) != 0 && vertical > 0f) vertical = 0f;
                vertical = MathF.Max(vertical - halfGravityStep, -set.maxFallSpeed);
                // Hitting a wall mid-dash ends nothing: the dash keeps its direction, clipped by the wall.
            }

            // ---------------- rotation ----------------
            float target = s.FacingYaw;
            float sharp;
            if (s.Aiming || s.Shooter)
            {
                target = input.Yaw;
                sharp = set.aimTurnSharpness;
            }
            else
            {
                // In the air (and on walls) the body follows the velocity, not the keys, so strafing
                // looks like a smooth curve rather than side-stepping.
                Vector3 face;
                if (dashing) face = dashDir;
                else if (!s.Grounded && planar.LengthSquared() > 1f) face = planar;
                else face = wishMag > 0.1f ? wishDir : Vector3.Zero;
                if (face.LengthSquared() > 0.01f) target = MathF.Atan2(face.X, face.Z) * Maths.ToDegrees;
                sharp = s.Grounded ? set.turnSharpness : set.turnSharpness * 0.5f;
            }
            s.FacingYaw = Maths.Repeat(Maths.LerpAngle(s.FacingYaw, target, 1f - MathF.Exp(-sharp * dt)), 360f);

            s.Velocity = new Vector3(planar.X, vertical, planar.Z);
            position = Quantize(position);
            if (position.Y < set.respawnBelowY) ev.FellOutOfWorld = true;
            return ev;
        }

        // =====================================================================
        // Skill modes and crowd control
        // =====================================================================

        /// <summary>Metres a second in the saddle, jumps that much higher; how fast crows carry and how fast they let one sink; how fast a bone stair rises.</summary>
        public const float RideSpeed = 13f, RideJump = 1.7f, GlideSpeed = 13f, GlideSink = 1.4f, RiseSpeed = 11f;

        static float Or(float v, float fallback) => v > 0f ? v : fallback;

        static void EndMode(ref MotorState s, ref MotorEvents ev)
        {
            if (s.Mode == MotorMode.Normal) return;
            s.Mode = MotorMode.Normal;
            ev.ModeEnded = true;
        }

        /// <summary>
        /// One tick of a skill mode or of being pinned. Returns true when it handled the whole tick;
        /// false when the mode ended and normal movement should run (a jump that ended it may then
        /// count as an air jump, which is how "jump off" feels).
        /// </summary>
        static bool StepSpecialMode(ref MotorState s, ref Vector3 position, in PlayerInput input, in MotorSettings set,
            int tick, float dt, ISolids world, ref bool pressed, in Vector3 wishDir, float wishMag, ref MotorEvents ev)
        {
            Vector3 v = s.Velocity;
            if (s.IsPinned(tick))
            {
                // Nailed in place: nothing moves you, nothing you press moves you.
                if (s.Mode != MotorMode.Normal) EndMode(ref s, ref ev);
                s.Velocity = Vector3.Zero;
                s.FacingYaw = input.Yaw;
                position = Quantize(position);
                return true;
            }

            // Dash breaks any skill mode: end it and let the normal path run the dash this same tick.
            bool dashBreak = input.Dash.IsSet || s.DashRequestTick == tick;

            switch (s.Mode)
            {
                case MotorMode.Hang:
                {
                    if (dashBreak)
                    {
                        EndMode(ref s, ref ev); // no drop-jump: the dash carries you off the perch
                        s.Grounded = false;
                        return false;
                    }
                    if (tick >= s.ModeEndTick || pressed)
                    {
                        EndMode(ref s, ref ev);
                        s.Velocity = new Vector3(0f, Or(set.perchDropJump, 3f), 0f);
                        s.Grounded = false;
                        return false;
                    }
                    position = Quantize(s.AnchorA);
                    s.Velocity = Vector3.Zero;
                    s.Grounded = false;
                    s.Jumping = false;
                    s.JumpsUsed = 1;
                    s.FacingYaw = input.Yaw; // free to aim all around
                    return true;
                }

                case MotorMode.Ride:
                case MotorMode.Beast:
                    if (tick >= s.ModeEndTick) EndMode(ref s, ref ev);
                    return false;

                case MotorMode.Glide:
                    // a jump lets go of them, and the ground does; a dash does not
                    if (tick >= s.ModeEndTick || pressed || s.Grounded) EndMode(ref s, ref ev);
                    return false;

                case MotorMode.Rise:
                {
                    if (dashBreak || pressed || tick >= s.ModeEndTick)
                    {
                        EndMode(ref s, ref ev);
                        s.Velocity = new Vector3(0f, RiseSpeed * 0.8f, 0f);
                        s.JumpsUsed = 1;
                        return false;
                    }
                    position.Y = MathF.Min(position.Y + RiseSpeed * dt, s.AnchorA.Y);
                    if (position.Y >= s.AnchorA.Y) s.Mode = MotorMode.Hang;
                    s.Velocity = Vector3.Zero;
                    s.Grounded = false;
                    s.JumpsUsed = 1;
                    s.FacingYaw = input.Yaw;
                    position = Quantize(position);
                    return true;
                }

                case MotorMode.Grapple:
                {
                    Vector3 center = position + Vector3.UnitY * (set.height * 0.5f);
                    Vector3 to = (Vector3)s.AnchorA - center;
                    float dist = to.Length();
                    if (dashBreak)
                    {
                        EndMode(ref s, ref ev);
                        s.JumpsUsed = Math.Max(s.JumpsUsed, 1);
                        return false;
                    }
                    if (tick >= s.ModeEndTick || dist < Or(set.grappleReleaseDistance, 1.6f) || pressed)
                    {
                        if (pressed)
                        {
                            v.Y = MathF.Max(v.Y, 0f) + Or(set.grappleJumpBoost, 6f);
                            s.Velocity = v;
                            pressed = false; // the jump is spent on letting go
                            s.LastJumpPressTick = int.MinValue / 2;
                        }
                        EndMode(ref s, ref ev);
                        s.JumpsUsed = Math.Max(s.JumpsUsed, 1);
                        return false;
                    }
                    Vector3 dir = to / dist;
                    v += dir * (Or(set.grapplePull, 38f) * dt);
                    // Strafing steers: a strong air acceleration toward the keys, so you swing and curve.
                    Vector3 planar = new Vector3(v.X, 0f, v.Z);
                    Accelerate(ref planar, wishDir, set.runSpeed * wishMag, Or(set.airAccelerate, 10f) * 0.6f, dt);
                    v = new Vector3(planar.X, v.Y, planar.Z);
                    v.Y -= set.gravity * Or(set.grappleGravityScale, 0.35f) * dt;
                    float max = Or(set.grappleMaxSpeed, 30f);
                    if (v.LengthSquared() > max * max) v = Maths.Unit(v) * max;
                    MotorCollision.TryPlayerMove(ref position, ref v, dt, set, world);
                    s.Velocity = v;
                    s.Grounded = false;
                    s.Jumping = true;
                    Vector3 face = new Vector3(v.X, 0f, v.Z);
                    if (face.LengthSquared() > 1f) s.FacingYaw = MathF.Atan2(face.X, face.Z) * Maths.ToDegrees;
                    position = Quantize(position);
                    return true;
                }

                case MotorMode.Zip:
                {
                    Vector3 a = s.AnchorA, b = s.AnchorB;
                    Vector3 line = b - a;
                    float len = line.Length();
                    if (len < 0.5f) { EndMode(ref s, ref ev); return false; }
                    Vector3 axis = line / len;
                    Vector3 travel = axis * (s.ZipSign >= 0f ? 1f : -1f);
                    float along = Vector3.Dot(v, travel);
                    float target = Or(set.zipSpeed, 15f) + MathF.Max(0f, -travel.Y) * 10f;
                    along = Maths.MoveTowards(MathF.Max(along, 0f), target, 25f * dt);
                    Vector3 hands = position + Vector3.UnitY * Or(set.zipHangHeight, 2.15f);
                    float t = Maths.Clamp(Vector3.Dot(hands - a, axis), 0f, len) + along * dt * (s.ZipSign >= 0f ? 1f : -1f);
                    if (dashBreak)
                    {
                        s.Velocity = travel * along;
                        s.ZipBlockedUntil = tick + 30;
                        EndMode(ref s, ref ev);
                        return false;
                    }
                    if (pressed || t <= 0.05f || t >= len - 0.05f)
                    {
                        s.Velocity = travel * along;
                        s.ZipBlockedUntil = tick + 30;
                        EndMode(ref s, ref ev);
                        return false; // a jump that ended it becomes an air jump: jump off the rope
                    }
                    Vector3 goal = a + axis * t - Vector3.UnitY * Or(set.zipHangHeight, 2.15f);
                    Vector3 step = (goal - position) / dt;
                    Vector3 moved = step;
                    Vector3 before = position;
                    MotorCollision.TryPlayerMove(ref position, ref moved, dt, set, world);
                    if ((position - before).LengthSquared() < (goal - before).LengthSquared() * 0.25f)
                    {
                        // Something solid is in the way: let go.
                        s.Velocity = travel * along * 0.5f;
                        s.ZipBlockedUntil = tick + 30;
                        EndMode(ref s, ref ev);
                        position = Quantize(position);
                        return true;
                    }
                    s.Velocity = travel * along;
                    s.Grounded = false;
                    s.Jumping = false;
                    s.JumpsUsed = 1;
                    s.FacingYaw = MathF.Atan2(travel.X, travel.Z) * Maths.ToDegrees;
                    position = Quantize(position);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Airborne with your hands near a rope: hook on, riding the way you were moving (or downhill).</summary>
        static bool TryHookZipline(ref MotorState s, in Vector3 position, in MotorSettings set, int tick, ref MotorEvents ev)
        {
            Vector3 hands = position + Vector3.UnitY * Or(set.zipHangHeight, 2.15f);
            float r = Or(set.zipAttachRadius, 0.9f);
            int n = Ziplines.Count;
            for (int i = Ziplines.Next(0, hands, r); i < n; i = Ziplines.Next(i + 1, hands, r))
            {
                if (!Ziplines.TryGet(i, out Vector3 a, out Vector3 b)) continue;
                Vector3 line = b - a;
                float len = line.Length();
                if (len < 1f) continue;
                Vector3 axis = line / len;
                float t = Vector3.Dot(hands - a, axis);
                if (t < 0.4f || t > len - 0.4f) continue;
                if ((a + axis * t - hands).LengthSquared() > r * r) continue;
                float dir = Vector3.Dot(s.Velocity, axis);
                s.Mode = MotorMode.Zip;
                s.AnchorA = a;
                s.AnchorB = b;
                s.ZipSign = MathF.Abs(dir) > 1f ? Maths.Sign(dir) : (b.Y <= a.Y ? 1f : -1f);
                s.ModeEndTick = int.MaxValue / 2;
                ev.ModeStarted = true;
                return true;
            }
            return false;
        }

        // =====================================================================
        // Wallrun
        // =====================================================================

        /// <summary>
        /// Keep running on the current wall (re-found every tick, so curved walls work), or start on
        /// a wall beside the hull. Sets this tick's vertical speed while on a wall.
        /// </summary>
        static void UpdateWallrun(ref MotorState s, ref Vector3 planar, ref float vertical, in Vector3 position,
            in Vector3 wishDir, float wishMag, in MotorSettings set, int tick, float dt, ISolids world, ref MotorEvents ev)
        {
            float speed = planar.Length();
            Vector3 n;
            float d;

            if (s.OnWall)
            {
                Vector3 prev = new Vector3(s.WallNormal.X, 0f, s.WallNormal.Y);
                if (!FindWall(position, -prev, set, world, out n, out d))
                {
                    EndWallrun(ref s, tick, ref ev); // the wall ended: carry on in the air, velocity unchanged
                    return;
                }
            }
            else
            {
                if (speed < set.wallrunMinSpeed) return;
                Vector3 dir = planar / speed;
                Vector3 right = new Vector3(dir.Z, 0f, -dir.X);
                bool found = FindWall(position, right, set, world, out n, out d)
                             || FindWall(position, -right, set, world, out n, out d);
                if (!found) return;
                if (wishMag > 0.1f && Vector3.Dot(wishDir, n) > set.wallPullAwayDot) return; // steering away
                float tangentSpeed = (planar - n * Vector3.Dot(planar, n)).Length();
                if (tangentSpeed < set.wallrunMinSpeed) return;              // running into it, not along it
                if (s.HasPrevWall && SameWall(s.PrevWallNormal, s.PrevWallD, n, d)) return; // same wall needs ground first

                // Start. A new wall refunds a jump, unless it's the wall we just jumped off.
                if (!(s.HasJumpWall && SameWall(s.JumpWallNormal, s.JumpWallD, n, d)))
                {
                    s.JumpsUsed = Math.Max(0, s.JumpsUsed - 1);
                    s.HasJumpWall = false;
                }
                s.OnWall = true;
                s.WallrunStartTick = tick;
                s.WallPullTicks = 0;
                s.HasPrevWall = true;
                s.PrevWallNormal = new Vector2(n.X, n.Z);
                s.PrevWallD = d;
                if (vertical < -set.wallrunMaxSinkSpeed) vertical = -set.wallrunMaxSinkSpeed;
                ev.WallrunStarted = true;
            }

            s.WallNormal = new Vector2(n.X, n.Z);
            s.WallD = d;
            s.LastOnWallTick = tick;

            // Follow the wall with the full speed: no projection loss on entry or around curves.
            Vector3 tangent = planar - n * Vector3.Dot(planar, n);
            float tLen = tangent.Length();
            if (tLen > 1e-3f) planar = tangent * (speed / tLen);

            // Grip: looking at the wall, pushing into it, or (doubled) both.
            Vector3 view = Maths.Turn(s.ViewYaw, Vector3.UnitZ);
            bool look = Vector3.Dot(view, -n) > set.wallLookDot;
            bool push = wishMag > 0.1f && Vector3.Dot(wishDir, -n) > set.wallPushDot;
            float grip = look || push ? set.wallGrip : 0f;
            if (look && push) grip *= 2f;
            grip = Maths.Clamp01(grip);

            float t = (tick - s.WallrunStartTick) * dt;
            if (t < set.wallrunGripTime)
            {
                // Running: rise against reduced gravity, sink no faster than wallrunMaxSinkSpeed.
                vertical -= set.gravity * set.wallrunGravityScale * dt;
                if (vertical < -set.wallrunMaxSinkSpeed) vertical = -set.wallrunMaxSinkSpeed;
            }
            else
            {
                // Sliding: gravity ramps in, held back by grip; full grip holds you in place.
                float ramp = set.wallSlideRampTime > 0f ? Maths.Clamp01((t - set.wallrunGripTime) / set.wallSlideRampTime) : 1f;
                float scale = Maths.Lerp(set.wallrunGravityScale, set.wallSlideGravityScale, ramp) * (1f - grip);
                vertical -= set.gravity * scale * dt;
                float cap = set.wallSlideMaxSpeed * (1f - grip);
                if (vertical < -cap) vertical = Maths.MoveTowards(vertical, -cap, set.gravity * dt);
                if (grip > 0f) planar *= MathF.Exp(-set.wallGrabFriction * grip * dt);
            }

            // Let go: keys pulling away long enough, or too slow without a grip.
            bool pulling = wishMag > 0.1f && Vector3.Dot(wishDir, n) > set.wallPullAwayDot;
            s.WallPullTicks = pulling ? s.WallPullTicks + 1 : 0;
            if (s.WallPullTicks >= MotorSettings.Ticks(set.wallPullAwayTime, dt)
                || (grip <= 0f && planar.Length() < set.wallrunMinSpeed * 0.5f))
                EndWallrun(ref s, tick, ref ev);
        }

        /// <summary>Cast the hull sideways for a near-vertical wall; n is its horizontal normal, d = dot(n, hit point).</summary>
        static bool FindWall(in Vector3 position, in Vector3 dir, in MotorSettings set, ISolids world, out Vector3 n, out float d)
        {
            n = Vector3.Zero;
            d = 0f;
            if (!MotorCollision.Cast(position, dir, set.wallrunCheckDistance, set, world, out _, out Touch hit)) return false;
            if (MathF.Abs(hit.Normal.Y) >= set.wallrunMaxNormalY) return false;
            n = new Vector3(hit.Normal.X, 0f, hit.Normal.Z);
            float len = n.Length();
            if (len < 1e-3f) return false;
            n /= len;
            if (Vector3.Dot(n, dir) > -0.3f) return false; // must face back toward us
            d = Vector3.Dot(n, hit.Point);
            return true;
        }

        static bool SameWall(in Vector2 normal, float d, in Vector3 n, float nd) =>
            normal.X * n.X + normal.Y * n.Z > 0.95f && MathF.Abs(d - nd) < 0.5f;

        static void EndWallrun(ref MotorState s, int tick, ref MotorEvents ev)
        {
            s.OnWall = false;
            s.WallPullTicks = 0;
            s.LastOnWallTick = tick;
            ev.WallrunEnded = true;
        }

        // =====================================================================
        // Source primitives
        // =====================================================================

        /// <summary>CS 1.6 fuser2: (100 - stamina_ms * 0.001 * 19) / 100, 1 when disabled or recovered.</summary>
        static float StaminaScale(in MotorState s, in MotorSettings set, int tick, float dt)
        {
            if (!set.csJumpStamina || tick >= s.StaminaEndTick) return 1f;
            float stamina = (s.StaminaEndTick - tick) * dt;
            return Maths.Clamp01(1f - stamina * 0.19f);
        }

        // PM_Friction: drop = max(speed, stopspeed) * friction * dt, friction x edgefriction when
        // the ground ends 16u ahead (no ground within 34u below that point).
        static void ApplyFriction(ref Vector3 planar, in Vector3 position, in MotorSettings set, float dt, ISolids world, float share = 1f)
        {
            float speed = planar.Length();
            if (speed < 0.01f)
            {
                planar = Vector3.Zero;
                return;
            }
            float friction = set.friction * share;
            if (set.edgeFriction != 1f)
            {
                const float lift = 0.05f;
                Vector3 start = position + planar * (set.edgeFrictionLookahead / speed) + Vector3.UnitY * lift;
                if (!world.Ray(start, -Vector3.UnitY, set.edgeFrictionDrop + lift, out _))
                    friction *= set.edgeFriction;
            }
            float drop = MathF.Max(speed, set.stopSpeed) * friction * dt;
            planar *= MathF.Max(speed - drop, 0f) / speed;
        }

        // PM_Accelerate: only add speed along wishDir up to wishSpeed; never clamp the total,
        // so existing momentum is kept.
        static void Accelerate(ref Vector3 planar, in Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            if (wishSpeed <= 0f) return;
            float add = wishSpeed - Vector3.Dot(planar, wishDir);
            if (add <= 0f) return;
            planar += wishDir * MathF.Min(accel * wishSpeed * dt, add);
        }

        // PM_AirAccelerate: same as Accelerate, but the speed cap along wishDir is tiny (30u)
        // while the accel rate still uses the full wish speed.
        static void AirAccelerate(ref Vector3 planar, in Vector3 wishDir, float wishSpeed, in MotorSettings set, float dt)
        {
            if (wishSpeed <= 0f) return;
            float add = MathF.Min(wishSpeed, set.airWishSpeedCap) - Vector3.Dot(planar, wishDir);
            if (add <= 0f) return;
            planar += wishDir * MathF.Min(set.airAccelerate * wishSpeed * dt, add);
        }

        /// <summary>Netcode's default position quantization (1000 = 1 mm), applied the same way its
        /// serializer does, so a replicated position and the locally simulated one are identical.</summary>
        public const int PositionQuantization = 1000;

        public static Vector3 Quantize(in Vector3 p)
        {
            const float q = PositionQuantization;
            const float dq = 1f / PositionQuantization;
            return new Vector3((int)MathF.Round(p.X * q) * dq, (int)MathF.Round(p.Y * q) * dq, (int)MathF.Round(p.Z * q) * dq);
        }
    }
}
