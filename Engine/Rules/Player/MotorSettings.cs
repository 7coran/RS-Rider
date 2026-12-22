using System;

namespace Sapien.Player
{
    /// <summary>
    /// Every movement tunable, in one serializable struct so the pure simulation
    /// (<see cref="MotorSimulation"/>) and the EditMode tests can use exactly what the Player
    /// prefab uses. Times are authored in seconds and converted to whole ticks
    /// (<see cref="Ticks"/>), because the networked motor stores timers as end ticks.
    /// Distances use 1 GoldSrc unit = 0.0254 m (CS player 72u = 1.83 m).
    /// </summary>
    public struct MotorSettings
    {
        // ---- Speed (m/s)
        /// <summary>Ground wish speed while running.</summary>
        public float runSpeed;
        /// <summary>Ground wish speed while sprinting (Shift, forward-ish only).</summary>
        public float sprintSpeed;
        /// <summary>Ground wish speed while aiming or firing.</summary>
        public float aimSpeed;
        /// <summary>Speed multiplier when moving backwards while aiming.</summary>
        public float backpedalMultiplier;

        // ---- Source movement (CS 1.6 defaults)
        /// <summary>sv_accelerate. Ground acceleration, as a multiple of wish speed per second.</summary>
        public float groundAccelerate;
        /// <summary>sv_airaccelerate. Higher = sharper air strafes (10 = CS 1.6, 100 = surf/bhop servers).</summary>
        public float airAccelerate;
        /// <summary>sv_friction. Ground friction.</summary>
        public float friction;
        /// <summary>sv_stopspeed (75u). Below this speed friction acts as if you were going this fast, so you stop crisply.</summary>
        public float stopSpeed;
        /// <summary>Air wish speed cap (30u). The heart of air strafing: keep it small.</summary>
        public float airWishSpeedCap;
        /// <summary>sv_edgefriction. Friction multiplier when the ground ends just ahead of you (PM_Friction). 1 = off.</summary>
        public float edgeFriction;
        /// <summary>How far ahead of the feet edge friction looks for a drop (16u).</summary>
        public float edgeFrictionLookahead;
        /// <summary>A drop deeper than this ahead counts as an edge (34u).</summary>
        public float edgeFrictionDrop;
        /// <summary>CS 1.6 jump stamina (pmove->fuser2): after a jump, the next jumps are lower and ground speed bleeds while it recovers. Off by default: it fights bunnyhopping and autohop.</summary>
        public bool csJumpStamina;
        /// <summary>Stamina set by a jump, in seconds (1315.79 ms in CS 1.6). Scale = 1 - stamina x 0.19.</summary>
        public float jumpStaminaTime;

        // ---- Bunnyhop
        /// <summary>CS 1.6 cap: jumping faster than maxSpeedRatio x run speed scales you down to resetSpeedRatio x.</summary>
        public bool bunnyhopCap;
        /// <summary>Jumping above this multiple of run speed triggers the cap.</summary>
        public float bunnyhopMaxSpeedRatio;
        /// <summary>Speed (multiple of run speed) the cap resets you to.</summary>
        public float bunnyhopResetSpeedRatio;
        /// <summary>Jump buffer used when landing faster than run speed. Source has no buffer, so keep this to a tick: a timed hop stays a skill.</summary>
        public float bhopBufferTime;
        /// <summary>Allow autohop: with the toggle on (H), holding jump re-jumps on the first grounded tick, with no friction tick.</summary>
        public bool autoHop;

        // ---- Multi-jump
        /// <summary>Jumps per airtime, the ground jump included (3 = triple jump). Walking off a ledge forfeits the ground jump.</summary>
        public int maxJumps;
        /// <summary>Height of each air jump. Air jumps never reduce planar speed.</summary>
        public float airJumpHeight;
        /// <summary>0..1: how far an air jump turns your velocity toward the keys you hold (speed is kept). 0 = pure Source momentum.</summary>
        public float airJumpRedirect;

