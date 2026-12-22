using Sapien.Player;
using System.Numerics;

namespace Sapien.Sound;

/// <summary>What lies underfoot. What a wall or floor is made of (<see cref="Matter"/>) tells most of it; earth has kinds.</summary>
public enum Ground : byte { Stone, Wood, Metal, Water, Bones, Gravel, Grass, Sand, Mud, Snow, Cobble, Count }

/// <summary>One body as it is drawn in this frame, players and people of either side alike.</summary>
public struct BodySeen
{
    /// <summary>The same from frame to frame, never 0.</summary>
    public int Id;
    /// <summary>The player at this computer: flat and a little quieter, as one hears oneself.</summary>
    public bool Mine;
    /// <summary>In an extraction dungeon nobody gives themselves away by a grunt they did not choose.</summary>
    public bool Hushed;
    public PlayRace Race;
    public bool Woman;
    /// <summary>The feet.</summary>
    public Vector3 At;
    public float HeadHigh;
    public Ground Under;
    public bool Grounded, WallRunning;
    /// <summary>Jumps since the ground (2: the first one in the air).</summary>
    public int Jumps;
    public int Health, MaxHealth;
    /// <summary>Its footfalls counted by whoever moves the feet, so that a step is heard when the foot comes down. 0: nobody knows, then it goes by the way walked.</summary>
    public int Steps;
}

/// <summary>
/// Everything a body does that can be heard without anybody telling it: steps by distance walked, landings by how fast it
/// fell, jumps, wall runs, wings, pain and dying. The game shows each body once a frame and is done.
/// </summary>
public sealed class BodySounds
{
    const int Most = 64;
    /// <summary>Further than any step reaches; and slower than this is sneaking, which is silent.</summary>
    const float Far = 34f, Quiet = 1.2f;
    const float WalkStride = 0.95f, RunStride = 2.2f, RunSpeed = 7f, WallStride = 2.1f;
    const float SoftFall = 3.5f, HardFall = 13f;

    static readonly string[] Steps = { "StepStone", "StepWood", "StepMetal", "StepWater", "StepBones", "StepGravel", "StepGrass", "StepSand", "StepMud", "StepSnow", "StepCobble" };

    public static string StepOn(Ground ground) => Steps[(int)ground];

    struct Body
    {
        public int Id, Jumps, Frame, Steps;
        public Vector3 At;
        public float Since, Fall, Wall;
        public bool Grounded;
        public VoiceMind Mind;
        public PlayRace Race;
        public bool Woman, Mine, Hushed;
        public float HeadHigh;
    }

    readonly SoundEngine _sound;
    readonly Body[] _bodies = new Body[Most];
    int _frame;

    public BodySounds(SoundEngine sound) => _sound = sound;

    public static Ground On(Matter matter) => matter switch
    {
        Matter.Wood => Ground.Wood, Matter.Metal => Ground.Metal, Matter.Water => Ground.Water, Matter.Bone => Ground.Bones,
        Matter.Earth => Ground.Gravel, Matter.Cloth => Ground.Grass, _ => Ground.Stone,
    };

    /// <summary>Before the first body of a frame.</summary>
    public void Frame() => _frame++;

    /// <param name="dt">Seconds since the last frame.</param>
    public void See(in BodySeen now, float dt)
    {
        if (dt <= 0f) return;
        int i = Find(in now, out bool met);
        if (i < 0) return;
        ref Body b = ref _bodies[i];
        b.Frame = _frame;
        b.Race = now.Race; b.Woman = now.Woman; b.Mine = now.Mine; b.Hushed = now.Hushed; b.HeadHigh = now.HeadHigh;
        if (met)
        {
            b.At = now.At; b.Grounded = now.Grounded; b.Jumps = now.Jumps; b.Since = RunStride * 0.4f;
            _sound.Load(RaceSounds.Voice(now.Race, now.Woman)); // now, not in the middle of the first fight
        }
        Vector3 went = now.At - b.At;
        float rise = went.Y / dt;
        went.Y = 0f;
        float way = went.Length(), speed = way / dt;
        b.At = now.At;
        if (speed > 60f || MathF.Abs(rise) > 90f) { b.Fall = 0f; b.Grounded = now.Grounded; b.Jumps = now.Jumps; return; } // put somewhere else

        Speak(ref b, in now, rise, dt);
        Leap(ref b, in now);
        if (now.WallRunning) { Wall(ref b, way); b.Fall = 0f; }
        else
        {
            b.Wall = WallStride * 0.5f;
            if (!now.Grounded) b.Fall = Math.Min(40f, Math.Max(b.Fall, -rise));
            else if (b.Fall > SoftFall) Land(ref b, in now);
            else { b.Fall = 0f; Walk(ref b, in now, way, speed); }
        }
        b.Grounded = now.Grounded;
        b.Jumps = now.Jumps;
    }

