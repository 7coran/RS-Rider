using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>What one character remembers between frames. Make one when somebody comes near and use it again for the next; <see cref="Animator"/> does the work.</summary>
public sealed class Actor
{
    public Body Body { get; private set; }
    /// <summary>Joints and turns from rest of the pose last made, in the character's own axes (<see cref="Bone"/>, then the body's own).</summary>
    public readonly Vector3[] Joints = new Vector3[64];
    public readonly Quaternion[] Turns = new Quaternion[64];
    /// <summary>Where the steps are, in loops: 0 the left foot lands, 0.5 the right.</summary>
    public float Phase { get; internal set; }
    /// <summary>A foot came down in the last frame (0 left, 1 right, -1 none) and how hard, 0 to 1.</summary>
    public int Footfall { get; internal set; } = -1;
    public float FootfallWeight { get; internal set; }
    /// <summary>Goes up with every footfall, for whoever looks less often than every pose. Never 0.</summary>
    public int Steps { get; internal set; } = 1;

    /// <param name="seed">Any number of his own, so that a crowd doesn't breathe in step.</param>
    public Actor(Body body, uint seed) { Body = body; Start(body, seed); }

    /// <summary>For somebody new, or after a long time out of sight.</summary>
    public void Start(Body body, uint seed)
    {
        Body = body;
        Random = seed * 2654435761u | 1u;
        Now = new() { IdleTime = Next() * 20f, NextExtra = 3f + 12f * Next(), SinceFight = 1000f, LandAge = 10f, JumpAge = 10f, DashAge = 10f, ArmsAge = 10f, HitAge = 10f, GuardHitAge = 10f, LastHits = -1, LastHealth = 1f, Flight = 1f, Fade = 1f, FadeSeconds = 1f, Extra = -1, LastExtra = -1, WasGrounded = true, Way = Vector3.UnitZ };
        Now.WayShare[0] = 1f;
        Fit = default;
        Worn = default;
        Holding = Hold.Memory.Fresh;
        Footing = default;
        Plant = default;
        Strokes = new();
        Phase = 0f;
    }

    /// <summary>No small extra movements while standing, and the breathing starts at its beginning: for comparing.</summary>
    /// <summary>0 to 1 through the loop of the work he does.</summary>
    public float WorkTime => Now.WorkTime;
    public void Quiet() => (Now.IdleTime, Now.NextExtra) = (0f, 1e9f);

    internal uint Random;
    internal float Next() { Random ^= Random << 13; Random ^= Random >> 17; Random ^= Random << 5; return (Random >> 8) / 16777216f; }

    /// <summary>Where the weapon in a hand (0 left, 1 right) is, in his own axes: its grip, z along barrel or blade. Its size: <see cref="Body.HeldSize"/>.</summary>
    public Place Held(int side) => Hold.Where(Body, side == 0 ? HeldLeft : HeldRight, side, Turns, Joints);
    /// <summary>What is in each hand this frame: a bow is held in the left.</summary>
    public Held HeldLeft { get; internal set; }
    public Held HeldRight { get; internal set; }

    internal Hold.Memory Holding;
    internal Fit.Memory Fit;
    internal Worn.Memory Worn;
    internal Footing.Memory Footing;
    internal Plant.Memory Plant;
    internal Strokes Strokes;
    internal readonly Quaternion[] From = new Quaternion[Bone.Count], Shown = new Quaternion[Bone.Count];
    /// <summary>The whole pose of the last frame, and what is left of it over a new kind of movement (<see cref="Animator"/>.Carry).</summary>
    internal readonly Quaternion[] Last = new Quaternion[Bone.Count], Over = new Quaternion[Bone.Count], LastArms = new Quaternion[8], OverArms = new Quaternion[8];
    internal Memory Now;

    [System.Runtime.CompilerServices.InlineArray(4)]
    internal struct Four { float _0; }

    internal struct Memory
    {
        // what the motion looks like, smoothed
        public float Move, Run, Sprint, Air, Aim, Dash, Slide, Crouch, LeanAhead, LeanSide, Land, LandSpeed, LastYaw, TurnRate, Rope, Reel, ReelTime, MainShare, OffShare;
        public Vector3 LastVelocity, Way;
        public bool Reels, Started, WasGrounded, WasDashing;
        public float FallSpeed, LandAge;
        // steps
        public Four WayShare;
        public int StepWay;
        public float Wall, Toss, TossAt, Steady, HipYaw, RunShare, Flight, Hop, CodeBody, Stands, CodeArmL, CodeArmR;
        // standing
        public float IdleTime, NextExtra, ExtraTime, ExtraFade, SinceFight, Ready, ReadyTime;
        public int Extra, LastExtra;
        // swings, guard, hits, stops, dashes
        public float Guard, GuardAge, GuardHitAge, DashAge, HitAge, StopFrame, StopShare, Fastest, LastSpeed, Braking, Hold, DeathAge, LastHealth;
        /// <summary>Degrees the trunk is knocked ahead and to the side by a blow, and how fast.</summary>
        public float KnockAhead, KnockSide, KnockSpeedAhead, KnockSpeedSide, JumpAge;
        /// <summary>Which fall, one more than its number; which jump in the air.</summary>
        public int Fall, JumpNow;
        public bool Hard, Over;
        public Vector3 PushL, PushR;                     // hands kept out of the face
        public int DashWay, DashPush, LastHits, Hit, Stop;           // Hit and Stop: which clip, one more than its number, 0 for none
        public bool BothHands;
        // the blend out of what he did before
        public float Fade, FadeSeconds;
        public Vector3 FromHips, ShownHips;
        // out of one kind of movement into another
        public Is Kind;
        public Trick Trick;
        /// <summary>0 to 1 through the loop of the work he does.</summary>
        public float WorkTime;
        public bool Posed, Changed, Armed, Swapped, DashOver;
        public float OverAge, OverSeconds, ArmsAge, SwapAge, Down, Lies;
        public Vector3 LastHips, OverHips;
        public Held Main, Off;

    }
}