        // ---- Wallrun
        /// <summary>Run along walls while airborne.</summary>
        public bool wallrun;
        /// <summary>Planar speed along the wall needed to start a wallrun.</summary>
        public float wallrunMinSpeed;
        /// <summary>How far beside the hull a wall is found.</summary>
        public float wallrunCheckDistance;
        /// <summary>Surfaces with |normal.y| below this are walls.</summary>
        public float wallrunMaxNormalY;
        /// <summary>Gravity multiplier while rising on a wall.</summary>
        public float wallrunGravityScale;
        /// <summary>Fastest sink while running (before the grip time runs out). Entering while falling clamps you to this.</summary>
        public float wallrunMaxSinkSpeed;
        /// <summary>Velocity pressed into the wall so contact never flickers.</summary>
        public float wallrunStick;
        /// <summary>Seconds of full-speed running before you start sliding off.</summary>
        public float wallrunGripTime;
        /// <summary>Seconds over which slide gravity ramps in after the grip time.</summary>
        public float wallSlideRampTime;
        /// <summary>Gravity multiplier while sliding.</summary>
        public float wallSlideGravityScale;
        /// <summary>Fastest slide down the wall (scaled by 1 - grip).</summary>
        public float wallSlideMaxSpeed;
        /// <summary>Grip from looking at the wall OR pushing into it; doubled when doing both. 0.5 means both = a full hold.</summary>
        public float wallGrip;
        /// <summary>Camera facing the wall: dot(view, into wall) above this.</summary>
        public float wallLookDot;
        /// <summary>Pushing into the wall: dot(keys, into wall) above this.</summary>
        public float wallPushDot;
        /// <summary>While sliding and gripping, tangent speed bleeds at this rate x grip, so you can stop and cling.</summary>
        public float wallGrabFriction;
        /// <summary>Holding away from the wall (dot above this) for wallPullAwayTime lets go.</summary>
        public float wallPullAwayDot;
        /// <summary>Seconds of holding away before letting go.</summary>
        public float wallPullAwayTime;
        /// <summary>Outward speed of a wall jump.</summary>
        public float wallJumpPush;
        /// <summary>Height of a wall jump.</summary>
        public float wallJumpHeight;
        /// <summary>Seconds after leaving a wall in which jump is still a wall jump.</summary>
        public float wallCoyoteTime;

        // ---- Turning
        /// <summary>How quickly the body turns toward the move direction.</summary>
        public float turnSharpness;
        /// <summary>How quickly the body turns to the camera while aiming.</summary>
        public float aimTurnSharpness;

        // ---- Jump
        /// <summary>45u in CS 1.6.</summary>
        public float jumpHeight;
        /// <summary>sv_gravity 800u/s^2.</summary>
        public float gravity;
        /// <summary>1 = constant gravity like Source. Raise for heavier falls.</summary>
        public float fallGravityMultiplier;
        /// <summary>Gravity multiplier while rising with jump released. 1 = fixed jump height like Source.</summary>
        public float jumpCutGravityMultiplier;
        /// <summary>Seconds after leaving the ground in which a jump still counts (rounded up to whole ticks).</summary>
        public float coyoteTime;
        /// <summary>Seconds a jump press is remembered before landing (rounded up to whole ticks).</summary>
        public float jumpBufferTime;
        /// <summary>Terminal fall speed.</summary>
        public float maxFallSpeed;

        // ---- Dash
        /// <summary>Planar speed during a dash.</summary>
        public float dashSpeed;
        /// <summary>Dash length in seconds (rounded up to whole ticks).</summary>
        public float dashDuration;
        /// <summary>Seconds from the start of one dash to the earliest next one (rounded up to whole ticks).</summary>
        public float dashCooldown;
        /// <summary>Dashes allowed per airtime; refilled on landing.</summary>
        public int airDashes;

        // ---- Collision hull
        /// <summary>Capsule radius. The capsule's bottom touches the player's feet (transform position).</summary>
        public float radius;
        /// <summary>Capsule height, feet to top of head.</summary>
        public float height;
        /// <summary>Gap kept between the hull and the world so casts never start inside a surface.</summary>
        public float skinWidth;
        /// <summary>Tallest ledge walked up without jumping (Source StepMove / sv_stepsize).</summary>
        public float stepHeight;
        /// <summary>Steepest walkable slope in degrees. Steeper surfaces act as walls.</summary>
        public float slopeLimit;
        /// <summary>A body held between two steep slopes (the valley between two roofs) counts as standing, so it can walk and jump out.</summary>
        public bool valleyFooting;
        /// <summary>Whoever is caught between two things that push them into each other is set free beside them.</summary>
        public bool freesWedged;

        // ---- Ground
        /// <summary>How far below the feet still counts as standing on ground.</summary>
        public float groundProbeDistance;
        /// <summary>How far the player is pulled down to stay on slopes and stairs going down (Source StayOnGround).</summary>
        public float groundSnapDistance;
        /// <summary>Falling below this height respawns the player.</summary>
        public float respawnBelowY;

        // ---- Grapple (skill-driven)
        /// <summary>Pull toward the anchor, m/s². Strafing still air-accelerates, so you can swing and steer.</summary>
        public float grapplePull;
        /// <summary>Speed cap while reeled in, m/s.</summary>
        public float grappleMaxSpeed;
        /// <summary>Gravity multiplier while on the rope.</summary>
        public float grappleGravityScale;
        /// <summary>Let go automatically this close to the anchor (metres).</summary>
        public float grappleReleaseDistance;
        /// <summary>Upward m/s added when you jump off the rope.</summary>
        public float grappleJumpBoost;

