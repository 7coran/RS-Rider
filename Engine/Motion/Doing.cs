using System.Numerics;

namespace Sapien.Motion;

[Flags]
public enum Is : uint
{
    Grounded = 1, Dashing = 2, OnWall = 4, Sliding = 8, Grappling = 16, Riding = 32, Hanging = 64, Crouched = 128, Swimming = 256, Aiming = 512, Dead = 1024, Flipping = 2048,
    /// <summary>Pulling himself over a ledge; sideways on a rail; running over water; on one knee, not dead; a blow about to land that others must see coming; knocked silly and open to a big hit; that blow is a leap, and he gathers himself for it.</summary>
    Climbing = 4096, OnRail = 8192, Skimming = 16384, Downed = 32768, WindingUp = 65536, Reeling = 131072, Coiled = 262144,
    /// <summary>In the saddle; At is where his soles would be if he stood.</summary>
    Astride = 524288,
}

/// <summary>A movement of a moment, begun <see cref="State.TrickAge"/> seconds ago: a roll out of a fall, a flat jump out of a dash, a push off a ledge, a kick off a head, thrown by a blast (until he lands), a wound-up blow coming down.</summary>
public enum Trick : byte { None, Roll, DashJump, LedgeKick, Bounce, Blasted, Strike }

/// <summary>What a hand holds, as far as the body cares.</summary>
public enum Held : byte { Nothing, Blade, GreatBlade, Dagger, Pistol, Rifle, Bow, Staff, Wand, Shield, Trinket }

/// <summary>What a hand is doing.</summary>
public enum Act : byte { None, BowDraw, SkyShot, Throw, Lob, Point, Guard, Swing, Heavy, Stab, Cast, Fire, Volley }

/// <summary>Winding up, striking, coming back.</summary>
public enum Phase : byte { Windup, Active, Recovery }

/// <summary>One hand's action and where in it the hand is: <see cref="T"/> goes from 0 to 1 through each phase.</summary>
public struct Doing { public Act Act; public Phase Phase; public bool BothHands; public float T; }

/// <summary>Everything the animation knows about a character this frame, all from replicated state, so everybody sees the same.</summary>
public struct State
{
    /// <summary>The soles, in the world.</summary>
    public Vector3 At;
    /// <summary>Metres a second, in the world.</summary>
    public Vector3 Velocity;
    /// <summary>Degrees, clockwise from above, 0 looks along z. Pitch: where he looks, below 0 up.</summary>
    public float Yaw, Pitch;
    public Is Is;
    /// <summary>The wall's way out while on a wall; where the rope is tied while grappling.</summary>
    public Vector3 Wall, Anchor;
    public Held Main, Off;
    /// <summary>The rifle he holds is the Bellringer: held the same way, another thing to look at.</summary>
    public bool Prize;
    public Doing MainHand, OffHand;
    /// <summary>Goes up by one with every hit taken; Health is what is left, 0 to 1.</summary>
    public int Hits;
    public float Health;
    /// <summary>Where the last blow came from, a direction in the world; nothing if nobody knows.</summary>
    public Vector3 HitFrom;
    /// <summary>How far through a reload he is, up to 1; 0 while he does not reload.</summary>
    public float Reload;
    /// <summary>Which jump since he left the ground: 1, 2, 3.</summary>
    public int Jumps;
    /// <summary>How far through a backflip he is while <see cref="Is.Flipping"/>, 0 to 1.</summary>
    public float Flip;
    public Trick Trick;
    public float TrickAge;
    /// <summary>The game's own running and sprinting speed for him.</summary>
    public float RunSpeed, SprintSpeed;
    /// <summary>What he does on the spot; shows while he stands and does nothing else.</summary>
    public Work Work;
}
