using System.Numerics;

namespace Sapien.Player
{
    /// <summary>
    /// Everything the motor carries from one tick to the next (besides the transform position).
    /// Replicated as one unquantized <c>GhostField</c> on <see cref="PlayerMotor"/>, so Netcode rolls
    /// it back and replays it exactly. Timers are absolute end ticks, never decremented floats.
    /// </summary>
    public struct MotorState
    {
        /// <summary>x/z = planar velocity, y = vertical speed (m/s).</summary>
        public Vector3 Velocity;
        /// <summary>Body yaw in degrees (the transform's rotation is derived from it every tick).</summary>
        public float FacingYaw;
        /// <summary>View yaw/pitch from the last input (camera convention: positive pitch looks down).</summary>
        public float ViewYaw;
        public float ViewPitch;

        public bool Grounded;
        public bool Jumping;
        public bool Aiming;
        /// <summary>Shooter style: the body faces the view, and only aiming (not firing) slows it.</summary>
        public bool Shooter;
        public bool Sprinting;

        public int LastGroundedTick;
        public int LastJumpPressTick;
        public int DashEndTick;
        public int DashCooldownEndTick;
        /// <summary>While <c>tick &lt; RootedEndTick</c>: no wish movement, no jump, no dash.</summary>
        public int RootedEndTick;
        public int AirDashesLeft;
        public Vector2 DashDir;

        /// <summary>Jumps used this airtime (ground jump included); 0 on the ground.</summary>
        public int JumpsUsed;
        /// <summary>CS 1.6 jump stamina (optional) recovers at this tick.</summary>
        public int StaminaEndTick;

        // ---- wallrun. Walls are identified by plane (xz normal + distance), never by collider,
        // so the server and a replaying client agree. ----
        public bool OnWall;
        public Vector2 WallNormal;
        public float WallD;
        public int WallrunStartTick;
        public int LastOnWallTick;
        /// <summary>Consecutive ticks the keys have pulled away from the wall.</summary>
        public int WallPullTicks;
        /// <summary>Last wall run on; can't start on it again until grounded or another wall.</summary>
        public bool HasPrevWall;
        public Vector2 PrevWallNormal;
        public float PrevWallD;
        /// <summary>Last wall jumped off; running it again refunds no jump.</summary>
        public bool HasJumpWall;
        public Vector2 JumpWallNormal;
        public float JumpWallD;

        // ---- skill-driven modes and crowd control (abilities and the server write these; the motor
        // step reads them, so they are predicted and replayed like everything else) ----
        /// <summary>See <see cref="MotorMode"/>.</summary>
        public MotorMode Mode;
        /// <summary>The mode ends at this tick (grapple timeout, perch minute).</summary>
        public int ModeEndTick;
        /// <summary>Grapple anchor, perch point, zipline end A, or the top of a bone stair.</summary>
        public Vector3 AnchorA;
        /// <summary>Zipline end B. In a beast's body: x says which beast, y how fast it runs.</summary>
        public Vector3 AnchorB;
        /// <summary>Zipline direction: +1 rides toward B, -1 toward A.</summary>
        public float ZipSign;
        /// <summary>Can't hook the same rope again until this tick (after jumping off).</summary>
        public int ZipBlockedUntil;
        /// <summary>Movement speed multiplier (permille) while <c>tick &lt; SlowEndTick</c>.</summary>
        public int SlowEndTick;
        public int SlowPermille;
        /// <summary>Pinned or snared: no movement at all, no jump, until this tick.</summary>
        public int PinEndTick;
        /// <summary>A skill asked for the motor's dash on this tick (Dash in a combo).</summary>
        public int DashRequestTick;
        /// <summary>Sliding until this tick (Slide). While <see cref="SlideWaits"/> it has not begun: it does on the ground.</summary>
        public int SlideEndTick;
        public bool SlideWaits;

        /// <summary>Freshly spawned: no timers running (far-past ticks so buffers and coyote time can't fire).</summary>
        public static MotorState Initial => new MotorState
        {
            LastGroundedTick = int.MinValue / 2,
            LastJumpPressTick = int.MinValue / 2,
            DashEndTick = int.MinValue / 2,
            DashCooldownEndTick = int.MinValue / 2,
            RootedEndTick = int.MinValue / 2,
            AirDashesLeft = 1,
            StaminaEndTick = int.MinValue / 2,
            WallrunStartTick = int.MinValue / 2,
            LastOnWallTick = int.MinValue / 2,
            ModeEndTick = int.MinValue / 2,
            ZipBlockedUntil = int.MinValue / 2,
            SlowEndTick = int.MinValue / 2,
            PinEndTick = int.MinValue / 2,
            DashRequestTick = int.MinValue / 2,
            SlideEndTick = int.MinValue / 2,
            SlowPermille = 1000,
            ZipSign = 1f,
        };

        public bool IsDashing(int tick) => tick < DashEndTick;
        public bool IsSliding(int tick) => tick < SlideEndTick && !SlideWaits;
        public bool IsRooted(int tick) => tick < RootedEndTick;
        public bool IsPinned(int tick) => tick < PinEndTick;
        public float SpeedScale(int tick) => tick < SlowEndTick ? Maths.Clamp(SlowPermille, 50, 1000) * 0.001f : 1f;
    }

    /// <summary>Special movement the motor is in. Normal = GoldSrc movement.</summary>
    public enum MotorMode : byte
    {
        Normal,
        /// <summary>Reeled toward AnchorA by a rope; air strafing steers the swing.</summary>
        Grapple,
        /// <summary>Riding the zipline AnchorA → AnchorB.</summary>
        Zip,
        /// <summary>Perched: hanging still at AnchorA, free to aim.</summary>
        Hang,
        /// <summary>In the saddle: ordinary movement, faster and with higher jumps, until ModeEndTick.</summary>
        Ride,
        /// <summary>Carried by crows: sinking slowly the way one looks; looking down trades height for speed.</summary>
        Glide,
        /// <summary>Lifted to AnchorA, then <see cref="Hang"/> there.</summary>
        Rise,
        /// <summary>In the body of one of one's own summons.</summary>
        Beast,
    }

    /// <summary>One-shot results of a motor step, raised as events only on the first full prediction of a tick.</summary>
    public struct MotorEvents
    {
        public bool Jumped;
        public bool Dashed;
        public bool AirJumped;
        public bool WallJumped;
        public bool WallrunStarted;
        public bool WallrunEnded;
        public bool Landed;
        /// <summary>Downward speed at landing (m/s).</summary>
        public float LandingSpeed;
        public bool FellOutOfWorld;
        /// <summary>A skill mode began or ended this tick (grapple, zipline, perch).</summary>
        public bool ModeStarted;
        public bool ModeEnded;
    }
}

namespace Sapien.Player
{
    /// <summary>The ziplines the motor can hook onto (see <see cref="MotorSimulation.Ziplines"/>).</summary>
    public interface IZiplineSet
    {
        int Count { get; }
        bool TryGet(int index, out Vector3 a, out Vector3 b);
        /// <summary>The first line from <paramref name="from"/> on that may pass within <paramref name="reach"/> metres of here; none = any number past the last. Leaves out only those that surely do not.</summary>
        int Next(int from, Vector3 at, float reach) => from;
    }
}