    /// <summary>A heavy swing was made by this body: now and then it can be heard.</summary>
    public void Strain(int id)
    {
        for (int i = 0; i < Most; i++)
            if (_bodies[i].Id == id) { Say(in _bodies[i], _bodies[i].Mind.Strain(2), 0.9f); return; }
    }

    int Find(in BodySeen now, out bool met)
    {
        int free = -1;
        met = false;
        for (int i = 0; i < Most; i++)
        {
            if (_bodies[i].Id == now.Id) return i;
            if (free < 0 && (_bodies[i].Id == 0 || _frame - _bodies[i].Frame > 30)) free = i;
        }
        if (free < 0 || !now.Mine && Vector3.DistanceSquared(now.At, _sound.Ear) > Far * Far) return -1;
        _bodies[free] = new Body { Id = now.Id };
        met = true;
        return free;
    }

    void Speak(ref Body b, in BodySeen now, float rise, float dt)
    {
        var seen = new BodyNow { Health = now.Health, Max = now.MaxHealth, Grounded = now.Grounded, Rise = rise, Jumps = now.Jumps };
        Cry cry = b.Mind.Step(in seen, dt, out float loud, out bool flap, out bool fold);
        Say(in b, cry, loud);
        Vector3 back = now.At + new Vector3(0f, now.HeadHigh * 0.75f, 0f);
        if (flap && RaceSounds.HasWings(b.Race)) _sound.By(now.Mine, "WingBeat", back);
        else if (fold && RaceSounds.HasWings(b.Race)) _sound.By(now.Mine, "WingFold", back);
        else if (flap && RaceSounds.HasFeathers(b.Race)) _sound.By(now.Mine, "Feathers", back);
    }

    void Say(in Body b, Cry cry, float loud)
    {
        if (cry == Cry.None || cry == Cry.Effort && b.Hushed && !b.Mine) return;
        if (RaceSounds.Name(b.Race, b.Woman, cry) is { } name) _sound.By(b.Mine, name, b.At + new Vector3(0f, b.HeadHigh, 0f), b.Mine ? loud * 0.6f : loud);
    }

    void Leap(ref Body b, in BodySeen now)
    {
        if (now.Jumps <= b.Jumps) return;
        _sound.By(now.Mine, now.Jumps > 1 ? "AirJump" : "Jump", now.At);
    }

    void Wall(ref Body b, float way)
    {
        b.Wall += way;
        if (b.Wall < WallStride) return;
        b.Wall = 0f;
        _sound.By(b.Mine, "WallRun", b.At);
        _sound.By(b.Mine, "StepStone", b.At, 0.4f, 1.08f);
    }

    void Land(ref Body b, in BodySeen now)
    {
        float hard = Math.Clamp((b.Fall - SoftFall) / 10f, 0f, 1f);
        Foot(in b, FloorNames.Landing(Steps[(int)now.Under]), now.Under, 0.35f + 0.65f * hard);
        if (b.Fall >= HardFall) _sound.By(b.Mine, "LandHard", b.At, 0.75f + 0.25f * Math.Clamp((b.Fall - HardFall) / 12f, 0f, 1f));
        else if (b.Mine) _sound.Own("Land", 0.35f + 0.55f * (b.Fall - SoftFall) / (HardFall - SoftFall));
        b.Fall = b.Since = 0f;
    }

    void Walk(ref Body b, in BodySeen now, float way, float speed)
    {
        if (speed < Quiet) { b.Since = RunStride * 0.4f; b.Steps = now.Steps; return; }
        b.Since += way;
        float run = Math.Clamp((speed - 2f) / (RunSpeed - 2f), 0f, 1f);
        float stride = (WalkStride + (RunStride - WalkStride) * run) * (speed > RunSpeed ? Math.Min(1.6f, speed / RunSpeed) : 1f);
        bool fell = b.Since >= stride;
        if (now.Steps != 0 && b.Steps != 0)
        {
            fell = now.Steps != b.Steps;
            // a landing has its own sound; the foot that lands with it is not heard again
            if (fell && b.Since < stride * 0.25f) fell = false;
        }
        b.Steps = now.Steps;
        if (!fell) return;
        b.Since = 0f;
        Foot(in b, Steps[(int)now.Under], now.Under, (b.Mine ? 0.45f : 1f) * (0.45f + 0.55f * run));
    }

    /// <summary>The floor's own sound, as high as this body is heavy, and over it what its feet add.</summary>
    void Foot(in Body b, string name, Ground under, float loud)
    {
        _sound.By(b.Mine, name, b.At, loud, RaceSounds.StepPitch(b.Race));
        if (RaceSounds.FootOn(b.Race, Steps[(int)under]) is not { } foot) return;
        _sound.By(b.Mine, foot, b.At, loud);
        // somebody this heavy wears something to match
        if (RaceSounds.FootOf(b.Race) == RaceFoot.Heavy) _sound.By(b.Mine, "Gear", b.At + new Vector3(0f, b.HeadHigh * 0.6f, 0f), loud);
    }
}