        // ---- Zipline (skill-driven)
        /// <summary>Ride speed along a zipline, m/s (downhill adds to it).</summary>
        public float zipSpeed;
        /// <summary>How close to the rope your hands must pass to hook on while airborne (metres).</summary>
        public float zipAttachRadius;
        /// <summary>Height of the rope above the feet while riding (hands up).</summary>
        public float zipHangHeight;

        // ---- Slide (skill-driven)
        /// <summary>Speed a slide starts at, m/s. Whoever is faster keeps their speed.</summary>
        public float slideSpeed;
        /// <summary>Share of ground friction left while sliding.</summary>
        public float slideFriction;

        // ---- Crowd control
        /// <summary>Upward m/s when jumping off a perch.</summary>
        public float perchDropJump;

        // ---- View
        /// <summary>Lowest camera pitch accepted from input (looking up).</summary>
        public float minPitch;
        /// <summary>Highest camera pitch accepted from input (looking down).</summary>
        public float maxPitch;

        public static MotorSettings Default => new MotorSettings
        {
            runSpeed = 6.2f,
            sprintSpeed = 9.5f,
            aimSpeed = 3.8f,
            backpedalMultiplier = 0.75f,
            groundAccelerate = 5f,
            airAccelerate = 10f,
            friction = 4f,
            stopSpeed = 1.905f,
            airWishSpeedCap = 0.762f,
            edgeFriction = 2f,
            edgeFrictionLookahead = 0.4064f,
            edgeFrictionDrop = 0.8636f,
            csJumpStamina = false,
            jumpStaminaTime = 1.31579f,
            bunnyhopCap = true,
            bunnyhopMaxSpeedRatio = 1.7f,
            bunnyhopResetSpeedRatio = 1.1f,
            bhopBufferTime = 1f / 60f,
            autoHop = true,
            maxJumps = 3,
            airJumpHeight = 1.143f,
            airJumpRedirect = 0.25f,
            wallrun = true,
            wallrunMinSpeed = 4f,
            wallrunCheckDistance = 0.15f,
            wallrunMaxNormalY = 0.25f,
            wallrunGravityScale = 0.2f,
            wallrunMaxSinkSpeed = 0.5f,
            wallrunStick = 0.5f,
            wallrunGripTime = 2f,
            wallSlideRampTime = 0.3f,
            wallSlideGravityScale = 0.8f,
            wallSlideMaxSpeed = 6f,
            wallGrip = 0.5f,
            wallLookDot = 0.5f,
            wallPushDot = 0.5f,
            wallGrabFriction = 3f,
            wallPullAwayDot = 0.3f,
            wallPullAwayTime = 0.15f,
            wallJumpPush = 4.5f,
            wallJumpHeight = 1.143f,
            wallCoyoteTime = 0.15f,
            turnSharpness = 16f,
            aimTurnSharpness = 30f,
            jumpHeight = 1.143f,
            gravity = 20.32f,
            fallGravityMultiplier = 1f,
            jumpCutGravityMultiplier = 1f,
            coyoteTime = 0.12f,
            jumpBufferTime = 0.15f,
            maxFallSpeed = 45f,
            dashSpeed = 17f,
            dashDuration = 0.17f,
            dashCooldown = 0.55f,
            airDashes = 1,
            radius = 0.35f,
            height = 1.8f,
            skinWidth = 0.015f,
            stepHeight = 0.45f,
            slopeLimit = 50f,
            valleyFooting = true,
            freesWedged = true,
            groundProbeDistance = 0.1f,
            groundSnapDistance = 0.5f,
            respawnBelowY = -250f, // below the deepest zone floor (Lantern Deep reaches about -110)
            grapplePull = 38f,
            grappleMaxSpeed = 30f,
            grappleGravityScale = 0.35f,
            grappleReleaseDistance = 1.6f,
            grappleJumpBoost = 6f,
            zipSpeed = 15f,
            zipAttachRadius = 0.9f,
            zipHangHeight = 2.15f,
            slideSpeed = 10.5f,
            slideFriction = 0.12f,
            perchDropJump = 3f,
            minPitch = -85f,
            maxPitch = 85f,
        };

        /// <summary>Whole ticks covering <paramref name="seconds"/> at tick length <paramref name="dt"/>, at least 1.</summary>
        public static int Ticks(float seconds, float dt) => Math.Max(1, (int)MathF.Ceiling(seconds / dt - 1e-3f));

        /// <summary>Surface normals with y at least this are walkable ground.</summary>
        public float MinWalkNormalY => MathF.Cos(slopeLimit * Maths.ToRadians);
    }
}
